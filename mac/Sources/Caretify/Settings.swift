import Carbon.HIToolbox
import Foundation

final class AppSettings: Codable {
    var enabled = true
    /// 設定フォルダ内のGIFのファイル名。nil なら同梱のサンプル。
    var gifFile: String?
    /// GIFの高さ = カレットの高さ × scale
    var scale = 2.0
    /// カレット中央からのずれ(カレットの高さに対する%)
    var offsetX = 0
    var offsetY = 0
    var opacity = 100
    var speed = 100
    /// 同じ行でカレットが左へ動くとき、GIFを左右反転する。
    var flipOnLeft = true
    /// カレットが上へ動くときジャンプし、下へ動くときは落ちてくる。
    var jumpOnVertical = true
    var appearEnabled = false
    /// カレットが現れるときのGIF(設定フォルダ内のファイル名)。
    var appearGifFile: String?
    var disappearEnabled = false
    var disappearGifFile: String?
    var hotkeyModifiers = UInt32(controlKey | optionKey)
    var hotkeyKey = UInt32(kVK_ANSI_G)
    var hotkeyLabel = "G"

    enum CodingKeys: String, CodingKey {
        case enabled, gifFile, scale, offsetX, offsetY, opacity, speed, hotkeyModifiers, hotkeyKey, hotkeyLabel
        case flipOnLeft, jumpOnVertical, appearEnabled, appearGifFile, disappearEnabled, disappearGifFile
    }

    init() {}

    required init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        enabled = try c.decodeIfPresent(Bool.self, forKey: .enabled) ?? enabled
        gifFile = try c.decodeIfPresent(String.self, forKey: .gifFile)
        scale = try c.decodeIfPresent(Double.self, forKey: .scale) ?? scale
        offsetX = try c.decodeIfPresent(Int.self, forKey: .offsetX) ?? offsetX
        offsetY = try c.decodeIfPresent(Int.self, forKey: .offsetY) ?? offsetY
        opacity = try c.decodeIfPresent(Int.self, forKey: .opacity) ?? opacity
        speed = try c.decodeIfPresent(Int.self, forKey: .speed) ?? speed
        flipOnLeft = try c.decodeIfPresent(Bool.self, forKey: .flipOnLeft) ?? flipOnLeft
        jumpOnVertical = try c.decodeIfPresent(Bool.self, forKey: .jumpOnVertical) ?? jumpOnVertical
        appearEnabled = try c.decodeIfPresent(Bool.self, forKey: .appearEnabled) ?? appearEnabled
        appearGifFile = try c.decodeIfPresent(String.self, forKey: .appearGifFile)
        disappearEnabled = try c.decodeIfPresent(Bool.self, forKey: .disappearEnabled) ?? disappearEnabled
        disappearGifFile = try c.decodeIfPresent(String.self, forKey: .disappearGifFile)
        hotkeyModifiers = try c.decodeIfPresent(UInt32.self, forKey: .hotkeyModifiers) ?? hotkeyModifiers
        hotkeyKey = try c.decodeIfPresent(UInt32.self, forKey: .hotkeyKey) ?? hotkeyKey
        hotkeyLabel = try c.decodeIfPresent(String.self, forKey: .hotkeyLabel) ?? hotkeyLabel
    }

    func normalize() {
        scale = scale.isFinite ? min(max(scale, 0.5), 10) : 2.0
        offsetX = min(max(offsetX, -300), 300)
        offsetY = min(max(offsetY, -300), 300)
        opacity = min(max(opacity, 10), 100)
        speed = min(max(speed, 25), 400)
        // 設定ファイル経由で設定フォルダの外を指さないようにする。
        if let name = gifFile { gifFile = (name as NSString).lastPathComponent }
        if gifFile?.isEmpty == true { gifFile = nil }
        appearGifFile = Self.safeName(appearGifFile)
        disappearGifFile = Self.safeName(disappearGifFile)
    }

    private static func safeName(_ name: String?) -> String? {
        guard let name else { return nil }
        let safe = (name as NSString).lastPathComponent
        return safe.isEmpty ? nil : safe
    }

    var hotkeyDescription: String {
        var text = ""
        if hotkeyModifiers & UInt32(controlKey) != 0 { text += "⌃" }
        if hotkeyModifiers & UInt32(optionKey) != 0 { text += "⌥" }
        if hotkeyModifiers & UInt32(shiftKey) != 0 { text += "⇧" }
        if hotkeyModifiers & UInt32(cmdKey) != 0 { text += "⌘" }
        return text + hotkeyLabel
    }
}

struct SettingsStore {
    let directory: URL

    static var defaultDirectory: URL {
        FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0]
            .appendingPathComponent("Caretify", isDirectory: true)
    }

    private var settingsURL: URL { directory.appendingPathComponent("settings.json") }

    func load() -> AppSettings {
        guard let data = try? Data(contentsOf: settingsURL) else { return AppSettings() }
        do {
            let settings = try JSONDecoder().decode(AppSettings.self, from: data)
            settings.normalize()
            return settings
        } catch {
            // 壊れた設定は退避して既定値で起動する。
            let backup = settingsURL.appendingPathExtension("bak")
            try? FileManager.default.removeItem(at: backup)
            try? FileManager.default.copyItem(at: settingsURL, to: backup)
            return AppSettings()
        }
    }

    func save(_ settings: AppSettings) throws {
        try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.prettyPrinted, .sortedKeys]
        try encoder.encode(settings).write(to: settingsURL, options: .atomic)
    }

    /// 設定のGIFを読む。無ければ同梱のサンプル。
    func gifData(for settings: AppSettings) throws -> Data {
        if let name = settings.gifFile {
            let url = directory.appendingPathComponent(name)
            if FileManager.default.fileExists(atPath: url.path) { return try Data(contentsOf: url) }
        }
        guard let sample = Bundle.main.url(forResource: "sample", withExtension: "gif") else {
            throw GifError.invalid("同梱のGIFがありません。")
        }
        return try Data(contentsOf: sample)
    }

    /// 設定フォルダ内のGIFを読む。名前が nil や存在しないときは nil。
    func optionalGifData(named name: String?) -> Data? {
        guard let name else { return nil }
        return try? Data(contentsOf: directory.appendingPathComponent(name))
    }

    /// 選ばれたGIFを設定フォルダへコピーし、保存名を返す。prefix は用途ごとの名前の頭。
    func importGif(from source: URL, prefix: String = "cursor") throws -> String {
        try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)
        let stamp = Int(Date().timeIntervalSince1970 * 1000)
        let name = "\(prefix)-\(stamp).gif"
        try FileManager.default.copyItem(at: source, to: directory.appendingPathComponent(name))
        return name
    }

    /// 使われなくなった取り込み済みGIFを消す。
    func removeUnused(keeping settings: AppSettings) {
        let files = (try? FileManager.default.contentsOfDirectory(atPath: directory.path)) ?? []
        let used = [settings.gifFile, settings.appearGifFile, settings.disappearGifFile]
        for file in files where file.hasSuffix(".gif") && !used.contains(file) {
            let ours = ["cursor-", "appear-", "disappear-"].contains { file.hasPrefix($0) }
            if ours { try? FileManager.default.removeItem(at: directory.appendingPathComponent(file)) }
        }
    }
}
