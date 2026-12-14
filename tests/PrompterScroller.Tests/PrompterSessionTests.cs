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

    [Fact]
    public void CreateText_accepts_nonempty_text_and_supported_speed()
    {
        var session = PrompterSession.CreateText("Prompt text", 38);

        Assert.Null(session.ImagePath);
        Assert.Equal("Prompt text", session.TextContent);
        Assert.Equal(38, session.SpeedPixelsPerSecond);
        Assert.Equal("Georgia", session.FontFamilyName);
        Assert.True(session.IsBold);
        Assert.Equal(60, session.FontSize);
        Assert.Equal("#000000", session.TextColorHex);
        Assert.Equal("#FFFFFF", session.TextBackgroundColorHex);
        Assert.True(session.UseDefaultBackgroundGradient);
        Assert.Equal(new PromptTextMargins(), session.TextMargins);
    }

    [Fact]
    public void CreateText_preserves_text_formatting_options()
    {
        var session = PrompterSession.CreateText(
            "Prompt text", 38, "Georgia", true, true, true, "#FFE66D", "#FFFFFF", false,
            PromptTextAlignment.Right, 24);

        Assert.Equal("Georgia", session.FontFamilyName);
        Assert.True(session.IsBold);
        Assert.True(session.IsItalic);
        Assert.True(session.IsUnderline);
        Assert.Equal("#FFE66D", session.TextColorHex);
        Assert.Equal(PromptTextAlignment.Right, session.TextAlignment);
        Assert.Equal(24, session.FontSize);
    }

    [Fact]
    public void CreateText_preserves_text_margins()
    {
        var margins = new PromptTextMargins(12, 24, 36, 48);

        var session = PrompterSession.CreateText("Prompt text", 38, textMargins: margins);

        Assert.Equal(margins, session.TextMargins);
    }

    [Fact]
    public void CreateText_preserves_formatted_paragraphs()
    {
        var paragraphs = new[]
        {
            new PromptTextParagraph(
                PromptTextAlignment.Center,
                [new PromptTextRun("Styled", "Georgia", 24, true, false, true, "#FF0000")])
        };

        var session = PrompterSession.CreateText("Styled", 38, formattedParagraphs: paragraphs);

        Assert.Equal(paragraphs, session.FormattedParagraphs);
    }

    [Theory]
    [InlineData(9.99)]
    [InlineData(600.01)]
    public void CreateText_rejects_speed_outside_supported_range(double speed)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PrompterSession.CreateText("Prompt text", speed));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void CreateText_rejects_blank_content(string textContent)
    {
        Assert.Throws<ArgumentException>(() => PrompterSession.CreateText(textContent, 38));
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
