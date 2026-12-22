import AppKit

/// 画面の配置。AppKitはメインスレッド専用なので、メインで更新した値を他のスレッドへ渡す。
final class ScreenInfo {
    static let shared = ScreenInfo()

    private let lock = NSLock()
    private var frames: [CGRect] = []
    private var height: CGFloat = 0

    /// メインスレッドで呼ぶ。
    func refresh() {
        let screens = NSScreen.screens
        lock.lock()
        frames = screens.map(\.frame)
        height = screens.first?.frame.height ?? 0
        lock.unlock()
    }

    /// 主画面の高さ。左上原点(AX)と左下原点(Cocoa)の変換に使う。
    var primaryHeight: CGFloat {
        lock.lock(); defer { lock.unlock() }
        return height
    }

    /// 左上原点の点が、どれかの画面に入っているか。
    func containsTopLeftPoint(_ point: CGPoint) -> Bool {
        lock.lock(); defer { lock.unlock() }
        let cocoa = CGPoint(x: point.x, y: height - point.y)
        return frames.contains { $0.contains(cocoa) }
    }
}
