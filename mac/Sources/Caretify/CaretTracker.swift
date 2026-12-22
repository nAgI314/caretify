import Foundation
import ApplicationServices

/// 専用スレッドでカレット位置を追う。相手アプリが応答しなくてもUIは止まらない。
final class CaretTracker {
    private let lock = NSLock()
    private let wake = DispatchSemaphore(value: 0)
    private var enabledFlag = false
    private var stopping = false
    private var latest: (caret: CGRect?, time: TimeInterval) = (nil, 0)

    init() {
        let thread = Thread { [weak self] in self?.run() }
        thread.name = "CaretTracker"
        thread.qualityOfService = .userInteractive
        thread.start()
    }

    var enabled: Bool {
        get { lock.lock(); defer { lock.unlock() }; return enabledFlag }
        set {
            lock.lock()
            enabledFlag = newValue
            latest = (nil, 0)
            lock.unlock()
            wake.signal()
        }
    }

    /// 直近のカレット位置。結果が古い(取得が詰まっている)場合は nil。
    var current: CGRect? {
        lock.lock(); defer { lock.unlock() }
        return enabledFlag && ProcessInfo.processInfo.systemUptime - latest.time < 1 ? latest.caret : nil
    }

    private func store(_ caret: CGRect?) {
        lock.lock()
        latest = (caret, ProcessInfo.processInfo.systemUptime)
        lock.unlock()
    }

    private func isStopping() -> Bool {
        lock.lock(); defer { lock.unlock() }
        return stopping
    }

    private func run() {
        let locator = CaretLocator()
        while !isStopping() {
            if !enabled {
                wake.wait()
                continue
            }
            // 許可がまだなら、許可されるまで待つ。
            guard AXIsProcessTrusted() else {
                store(nil)
                _ = wake.wait(timeout: .now() + 1.5)
                continue
            }
            let caret = locator.locate()
            store(caret)
            _ = wake.wait(timeout: .now() + (caret == nil ? 0.15 : 0.03))
        }
    }

    func stop() {
        lock.lock()
        stopping = true
        lock.unlock()
        wake.signal()
    }
}
