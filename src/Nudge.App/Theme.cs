using System.Runtime.InteropServices;
using Microsoft.Win32;
using Nudge.Core;

namespace Nudge.App;

static class Theme
{
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    public static bool IsDark(ThemeChoice c)
    {
        if (c == ThemeChoice.Dark) return true;
        if (c == ThemeChoice.Light) return false;
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return k?.GetValue("AppsUseLightTheme") is int v && v == 0;
        }
        catch { return false; }
    }

    public static void Apply(Form form, bool dark)
    {
        var back = dark ? Color.FromArgb(30, 30, 32) : SystemColors.Control;
        var fore = dark ? Color.FromArgb(230, 230, 230) : SystemColors.ControlText;
        var input = dark ? Color.FromArgb(48, 48, 52) : SystemColors.Window;
        form.BackColor = back;
        form.ForeColor = fore;
        Walk(form.Controls, back, fore, input, dark);
        if (form.IsHandleCreated)
        {
            int v = dark ? 1 : 0;
            DwmSetWindowAttribute(form.Handle, 20, ref v, sizeof(int));
        }
    }

    static void Walk(Control.ControlCollection cs, Color back, Color fore, Color input, bool dark)
    {
        foreach (Control c in cs)
        {
            if (c.GetType().Namespace?.StartsWith("Krypton") == true) continue; // themed by the Krypton palette
            if (c.Tag as string == "hint") { c.BackColor = back; c.ForeColor = dark ? Color.FromArgb(180, 184, 192) : Color.FromArgb(80, 86, 96); continue; }
            switch (c)
            {
                case TextBox or NumericUpDown or ListBox:
                    c.BackColor = input; c.ForeColor = fore; break;
                case ComboBox cb:
                    cb.BackColor = input; cb.ForeColor = fore;
                    cb.FlatStyle = dark ? FlatStyle.Flat : FlatStyle.Standard; break;
                case Button b:
                    b.FlatStyle = dark ? FlatStyle.Flat : FlatStyle.Standard;
                    b.BackColor = dark ? Color.FromArgb(62, 62, 68) : SystemColors.Control;
                    b.ForeColor = fore;
                    b.FlatAppearance.BorderColor = Color.FromArgb(90, 90, 96);
                    break;
                default:
                    c.BackColor = back; c.ForeColor = fore; break;
            }
            if (c.HasChildren) Walk(c.Controls, back, fore, input, dark);
        }
    }
}

