namespace PrompterScroller.Core;

public enum PromptTextAlignment
{
    Left,
    Center,
    Right
}

public sealed record PromptTextRun(
    string Text,
    string FontFamilyName,
    double FontSize,
    bool IsBold,
    bool IsItalic,
    bool IsUnderline,
    string ForegroundHex,
    bool IsLineBreak = false);

public sealed record PromptTextParagraph(
    PromptTextAlignment Alignment,
    IReadOnlyList<PromptTextRun> Runs);

public sealed record PromptTextMargins(
    double Top = 42,
    double Bottom = 42,
    double Left = 48,
    double Right = 48);

public sealed record PrompterSession(
    string? ImagePath,
    double SpeedPixelsPerSecond,
    string? TextContent = null,
    string FontFamilyName = "Georgia",
    bool IsBold = true,
    bool IsItalic = false,
    bool IsUnderline = false,
    string TextColorHex = "#000000",
    string TextBackgroundColorHex = "#FFFFFF",
    bool UseDefaultBackgroundGradient = true,
    PromptTextAlignment TextAlignment = PromptTextAlignment.Center,
    double FontSize = 60,
    IReadOnlyList<PromptTextParagraph>? FormattedParagraphs = null,
    PromptTextMargins? TextMargins = null)
{
    public const double MinimumSpeed = 10;
    public const double MaximumSpeed = 600;
    public const double MinimumFontSize = 8;
    public const double MaximumFontSize = 72;

    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".bmp",
        ".gif",
        ".jpeg",
        ".jpg",
        ".png",
        ".tif",
        ".tiff"
    };

    public static PrompterSession Create(string imagePath, double speedPixelsPerSecond)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(imagePath);
        ValidateSpeed(speedPixelsPerSecond);

        var fullPath = Path.GetFullPath(imagePath);
        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException("The selected image could not be found.", fullPath);
        }

        var extension = Path.GetExtension(fullPath);
        if (!SupportedExtensions.Contains(extension))
        {
            throw new NotSupportedException($"The image format '{extension}' is not supported.");
        }

        return new PrompterSession(fullPath, speedPixelsPerSecond);
    }

    public static PrompterSession CreateText(
        string textContent,
        double speedPixelsPerSecond,
        string fontFamilyName = "Georgia",
        bool isBold = true,
        bool isItalic = false,
        bool isUnderline = false,
        string textColorHex = "#000000",
        string textBackgroundColorHex = "#FFFFFF",
        bool useDefaultBackgroundGradient = true,
        PromptTextAlignment textAlignment = PromptTextAlignment.Center,
        double fontSize = 60,
        IReadOnlyList<PromptTextParagraph>? formattedParagraphs = null,
        PromptTextMargins? textMargins = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(textContent);
        ArgumentException.ThrowIfNullOrWhiteSpace(fontFamilyName);
        ArgumentException.ThrowIfNullOrWhiteSpace(textColorHex);
        ArgumentException.ThrowIfNullOrWhiteSpace(textBackgroundColorHex);
        ValidateSpeed(speedPixelsPerSecond);
        ValidateFontSize(fontSize);

        return new PrompterSession(
            null,
            speedPixelsPerSecond,
            textContent,
            fontFamilyName,
            isBold,
            isItalic,
            isUnderline,
            textColorHex,
            textBackgroundColorHex,
            useDefaultBackgroundGradient,
            textAlignment,
            fontSize,
            formattedParagraphs,
            textMargins ?? new PromptTextMargins());
    }

    private static void ValidateFontSize(double fontSize)
    {
        if (double.IsNaN(fontSize) || double.IsInfinity(fontSize) ||
            fontSize < MinimumFontSize || fontSize > MaximumFontSize)
        {
            throw new ArgumentOutOfRangeException(
                nameof(fontSize),
                $"Font size must be between {MinimumFontSize} and {MaximumFontSize} points.");
        }
    }

    private static void ValidateSpeed(double speedPixelsPerSecond)
    {
        if (double.IsNaN(speedPixelsPerSecond) ||
            speedPixelsPerSecond < MinimumSpeed ||
            speedPixelsPerSecond > MaximumSpeed)
        {
            throw new ArgumentOutOfRangeException(
                nameof(speedPixelsPerSecond),
                $"Speed must be between {MinimumSpeed} and {MaximumSpeed} pixels per second.");
        }
    }
}
