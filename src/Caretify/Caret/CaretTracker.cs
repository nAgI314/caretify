using System.Diagnostics;

namespace Caretify.Caret;

/// <summary>
/// 専用のMTAスレッドでカレット位置を追う。相手アプリが応答しなくてもUIは止まらない。
/// 生成と破棄はUIスレッドで行う(WinEventフックがメッセージループを必要とするため)。
/// </summary>
internal sealed class CaretTracker : IDisposable
{
    private const uint EventForeground = 0x0003, EventFocus = 0x8005, EventLocationChange = 0x800B;
    private const int ObjIdCaret = -8;

    private readonly AutoResetEvent _wake = new(false);
    private readonly Native.WinEventProc _callback;
    private readonly IntPtr[] _hooks;
    private volatile bool _enabled;
    private volatile bool _stopping;
    private volatile Result _latest = new(null, 0);

    private sealed record Result(Rectangle? Caret, long Timestamp);

    public CaretTracker()
    {
        _callback = OnWinEvent;
        _hooks = [Hook(EventForeground), Hook(EventFocus), Hook(EventLocationChange)];

        var thread = new Thread(Run) { IsBackground = true, Name = "CaretTracker" };
        thread.SetApartmentState(ApartmentState.MTA);
        thread.Start();
    }

    public bool Enabled
    {
        get => _enabled;
        set
        {
            _enabled = value;
            _latest = new Result(null, 0);
            _wake.Set();
        }
    }

    /// <summary>直近のカレット位置。結果が古い(取得が詰まっている)場合は null。</summary>
    public Rectangle? Current
    {
        get
        {
            var latest = _latest;
            return _enabled && Stopwatch.GetElapsedTime(latest.Timestamp).TotalMilliseconds < 1000
                ? latest.Caret
                : null;
        }
    }

    private IntPtr Hook(uint evt) => Native.SetWinEventHook(evt, evt, IntPtr.Zero, _callback, 0, 0, 0);

    private void OnWinEvent(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        // 位置変更イベントはマウス移動などでも大量に来るので、カレットのものだけ拾う。
        if (evt != EventLocationChange || idObject == ObjIdCaret) _wake.Set();
    }

    private void Run()
    {
        var locator = new CaretLocator();
        while (!_stopping)
        {
            if (!_enabled)
            {
                _wake.WaitOne();
                continue;
            }

            Rectangle? caret = null;
            try { caret = locator.Locate(); }
            catch (Exception e) { Debug.WriteLine(e); } // 相手アプリ起因の想定外の失敗で常駐を落とさない。

            _latest = new Result(caret, Stopwatch.GetTimestamp());

            // 連続するイベントで回りすぎないよう少し空けてから、次の合図か時間切れを待つ。
            Thread.Sleep(10);
            _wake.WaitOne(caret is null ? 150 : 30);
        }
    }

    public void Dispose()
    {
        foreach (var hook in _hooks) Native.UnhookWinEvent(hook);
        _stopping = true;
        _wake.Set();
    }
}
