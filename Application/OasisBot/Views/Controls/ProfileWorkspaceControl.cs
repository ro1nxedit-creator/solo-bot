using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using RSBot.Core;
using RSBot.Core.Components;
using RSBot.Core.Event;
using RSBot.Profiles;
using SDUI.Controls;
using ContextMenuStrip = System.Windows.Forms.ContextMenuStrip;

namespace RSBot.Views.Controls;

public sealed class ProfileWorkspaceControl : UserControl
{
    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    private readonly ProfileSupervisor _supervisor = new();
    private readonly ProfileTabStrip _tabs;
    private readonly ProfileOverviewControl _overview;
    private readonly System.Windows.Forms.Timer _refreshTimer;
    private readonly Dictionary<string, Process> _editors = new(StringComparer.OrdinalIgnoreCase);
    private string _selectedProfile;

    public ProfileWorkspaceControl()
    {
        BackColor = ModernTheme.Background;
        Dock = DockStyle.Fill;
        Font = ModernTheme.BodyFont;

        _overview = new ProfileOverviewControl { Dock = DockStyle.Fill };
        _tabs = new ProfileTabStrip { Dock = DockStyle.Top };
        Controls.Add(_overview);
        Controls.Add(_tabs);
        _tabs.BringToFront();

        _tabs.ProfileSelected += (_, args) => SelectProfile(args.Profile);
        _tabs.AddRequested += (_, _) => CreateProfile();
        _tabs.ContextRequested += Tabs_ContextRequested;
        _tabs.RenameRequested += (_, args) => RenameProfile(args.Profile);

        _overview.StartStopRequested += (_, args) => _ = StartStopAsync(args.Profile);
        _overview.DisconnectRequested += (_, args) => _ = StopSessionAsync(args.Profile);
        _overview.OpenConfigurationRequested += (_, args) => OpenConfiguration(args.Profile);
        _overview.RenameRequested += (_, args) => RenameProfile(args.Profile);
        _overview.DuplicateRequested += (_, args) => DuplicateProfile(args.Profile);
        _overview.DeleteRequested += (_, args) => DeleteProfile(args.Profile);

        _refreshTimer = new System.Windows.Forms.Timer { Interval = 750 };
        _refreshTimer.Tick += (_, _) => RefreshStatuses();
        ProfileManager.ProfilesChanged += ProfileManager_ProfilesChanged;

        Disposed += ProfileWorkspaceControl_Disposed;
        RefreshProfiles();
        _refreshTimer.Start();
    }

    public event EventHandler<ProfileRuntimeStatus> SelectedStatusChanged;

    public string SelectedProfile => _selectedProfile;

    public void RefreshProfiles()
    {
        if (IsDisposed || Disposing)
            return;

        var profiles = ProfileManager.Profiles;
        if (profiles.Length == 0)
            return;

        var selected =
            ProfileManager.GetCanonicalProfileName(_selectedProfile)
            ?? ProfileManager.GetCanonicalProfileName(ProfileManager.SelectedProfile)
            ?? profiles[0];

        var items = profiles
            .Select(profile => new ProfileTabItem(profile) { Status = _supervisor.GetStatus(profile) })
            .ToArray();

        _tabs.SetItems(items, selected);
        SelectProfile(selected, false);
    }

    public void RefreshTheme()
    {
        BackColor = ModernTheme.Background;
        _tabs.BackColor = ModernTheme.Surface;
        _tabs.Invalidate(true);
        _overview.RefreshTheme();
    }

    public async Task StopAllAsync()
    {
        _refreshTimer.Stop();
        await _supervisor.StopAllAsync().ConfigureAwait(false);
    }

    private void SelectProfile(string profile, bool reloadConfiguration = true)
    {
        if (string.IsNullOrWhiteSpace(profile))
            return;

        if (!string.Equals(_selectedProfile, profile, StringComparison.OrdinalIgnoreCase) || reloadConfiguration)
        {
            _selectedProfile = profile;
            if (ProfileManager.SetSelectedProfile(profile) && reloadConfiguration)
            {
                GlobalConfig.Load();
                EventManager.FireEvent("OnProfileChanged");
            }
        }

        _tabs.SelectedProfile = profile;
        var config = LoadConfiguration(profile);
        var status = _supervisor.GetStatus(profile);
        _overview.SetProfile(profile, config, status);
        SelectedStatusChanged?.Invoke(this, status);
    }

    private void RefreshStatuses()
    {
        if (IsDisposed || Disposing || _tabs.Items.Count == 0)
            return;

        foreach (var item in _tabs.Items)
            _tabs.UpdateStatus(item.Name, _supervisor.GetStatus(item.Name));

        if (!string.IsNullOrWhiteSpace(_selectedProfile))
        {
            var status = _supervisor.GetStatus(_selectedProfile);
            _overview.SetStatus(status);
            SelectedStatusChanged?.Invoke(this, status);
        }
    }

    private void CreateProfile()
    {
        var name = PromptName("New profile", "Profile name", "Profile name:", GetUniqueName("New profile"));
        if (string.IsNullOrWhiteSpace(name))
            return;

        if (ProfileManager.ProfileExists(name))
        {
            MessageBox.Show(
                this,
                "A profile with that name already exists.",
                "Create profile",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning
            );
            return;
        }

        if (!ProfileManager.Add(name, false))
        {
            MessageBox.Show(
                this,
                "The profile could not be created. Choose a unique name without invalid file-name characters.",
                "Create profile",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning
            );
            return;
        }

        RefreshProfiles();
        SelectProfile(name);
    }

    private void RenameProfile(string profile)
    {
        if (_supervisor.IsWorkerActive(profile))
        {
            MessageBox.Show(
                this,
                "Stop this profile's session before renaming it.",
                "Profile is running",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information
            );
            return;
        }

        var name = PromptName("Rename profile", "Rename profile", "Profile name:", profile);
        if (string.IsNullOrWhiteSpace(name) || string.Equals(name, profile, StringComparison.Ordinal))
            return;

        if (!ProfileManager.Rename(profile, name))
        {
            MessageBox.Show(
                this,
                "The profile could not be renamed. The name may already be in use.",
                "Rename profile",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning
            );
            return;
        }

        _selectedProfile = name;
        RefreshProfiles();
    }

    private void DuplicateProfile(string profile)
    {
        var name = PromptName(
            "Duplicate profile",
            "Duplicate profile",
            "New profile name:",
            GetUniqueName(profile + " copy")
        );
        if (string.IsNullOrWhiteSpace(name))
            return;

        if (!ProfileManager.Duplicate(profile, name, selectDuplicate: true))
        {
            MessageBox.Show(
                this,
                "The profile could not be duplicated. Choose a unique name without invalid file-name characters.",
                "Duplicate profile",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning
            );
            return;
        }

        RefreshProfiles();
        SelectProfile(name);
    }

    private void DeleteProfile(string profile)
    {
        if (string.Equals(profile, "Default", StringComparison.OrdinalIgnoreCase))
            return;

        if (_supervisor.IsWorkerActive(profile))
        {
            MessageBox.Show(
                this,
                "Stop this profile's session before deleting it.",
                "Profile is running",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information
            );
            return;
        }

        var result = MessageBox.Show(
            this,
            $"Delete profile '{profile}'?\r\n\r\nIts tab will be removed and its files will be moved to User\\.deleted so they can be recovered manually.",
            "Delete profile",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning
        );
        if (result != DialogResult.Yes)
            return;

        if (!ProfileManager.Delete(profile))
        {
            MessageBox.Show(
                this,
                "The profile could not be deleted.",
                "Delete profile",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning
            );
            return;
        }

        _selectedProfile = null;
        RefreshProfiles();
    }

    private async Task StartStopAsync(string profile)
    {
        var status = _supervisor.GetStatus(profile);
        if (status.IsBusy)
            return;

        var config = LoadConfiguration(profile);
        var mode = _overview.LaunchMode;
        _overview.SetBusy(true);

        try
        {
            if (!status.IsWorkerReady)
            {
                ValidateSessionConfiguration(config, mode, profile);
                await _supervisor.ConnectAsync(profile, mode).ConfigureAwait(true);
            }
            else if (!status.InGame)
            {
                ValidateSessionConfiguration(config, mode, profile);
                await _supervisor.ConnectAsync(profile, mode).ConfigureAwait(true);
            }
            else if (!status.BotRunning)
            {
                await _supervisor.SendCommandAsync(profile, "start").ConfigureAwait(true);
            }
            else
            {
                await _supervisor.SendCommandAsync(profile, "stop").ConfigureAwait(true);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Profile session", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            _overview.SetBusy(false);
            RefreshStatuses();
        }
    }

    private async Task StopSessionAsync(string profile)
    {
        if (!_supervisor.IsWorkerActive(profile))
            return;

        _overview.SetBusy(true);
        try
        {
            var status = _supervisor.GetStatus(profile);
            if (status.BotRunning)
                await _supervisor.SendCommandAsync(profile, "stop").ConfigureAwait(true);

            await _supervisor.StopWorkerAsync(profile).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Stop session", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            _overview.SetBusy(false);
            RefreshStatuses();
        }
    }

    private void OpenConfiguration(string profile)
    {
        if (_editors.TryGetValue(profile, out var existing) && !existing.HasExited)
        {
            SetForegroundWindow(existing.MainWindowHandle);
            return;
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = Application.ExecutablePath,
            WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory,
            UseShellExecute = true,
            Arguments = $"--profile \"{profile}\" --single-profile",
        };

        try
        {
            var editor = Process.Start(startInfo);
            if (editor != null)
                _editors[profile] = editor;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Open configuration", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void Tabs_ContextRequested(object sender, ProfileTabContextEventArgs e)
    {
        var menu = new ContextMenuStrip
        {
            BackColor = ModernTheme.Surface,
            ForeColor = ModernTheme.Text,
            Font = ModernTheme.BodyFont,
        };
        var rename = new ToolStripMenuItem("Rename")
        {
            Enabled = !string.Equals(e.Profile, "Default", StringComparison.OrdinalIgnoreCase),
        };
        var duplicate = new ToolStripMenuItem("Duplicate");
        var delete = new ToolStripMenuItem("Delete")
        {
            Enabled = !string.Equals(e.Profile, "Default", StringComparison.OrdinalIgnoreCase),
        };
        rename.Click += (_, _) => RenameProfile(e.Profile);
        duplicate.Click += (_, _) => DuplicateProfile(e.Profile);
        delete.Click += (_, _) => DeleteProfile(e.Profile);
        menu.Items.Add(rename);
        menu.Items.Add(duplicate);
        menu.Items.Add(delete);
        menu.Show(_tabs, e.Location);
    }

    private void ProfileManager_ProfilesChanged(object sender, EventArgs e)
    {
        if (IsDisposed || Disposing)
            return;

        if (InvokeRequired)
            BeginInvoke(new Action(RefreshProfiles));
        else
            RefreshProfiles();
    }

    private void ProfileWorkspaceControl_Disposed(object sender, EventArgs e)
    {
        _refreshTimer.Stop();
        _refreshTimer.Dispose();
        ProfileManager.ProfilesChanged -= ProfileManager_ProfilesChanged;

        foreach (var editor in _editors.Values)
        {
            if (!editor.HasExited)
                editor.Dispose();
        }
        _editors.Clear();
        _supervisor.Dispose();
    }

    private static GlobalConfig.GlobalConfigProfile LoadConfiguration(string profile)
    {
        var config = new Config<GlobalConfig.GlobalConfigProfile>(ProfileManager.GetProfileFile(profile));
        config.Load();
        return config.Data;
    }

    private static void ValidateSessionConfiguration(
        GlobalConfig.GlobalConfigProfile config,
        string mode,
        string profile
    )
    {
        if (
            string.IsNullOrWhiteSpace(config.SilkroadDirectory)
            || !File.Exists(Path.Combine(config.SilkroadDirectory, "media.pk2"))
        )
        {
            throw new InvalidOperationException(
                "Configure a valid Silkroad client in Open full configuration before starting this profile."
            );
        }

        if (string.Equals(mode, "client", StringComparison.OrdinalIgnoreCase))
            return;

        if (!config.Bot.EnableAutomatedLogin || string.IsNullOrWhiteSpace(config.Bot.AutoLoginAccountUsername))
        {
            throw new InvalidOperationException(
                "Clientless sessions need automated login and a saved account. Configure them in the General tab."
            );
        }

        var accountFile = Path.Combine(ProfileManager.GetProfileDirectory(profile), "autologin.data");
        if (!File.Exists(accountFile))
            throw new InvalidOperationException(
                "No saved account was found for this profile. Add one in the General tab."
            );
    }

    private static string PromptName(string title, string caption, string message, string defaultValue)
    {
        using var dialog = new InputDialog(title, caption, message, defaultValue: defaultValue);
        dialog.StartPosition = FormStartPosition.CenterParent;
        dialog.ShowInTaskbar = false;
        return dialog.ShowDialog() == DialogResult.OK ? dialog.Value?.ToString().Trim() : null;
    }

    private static string GetUniqueName(string baseName)
    {
        var name = baseName;
        var index = 2;
        while (ProfileManager.ProfileExists(name))
            name = baseName + " " + index++;
        return name;
    }
}
