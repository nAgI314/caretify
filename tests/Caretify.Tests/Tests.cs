using Caretify.Caret;
using Caretify.Overlay;
using Caretify.Settings;
using Xunit;

namespace Caretify.Tests;

public sealed class Tests : IDisposable
{
    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "caretify-test-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory)) Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public void Placement_CentersOnCaretAndAppliesScaleAndOffset()
    {
        var caret = new Rectangle(100, 200, 2, 20);
        var settings = new AppSettings { Scale = 2 };
        Assert.Equal(new Rectangle(81, 190, 40, 40), Placement.Compute(caret, new Size(48, 48), settings));

        settings.OffsetX = 100;
        settings.OffsetY = -50;
        Assert.Equal(new Rectangle(101, 180, 40, 40), Placement.Compute(caret, new Size(48, 48), settings));
    }

    [Fact]
    public void Placement_KeepsAspectRatio()
    {
        var bounds = Placement.Compute(new Rectangle(10, 10, 1, 20), new Size(100, 50), new AppSettings { Scale = 1 });
        Assert.Equal(new Size(40, 20), bounds.Size);
    }

    [Theory]
    [InlineData(100, 100, 1, 20, true)]
    [InlineData(0, 0, 1, 20, false)]       // 位置不明
    [InlineData(100, 100, 1, 0, false)]    // 高さなし
    [InlineData(100, 100, 600, 20, false)] // 入力欄全体
    [InlineData(5000, 100, 1, 20, false)]  // ウィンドウの外
    public void CaretGeometry_RejectsImplausibleRects(int x, int y, int width, int height, bool expected)
    {
        var window = new Rectangle(0, 0, 1000, 800);
        Assert.Equal(expected, CaretGeometry.IsPlausible(new Rectangle(x, y, width, height), window));
    }

    [Fact]
    public void Settings_RoundTrip()
    {
        var store = new SettingsStore(_directory);
        store.Save(new AppSettings { Scale = 3.5, OffsetX = -40, Opacity = 70, Speed = 150, HotkeyKey = Keys.K });
        var loaded = store.Load();
        Assert.Equal((3.5, -40, 70, 150, Keys.K),
            (loaded.Scale, loaded.OffsetX, loaded.Opacity, loaded.Speed, loaded.HotkeyKey));
    }

    [Fact]
    public void Settings_BrokenFileFallsBackToDefaultsAndKeepsBackup()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(Path.Combine(_directory, "settings.json"), "{ broken");
        Assert.Equal(2.0, new SettingsStore(_directory).Load().Scale);
        Assert.True(File.Exists(Path.Combine(_directory, "settings.json.bak")));
    }

    [Fact]
    public void Settings_ClampsValuesAndStripsPaths()
    {
        var settings = new AppSettings { Scale = 99, Opacity = 0, Speed = 9999, GifFile = @"..\..\secret.gif" };
        settings.Normalize();
        Assert.Equal((10.0, 10, 400, "secret.gif"),
            (settings.Scale, settings.Opacity, settings.Speed, settings.GifFile));
    }

    [Fact]
    public void Gif_SampleHasFramesDelaysAndTransparency()
    {
        using var stream = new SettingsStore(_directory).OpenGif(new AppSettings());
        using var gif = GifAnimation.Load(stream);
        Assert.Equal(8, gif.FrameCount);
        Assert.Equal(80, gif.Delay(0));
        Assert.Equal(640, gif.TotalMilliseconds);
        Assert.Equal(0, gif.Frame(0).GetPixel(0, 0).A);
        Assert.Equal(255, gif.Frame(0).GetPixel(24, 40).A);
        Assert.Equal(0, gif.FrameIndexAt(0));
        Assert.Equal(1, gif.FrameIndexAt(80));
        Assert.Equal(0, gif.FrameIndexAt(640));
    }

    [Fact]
    public void Gif_RejectsNonGif()
    {
        using var stream = new MemoryStream([1, 2, 3, 4]);
        Assert.Throws<InvalidDataException>(() => GifAnimation.Load(stream));
    }
}
