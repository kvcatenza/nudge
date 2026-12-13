using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Text.Json;
using Krypton.Toolkit;
using Microsoft.Win32;
using Nudge.Core;

namespace Nudge.App;

/// <summary>
/// Layer 1: the main screen (two toggles, one key setting each).
/// Layer 2: "More options" panels that open in place.
/// Layer 3: the Advanced window (profiles, points, schedule, hotkeys, app settings).
/// </summary>
sealed class MainForm : Form
{
    const int WM_HOTKEY = 0x0312;
    const int HK_CLICK = 1, HK_JIGGLE = 2, HK_STOP = 3, HK_ADDPOINT = 4;
    const int FastClickMs = 20;
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);

    readonly Options _opts;
    readonly Settings _settings;
    readonly WinInputDriver _driver = new();
    readonly Runner _runner;
    readonly NotifyIcon _tray = new();
    readonly ToolTip _tip = new() { AutoPopDelay = 12000, InitialDelay = 400 };
    readonly System.Windows.Forms.Timer _uiTimer = new() { Interval = 200 };
    readonly System.Windows.Forms.Timer _countdown = new() { Interval = 1000 };
    readonly Icon _iconIdle = MakeIcon(Color.FromArgb(110, 120, 135));
    readonly Icon _iconRun = MakeIcon(Color.FromArgb(40, 190, 90));
    Profile _profile;
    bool _loading, _exiting, _hideFirst;
    bool _clickOn, _jiggleOn;
    int _countLeft;
    string _hkWarn = "";
    AdvancedForm? _adv;

    // ---- layer 1 ----
    readonly Button btnClick = Toggle();
    readonly Button btnJiggle = Toggle();
    readonly KryptonNumericUpDown numInterval = Num(1, 86_400_000, 1000, 110);
    readonly KryptonComboBox cmbUnit = Combo(90, "milliseconds", "seconds", "minutes");
    readonly Label lblPreview = new() { AutoSize = true, ForeColor = SystemColors.GrayText, Font = Ui.Body(11f, FontStyle.Bold) };
    readonly KryptonNumericUpDown numJPixels = Num(1, 200, 2, 70);
    readonly KryptonNumericUpDown numJInterval = Num(1, 86_400, 30, 80);

    // ---- layer 2 ----
    readonly KryptonComboBox cmbButton = Combo(110, "Left", "Right", "Middle");
    readonly KryptonCheckBox chkDouble = new() { Text = "Double click", AutoSize = true };
    readonly KryptonNumericUpDown numMaxClicks = Num(0, int.MaxValue, 0, 110);
    readonly KryptonNumericUpDown numRandom = Num(0, 3_600_000, 0, 90);
    readonly KryptonNumericUpDown numPosJitter = Num(0, 500, 0, 70);
    readonly KryptonCheckBox chkOnlyIdle = new() { Text = "Only when I have been idle for", AutoSize = true };
    readonly KryptonNumericUpDown numIdle = Num(0, 86_400, 10, 80);
    readonly KryptonCheckBox chkPause = new() { Text = "Pause while I move the mouse", AutoSize = true };

    // ---- layer 3 (owned by AdvancedForm, kept here so ReadUi/LoadUi see them) ----
    internal readonly KryptonComboBox cmbProfile = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
    internal readonly KryptonTextBox txtName = new() { Width = 200 };
    internal readonly KryptonComboBox cmbMode = Combo(250, "Click where the cursor is", "Click one fixed point", "Click a list of points");
    internal readonly KryptonNumericUpDown numX = Num(-32000, 32000, 0, 80);
    internal readonly KryptonNumericUpDown numY = Num(-32000, 32000, 0, 80);
    internal readonly KryptonButton btnPick = new() { Text = "Pick in 3 s", AutoSize = true };
    internal readonly KryptonListBox lstSeq = new() { Height = 90, Width = 200 };
    internal readonly KryptonNumericUpDown numResume = Num(0, 3600, 3, 70);
    internal readonly KryptonNumericUpDown numRuntime = Num(0, 100_000, 0, 90);
    internal readonly KryptonCheckBox chkAwake = new() { Text = "Keep the PC and screen awake while running", AutoSize = true };
    internal readonly KryptonCheckBox chkSched = new() { Text = "Only run during these hours", AutoSize = true };
    internal readonly KryptonDateTimePicker dtStart = TimePick();
    internal readonly KryptonDateTimePicker dtEnd = TimePick();
    internal readonly KryptonCheckBox[] chkDays = new[] { "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun" }
        .Select(d => new KryptonCheckBox { Text = d, AutoSize = true }).ToArray();
    internal readonly KryptonComboBox cmbTheme = Combo(150, "Follow Windows", "Light", "Dark");
    internal readonly KryptonCheckBox chkAutostart = new() { Text = "Start with Windows (hidden in the tray)", AutoSize = true };
    internal readonly KryptonCheckBox chkTray = new() { Text = "Closing the window keeps Nudge in the tray", AutoSize = true };
    internal readonly KryptonTextBox txtHkClick = new() { Width = 110 };
    internal readonly KryptonTextBox txtHkJiggle = new() { Width = 110 };
    internal readonly KryptonTextBox txtHkStop = new() { Width = 110 };
    internal readonly KryptonTextBox txtHkAdd = new() { Width = 110 };

    readonly Label lblStatus = new() { AutoSize = true, Padding = new Padding(0, 4, 0, 0) };
    readonly PulseDot _pulse = new();
    readonly Label lblState = new() { AutoSize = true, Font = Ui.Body(11f) };
    RoundedCard? _clickCard, _jiggleCard;
    readonly Label lblClickDesc = new() { AutoSize = true };
    readonly Label lblJiggleDesc = new() { AutoSize = true };
    readonly Panel pnlClickMore = new() { AutoSize = true, Visible = false };
    readonly Panel pnlJiggleMore = new() { AutoSize = true, Visible = false };
    readonly LinkLabel lnkClickMore = new() { Text = "More options ▸", AutoSize = true };
    readonly LinkLabel lnkJiggleMore = new() { Text = "More options ▸", AutoSize = true };
    ToolStripMenuItem? _trayClick, _trayJiggle;

    public MainForm(Options opts)
    {
        _opts = opts;
        _settings = SettingsStore.Load(opts.SettingsPath);
        if (opts.ProfileName != null && _settings.Profiles.Any(p => p.Name == opts.ProfileName))
            _settings.ActiveProfile = opts.ProfileName;
        _profile = _settings.Active();
        _runner = new Runner(_driver);

        Text = "Nudge";
        Icon = _iconIdle;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = Ui.Body(11.5f);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;

        BuildLayout();
        WireEvents();
        SetupTray();
        SetupTips();

        _ = Handle;
        FillProfileList();
        LoadUi(_profile);
        txtHkClick.Text = _settings.ToggleHotkey;
        txtHkJiggle.Text = _settings.JiggleHotkey;
        txtHkStop.Text = _settings.StopHotkey;
        txtHkAdd.Text = _settings.AddPointHotkey;
        cmbTheme.SelectedIndex = (int)_settings.Theme;
        chkAutostart.Checked = IsAutostart();
        chkTray.Checked = _settings.CloseToTray;
        RegisterHotkeys(showErrors: false);
        ApplyTheme();

        _hideFirst = opts.StartMinimized;
        _uiTimer.Tick += (_, _) => Refresh_();
        _uiTimer.Start();
        if (opts.OpenAdvanced) Shown += (_, _) => ShowAdvanced();
        if (opts.AutoStart)
            Shown += (_, _) =>
            {
                SetFeatures(_profile.ClickEnabled || !_profile.JiggleEnabled, _profile.JiggleEnabled);
            };
        Refresh_();
    }

    // ================= controls =================

    static Button Toggle() => new SwitchButton
    {
        Width = 112, Height = 46, Text = "OFF", Anchor = AnchorStyles.Top | AnchorStyles.Right,
    };

    internal static KryptonComboBox Combo(int width, params string[] items)
    {
        var c = new KryptonComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = width };
        c.Items.AddRange(items);
        c.SelectedIndex = 0;
        return c;
    }

    internal static KryptonNumericUpDown Num(int min, int max, int val, int width) =>
        new() { Minimum = min, Maximum = max, Value = val, Width = width };

    static KryptonDateTimePicker TimePick() => new()
    {
        Format = DateTimePickerFormat.Custom, CustomFormat = "HH:mm", ShowUpDown = true, Width = 80,
    };

    internal static Label L(string t) => new() { Text = t, AutoSize = true, Padding = new Padding(0, 5, 4, 0) };

    internal static FlowLayoutPanel Row(params Control[] cs)
    {
        var p = new FlowLayoutPanel
        {
            AutoSize = true, WrapContents = true, Margin = new Padding(0, 3, 0, 3), MaximumSize = new Size(500, 0),
        };
        p.Controls.AddRange(cs);
        return p;
    }

    static FlowLayoutPanel Stack(params Control[] cs)
    {
        var f = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
        f.Controls.AddRange(cs);
        return f;
    }

    Control Card(string title, string hotkeyHint, Button toggle, Control body)
    {
        var card = new RoundedCard
        {
            FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimumSize = new Size(540, 0),
            Padding = new Padding(22, 16, 18, 16), Margin = new Padding(0, 0, 0, 14), Tag = "card",
        };
        (toggle == btnClick ? ref _clickCard : ref _jiggleCard) = card;
        var head = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Width = 500, Height = 64, Margin = new Padding(0, 0, 0, 6) };
        head.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        head.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
        var t = new Label { Text = title, AutoSize = true, Font = Ui.Display(17f, FontStyle.Bold), Margin = new Padding(0, 2, 0, 0) };
        var h = new Label { Text = hotkeyHint, AutoSize = true, Tag = "hint", Font = Ui.Body(10f) };
        head.Controls.Add(Stack(t, h), 0, 0);
        head.Controls.Add(toggle, 1, 0);
        card.Controls.Add(head);
        card.Controls.Add(body);
        return card;
    }

    void BuildLayout()
    {
        var advanced = new KryptonButton { Text = "Advanced ⚙", AutoSize = true, Name = "btnAdvanced" };
        advanced.Click += (_, _) => ShowAdvanced();

        var top = new TableLayoutPanel { Width = 548, Height = 52, ColumnCount = 4, Margin = new Padding(0, 0, 0, 8) };
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        top.Controls.Add(new Label { Text = "Nudge", AutoSize = true, Font = Ui.Display(24f, FontStyle.Bold), Margin = new Padding(0, 0, 10, 0) }, 0, 0);
        top.Controls.Add(_pulse, 1, 0);
        top.Controls.Add(lblState, 2, 0);
        top.Controls.Add(advanced, 3, 0);
        _pulse.Margin = new Padding(0, 14, 4, 0);
        lblState.Margin = new Padding(0, 16, 0, 0);
        advanced.Margin = new Padding(0, 10, 0, 0);

        // click card
        var clickMore = Stack(
            Row(L("Mouse button"), cmbButton, chkDouble),
            Row(L("Stop after"), numMaxClicks, L("clicks (0 = keep going)")),
            Row(L("Vary each wait by up to"), numRandom, L("ms")),
            Row(L("Move each click by up to"), numPosJitter, L("pixels (fixed or list points only)")),
            ResetLink(ResetClick));
        pnlClickMore.Controls.Add(clickMore);
        var clickBody = Stack(
            lblClickDesc,
            Row(L("Click every"), numInterval, cmbUnit),
            lblPreview,
            lnkClickMore,
            pnlClickMore);

        // jiggle card
        var jiggleMore = Stack(
            Row(chkOnlyIdle, numIdle, L("seconds")),
            Row(chkPause),
            ResetLink(ResetJiggle));
        pnlJiggleMore.Controls.Add(jiggleMore);
        var jiggleBody = Stack(
            lblJiggleDesc,
            Row(L("Move the cursor"), numJPixels, L("pixels, every"), numJInterval, L("seconds")),
            lnkJiggleMore,
            pnlJiggleMore);

        var col = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Padding = new Padding(16, 10, 16, 6),
        };
        col.Controls.Add(top);
        col.Controls.Add(Card("Auto-click", "", btnClick, clickBody));
        col.Controls.Add(Card("Jiggle", "", btnJiggle, jiggleBody));
        col.Controls.Add(lblStatus);

        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Controls.Add(col);
    }

    LinkLabel ResetLink(Action reset)
    {
        var l = new LinkLabel { Text = "Reset these to defaults", AutoSize = true, Margin = new Padding(0, 6, 0, 0) };
        l.LinkClicked += (_, _) => { reset(); ApplyLive(); };
        return l;
    }

    void ResetClick()
    {
        var d = new Profile();
        _loading = true;
        cmbButton.SelectedIndex = (int)d.Button; chkDouble.Checked = d.DoubleClick;
        numMaxClicks.Value = d.MaxClicks; numRandom.Value = d.RandomJitterMs; numPosJitter.Value = d.PositionJitterPx;
        SetInterval(d.IntervalMs);
        _loading = false;
    }

    void ResetJiggle()
    {
        var d = new Profile();
        _loading = true;
        numJPixels.Value = d.JigglePixels; numJInterval.Value = d.JiggleIntervalSec;
        chkOnlyIdle.Checked = d.JiggleOnlyWhenIdle; numIdle.Value = d.IdleThresholdSec; chkPause.Checked = d.PauseOnUserMove;
        _loading = false;
    }

    void SetupTips()
    {
        _tip.SetToolTip(btnClick, "Turn auto-click on or off. Same as the hotkey.");
        _tip.SetToolTip(btnJiggle, "Turn jiggle on or off. Same as the hotkey. Jiggle makes tiny mouse moves so the PC does not go idle.");
        _tip.SetToolTip(numInterval, "How long to wait between clicks.");
        _tip.SetToolTip(cmbUnit, "Choose milliseconds, seconds or minutes. 1000 milliseconds = 1 second.");
        _tip.SetToolTip(cmbButton, "Which mouse button to press.");
        _tip.SetToolTip(chkDouble, "Press the button twice, quickly, each time.");
        _tip.SetToolTip(numMaxClicks, "Turn auto-click off by itself after this many clicks. 0 means never.");
        _tip.SetToolTip(numRandom, "Makes the wait a little different each time, so it looks less robotic.");
        _tip.SetToolTip(numPosJitter, "Lands each click a few pixels away from the point. Only when clicking at a point or a list.");
        _tip.SetToolTip(numJPixels, "How far the cursor moves each time. Small is enough.");
        _tip.SetToolTip(numJInterval, "How often the cursor moves.");
        _tip.SetToolTip(chkOnlyIdle, "Jiggle only when you have not touched the mouse or keyboard for this long.");
        _tip.SetToolTip(chkPause, "If you move the mouse, Nudge waits a few seconds before carrying on. Also pauses clicking.");
    }

    // ================= events =================

    void WireEvents()
    {
        btnClick.Click += (_, _) => ClickToggleFromButton();
        btnJiggle.Click += (_, _) => SetFeatures(_clickOn, !_jiggleOn);
        lnkClickMore.LinkClicked += (_, _) => Expand(pnlClickMore, lnkClickMore);
        lnkJiggleMore.LinkClicked += (_, _) => Expand(pnlJiggleMore, lnkJiggleMore);
        _countdown.Tick += (_, _) => CountdownTick();

        foreach (var n in new KryptonNumericUpDown[] { numInterval, numRandom, numPosJitter, numMaxClicks, numJPixels, numJInterval, numIdle })
            n.ValueChanged += (_, _) => OnOptionChanged();
        cmbUnit.SelectedIndexChanged += (_, _) => OnOptionChanged();
        cmbButton.SelectedIndexChanged += (_, _) => OnOptionChanged();
        foreach (var c in new KryptonCheckBox[] { chkDouble, chkOnlyIdle, chkPause })
            c.CheckedChanged += (_, _) => OnOptionChanged();
        FormClosing += OnFormClosing;
    }

    void Expand(Panel p, LinkLabel l)
    {
        p.Visible = !p.Visible;
        l.Text = p.Visible ? "Fewer options ▾" : "More options ▸";
    }

    void OnOptionChanged()
    {
        if (_loading) return;
        UpdatePreview();
        ApplyLive();
    }

    void ApplyLive()
    {
        ReadUi();
        if (_runner.IsRunning) _runner.Update(Effective());
        UpdatePreview();
    }

    void UpdatePreview()
    {
        int ms = IntervalMsFromUi();
        double perSec = 1000.0 / Math.Max(ms, 1);
        string N(double v) => v == 1 ? "1 click" : $"{v:0.#} clicks";
        string rate = perSec >= 1 ? $"about {N(perSec)} a second"
            : perSec * 60 >= 1 ? $"about {N(perSec * 60)} a minute"
            : $"about {N(perSec * 3600)} an hour";
        lblPreview.Text = rate;
        lblClickDesc.Text = "";
        lblJiggleDesc.Text = "";
        lblClickDesc.Visible = lblJiggleDesc.Visible = false;
    }

    void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (!_exiting && _settings.CloseToTray && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        ReadUi();
        SettingsStore.Save(_opts.SettingsPath, _settings);
        UnregisterAll();
        _runner.Dispose();
        _tray.Visible = false;
        _adv?.Dispose();
    }

    protected override void SetVisibleCore(bool value)
    {
        if (_hideFirst) { _hideFirst = false; value = false; }
        base.SetVisibleCore(value);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_HOTKEY)
        {
            switch (m.WParam.ToInt32())
            {
                case HK_CLICK: SetFeatures(!_clickOn, _jiggleOn); break;
                case HK_JIGGLE: SetFeatures(_clickOn, !_jiggleOn); break;
                case HK_STOP: SetFeatures(false, false); break;
                case HK_ADDPOINT: AddCurrentPoint(); break;
            }
            return;
        }
        base.WndProc(ref m);
    }

    // ================= run control =================

    /// <summary>The saved profile with this moment's two switches applied.</summary>
    Profile Effective()
    {
        var p = _profile.Clone();
        p.ClickEnabled = _clickOn;
        p.JiggleEnabled = _jiggleOn;
        return p;
    }

    int IntervalMsFromUi()
    {
        long mult = cmbUnit.SelectedIndex switch { 2 => 60_000, 1 => 1000, _ => 1 };
        return (int)Math.Clamp((long)numInterval.Value * mult, 1, int.MaxValue);
    }

    /// <summary>Mouse path for the click toggle: a 3 s countdown so the cursor can leave the button.</summary>
    void ClickToggleFromButton()
    {
        if (_countdown.Enabled) { _countdown.Stop(); Refresh_(); return; }
        if (_clickOn) { SetFeatures(false, _jiggleOn); return; }
        _countLeft = 3;
        _countdown.Start();
        Refresh_();
    }

    void CountdownTick()
    {
        if (--_countLeft > 0) { Refresh_(); return; }
        _countdown.Stop();
        SetFeatures(true, _jiggleOn);
    }

    void SetFeatures(bool click, bool jiggle)
    {
        _countdown.Stop();
        if (click && !_clickOn && !ConfirmFastClicking()) click = false;
        _clickOn = click;
        _jiggleOn = jiggle;
        ReadUi();
        _settings.ActiveProfile = _profile.Name;
        if (!click && !jiggle)
        {
            _runner.Stop();
        }
        else if (_runner.IsRunning)
        {
            _runner.Update(Effective());
        }
        else
        {
            try { SettingsStore.Save(_opts.SettingsPath, _settings); } catch { }
            _runner.Start(Effective());
        }
        Refresh_();
    }

    bool ConfirmFastClicking()
    {
        if (IntervalMsFromUi() >= FastClickMs || _settings.FastClickAcknowledged) return true;
        var r = MessageBox.Show(this,
            $"That is more than {1000 / FastClickMs} clicks a second. It can freeze other programs.\nPress F9 at any time to stop.\n\nContinue?",
            "Very fast clicking", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
        if (r != DialogResult.Yes) return false;
        _settings.FastClickAcknowledged = true;
        return true;
    }

    /// <summary>The engine stops itself (click limit, time limit): mirror that in the switches.</summary>
    void SyncFromRunner()
    {
        if (!_runner.IsRunning && (_clickOn || _jiggleOn) && !_countdown.Enabled)
        {
            _clickOn = _jiggleOn = false;
        }
    }

    void Refresh_()
    {
        SyncFromRunner();
        bool running = _runner.IsRunning;
        var st = _runner.State;

        SetToggle(btnClick, _clickOn, _countdown.Enabled ? $"{_countLeft}…" : null);
        SetToggle(btnJiggle, _jiggleOn, null);
        SetHint(btnClick, $"Press {_settings.ToggleHotkey} to turn on or off");
        SetHint(btnJiggle, $"Press {_settings.JiggleHotkey} to turn on or off");
        UpdatePreview();

        if (_countdown.Enabled)
            lblStatus.Text = "Move the cursor to where you want to click.";
        else if (running)
        {
            var t = _runner.Elapsed;
            string state = st switch
            {
                EngineState.PausedByUser => "Paused: you moved the mouse",
                EngineState.OutsideSchedule => "Waiting for your active hours",
                _ => "Running",
            };
            if (_jiggleOn && chkOnlyIdle.Checked && st == EngineState.Running)
                state += $" (jiggle waits until you are idle for {numIdle.Value} s)";
            lblStatus.Text = $"{state}  |  clicks {_runner.Clicks}  |  jiggles {_runner.Jiggles}  |  {(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}\nEmergency stop: {_settings.StopHotkey}";
        }
        else
        {
            var why = _runner.StopReason;
            lblStatus.Text = (why is { Length: > 0 } && why != "Exit" && why != "Stopped" ? why + ". " : "Everything is off. ") +
                             $"Emergency stop: {_settings.StopHotkey}.{_hkWarn}";
        }

        bool anyOn = _clickOn || _jiggleOn;
        _pulse.Active = anyOn;
        lblState.Text = _countdown.Enabled ? "Starting…" : !anyOn ? "Off"
            : st == EngineState.PausedByUser ? "Paused" : st == EngineState.OutsideSchedule ? "Waiting" : "Running";
        lblState.ForeColor = anyOn ? Color.FromArgb(14, 159, 110) : (Dark ? Color.FromArgb(190, 190, 195) : Color.FromArgb(70, 70, 78));
        if (_clickCard != null) _clickCard.AccentOn = _clickOn;
        if (_jiggleCard != null) _jiggleCard.AccentOn = _jiggleOn;
        _tray.Icon = anyOn ? _iconRun : _iconIdle;
        _tray.Text = anyOn ? "Nudge: running" : "Nudge: off";
        Icon = anyOn ? _iconRun : _iconIdle;
        if (_trayClick != null) _trayClick.Checked = _clickOn;
        if (_trayJiggle != null) _trayJiggle.Checked = _jiggleOn;
    }

    bool Dark => Theme.IsDark(_settings.Theme);

    void SetToggle(Button b, bool on, string? overrideText)
    {
        b.Text = overrideText ?? (on ? "ON" : "OFF");
        b.BackColor = on ? Color.FromArgb(22, 128, 61) : (Dark ? Color.FromArgb(70, 70, 76) : Color.FromArgb(214, 214, 220));
        b.ForeColor = on ? Color.White : (Dark ? Color.FromArgb(235, 235, 235) : Color.FromArgb(40, 40, 46));
        b.FlatAppearance.BorderColor = on ? Color.FromArgb(22, 128, 61) : Color.FromArgb(120, 120, 128);
    }

    void SetHint(Button toggle, string text)
    {
        // The hint label sits next to the title, in the same stack as the toggle's header cell.
        if (toggle.Parent is TableLayoutPanel head &&
            head.GetControlFromPosition(0, 0) is FlowLayoutPanel stack &&
            stack.Controls.Cast<Control>().FirstOrDefault(c => (c.Tag as string) == "hint") is Label l)
        {
            l.Text = text;
            l.ForeColor = Dark ? Color.FromArgb(190, 190, 195) : Color.FromArgb(70, 70, 78);
        }
    }

    // ================= profile <-> UI =================

    void FillProfileList()
    {
        _loading = true;
        cmbProfile.Items.Clear();
        foreach (var p in _settings.Profiles) cmbProfile.Items.Add(p);
        cmbProfile.SelectedItem = _profile;
        _loading = false;
    }

    internal void SelectProfile(Profile p)
    {
        if (_loading) return;
        ReadUi();
        _profile = p;
        _settings.ActiveProfile = p.Name;
        LoadUi(p);
        if (_runner.IsRunning) _runner.Update(Effective());
    }

    internal void NewProfile()
    {
        ReadUi();
        var p = new Profile();
        int n = 1;
        while (_settings.Profiles.Any(x => x.Name == $"Profile {n}")) n++;
        p.Name = $"Profile {n}";
        _settings.Profiles.Add(p);
        _profile = p;
        _settings.ActiveProfile = p.Name;
        FillProfileList();
        LoadUi(p);
    }

    internal void DeleteProfile()
    {
        if (_settings.Profiles.Count <= 1) { MessageBox.Show("Keep at least one profile."); return; }
        _settings.Profiles.Remove(_profile);
        _profile = _settings.Profiles[0];
        _settings.ActiveProfile = _profile.Name;
        FillProfileList();
        LoadUi(_profile);
    }

    void SetInterval(int ms)
    {
        if (ms % 60_000 == 0) { cmbUnit.SelectedIndex = 2; numInterval.Value = Math.Clamp(ms / 60_000, 1, 1440); }
        else if (ms % 1000 == 0) { cmbUnit.SelectedIndex = 1; numInterval.Value = Math.Clamp(ms / 1000, 1, 86_400); }
        else { cmbUnit.SelectedIndex = 0; numInterval.Value = Math.Clamp(ms, 1, 86_400_000); }
    }

    void LoadUi(Profile p)
    {
        _loading = true;
        txtName.Text = p.Name;
        cmbButton.SelectedIndex = (int)p.Button;
        cmbMode.SelectedIndex = (int)p.Mode;
        chkDouble.Checked = p.DoubleClick;
        SetInterval(p.IntervalMs);
        numRandom.Value = Math.Clamp(p.RandomJitterMs, 0, 3_600_000);
        numMaxClicks.Value = Math.Max(p.MaxClicks, 0);
        numPosJitter.Value = Math.Clamp(p.PositionJitterPx, 0, 500);
        numX.Value = Math.Clamp(p.FixedPoint.X, -32000, 32000);
        numY.Value = Math.Clamp(p.FixedPoint.Y, -32000, 32000);
        FillSeq();
        numJInterval.Value = Math.Clamp(p.JiggleIntervalSec, 1, 86_400);
        numJPixels.Value = Math.Clamp(p.JigglePixels, 1, 200);
        chkOnlyIdle.Checked = p.JiggleOnlyWhenIdle;
        numIdle.Value = Math.Clamp(p.IdleThresholdSec, 0, 86_400);
        chkPause.Checked = p.PauseOnUserMove;
        numResume.Value = Math.Clamp(p.ResumeAfterSec, 0, 3600);
        numRuntime.Value = Math.Clamp(p.MaxRuntimeMin, 0, 100_000);
        chkAwake.Checked = p.KeepAwake;
        chkSched.Checked = p.ScheduleEnabled;
        dtStart.Value = DateTime.Today + p.ScheduleStart;
        dtEnd.Value = DateTime.Today + p.ScheduleEnd;
        for (int i = 0; i < 7; i++) chkDays[i].Checked = ((int)p.ScheduleDays & (1 << i)) != 0;
        _loading = false;
        UpdatePreview();
    }

    internal void ReadUi()
    {
        var p = _profile;
        var name = txtName.Text.Trim();
        if (name.Length > 0 && p.Name != name && !_settings.Profiles.Any(x => x != p && x.Name == name))
        {
            p.Name = name;
            _loading = true;
            int i = cmbProfile.Items.IndexOf(p);
            if (i >= 0) cmbProfile.Items[i] = p;
            _loading = false;
        }
        _settings.ActiveProfile = p.Name;
        p.Button = (ClickButton)Math.Max(cmbButton.SelectedIndex, 0);
        p.Mode = (ClickMode)Math.Max(cmbMode.SelectedIndex, 0);
        p.DoubleClick = chkDouble.Checked;
        p.IntervalMs = IntervalMsFromUi();
        p.RandomJitterMs = (int)numRandom.Value;
        p.MaxClicks = (int)numMaxClicks.Value;
        p.PositionJitterPx = (int)numPosJitter.Value;
        p.FixedPoint = new ClickPoint((int)numX.Value, (int)numY.Value);
        p.JiggleIntervalSec = (int)numJInterval.Value;
        p.JigglePixels = (int)numJPixels.Value;
        p.JiggleOnlyWhenIdle = chkOnlyIdle.Checked;
        p.IdleThresholdSec = (int)numIdle.Value;
        p.PauseOnUserMove = chkPause.Checked;
        p.ResumeAfterSec = (int)numResume.Value;
        p.MaxRuntimeMin = (int)numRuntime.Value;
        p.KeepAwake = chkAwake.Checked;
        p.ScheduleEnabled = chkSched.Checked;
        p.ScheduleStart = dtStart.Value.TimeOfDay;
        p.ScheduleEnd = dtEnd.Value.TimeOfDay;
        int days = 0;
        for (int i = 0; i < 7; i++) if (chkDays[i].Checked) days |= 1 << i;
        p.ScheduleDays = (Days)days;
    }

    internal void FillSeq()
    {
        lstSeq.Items.Clear();
        int i = 1;
        foreach (var pt in _profile.Sequence) lstSeq.Items.Add($"{i++}.  {pt.X}, {pt.Y}");
    }

    internal void RemoveSeqPoint() { if (lstSeq.SelectedIndex >= 0) { _profile.Sequence.RemoveAt(lstSeq.SelectedIndex); FillSeq(); } }
    internal void ClearSeq() { _profile.Sequence.Clear(); FillSeq(); }

    void AddCurrentPoint()
    {
        var (x, y) = _driver.GetCursor();
        _profile.Sequence.Add(new ClickPoint(x, y));
        FillSeq();
        _tray.ShowBalloonTip(1000, "Nudge", $"Point {_profile.Sequence.Count} added: {x}, {y}", ToolTipIcon.None);
    }

    System.Windows.Forms.Timer? _pickTimer;
    int _pickLeft;

    internal void PickPoint()
    {
        _pickLeft = 3;
        _pickTimer?.Dispose();
        _pickTimer = new System.Windows.Forms.Timer { Interval = 1000 };
        btnPick.Text = $"{_pickLeft}…";
        _pickTimer.Tick += (_, _) =>
        {
            if (--_pickLeft > 0) { btnPick.Text = $"{_pickLeft}…"; return; }
            _pickTimer!.Stop();
            var (x, y) = _driver.GetCursor();
            numX.Value = Math.Clamp(x, -32000, 32000);
            numY.Value = Math.Clamp(y, -32000, 32000);
            btnPick.Text = "Pick in 3 s";
        };
        _pickTimer.Start();
    }

    // ================= advanced window =================

    void ShowAdvanced()
    {
        _adv ??= new AdvancedForm(this);
        _adv.Show(this);
        _adv.Activate();
        ApplyTheme();
    }

    internal Settings Settings => _settings;
    internal string SettingsPath => _opts.SettingsPath;

    internal void OnThemeChanged() { _settings.Theme = (ThemeChoice)cmbTheme.SelectedIndex; ApplyTheme(); }
    internal void OnTrayOptionChanged() => _settings.CloseToTray = chkTray.Checked;
    internal void OnAutostartChanged() => SetAutostart(chkAutostart.Checked);

    internal void ExportSettings(string path)
    {
        ReadUi();
        SettingsStore.Save(path, _settings);
    }

    internal bool ImportSettings(string path)
    {
        var s = SettingsStore.Load(path);
        if (!File.Exists(path) || s.Profiles.Count == 0) return false;
        SetFeatures(false, false);
        _settings.Profiles = s.Profiles;
        _settings.ActiveProfile = s.ActiveProfile;
        _settings.Theme = s.Theme;
        _settings.ToggleHotkey = s.ToggleHotkey; _settings.JiggleHotkey = s.JiggleHotkey;
        _settings.StopHotkey = s.StopHotkey; _settings.AddPointHotkey = s.AddPointHotkey;
        _profile = _settings.Active();
        FillProfileList(); LoadUi(_profile);
        txtHkClick.Text = _settings.ToggleHotkey; txtHkJiggle.Text = _settings.JiggleHotkey;
        txtHkStop.Text = _settings.StopHotkey; txtHkAdd.Text = _settings.AddPointHotkey;
        cmbTheme.SelectedIndex = (int)_settings.Theme;
        RegisterHotkeys(false);
        ApplyTheme();
        return true;
    }

    internal void ResetAll()
    {
        SetFeatures(false, false);
        var d = new Settings();
        _settings.Profiles = d.Profiles;
        _settings.ActiveProfile = d.ActiveProfile;
        _settings.ToggleHotkey = d.ToggleHotkey; _settings.JiggleHotkey = d.JiggleHotkey;
        _settings.StopHotkey = d.StopHotkey; _settings.AddPointHotkey = d.AddPointHotkey;
        _profile = _settings.Active();
        FillProfileList(); LoadUi(_profile);
        txtHkClick.Text = _settings.ToggleHotkey; txtHkJiggle.Text = _settings.JiggleHotkey;
        txtHkStop.Text = _settings.StopHotkey; txtHkAdd.Text = _settings.AddPointHotkey;
        RegisterHotkeys(false);
    }

    // ================= hotkeys =================

    internal void ApplyHotkeys()
    {
        var old = (_settings.ToggleHotkey, _settings.JiggleHotkey, _settings.StopHotkey, _settings.AddPointHotkey);
        _settings.ToggleHotkey = txtHkClick.Text.Trim();
        _settings.JiggleHotkey = txtHkJiggle.Text.Trim();
        _settings.StopHotkey = txtHkStop.Text.Trim();
        _settings.AddPointHotkey = txtHkAdd.Text.Trim();
        if (!RegisterHotkeys(showErrors: true))
        {
            (_settings.ToggleHotkey, _settings.JiggleHotkey, _settings.StopHotkey, _settings.AddPointHotkey) = old;
            txtHkClick.Text = old.Item1; txtHkJiggle.Text = old.Item2; txtHkStop.Text = old.Item3; txtHkAdd.Text = old.Item4;
            RegisterHotkeys(showErrors: false);
        }
        Refresh_();
    }

    void UnregisterAll()
    {
        foreach (var id in new[] { HK_CLICK, HK_JIGGLE, HK_STOP, HK_ADDPOINT }) UnregisterHotKey(Handle, id);
    }

    bool RegisterHotkeys(bool showErrors)
    {
        UnregisterAll();
        _hkWarn = "";
        bool ok = true;
        void One(int id, string text, string label)
        {
            if (Hotkey.TryParse(text, out var mods, out var vk) && RegisterHotKey(Handle, id, mods | 0x4000, vk)) return;
            ok = false;
            _hkWarn += $" The key \"{text}\" ({label}) is used by another app. Change it in Advanced.";
            if (showErrors) MessageBox.Show($"Cannot use \"{text}\" for {label}. Try F6, or Ctrl+Alt+F6. Another app may be using it.", "Nudge");
        }
        One(HK_CLICK, _settings.ToggleHotkey, "auto-click");
        One(HK_JIGGLE, _settings.JiggleHotkey, "jiggle");
        One(HK_STOP, _settings.StopHotkey, "emergency stop");
        One(HK_ADDPOINT, _settings.AddPointHotkey, "add point");
        return ok;
    }

    // ================= tray, theme, autostart =================

    void SetupTray()
    {
        var menu = new ContextMenuStrip { Font = new Font("Segoe UI", 11f) };
        _trayClick = new ToolStripMenuItem("Auto-click", null, (_, _) => SetFeatures(!_clickOn, _jiggleOn));
        _trayJiggle = new ToolStripMenuItem("Jiggle", null, (_, _) => SetFeatures(_clickOn, !_jiggleOn));
        menu.Items.Add(_trayClick);
        menu.Items.Add(_trayJiggle);
        menu.Items.Add("Stop everything", null, (_, _) => SetFeatures(false, false));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Show Nudge", null, (_, _) => ShowWindow());
        menu.Items.Add("Exit", null, (_, _) => { _exiting = true; Close(); });
        _tray.ContextMenuStrip = menu;
        _tray.Icon = _iconIdle;
        _tray.Text = "Nudge";
        _tray.Visible = true;
        _tray.DoubleClick += (_, _) => ShowWindow();
    }

    void ShowWindow()
    {
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    void ApplyTheme()
    {
        bool dark = Dark;
        Ui.SetPalette(dark);
        Ui.Skin(this, dark);
        if (_adv != null) Ui.Skin(_adv, dark);
        Theme.Apply(this, dark);
        if (_adv != null) Theme.Apply(_adv, dark);
        // cards sit one step above the page
        foreach (var c in AllControls(this).Where(c => c.Tag as string == "card"))
        {
            c.BackColor = dark ? Color.FromArgb(40, 40, 44) : Color.White;
            if (c is RoundedCard rc) rc.BorderColor = dark ? Color.FromArgb(70, 70, 78) : Color.FromArgb(205, 205, 212);
        }
        foreach (var c in AllControls(this).Where(c => InCard(c)))
            if (c is not Button and not KryptonNumericUpDown and not KryptonComboBox and not KryptonTextBox)
                c.BackColor = dark ? Color.FromArgb(40, 40, 44) : Color.White;
        foreach (var l in new[] { lnkClickMore, lnkJiggleMore })
            l.LinkColor = l.ActiveLinkColor = dark ? Color.FromArgb(120, 180, 255) : Color.FromArgb(0, 80, 180);
        lblPreview.ForeColor = dark ? Color.FromArgb(190, 190, 195) : Color.FromArgb(70, 70, 78);
        Refresh_();
    }

    static bool InCard(Control c)
    {
        for (var p = c.Parent; p != null; p = p.Parent) if (p.Tag as string == "card") return true;
        return false;
    }

    static IEnumerable<Control> AllControls(Control root)
    {
        foreach (Control c in root.Controls)
        {
            yield return c;
            foreach (var d in AllControls(c)) yield return d;
        }
    }

    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    static bool IsAutostart()
    {
        using var k = Registry.CurrentUser.OpenSubKey(RunKey);
        return k?.GetValue("Nudge") != null;
    }

    void SetAutostart(bool on)
    {
        try
        {
            using var k = Registry.CurrentUser.CreateSubKey(RunKey);
            if (on) k.SetValue("Nudge", $"\"{Environment.ProcessPath}\" --minimized");
            else k.DeleteValue("Nudge", false);
            _settings.StartWithWindows = on;
        }
        catch (Exception ex) { MessageBox.Show("Could not change autostart: " + ex.Message); }
    }

    static Icon MakeIcon(Color c)
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var b = new SolidBrush(c);
            g.FillEllipse(b, 2, 2, 28, 28);
            using var pen = new Pen(Color.White, 3.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLine(pen, 9, 22, 22, 9);
            g.DrawLine(pen, 12, 9, 22, 9);
            g.DrawLine(pen, 22, 9, 22, 19);
        }
        return Icon.FromHandle(bmp.GetHicon());
    }
}





