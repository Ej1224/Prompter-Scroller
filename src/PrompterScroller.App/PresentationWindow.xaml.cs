using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PrompterScroller.Core;

namespace PrompterScroller.App;

public partial class PresentationWindow : Window
{
    private const double ManualScrollStep = 60;
    private const double SpeedStep = 5;

    private readonly DispatcherTimer _scrollTimer;
    private double _speedPixelsPerSecond;
    private WindowState _previousWindowState;
    private WindowStyle _previousWindowStyle;
    private bool _isFullscreen;

    public PresentationWindow(PrompterSession session)
    {
        InitializeComponent();
        _speedPixelsPerSecond = session.SpeedPixelsPerSecond;

        var image = new BitmapImage();
        image.BeginInit();
        image.UriSource = new Uri(session.ImagePath);
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.EndInit();
        image.Freeze();
        PromptImage.Source = image;

        _scrollTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(16)
        };
        _scrollTimer.Tick += ScrollTimer_Tick;
        Loaded += PresentationWindow_Loaded;
        Closed += PresentationWindow_Closed;
    }

    private void PresentationWindow_Loaded(object sender, RoutedEventArgs e)
    {
        UpdateImageWidth();
    }

    private void PresentationWindow_Closed(object? sender, EventArgs e)
    {
        _scrollTimer.Stop();
    }

    private void ScrollTimer_Tick(object? sender, EventArgs e)
    {
        var maxOffset = Math.Max(0, PromptScrollViewer.ExtentHeight - PromptScrollViewer.ViewportHeight);
        var nextOffset = PromptScrollViewer.VerticalOffset +
                         _speedPixelsPerSecond * _scrollTimer.Interval.TotalSeconds;
        PromptScrollViewer.ScrollToVerticalOffset(Math.Min(maxOffset, nextOffset));

        if (nextOffset >= maxOffset)
        {
            _scrollTimer.Stop();
        }
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Up || e.Key == Key.Down)
        {
            HandleArrowKey(e.Key, e.IsRepeat);
            e.Handled = true;
            return;
        }

        switch (e.Key)
        {
            case Key.Space:
                TogglePlayback();
                e.Handled = true;
                break;
            case Key.F:
            case Key.F11:
                ToggleFullscreen();
                e.Handled = true;
                break;
            case Key.Add:
            case Key.OemPlus:
                AdjustSpeed(SpeedStep);
                e.Handled = true;
                break;
            case Key.Subtract:
            case Key.OemMinus:
                AdjustSpeed(-SpeedStep);
                e.Handled = true;
                break;
            case Key.Escape:
                Close();
                e.Handled = true;
                break;
            case Key.Home:
                PromptScrollViewer.ScrollToTop();
                _scrollTimer.Start();
                e.Handled = true;
                break;
        }
    }

    private void HandleArrowKey(Key key, bool isRepeat)
    {
        if (isRepeat)
        {
            ScrollManually(key == Key.Up ? -ManualScrollStep : ManualScrollStep);
            return;
        }

        TogglePlayback();
    }

    private void ScrollManually(double offset)
    {
        PromptScrollViewer.ScrollToVerticalOffset(PromptScrollViewer.VerticalOffset + offset);
    }

    private void AdjustSpeed(double adjustment)
    {
        _speedPixelsPerSecond = Math.Clamp(
            _speedPixelsPerSecond + adjustment,
            PrompterSession.MinimumSpeed,
            PrompterSession.MaximumSpeed);
    }

    private void PromptScrollViewer_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateImageWidth();
    }

    private void UpdateImageWidth()
    {
        if (PromptScrollViewer.ViewportWidth > 0)
        {
            PromptImage.Width = PromptScrollViewer.ViewportWidth;
        }
    }

    private void TogglePlayback()
    {
        if (_scrollTimer.IsEnabled)
        {
            _scrollTimer.Stop();
            return;
        }

        var maxOffset = Math.Max(0, PromptScrollViewer.ExtentHeight - PromptScrollViewer.ViewportHeight);
        if (PromptScrollViewer.VerticalOffset >= maxOffset)
        {
            PromptScrollViewer.ScrollToTop();
        }

        _scrollTimer.Start();
    }

    private void ToggleFullscreen()
    {
        if (_isFullscreen)
        {
            WindowStyle = _previousWindowStyle;
            WindowState = _previousWindowState;
            _isFullscreen = false;
            return;
        }

        _previousWindowState = WindowState;
        _previousWindowStyle = WindowStyle;
        WindowStyle = WindowStyle.None;
        WindowState = WindowState.Maximized;
        _isFullscreen = true;
    }
}
