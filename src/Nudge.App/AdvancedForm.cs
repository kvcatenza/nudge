using Krypton.Toolkit;
using Nudge.Core;

namespace Nudge.App;

/// <summary>Layer 3: everything that does not belong on the main screen.</summary>
sealed class AdvancedForm : Form
{
    readonly MainForm _m;

    public AdvancedForm(MainForm m)
    {
        _m = m;
        Text = "Nudge: Advanced";
        Icon = m.Icon;
        Font = new Font("Segoe UI", 11f);
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(600, 700);
        MinimumSize = new Size(560, 400);
        ShowInTaskbar = false;

        var btnNew = new KryptonButton { Text = "New profile", AutoSize = true };
        var btnDel = new KryptonButton { Text = "Delete profile", AutoSize = true };
        var btnSeqDel = new KryptonButton { Text = "Remove selected", AutoSize = true };
        var btnSeqClear = new KryptonButton { Text = "Clear list", AutoSize = true };
        var btnHk = new KryptonButton { Text = "Apply keys", AutoSize = true };
        var btnExport = new KryptonButton { Text = "Export settings…", AutoSize = true };
        var btnImport = new KryptonButton { Text = "Import settings…", AutoSize = true };
        var btnReset = new KryptonButton { Text = "Reset everything", AutoSize = true };

        btnNew.Click += (_, _) => _m.NewProfile();
        btnDel.Click += (_, _) => _m.DeleteProfile();
        m.cmbProfile.SelectedIndexChanged += (_, _) => { if (m.cmbProfile.SelectedItem is Profile p) m.SelectProfile(p); };
        m.btnPick.Click += (_, _) => m.PickPoint();
        btnSeqDel.Click += (_, _) => m.RemoveSeqPoint();
        btnSeqClear.Click += (_, _) => m.ClearSeq();
        m.cmbTheme.SelectedIndexChanged += (_, _) => m.OnThemeChanged();
        m.chkTray.CheckedChanged += (_, _) => m.OnTrayOptionChanged();
        m.chkAutostart.CheckedChanged += (_, _) => m.OnAutostartChanged();
        btnHk.Click += (_, _) => m.ApplyHotkeys();
        btnExport.Click += (_, _) =>
        {
            using var d = new SaveFileDialog { Filter = "Nudge settings (*.json)|*.json", FileName = "nudge-settings.json" };
            if (d.ShowDialog(this) == DialogResult.OK) m.ExportSettings(d.FileName);
        };
        btnImport.Click += (_, _) =>
        {
            using var d = new OpenFileDialog { Filter = "Nudge settings (*.json)|*.json" };
            if (d.ShowDialog(this) == DialogResult.OK && !m.ImportSettings(d.FileName))
                MessageBox.Show(this, "That file is not a Nudge settings file.", "Nudge");
        };
        btnReset.Click += (_, _) =>
        {
            if (MessageBox.Show(this, "Put every profile, key and option back to the defaults?", "Reset everything",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
                m.ResetAll();
        };

        var col = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Padding = new Padding(20, 16, 12, 8),
        };
        col.Controls.Add(Group("Profiles",
            "A profile is a saved set of options. Switch between them any time.",
            MainForm.Row(MainForm.L("Profile"), m.cmbProfile),
            MainForm.Row(MainForm.L("Name"), m.txtName),
            MainForm.Row(btnNew, btnDel)));
        col.Controls.Add(Group("Where to click",
            "Auto-click normally clicks where the cursor is. Choose a fixed point or a list instead.",
            MainForm.Row(m.cmbMode),
            MainForm.Row(MainForm.L("Point X"), m.numX, MainForm.L("Y"), m.numY, m.btnPick),
            MainForm.Row(MainForm.L("List of points"), m.lstSeq),
            MainForm.Row(btnSeqDel, btnSeqClear),
            MainForm.Row(MainForm.L("Add the current cursor position to the list with"), m.txtHkAdd)));
        col.Controls.Add(Group("Active hours",
            "Nudge waits outside these hours. Overnight hours work, such as 22:00 to 06:00.",
            MainForm.Row(m.chkSched, m.dtStart, MainForm.L("to"), m.dtEnd),
            MainForm.Row(m.chkDays.Cast<Control>().ToArray())));
        col.Controls.Add(Group("Safety and awake",
            null,
            MainForm.Row(MainForm.L("After I move the mouse, wait"), m.numResume, MainForm.L("seconds")),
            MainForm.Row(MainForm.L("Turn everything off after"), m.numRuntime, MainForm.L("minutes (0 = never)")),
            MainForm.Row(m.chkAwake)));
        col.Controls.Add(Group("Hotkeys",
            "Work from any app. Examples: F6, Ctrl+Alt+F6.",
            MainForm.Row(MainForm.L("Auto-click"), m.txtHkClick, MainForm.L("Jiggle"), m.txtHkJiggle),
            MainForm.Row(MainForm.L("Emergency stop"), m.txtHkStop),
            MainForm.Row(btnHk)));
        col.Controls.Add(Group("This app",
            null,
            MainForm.Row(MainForm.L("Look"), m.cmbTheme),
            MainForm.Row(m.chkAutostart),
            MainForm.Row(m.chkTray),
            MainForm.Row(btnExport, btnImport),
            MainForm.Row(btnReset)));

        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        scroll.Controls.Add(col);
        Controls.Add(scroll);

        // Hide instead of close so the shared controls keep their state.
        FormClosing += (_, e) =>
        {
            if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; _m.ReadUi(); Hide(); }
        };
    }

    /// <summary>A section: a bold heading, a short plain-words help line, then the controls. No boxes.</summary>
    static Control Group(string title, string? help, params Control[] rows)
    {
        var flow = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false,
            Margin = new Padding(0, 0, 0, 18), Tag = "section",
        };
        flow.Controls.Add(new Label
        {
            Text = title, AutoSize = true, Font = Ui.Display(15f, FontStyle.Bold), Margin = new Padding(0, 0, 0, 2),
        });
        if (help != null)
            flow.Controls.Add(new Label
            {
                Text = help, AutoSize = true, MaximumSize = new Size(520, 0), Font = Ui.Body(10f),
                Tag = "hint", Margin = new Padding(0, 0, 0, 4),
            });
        flow.Controls.AddRange(rows);
        return flow;
    }
}
