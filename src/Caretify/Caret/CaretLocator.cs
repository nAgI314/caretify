namespace Caretify.Caret;

/// <summary>Win32 → MSAA → UI Automation の順に試し、最初の妥当な矩形を返す。MTAスレッドから使う。</summary>
internal sealed class CaretLocator
{
    private readonly UiaCaretSource _uia = new();

    public Rectangle? Locate()
    {
        if (CaretContext.Capture() is not { } context) return null;

        if (Win32CaretSource.TryGet(context) is { } win32 && CaretGeometry.IsPlausible(win32, context.WindowRect))
            return win32;

        var element = _uia.FocusedElement();
        var caret = MsaaCaretSource.TryGet(context);
        if (caret is not { } msaa || !CaretGeometry.IsPlausible(msaa, context.WindowRect))
            caret = element is null ? null : _uia.TryGet(element);

        if (caret is not { } found || !CaretGeometry.IsPlausible(found, context.WindowRect)) return null;

        // Webページ本文のような読み取り専用の場所では表示しない。
        return element is not null && _uia.IsReadOnly(element) ? null : found;
    }
}
