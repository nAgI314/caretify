using System.Diagnostics;
using Caretify.Caret;
using Caretify.Overlay;
using Caretify.Settings;

namespace Caretify;

internal sealed class TrayApp : ApplicationContext
{
    private readonly SettingsStore _store = new(SettingsStore.DefaultDirectory);
    private readonly AppSettings _settings;
    private readonly OverlayWindow _overlay = new();
    private readonly CaretTracker _tracker = new();
    private readonly Hotkey _hotkey = new();
    private readonly System.Windows.Forms.Timer _frameTimer = new() { Interval = 15 };
    private readonly System.Windows.Forms.Timer _saveTimer = new() { Interval = 500 };
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly NotifyIcon _tray;
    private readonly ToolStripMenuItem _enabledItem;
    private GifAnimation _animation;
    private SettingsForm? _form;
    private IntPtr _iconHandle;

    public TrayApp()
    {
        _settings = _store.Load();
        _animation = LoadAnimationOrSample();
        _overlay.SetAnimation(_animation);

        _enabledItem = new ToolStripMenuItem("表示する", null, (_, _) => SetEnabled(!_settings.Enabled));
        var menu = new ContextMenuStrip();
        menu.Items.Add(_enabledItem);
        menu.Items.Add("設定...", null, (_, _) => ShowSettings());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("終了", null, (_, _) => ExitThread());

        _tray = new NotifyIcon { Text = "Caretify", ContextMenuStrip = menu };
        _tray.DoubleClick += (_, _) => ShowSettings();
        UpdateIcon();
        _tray.Visible = true;

        _hotkey.Pressed += () => SetEnabled(!_settings.Enabled);

        _frameTimer.Tick += (_, _) => Draw();
        _frameTimer.Start();
        _saveTimer.Tick += (_, _) => Save();

        SetEnabled(_settings.Enabled);

        if (!RegisterHotkey())
            _tray.ShowBalloonTip(5000, "Caretify", "ショートカットキーを登録できません。設定画面で変更してください。",
                ToolTipIcon.Warning);
    }

    private void Draw()
    {
        if (_tracker.Current is not { } caret)
        {
            _overlay.Hide();
            return;
        }
        var bounds = Placement.Compute(caret, _animation.Size, _settings);
        var frame = _animation.FrameIndexAt(_clock.Elapsed.TotalMilliseconds * _settings.Speed / 100);
        _overlay.Render(bounds, frame, _settings.Opacity);
    }

    private void SetEnabled(bool enabled)
    {
        _settings.Enabled = enabled;
        _tracker.Enabled = enabled;
        _enabledItem.Checked = enabled;
        if (!enabled) _overlay.Hide();
        _form?.ReflectEnabled();
        QueueSave();
    }

    private bool RegisterHotkey() => _hotkey.Register(_settings.HotkeyModifiers, _settings.HotkeyKey);

    private GifAnimation LoadAnimation()
    {
        using var stream = _store.OpenGif(_settings);
        return GifAnimation.Load(stream);
    }

    private GifAnimation LoadAnimationOrSample()
    {
        try { return LoadAnimation(); }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            _settings.GifFile = null;
            return LoadAnimation();
        }
    }

    /// <summary>GIFを差し替える。読み込めない場合は元のままにして例外を投げる。</summary>
    private void ChangeGif(string? sourcePath)
    {
        if (sourcePath is not null)
        {
            using var check = File.OpenRead(sourcePath);
            GifAnimation.Load(check).Dispose();
        }
        _settings.GifFile = sourcePath is null ? null : _store.Import(sourcePath);

        var old = _animation;
        _animation = LoadAnimation();
        _overlay.SetAnimation(_animation);
        old.Dispose();

        Save();
        _store.RemoveUnused(_settings);
        UpdateIcon();
    }

    private void UpdateIcon()
    {
        using var bitmap = GifAnimation.Resize(_animation.Frame(0), new Size(32, 32));
        var handle = bitmap.GetHicon();
        _tray.Icon = Icon.FromHandle(handle);
        if (_iconHandle != IntPtr.Zero) Native.DestroyIcon(_iconHandle);
        _iconHandle = handle;
    }

    private void ShowSettings()
    {
        if (_form is null)
        {
            _form = new SettingsForm(_settings, new SettingsActions(
                Changed: QueueSave,
                SetEnabled: SetEnabled,
                ChangeGif: ChangeGif,
                Animation: () => _animation,
                SuspendHotkey: _hotkey.Unregister,
                ResumeHotkey: RegisterHotkey));
            _form.FormClosed += (_, _) =>
            {
                _form = null;
                Save();
            };
        }
        _form.Show();
        _form.Activate();
    }

    private void QueueSave()
    {
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void Save()
    {
        _saveTimer.Stop();
        try { _store.Save(_settings); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _tray.ShowBalloonTip(5000, "Caretify", "設定を保存できません: " + e.Message, ToolTipIcon.Warning);
        }
    }

    protected override void ExitThreadCore()
    {
        _form?.Close();
        Save();
        _frameTimer.Dispose();
        _saveTimer.Dispose();
        _tracker.Dispose();
        _hotkey.Dispose();
        _overlay.Dispose();
        _tray.Visible = false;
        _tray.Dispose();
        if (_iconHandle != IntPtr.Zero) Native.DestroyIcon(_iconHandle);
        _animation.Dispose();
        base.ExitThreadCore();
    }
}
