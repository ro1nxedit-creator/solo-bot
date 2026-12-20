using System;
using System.Drawing;
using System.Windows.Forms;
using RSBot.Profiles;
using SDUI;
using SDUI.Controls;
using SDUI.Helpers;
using Button = System.Windows.Forms.Button;
using CheckBox = System.Windows.Forms.CheckBox;
using ComboBox = System.Windows.Forms.ComboBox;
using GroupBox = System.Windows.Forms.GroupBox;
using Label = System.Windows.Forms.Label;
using LinkLabel = System.Windows.Forms.LinkLabel;
using ListBox = System.Windows.Forms.ListBox;
using ListView = System.Windows.Forms.ListView;
using MenuStrip = System.Windows.Forms.MenuStrip;
using RadioButton = System.Windows.Forms.RadioButton;
using TabControl = System.Windows.Forms.TabControl;
using TextBox = System.Windows.Forms.TextBox;
using ToolStrip = System.Windows.Forms.ToolStrip;

namespace RSBot.Views.Controls;

public static class ModernTheme
{
    public static readonly Font BodyFont = new("Segoe UI", 9.5F, FontStyle.Regular, GraphicsUnit.Point);
    public static readonly Font BodyBoldFont = new("Segoe UI", 9.5F, FontStyle.Bold, GraphicsUnit.Point);
    public static readonly Font CaptionFont = new("Segoe UI", 8.5F, FontStyle.Regular, GraphicsUnit.Point);
    public static readonly Font SectionFont = new("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point);
    public static readonly Font TitleFont = new("Segoe UI Display", 22F, FontStyle.Bold, GraphicsUnit.Point);
    public static readonly Font HeroFont = new("Segoe UI Display", 25F, FontStyle.Bold, GraphicsUnit.Point);

    public static readonly Color Accent = Color.FromArgb(99, 102, 241);
    public static readonly Color AccentHover = Color.FromArgb(79, 70, 229);
    public static readonly Color Success = Color.FromArgb(34, 197, 94);
    public static readonly Color Warning = Color.FromArgb(245, 158, 11);
    public static readonly Color Danger = Color.FromArgb(239, 68, 68);
    public static readonly Color Info = Color.FromArgb(56, 189, 248);

    public static bool IsDark => Luminance(ColorScheme.BackColor) < 0.45;

    public static Color Background => ColorScheme.BackColor;
    public static Color Surface => IsDark ? Color.FromArgb(22, 31, 50) : Color.White;
    public static Color SurfaceAlt => IsDark ? Color.FromArgb(29, 41, 64) : Color.FromArgb(248, 250, 252);
    public static Color SurfaceHover => IsDark ? Color.FromArgb(37, 51, 77) : Color.FromArgb(241, 245, 249);
    public static Color Border => IsDark ? Color.FromArgb(43, 55, 82) : Color.FromArgb(226, 232, 240);
    public static Color Text => IsDark ? Color.FromArgb(241, 245, 249) : Color.FromArgb(15, 23, 42);
    public static Color Muted => IsDark ? Color.FromArgb(148, 163, 184) : Color.FromArgb(100, 116, 139);
    public static Color Subtle => IsDark ? Color.FromArgb(100, 116, 139) : Color.FromArgb(148, 163, 184);

    public static void Apply(Control root)
    {
        if (root == null)
            return;

        ApplyControl(root);

        foreach (Control child in root.Controls)
            Apply(child);
    }

    private static void ApplyControl(Control control)
    {
        if (control is Form form)
            form.Font = BodyFont;

        switch (control)
        {
            case SDUI.Controls.Button button:
                button.Font = IsSymbolFont(button.Font) ? button.Font : BodyBoldFont;
                button.ForeColor = Text;
                button.Radius = 8;
                button.ShadowDepth = 0;
                button.UseVisualStyleBackColor = false;
                if (button.Color == Color.Transparent)
                    button.Color = SurfaceHover;
                break;
            case SDUI.Controls.TextBox sduiTextBox:
                sduiTextBox.Font = BodyFont;
                sduiTextBox.ForeColor = Text;
                sduiTextBox.BackColor = SurfaceAlt;
                sduiTextBox.Radius = 6;
                break;
            case SDUI.Controls.ComboBox sduiComboBox:
                sduiComboBox.Font = BodyFont;
                sduiComboBox.ForeColor = Text;
                sduiComboBox.BackColor = SurfaceAlt;
                sduiComboBox.Radius = 6;
                sduiComboBox.ShadowDepth = 0;
                break;
            case SDUI.Controls.NumUpDown sduiNumber:
                sduiNumber.Font = BodyFont;
                sduiNumber.ForeColor = Text;
                sduiNumber.BackColor = SurfaceAlt;
                break;
            case TextBoxBase textBox:
                textBox.Font = BodyFont;
                textBox.ForeColor = Text;
                textBox.BackColor = SurfaceAlt;
                if (textBox is TextBox box)
                    box.BorderStyle = BorderStyle.FixedSingle;
                break;
            case ComboBox comboBox:
                comboBox.Font = BodyFont;
                comboBox.ForeColor = Text;
                comboBox.BackColor = SurfaceAlt;
                break;
            case ButtonBase buttonBase when buttonBase is not SDUI.Controls.Button:
                if (!IsSymbolFont(buttonBase.Font))
                    buttonBase.Font = BodyBoldFont;
                buttonBase.ForeColor = Text;
                buttonBase.BackColor = SurfaceHover;
                if (buttonBase is Button standardButton)
                {
                    standardButton.FlatStyle = FlatStyle.Flat;
                    standardButton.UseVisualStyleBackColor = false;
                }
                break;
            case LinkLabel linkLabel:
                linkLabel.Font = BodyFont;
                linkLabel.LinkColor = Accent;
                linkLabel.VisitedLinkColor = AccentHover;
                break;
            case Label label:
                label.ForeColor = Text;
                if (!IsSymbolFont(label.Font))
                    label.Font = label.Font.Bold ? BodyBoldFont : BodyFont;
                break;
            case CheckBox checkBox:
                checkBox.Font = BodyFont;
                checkBox.ForeColor = Text;
                break;
            case RadioButton radioButton:
                radioButton.Font = BodyFont;
                radioButton.ForeColor = Text;
                break;
            case GroupBox groupBox:
                groupBox.Font = BodyBoldFont;
                groupBox.ForeColor = Text;
                groupBox.BackColor = Surface;
                break;
            case ListBox listBox:
                listBox.Font = BodyFont;
                listBox.ForeColor = Text;
                listBox.BackColor = SurfaceAlt;
                break;
            case ListView listView:
                listView.Font = BodyFont;
                listView.ForeColor = Text;
                listView.BackColor = SurfaceAlt;
                break;
            case DataGridView grid:
                grid.Font = BodyFont;
                grid.ForeColor = Text;
                grid.BackgroundColor = SurfaceAlt;
                grid.DefaultCellStyle.BackColor = SurfaceAlt;
                grid.DefaultCellStyle.ForeColor = Text;
                grid.ColumnHeadersDefaultCellStyle.BackColor = Surface;
                grid.ColumnHeadersDefaultCellStyle.ForeColor = Muted;
                break;
            case TreeView tree:
                tree.Font = BodyFont;
                tree.ForeColor = Text;
                tree.BackColor = SurfaceAlt;
                break;
            case ToolStrip toolStrip:
                toolStrip.Font = BodyFont;
                toolStrip.BackColor = Surface;
                toolStrip.ForeColor = Text;
                if (toolStrip is MenuStrip menuStrip)
                    menuStrip.BackColor = Surface;
                break;
            case TabControl tabControl:
                tabControl.Font = BodyFont;
                tabControl.ForeColor = Text;
                break;
        }

        if (control.ContextMenuStrip is { } contextMenu)
            Apply(contextMenu);
    }

    public static Color ForStatus(string state, bool botRunning)
    {
        if (botRunning)
            return Success;

        return state switch
        {
            ProfileRuntimeStates.Running => Success,
            ProfileRuntimeStates.InGame => Success,
            ProfileRuntimeStates.Starting or ProfileRuntimeStates.Connecting or ProfileRuntimeStates.Stopping =>
                Warning,
            ProfileRuntimeStates.Error => Danger,
            ProfileRuntimeStates.Disconnected => Warning,
            ProfileRuntimeStates.Ready => Info,
            _ => Subtle,
        };
    }

    private static bool IsSymbolFont(Font font)
    {
        if (font == null)
            return false;

        var name = font.Name ?? string.Empty;
        return name.Contains("Webdings", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Marlett", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Wingdings", StringComparison.OrdinalIgnoreCase);
    }

    private static double Luminance(Color color)
    {
        return (0.2126 * color.R + 0.7152 * color.G + 0.0722 * color.B) / 255D;
    }
}
