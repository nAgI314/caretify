namespace Caretify.Caret;

/// <summary>1回の取得で対象にする前面ウィンドウ。</summary>
internal readonly record struct CaretContext(
    IntPtr Foreground, IntPtr Focus, IntPtr CaretWindow, Native.RECT CaretClientRect, Rectangle WindowRect)
{
    public static CaretContext? Capture()
    {
        var foreground = Native.GetForegroundWindow();
        if (foreground == IntPtr.Zero || Native.IsIconic(foreground)) return null;
        if (!Native.GetWindowRect(foreground, out var w)) return null;

        var thread = Native.GetWindowThreadProcessId(foreground, out _);
        var info = new Native.GUITHREADINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Native.GUITHREADINFO>() };
        if (!Native.GetGUIThreadInfo(thread, ref info)) info = default;

        var focus = info.hwndFocus != IntPtr.Zero ? info.hwndFocus : foreground;
        return new CaretContext(foreground, focus, info.hwndCaret, info.rcCaret,
            Rectangle.FromLTRB(w.Left, w.Top, w.Right, w.Bottom));
    }
}
