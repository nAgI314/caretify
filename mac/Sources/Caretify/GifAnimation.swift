import AppKit
import ImageIO

enum GifError: LocalizedError {
    case invalid(String)
    var errorDescription: String? {
        switch self { case .invalid(let message): return message }
    }
}

/// 読み込み済みのGIF。フレームは合成後の完全な画像として保持する。
final class GifAnimation {
    private static let maxFrameHeight = 512
    private static let maxDecodedBytes = 256 * 1024 * 1024

    let frames: [CGImage]
    let delays: [Double]  // ミリ秒
    let totalMilliseconds: Double

    var size: CGSize { CGSize(width: frames[0].width, height: frames[0].height) }

    private init(frames: [CGImage], delays: [Double]) {
        self.frames = frames
        self.delays = delays
        totalMilliseconds = delays.reduce(0, +)
    }

    func frameIndex(at milliseconds: Double) -> Int {
        var t = milliseconds.truncatingRemainder(dividingBy: totalMilliseconds)
        for (index, delay) in delays.enumerated() {
            t -= delay
            if t < 0 { return index }
        }
        return delays.count - 1
    }

    /// ループせず、最後のコマで止まる版。1回だけ再生する演出に使う。
    func frameIndexClamped(at milliseconds: Double) -> Int {
        milliseconds >= totalMilliseconds ? delays.count - 1 : frameIndex(at: max(0, milliseconds))
    }

    static func load(_ data: Data) throws -> GifAnimation {
        guard let source = CGImageSourceCreateWithData(data as CFData, nil) else {
            throw GifError.invalid("画像として読み込めません。")
        }
        guard (CGImageSourceGetType(source) as String?) == "com.compuserve.gif" else {
            throw GifError.invalid("GIFファイルではありません。")
        }
        let count = CGImageSourceGetCount(source)
        guard count > 0, let first = CGImageSourceCreateImageAtIndex(source, 0, nil) else {
            throw GifError.invalid("画像として読み込めません。")
        }

        let shrink = min(1.0, Double(maxFrameHeight) / Double(first.height))
        let width = max(1, Int(Double(first.width) * shrink))
        let height = max(1, Int(Double(first.height) * shrink))
        if width * height * 4 * count > maxDecodedBytes {
            throw GifError.invalid("GIFが大きすぎます。サイズかコマ数を減らしてください。")
        }

        var frames: [CGImage] = []
        var delays: [Double] = []
        for index in 0..<count {
            guard let image = CGImageSourceCreateImageAtIndex(source, index, nil),
                  let scaled = redraw(image, width: width, height: height) else {
                throw GifError.invalid("画像として読み込めません。")
            }
            frames.append(scaled)

            let properties = CGImageSourceCopyPropertiesAtIndex(source, index, nil) as? [CFString: Any]
            let gif = properties?[kCGImagePropertyGIFDictionary] as? [CFString: Any]
            let seconds = (gif?[kCGImagePropertyGIFUnclampedDelayTime] as? Double)
                ?? (gif?[kCGImagePropertyGIFDelayTime] as? Double) ?? 0
            // ブラウザと同じく、10ms以下は100msとして扱う。
            delays.append(seconds <= 0.01 ? 100 : seconds * 1000)
        }
        return GifAnimation(frames: frames, delays: delays)
    }

    /// 事前乗算済みRGBAの同じ形式へそろえて描き直す。
    private static func redraw(_ image: CGImage, width: Int, height: Int) -> CGImage? {
        guard let context = CGContext(
            data: nil, width: width, height: height, bitsPerComponent: 8, bytesPerRow: 0,
            space: CGColorSpaceCreateDeviceRGB(),
            bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { return nil }
        context.interpolationQuality = .high
        context.draw(image, in: CGRect(x: 0, y: 0, width: width, height: height))
        return context.makeImage()
    }
}
