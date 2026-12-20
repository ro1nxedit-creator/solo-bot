using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using RSBot.Core;
using RSBot.Profiles;
using SDUI.Controls;
using Button = System.Windows.Forms.Button;
using ComboBox = System.Windows.Forms.ComboBox;
using Control = System.Windows.Forms.Control;
using Label = System.Windows.Forms.Label;
using ListBox = System.Windows.Forms.ListBox;
using Panel = System.Windows.Forms.Panel;
using UserControl = System.Windows.Forms.UserControl;

namespace RSBot.Views.Controls;

public sealed class ProfileOverviewControl : UserControl
{
    private readonly Label _title;
    private readonly Label _subtitle;
    private readonly Label _message;
    private readonly StatusBadge _statusBadge;
    private readonly Label _characterValue;
    private readonly Label _accountValue;
    private readonly Label _serverValue;
    private readonly Label _botbaseValue;
    private readonly Label _regionValue;
    private readonly Label _gatewayValue;
    private readonly Label _autoLoginValue;
    private readonly Label _configValue;
    private readonly Label _configNote;
    private readonly ComboBox _mode;
    private readonly Button _startStop;
    private readonly Button _disconnect;
    private readonly Button _openConfiguration;
    private readonly Button _rename;
    private readonly Button _duplicate;
    private readonly Button _delete;
    private readonly ListBox _activity;
    private readonly Panel _hero;
    private readonly Panel _sessionCard;
    private readonly Panel _profileCard;
    private readonly Panel _activityCard;
    private readonly Panel _guideCard;
    private readonly TableLayoutPanel _root;
    private GlobalConfig.GlobalConfigProfile _config;
    private ProfileRuntimeStatus _status;
    private string _profile;
    private string _activitySignature;
    private bool _busy;

    public ProfileOverviewControl()
    {
        BackColor = ModernTheme.Background;
        Font = ModernTheme.BodyFont;
        ForeColor = ModernTheme.Text;
        Dock = DockStyle.Fill;
        AutoScroll = true;

        _root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 3,
            BackColor = ModernTheme.Background,
            Padding = new Padding(14),
        };
        _root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
        _root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
        _root.RowStyles.Add(new RowStyle(SizeType.Percent, 19));
        _root.RowStyles.Add(new RowStyle(SizeType.Percent, 45));
        _root.RowStyles.Add(new RowStyle(SizeType.Percent, 36));
        Controls.Add(_root);

        _hero = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = ModernTheme.Surface,
            Margin = new Padding(8),
            Padding = new Padding(24),
        };
        _root.Controls.Add(_hero, 0, 0);
        _root.SetColumnSpan(_hero, 2);

        var accentBar = new Panel
        {
            Dock = DockStyle.Left,
            Width = 5,
            BackColor = ModernTheme.Accent,
            Margin = Padding.Empty,
        };
        _hero.Controls.Add(accentBar);

        _title = new Label
        {
            AutoEllipsis = true,
            BackColor = Color.Transparent,
            Font = ModernTheme.HeroFont,
            ForeColor = ModernTheme.Text,
            Location = new Point(26, 16),
            Size = new Size(520, 42),
            Text = "Profile",
        };
        _hero.Controls.Add(_title);

        _statusBadge = new StatusBadge
        {
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(600, 20),
            Size = new Size(132, 30),
            Text = "OFFLINE",
            BadgeColor = ModernTheme.Subtle,
        };
        _hero.Controls.Add(_statusBadge);

        _subtitle = new Label
        {
            AutoEllipsis = true,
            BackColor = Color.Transparent,
            Font = ModernTheme.BodyBoldFont,
            ForeColor = ModernTheme.Muted,
            Location = new Point(26, 61),
            Size = new Size(700, 22),
            Text = "Independent account workspace",
        };
        _hero.Controls.Add(_subtitle);

        _message = new Label
        {
            AutoEllipsis = true,
            BackColor = Color.Transparent,
            Font = ModernTheme.BodyFont,
            ForeColor = ModernTheme.Muted,
            Location = new Point(26, 85),
            Size = new Size(820, 22),
            Text = "Choose Start session to launch this profile.",
        };
        _hero.Controls.Add(_message);
        _hero.Resize += (_, _) =>
        {
            var availableWidth = Math.Max(220, _hero.ClientSize.Width - 190);
            _title.Width = availableWidth;
            _subtitle.Width = availableWidth;
            _message.Width = Math.Max(220, _hero.ClientSize.Width - 70);
        };

        _sessionCard = CreateCard("SESSION", out var sessionContent);
        _root.Controls.Add(_sessionCard, 0, 1);
        var sessionDetails = CreateDetails(out var sessionRows);
        sessionContent.Controls.Add(sessionDetails);
        _characterValue = AddDetail(sessionRows, "Character", "—");
        _accountValue = AddDetail(sessionRows, "Account", "—");
        _serverValue = AddDetail(sessionRows, "Server", "—");
        _botbaseValue = AddDetail(sessionRows, "Botbase", "—");

        var modeRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 10, 0, 0),
        };
        modeRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 132));
        modeRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var modeLabel = CreateKeyLabel("Launch mode");
        _mode = new ComboBox
        {
            Dock = DockStyle.Fill,
            DropDownStyle = ComboBoxStyle.DropDownList,
            Font = ModernTheme.BodyFont,
            BackColor = ModernTheme.SurfaceAlt,
            ForeColor = ModernTheme.Text,
            FlatStyle = FlatStyle.Flat,
        };
        _mode.Items.AddRange(new object[] { "Clientless", "Client" });
        _mode.SelectedIndex = 0;
        modeRow.Controls.Add(modeLabel, 0, 0);
        modeRow.Controls.Add(_mode, 1, 0);
        sessionContent.Controls.Add(modeRow);

        var sessionButtons = new TableLayoutPanel
        {
            Dock = DockStyle.Bottom,
            ColumnCount = 3,
            RowCount = 1,
            Height = 48,
            Margin = new Padding(0, 12, 0, 0),
        };
        sessionButtons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        sessionButtons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));
        sessionButtons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20));
        _startStop = CreateButton("Start session", true);
        _startStop.Click += (_, _) => StartStopRequested?.Invoke(this, new ProfileTabEventArgs(_profile));
        _disconnect = CreateButton("Disconnect", false);
        _disconnect.Click += (_, _) => DisconnectRequested?.Invoke(this, new ProfileTabEventArgs(_profile));
        sessionButtons.Controls.Add(_startStop, 0, 0);
        sessionButtons.Controls.Add(_disconnect, 1, 0);
        sessionContent.Controls.Add(sessionButtons);

        _profileCard = CreateCard("PROFILE", out var profileContent);
        _root.Controls.Add(_profileCard, 1, 1);
        var profileDetails = CreateDetails(out var profileRows);
        profileContent.Controls.Add(profileDetails);
        _regionValue = AddDetail(profileRows, "Region", "—");
        _gatewayValue = AddDetail(profileRows, "Division / gateway", "—");
        _autoLoginValue = AddDetail(profileRows, "Automated login", "—");
        _configValue = AddDetail(profileRows, "Saved configuration", "—");

        _configNote = new Label
        {
            Dock = DockStyle.Top,
            Font = ModernTheme.CaptionFont,
            ForeColor = ModernTheme.Muted,
            Height = 34,
            Margin = new Padding(0, 8, 0, 0),
            Text = "Configuration changes made in the full editor apply the next time this profile starts.",
        };
        profileContent.Controls.Add(_configNote);

        _openConfiguration = CreateButton("Open full configuration", true);
        _openConfiguration.Dock = DockStyle.Top;
        _openConfiguration.Height = 38;
        _openConfiguration.Margin = new Padding(0, 8, 0, 0);
        _openConfiguration.Click += (_, _) =>
            OpenConfigurationRequested?.Invoke(this, new ProfileTabEventArgs(_profile));
        profileContent.Controls.Add(_openConfiguration);

        var profileButtons = new TableLayoutPanel
        {
            Dock = DockStyle.Bottom,
            ColumnCount = 3,
            RowCount = 1,
            Height = 38,
            Margin = new Padding(0, 8, 0, 0),
        };
        profileButtons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 34));
        profileButtons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33));
        profileButtons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33));
        _rename = CreateButton("Rename", false);
        _duplicate = CreateButton("Duplicate", false);
        _delete = CreateButton("Delete", false);
        _rename.Click += (_, _) => RenameRequested?.Invoke(this, new ProfileTabEventArgs(_profile));
        _duplicate.Click += (_, _) => DuplicateRequested?.Invoke(this, new ProfileTabEventArgs(_profile));
        _delete.Click += (_, _) => DeleteRequested?.Invoke(this, new ProfileTabEventArgs(_profile));
        profileButtons.Controls.Add(_rename, 0, 0);
        profileButtons.Controls.Add(_duplicate, 1, 0);
        profileButtons.Controls.Add(_delete, 2, 0);
        profileContent.Controls.Add(profileButtons);

        _activityCard = CreateCard("RECENT ACTIVITY", out var activityContent);
        _root.Controls.Add(_activityCard, 0, 2);
        _activity = new ListBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None,
            BackColor = ModernTheme.SurfaceAlt,
            ForeColor = ModernTheme.Text,
            Font = ModernTheme.BodyFont,
            IntegralHeight = false,
            DrawMode = DrawMode.OwnerDrawFixed,
            ItemHeight = 38,
        };
        _activity.DrawItem += Activity_DrawItem;
        activityContent.Controls.Add(_activity);

        _guideCard = CreateCard("QUICK START", out var guideContent);
        _root.Controls.Add(_guideCard, 1, 2);
        var guide = new Label
        {
            Dock = DockStyle.Fill,
            Font = ModernTheme.BodyFont,
            ForeColor = ModernTheme.Muted,
            Text =
                "1. Open full configuration to set the client, account, and botbase.\r\n\r\n"
                + "2. Choose Clientless for a background session, or Client to show the game client.\r\n\r\n"
                + "3. Start the session, then start the bot once the character is in game.\r\n\r\n"
                + "Each profile runs in its own worker, so switching tabs never interrupts another account.",
        };
        guideContent.Controls.Add(guide);

        RefreshTheme();
    }

    public event EventHandler<ProfileTabEventArgs> StartStopRequested;
    public event EventHandler<ProfileTabEventArgs> DisconnectRequested;
    public event EventHandler<ProfileTabEventArgs> OpenConfigurationRequested;
    public event EventHandler<ProfileTabEventArgs> RenameRequested;
    public event EventHandler<ProfileTabEventArgs> DuplicateRequested;
    public event EventHandler<ProfileTabEventArgs> DeleteRequested;

    public string SelectedProfile => _profile;

    public string LaunchMode => _mode.SelectedItem?.ToString() ?? "Clientless";

    public void SetProfile(string profile, GlobalConfig.GlobalConfigProfile config, ProfileRuntimeStatus status)
    {
        _profile = profile;
        _config = config;
        _title.Text = profile;
        _title.Width = Math.Max(220, _hero.ClientSize.Width - 190);

        _regionValue.Text = config?.Bot?.ClientType.ToString() ?? "—";
        _gatewayValue.Text =
            config == null ? "—" : $"{(config.DivisionIndex + 1).ToString()} / {(config.GatewayIndex + 1).ToString()}";
        _autoLoginValue.Text = config?.Bot?.EnableAutomatedLogin == true ? "Enabled" : "Disabled";
        _configValue.Text = string.IsNullOrWhiteSpace(config?.SilkroadDirectory)
            ? "Not configured"
            : System.IO.Path.GetFileName(config.SilkroadDirectory.TrimEnd('\\', '/')) + " client";

        SetStatus(status);
    }

    public void SetStatus(ProfileRuntimeStatus status)
    {
        _status = status ?? ProfileRuntimeStatus.Offline(_profile ?? string.Empty);
        var stateColor = ModernTheme.ForStatus(_status.State, _status.BotRunning);
        _statusBadge.Text = _status.DisplayState.ToUpperInvariant();
        _statusBadge.BadgeColor = stateColor;

        if (_status.InGame && !string.IsNullOrWhiteSpace(_status.Character))
            _subtitle.Text = $"{_status.Character}  •  {_status.Mode}";
        else if (_status.IsWorkerReady)
            _subtitle.Text = "Worker ready  •  independent account workspace";
        else
            _subtitle.Text = "Independent account workspace";

        _message.Text = string.IsNullOrWhiteSpace(_status.Message) ? "No status message" : _status.Message;
        _characterValue.Text = string.IsNullOrWhiteSpace(_status.Character) ? "—" : _status.Character;
        _accountValue.Text = string.IsNullOrWhiteSpace(_status.Account)
            ? (_config?.Bot?.AutoLoginAccountUsername ?? "—")
            : _status.Account;
        if (string.IsNullOrWhiteSpace(_accountValue.Text))
            _accountValue.Text = "—";
        _serverValue.Text = string.IsNullOrWhiteSpace(_status.Server) ? "—" : _status.Server;
        _botbaseValue.Text = string.IsNullOrWhiteSpace(_status.Botbase)
            ? (_config?.Bot?.BotbaseName ?? "—")
            : _status.Botbase;

        _startStop.Enabled = !_busy && !_status.IsBusy;
        _disconnect.Enabled = !_busy && _status.IsOnline;
        _mode.Enabled = !_busy && !_status.IsOnline;
        _openConfiguration.Enabled = !_busy;
        _rename.Enabled = !_busy && !_status.IsOnline && !IsDefaultProfile;
        _duplicate.Enabled = !_busy;
        _delete.Enabled = !_busy && !_status.IsOnline && !IsDefaultProfile;

        if (_busy || _status.IsBusy)
        {
            _startStop.Text = "Please wait…";
            _startStop.BackColor = ModernTheme.Warning;
        }
        else if (!_status.IsWorkerReady)
        {
            _startStop.Text = "Start session";
            _startStop.BackColor = ModernTheme.Accent;
        }
        else if (!_status.InGame)
        {
            _startStop.Text = "Connect";
            _startStop.BackColor = ModernTheme.Accent;
        }
        else if (!_status.BotRunning)
        {
            _startStop.Text = "Start bot";
            _startStop.BackColor = ModernTheme.Accent;
        }
        else
        {
            _startStop.Text = "Stop bot";
            _startStop.BackColor = ModernTheme.Danger;
        }

        UpdateActivity(_status.Activity);
    }

    public void SetBusy(bool busy)
    {
        _busy = busy;
        UseWaitCursor = busy;
        SetStatus(_status);
    }

    public void RefreshTheme()
    {
        BackColor = ModernTheme.Background;
        _root.BackColor = ModernTheme.Background;
        _hero.BackColor = ModernTheme.Surface;
        _sessionCard.BackColor = ModernTheme.Surface;
        _profileCard.BackColor = ModernTheme.Surface;
        _activityCard.BackColor = ModernTheme.Surface;
        _guideCard.BackColor = ModernTheme.Surface;

        _title.ForeColor = ModernTheme.Text;
        _subtitle.ForeColor = ModernTheme.Muted;
        _message.ForeColor = ModernTheme.Muted;
        _activity.BackColor = ModernTheme.SurfaceAlt;
        _activity.ForeColor = ModernTheme.Text;
        _mode.BackColor = ModernTheme.SurfaceAlt;
        _mode.ForeColor = ModernTheme.Text;

        foreach (
            var label in new[]
            {
                _characterValue,
                _accountValue,
                _serverValue,
                _botbaseValue,
                _regionValue,
                _gatewayValue,
                _autoLoginValue,
                _configValue,
            }
        )
            label.ForeColor = ModernTheme.Text;

        _configNote.ForeColor = ModernTheme.Muted;
        SetStatus(_status);
        Invalidate(true);
    }

    private bool IsDefaultProfile => string.Equals(_profile, "Default", StringComparison.OrdinalIgnoreCase);

    private void UpdateActivity(System.Collections.Generic.List<ProfileActivityEntry> entries)
    {
        entries ??= new System.Collections.Generic.List<ProfileActivityEntry>();
        var signature = entries.Count + "|" + (entries.Count > 0 ? entries[0].TimestampUtc.Ticks.ToString() : "0");
        if (string.Equals(_activitySignature, signature, StringComparison.Ordinal))
            return;

        _activitySignature = signature;
        _activity.BeginUpdate();
        _activity.Items.Clear();

        if (entries.Count == 0)
        {
            _activity.Items.Add("No activity yet. Start a session to see live updates.");
        }
        else
        {
            foreach (var entry in entries)
                _activity.Items.Add(entry);
        }

        _activity.EndUpdate();
    }

    private void Activity_DrawItem(object sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _activity.Items.Count)
            return;

        e.Graphics.FillRectangle(new SolidBrush(ModernTheme.SurfaceAlt), e.Bounds);
        var entry = _activity.Items[e.Index] as ProfileActivityEntry;
        var text =
            entry == null
                ? _activity.Items[e.Index].ToString()
                : $"{entry.TimestampUtc.ToLocalTime():HH:mm:ss}  {entry.Message}";
        var color =
            entry == null ? ModernTheme.Muted
            : entry.Level.Contains("Error", StringComparison.OrdinalIgnoreCase) ? ModernTheme.Danger
            : entry.Level.Contains("Warning", StringComparison.OrdinalIgnoreCase) ? ModernTheme.Warning
            : ModernTheme.Text;

        TextRenderer.DrawText(
            e.Graphics,
            text,
            ModernTheme.CaptionFont,
            new Rectangle(e.Bounds.Left + 10, e.Bounds.Top + 4, e.Bounds.Width - 20, e.Bounds.Height - 8),
            color,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis
        );
        e.DrawFocusRectangle();
    }

    private static Panel CreateCard(string title, out TableLayoutPanel content)
    {
        var card = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = ModernTheme.Surface,
            ForeColor = ModernTheme.Text,
            Margin = new Padding(8),
            Padding = new Padding(18),
        };

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Color.Transparent,
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var heading = new Label
        {
            Dock = DockStyle.Fill,
            Font = ModernTheme.SectionFont,
            ForeColor = ModernTheme.Muted,
            Text = title,
        };
        content = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = Padding.Empty,
        };
        layout.Controls.Add(heading, 0, 0);
        layout.Controls.Add(content, 0, 1);
        card.Controls.Add(layout);
        return card;
    }

    private static TableLayoutPanel CreateDetails(out TableLayoutPanel rows)
    {
        rows = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 0,
            Margin = Padding.Empty,
        };
        rows.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 132));
        rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        return rows;
    }

    private static Label AddDetail(TableLayoutPanel rows, string key, string value)
    {
        var rowIndex = rows.RowCount++;
        rows.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var keyLabel = CreateKeyLabel(key);
        var valueLabel = new Label
        {
            Dock = DockStyle.Fill,
            AutoEllipsis = true,
            Font = ModernTheme.BodyBoldFont,
            ForeColor = ModernTheme.Text,
            Height = 26,
            Margin = new Padding(8, 3, 0, 3),
            Text = value,
        };
        rows.Controls.Add(keyLabel, 0, rowIndex);
        rows.Controls.Add(valueLabel, 1, rowIndex);
        return valueLabel;
    }

    private static Label CreateKeyLabel(string text)
    {
        return new Label
        {
            Dock = DockStyle.Fill,
            Font = ModernTheme.BodyFont,
            ForeColor = ModernTheme.Muted,
            Height = 26,
            Margin = new Padding(0, 3, 0, 3),
            Text = text,
        };
    }

    private static Button CreateButton(string text, bool primary)
    {
        var button = new Button
        {
            Dock = DockStyle.Fill,
            Text = text,
            Font = ModernTheme.BodyBoldFont,
            ForeColor = primary ? Color.White : ModernTheme.Text,
            BackColor = primary ? ModernTheme.Accent : ModernTheme.SurfaceHover,
            FlatStyle = FlatStyle.Flat,
            UseVisualStyleBackColor = false,
            Margin = new Padding(0, 0, 6, 0),
            Cursor = Cursors.Hand,
        };
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(79, 70, 229) : ModernTheme.Surface;
        button.FlatAppearance.MouseDownBackColor = primary ? Color.FromArgb(67, 56, 202) : ModernTheme.SurfaceAlt;
        return button;
    }

    private sealed class StatusBadge : Control
    {
        public StatusBadge()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint,
                true
            );
            BackColor = Color.Transparent;
            Font = ModernTheme.SectionFont;
            ForeColor = Color.White;
        }

        public new string Text { get; set; } = string.Empty;
        public Color BadgeColor { get; set; } = ModernTheme.Subtle;

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using var path = new GraphicsPath();
            var diameter = Height;
            path.AddArc(0, 0, diameter, Height, 180, 90);
            path.AddArc(Width - diameter, 0, diameter, Height, 270, 90);
            path.AddArc(Width - diameter, 0, diameter, Height, 0, 90);
            path.AddArc(0, 0, diameter, Height, 90, 90);
            path.CloseFigure();
            using var brush = new SolidBrush(BadgeColor);
            e.Graphics.FillPath(brush, path);
            TextRenderer.DrawText(
                e.Graphics,
                Text,
                Font,
                ClientRectangle,
                ForeColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis
            );
        }
    }
}
