import CoreGraphics
import Foundation

enum ScenePhase { case none, main, appear, disappear }

/// 1フレームぶんの描画内容。caret は動きを反映した後の位置(左上原点)。
struct Scene {
    var phase: ScenePhase
    var caret: CGRect
    var flipped: Bool
    var elapsedMs: Double

    static let hidden = Scene(phase: .none, caret: .zero, flipped: false, elapsedMs: 0)
}

/// appearMs / disappearMs が nil なら、その演出は使わない。
struct MotionOptions {
    var flip: Bool
    var jump: Bool
    var appearMs: Double?
    var disappearMs: Double?
}

/// カレットの動きから、反転・ジャンプ・落下・出現/消失の演出を決める。時刻は呼び出し側が渡す(ミリ秒)。
/// Windows版の CaretMotion.cs と同じ動き。
final class CaretMotion {
    /// 取得が一瞬途切れても消失扱いにしない猶予。
    private let nullGraceMs = 120.0
    private let minHorizontalStep = 1.0
    private let lineFraction = 0.6
    private let maxLines = 6.0
    private let fallMs = 350.0
    private let jumpMs = 450.0

    private var phase = ScenePhase.none
    private var last: CGRect?
    private var phaseStart = 0.0
    private var nullSince = -1.0
    private var flipped = false

    private var motionStart = -1.0
    private var motionFrom = 0.0
    private var motionDuration = 0.0
    private var motionArc = 0.0
    private var motionUp = false

    func update(now: Double, caret: CGRect?, options: MotionOptions) -> Scene {
        guard let caret else { return updateWithoutCaret(now: now, options: options) }

        nullSince = -1
        if phase == .none || phase == .disappear {
            // 新しく現れた。前の位置とのつながりは無いので、動きの判定も引き継がない。
            last = nil
            motionStart = -1
            begin(options.appearMs == nil ? .main : .appear, now: now)
        } else if phase == .appear {
            if let appear = options.appearMs {
                if now - phaseStart >= appear { begin(.main, now: now) }
            } else {
                begin(.main, now: now)
            }
        }

        if let previous = last { track(previous: previous, caret: caret, now: now, options: options) }
        last = caret
        return Scene(phase: phase, caret: shifted(caret, now: now), flipped: flipped, elapsedMs: now - phaseStart)
    }

    private func updateWithoutCaret(now: Double, options: MotionOptions) -> Scene {
        if phase == .none { return .hidden }

        if phase == .main || phase == .appear {
            guard options.disappearMs != nil, last != nil else { return reset() }
            if nullSince < 0 { nullSince = now }
            if now - nullSince < nullGraceMs { return current(now: now) }
            begin(.disappear, now: now)
        }

        guard let duration = options.disappearMs, now - phaseStart < duration else { return reset() }
        return current(now: now)
    }

    /// 表示をOFFにしたときなど、演出の途中状態を捨てる。
    func clear() { _ = reset() }

    private func reset() -> Scene {
        phase = .none
        last = nil
        nullSince = -1
        motionStart = -1
        return .hidden
    }

    private func current(now: Double) -> Scene {
        Scene(phase: phase, caret: shifted(last ?? .zero, now: now), flipped: flipped, elapsedMs: now - phaseStart)
    }

    private func begin(_ newPhase: ScenePhase, now: Double) {
        phase = newPhase
        phaseStart = now
    }

    private func track(previous: CGRect, caret: CGRect, now: Double, options: MotionOptions) {
        let height = max(Double(caret.height), 1)
        let dx = Double(caret.minX - previous.minX)
        let dy = Double(caret.minY - previous.minY)

        // 同じ行の中で左右に動いたときだけ向きを変える。改行は上下の動きとして扱う。
        if !options.flip {
            flipped = false
        } else if abs(dy) < height * lineFraction && abs(dx) >= minHorizontalStep {
            flipped = dx < 0
        }

        guard options.jump else {
            motionStart = -1
            return
        }
        // 半行以上、数行以内の縦の動きだけを対象にする(スクロールや別ウィンドウへの移動は除く)。
        guard abs(dy) >= height * lineFraction, abs(dy) <= height * maxLines else { return }

        let displayedY = Double(previous.minY) + extra(now: now)
        motionFrom = displayedY - Double(caret.minY)
        motionUp = dy < 0
        motionDuration = motionUp ? jumpMs : fallMs
        motionArc = height * 1.2
        motionStart = now
    }

    /// 動き中の、本来の位置からの縦のずれ(下が正)。
    private func extra(now: Double) -> Double {
        if motionStart < 0 { return 0 }
        var p = (now - motionStart) / motionDuration
        if p >= 1 {
            motionStart = -1
            return 0
        }
        if p < 0 { p = 0 }
        if motionUp {
            let ease = 1 - (1 - p) * (1 - p)
            return motionFrom * (1 - ease) - motionArc * sin(Double.pi * p)
        }
        return motionFrom * (1 - p * p)
    }

    private func shifted(_ caret: CGRect, now: Double) -> CGRect {
        CGRect(x: caret.minX, y: caret.minY + CGFloat(extra(now: now).rounded()),
               width: caret.width, height: caret.height)
    }
}
