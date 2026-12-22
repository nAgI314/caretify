using Caretify.Settings;

namespace Caretify.Overlay;

internal static class Placement
{
    private const int MaxHeight = 512;

    /// <summary>カレット矩形と設定から、GIFを描く画面上の矩形を求める。</summary>
    public static Rectangle Compute(Rectangle caret, Size gif, AppSettings settings)
    {
        var height = Math.Clamp((int)Math.Round(caret.Height * settings.Scale), 1, MaxHeight);
        var width = Math.Max(1, (int)Math.Round((double)height * gif.Width / gif.Height));
        var centerX = caret.X + caret.Width / 2.0 + caret.Height * settings.OffsetX / 100.0;
        var centerY = caret.Y + caret.Height / 2.0 + caret.Height * settings.OffsetY / 100.0;
        return new Rectangle((int)Math.Round(centerX - width / 2.0), (int)Math.Round(centerY - height / 2.0),
            width, height);
    }
}
