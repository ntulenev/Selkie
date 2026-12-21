using System.IO;
using System.Text;
using Selkie.App.Hosting;

namespace Selkie.App.Views;

/// <summary>
/// Owns the current checkout file list and cancels superseded directory scans.
/// </summary>
internal sealed class ExplorerViewModel
{
    internal void Reset()
    {
        _pending?.Cancel();
        _paths = [];
    }

    internal async Task<bool> RefreshAsync(string root, CancellationToken lifetime)
    {
        _pending?.Cancel();
        using var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
        _pending = request;
        try
        {
            var paths = await Task.Run(() => CheckoutFiles.Files(root, request.Token)
                .Order(StringComparer.OrdinalIgnoreCase).ToArray(), request.Token);
            if (request.IsCancellationRequested) return false;
            _paths = paths;
            return true;
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { return false; }
        finally { if (_pending == request) _pending = null; }
    }

    internal string[] Filter(string query) =>
        _paths.Where(path => path.Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();

    internal static string ReadSource(string root, string relative)
    {
        using var input = File.OpenRead(CheckoutFiles.Resolve(root, relative));
        if (input.Length > FILE_LIMIT) throw new IOException("Choose a text file up to 1 MiB.");
        var data = new byte[input.Length];
        input.ReadExactly(data);
        if (data.Contains((byte)0)) throw new IOException("Binary files cannot be previewed.");
        return new UTF8Encoding(false, true).GetString(data).TrimStart('\uFEFF');
    }

    internal bool Empty => _paths.Length == 0;
    private const int FILE_LIMIT = 1024 * 1024;
    private CancellationTokenSource? _pending;
    private string[] _paths = [];
}
