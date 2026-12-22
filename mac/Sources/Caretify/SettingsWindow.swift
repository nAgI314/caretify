import AppKit
import Carbon.HIToolbox
import UniformTypeIdentifiers

enum ExtraKind { case appear, disappear }

struct SettingsActions {
    var changed: () -> Void
    var setEnabled: (Bool) -> Void
    /// nil でサンプルに戻す。失敗したら例外を投げ、元のままにする。
    var changeGif: (URL?) throws -> Void
    /// 出現・消失用のGIFを差し替える。nil で外す。
    var changeExtraGif: (ExtraKind, URL?) throws -> Void
    var hasExtraGif: (ExtraKind) -> Bool
    var gifData: () -> Data?
    var suspendHotkey: () -> Void
    var resumeHotkey: () -> Void
    var closed: () -> Void
}

/// スライダー1本ぶんと、横に並ぶ数値入力欄。値は整数(スライダーの単位)で扱い、表示は divisor で割る。
private final class SliderRow: NSObject {
    let slider: NSSlider
    let field = NSTextField()
    private let min: Int
    private let max: Int
    private let divisor: Int
    private let apply: (Int) -> Void

    init(min: Int, max: Int, value: Int, divisor: Int, apply: @escaping (Int) -> Void) {
        slider = NSSlider(value: Double(value), minValue: Double(min), maxValue: Double(max), target: nil, action: nil)
        self.min = min
        self.max = max
        self.divisor = divisor
        self.apply = apply
        super.init()
        slider.target = self
        slider.action = #selector(sliderChanged(_:))
        slider.widthAnchor.constraint(equalToConstant: 220).isActive = true

        field.alignment = .right
        field.isEditable = true
        field.isBezeled = true
        field.bezelStyle = .squareBezel
        field.widthAnchor.constraint(equalToConstant: 60).isActive = true
        field.target = self
        field.action = #selector(fieldChanged(_:))
        // Enter だけでなく、欄から離れたときにも反映する。
        (field.cell as? NSTextFieldCell)?.sendsActionOnEndEditing = true
        show(value)
    }

    private func show(_ value: Int) {
        field.stringValue = divisor == 1 ? "\(value)" : String(format: "%.1f", Double(value) / Double(divisor))
    }

    @objc private func sliderChanged(_ sender: NSSlider) {
        let value = Int(sender.doubleValue.rounded())
        apply(value)
        show(value)
    }

    @objc private func fieldChanged(_ sender: NSTextField) {
        // 全角数字や読点まじりでも読めるようにして、読めなければ元の値に戻す。
        let text = sender.stringValue.trimmingCharacters(in: .whitespaces)
            .applyingTransform(.fullwidthToHalfwidth, reverse: false) ?? sender.stringValue
        guard let typed = Double(text), typed.isFinite else {
            show(Int(slider.doubleValue.rounded()))
            return
        }
        let value = Swift.min(Swift.max(Int((typed * Double(divisor)).rounded()), min), max)
        slider.doubleValue = Double(value)
        apply(value)
        show(value)
    }
}

/// チェックボックス1つぶん。ターゲット/アクションの受け口を兼ねる。
private final class CheckRow: NSObject {
    let button: NSButton
    private let apply: (Bool) -> Void

    init(title: String, value: Bool, apply: @escaping (Bool) -> Void) {
        button = NSButton(checkboxWithTitle: title, target: nil, action: nil)
        self.apply = apply
        super.init()
        button.state = value ? .on : .off
        button.target = self
        button.action = #selector(toggled)
    }

    @objc private func toggled() { apply(button.state == .on) }
}

/// クリック時にクロージャを呼ぶボタン。
private final class ActionButton: NSButton {
    private let handler: () -> Void

    init(title: String, handler: @escaping () -> Void) {
        self.handler = handler
        super.init(frame: .zero)
        self.title = title
        bezelStyle = .rounded
        target = self
        action = #selector(clicked)
    }

    required init?(coder: NSCoder) { fatalError("init(coder:) is not supported") }

    @objc private func clicked() { handler() }
}

/// クリックしてからキーを押すと、そのショートカットを記録する欄。
private final class HotkeyField: NSTextField {
    var onBegin: (() -> Void)?
    var onEnd: (() -> Void)?
    var onCapture: ((UInt32, UInt32, String) -> Void)?
    private var armed = false

    override var acceptsFirstResponder: Bool { armed }

    override func mouseDown(with event: NSEvent) {
        armed = true
        window?.makeFirstResponder(self)
    }

    override func becomeFirstResponder() -> Bool {
        guard super.becomeFirstResponder() else { return false }
        onBegin?()
        return true
    }

    override func resignFirstResponder() -> Bool {
        armed = false
        onEnd?()
        return super.resignFirstResponder()
    }

    override func keyDown(with event: NSEvent) {
        if event.keyCode == UInt16(kVK_Escape) {
            window?.makeFirstResponder(nil)
            return
        }
        var modifiers = 0
        if event.modifierFlags.contains(.control) { modifiers |= controlKey }
        if event.modifierFlags.contains(.option) { modifiers |= optionKey }
        if event.modifierFlags.contains(.shift) { modifiers |= shiftKey }
        if event.modifierFlags.contains(.command) { modifiers |= cmdKey }
        // 普通の入力と区別するため、Ctrl / Option / Command のどれかを必須にする。
        guard modifiers & (controlKey | optionKey | cmdKey) != 0 else { NSSound.beep(); return }

        var label = event.charactersIgnoringModifiers?.uppercased() ?? ""
        if label == " " { label = "Space" }
        if label.isEmpty { label = "Key\(event.keyCode)" }
        onCapture?(UInt32(modifiers), UInt32(event.keyCode), label)
        window?.makeFirstResponder(nil)
    }
}

final class SettingsWindow: NSObject, NSWindowDelegate {
    let window: NSWindow
    private let settings: AppSettings
    private let actions: SettingsActions
    private let preview = NSImageView()
    private let enabledBox = NSButton(checkboxWithTitle: "GIFを表示する", target: nil, action: nil)
    private let hotkeyField = HotkeyField(string: "")
    private var rows: [SliderRow] = []
    private var checks: [CheckRow] = []
    private var buttons: [ActionButton] = []

    init(settings: AppSettings, actions: SettingsActions) {
        self.settings = settings
        self.actions = actions
        window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 480, height: 400),
                          styleMask: [.titled, .closable], backing: .buffered, defer: false)
        super.init()

        window.title = "Caretify 設定"
        window.isReleasedWhenClosed = false
        window.delegate = self

        let stack = NSStackView()
        stack.orientation = .vertical
        stack.alignment = .leading
        stack.spacing = 10
        stack.edgeInsets = NSEdgeInsets(top: 16, left: 16, bottom: 16, right: 16)

        preview.imageScaling = .scaleProportionallyUpOrDown
        preview.animates = true
        preview.wantsLayer = true
        preview.layer?.backgroundColor = NSColor.quaternaryLabelColor.cgColor
        preview.widthAnchor.constraint(equalToConstant: 440).isActive = true
        preview.heightAnchor.constraint(equalToConstant: 120).isActive = true
        reloadPreview()
        stack.addArrangedSubview(preview)

        let choose = NSButton(title: "GIFを選ぶ...", target: self, action: #selector(chooseGif))
        let sample = NSButton(title: "サンプルに戻す", target: self, action: #selector(resetGif))
        stack.addArrangedSubview(NSStackView(views: [choose, sample]))

        addSlider(stack, "倍率(行の高さ比)", 5, 100, Int((settings.scale * 10).rounded()), divisor: 10, suffix: "倍",
                  { settings.scale = Double($0) / 10 })
        addSlider(stack, "横の位置", -300, 300, settings.offsetX, { settings.offsetX = $0 })
        addSlider(stack, "縦の位置", -300, 300, settings.offsetY, { settings.offsetY = $0 })
        addSlider(stack, "不透明度", 10, 100, settings.opacity, { settings.opacity = $0 })
        addSlider(stack, "再生速度", 25, 400, settings.speed, { settings.speed = $0 })

        addCheck(stack, "同じ行で左へ動くとき、左右反転する", settings.flipOnLeft) { settings.flipOnLeft = $0 }
        addExtra(stack, "出てくるときのGIF", .appear, { settings.appearEnabled }, { settings.appearEnabled = $0 })
        addExtra(stack, "消えるときのGIF", .disappear, { settings.disappearEnabled }, { settings.disappearEnabled = $0 })

        hotkeyField.isEditable = false
        hotkeyField.isSelectable = false
        hotkeyField.isBezeled = true
        hotkeyField.bezelStyle = .roundedBezel
        hotkeyField.alignment = .center
        hotkeyField.stringValue = settings.hotkeyDescription
        hotkeyField.widthAnchor.constraint(equalToConstant: 180).isActive = true
        hotkeyField.onBegin = { [weak self] in
            self?.hotkeyField.stringValue = "キーを押してください"
            self?.actions.suspendHotkey()
        }
        hotkeyField.onEnd = { [weak self] in
            guard let self else { return }
            self.hotkeyField.stringValue = self.settings.hotkeyDescription
            self.actions.resumeHotkey()
        }
        hotkeyField.onCapture = { [weak self] modifiers, key, label in
            guard let self else { return }
            self.settings.hotkeyModifiers = modifiers
            self.settings.hotkeyKey = key
            self.settings.hotkeyLabel = label
            self.actions.changed()
        }
        let hotkeyLabel = NSTextField(labelWithString: "ON/OFFのキー(クリックして入力)")
        stack.addArrangedSubview(NSStackView(views: [hotkeyLabel, hotkeyField]))

        enabledBox.state = settings.enabled ? .on : .off
        enabledBox.target = self
        enabledBox.action = #selector(enabledToggled)
        stack.addArrangedSubview(enabledBox)

        window.contentView = stack
        window.setContentSize(stack.fittingSize)
        window.center()
    }

    func show() {
        NSApp.activate(ignoringOtherApps: true)
        window.makeKeyAndOrderFront(nil)
    }

    func reflectEnabled() { enabledBox.state = settings.enabled ? .on : .off }

    func reloadPreview() {
        preview.image = actions.gifData().flatMap { NSImage(data: $0) }
    }

    func windowWillClose(_ notification: Notification) {
        window.makeFirstResponder(nil)
        actions.closed()
    }

    private func addCheck(_ stack: NSStackView, _ title: String, _ value: Bool, _ apply: @escaping (Bool) -> Void) {
        stack.addArrangedSubview(makeCheck(title, value, apply))
    }

    private func makeCheck(_ title: String, _ value: Bool, _ apply: @escaping (Bool) -> Void) -> NSButton {
        let row = CheckRow(title: title, value: value) { [weak self] in
            apply($0)
            self?.actions.changed()
        }
        checks.append(row)
        return row.button
    }

    /// 出現・消失用のGIFの行: ON/OFF、選ぶ、外す。GIFを選ぶと自動でONになる。
    private func addExtra(_ stack: NSStackView, _ title: String, _ kind: ExtraKind,
                          _ isEnabled: @escaping () -> Bool, _ setEnabled: @escaping (Bool) -> Void) {
        let check = makeCheck(title, isEnabled(), setEnabled)
        let status = NSTextField(labelWithString: "")
        let refresh = { [weak self] in
            guard let self else { return }
            status.stringValue = self.actions.hasExtraGif(kind) ? "" : "(GIF未設定)"
            check.state = isEnabled() ? .on : .off
        }
        let choose = ActionButton(title: "選ぶ...") { [weak self] in
            let panel = NSOpenPanel()
            panel.allowedContentTypes = [.gif]
            panel.allowsMultipleSelection = false
            panel.canChooseDirectories = false
            guard panel.runModal() == .OK, let url = panel.url else { return }
            self?.tryExtra(kind, url)
            refresh()
        }
        let clear = ActionButton(title: "外す") { [weak self] in
            self?.tryExtra(kind, nil)
            refresh()
        }
        buttons.append(contentsOf: [choose, clear])
        refresh()
        stack.addArrangedSubview(NSStackView(views: [check, choose, clear, status]))
    }

    private func tryExtra(_ kind: ExtraKind, _ url: URL?) {
        do {
            try actions.changeExtraGif(kind, url)
        } catch {
            let alert = NSAlert()
            alert.messageText = "GIFを読み込めません"
            alert.informativeText = error.localizedDescription
            alert.runModal()
        }
    }

    private func addSlider(_ stack: NSStackView, _ title: String, _ min: Int, _ max: Int, _ value: Int,
                           divisor: Int = 1, suffix: String = "%", _ apply: @escaping (Int) -> Void) {
        let row = SliderRow(min: min, max: max, value: value, divisor: divisor, apply: { [weak self] in
            apply($0)
            self?.actions.changed()
        })
        rows.append(row)
        let label = NSTextField(labelWithString: title)
        label.widthAnchor.constraint(equalToConstant: 130).isActive = true
        stack.addArrangedSubview(NSStackView(views: [label, row.slider, row.field, NSTextField(labelWithString: suffix)]))
    }

    @objc private func enabledToggled() {
        actions.setEnabled(enabledBox.state == .on)
    }

    @objc private func chooseGif() {
        let panel = NSOpenPanel()
        panel.allowedContentTypes = [.gif]
        panel.allowsMultipleSelection = false
        panel.canChooseDirectories = false
        guard panel.runModal() == .OK, let url = panel.url else { return }
        tryChangeGif(url)
    }

    @objc private func resetGif() { tryChangeGif(nil) }

    private func tryChangeGif(_ url: URL?) {
        do {
            try actions.changeGif(url)
            reloadPreview()
        } catch {
            let alert = NSAlert()
            alert.messageText = "GIFを読み込めません"
            alert.informativeText = error.localizedDescription
            alert.runModal()
        }
    }
}
