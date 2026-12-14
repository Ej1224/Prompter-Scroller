using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using PrompterScroller.Core;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using DrawingColor = System.Drawing.Color;
using FontFamily = System.Windows.Media.FontFamily;
using MessageBox = System.Windows.MessageBox;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Point = System.Windows.Point;
using Polygon = System.Windows.Shapes.Polygon;
using ShapeLine = System.Windows.Shapes.Line;
using WinForms = System.Windows.Forms;

namespace PrompterScroller.App;

public partial class MainWindow : Window
{
    private const double SpeedWheelStep = 5;
    private const double PresentationFontScale = 2.375;
    private const double MaximumPromptMargin = 160;
    private const double MaximumBottomPromptMargin = 280;
    private static readonly double[] PromptFontSizes = [8, 9, 10, 11, 12, 14, 16, 18, 20, 24, 28, 36, 48, 60, 72];

    private readonly ObservableCollection<PlaylistImage> _playlist = [];
    private PromptTextMargins _promptTextMargins = new();
    private string _promptTextColorHex = "#000000";
    private string _promptBackgroundColorHex = "#FFFFFF";
    private double _promptFontSize = 60;
    private bool _updatingFormattingControls;
    private bool _promptBackgroundUsesGradient = true;
    private bool _draggingEndMargin;
    private string? _imagePath;
    private PresentationWindow? _activePresentation;
    private bool _speedInputIsValid = true;

    public MainWindow()
    {
        InitializeComponent();
        SpeedValueText.Text = $"{SpeedSlider.Value:0}";
        PlaylistListBox.ItemsSource = _playlist;
        PromptFontFamilyComboBox.ItemsSource = Fonts.SystemFontFamilies
            .Select(fontFamily => fontFamily.Source)
            .OrderBy(fontFamilyName => fontFamilyName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        PromptFontSizeComboBox.ItemsSource = PromptFontSizes;
        PromptFontFamilyComboBox.SelectedItem = "Georgia";
        PromptFontSizeComboBox.SelectedItem = 60d;
        BoldStyleButton.IsChecked = true;
        PromptTextAlignmentComboBox.SelectedIndex = 1;
        UpdateBackgroundOption();
        UpdateColorSwatches();
        InitializePromptEditorDefaults();
        UpdatePromptMargins();
    }

    private void InitializePromptEditorDefaults()
    {
        var document = PromptTextBox.Document;
        document.FontFamily = new FontFamily("Georgia");
        document.FontSize = _promptFontSize;
        document.FontWeight = FontWeights.Bold;
        document.FontStyle = FontStyles.Normal;
        document.Foreground = new SolidColorBrush(ParseColor(_promptTextColorHex));
        document.TextAlignment = TextAlignment.Center;
    }

    private void SettingsMenuButton_Click(object sender, RoutedEventArgs e)
    {
        var isVisible = PresentationSettingsPanel.Visibility != Visibility.Visible;
        PresentationSettingsPanel.Visibility = isVisible ? Visibility.Visible : Visibility.Collapsed;
        SettingsMenuButton.ToolTip = isVisible
            ? "Hide presentation settings"
            : "Show presentation settings";
    }

    private void ImagePromptToggleButton_Click(object sender, RoutedEventArgs e)
    {
        var collapseImagePrompt = ImagePromptPanel.Visibility == Visibility.Visible;
        ImagePromptPanel.Visibility = collapseImagePrompt ? Visibility.Collapsed : Visibility.Visible;
        ImagePromptColumn.Width = collapseImagePrompt
            ? new GridLength(0)
            : new GridLength(0.95, GridUnitType.Star);
        TeleprompterColumn.Width = collapseImagePrompt
            ? new GridLength(1, GridUnitType.Star)
            : new GridLength(1.05, GridUnitType.Star);
        ImagePromptToggleLabel.Text = collapseImagePrompt ? "Show playlist" : "Hide playlist";
        ImagePromptToggleArrow.Text = collapseImagePrompt ? "←" : "→";
        ImagePromptToggleButton.ToolTip = collapseImagePrompt
            ? "Show playlist"
            : "Hide playlist";
        AutomationProperties.SetName(
            ImagePromptToggleButton,
            collapseImagePrompt ? "Show playlist" : "Hide playlist");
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

    private void StartImageButton_Click(object sender, RoutedEventArgs e)
    {
        if (!ValidateSpeedInput())
        {
            return;
        }

        var imagePath = _imagePath;
        if (imagePath is null)
        {
            MessageBox.Show(this, "Choose an image before starting the presentation.",
                "No image selected", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        StartPresentation(() => PrompterSession.Create(imagePath, SpeedSlider.Value));
    }

    private void StartTextButton_Click(object sender, RoutedEventArgs e)
    {
        if (!ValidateSpeedInput())
        {
            return;
        }

        var textContent = GetPromptText();
        if (string.IsNullOrWhiteSpace(textContent))
        {
            MessageBox.Show(this, "Enter some text before starting the presentation.",
                "No prompt text", MessageBoxButton.OK, MessageBoxImage.Information);
            PromptTextBox.Focus();
            return;
        }

        StartPresentation(() => CreateTextSession(textContent));
    }

    private void ExportTextButton_Click(object sender, RoutedEventArgs e)
    {
        var textContent = GetPromptText();
        if (string.IsNullOrWhiteSpace(textContent))
        {
            MessageBox.Show(this, "Enter some text before exporting it to the playlist.",
                "No prompt text", MessageBoxButton.OK, MessageBoxImage.Information);
            PromptTextBox.Focus();
            return;
        }

        try
        {
            var imagePath = PresentationWindow.SaveTextAsImage(CreateTextSession(textContent), this);
            if (imagePath is not null)
            {
                AddExportedImageToPlaylist(imagePath);
            }
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or InvalidOperationException or
            ArgumentException or NotSupportedException or FileFormatException)
        {
            MessageBox.Show(this, exception.Message, "Unable to export prompt image",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private PrompterSession CreateTextSession(string textContent)
    {
        var fontFamilyName = PromptFontFamilyComboBox.SelectedItem as string ?? "Georgia";
        return PrompterSession.CreateText(
            textContent,
            SpeedSlider.Value,
            fontFamilyName,
            BoldStyleButton.IsChecked == true,
            ItalicStyleButton.IsChecked == true,
            UnderlineStyleButton.IsChecked == true,
            _promptTextColorHex,
            _promptBackgroundColorHex,
            _promptBackgroundUsesGradient,
            GetSelectedTextAlignment(),
            GetSelectedFontSize(),
            GetFormattedPromptParagraphs(),
            GetPromptTextMargins());
    }

    private bool ValidateSpeedInput()
    {
        if (_speedInputIsValid)
        {
            return true;
        }

        MessageBox.Show(this, "Enter a whole number between 10 and 600 for the scroll speed.",
            "Invalid scroll speed", MessageBoxButton.OK, MessageBoxImage.Warning);
        SpeedValueText.Focus();
        return false;
    }

    private void StartPresentation(Func<PrompterSession> createSession)
    {
        try
        {
            var session = createSession();
            var presentation = new PresentationWindow(session);
            _activePresentation = presentation;
            presentation.Closed += Presentation_Closed;
            ReturnToPresentationButton.Visibility = Visibility.Visible;
            presentation.ToggleFullscreen();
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

    private void Presentation_Closed(object? sender, EventArgs e)
    {
        if (ReferenceEquals(sender, _activePresentation))
        {
            _activePresentation = null;
            ReturnToPresentationButton.Visibility = Visibility.Collapsed;
        }
    }

    private void ReturnToPresentationButton_Click(object sender, RoutedEventArgs e)
    {
        _activePresentation?.ReturnToPresentation();
    }

    private void PromptFontFamilyComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_updatingFormattingControls && PromptFontFamilyComboBox.SelectedItem is string fontFamilyName)
        {
            ApplySelectedTextProperty(
                System.Windows.Documents.TextElement.FontFamilyProperty,
                new FontFamily(fontFamilyName));
        }
    }

    private void PromptFontSizeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_updatingFormattingControls && PromptFontSizeComboBox.SelectedItem is double fontSize)
        {
            _promptFontSize = fontSize;
            ApplySelectedTextProperty(System.Windows.Documents.TextElement.FontSizeProperty, fontSize);
        }
    }

    private void PromptFontSizeComboBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            CommitPromptFontSize();
        }
    }

    private void PromptFontSizeComboBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        CommitPromptFontSize();
    }

    private void CommitPromptFontSize()
    {
        if (double.TryParse(
                PromptFontSizeComboBox.Text,
                NumberStyles.Float,
                CultureInfo.CurrentCulture,
                out var fontSize) &&
            double.IsFinite(fontSize) &&
            fontSize >= PrompterSession.MinimumFontSize &&
            fontSize <= PrompterSession.MaximumFontSize)
        {
            _promptFontSize = fontSize;
            PromptFontSizeComboBox.SelectedItem = PromptFontSizes.Contains(fontSize) ? fontSize : null;
            PromptFontSizeComboBox.Text = fontSize.ToString("0.##", CultureInfo.CurrentCulture);
            ApplySelectedTextProperty(System.Windows.Documents.TextElement.FontSizeProperty, fontSize);
            return;
        }

        PromptFontSizeComboBox.SelectedItem = PromptFontSizes.Contains(_promptFontSize)
            ? _promptFontSize
            : null;
        PromptFontSizeComboBox.Text = _promptFontSize.ToString("0.##", CultureInfo.CurrentCulture);
    }

    private void FontSizeAdjustButton_Click(object sender, RoutedEventArgs e)
    {
        var adjustment = ReferenceEquals(sender, IncreaseFontSizeButton) ? 1 : -1;
        var currentFontSize = GetSelectedFontSize();
        var targetIndex = adjustment > 0
            ? Array.FindIndex(PromptFontSizes, fontSize => fontSize > currentFontSize)
            : Array.FindLastIndex(PromptFontSizes, fontSize => fontSize < currentFontSize);
        targetIndex = targetIndex < 0
            ? adjustment > 0 ? PromptFontSizes.Length - 1 : 0
            : targetIndex;
        PromptFontSizeComboBox.SelectedItem = PromptFontSizes[targetIndex];
    }

    private void PromptTextColorPickerButton_Click(object sender, RoutedEventArgs e)
    {
        var color = ShowColorPicker(_promptTextColorHex);
        if (color is null)
        {
            return;
        }

        _promptTextColorHex = color;
        UpdateColorSwatches();
        ApplySelectedTextProperty(
            System.Windows.Documents.TextElement.ForegroundProperty,
            new SolidColorBrush(ParseColor(_promptTextColorHex)));
    }

    private void PromptBackgroundColorPickerButton_Click(object sender, RoutedEventArgs e)
    {
        var color = ShowColorPicker(_promptBackgroundColorHex);
        if (color is null)
        {
            return;
        }

        _promptBackgroundColorHex = color;
        _promptBackgroundUsesGradient = false;
        UpdateColorSwatches();
        UpdateBackgroundOption();
    }

    private void UseGradientBackgroundButton_Click(object sender, RoutedEventArgs e)
    {
        _promptBackgroundUsesGradient = true;
        UpdateColorSwatches();
        UpdateBackgroundOption();
    }

    private void UpdateBackgroundOption()
    {
        if (PromptBackgroundColorPickerButton is null || TextEditorPreviewBorder is null)
        {
            return;
        }

        UseGradientBackgroundButton.Visibility = _promptBackgroundUsesGradient
            ? Visibility.Collapsed
            : Visibility.Visible;
        TextEditorPreviewBorder.Background = _promptBackgroundUsesGradient
            ? PresentationWindow.CreateDefaultBackgroundGradient()
            : new SolidColorBrush(ParseColor(_promptBackgroundColorHex));
    }

    private void UpdateColorSwatches()
    {
        if (PromptTextColorSwatch is null || PromptBackgroundColorSwatch is null)
        {
            return;
        }

        PromptTextColorSwatch.Background = new SolidColorBrush(ParseColor(_promptTextColorHex));
        PromptBackgroundColorSwatch.Background = _promptBackgroundUsesGradient
            ? PresentationWindow.CreateDefaultBackgroundGradient()
            : new SolidColorBrush(ParseColor(_promptBackgroundColorHex));
    }

    private static string? ShowColorPicker(string currentColorHex)
    {
        using var dialog = new WinForms.ColorDialog
        {
            Color = DrawingColor.FromArgb(
                ParseColorChannel(currentColorHex, 1),
                ParseColorChannel(currentColorHex, 3),
                ParseColorChannel(currentColorHex, 5)),
            FullOpen = true
        };

        if (dialog.ShowDialog() != WinForms.DialogResult.OK)
        {
            return null;
        }

        return $"#{dialog.Color.R:X2}{dialog.Color.G:X2}{dialog.Color.B:X2}";
    }

    private static Color ParseColor(string colorHex)
    {
        return Color.FromRgb(
            ParseColorChannel(colorHex, 1),
            ParseColorChannel(colorHex, 3),
            ParseColorChannel(colorHex, 5));
    }

    private static byte ParseColorChannel(string colorHex, int startIndex)
    {
        return byte.Parse(
            colorHex.AsSpan(startIndex, 2),
            NumberStyles.HexNumber,
            CultureInfo.InvariantCulture);
    }

    private void PromptTextStyle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_updatingFormattingControls || PromptTextBox.Selection.IsEmpty)
        {
            return;
        }

        if (ReferenceEquals(sender, BoldStyleButton))
        {
            ApplySelectedTextProperty(
                System.Windows.Documents.TextElement.FontWeightProperty,
                BoldStyleButton.IsChecked == true ? FontWeights.Bold : FontWeights.Normal);
        }
        else if (ReferenceEquals(sender, ItalicStyleButton))
        {
            ApplySelectedTextProperty(
                System.Windows.Documents.TextElement.FontStyleProperty,
                ItalicStyleButton.IsChecked == true ? FontStyles.Italic : FontStyles.Normal);
        }
        else if (ReferenceEquals(sender, UnderlineStyleButton))
        {
            ApplySelectedTextProperty(
                System.Windows.Documents.Inline.TextDecorationsProperty,
                UnderlineStyleButton.IsChecked == true
                    ? TextDecorations.Underline
                    : new TextDecorationCollection());
        }
    }

    private void ApplySelectedTextProperty(DependencyProperty property, object value)
    {
        if (!_updatingFormattingControls && !PromptTextBox.Selection.IsEmpty)
        {
            PromptTextBox.Selection.ApplyPropertyValue(property, value);
        }
    }

    private void PromptTextBox_SelectionChanged(object sender, RoutedEventArgs e)
    {
        var selection = PromptTextBox.Selection;
        if (selection.IsEmpty)
        {
            return;
        }

        _updatingFormattingControls = true;
        try
        {
            var fontFamily = selection.GetPropertyValue(System.Windows.Documents.TextElement.FontFamilyProperty);
            if (fontFamily is FontFamily selectedFontFamily)
            {
                PromptFontFamilyComboBox.SelectedItem = selectedFontFamily.Source;
            }

            var fontSize = selection.GetPropertyValue(System.Windows.Documents.TextElement.FontSizeProperty);
            if (fontSize is double selectedFontSize)
            {
                _promptFontSize = selectedFontSize;
                PromptFontSizeComboBox.SelectedItem = PromptFontSizes.Contains(selectedFontSize)
                    ? selectedFontSize
                    : null;
                PromptFontSizeComboBox.Text = selectedFontSize.ToString("0.##", CultureInfo.CurrentCulture);
            }

            SetToggleFromSelection(
                BoldStyleButton,
                selection.GetPropertyValue(System.Windows.Documents.TextElement.FontWeightProperty),
                FontWeights.Bold);
            SetToggleFromSelection(
                ItalicStyleButton,
                selection.GetPropertyValue(System.Windows.Documents.TextElement.FontStyleProperty),
                FontStyles.Italic);

            var decorations = selection.GetPropertyValue(System.Windows.Documents.Inline.TextDecorationsProperty);
            UnderlineStyleButton.IsChecked = decorations == DependencyProperty.UnsetValue
                ? null
                : decorations is TextDecorationCollection textDecorations && textDecorations.Count > 0;

            var foreground = selection.GetPropertyValue(System.Windows.Documents.TextElement.ForegroundProperty);
            if (foreground is SolidColorBrush textBrush)
            {
                _promptTextColorHex = $"#{textBrush.Color.R:X2}{textBrush.Color.G:X2}{textBrush.Color.B:X2}";
                UpdateColorSwatches();
            }

            var alignment = selection.GetPropertyValue(System.Windows.Documents.Paragraph.TextAlignmentProperty);
            if (alignment is TextAlignment selectedAlignment)
            {
                PromptTextAlignmentComboBox.SelectedItem = selectedAlignment switch
                {
                    TextAlignment.Left => PromptTextAlignmentComboBox.Items[0],
                    TextAlignment.Right => PromptTextAlignmentComboBox.Items[2],
                    _ => PromptTextAlignmentComboBox.Items[1]
                };
            }
        }
        finally
        {
            _updatingFormattingControls = false;
        }
    }

    private static void SetToggleFromSelection(ToggleButton button, object value, object activeValue)
    {
        button.IsChecked = value == DependencyProperty.UnsetValue ? null : Equals(value, activeValue);
    }

    private void PromptTextAlignmentComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updatingFormattingControls)
        {
            return;
        }

        var alignment = GetSelectedTextAlignment() switch
        {
            PromptTextAlignment.Left => TextAlignment.Left,
            PromptTextAlignment.Right => TextAlignment.Right,
            _ => TextAlignment.Center
        };
        ApplySelectedTextProperty(System.Windows.Documents.Paragraph.TextAlignmentProperty, alignment);
    }

    private PromptTextAlignment GetSelectedTextAlignment()
    {
        return ((PromptTextAlignmentComboBox.SelectedItem as ComboBoxItem)?.Tag as string) switch
        {
            "Left" => PromptTextAlignment.Left,
            "Right" => PromptTextAlignment.Right,
            _ => PromptTextAlignment.Center
        };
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

    private void PromptTextBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        var text = GetPromptText();
        if (PromptTextCountText is not null)
        {
            PromptTextCountText.Text = $"{text.Length:N0} characters";
        }

        _activePresentation?.UpdateTextPrompt(text, GetFormattedPromptParagraphs(), GetPromptTextMargins());
    }

    private void PromptMarginRuler_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (sender is Canvas ruler)
        {
            DrawPromptMarginRuler(ruler, ReferenceEquals(ruler, VerticalMarginRuler));
        }
    }

    private void PromptMarginRuler_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Canvas ruler)
        {
            return;
        }

        var isVertical = ReferenceEquals(ruler, VerticalMarginRuler);
        var position = e.GetPosition(ruler);
        var axisLength = isVertical ? ruler.ActualHeight : ruler.ActualWidth;
        var coordinate = isVertical ? position.Y : position.X;
        var startMargin = isVertical ? _promptTextMargins.Top : _promptTextMargins.Left;
        var endMargin = isVertical ? _promptTextMargins.Bottom : _promptTextMargins.Right;
        var startPosition = startMargin;
        var endPosition = axisLength - endMargin;
        _draggingEndMargin = Math.Abs(coordinate - endPosition) < Math.Abs(coordinate - startPosition);

        ruler.CaptureMouse();
        UpdatePromptMarginFromRuler(ruler, position);
        e.Handled = true;
    }

    private void PromptMarginRuler_MouseMove(object sender, MouseEventArgs e)
    {
        if (sender is Canvas ruler && ruler.IsMouseCaptured)
        {
            UpdatePromptMarginFromRuler(ruler, e.GetPosition(ruler));
        }
    }

    private void PromptMarginRuler_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is Canvas ruler && ruler.IsMouseCaptured)
        {
            ruler.ReleaseMouseCapture();
            e.Handled = true;
        }
    }

    private void UpdatePromptMarginFromRuler(Canvas ruler, Point position)
    {
        var isVertical = ReferenceEquals(ruler, VerticalMarginRuler);
        var axisLength = isVertical ? ruler.ActualHeight : ruler.ActualWidth;
        if (axisLength <= 0)
        {
            return;
        }

        var coordinate = isVertical ? position.Y : position.X;
        var maximumMargin = isVertical && _draggingEndMargin
            ? MaximumBottomPromptMargin
            : MaximumPromptMargin;
        var margin = Math.Clamp(
            _draggingEndMargin ? axisLength - coordinate : coordinate,
            0,
            maximumMargin);

        _promptTextMargins = (isVertical, _draggingEndMargin) switch
        {
            (true, false) => _promptTextMargins with { Top = margin },
            (true, true) => _promptTextMargins with { Bottom = margin },
            (false, false) => _promptTextMargins with { Left = margin },
            _ => _promptTextMargins with { Right = margin }
        };
        UpdatePromptMargins();
    }

    private void UpdatePromptMargins()
    {
        if (PromptTextBox is null)
        {
            return;
        }

        PromptTextBox.Padding = new Thickness(
            _promptTextMargins.Left,
            _promptTextMargins.Top,
            _promptTextMargins.Right,
            _promptTextMargins.Bottom);
        DrawPromptMarginRuler(HorizontalMarginRuler, isVertical: false);
        DrawPromptMarginRuler(VerticalMarginRuler, isVertical: true);
        _activePresentation?.UpdateTextPrompt(
            GetPromptText(), GetFormattedPromptParagraphs(), _promptTextMargins);
    }

    private void DrawPromptMarginRuler(Canvas ruler, bool isVertical)
    {
        var axisLength = isVertical ? ruler.ActualHeight : ruler.ActualWidth;
        if (axisLength <= 0)
        {
            return;
        }

        ruler.Children.Clear();
        var crossAxis = isVertical ? ruler.ActualWidth : ruler.ActualHeight;
        var baseline = isVertical ? crossAxis - 6 : crossAxis - 8;
        AddRulerLine(ruler,
            isVertical ? baseline : 0,
            isVertical ? 0 : baseline,
            isVertical ? baseline : axisLength,
            isVertical ? axisLength : baseline);

        for (var tick = 0d; tick <= axisLength; tick += 10)
        {
            var coordinate = tick;
            var majorTick = tick % 40 == 0;
            var tickLength = majorTick ? 12 : 6;
            if (isVertical)
            {
                AddRulerLine(ruler, baseline - tickLength, coordinate, baseline, coordinate);
            }
            else
            {
                AddRulerLine(ruler, coordinate, baseline - tickLength, coordinate, baseline);
            }

            if (majorTick)
            {
                var label = new TextBlock
                {
                    Text = tick.ToString("0", CultureInfo.InvariantCulture),
                    FontSize = 8,
                    Foreground = new SolidColorBrush(ParseColor("#75839A"))
                };
                ruler.Children.Add(label);
                if (isVertical)
                {
                    Canvas.SetLeft(label, 1);
                    Canvas.SetTop(label, Math.Clamp(coordinate - 6, 0, Math.Max(0, axisLength - 12)));
                }
                else
                {
                    Canvas.SetLeft(label, Math.Clamp(coordinate - 7, 0, Math.Max(0, axisLength - 18)));
                    Canvas.SetTop(label, 0);
                }
            }
        }

        var startMargin = isVertical ? _promptTextMargins.Top : _promptTextMargins.Left;
        var endMargin = isVertical ? _promptTextMargins.Bottom : _promptTextMargins.Right;
        AddMarginMarker(ruler, isVertical, startMargin, "#3569F6");
        AddMarginMarker(ruler, isVertical, axisLength - endMargin, "#F08A32");
    }

    private static void AddRulerLine(Canvas ruler, double x1, double y1, double x2, double y2)
    {
        ruler.Children.Add(new ShapeLine
        {
            X1 = x1,
            Y1 = y1,
            X2 = x2,
            Y2 = y2,
            Stroke = new SolidColorBrush(ParseColor("#AAB5C5")),
            StrokeThickness = 1,
            IsHitTestVisible = false
        });
    }

    private static void AddMarginMarker(Canvas ruler, bool isVertical, double coordinate, string color)
    {
        const double halfMarker = 5;
        var marker = new Polygon
        {
            Fill = new SolidColorBrush(ParseColor(color)),
            Points = isVertical
                ? [new Point(24, coordinate - halfMarker), new Point(24, coordinate + halfMarker), new Point(34, coordinate)]
                : [new Point(coordinate - halfMarker, 15), new Point(coordinate + halfMarker, 15), new Point(coordinate, 25)],
            ToolTip = isVertical ? "Drag to adjust vertical margin" : "Drag to adjust horizontal margin",
            IsHitTestVisible = false
        };
        ruler.Children.Add(marker);
    }

    private PromptTextMargins GetPromptTextMargins()
    {
        return _promptTextMargins;
    }

    private string GetPromptText()
    {
        var textRange = new System.Windows.Documents.TextRange(
            PromptTextBox.Document.ContentStart,
            PromptTextBox.Document.ContentEnd);
        return textRange.Text.TrimEnd('\r', '\n');
    }

    private IReadOnlyList<PromptTextParagraph> GetFormattedPromptParagraphs()
    {
        var paragraphs = new List<PromptTextParagraph>();
        foreach (var block in PromptTextBox.Document.Blocks)
        {
            if (block is not System.Windows.Documents.Paragraph paragraph)
            {
                continue;
            }

            var alignment = paragraph.TextAlignment switch
            {
                TextAlignment.Left => PromptTextAlignment.Left,
                TextAlignment.Right => PromptTextAlignment.Right,
                _ => PromptTextAlignment.Center
            };
            var runs = new List<PromptTextRun>();
            AppendFormattedRuns(paragraph.Inlines, runs);

            paragraphs.Add(new PromptTextParagraph(alignment, runs));
        }

        return paragraphs;
    }

    private static void AppendFormattedRuns(
        System.Windows.Documents.InlineCollection inlines,
        ICollection<PromptTextRun> runs)
    {
        foreach (var inline in inlines)
        {
            switch (inline)
            {
                case System.Windows.Documents.Run run:
                    if (run.Text.Length > 0)
                    {
                        runs.Add(CreateFormattedRun(run.Text, run));
                    }
                    break;
                case System.Windows.Documents.LineBreak lineBreak:
                    runs.Add(CreateFormattedRun("", lineBreak, isLineBreak: true));
                    break;
                case System.Windows.Documents.Span span:
                    AppendFormattedRuns(span.Inlines, runs);
                    break;
            }
        }
    }

    private static PromptTextRun CreateFormattedRun(
        string text,
        System.Windows.Documents.Inline inline,
        bool isLineBreak = false)
    {
        var foreground = inline.Foreground as SolidColorBrush;
        var foregroundHex = foreground is null
            ? "#000000"
            : $"#{foreground.Color.R:X2}{foreground.Color.G:X2}{foreground.Color.B:X2}";

        return new PromptTextRun(
            text,
            inline.FontFamily.Source,
            inline.FontSize,
            inline.FontWeight == FontWeights.Bold,
            inline.FontStyle == FontStyles.Italic,
            inline.TextDecorations?.Count > 0,
            foregroundHex,
            isLineBreak);
    }

    private double GetSelectedFontSize()
    {
        return _promptFontSize;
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

    private void AddExportedImageToPlaylist(string imagePath)
    {
        var decoder = BitmapDecoder.Create(
            new Uri(imagePath),
            BitmapCreateOptions.PreservePixelFormat,
            BitmapCacheOption.OnLoad);
        if (decoder.Frames.Count == 0)
        {
            throw new FileFormatException("The exported prompt image contains no frames.");
        }

        var frame = decoder.Frames[0];
        var image = new PlaylistImage(
            imagePath,
            Path.GetFileName(imagePath),
            frame.PixelWidth,
            frame.PixelHeight);
        _playlist.Add(image);
        UpdatePlaylistCount();
        PlaylistListBox.SelectedItem = image;
    }

    private void SetImage(PlaylistImage image)
    {
        var preview = new BitmapImage();
        preview.BeginInit();
        preview.UriSource = new Uri(image.Path);
        preview.CacheOption = BitmapCacheOption.OnLoad;
        preview.EndInit();
        preview.Freeze();

        _activePresentation?.UpdateImagePrompt(image.Path);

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
