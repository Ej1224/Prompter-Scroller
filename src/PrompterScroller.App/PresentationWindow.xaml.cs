using System.Diagnostics;
using System.IO;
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
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Point = System.Windows.Point;

namespace PrompterScroller.App;

public partial class PresentationWindow : Window
{
    private const double SpeedStep = 5;
    private const double TextFontScale = 2.375;
    private const double MouseAutoScrollDeadZone = 1;
    private const double MouseAutoScrollMaximumSpeed = 10000;

    private readonly PrompterSession? _textSession;
    private readonly SpeedWindow _speedWindow;
    private double _speedPixelsPerSecond;
    private double _mouseAutoScrollSpeed;
    private double _mouseAutoScrollAnchorY;
    private long _lastScrollTickTimestamp;
    private int _scrollDirection = 1;
    private bool _isScrolling;
    private bool _isMouseAutoScrollActive;
    private WindowState _previousWindowState;
    private WindowStyle _previousWindowStyle;
    private bool _isFullscreen;

    public PresentationWindow(PrompterSession session)
    {
        InitializeComponent();
        _speedPixelsPerSecond = session.SpeedPixelsPerSecond;
        _textSession = session.ImagePath is null ? session : null;
        _speedWindow = new SpeedWindow();

        if (session.ImagePath is { } imagePath)
        {
            PromptImage.Source = LoadPromptImage(imagePath);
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
            var textMargins = session.TextMargins ?? new PromptTextMargins();
            PromptText.Padding = new Thickness(
                textMargins.Left, textMargins.Top, textMargins.Right, textMargins.Bottom);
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

        Loaded += PresentationWindow_Loaded;
        StateChanged += PresentationWindow_StateChanged;
        Closed += PresentationWindow_Closed;
    }

    private void PresentationWindow_Loaded(object sender, RoutedEventArgs e)
    {
        UpdateImageWidth();
        _speedWindow.Owner = this;
    }

    private void PresentationWindow_Closed(object? sender, EventArgs e)
    {
        StopScrollAnimation();
        StopMouseAutoScroll();
    }

    public void UpdateImagePrompt(string imagePath)
    {
        if (_textSession is not null)
        {
            return;
        }

        PromptImage.Source = LoadPromptImage(imagePath);
        PromptScrollViewer.UpdateLayout();
        PromptScrollViewer.ScrollToVerticalOffset(0);
        UpdateImageWidth();
    }

    public void UpdateTextPrompt(
        string text,
        IReadOnlyList<PromptTextParagraph> paragraphs,
        PromptTextMargins margins)
    {
        if (_textSession is null)
        {
            return;
        }

        var scrollOffset = PromptScrollViewer.VerticalOffset;
        PromptText.Text = text;
        PromptText.Padding = new Thickness(margins.Left, margins.Top, margins.Right, margins.Bottom);
        if (paragraphs.Count > 0)
        {
            PromptText.Visibility = Visibility.Collapsed;
            RenderFormattedParagraphs(paragraphs, _textSession, margins);
        }
        else
        {
            PromptTextContentPanel.Children.Clear();
            PromptTextContentPanel.Visibility = Visibility.Collapsed;
            PromptText.Visibility = Visibility.Visible;
        }

        PromptScrollViewer.UpdateLayout();
        var maxOffset = Math.Max(0, PromptScrollViewer.ExtentHeight - PromptScrollViewer.ViewportHeight);
        PromptScrollViewer.ScrollToVerticalOffset(Math.Clamp(scrollOffset, 0, maxOffset));
    }

    public void ReturnToPresentation()
    {
        Show();
        Activate();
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
        PrompterSession session,
        PromptTextMargins? textMargins = null)
    {
        var margins = textMargins ?? session.TextMargins ?? new PromptTextMargins();
        PromptTextContentPanel.Children.Clear();
        for (var paragraphIndex = 0; paragraphIndex < paragraphs.Count; paragraphIndex++)
        {
            PromptTextContentPanel.Children.Add(CreateFormattedParagraphBlock(
                paragraphs[paragraphIndex],
                session,
                PromptScrollViewer.ViewportWidth,
                paragraphIndex,
                paragraphs.Count,
                margins));
        }

        PromptTextContentPanel.Visibility = Visibility.Visible;
    }

    internal static BitmapSource RenderTextAsImage(PrompterSession session, Window owner)
    {
        var screen = System.Windows.Forms.Screen.FromHandle(
            new System.Windows.Interop.WindowInteropHelper(owner).Handle);
        var dpiScale = VisualTreeHelper.GetDpi(owner).DpiScaleX;
        var imageWidth = screen.WorkingArea.Width / dpiScale;
        var paragraphs = session.FormattedParagraphs;
        if (paragraphs is null || paragraphs.Count == 0)
        {
            paragraphs =
            [
                new PromptTextParagraph(
                    session.TextAlignment,
                    [new PromptTextRun(
                        session.TextContent ?? string.Empty,
                        session.FontFamilyName,
                        session.FontSize,
                        session.IsBold,
                        session.IsItalic,
                        session.IsUnderline,
                        session.TextColorHex)])
            ];
        }

        var content = new StackPanel { Width = imageWidth };
        for (var paragraphIndex = 0; paragraphIndex < paragraphs.Count; paragraphIndex++)
        {
            content.Children.Add(CreateFormattedParagraphBlock(
                paragraphs[paragraphIndex],
                session,
                imageWidth,
                paragraphIndex,
                paragraphs.Count,
                session.TextMargins ?? new PromptTextMargins()));
        }

        var background = session.UseDefaultBackgroundGradient
            ? CreateDefaultBackgroundGradient()
            : new BrushConverter().ConvertFromString(session.TextBackgroundColorHex) as Brush
              ?? Brushes.White;
        var imageRoot = new Border
        {
            Width = imageWidth,
            Background = background,
            Child = content
        };
        imageRoot.Measure(new System.Windows.Size(imageWidth, double.PositiveInfinity));
        var imageHeight = Math.Ceiling(imageRoot.DesiredSize.Height);
        if (!double.IsFinite(imageHeight) || imageHeight <= 0 || imageHeight > int.MaxValue)
        {
            throw new InvalidOperationException("The text is too large to export as a single image.");
        }

        imageRoot.Arrange(new Rect(0, 0, imageWidth, imageHeight));
        imageRoot.UpdateLayout();

        var bitmap = new RenderTargetBitmap(
            (int)Math.Ceiling(imageWidth * dpiScale),
            (int)Math.Ceiling(imageHeight * dpiScale),
            96 * dpiScale,
            96 * dpiScale,
            PixelFormats.Pbgra32);
        bitmap.Render(imageRoot);
        bitmap.Freeze();
        return bitmap;
    }

    internal static string? SaveTextAsImage(PrompterSession session, Window owner)
    {
        var image = RenderTextAsImage(session, owner);
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Save teleprompter text as an image",
            Filter = "PNG image (*.png)|*.png",
            DefaultExt = ".png",
            AddExtension = true,
            FileName = "Teleprompter.png",
            OverwritePrompt = true,
            CheckPathExists = true
        };

        if (dialog.ShowDialog(owner) != true)
        {
            return null;
        }

        var imagePath = dialog.FileName;
        if (!string.Equals(Path.GetExtension(imagePath), ".png", StringComparison.OrdinalIgnoreCase))
        {
            imagePath = Path.ChangeExtension(imagePath, ".png");
        }

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using (var output = File.Create(imagePath))
        {
            encoder.Save(output);
        }

        return imagePath;
    }

    private static TextBlock CreateFormattedParagraphBlock(
        PromptTextParagraph paragraph,
        PrompterSession session,
        double containerWidth,
        int paragraphIndex,
        int paragraphCount,
        PromptTextMargins margins)
    {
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
            Width = Math.Max(0, containerWidth - margins.Left - margins.Right),
            Margin = new Thickness(
                margins.Left,
                paragraphIndex == 0 ? margins.Top : 0,
                margins.Right,
                paragraphIndex == paragraphCount - 1 ? margins.Bottom : 24)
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

        return textBlock;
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

    private void ScrollFrame(object? sender, EventArgs e)
    {
        var currentTimestamp = Stopwatch.GetTimestamp();
        var elapsedSeconds = Stopwatch.GetElapsedTime(_lastScrollTickTimestamp, currentTimestamp).TotalSeconds;
        _lastScrollTickTimestamp = currentTimestamp;

        var maxOffset = Math.Max(0, PromptScrollViewer.ExtentHeight - PromptScrollViewer.ViewportHeight);
        var speed = _isMouseAutoScrollActive ? _mouseAutoScrollSpeed : _speedPixelsPerSecond;
        var nextOffset = PromptScrollViewer.VerticalOffset +
                         _scrollDirection * speed * elapsedSeconds;
        PromptScrollViewer.ScrollToVerticalOffset(Math.Clamp(nextOffset, 0, maxOffset));

        if ((_scrollDirection > 0 && nextOffset >= maxOffset) ||
            (_scrollDirection < 0 && nextOffset <= 0))
        {
            StopScrollAnimation();
        }
    }

    private void Window_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Middle)
        {
            if (_isMouseAutoScrollActive)
            {
                StopMouseAutoScroll();
            }
            else
            {
                StartMouseAutoScroll(e.GetPosition(PromptScrollViewer));
            }

            e.Handled = true;
        }
        else if (_isMouseAutoScrollActive)
        {
            StopMouseAutoScroll();
        }
    }

    private void Window_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!_isMouseAutoScrollActive)
        {
            return;
        }

        var position = e.GetPosition(PromptScrollViewer);
        var distance = position.Y - _mouseAutoScrollAnchorY;
        if (Math.Abs(distance) <= MouseAutoScrollDeadZone)
        {
            _mouseAutoScrollSpeed = 0;
            MouseAutoScrollIndicatorGlyph.Text = "↕";
            StopScrollAnimation();
            return;
        }

        _scrollDirection = distance < 0 ? -1 : 1;
        var availableDistance = _scrollDirection < 0
            ? _mouseAutoScrollAnchorY
            : PromptScrollViewer.ViewportHeight - _mouseAutoScrollAnchorY;
        var rampDistance = Math.Max(1, availableDistance - MouseAutoScrollDeadZone);
        var progress = Math.Clamp(
            (Math.Abs(distance) - MouseAutoScrollDeadZone) / rampDistance,
            0,
            1);
        _mouseAutoScrollSpeed = MouseAutoScrollMaximumSpeed * progress * progress;
        MouseAutoScrollIndicatorGlyph.Text = _scrollDirection < 0 ? "↑" : "↓";
        var maxOffset = Math.Max(0, PromptScrollViewer.ExtentHeight - PromptScrollViewer.ViewportHeight);
        if ((_scrollDirection < 0 && PromptScrollViewer.VerticalOffset <= 0) ||
            (_scrollDirection > 0 && PromptScrollViewer.VerticalOffset >= maxOffset))
        {
            StopScrollAnimation();
        }
        else if (!_isScrolling)
        {
            StartScrollAnimation();
        }
    }

    private void StartMouseAutoScroll(Point position)
    {
        _isMouseAutoScrollActive = true;
        StopScrollAnimation();
        _mouseAutoScrollAnchorY = position.Y;
        MouseAutoScrollIndicatorGlyph.Text = "↕";
        var overlayPosition = Mouse.GetPosition(MouseAutoScrollOverlay);
        Canvas.SetLeft(MouseAutoScrollIndicator, overlayPosition.X - MouseAutoScrollIndicator.Width / 2);
        Canvas.SetTop(MouseAutoScrollIndicator, overlayPosition.Y - MouseAutoScrollIndicator.Height / 2);
        MouseAutoScrollIndicator.Visibility = Visibility.Visible;
        Cursor = System.Windows.Input.Cursors.ScrollAll;
    }

    private void StopMouseAutoScroll()
    {
        _isMouseAutoScrollActive = false;
        _mouseAutoScrollSpeed = 0;
        StopScrollAnimation();
        MouseAutoScrollIndicator.Visibility = Visibility.Collapsed;
        Cursor = null;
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
                StartScrollAnimation();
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
        var updatedSpeed = Math.Clamp(
            _speedPixelsPerSecond + adjustment,
            PrompterSession.MinimumSpeed,
            PrompterSession.MaximumSpeed);
        if (updatedSpeed == _speedPixelsPerSecond)
        {
            return;
        }

        _speedPixelsPerSecond = updatedSpeed;
        _speedWindow.ShowSpeed(_speedPixelsPerSecond);
    }

    private void PromptScrollViewer_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateImageWidth();
    }

    private static BitmapImage LoadPromptImage(string imagePath)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.UriSource = new Uri(imagePath);
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.EndInit();
        image.Freeze();
        return image;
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
        if (_isScrolling)
        {
            if (_scrollDirection == direction)
            {
                StopScrollAnimation();
            }
            else
            {
                _scrollDirection = direction;
            }

            return;
        }

        var maxOffset = Math.Max(0, PromptScrollViewer.ExtentHeight - PromptScrollViewer.ViewportHeight);
        _scrollDirection = direction;
        if ((direction < 0 && PromptScrollViewer.VerticalOffset <= 0) ||
            (direction > 0 && PromptScrollViewer.VerticalOffset >= maxOffset))
        {
            return;
        }

        StartScrollAnimation();
    }

    private void StartScrollAnimation()
    {
        if (_isScrolling)
        {
            return;
        }

        _lastScrollTickTimestamp = Stopwatch.GetTimestamp();
        _isScrolling = true;
        CompositionTarget.Rendering += ScrollFrame;
    }

    private void StopScrollAnimation()
    {
        if (!_isScrolling)
        {
            return;
        }

        _isScrolling = false;
        CompositionTarget.Rendering -= ScrollFrame;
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
