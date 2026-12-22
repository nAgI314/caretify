import AppKit
import ApplicationServices

final class AppController: NSObject, NSApplicationDelegate, NSMenuDelegate {
    private let store = SettingsStore(directory: SettingsStore.defaultDirectory)
    private let settings: AppSettings
    private var animation: GifAnimation
    private var appearAnimation: GifAnimation?
    private var disappearAnimation: GifAnimation?
    private let motion = CaretMotion()
    private let overlay = OverlayWindow()
    private let tracker = CaretTracker()
    private let hotkey = Hotkey()
    private let startTime = ProcessInfo.processInfo.systemUptime

    private var statusItem: NSStatusItem?
    private var enabledItem: NSMenuItem?
    private var permissionItem: NSMenuItem?
    private var hotkeyWarningItem: NSMenuItem?
    private var frameTimer: Timer?
    private var saveTimer: Timer?
    private var settingsWindow: SettingsWindow?

    override init() {
        let store = SettingsStore(directory: SettingsStore.defaultDirectory)
        let settings = store.load()
        if let animation = try? GifAnimation.load(store.gifData(for: settings)) {
            self.animation = animation
        } else {
            settings.gifFile = nil
            // 同梱のサンプルは必ず読める前提。読めなければ起動できない。
            self.animation = try! GifAnimation.load(store.gifData(for: settings))
        }
        self.settings = settings
        super.init()
    }

    func applicationDidFinishLaunching(_ notification: Notification) {
        ScreenInfo.shared.refresh()
        NotificationCenter.default.addObserver(
            forName: NSApplication.didChangeScreenParametersNotification, object: nil, queue: .main
        ) { _ in ScreenInfo.shared.refresh() }

        appearAnimation = store.optionalGifData(named: settings.appearGifFile).flatMap { try? GifAnimation.load($0) }
        disappearAnimation = store.optionalGifData(named: settings.disappearGifFile)
            .flatMap { try? GifAnimation.load($0) }
        buildStatusItem()

        hotkey.pressed = { [weak self] in
            guard let self else { return }
            self.setEnabled(!self.settings.enabled)
        }
        registerHotkey()

        let timer = Timer(timeInterval: 0.015, repeats: true) { [weak self] _ in self?.draw() }
        RunLoop.main.add(timer, forMode: .common)
        frameTimer = timer

        setEnabled(settings.enabled)

        if !AXIsProcessTrusted() {
            // システムの許可ダイアログを出す。許可されるまでトラッカーが待ち続ける。
            _ = AXIsProcessTrustedWithOptions(["AXTrustedCheckOptionPrompt": true] as CFDictionary)
        }
    }

    func applicationWillTerminate(_ notification: Notification) {
        saveNow()
        tracker.stop()
        hotkey.unregister()
        overlay.hide()
    }

    // MARK: - メニュー

    private func buildStatusItem() {
        let item = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        let menu = NSMenu()
        menu.delegate = self

        let enabled = NSMenuItem(title: "表示する", action: #selector(toggleEnabled), keyEquivalent: "")
        enabled.target = self
        menu.addItem(enabled)
        enabledItem = enabled

        let preferences = NSMenuItem(title: "設定...", action: #selector(showSettings), keyEquivalent: ",")
        preferences.target = self
        menu.addItem(preferences)

        let permission = NSMenuItem(title: "アクセシビリティの許可が必要です...",
                                    action: #selector(openAccessibilitySettings), keyEquivalent: "")
        permission.target = self
        menu.addItem(permission)
        permissionItem = permission

        let warning = NSMenuItem(title: "ショートカットキーを登録できません", action: nil, keyEquivalent: "")
        warning.isEnabled = false
        menu.addItem(warning)
        hotkeyWarningItem = warning

        menu.addItem(.separator())
        let quit = NSMenuItem(title: "終了", action: #selector(NSApplication.terminate(_:)), keyEquivalent: "q")
        menu.addItem(quit)

        item.menu = menu
        statusItem = item
        updateIcon()
    }

    func menuNeedsUpdate(_ menu: NSMenu) {
        permissionItem?.isHidden = AXIsProcessTrusted()
        enabledItem?.state = settings.enabled ? .on : .off
    }

    @objc private func toggleEnabled() { setEnabled(!settings.enabled) }

    @objc private func openAccessibilitySettings() {
        if let url = URL(string:
            "x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility") {
            NSWorkspace.shared.open(url)
        }
    }

    @objc private func showSettings() {
        if settingsWindow == nil {
            settingsWindow = SettingsWindow(settings: settings, actions: SettingsActions(
                changed: { [weak self] in self?.queueSave() },
                setEnabled: { [weak self] in self?.setEnabled($0) },
                changeGif: { [weak self] in try self?.changeGif($0) },
                changeExtraGif: { [weak self] in try self?.changeExtraGif($0, $1) },
                hasExtraGif: { [weak self] kind in
                    (kind == .appear ? self?.appearAnimation : self?.disappearAnimation) != nil
                },
                gifData: { [weak self] in
                    guard let self else { return nil }
                    return try? self.store.gifData(for: self.settings)
                },
                suspendHotkey: { [weak self] in self?.hotkey.unregister() },
                resumeHotkey: { [weak self] in self?.registerHotkey() },
                closed: { [weak self] in
                    self?.settingsWindow = nil
                    self?.saveNow()
                }))
        }
        settingsWindow?.show()
    }

    // MARK: - 動作

    private func draw() {
        if !settings.enabled {
            // 表示OFFのときは、消失の演出も出さない。再びONにしたら最初から始める。
            motion.clear()
            overlay.hide()
            return
        }
        let now = (ProcessInfo.processInfo.systemUptime - startTime) * 1000
        let scene = motion.update(now: now, caret: tracker.current, options: motionOptions())
        if scene.phase == .none {
            overlay.hide()
            return
        }

        let target: GifAnimation
        switch scene.phase {
        case .appear: target = appearAnimation ?? animation
        case .disappear: target = disappearAnimation ?? animation
        default: target = animation
        }
        let speed = Double(settings.speed) / 100
        // 出現と消失は1回だけ再生する。本体はループする。
        let frame = target === animation
            ? target.frameIndex(at: now * speed)
            : target.frameIndexClamped(at: scene.elapsedMs * speed)
        let bounds = Placement.compute(caret: scene.caret, gif: target.size, settings: settings)
        overlay.render(animation: target, bounds: bounds, frame: frame, flipped: scene.flipped,
                       opacity: settings.opacity)
    }

    private func motionOptions() -> MotionOptions {
        let speed = Double(settings.speed) / 100
        return MotionOptions(
            flip: settings.flipOnLeft,
            jump: false,  // 上下のジャンプ/落下は一旦なし(CaretMotion には実装が残っている)
            appearMs: settings.appearEnabled ? appearAnimation.map { $0.totalMilliseconds / speed } : nil,
            disappearMs: settings.disappearEnabled ? disappearAnimation.map { $0.totalMilliseconds / speed } : nil)
    }

    private func setEnabled(_ enabled: Bool) {
        settings.enabled = enabled
        tracker.enabled = enabled
        enabledItem?.state = enabled ? .on : .off
        if !enabled { overlay.hide() }
        settingsWindow?.reflectEnabled()
        queueSave()
    }

    private func registerHotkey() {
        let ok = hotkey.register(modifiers: settings.hotkeyModifiers, key: settings.hotkeyKey)
        hotkeyWarningItem?.isHidden = ok
    }

    /// 出現・消失用のGIFを差し替える。nil で外す。読み込めない場合は元のままにして例外を投げる。
    private func changeExtraGif(_ kind: ExtraKind, _ source: URL?) throws {
        var name: String?
        var loaded: GifAnimation?
        if let source {
            loaded = try GifAnimation.load(Data(contentsOf: source))  // 先に検証する
            name = try store.importGif(from: source, prefix: kind == .appear ? "appear" : "disappear")
        }
        overlay.hide()
        switch kind {
        case .appear:
            settings.appearGifFile = name
            settings.appearEnabled = name != nil
            appearAnimation = loaded
        case .disappear:
            settings.disappearGifFile = name
            settings.disappearEnabled = name != nil
            disappearAnimation = loaded
        }
        saveNow()
        store.removeUnused(keeping: settings)
    }

    /// GIFを差し替える。読み込めない場合は元のままにして例外を投げる。
    private func changeGif(_ source: URL?) throws {
        var newName: String?
        if let source {
            _ = try GifAnimation.load(Data(contentsOf: source))  // 先に検証する
            newName = try store.importGif(from: source)
        }
        let previous = settings.gifFile
        settings.gifFile = newName
        do {
            animation = try GifAnimation.load(store.gifData(for: settings))
        } catch {
            settings.gifFile = previous
            throw error
        }
        overlay.hide()
        saveNow()
        store.removeUnused(keeping: settings)
        updateIcon()
    }

    private func updateIcon() {
        let frame = animation.frames[0]
        let side: CGFloat = 18
        let image = NSImage(size: NSSize(width: side, height: side), flipped: false) { rect in
            guard let context = NSGraphicsContext.current?.cgContext else { return false }
            let ratio = CGFloat(frame.width) / CGFloat(frame.height)
            let size = ratio >= 1 ? CGSize(width: rect.width, height: rect.width / ratio)
                                  : CGSize(width: rect.height * ratio, height: rect.height)
            context.interpolationQuality = .high
            context.draw(frame, in: CGRect(x: (rect.width - size.width) / 2, y: (rect.height - size.height) / 2,
                                           width: size.width, height: size.height))
            return true
        }
        statusItem?.button?.image = image
    }

    private func queueSave() {
        saveTimer?.invalidate()
        saveTimer = Timer.scheduledTimer(withTimeInterval: 0.5, repeats: false) { [weak self] _ in
            self?.saveNow()
        }
    }

    private func saveNow() {
        saveTimer?.invalidate()
        saveTimer = nil
        try? store.save(settings)
    }
}
