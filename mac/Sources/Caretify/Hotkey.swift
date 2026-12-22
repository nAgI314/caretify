import Carbon.HIToolbox

/// グローバルホットキー。アクセシビリティの許可なしで使える Carbon の API を使う。
final class Hotkey {
    var pressed: (() -> Void)?
    private var hotKeyRef: EventHotKeyRef?
    private var handlerRef: EventHandlerRef?

    init() {
        var spec = EventTypeSpec(eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyPressed))
        InstallEventHandler(GetApplicationEventTarget(), { _, _, userData in
            guard let userData else { return noErr }
            Unmanaged<Hotkey>.fromOpaque(userData).takeUnretainedValue().pressed?()
            return noErr
        }, 1, &spec, Unmanaged.passUnretained(self).toOpaque(), &handlerRef)
    }

    /// 登録できなければ false(他のアプリが使用中など)。modifiers は Carbon の値(cmdKey など)。
    func register(modifiers: UInt32, key: UInt32) -> Bool {
        unregister()
        let id = EventHotKeyID(signature: OSType(0x4341_5245), id: 1)  // 'CARE'
        return RegisterEventHotKey(key, modifiers, id, GetApplicationEventTarget(), 0, &hotKeyRef) == noErr
    }

    func unregister() {
        if let hotKeyRef { UnregisterEventHotKey(hotKeyRef) }
        hotKeyRef = nil
    }

    deinit {
        unregister()
        if let handlerRef { RemoveEventHandler(handlerRef) }
    }
}
