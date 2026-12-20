using Velopack;

namespace Selkie.App;

/// <summary>
/// Handles installer events and pending updates before starting the WPF dispatcher.
/// </summary>
internal static class Program
{
    [STAThread]
    private static void Main()
    {
        VelopackApp.Build().Run();
        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}
