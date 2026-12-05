using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PrompterScroller.Core;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using FontFamily = System.Windows.Media.FontFamily;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace PrompterScroller.App;

public partial class PresentationWindow : Window
{
    private const double SpeedStep = 5;
    private const double TextFontScale = 2.375;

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

        if (session.ImagePath is { } imagePath)
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.UriSource = new Uri(imagePath);
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.EndInit();
            image.Freeze();
            PromptImage.Source = image;
        }
        else
        {
            Background = Brushes.White;
            PromptImage.Visibility = Visibility.Collapsed;
            PromptText.Text = session.TextContent;
            PromptText.FontFamily = new FontFamily(session.FontFamilyName);
            PromptText.FontWeight = session.IsBold ? FontWeights.Bold : FontWeights.Normal;
            PromptText.FontStyle = session.IsItalic ? FontStyles.Italic : FontStyles.Normal;
            PromptText.FontSize = session.FontSize * TextFontScale;
            PromptText.TextDecorations = session.IsUnderline
                ? TextDecorations.Underline
                : new TextDecorationCollection();
            PromptText.Foreground = new BrushConverter().ConvertFromString(session.TextColorHex) as Brush
                                    ?? Brushes.Black;
            PromptText.TextAlignment = session.TextAlignment switch
            {
                PromptTextAlignment.Left => System.Windows.TextAlignment.Left,
                PromptTextAlignment.Right => System.Windows.TextAlignment.Right,
                _ => System.Windows.TextAlignment.Center
            };
            PromptScrollViewer.Background = Brushes.Transparent;
                if (session.FormattedParagraphs is { Count: > 0 } formattedParagraphs)
                {
                    PromptText.Visibility = Visibility.Collapsed;
                    RenderFormattedParagraphs(formattedParagraphs, session);
                }
                else
                {
                    PromptText.Visibility = Visibility.Visible;
                }

            var backgroundBrush = session.UseDefaultBackgroundGradient
                ? CreateDefaultBackgroundGradient()
                : new BrushConverter().ConvertFromString(session.TextBackgroundColorHex) as Brush
                  ?? Brushes.White;
            PresentationBackgroundColor.Background = backgroundBrush;
            PresentationBackgroundColor.Visibility = Visibility.Visible;

        }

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

    private void RenderFormattedParagraphs(
        IReadOnlyList<PromptTextParagraph> paragraphs,
        PrompterSession session)
    {
        PromptTextContentPanel.Children.Clear();
        for (var paragraphIndex = 0; paragraphIndex < paragraphs.Count; paragraphIndex++)
        {
            var paragraph = paragraphs[paragraphIndex];
            var textBlock = new TextBlock
            {
                FontFamily = new FontFamily(session.FontFamilyName),
                FontSize = session.FontSize * TextFontScale,
                FontWeight = session.IsBold ? FontWeights.Bold : FontWeights.Normal,
                FontStyle = session.IsItalic ? FontStyles.Italic : FontStyles.Normal,
                Foreground = new BrushConverter().ConvertFromString(session.TextColorHex) as Brush
                            ?? Brushes.Black,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = paragraph.Alignment switch
                {
                    PromptTextAlignment.Left => System.Windows.TextAlignment.Left,
                    PromptTextAlignment.Right => System.Windows.TextAlignment.Right,
                    _ => System.Windows.TextAlignment.Center
                },
                Width = Math.Max(0, PromptScrollViewer.ViewportWidth - 96),
                Margin = new Thickness(48, paragraphIndex == 0 ? 42 : 0, 48,
                    paragraphIndex == paragraphs.Count - 1 ? 42 : 24)
            };

            foreach (var run in paragraph.Runs)
            {
                if (run.IsLineBreak)
                {
                    textBlock.Inlines.Add(new LineBreak());
                    continue;
                }

                var runForeground = new BrushConverter().ConvertFromString(run.ForegroundHex) as Brush
                                    ?? Brushes.Black;
                textBlock.Inlines.Add(new Run(run.Text)
                {
                    FontFamily = new FontFamily(run.FontFamilyName),
                    FontSize = run.FontSize * TextFontScale,
                    FontWeight = run.IsBold ? FontWeights.Bold : FontWeights.Normal,
                    FontStyle = run.IsItalic ? FontStyles.Italic : FontStyles.Normal,
                    TextDecorations = run.IsUnderline
                        ? TextDecorations.Underline
                        : new TextDecorationCollection(),
                    Foreground = runForeground
                });
            }

            if (paragraph.Runs.Count == 0)
            {
                textBlock.Inlines.Add(new Run(" "));
            }

            PromptTextContentPanel.Children.Add(textBlock);
        }

        PromptTextContentPanel.Visibility = Visibility.Visible;
    }

    internal static Brush CreateDefaultBackgroundGradient()
    {
        return new LinearGradientBrush(
            new GradientStopCollection
            {
                new(System.Windows.Media.Color.FromRgb(77, 190, 238), 0),
                new(System.Windows.Media.Color.FromRgb(204, 239, 255), 0.3),
                new(Colors.White, 0.5),
                new(System.Windows.Media.Color.FromRgb(204, 239, 255), 0.7),
                new(System.Windows.Media.Color.FromRgb(77, 190, 238), 1)
            },
            new System.Windows.Point(0, 0.5),
            new System.Windows.Point(1, 0.5));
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
            PromptText.Width = PromptScrollViewer.ViewportWidth;
            PromptTextContentPanel.Width = PromptScrollViewer.ViewportWidth;
            var paragraphWidth = Math.Max(0, PromptScrollViewer.ViewportWidth - 96);
            foreach (var textBlock in PromptTextContentPanel.Children.OfType<TextBlock>())
            {
                textBlock.Width = paragraphWidth;
            }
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
