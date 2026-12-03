namespace PrompterScroller.Core;

public sealed record PrompterSession(string ImagePath, double SpeedPixelsPerSecond)
{
    public const double MinimumSpeed = 10;
    public const double MaximumSpeed = 600;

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

        if (double.IsNaN(speedPixelsPerSecond) ||
            speedPixelsPerSecond < MinimumSpeed ||
            speedPixelsPerSecond > MaximumSpeed)
        {
            throw new ArgumentOutOfRangeException(
                nameof(speedPixelsPerSecond),
                $"Speed must be between {MinimumSpeed} and {MaximumSpeed} pixels per second.");
        }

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
}
