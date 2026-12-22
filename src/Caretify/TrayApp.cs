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
    private readonly CaretMotion _motion = new();
    private GifAnimation _animation;
    private GifAnimation? _appear, _disappear;
    private SettingsForm? _form;
    private IntPtr _iconHandle;

    public TrayApp()
    {
        _settings = _store.Load();
        _animation = LoadAnimationOrSample();
        _appear = LoadExtra(_settings.AppearGifFile);
        _disappear = LoadExtra(_settings.DisappearGifFile);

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
        if (!_settings.Enabled)
        {
            // 表示OFFのときは、消失の演出も出さない。再びONにしたら最初から始める。
            _motion.Clear();
            _overlay.Hide();
            return;
        }
        var now = _clock.Elapsed.TotalMilliseconds;
        var scene = _motion.Update(now, _tracker.Current, MotionOptions());
        if (scene.Phase == ScenePhase.None)
        {
            _overlay.Hide();
            return;
        }

        var animation = scene.Phase switch
        {
            ScenePhase.Appear => _appear ?? _animation,
            ScenePhase.Disappear => _disappear ?? _animation,
            _ => _animation,
        };
        var time = scene.ElapsedMs * _settings.Speed / 100;
        // 出現と消失は1回だけ再生する。本体はループする。
        var frame = animation == _animation ? animation.FrameIndexAt(now * _settings.Speed / 100)
                                            : animation.FrameIndexAtClamped(time);
        var bounds = Placement.Compute(scene.Caret, animation.Size, _settings);
        _overlay.Render(animation, bounds, frame, scene.Flipped, _settings.Opacity);
    }

    private MotionOptions MotionOptions() => new(
        _settings.FlipOnLeft,
        false, // 上下のジャンプ/落下は一旦なし(CaretMotion には実装が残っている)
        _settings.AppearEnabled && _appear is { } a ? a.TotalMilliseconds * 100 / _settings.Speed : null,
        _settings.DisappearEnabled && _disappear is { } d ? d.TotalMilliseconds * 100 / _settings.Speed : null);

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

    private GifAnimation? LoadExtra(string? file)
    {
        try
        {
            using var stream = _store.OpenOptional(file);
            return stream is null ? null : GifAnimation.Load(stream);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>出現・消失用のGIFを差し替える。null で外す。読み込めない場合は元のままにして例外を投げる。</summary>
    private void ChangeExtraGif(ExtraKind kind, string? sourcePath)
    {
        if (sourcePath is not null)
        {
            using var check = File.OpenRead(sourcePath);
            GifAnimation.Load(check).Dispose();
        }
        var name = sourcePath is null ? null : _store.Import(sourcePath, kind == ExtraKind.Appear ? "appear" : "disappear");

        _overlay.Invalidate();
        if (kind == ExtraKind.Appear)
        {
            _settings.AppearGifFile = name;
            _settings.AppearEnabled = name is not null;
            _appear?.Dispose();
            _appear = LoadExtra(name);
        }
        else
        {
            _settings.DisappearGifFile = name;
            _settings.DisappearEnabled = name is not null;
            _disappear?.Dispose();
            _disappear = LoadExtra(name);
        }
        Save();
        _store.RemoveUnused(_settings);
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

        _overlay.Invalidate();
        var old = _animation;
        _animation = LoadAnimation();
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
                ChangeExtraGif: ChangeExtraGif,
                HasExtraGif: kind => (kind == ExtraKind.Appear ? _appear : _disappear) is not null,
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
        _appear?.Dispose();
        _disappear?.Dispose();
        _tray.Visible = false;
        _tray.Dispose();
        if (_iconHandle != IntPtr.Zero) Native.DestroyIcon(_iconHandle);
        _animation.Dispose();
        base.ExitThreadCore();
    }
}
