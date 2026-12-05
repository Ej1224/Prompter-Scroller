using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PrompterScroller.Core;

namespace PrompterScroller.App;

public partial class PresentationWindow : Window
{
    private const double SpeedStep = 5;

    private readonly DispatcherTimer _scrollTimer;
    private double _speedPixelsPerSecond;
    private int _scrollDirection = 1;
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
        StateChanged += PresentationWindow_StateChanged;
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

    private void PresentationWindow_StateChanged(object? sender, EventArgs e)
    {
        if (WindowState != WindowState.Minimized)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                PromptScrollViewer.UpdateLayout();
                UpdateImageWidth();
            }));
        }
    }

    private void ScrollTimer_Tick(object? sender, EventArgs e)
    {
        var maxOffset = Math.Max(0, PromptScrollViewer.ExtentHeight - PromptScrollViewer.ViewportHeight);
        var nextOffset = PromptScrollViewer.VerticalOffset +
                         _scrollDirection * _speedPixelsPerSecond * _scrollTimer.Interval.TotalSeconds;
        PromptScrollViewer.ScrollToVerticalOffset(Math.Clamp(nextOffset, 0, maxOffset));

        if ((_scrollDirection > 0 && nextOffset >= maxOffset) ||
            (_scrollDirection < 0 && nextOffset <= 0))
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
                _scrollDirection = 1;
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
            return;
        }

        TogglePlayback(key == Key.Up ? -1 : 1);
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

    private void TogglePlayback(int direction)
    {
        if (_scrollTimer.IsEnabled)
        {
            if (_scrollDirection == direction)
            {
                _scrollTimer.Stop();
            }
            else
            {
                _scrollDirection = direction;
            }

            return;
        }

        var maxOffset = Math.Max(0, PromptScrollViewer.ExtentHeight - PromptScrollViewer.ViewportHeight);
        _scrollDirection = direction;
        if (direction < 0 && PromptScrollViewer.VerticalOffset <= 0)
        {
            PromptScrollViewer.ScrollToBottom();
        }
        else if (direction > 0 && PromptScrollViewer.VerticalOffset >= maxOffset)
        {
            PromptScrollViewer.ScrollToTop();
        }

        _scrollTimer.Start();
    }

    internal void ToggleFullscreen()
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
