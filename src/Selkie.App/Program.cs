using System.IO;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Selkie.App.Hosting;
using Selkie.Presentation.ViewModels;
using Velopack;

namespace Selkie.App;

/// <summary>
/// Handles installer events and pending updates before starting the WPF dispatcher.
/// </summary>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var verify = args is ["--verify-package"];
        VelopackApp.Build().SetAutoApplyOnStartup(!verify).Run();
        var app = new App();
        app.InitializeComponent();
        if (verify) return CheckPackage();
        return app.Run();
    }

    private static int CheckPackage()
    {
        var folder = Directory.CreateTempSubdirectory("selkie-check-");
        try
        {
            var provider = Composition.Build(Path.Combine(folder.FullName, "check.db"));
            try
            {
                provider.GetRequiredService<IStartupValidator>().Validate();
                var window = provider.GetRequiredService<MainWindow>();
                var ready = window.DataContext is BoardViewModel { Welcome: true, Running: false };
                window.Close();
                return ready ? 0 : 1;
            }
            finally { provider.DisposeAsync().AsTask().GetAwaiter().GetResult(); }
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            return 1;
        }
        finally { folder.Delete(true); }
    }
}
