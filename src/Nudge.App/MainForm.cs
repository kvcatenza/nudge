using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Nudge.Core;

namespace Nudge.App;

sealed class MainForm : Form
{
    const int WM_HOTKEY = 0x0312;
    const int HK_TOGGLE = 1, HK_STOP = 2, HK_ADDPOINT = 3;
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);

    readonly Options _opts;
    readonly Settings _settings;
    readonly WinInputDriver _driver = new();
    readonly Runner _runner;
    readonly NotifyIcon _tray = new();
    readonly System.Windows.Forms.Timer _uiTimer = new() { Interval = 200 };
    readonly System.Windows.Forms.Timer _countdown = new() { Interval = 1000 };
    readonly Icon _iconIdle = MakeIcon(Color.FromArgb(110, 120, 135));
    readonly Icon _iconRun = MakeIcon(Color.FromArgb(40, 190, 90));
    Profile _profile;
    bool _loading, _exiting, _hideFirst;
    int _countLeft;
    string _hkWarn = "";

    // controls
    readonly ComboBox cmbProfile = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 170 };
    readonly TextBox txtName = new() { Width = 130 };
    readonly CheckBox chkClick = new() { Text = "Auto-click", AutoSize = true };
    readonly ComboBox cmbButton = Combo("Left", "Right", "Middle");
    readonly ComboBox cmbMode = Combo("At cursor", "Fixed point", "Sequence of points");
    readonly NumericUpDown numInterval = Num(1, 86_400_000, 1000, 80);
    readonly ComboBox cmbUnit = Combo("ms", "s", "min");
    readonly NumericUpDown numRandom = Num(0, 3_600_000, 0, 80);
    readonly CheckBox chkDouble = new() { Text = "Double click", AutoSize = true };
    readonly NumericUpDown numMaxClicks = Num(0, int.MaxValue, 0, 90);
    readonly NumericUpDown numPosJitter = Num(0, 500, 0, 60);
    readonly NumericUpDown numX = Num(-32000, 32000, 0, 70);
    readonly NumericUpDown numY = Num(-32000, 32000, 0, 70);
    readonly Button btnPick = new() { Text = "Pick (3 s)", AutoSize = true };
    readonly ListBox lstSeq = new() { Height = 70, Width = 150 };
    readonly Button btnSeqDel = new() { Text = "Remove", AutoSize = true };
    readonly Button btnSeqClear = new() { Text = "Clear", AutoSize = true };
    readonly CheckBox chkJiggle = new() { Text = "Mouse jiggle", AutoSize = true };
    readonly NumericUpDown numJInterval = Num(1, 86_400, 30, 70);
    readonly NumericUpDown numJPixels = Num(1, 200, 2, 60);
    readonly CheckBox chkOnlyIdle = new() { Text = "Only when I am idle for", AutoSize = true };
    readonly NumericUpDown numIdle = Num(0, 86_400, 10, 70);
    readonly CheckBox chkPause = new() { Text = "Pause when I move the mouse, resume after", AutoSize = true };
    readonly NumericUpDown numResume = Num(0, 3600, 3, 60);
    readonly NumericUpDown numRuntime = Num(0, 100_000, 0, 80);
    readonly CheckBox chkAwake = new() { Text = "Keep PC and screen awake (no mouse movement needed)", AutoSize = true };
    readonly CheckBox chkSched = new() { Text = "Only run during active hours", AutoSize = true };
    readonly DateTimePicker dtStart = TimePick();
    readonly DateTimePicker dtEnd = TimePick();
    readonly CheckBox[] chkDays = new[] { "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun" }
        .Select(d => new CheckBox { Text = d, AutoSize = true }).ToArray();
    readonly ComboBox cmbTheme = Combo("Follow Windows", "Light", "Dark");
    readonly CheckBox chkAutostart = new() { Text = "Start with Windows (hidden in tray)", AutoSize = true };
    readonly CheckBox chkTray = new() { Text = "Close button hides to tray", AutoSize = true };
    readonly TextBox txtHkToggle = new() { Width = 90 };
    readonly TextBox txtHkStop = new() { Width = 90 };
    readonly TextBox txtHkAdd = new() { Width = 90 };
    readonly Button btnHk = new() { Text = "Apply keys", AutoSize = true };
    readonly Button btnStart = new() { Height = 44, Dock = DockStyle.Fill, Font = new Font("Segoe UI", 12, FontStyle.Bold) };
    readonly Label lblStatus = new() { AutoSize = true, Padding = new Padding(0, 6, 0, 0) };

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
        ClientSize = new Size(600, 760);
        MinimumSize = new Size(560, 500);
        Font = new Font("Segoe UI", 9f);

        BuildLayout();
        WireEvents();
        SetupTray();

        _ = Handle; // create the window now so hotkeys work even when hidden
        FillProfileList();
        LoadUi(_profile);
        txtHkToggle.Text = _settings.ToggleHotkey;
        txtHkStop.Text = _settings.StopHotkey;
        txtHkAdd.Text = _settings.AddPointHotkey;
        cmbTheme.SelectedIndex = (int)_settings.Theme;
        chkAutostart.Checked = IsAutostart();
        chkTray.Checked = _settings.CloseToTray;
        RegisterHotkeys(showErrors: false);
        ApplyTheme();

        _hideFirst = opts.StartMinimized;
        _uiTimer.Tick += (_, _) => RefreshStatus();
        _uiTimer.Start();
        if (opts.AutoStart) Shown += (_, _) => BeginRun();
    }

    // ---------- layout ----------

    static ComboBox Combo(params string[] items)
    {
        var c = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
        c.Items.AddRange(items);
        c.SelectedIndex = 0;
        return c;
    }

    static NumericUpDown Num(int min, int max, int val, int width) =>
        new() { Minimum = min, Maximum = max, Value = val, Width = width };

    static DateTimePicker TimePick() => new()
    {
        Format = DateTimePickerFormat.Custom, CustomFormat = "HH:mm", ShowUpDown = true, Width = 65,
    };

    static Label L(string t) => new() { Text = t, AutoSize = true, Padding = new Padding(0, 5, 4, 0) };

    static FlowLayoutPanel Row(params Control[] cs)
    {
        var p = new FlowLayoutPanel
        {
            AutoSize = true, WrapContents = true, Margin = new Padding(0, 2, 0, 2), MaximumSize = new Size(525, 0),
        };
        p.Controls.AddRange(cs);
        return p;
    }

    static GroupBox Group(string title, params Control[] rows)
    {
        var g = new GroupBox
        {
            Text = title, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(560, 0), Padding = new Padding(10, 4, 10, 8),
        };
        var flow = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Dock = DockStyle.Top,
        };
        flow.Controls.AddRange(rows);
        g.Controls.Add(flow);
        return g;
    }

    void BuildLayout()
    {
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(10, 6, 10, 6) };
        var col = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Dock = DockStyle.Top,
        };

        var btnNew = new Button { Text = "New", AutoSize = true, Name = "btnNew" };
        var btnDel = new Button { Text = "Delete", AutoSize = true, Name = "btnDel" };
        btnNew.Click += (_, _) => NewProfile();
        btnDel.Click += (_, _) => DeleteProfile();

        var sections = new Control[]
        {
            Group("Profile", Row(L("Profile"), cmbProfile, L("Name"), txtName, btnNew, btnDel)),
            Group("Auto-click",
                Row(chkClick, L("Button"), cmbButton, chkDouble),
                Row(L("Where"), cmbMode, L("Point X"), numX, L("Y"), numY, btnPick),
                Row(L("Sequence"), lstSeq, Row(btnSeqDel, btnSeqClear), L("(press the Add-point key to record the cursor)")),
                Row(L("Every"), numInterval, cmbUnit, L("random +/-"), numRandom, L("ms")),
                Row(L("Stop after"), numMaxClicks, L("clicks (0 = never)"), L("Point jitter +/-"), numPosJitter, L("px"))),
            Group("Mouse jiggle",
                Row(chkJiggle, L("every"), numJInterval, L("s, move"), numJPixels, L("px")),
                Row(chkOnlyIdle, numIdle, L("s"))),
            Group("Safety and keep-awake",
                Row(chkPause, numResume, L("s")),
                Row(L("Stop after"), numRuntime, L("minutes (0 = never)")),
                Row(chkAwake)),
            Group("Active hours",
                Row(chkSched, L("from"), dtStart, L("to"), dtEnd),
                Row(chkDays.Cast<Control>().ToArray())),
            Group("App",
                Row(L("Theme"), cmbTheme, chkAutostart),
                Row(chkTray),
                Row(L("Start/stop key"), txtHkToggle, L("Stop key"), txtHkStop, L("Add-point key"), txtHkAdd, btnHk)),
        };
        foreach (var s in sections) { s.Margin = new Padding(0, 0, 0, 6); col.Controls.Add(s); }
        scroll.Controls.Add(col);

        var bottom = new TableLayoutPanel
        {
            Dock = DockStyle.Bottom, Height = 84, ColumnCount = 1, RowCount = 2, Padding = new Padding(10, 4, 10, 4),
        };
        bottom.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        bottom.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        bottom.Controls.Add(btnStart, 0, 0);
        bottom.Controls.Add(lblStatus, 0, 1);

        Controls.Add(scroll);
        Controls.Add(bottom);
    }

    // ---------- events ----------

    void WireEvents()
    {
        btnStart.Click += (_, _) => ToggleFromButton();
        cmbProfile.SelectedIndexChanged += (_, _) =>
        {
            if (_loading || cmbProfile.SelectedItem is not Profile p) return;
            ReadUi();
            _profile = p;
            _settings.ActiveProfile = p.Name;
            LoadUi(p);
        };
        btnPick.Click += (_, _) => PickPoint();
        btnSeqDel.Click += (_, _) =>
        {
            if (lstSeq.SelectedIndex >= 0) { _profile.Sequence.RemoveAt(lstSeq.SelectedIndex); FillSeq(); }
        };
        btnSeqClear.Click += (_, _) => { _profile.Sequence.Clear(); FillSeq(); };
        cmbTheme.SelectedIndexChanged += (_, _) => { if (!_loading) { _settings.Theme = (ThemeChoice)cmbTheme.SelectedIndex; ApplyTheme(); } };
        chkAutostart.CheckedChanged += (_, _) => { if (!_loading) SetAutostart(chkAutostart.Checked); };
        chkTray.CheckedChanged += (_, _) => _settings.CloseToTray = chkTray.Checked;
        btnHk.Click += (_, _) => ApplyHotkeys();
        _countdown.Tick += (_, _) => CountdownTick();
        FormClosing += OnFormClosing;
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
                case HK_TOGGLE: if (_runner.IsRunning) StopRun(); else BeginRun(); break;
                case HK_STOP: StopRun(); break;
                case HK_ADDPOINT: AddCurrentPoint(); break;
            }
            return;
        }
        base.WndProc(ref m);
    }

    // ---------- run control ----------

    void ToggleFromButton()
    {
        if (_countdown.Enabled) { _countdown.Stop(); RefreshStatus(); return; }
        if (_runner.IsRunning) { StopRun(); return; }
        // Give time to move the cursor off the Start button.
        _countLeft = 3;
        _countdown.Start();
        RefreshStatus();
    }

    void CountdownTick()
    {
        if (--_countLeft > 0) { RefreshStatus(); return; }
        _countdown.Stop();
        BeginRun();
    }

    void BeginRun()
    {
        if (_runner.IsRunning) return;
        ReadUi();
        _settings.ActiveProfile = _profile.Name;
        try { SettingsStore.Save(_opts.SettingsPath, _settings); } catch { }
        _runner.Start(_profile);
        RefreshStatus();
    }

    void StopRun()
    {
        _countdown.Stop();
        _runner.Stop();
        RefreshStatus();
    }

    void RefreshStatus()
    {
        bool running = _runner.IsRunning;
        var st = _runner.State;
        if (_countdown.Enabled)
        {
            btnStart.Text = $"Starting in {_countLeft}...  (click to cancel)";
            lblStatus.Text = "Move the cursor where you want to click.";
        }
        else if (running)
        {
            btnStart.Text = $"Stop  ({_settings.ToggleHotkey})";
            var t = _runner.Elapsed;
            string state = st switch
            {
                EngineState.PausedByUser => "Paused: you moved the mouse",
                EngineState.OutsideSchedule => "Waiting for active hours",
                _ => "Running",
            };
            lblStatus.Text = $"{state}  |  clicks {_runner.Clicks}  |  jiggles {_runner.Jiggles}  |  {(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}";
        }
        else
        {
            btnStart.Text = $"Start  ({_settings.ToggleHotkey})";
            var why = _runner.StopReason;
            lblStatus.Text = (why != null && why != "Exit" ? why + ". " : "Stopped. ") +
                             $"Clicks {_runner.Clicks}, jiggles {_runner.Jiggles}.  Emergency stop: {_settings.StopHotkey}.{_hkWarn}";
        }
        _tray.Icon = running ? _iconRun : _iconIdle;
        _tray.Text = running ? "Nudge: running" : "Nudge: stopped";
        Icon = running ? _iconRun : _iconIdle;
        if (_trayToggle != null) _trayToggle.Text = running ? "Stop" : "Start";
    }

    // ---------- profile <-> UI ----------

    void FillProfileList()
    {
        _loading = true;
        cmbProfile.Items.Clear();
        foreach (var p in _settings.Profiles) cmbProfile.Items.Add(p);
        cmbProfile.SelectedItem = _profile;
        _loading = false;
    }

    void NewProfile()
    {
        ReadUi();
        var p = new Profile();
        string name = "Profile"; int n = 1;
        while (_settings.Profiles.Any(x => x.Name == $"{name} {n}")) n++;
        p.Name = $"{name} {n}";
        _settings.Profiles.Add(p);
        _profile = p;
        _settings.ActiveProfile = p.Name;
        FillProfileList();
        LoadUi(p);
    }

    void DeleteProfile()
    {
        if (_settings.Profiles.Count <= 1) { MessageBox.Show("Keep at least one profile."); return; }
        _settings.Profiles.Remove(_profile);
        _profile = _settings.Profiles[0];
        _settings.ActiveProfile = _profile.Name;
        FillProfileList();
        LoadUi(_profile);
    }

    void LoadUi(Profile p)
    {
        _loading = true;
        txtName.Text = p.Name;
        chkClick.Checked = p.ClickEnabled;
        cmbButton.SelectedIndex = (int)p.Button;
        cmbMode.SelectedIndex = (int)p.Mode;
        chkDouble.Checked = p.DoubleClick;
        int ms = p.IntervalMs;
        if (ms % 60_000 == 0) { cmbUnit.SelectedIndex = 2; numInterval.Value = Math.Clamp(ms / 60_000, 1, 1440); }
        else if (ms % 1000 == 0) { cmbUnit.SelectedIndex = 1; numInterval.Value = Math.Clamp(ms / 1000, 1, 86_400); }
        else { cmbUnit.SelectedIndex = 0; numInterval.Value = Math.Clamp(ms, 1, 86_400_000); }
        numRandom.Value = Math.Clamp(p.RandomJitterMs, 0, 3_600_000);
        numMaxClicks.Value = Math.Max(p.MaxClicks, 0);
        numPosJitter.Value = Math.Clamp(p.PositionJitterPx, 0, 500);
        numX.Value = Math.Clamp(p.FixedPoint.X, -32000, 32000);
        numY.Value = Math.Clamp(p.FixedPoint.Y, -32000, 32000);
        FillSeq();
        chkJiggle.Checked = p.JiggleEnabled;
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
        string[] names = { "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun" };
        for (int i = 0; i < 7; i++) chkDays[i].Checked = ((int)p.ScheduleDays & (1 << i)) != 0;
        _loading = false;
    }

    void ReadUi()
    {
        var p = _profile;
        var name = txtName.Text.Trim();
        if (name.Length > 0 && !_settings.Profiles.Any(x => x != p && x.Name == name))
        {
            if (p.Name != name)
            {
                p.Name = name;
                _loading = true;
                int i = cmbProfile.Items.IndexOf(p);
                if (i >= 0) cmbProfile.Items[i] = p; // refresh the label
                _loading = false;
            }
        }
        _settings.ActiveProfile = p.Name;
        p.ClickEnabled = chkClick.Checked;
        p.Button = (ClickButton)Math.Max(cmbButton.SelectedIndex, 0);
        p.Mode = (ClickMode)Math.Max(cmbMode.SelectedIndex, 0);
        p.DoubleClick = chkDouble.Checked;
        long mult = cmbUnit.SelectedIndex switch { 2 => 60_000, 1 => 1000, _ => 1 };
        p.IntervalMs = (int)Math.Clamp((long)numInterval.Value * mult, 1, int.MaxValue);
        p.RandomJitterMs = (int)numRandom.Value;
        p.MaxClicks = (int)numMaxClicks.Value;
        p.PositionJitterPx = (int)numPosJitter.Value;
        p.FixedPoint = new ClickPoint((int)numX.Value, (int)numY.Value);
        p.JiggleEnabled = chkJiggle.Checked;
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

    void FillSeq()
    {
        lstSeq.Items.Clear();
        int i = 1;
        foreach (var pt in _profile.Sequence) lstSeq.Items.Add($"{i++}.  {pt.X}, {pt.Y}");
    }

    void AddCurrentPoint()
    {
        var (x, y) = _driver.GetCursor();
        _profile.Sequence.Add(new ClickPoint(x, y));
        FillSeq();
        _tray.ShowBalloonTip(1000, "Nudge", $"Point {_profile.Sequence.Count} added: {x}, {y}", ToolTipIcon.None);
    }

    int _pickLeft;
    System.Windows.Forms.Timer? _pickTimer;

    void PickPoint()
    {
        _pickLeft = 3;
        _pickTimer?.Dispose();
        _pickTimer = new System.Windows.Forms.Timer { Interval = 1000 };
        btnPick.Text = $"{_pickLeft}...";
        _pickTimer.Tick += (_, _) =>
        {
            if (--_pickLeft > 0) { btnPick.Text = $"{_pickLeft}..."; return; }
            _pickTimer!.Stop();
            var (x, y) = _driver.GetCursor();
            numX.Value = Math.Clamp(x, -32000, 32000);
            numY.Value = Math.Clamp(y, -32000, 32000);
            btnPick.Text = "Pick (3 s)";
        };
        _pickTimer.Start();
    }

    // ---------- hotkeys ----------

    void ApplyHotkeys()
    {
        var old = (_settings.ToggleHotkey, _settings.StopHotkey, _settings.AddPointHotkey);
        _settings.ToggleHotkey = txtHkToggle.Text.Trim();
        _settings.StopHotkey = txtHkStop.Text.Trim();
        _settings.AddPointHotkey = txtHkAdd.Text.Trim();
        if (!RegisterHotkeys(showErrors: true))
        {
            (_settings.ToggleHotkey, _settings.StopHotkey, _settings.AddPointHotkey) = old;
            txtHkToggle.Text = old.Item1; txtHkStop.Text = old.Item2; txtHkAdd.Text = old.Item3;
            RegisterHotkeys(showErrors: false);
        }
        RefreshStatus();
    }

    void UnregisterAll()
    {
        foreach (var id in new[] { HK_TOGGLE, HK_STOP, HK_ADDPOINT }) UnregisterHotKey(Handle, id);
    }

    bool RegisterHotkeys(bool showErrors)
    {
        UnregisterAll();
        _hkWarn = "";
        bool ok = true;
        void One(int id, string text, string label)
        {
            if (Hotkey.TryParse(text, out var mods, out var vk) && RegisterHotKey(Handle, id, mods | 0x4000 /* no repeat */, vk)) return;
            ok = false;
            _hkWarn += $" Key \"{text}\" ({label}) is taken by another app.";
            if (showErrors) MessageBox.Show($"Cannot use \"{text}\" for {label}. Try something like F6 or Ctrl+Alt+F6. It may be taken by another app.", "Nudge");
        }
        One(HK_TOGGLE, _settings.ToggleHotkey, "start/stop");
        One(HK_STOP, _settings.StopHotkey, "emergency stop");
        One(HK_ADDPOINT, _settings.AddPointHotkey, "add point");
        return ok;
    }

    // ---------- tray, theme, autostart ----------

    ToolStripMenuItem? _trayToggle;

    void SetupTray()
    {
        var menu = new ContextMenuStrip();
        _trayToggle = new ToolStripMenuItem("Start", null, (_, _) => { if (_runner.IsRunning) StopRun(); else BeginRun(); });
        menu.Items.Add(_trayToggle);
        menu.Items.Add("Show window", null, (_, _) => ShowWindow());
        menu.Items.Add(new ToolStripSeparator());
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

    void ApplyTheme() => Theme.Apply(this, Theme.IsDark(_settings.Theme));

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
            g.DrawLine(pen, 9, 22, 22, 9);   // a nudge: diagonal arrow
            g.DrawLine(pen, 12, 9, 22, 9);
            g.DrawLine(pen, 22, 9, 22, 19);
        }
        var h = bmp.GetHicon();
        return Icon.FromHandle(h);
    }
}
