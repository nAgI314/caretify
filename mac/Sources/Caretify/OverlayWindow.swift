import AppKit

private final class OverlayView: NSView {
    var image: CGImage?

    override func draw(_ dirtyRect: NSRect) {
        guard let image, let context = NSGraphicsContext.current?.cgContext else { return }
        context.clear(bounds)
        context.interpolationQuality = .high
        context.draw(image, in: bounds)
    }
}

/// クリックを透過し、フォーカスを奪わない最前面の透明ウィンドウ。
final class OverlayWindow {
    private let window: NSWindow
    private let view = OverlayView()
    private var shown: (bounds: CGRect, frame: Int, opacity: Int)?
    private var animation: GifAnimation?

    init() {
        window = NSWindow(contentRect: .zero, styleMask: .borderless, backing: .buffered, defer: false)
        window.isOpaque = false
        window.backgroundColor = .clear
        window.hasShadow = false
        window.ignoresMouseEvents = true
        window.level = .screenSaver
        window.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary, .ignoresCycle]
        window.isReleasedWhenClosed = false
        window.contentView = view
    }

    func setAnimation(_ animation: GifAnimation) {
        hide()
        self.animation = animation
    }

    /// bounds は左上原点の画面座標。
    func render(bounds: CGRect, frame: Int, opacity: Int) {
        guard let animation, frame < animation.frames.count else { return }
        if let shown, shown.bounds == bounds, shown.frame == frame, shown.opacity == opacity { return }

        let cocoa = CGRect(x: bounds.minX, y: ScreenInfo.shared.primaryHeight - bounds.maxY,
                           width: bounds.width, height: bounds.height)
        if shown?.bounds != bounds { window.setFrame(cocoa, display: false) }
        view.image = animation.frames[frame]
        view.needsDisplay = true
        window.alphaValue = CGFloat(opacity) / 100
        if shown == nil { window.orderFrontRegardless() }
        shown = (bounds, frame, opacity)
    }

    func hide() {
        guard shown != nil else { return }
        window.orderOut(nil)
        shown = nil
    }
}
