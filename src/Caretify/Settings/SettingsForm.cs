using System.Diagnostics;
using System.Drawing.Imaging;
using Caretify.Overlay;

namespace Caretify.Settings;

internal enum ExtraKind { Appear, Disappear }

internal sealed record SettingsActions(
    Action Changed,
    Action<bool> SetEnabled,
    Action<string?> ChangeGif,
    Action<ExtraKind, string?> ChangeExtraGif,
    Func<ExtraKind, bool> HasExtraGif,
    Func<GifAnimation> Animation,
    Action SuspendHotkey,
    Func<bool> ResumeHotkey);

internal sealed class SettingsForm : Form
{
    private readonly AppSettings _settings;
    private readonly SettingsActions _actions;
    private readonly CheckBox _enabled = new() { Text = "GIFを表示する", AutoSize = true };
    private readonly TextBox _hotkey = new() { ReadOnly = true, Width = 260 };
    private readonly TableLayoutPanel _table = new()
    {
        ColumnCount = 3, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(12),
    };

    public SettingsForm(AppSettings settings, SettingsActions actions)
    {
        _settings = settings;
        _actions = actions;

        SuspendLayout();
        Text = "Caretify 設定";
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;

        AddWide(new Preview(settings, actions.Animation) { Size = new Size(460, 140) });

        var choose = new Button { Text = "GIFを選ぶ...", AutoSize = true };
        choose.Click += (_, _) => ChooseGif();
        var sample = new Button { Text = "サンプルに戻す", AutoSize = true };
        sample.Click += (_, _) => TryChangeGif(null);
        var buttons = new FlowLayoutPanel { AutoSize = true, Margin = Padding.Empty };
        buttons.Controls.AddRange([choose, sample]);
        AddWide(buttons);

        AddSlider("倍率(行の高さ比)", 5, 100, (int)Math.Round(settings.Scale * 10),
            v => settings.Scale = v / 10.0, divisor: 10, suffix: "倍");
        AddSlider("横の位置", -300, 300, settings.OffsetX, v => settings.OffsetX = v);
        AddSlider("縦の位置", -300, 300, settings.OffsetY, v => settings.OffsetY = v);
        AddSlider("不透明度", 10, 100, settings.Opacity, v => settings.Opacity = v);
        AddSlider("再生速度", 25, 400, settings.Speed, v => settings.Speed = v);

        AddWide(MakeCheck("同じ行で左へ動くとき、左右反転する", settings.FlipOnLeft, v => settings.FlipOnLeft = v));
        AddExtra("出てくるときのGIF", ExtraKind.Appear, () => settings.AppearEnabled, v => settings.AppearEnabled = v);
        AddExtra("消えるときのGIF", ExtraKind.Disappear, () => settings.DisappearEnabled,
            v => settings.DisappearEnabled = v);

        _hotkey.Text = Describe(settings.HotkeyModifiers, settings.HotkeyKey);
        _hotkey.Enter += (_, _) => _actions.SuspendHotkey();
        _hotkey.Leave += (_, _) => _actions.ResumeHotkey();
        _hotkey.KeyDown += CaptureHotkey;
        AddRow("ON/OFFのキー", _hotkey, null);

        _enabled.Checked = settings.Enabled;
        _enabled.CheckedChanged += (_, _) =>
        {
            if (_enabled.Checked != _settings.Enabled) _actions.SetEnabled(_enabled.Checked);
        };
        AddWide(_enabled);

        Controls.Add(_table);
        ResumeLayout(performLayout: true);
        ActiveControl = choose;
    }

    public void ReflectEnabled() => _enabled.Checked = _settings.Enabled;

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _actions.ResumeHotkey();
        base.OnFormClosed(e);
    }

    private CheckBox MakeCheck(string text, bool value, Action<bool> apply)
    {
        var box = new CheckBox { Text = text, AutoSize = true, Checked = value };
        box.CheckedChanged += (_, _) =>
        {
            apply(box.Checked);
            _actions.Changed();
        };
        return box;
    }

    /// <summary>出現・消失用のGIFの行: ON/OFF、選ぶ、外す。GIFを選ぶと自動でONになる。</summary>
    private void AddExtra(string title, ExtraKind kind, Func<bool> isEnabled, Action<bool> setEnabled)
    {
        var check = MakeCheck(title, isEnabled(), setEnabled);
        var status = new Label { AutoSize = true, Anchor = AnchorStyles.Left };
        void Refresh()
        {
            var has = _actions.HasExtraGif(kind);
            status.Text = has ? "" : "(GIF未設定)";
            if (check.Checked != isEnabled()) check.Checked = isEnabled();
        }
        var choose = new Button { Text = "選ぶ...", AutoSize = true };
        choose.Click += (_, _) =>
        {
            using var dialog = new OpenFileDialog { Filter = "GIF画像 (*.gif)|*.gif", Title = title };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            TryExtra(kind, dialog.FileName);
            Refresh();
        };
        var clear = new Button { Text = "外す", AutoSize = true };
        clear.Click += (_, _) =>
        {
            TryExtra(kind, null);
            Refresh();
        };
        var row = new FlowLayoutPanel { AutoSize = true, Margin = Padding.Empty, WrapContents = false };
        row.Controls.AddRange([check, choose, clear, status]);
        AddWide(row);
        Refresh();
    }

    private void TryExtra(ExtraKind kind, string? path)
    {
        try { _actions.ChangeExtraGif(kind, path); }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, e.Message, "Caretify", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void AddWide(Control control)
    {
        var row = _table.RowCount++;
        _table.Controls.Add(control, 0, row);
        _table.SetColumnSpan(control, 3);
    }

    private void AddRow(string title, Control control, Control? value)
    {
        var row = _table.RowCount++;
        _table.Controls.Add(new Label { Text = title, AutoSize = true, Anchor = AnchorStyles.Left }, 0, row);
        _table.Controls.Add(control, 1, row);
        if (value is not null) _table.Controls.Add(value, 2, row);
    }

    /// <summary>スライダーと数値入力欄を連動させる。値はスライダーの単位(整数)で扱い、表示は divisor で割る。</summary>
    private void AddSlider(string title, int min, int max, int current, Action<int> apply,
        int divisor = 1, string suffix = "%")
    {
        var slider = new TrackBar
        {
            Minimum = min, Maximum = max, Value = Math.Clamp(current, min, max), TickStyle = TickStyle.None,
            Width = 260, AutoSize = false, Height = 32,
        };
        var number = new NumericUpDown
        {
            Minimum = (decimal)min / divisor, Maximum = (decimal)max / divisor,
            DecimalPlaces = divisor == 10 ? 1 : 0, Increment = 1m / divisor,
            Value = (decimal)slider.Value / divisor, Width = 64,
        };
        var syncing = false;
        slider.ValueChanged += (_, _) =>
        {
            apply(slider.Value);
            if (!syncing)
            {
                syncing = true;
                number.Value = (decimal)slider.Value / divisor;
                syncing = false;
            }
            _actions.Changed();
        };
        number.ValueChanged += (_, _) =>
        {
            if (syncing) return;
            syncing = true;
            slider.Value = Math.Clamp((int)Math.Round(number.Value * divisor), min, max);
            syncing = false;
        };
        var unit = new Label { Text = suffix, AutoSize = true, Anchor = AnchorStyles.Left };
        var value = new FlowLayoutPanel { AutoSize = true, Margin = Padding.Empty, WrapContents = false };
        value.Controls.AddRange([number, unit]);
        AddRow(title, slider, value);
    }

    private void ChooseGif()
    {
        using var dialog = new OpenFileDialog { Filter = "GIF画像 (*.gif)|*.gif", Title = "GIFを選ぶ" };
        if (dialog.ShowDialog(this) == DialogResult.OK) TryChangeGif(dialog.FileName);
    }

    private void TryChangeGif(string? path)
    {
        try { _actions.ChangeGif(path); }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, e.Message, "Caretify", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void CaptureHotkey(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Tab or Keys.Escape) return;
        e.SuppressKeyPress = true;
        if (e.KeyCode is Keys.ControlKey or Keys.ShiftKey or Keys.Menu or Keys.LWin or Keys.RWin) return;

        uint modifiers = 0;
        if (e.Control) modifiers |= AppSettings.ModControl;
        if (e.Alt) modifiers |= AppSettings.ModAlt;
        if (e.Shift) modifiers |= AppSettings.ModShift;
        // 修飾キーなしや Shift だけだと通常の入力を奪ってしまう。
        if ((modifiers & (AppSettings.ModControl | AppSettings.ModAlt)) == 0) return;

        var previous = (_settings.HotkeyModifiers, _settings.HotkeyKey);
        (_settings.HotkeyModifiers, _settings.HotkeyKey) = (modifiers, e.KeyCode);
        if (_actions.ResumeHotkey())
        {
            _actions.Changed();
        }
        else
        {
            (_settings.HotkeyModifiers, _settings.HotkeyKey) = previous;
            MessageBox.Show(this, "そのキーは他で使われているため登録できません。", "Caretify");
        }
        _actions.SuspendHotkey();
        _hotkey.Text = Describe(_settings.HotkeyModifiers, _settings.HotkeyKey);
    }

    private static string Describe(uint modifiers, Keys key)
    {
        var parts = new List<string>();
        if ((modifiers & AppSettings.ModControl) != 0) parts.Add("Ctrl");
        if ((modifiers & AppSettings.ModAlt) != 0) parts.Add("Alt");
        if ((modifiers & AppSettings.ModShift) != 0) parts.Add("Shift");
        if ((modifiers & AppSettings.ModWin) != 0) parts.Add("Win");
        parts.Add(key.ToString());
        return string.Join(" + ", parts);
    }

    /// <summary>見本の文章とカレットの上に、現在の設定でGIFを描く。</summary>
    private sealed class Preview : Control
    {
        private readonly AppSettings _settings;
        private readonly Func<GifAnimation> _animation;
        private readonly System.Windows.Forms.Timer _timer = new() { Interval = 30 };
        private readonly Stopwatch _clock = Stopwatch.StartNew();

        public Preview(AppSettings settings, Func<GifAnimation> animation)
        {
            _settings = settings;
            _animation = animation;
            DoubleBuffered = true;
            BackColor = Color.White;
            _timer.Tick += (_, _) => Invalidate();
            _timer.Start();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            const string text = "ここに文字を入力";
            var size = TextRenderer.MeasureText(e.Graphics, text, Font, Size.Empty, TextFormatFlags.NoPadding);
            var origin = new Point((Width - size.Width) / 2, (Height - size.Height) / 2);
            TextRenderer.DrawText(e.Graphics, text, Font, origin, Color.Black, TextFormatFlags.NoPadding);
            var caret = new Rectangle(origin.X + size.Width + 1, origin.Y, 2, size.Height);
            e.Graphics.FillRectangle(Brushes.Black, caret);

            var animation = _animation();
            var bounds = Placement.Compute(caret, animation.Size, _settings);
            var frame = animation.Frame(animation.FrameIndexAt(_clock.Elapsed.TotalMilliseconds * _settings.Speed / 100));
            using var attributes = new ImageAttributes();
            attributes.SetColorMatrix(new ColorMatrix { Matrix33 = _settings.Opacity / 100f });
            e.Graphics.DrawImage(frame, bounds, 0, 0, frame.Width, frame.Height, GraphicsUnit.Pixel, attributes);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _timer.Dispose();
            base.Dispose(disposing);
        }
    }
}
