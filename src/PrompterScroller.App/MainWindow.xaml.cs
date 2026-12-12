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
using SaveFileDialog = Microsoft.Win32.SaveFileDialog;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using WinForms = System.Windows.Forms;

namespace PrompterScroller.App;

public partial class MainWindow : Window
{
    private const string BaseWindowTitle = "Prompter Scroller";
    private const double SpeedWheelStep = 5;
    private const double PresentationFontScale = 2.375;
    private const string PromptFileFilter = "Prompter files|*.prompter";
    private static readonly JsonSerializerOptions PromptJsonOptions = new() { WriteIndented = true };
    private static readonly double[] PromptFontSizes = [8, 9, 10, 11, 12, 14, 16, 18, 20, 24, 28, 36, 48, 60, 72];

    private readonly ObservableCollection<PlaylistImage> _playlist = [];
    private readonly System.Windows.Threading.DispatcherTimer _savedIndicatorTimer;
    private string _promptTextColorHex = "#000000";
    private string _promptBackgroundColorHex = "#FFFFFF";
    private double _promptFontSize = 60;
    private bool _updatingFormattingControls;
    private bool _promptBackgroundUsesGradient = true;
    private bool _promptIsSaved;
    private bool _showSavedIndicator;
    private string? _imagePath;
    private string? _currentPromptFilePath;
    private PresentationWindow? _activePresentation;
    private bool _speedInputIsValid = true;

    public MainWindow()
    {
        InitializeComponent();
        _savedIndicatorTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(3)
        };
        _savedIndicatorTimer.Tick += SavedIndicatorTimer_Tick;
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

    private void MainWindow_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.Control)
        {
            return;
        }

        if (e.Key == Key.S)
        {
            e.Handled = true;
            SavePromptButton_Click(this, new RoutedEventArgs());
        }
        else if (e.Key == Key.O)
        {
            e.Handled = true;
            OpenPromptButton_Click(this, new RoutedEventArgs());
        }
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
            GetFormattedPromptParagraphs());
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

    private void SavePromptButton_Click(object sender, RoutedEventArgs e)
    {
        var textContent = GetPromptText();
        if (string.IsNullOrWhiteSpace(textContent))
        {
            MessageBox.Show(this, "Enter some text before saving the teleprompter prompt.",
                "No prompt text", MessageBoxButton.OK, MessageBoxImage.Information);
            PromptTextBox.Focus();
            return;
        }

        var savePath = _currentPromptFilePath;
        if (savePath is null)
        {
            var dialog = new SaveFileDialog
            {
                Title = "Save teleprompter prompt",
                Filter = PromptFileFilter,
                DefaultExt = ".prompter",
                AddExtension = true,
                FileName = "Prompt"
            };
            if (dialog.ShowDialog(this) != true)
            {
                return;
            }

            savePath = dialog.FileName;
        }

        try
        {
            var session = CreateTextSession(textContent);
            File.WriteAllText(savePath, JsonSerializer.Serialize(session, PromptJsonOptions));
            _currentPromptFilePath = Path.GetFullPath(savePath);
            ShowSavedIndicator();
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or ArgumentException or
            NotSupportedException or JsonException)
        {
            MessageBox.Show(this, exception.Message, "Unable to save teleprompter prompt",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OpenPromptButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Open teleprompter prompt",
            Filter = PromptFileFilter,
            CheckFileExists = true,
            Multiselect = false
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        try
        {
            var promptJson = File.ReadAllText(dialog.FileName);
            var session = JsonSerializer.Deserialize<PrompterSession>(promptJson)
                ?? throw new InvalidDataException("The selected file does not contain a teleprompter prompt.");
            ValidatePromptFile(session);
            var document = CreatePromptDocument(session);
            ApplyPromptSession(session, document);
            _currentPromptFilePath = Path.GetFullPath(dialog.FileName);
            ShowSavedIndicator();
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or JsonException or
            InvalidDataException or ArgumentException or InvalidOperationException or NotSupportedException)
        {
            MessageBox.Show(this, exception.Message, "Unable to open teleprompter prompt",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void UpdateWindowTitle()
    {
        var fileTitle = _currentPromptFilePath is null
            ? BaseWindowTitle
            : $"{BaseWindowTitle} - {Path.GetFileName(_currentPromptFilePath)}";
        Title = _showSavedIndicator ? $"{fileTitle} [Saved]" : fileTitle;
    }

    private void ShowSavedIndicator()
    {
        _promptIsSaved = true;
        _showSavedIndicator = true;
        _savedIndicatorTimer.Stop();
        _savedIndicatorTimer.Start();
        UpdateWindowTitle();
    }

    private void SavedIndicatorTimer_Tick(object? sender, EventArgs e)
    {
        _savedIndicatorTimer.Stop();
        _showSavedIndicator = false;
        UpdateWindowTitle();
    }

    private void MarkPromptAsModified()
    {
        if (!_promptIsSaved)
        {
            return;
        }

        _promptIsSaved = false;
        _showSavedIndicator = false;
        _savedIndicatorTimer.Stop();
        UpdateWindowTitle();
    }

    private static void ValidatePromptFile(PrompterSession session)
    {
        if (string.IsNullOrWhiteSpace(session.TextContent) ||
            string.IsNullOrWhiteSpace(session.FontFamilyName) ||
            !IsValidColorHex(session.TextColorHex) ||
            !IsValidColorHex(session.TextBackgroundColorHex) ||
            !Enum.IsDefined(typeof(PromptTextAlignment), session.TextAlignment) ||
            session.SpeedPixelsPerSecond < PrompterSession.MinimumSpeed ||
            session.SpeedPixelsPerSecond > PrompterSession.MaximumSpeed ||
            !double.IsFinite(session.SpeedPixelsPerSecond) ||
            session.FontSize < PrompterSession.MinimumFontSize ||
            session.FontSize > PrompterSession.MaximumFontSize ||
            !double.IsFinite(session.FontSize))
        {
            throw new InvalidDataException("The selected file contains invalid teleprompter settings.");
        }

        if (session.FormattedParagraphs is null)
        {
            return;
        }

        foreach (var paragraph in session.FormattedParagraphs)
        {
            if (paragraph is null ||
                !Enum.IsDefined(typeof(PromptTextAlignment), paragraph.Alignment) ||
                paragraph.Runs is null)
            {
                throw new InvalidDataException("The selected file contains invalid paragraph formatting.");
            }

            foreach (var run in paragraph.Runs)
            {
                if (run is null ||
                    (!run.IsLineBreak && run.Text is null) ||
                    string.IsNullOrWhiteSpace(run.FontFamilyName) ||
                    !IsValidColorHex(run.ForegroundHex) ||
                    run.FontSize < PrompterSession.MinimumFontSize ||
                    run.FontSize > PrompterSession.MaximumFontSize ||
                    !double.IsFinite(run.FontSize))
                {
                    throw new InvalidDataException("The selected file contains invalid text formatting.");
                }
            }
        }
    }

    private static bool IsValidColorHex(string? colorHex)
    {
        return colorHex is { Length: 7 } &&
            colorHex[0] == '#' &&
            colorHex.AsSpan(1).ToString().All(Uri.IsHexDigit);
    }

    private static System.Windows.Documents.FlowDocument CreatePromptDocument(PrompterSession session)
    {
        var document = new System.Windows.Documents.FlowDocument
        {
            PagePadding = new Thickness(0),
            FontFamily = new FontFamily(session.FontFamilyName),
            FontSize = session.FontSize,
            FontWeight = session.IsBold ? FontWeights.Bold : FontWeights.Normal,
            FontStyle = session.IsItalic ? FontStyles.Italic : FontStyles.Normal,
            Foreground = new SolidColorBrush(ParseColor(session.TextColorHex))
        };

        var paragraphs = session.FormattedParagraphs is { Count: > 0 } formattedParagraphs
            ? formattedParagraphs
            : session.TextContent!.Split(["\r\n", "\n", "\r"], StringSplitOptions.None)
                .Select(text => new PromptTextParagraph(
                    session.TextAlignment,
                    [new PromptTextRun(
                        text,
                        session.FontFamilyName,
                        session.FontSize,
                        session.IsBold,
                        session.IsItalic,
                        session.IsUnderline,
                        session.TextColorHex)]))
                .ToArray();

        foreach (var promptParagraph in paragraphs)
        {
            var paragraph = new System.Windows.Documents.Paragraph
            {
                Margin = new Thickness(0),
                TextAlignment = promptParagraph.Alignment switch
                {
                    PromptTextAlignment.Left => TextAlignment.Left,
                    PromptTextAlignment.Right => TextAlignment.Right,
                    _ => TextAlignment.Center
                }
            };

            foreach (var promptRun in promptParagraph.Runs)
            {
                System.Windows.Documents.Inline inline = promptRun.IsLineBreak
                    ? new System.Windows.Documents.LineBreak()
                    : new System.Windows.Documents.Run(promptRun.Text);
                inline.FontFamily = new FontFamily(promptRun.FontFamilyName);
                inline.FontSize = promptRun.FontSize;
                inline.FontWeight = promptRun.IsBold ? FontWeights.Bold : FontWeights.Normal;
                inline.FontStyle = promptRun.IsItalic ? FontStyles.Italic : FontStyles.Normal;
                inline.TextDecorations = promptRun.IsUnderline
                    ? TextDecorations.Underline
                    : new TextDecorationCollection();
                inline.Foreground = new SolidColorBrush(ParseColor(promptRun.ForegroundHex));
                paragraph.Inlines.Add(inline);
            }

            document.Blocks.Add(paragraph);
        }

        return document;
    }

    private void ApplyPromptSession(
        PrompterSession session,
        System.Windows.Documents.FlowDocument document)
    {
        _updatingFormattingControls = true;
        try
        {
            PromptTextBox.Document = document;
            SpeedSlider.Value = session.SpeedPixelsPerSecond;
            _promptFontSize = session.FontSize;
            PromptFontFamilyComboBox.SelectedItem = session.FontFamilyName;
            PromptFontSizeComboBox.SelectedItem = PromptFontSizes.Contains(session.FontSize)
                ? session.FontSize
                : null;
            PromptFontSizeComboBox.Text = session.FontSize.ToString("0.##", CultureInfo.CurrentCulture);
            BoldStyleButton.IsChecked = session.IsBold;
            ItalicStyleButton.IsChecked = session.IsItalic;
            UnderlineStyleButton.IsChecked = session.IsUnderline;
            PromptTextAlignmentComboBox.SelectedIndex = session.TextAlignment switch
            {
                PromptTextAlignment.Left => 0,
                PromptTextAlignment.Right => 2,
                _ => 1
            };
            _promptTextColorHex = session.TextColorHex;
            _promptBackgroundColorHex = session.TextBackgroundColorHex;
            _promptBackgroundUsesGradient = session.UseDefaultBackgroundGradient;
            UpdateColorSwatches();
            UpdateBackgroundOption();
        }
        finally
        {
            _updatingFormattingControls = false;
        }

        PromptTextBox.CaretPosition = PromptTextBox.Document.ContentEnd;
        _activePresentation?.UpdateTextPrompt(GetPromptText(), GetFormattedPromptParagraphs());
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
        MarkPromptAsModified();
        UpdateColorSwatches();
        UpdateBackgroundOption();
    }

    private void UseGradientBackgroundButton_Click(object sender, RoutedEventArgs e)
    {
        _promptBackgroundUsesGradient = true;
        MarkPromptAsModified();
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
        if (_updatingFormattingControls)
        {
            return;
        }

        MarkPromptAsModified();
        if (PromptTextBox.Selection.IsEmpty)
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
        if (_updatingFormattingControls)
        {
            return;
        }

        MarkPromptAsModified();
        if (!PromptTextBox.Selection.IsEmpty)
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

        if (!_updatingFormattingControls)
        {
            MarkPromptAsModified();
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
        MarkPromptAsModified();
        var text = GetPromptText();
        if (PromptTextCountText is not null)
        {
            PromptTextCountText.Text = $"{text.Length:N0} characters";
        }

        _activePresentation?.UpdateTextPrompt(text, GetFormattedPromptParagraphs());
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
