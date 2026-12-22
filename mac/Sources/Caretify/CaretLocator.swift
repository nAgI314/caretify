import AppKit
import ApplicationServices

/// Accessibility API でフォーカス中の入力欄のカレット位置を求める。バックグラウンドスレッドから使う。
final class CaretLocator {
    private static let editableRoles: Set<String> = [
        "AXTextField", "AXTextArea", "AXComboBox", "AXSearchField",
    ]

    init() {
        // 反応しないアプリに待たされ続けないようにする。
        AXUIElementSetMessagingTimeout(AXUIElementCreateSystemWide(), 0.3)
    }

    /// 左上原点の画面座標でのカレット矩形。見つからなければ nil。
    func locate() -> CGRect? {
        guard let element = focusedElement() else { return nil }
        guard let range = selectedRange(of: element) else { return nil }
        guard let caret = caretRect(in: element, position: range.location + range.length),
              isPlausible(caret) else { return nil }
        // Webページ本文のような読み取り専用の場所では表示しない。
        return isReadOnly(element) ? nil : caret
    }

    private func focusedElement() -> AXUIElement? {
        if let element = elementAttribute(kAXFocusedUIElementAttribute, of: AXUIElementCreateSystemWide()) {
            return element
        }
        // システム全体への問い合わせが失敗するアプリがあるので、最前面のアプリへ直接聞く。
        guard let pid = NSWorkspace.shared.frontmostApplication?.processIdentifier else { return nil }
        return elementAttribute(kAXFocusedUIElementAttribute, of: AXUIElementCreateApplication(pid))
    }

    private func elementAttribute(_ attribute: String, of parent: AXUIElement) -> AXUIElement? {
        var value: CFTypeRef?
        guard AXUIElementCopyAttributeValue(parent, attribute as CFString, &value) == .success,
              let value, CFGetTypeID(value) == AXUIElementGetTypeID() else { return nil }
        return unsafeDowncast(value, to: AXUIElement.self)
    }

    private func selectedRange(of element: AXUIElement) -> CFRange? {
        var value: CFTypeRef?
        guard AXUIElementCopyAttributeValue(element, kAXSelectedTextRangeAttribute as CFString, &value) == .success,
              let value, CFGetTypeID(value) == AXValueGetTypeID() else { return nil }
        var range = CFRange()
        guard AXValueGetValue(unsafeDowncast(value, to: AXValue.self), .cfRange, &range) else { return nil }
        return range
    }

    private func bounds(of element: AXUIElement, location: Int, length: Int) -> CGRect? {
        var range = CFRange(location: location, length: length)
        guard let parameter = AXValueCreate(.cfRange, &range) else { return nil }
        var value: CFTypeRef?
        guard AXUIElementCopyParameterizedAttributeValue(
                element, kAXBoundsForRangeParameterizedAttribute as CFString, parameter, &value) == .success,
              let value, CFGetTypeID(value) == AXValueGetTypeID() else { return nil }
        var rect = CGRect.zero
        guard AXValueGetValue(unsafeDowncast(value, to: AXValue.self), .cgRect, &rect),
              rect.height > 0, rect.origin.x.isFinite, rect.origin.y.isFinite else { return nil }
        return rect
    }

    /// 文字数0の範囲の位置を返さないアプリのため、隣の1文字の端で代用する。
    private func caretRect(in element: AXUIElement, position: Int) -> CGRect? {
        if let rect = bounds(of: element, location: position, length: 0), isPlausible(rect) { return rect }
        if position > 0, let previous = bounds(of: element, location: position - 1, length: 1) {
            return CGRect(x: previous.maxX, y: previous.minY, width: 0, height: previous.height)
        }
        if let next = bounds(of: element, location: position, length: 1) {
            return CGRect(x: next.minX, y: next.minY, width: 0, height: next.height)
        }
        return nil
    }

    private func isPlausible(_ rect: CGRect) -> Bool {
        if rect.height < 6 || rect.height > 300 { return false }
        if rect.width < 0 || rect.width > 120 { return false }
        // 画面の原点ぴったりは、位置が分からないときの値であることが多い。
        if rect.minX == 0 && rect.minY == 0 { return false }
        return ScreenInfo.shared.containsTopLeftPoint(CGPoint(x: rect.midX, y: rect.midY))
    }

    private func isReadOnly(_ element: AXUIElement) -> Bool {
        var role: CFTypeRef?
        if AXUIElementCopyAttributeValue(element, kAXRoleAttribute as CFString, &role) == .success,
           let role = role as? String, Self.editableRoles.contains(role) {
            return false
        }
        var settable = DarwinBoolean(false)
        if AXUIElementIsAttributeSettable(element, kAXValueAttribute as CFString, &settable) == .success {
            return !settable.boolValue
        }
        return false
    }
}
