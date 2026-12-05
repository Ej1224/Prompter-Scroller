using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using MessageBox = System.Windows.MessageBox;
using Velopack;
using Velopack.Exceptions;
using Velopack.Sources;

namespace PrompterScroller.App;

public partial class SplashWindow : Window
{
    private const string UpdateRepositoryUrl = "https://github.com/Ej1224/Prompter-Scroller";

    public SplashWindow()
    {
        InitializeComponent();
    }

    internal async Task CheckForUpdatesAsync()
    {
        try
        {
            var updateManager = new UpdateManager(
                new GithubSource(UpdateRepositoryUrl, accessToken: null, prerelease: false));
            if (!updateManager.IsInstalled)
            {
                return;
            }

            var update = await updateManager.CheckForUpdatesAsync();
            if (update is null)
            {
                return;
            }

            var version = update.TargetFullRelease.Version;
            var choice = MessageBox.Show(
                this,
                $"Prompter Scroller version {version} is available. Download and install it now?",
                "Update available",
                MessageBoxButton.YesNo,
                MessageBoxImage.Information);
            if (choice != MessageBoxResult.Yes)
            {
                return;
            }

            await updateManager.DownloadUpdatesAsync(update);
            updateManager.ApplyUpdatesAndRestart(update.TargetFullRelease);
        }
        catch (HttpRequestException exception)
        {
            ShowUpdateError(exception);
        }
        catch (JsonException exception)
        {
            ShowUpdateError(exception);
        }
        catch (IOException exception)
        {
            ShowUpdateError(exception);
        }
        catch (AcquireLockFailedException exception)
        {
            ShowUpdateError(exception);
        }
        catch (ChecksumFailedException exception)
        {
            ShowUpdateError(exception);
        }
        catch (NotInstalledException exception)
        {
            ShowUpdateError(exception);
        }
    }

    private void ShowUpdateError(Exception exception)
    {
        MessageBox.Show(
            this,
            $"The update could not be completed.\n\n{exception.Message}",
            "Update failed",
            MessageBoxButton.OK,
            MessageBoxImage.Warning);
    }
}
