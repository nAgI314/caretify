using System.Runtime.InteropServices;
using Interop.UIAutomationClient;

namespace Caretify.Caret;

/// <summary>UI Automation。Windows Terminal や新しいアプリ向け。編集可能かの判定も担う。</summary>
internal sealed class UiaCaretSource
{
    private const int ValuePatternId = 10002;
    private const int TextPatternId = 10014;
    private const int TextPattern2Id = 10024;
    private const int IsReadOnlyAttributeId = 40015;
    private const int EditControlTypeId = 50004;

    private readonly IUIAutomation _automation;

    public UiaCaretSource()
    {
        var automation = new CUIAutomation8();
        _automation = automation;
        // 応答しないアプリで長時間待たされないようにする。
        if (automation is IUIAutomation2 timeouts)
        {
            timeouts.ConnectionTimeout = 500;
            timeouts.TransactionTimeout = 500;
        }
    }

    public IUIAutomationElement? FocusedElement()
    {
        try { return _automation.GetFocusedElement(); }
        catch (Exception e) when (IsExpected(e)) { return null; }
    }

    /// <summary>読み取り専用だと断定できる場合のみ true。分からないときは false。</summary>
    public bool IsReadOnly(IUIAutomationElement element)
    {
        try
        {
            if (element.GetCurrentPattern(ValuePatternId) is IUIAutomationValuePattern value)
                return value.CurrentIsReadOnly != 0;
            if (element.CurrentControlType == EditControlTypeId) return false;
            if (element.GetCurrentPattern(TextPatternId) is IUIAutomationTextPattern text)
                return text.DocumentRange.GetAttributeValue(IsReadOnlyAttributeId) is true;
            return false;
        }
        catch (Exception e) when (IsExpected(e)) { return false; }
    }

    public Rectangle? TryGet(IUIAutomationElement element)
    {
        try
        {
            if (element.GetCurrentPattern(TextPattern2Id) is IUIAutomationTextPattern2 text2)
            {
                var range = text2.GetCaretRange(out var active);
                if (active != 0 && range is not null && FromRange(range) is { } caret) return caret;
            }

            if (element.GetCurrentPattern(TextPatternId) is IUIAutomationTextPattern text)
            {
                var selection = text.GetSelection();
                if (selection is not null && selection.Length > 0)
                    return FromRange(selection.GetElement(selection.Length - 1));
            }

            return null;
        }
        catch (Exception e) when (IsExpected(e)) { return null; }
    }

    private static Rectangle? FromRange(IUIAutomationTextRange range)
    {
        var collapsed = range.CompareEndpoints(TextPatternRangeEndpoint.TextPatternRangeEndpoint_Start,
            range, TextPatternRangeEndpoint.TextPatternRangeEndpoint_End) == 0;

        var rects = range.GetBoundingRectangles();
        if (rects is { Length: >= 4 })
        {
            // 選択範囲があるときは末尾をカレット位置とみなす。
            return collapsed ? Edge(rects, 0, right: false) : Edge(rects, rects.Length - 4, right: true);
        }

        // 長さ0の範囲は矩形が空になりがちなので、隣の文字から求める。
        var next = range.Clone();
        next.ExpandToEnclosingUnit(TextUnit.TextUnit_Character);
        rects = next.GetBoundingRectangles();
        if (rects is { Length: >= 4 }) return Edge(rects, 0, right: false);

        var previous = range.Clone();
        if (previous.MoveEndpointByUnit(TextPatternRangeEndpoint.TextPatternRangeEndpoint_Start,
                TextUnit.TextUnit_Character, -1) != 0)
        {
            rects = previous.GetBoundingRectangles();
            if (rects is { Length: >= 4 }) return Edge(rects, rects.Length - 4, right: true);
        }

        return null;
    }

    private static Rectangle Edge(double[] rects, int i, bool right)
    {
        var x = right ? rects[i] + rects[i + 2] : rects[i];
        return new Rectangle((int)Math.Round(x), (int)Math.Round(rects[i + 1]), 1, (int)Math.Round(rects[i + 3]));
    }

    private static bool IsExpected(Exception e) =>
        e is COMException or InvalidCastException or ArgumentException or InvalidOperationException
            or NotImplementedException or UnauthorizedAccessException or TimeoutException;
}
