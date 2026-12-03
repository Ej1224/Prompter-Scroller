using PrompterScroller.Core;

namespace PrompterScroller.Tests;

public sealed class PrompterSessionTests
{
    [Theory]
    [InlineData(10)]
    [InlineData(38)]
    [InlineData(600)]
    public void Create_accepts_speed_within_supported_range(double speed)
    {
        using var image = CreateTemporaryImage(".JPG");

        var session = PrompterSession.Create(image.Path, speed);

        Assert.Equal(Path.GetFullPath(image.Path), session.ImagePath);
        Assert.Equal(speed, session.SpeedPixelsPerSecond);
    }

    [Theory]
    [InlineData(9.99)]
    [InlineData(600.01)]
    public void Create_rejects_speed_outside_supported_range(double speed)
    {
        using var image = CreateTemporaryImage(".jpg");

        Assert.Throws<ArgumentOutOfRangeException>(() => PrompterSession.Create(image.Path, speed));
    }

    [Fact]
    public void Create_rejects_nan_speed()
    {
        using var image = CreateTemporaryImage(".jpg");

        Assert.Throws<ArgumentOutOfRangeException>(
            () => PrompterSession.Create(image.Path, double.NaN));
    }

    [Fact]
    public void Create_rejects_missing_image()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.jpg");

        Assert.Throws<FileNotFoundException>(() => PrompterSession.Create(path, 38));
    }

    [Fact]
    public void Create_rejects_unsupported_image_format()
    {
        using var image = CreateTemporaryImage(".svg");

        Assert.Throws<NotSupportedException>(() => PrompterSession.Create(image.Path, 38));
    }

    private static TemporaryImage CreateTemporaryImage(string extension)
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}{extension}");
        File.WriteAllBytes(path, []);
        return new TemporaryImage(path);
    }

    private sealed class TemporaryImage(string path) : IDisposable
    {
        public string Path { get; } = path;

        public void Dispose()
        {
            File.Delete(Path);
        }
    }
}
