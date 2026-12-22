namespace Caretify.Caret;

/// <summary>取得した矩形がカレットとして妥当かを判定する。座標はすべて物理ピクセル。</summary>
internal static class CaretGeometry
{
    public const int MinHeight = 6;
    public const int MaxHeight = 300;
    public const int MaxWidth = 120;

    public static bool IsPlausible(Rectangle caret, Rectangle window)
    {
        if (caret.Height < MinHeight || caret.Height > MaxHeight) return false;
        if (caret.Width < 0 || caret.Width > MaxWidth) return false;
        // 画面の原点ぴったりは、位置が分からないときの値であることが多い。
        if (caret.X == 0 && caret.Y == 0) return false;

        var center = new Point(caret.X + caret.Width / 2, caret.Y + caret.Height / 2);
        return Rectangle.Inflate(window, 8, 8).Contains(center);
    }
}
