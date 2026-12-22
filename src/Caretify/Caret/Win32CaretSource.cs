namespace Caretify.Caret;

/// <summary>Windows標準のシステムカレットを使うアプリ向け。</summary>
internal static class Win32CaretSource
{
    public static Rectangle? TryGet(CaretContext context)
    {
        var hwnd = context.CaretWindow;
        if (hwnd == IntPtr.Zero) return null;

        // rcCaret は相手アプリの座標系なので、DPI非対応アプリでは画面の拡大率を掛ける。
        var scale = 1.0;
        var windowDpi = Native.GetDpiForWindow(hwnd);
        if (windowDpi != 0 && Native.GetDpiForMonitor(Native.MonitorFromWindow(hwnd, 2), 0, out var monitorDpi, out _) == 0)
            scale = (double)monitorDpi / windowDpi;

        var r = context.CaretClientRect;
        var origin = new Native.POINT { X = (int)Math.Round(r.Left * scale), Y = (int)Math.Round(r.Top * scale) };
        if (!Native.ClientToScreen(hwnd, ref origin)) return null;

        return new Rectangle(origin.X, origin.Y,
            (int)Math.Round((r.Right - r.Left) * scale), (int)Math.Round((r.Bottom - r.Top) * scale));
    }
}
