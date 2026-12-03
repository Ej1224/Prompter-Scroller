using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using PrompterScroller.Core;
using Velopack;
using Velopack.Exceptions;
using Velopack.Sources;

namespace PrompterScroller.App;

public partial class MainWindow : Window
{
    private const string UpdateRepositoryUrl = "https://github.com/Ej1224/Prompter-Scroller";
    private const double SpeedWheelStep = 5;

    private readonly ObservableCollection<PlaylistImage> _playlist = [];
    private string? _imagePath;
    private bool _speedInputIsValid = true;

    public MainWindow()
    {
        InitializeComponent();
        SpeedValueText.Text = $"{SpeedSlider.Value:0}";
        PlaylistListBox.ItemsSource = _playlist;
        Loaded += MainWindow_Loaded;
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        await CheckForUpdatesAsync();
    }

    private async Task CheckForUpdatesAsync()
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

    private void BrowseButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Add prompt images to playlist",
            Filter = "Image files|*.jpg;*.jpeg;*.png;*.gif;*.bmp;*.tif;*.tiff|All files|*.*",
            Multiselect = true,
            CheckFileExists = true
        };

        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        var errors = new List<string>();
        foreach (var fileName in dialog.FileNames)
        {
            try
            {
                var path = Path.GetFullPath(fileName);
                if (_playlist.Any(image => StringComparer.OrdinalIgnoreCase.Equals(image.Path, path)))
                {
                    continue;
                }

                var decoder = BitmapDecoder.Create(
                    new Uri(path),
                    BitmapCreateOptions.PreservePixelFormat,
                    BitmapCacheOption.OnLoad);
                if (decoder.Frames.Count == 0)
                {
                    throw new FileFormatException("The file contains no image frames.");
                }

                var frame = decoder.Frames[0];
                _playlist.Add(new PlaylistImage(path, Path.GetFileName(path), frame.PixelWidth, frame.PixelHeight));
            }
            catch (IOException exception)
            {
                errors.Add($"{Path.GetFileName(fileName)}: {exception.Message}");
            }
            catch (FileFormatException exception)
            {
                errors.Add($"{Path.GetFileName(fileName)}: {exception.Message}");
            }
            catch (NotSupportedException exception)
            {
                errors.Add($"{Path.GetFileName(fileName)}: {exception.Message}");
            }
        }

        UpdatePlaylistCount();
        if (PlaylistListBox.SelectedItem is null && _playlist.Count > 0)
        {
            PlaylistListBox.SelectedIndex = 0;
        }

        if (errors.Count > 0)
        {
            MessageBox.Show(this, $"Some images could not be added:\n\n{string.Join(Environment.NewLine, errors)}",
                "Unable to add images", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void RemovePlaylistItemButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button button ||
            button.DataContext is not PlaylistImage image)
        {
            return;
        }

        var wasSelected = Equals(PlaylistListBox.SelectedItem, image);
        var removedIndex = _playlist.IndexOf(image);
        _playlist.Remove(image);
        UpdatePlaylistCount();

        if (!wasSelected)
        {
            return;
        }

        PlaylistListBox.SelectedIndex = -1;
        _imagePath = null;
        PreviewImage.Source = null;
        ImageNameText.Text = "No image selected";
        ImageDetailsText.Text = _playlist.Count == 0
            ? "Add a tall image to get started"
            : "Select an image from the playlist";

        if (_playlist.Count > 0)
        {
            PlaylistListBox.SelectedIndex = Math.Min(removedIndex, _playlist.Count - 1);
        }
    }

    private void PlaylistListBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (PlaylistListBox.SelectedItem is not PlaylistImage image)
        {
            return;
        }

        try
        {
            SetImage(image);
        }
        catch (IOException exception)
        {
            ShowImageLoadError(image, exception.Message);
        }
        catch (FileFormatException exception)
        {
            ShowImageLoadError(image, exception.Message);
        }
        catch (NotSupportedException exception)
        {
            ShowImageLoadError(image, exception.Message);
        }
    }

    private void StartButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_speedInputIsValid)
        {
            MessageBox.Show(this, "Enter a whole number between 10 and 600 for the scroll speed.",
                "Invalid scroll speed", MessageBoxButton.OK, MessageBoxImage.Warning);
            SpeedValueText.Focus();
            return;
        }

        if (_imagePath is null)
        {
            MessageBox.Show(this, "Choose an image before starting the presentation.",
                "No image selected", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        try
        {
            var session = PrompterSession.Create(_imagePath, SpeedSlider.Value);
            var presentation = new PresentationWindow(session) { Owner = this };
            presentation.Show();
        }
        catch (IOException exception)
        {
            MessageBox.Show(this, exception.Message, "Unable to start presentation",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
        catch (FileFormatException exception)
        {
            MessageBox.Show(this, $"This file is not a readable image.\n\n{exception.Message}",
                "Unable to start presentation", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        catch (NotSupportedException exception)
        {
            MessageBox.Show(this, exception.Message, "Unsupported image",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        catch (ArgumentException exception)
        {
            MessageBox.Show(this, exception.Message, "Invalid presentation settings",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void SpeedSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (SpeedValueText is null || SpeedSlider is null || SpeedValidationText is null)
        {
            return;
        }

        if (!SpeedValueText.IsKeyboardFocusWithin)
        {
            SpeedValueText.Text = $"{SpeedSlider.Value:0}";
            _speedInputIsValid = true;
            SpeedValidationText.Text = string.Empty;
        }
    }

    private void SpeedValueText_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        if (SpeedSlider is null || SpeedValidationText is null)
        {
            return;
        }

        if (int.TryParse(SpeedValueText.Text, NumberStyles.Integer, CultureInfo.CurrentCulture, out var speed) &&
            speed >= SpeedSlider.Minimum &&
            speed <= SpeedSlider.Maximum)
        {
            _speedInputIsValid = true;
            SpeedValidationText.Text = string.Empty;
            SpeedSlider.Value = speed;
            return;
        }

        _speedInputIsValid = false;
        SpeedValidationText.Text = $"Enter a whole number from {SpeedSlider.Minimum:0} to {SpeedSlider.Maximum:0} px/sec.";
    }

    private void SpeedValueText_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_speedInputIsValid)
        {
            SpeedValueText.Text = $"{SpeedSlider.Value:0}";
        }
    }

    private void SpeedPanel_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        var adjustment = e.Delta > 0 ? SpeedWheelStep : -SpeedWheelStep;
        SpeedSlider.Value = Math.Clamp(
            SpeedSlider.Value + adjustment,
            SpeedSlider.Minimum,
            SpeedSlider.Maximum);
        SpeedValueText.Text = $"{SpeedSlider.Value:0}";
        _speedInputIsValid = true;
        SpeedValidationText.Text = string.Empty;
        e.Handled = true;
    }

    private void UpdatePlaylistCount()
    {
        PlaylistCountText.Text = $"{_playlist.Count} {(_playlist.Count == 1 ? "image" : "images")}";
    }

    private void SetImage(PlaylistImage image)
    {
        var preview = new BitmapImage();
        preview.BeginInit();
        preview.UriSource = new Uri(image.Path);
        preview.CacheOption = BitmapCacheOption.OnLoad;
        preview.EndInit();
        preview.Freeze();

        PreviewImage.Source = preview;
        ImageNameText.Text = image.Name;
        ImageDetailsText.Text = image.Dimensions;
        _imagePath = image.Path;
    }

    private void ShowImageLoadError(PlaylistImage image, string error)
    {
        _imagePath = null;
        PreviewImage.Source = null;
        ImageNameText.Text = image.Name;
        ImageDetailsText.Text = "Unable to load image";
        MessageBox.Show(this, $"The selected image could not be opened.\n\n{error}",
            "Unable to open image", MessageBoxButton.OK, MessageBoxImage.Error);
    }

    private sealed record PlaylistImage(string Path, string Name, int PixelWidth, int PixelHeight)
    {
        public string Dimensions => $"{PixelWidth:N0} × {PixelHeight:N0} px";
    }
}
