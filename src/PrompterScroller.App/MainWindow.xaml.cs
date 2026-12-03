using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using PrompterScroller.Core;

namespace PrompterScroller.App;

public partial class MainWindow : Window
{
    private string? _imagePath;

    public MainWindow()
    {
        InitializeComponent();
        SpeedValueText.Text = $"{SpeedSlider.Value:0} px/sec";
    }

    private void BrowseButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Choose a prompt image",
            Filter = "Image files|*.jpg;*.jpeg;*.png;*.gif;*.bmp;*.tif;*.tiff|All files|*.*",
            CheckFileExists = true
        };

        if (dialog.ShowDialog(this) == true)
        {
            try
            {
                SetImage(dialog.FileName);
            }
            catch (IOException exception)
            {
                MessageBox.Show(this, $"The image could not be opened.\n\n{exception.Message}",
                    "Unable to open image", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            catch (FileFormatException exception)
            {
                MessageBox.Show(this, $"This file is not a readable image.\n\n{exception.Message}",
                    "Unable to open image", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            catch (NotSupportedException exception)
            {
                MessageBox.Show(this, exception.Message, "Unsupported image",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }

    private void StartButton_Click(object sender, RoutedEventArgs e)
    {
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
        if (SpeedValueText is not null && SpeedSlider is not null)
        {
            SpeedValueText.Text = $"{SpeedSlider.Value:0} px/sec";
        }
    }

    private void SetImage(string path)
    {
        var fullPath = Path.GetFullPath(path);
        var decoder = BitmapDecoder.Create(
            new Uri(fullPath),
            BitmapCreateOptions.PreservePixelFormat,
            BitmapCacheOption.OnLoad);
        var frame = decoder.Frames[0];
        var preview = new BitmapImage();
        preview.BeginInit();
        preview.UriSource = new Uri(fullPath);
        preview.CacheOption = BitmapCacheOption.OnLoad;
        preview.EndInit();
        preview.Freeze();

        PreviewImage.Source = preview;
        ImageNameText.Text = Path.GetFileName(fullPath);
        ImageDetailsText.Text = $"{frame.PixelWidth:N0} × {frame.PixelHeight:N0} px";
        _imagePath = fullPath;
    }
}
