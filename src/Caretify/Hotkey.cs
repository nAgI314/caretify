namespace Caretify;

internal sealed class Hotkey : NativeWindow, IDisposable
{
    private const int WmHotkey = 0x0312;
    private const uint ModNoRepeat = 0x4000;
    private bool _registered;

    public event Action? Pressed;

    public Hotkey() => CreateHandle(new CreateParams());

    /// <summary>登録できなければ false(他のアプリが使用中など)。</summary>
    public bool Register(uint modifiers, Keys key)
    {
        Unregister();
        _registered = Native.RegisterHotKey(Handle, 1, modifiers | ModNoRepeat, (uint)key);
        return _registered;
    }

    public void Unregister()
    {
        if (_registered) Native.UnregisterHotKey(Handle, 1);
        _registered = false;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmHotkey) Pressed?.Invoke();
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        Unregister();
        DestroyHandle();
    }
}
