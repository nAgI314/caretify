using System.Runtime.InteropServices;
using Accessibility;

namespace Caretify.Caret;

/// <summary>MSAA の OBJID_CARET。Chromium系(Chrome、Edge、VS Code等)で有効なことが多い。</summary>
internal static class MsaaCaretSource
{
    private const uint ObjIdCaret = 0xFFFFFFF8;
    private const int StateInvisible = 0x8000;

    public static Rectangle? TryGet(CaretContext context)
    {
        object? obj = null;
        try
        {
            var iid = typeof(IAccessible).GUID;
            if (Native.AccessibleObjectFromWindow(context.Focus, ObjIdCaret, ref iid, out obj) != 0
                || obj is not IAccessible accessible)
                return null;

            if (accessible.get_accState(0) is int state && (state & StateInvisible) != 0) return null;

            accessible.accLocation(out var x, out var y, out var width, out var height, 0);
            return new Rectangle(x, y, width, height);
        }
        catch (Exception e) when (e is COMException or InvalidCastException or ArgumentException
                                      or NotImplementedException or UnauthorizedAccessException)
        {
            return null;
        }
        finally
        {
            if (obj is not null && Marshal.IsComObject(obj)) Marshal.ReleaseComObject(obj);
        }
    }
}
