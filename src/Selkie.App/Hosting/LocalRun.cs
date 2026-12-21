using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Selkie.Presentation;

namespace Selkie.App.Hosting;

/// <summary>
/// Owns a host command, its bounded output stream and the detected loopback endpoint.
/// </summary>
internal sealed class LocalRun : IRunHandle
{
    internal LocalRun(string root, LaunchProfile profile, Selkie.Abstractions.ICredentialStore credentials)
    {
        _credentials = credentials;
        Root = root;
        Profile = profile;
        _start = Command(root, profile, profile.Command);
        Url = profile.Url;
    }

    internal static ProcessStartInfo Command(string root, LaunchProfile profile, string command)
    {
        if (string.IsNullOrWhiteSpace(command) || string.IsNullOrWhiteSpace(profile.Name))
            throw new ArgumentException("Enter a name and a command.");
        if (profile.Url.Length > 0 && !LoopbackEndpoint.Accepts(profile.Url))
            throw new ArgumentException("Preview needs a loopback HTTP or HTTPS address.");
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,
            @"WindowsPowerShell\v1.0\powershell.exe"))
        {
            WorkingDirectory = CheckoutFiles.Resolve(root, profile.Folder),
            CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true,
            RedirectStandardError = true, RedirectStandardInput = true
        };
        if (!Directory.Exists(start.WorkingDirectory)) throw new DirectoryNotFoundException(profile.Folder);
        foreach (var arg in new[] { "-NoProfile", "-NonInteractive", "-Command", command })
            start.ArgumentList.Add(arg);
        foreach (var line in profile.Variables.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var pair = line.TrimEnd('\r').Split('=', PAIR);
            if (pair.Length != PAIR || string.IsNullOrWhiteSpace(pair[0]))
                throw new ArgumentException("Use one NAME=value per line.");
            start.Environment[pair[0].Trim()] = pair[1];
        }
        return start;
    }

    internal void Start()
    {
        if (_process != null) throw new InvalidOperationException("Already running.");
        if (!string.IsNullOrEmpty(Profile.SecretName))
        {
            var key = ServiceGroup.Key(Root, Profile);
            _start.Environment[Profile.SecretName] = _credentials.Read(key)
                ?? throw new InvalidOperationException("Set the credential for this profile in this checkout first.");
        }
        try { _process = Process.Start(_start) ?? throw new IOException("Could not start command."); }
        finally
        {
            if (!string.IsNullOrEmpty(Profile.SecretName)) _start.Environment.Remove(Profile.SecretName);
        }
        _process.StandardInput.Close();
        Started = DateTime.UtcNow;
        Status = "Running";
        Completion = Observe(_process);
    }

    private async Task Observe(Process process)
    {
        try
        {
            await Task.WhenAll(Read(process.StandardOutput), Read(process.StandardError), process.WaitForExitAsync());
            Status = $"Exit {process.ExitCode}";
        }
        catch (Exception ex) { Status = ex.Message; }
        finally
        {
            process.Dispose();
            _process = null;
        }
    }

    private async Task Read(StreamReader reader)
    {
        var buffer = new char[BUFFER];
        while (await reader.ReadAsync(buffer.AsMemory()).ConfigureAwait(false) is var count && count > 0)
        {
            lock (_log)
            {
                _log.Append(buffer, 0, count);
                _snapshot = null;
                if (_log.Length > LIMIT) _log.Remove(0, _log.Length - LIMIT);
                if (Url.Length == 0)
                {
                    var tail = Math.Min(_log.Length, BUFFER * TAIL_BLOCKS);
                    var output = _log.ToString(_log.Length - tail, tail);
                    foreach (Match match in _local.Matches(output))
                        if (LoopbackEndpoint.Accepts(match.Value)) { Url = match.Value; break; }
                }
            }
        }
    }

    /// <inheritdoc/>
    public Task Stop()
    {
        lock (_cleanupGate)
        {
            if (_cleanup == null || _cleanup.IsFaulted || _cleanup.IsCanceled) _cleanup = StopAsync();
            return _cleanup;
        }
    }

    private async Task StopAsync()
    {
        var process = _process;
        if (Started == default) return;
        try
        {
            if (process is { HasExited: false }) process.Kill(true);
        }
        catch (InvalidOperationException) { }
        await Completion;
        if (Profile.StopCommand.Length == 0) return;
        using var stop = Process.Start(Command(Root, Profile, Profile.StopCommand))!;
        stop.StandardInput.Close();
        stop.BeginOutputReadLine();
        stop.BeginErrorReadLine();
        try { await stop.WaitForExitAsync().WaitAsync(_timeout); }
        catch (TimeoutException) { stop.Kill(true); throw; }
        if (stop.ExitCode != 0) throw new IOException("Stop command failed. Check the service manually.");
    }

    public string Output { get { lock (_log) return _snapshot ??= _log.ToString(); } }
    public DateTime Started { get; private set; }
    public string Root { get; }
    public LaunchProfile Profile { get; }
    public string Status { get; private set; } = "Stopped";
    public bool NeedsStop => Running || Started != default && Profile.StopCommand.Length > 0 &&
        _cleanup?.IsCompletedSuccessfully != true;
    public bool Running => _process != null;
    public string Url { get => _url; private set => _url = value; }
    public Task Completion { get; private set; } = Task.CompletedTask;

    private const int PAIR = 2;
    private const int LIMIT = 64000;
    private const int TAIL_BLOCKS = 2;
    private const int BUFFER = 2048;
    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(20);
    private static readonly Regex _local = new(@"https?://(?:localhost|127\.0\.0\.1|\[::1\]):\d{1,5}\b",
        RegexOptions.IgnoreCase);
    private readonly Selkie.Abstractions.ICredentialStore _credentials;
    private readonly ProcessStartInfo _start;
    private readonly StringBuilder _log = new();
    private volatile string _url = "";
    private string? _snapshot;
    private readonly Lock _cleanupGate = new();
    private Task? _cleanup;
    private Process? _process;
}
