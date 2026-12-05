using System.Windows;
using Application = System.Windows.Application;
using Velopack;

namespace PrompterScroller.App;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : Application
{
    [STAThread]
    private static void Main(string[] args)
    {
        VelopackApp.Build().Run();

        var app = new App();
        app.InitializeComponent();

        var splashWindow = new SplashWindow();
        splashWindow.Show();
        splashWindow.ContentRendered += async (_, _) =>
        {
            await splashWindow.CheckForUpdatesAsync();
            await Task.Delay(TimeSpan.FromSeconds(3));

            var mainWindow = new MainWindow();
            app.MainWindow = mainWindow;
            mainWindow.Show();
            splashWindow.Close();
        };
        app.Run();
    }
}

