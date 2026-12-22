using System.Text.Json;

namespace Caretify.Settings;

internal sealed class AppSettings
{
    public const uint ModAlt = 1, ModControl = 2, ModShift = 4, ModWin = 8;

    public bool Enabled { get; set; } = true;
    /// <summary>設定フォルダ内のGIFのファイル名。null なら同梱のサンプル。</summary>
    public string? GifFile { get; set; }
    /// <summary>GIFの高さ = カレットの高さ × Scale</summary>
    public double Scale { get; set; } = 2.0;
    /// <summary>カレット中央からのずれ(カレットの高さに対する%)</summary>
    public int OffsetX { get; set; }
    public int OffsetY { get; set; }
    public int Opacity { get; set; } = 100;
    public int Speed { get; set; } = 100;
    public uint HotkeyModifiers { get; set; } = ModControl | ModAlt;
    public Keys HotkeyKey { get; set; } = Keys.G;

    public void Normalize()
    {
        Scale = double.IsFinite(Scale) ? Math.Clamp(Scale, 0.5, 10) : 2.0;
        OffsetX = Math.Clamp(OffsetX, -300, 300);
        OffsetY = Math.Clamp(OffsetY, -300, 300);
        Opacity = Math.Clamp(Opacity, 10, 100);
        Speed = Math.Clamp(Speed, 25, 400);
        // 設定ファイル経由で設定フォルダの外を指さないようにする。
        if (GifFile is not null) GifFile = Path.GetFileName(GifFile);
        if (string.IsNullOrEmpty(GifFile)) GifFile = null;
    }
}

internal sealed class SettingsStore(string directory)
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static string DefaultDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Caretify");

    private string SettingsPath => Path.Combine(directory, "settings.json");

    public AppSettings Load()
    {
        try
        {
            if (!File.Exists(SettingsPath)) return new AppSettings();
            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath)) ?? new AppSettings();
            settings.Normalize();
            return settings;
        }
        catch (JsonException)
        {
            // 壊れた設定は退避して既定値で起動する。
            File.Copy(SettingsPath, SettingsPath + ".bak", overwrite: true);
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(directory);
        var temporary = SettingsPath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(settings, Options));
        File.Move(temporary, SettingsPath, overwrite: true);
    }

    public Stream OpenGif(AppSettings settings)
    {
        if (settings.GifFile is { } name && File.Exists(Path.Combine(directory, name)))
            return File.OpenRead(Path.Combine(directory, name));

        return typeof(SettingsStore).Assembly.GetManifestResourceStream("sample.gif")
               ?? throw new InvalidOperationException("同梱のGIFがありません。");
    }

    /// <summary>選ばれたGIFを設定フォルダへコピーし、保存名を返す。</summary>
    public string Import(string source)
    {
        Directory.CreateDirectory(directory);
        var name = $"cursor-{DateTime.UtcNow:yyyyMMddHHmmssfff}.gif";
        File.Copy(source, Path.Combine(directory, name), overwrite: true);
        return name;
    }

    /// <summary>使われなくなった取り込み済みGIFを消す。</summary>
    public void RemoveUnused(AppSettings settings)
    {
        if (!Directory.Exists(directory)) return;
        foreach (var path in Directory.GetFiles(directory, "cursor-*.gif"))
            if (Path.GetFileName(path) != settings.GifFile)
                File.Delete(path);
    }
}
