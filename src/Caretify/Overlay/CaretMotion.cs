namespace Caretify.Overlay;

internal enum ScenePhase { None, Main, Appear, Disappear }

/// <summary>1フレームぶんの描画内容。Caret は動きを反映した後の位置。</summary>
internal readonly record struct Scene(ScenePhase Phase, Rectangle Caret, bool Flipped, double ElapsedMs);

/// <summary>AppearMs / DisappearMs が null なら、その演出は使わない。</summary>
internal readonly record struct MotionOptions(bool Flip, bool Jump, double? AppearMs, double? DisappearMs);

/// <summary>
/// カレットの動きから、反転・ジャンプ・落下・出現/消失の演出を決める。時刻は呼び出し側が渡す(ミリ秒)。
/// 画面の描画からは独立していて、UIスレッドから毎フレーム Update を呼ぶ。
/// </summary>
internal sealed class CaretMotion
{
    /// <summary>取得が一瞬途切れても消失扱いにしない猶予。</summary>
    private const double NullGraceMs = 120;
    private const double MinHorizontalStep = 1;
    private const double LineFraction = 0.6;
    private const double MaxLines = 6;
    private const double FallMs = 350, JumpMs = 450;

    private ScenePhase _phase = ScenePhase.None;
    private Rectangle? _last;
    private double _phaseStart;
    private double _nullSince = -1;
    private bool _flipped;

    private double _motionStart = -1, _motionFrom, _motionDuration, _motionArc;
    private bool _motionUp;

    public Scene Update(double now, Rectangle? caret, MotionOptions options)
    {
        if (caret is null) return UpdateWithoutCaret(now, options);

        _nullSince = -1;
        if (_phase is ScenePhase.None or ScenePhase.Disappear)
        {
            // 新しく現れた。前の位置とのつながりは無いので、動きの判定も引き継がない。
            _last = null;
            _motionStart = -1;
            Begin(options.AppearMs is null ? ScenePhase.Main : ScenePhase.Appear, now);
        }
        else if (_phase == ScenePhase.Appear && (options.AppearMs is not { } appear || now - _phaseStart >= appear))
        {
            Begin(ScenePhase.Main, now);
        }

        if (_last is { } previous) Track(previous, caret.Value, now, options);
        _last = caret;
        return new Scene(_phase, Shifted(caret.Value, now), _flipped, now - _phaseStart);
    }

    private Scene UpdateWithoutCaret(double now, MotionOptions options)
    {
        if (_phase == ScenePhase.None) return Hidden;

        if (_phase is ScenePhase.Main or ScenePhase.Appear)
        {
            if (options.DisappearMs is null || _last is null) return Reset();
            if (_nullSince < 0) _nullSince = now;
            if (now - _nullSince < NullGraceMs) return Current(now);
            Begin(ScenePhase.Disappear, now);
        }

        if (options.DisappearMs is not { } duration || now - _phaseStart >= duration) return Reset();
        return Current(now);
    }

    /// <summary>表示をOFFにしたときなど、演出の途中状態を捨てる。</summary>
    public void Clear() => Reset();

    private static Scene Hidden => new(ScenePhase.None, Rectangle.Empty, false, 0);

    private Scene Reset()
    {
        _phase = ScenePhase.None;
        _last = null;
        _nullSince = -1;
        _motionStart = -1;
        return Hidden;
    }

    private Scene Current(double now) => new(_phase, Shifted(_last!.Value, now), _flipped, now - _phaseStart);

    private void Begin(ScenePhase phase, double now)
    {
        _phase = phase;
        _phaseStart = now;
    }

    private void Track(Rectangle previous, Rectangle caret, double now, MotionOptions options)
    {
        var height = Math.Max(caret.Height, 1);
        var dx = caret.X - previous.X;
        var dy = caret.Y - previous.Y;

        // 同じ行の中で左右に動いたときだけ向きを変える。改行は上下の動きとして扱う。
        if (!options.Flip) _flipped = false;
        else if (Math.Abs(dy) < height * LineFraction && Math.Abs(dx) >= MinHorizontalStep) _flipped = dx < 0;

        if (!options.Jump)
        {
            _motionStart = -1;
            return;
        }
        // 半行以上、数行以内の縦の動きだけを対象にする(スクロールや別ウィンドウへの移動は除く)。
        if (Math.Abs(dy) < height * LineFraction || Math.Abs(dy) > height * MaxLines) return;

        var displayedY = previous.Y + Extra(now);
        _motionFrom = displayedY - caret.Y;
        _motionUp = dy < 0;
        _motionDuration = _motionUp ? JumpMs : FallMs;
        _motionArc = height * 1.2;
        _motionStart = now;
    }

    /// <summary>動き中の、本来の位置からの縦のずれ(下が正)。</summary>
    private double Extra(double now)
    {
        if (_motionStart < 0) return 0;
        var p = (now - _motionStart) / _motionDuration;
        if (p >= 1)
        {
            _motionStart = -1;
            return 0;
        }
        if (p < 0) p = 0;
        if (_motionUp)
        {
            var ease = 1 - (1 - p) * (1 - p);
            return _motionFrom * (1 - ease) - _motionArc * Math.Sin(Math.PI * p);
        }
        return _motionFrom * (1 - p * p);
    }

    private Rectangle Shifted(Rectangle caret, double now) =>
        new(caret.X, caret.Y + (int)Math.Round(Extra(now)), caret.Width, caret.Height);
}
