import CoreGraphics

/// 座標はすべて画面左上が原点(Accessibility APIと同じ)。
enum Placement {
    private static let maxHeight: CGFloat = 512

    /// カレット矩形と設定から、GIFを描く画面上の矩形を求める。
    static func compute(caret: CGRect, gif: CGSize, settings: AppSettings) -> CGRect {
        let height = min(max((caret.height * settings.scale).rounded(), 1), maxHeight)
        let width = max(1, (height * gif.width / gif.height).rounded())
        let centerX = caret.midX + caret.height * Double(settings.offsetX) / 100
        let centerY = caret.midY + caret.height * Double(settings.offsetY) / 100
        return CGRect(x: (centerX - width / 2).rounded(), y: (centerY - height / 2).rounded(),
                      width: width, height: height)
    }
}
