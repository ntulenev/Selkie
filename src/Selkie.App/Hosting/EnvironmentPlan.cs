using Selkie.Models.Projects;
using Selkie.Presentation;

namespace Selkie.App.Hosting;

/// <summary>
/// Converts project commands and relative dependencies into a reviewable set of service profiles.
/// </summary>
internal static class EnvironmentPlan
{
    internal static List<LaunchProfile> Prepare(LanguagePlan plan, bool compose)
    {
        plan.Validate();
        var result = new List<LaunchProfile>();
        if (compose) result.Add(new LaunchProfile
        {
            Name = "Compose", Command = "docker compose up", StopCommand = "docker compose stop",
            Grouped = true, Preview = false
        });
        var services = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var ports = new HashSet<int>();
        foreach (var component in plan.Components())
        {
            if (string.IsNullOrWhiteSpace(component.Run)) continue;
            var name = $"{component.Language} · {component.Folder}";
            var after = component.DependsOn.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Select(d => services.TryGetValue(d, out var service) ? service :
                    throw new ArgumentException($"No launch command for {d}.")).ToList();
            if (compose) after.Add("Compose");
            services.Add(component.Folder, name);
            int port;
            do { port = ServiceGroup.Available(0); } while (!ports.Add(port));
            var url = $"http://127.0.0.1:{port}";
            var variable = Variable(component.Language, url);
            result.Add(new LaunchProfile
            {
                Name = name, Folder = component.Folder, Command = component.Run, Grouped = true,
                Variables = variable, After = string.Join(", ", after),
                Url = variable.Length == 0 ? "" : url, Preview = false
            });
        }
        return result;
    }

    internal static string Variable(string language, string url) => language switch
    {
        ".NET" => "ASPNETCORE_URLS=" + url,
        "Java" => "SERVER_PORT=" + new Uri(url).Port,
        "Node.js" or "Python" or "Go" => "PORT=" + new Uri(url).Port,
        _ => ""
    };
}
