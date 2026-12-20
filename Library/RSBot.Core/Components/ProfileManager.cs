using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.IO;
using System.Linq;

namespace RSBot.Core.Components;

public class ProfileManager
{
    private static readonly object Sync = new();
    private static readonly Config<ProfileConfig> _config;
    private static readonly ObservableCollection<string> _profiles;

    static ProfileManager()
    {
        var catalogPath = GetProfileConfigFileName();
        var hadPersistedCatalog = File.Exists(catalogPath) && new FileInfo(catalogPath).Length > 0;
        var legacyCatalog = ReadLegacyCatalog();

        _config = new Config<ProfileConfig>(catalogPath);
        _config.Load();

        // Older builds created Profiles.json before attempting the Profiles.rs migration. If the
        // JSON catalog only contains the implicit Default profile, merge the legacy catalog so
        // existing users do not silently lose access to their profiles.
        if (legacyCatalog != null && (!hadPersistedCatalog || IsDefaultOnlyCatalog(_config.Data)))
        {
            _config.Data.Profiles = MergeProfiles(legacyCatalog.Profiles, _config.Data.Profiles);
            _config.Data.SelectedProfile = legacyCatalog.SelectedProfile;
            _config.Data.ShowProfileDialog = legacyCatalog.ShowProfileDialog;
        }

        NormalizeCatalog();

        _profiles = new ObservableCollection<string>(_config.Data.Profiles);
        _profiles.CollectionChanged += Profiles_CollectionChanged;

        EnsureProfileStorage();
        SaveCatalog();

        if (legacyCatalog != null)
            ArchiveLegacyCatalog();
    }

    public static event EventHandler ProfilesChanged;

    public static string[] Profiles
    {
        get
        {
            lock (Sync)
                return _profiles.ToArray();
        }
    }

    public static bool IsProfileLoadedByArgs { get; set; }

    public static string SelectedCharacter { get; set; }

    public static string SelectedAccount { get; set; }

    public static string SelectedProfile
    {
        get
        {
            lock (Sync)
                return _config.Data.SelectedProfile ?? "Default";
        }
    }

    public static bool ShowProfileDialog
    {
        get
        {
            lock (Sync)
                return _config.Data.ShowProfileDialog;
        }
        set
        {
            lock (Sync)
            {
                _config.Data.ShowProfileDialog = value;
                SaveCatalog();
            }
        }
    }

    public static bool Any()
    {
        lock (Sync)
            return _profiles.Any();
    }

    private static void Profiles_CollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
    {
        SaveCatalog();
    }

    private static void SaveCatalog()
    {
        _config.Data.Profiles = _profiles?.ToList() ?? _config.Data.Profiles;
        _config.Data.SchemaVersion = ProfileConfig.CurrentSchemaVersion;
        _config.Save();
    }

    public static bool SetSelectedProfile(string profile)
    {
        lock (Sync)
        {
            var canonicalName = GetCanonicalProfileName(profile);
            if (canonicalName == null)
                return false;

            if (!string.Equals(_config.Data.SelectedProfile, canonicalName, StringComparison.Ordinal))
            {
                _config.Data.SelectedProfile = canonicalName;
                SaveCatalog();
            }

            return true;
        }
    }

    public static string GetCanonicalProfileName(string profile)
    {
        if (string.IsNullOrWhiteSpace(profile))
            return null;

        lock (Sync)
            return _profiles.FirstOrDefault(p => p.Equals(profile, StringComparison.OrdinalIgnoreCase));
    }

    public static bool ProfileExists(string profile)
    {
        return GetCanonicalProfileName(profile) != null;
    }

    public static bool Add(string profile, bool useAsBase = false)
    {
        profile = NormalizeProfileName(profile);
        if (!IsValidNewProfileName(profile))
            return false;

        lock (Sync)
        {
            var existing = GetCanonicalProfileName(profile);
            if (existing != null)
            {
                _config.Data.SelectedProfile = existing;
                SaveCatalog();
                return true;
            }

            try
            {
                CreateProfileStorage(profile, useAsBase ? SelectedProfile : null);
                _profiles.Add(profile);
                _config.Data.SelectedProfile = profile;
                SaveCatalog();
            }
            catch (Exception ex)
            {
                Log.Warn($"[ProfileManager] Could not create profile '{profile}': {ex.Message}");
                TryDeletePath(GetProfileFile(profile));
                TryDeletePath(GetProfileFile(profile) + ".bak");
                TryDeletePath(GetProfileDirectory(profile));
                return false;
            }

            ProfilesChanged?.Invoke(null, EventArgs.Empty);
            return true;
        }
    }

    public static bool Duplicate(string sourceProfile, string newProfile, bool selectDuplicate = true)
    {
        sourceProfile = GetCanonicalProfileName(sourceProfile);
        newProfile = NormalizeProfileName(newProfile);

        if (sourceProfile == null || !IsValidNewProfileName(newProfile))
            return false;

        lock (Sync)
        {
            if (GetCanonicalProfileName(newProfile) != null)
                return false;

            try
            {
                CreateProfileStorage(newProfile, sourceProfile);
                _profiles.Add(newProfile);

                if (selectDuplicate)
                    _config.Data.SelectedProfile = newProfile;

                SaveCatalog();
            }
            catch (Exception ex)
            {
                Log.Warn($"[ProfileManager] Could not duplicate profile '{sourceProfile}': {ex.Message}");
                TryDeletePath(GetProfileFile(newProfile));
                TryDeletePath(GetProfileFile(newProfile) + ".bak");
                TryDeletePath(GetProfileDirectory(newProfile));
                return false;
            }

            ProfilesChanged?.Invoke(null, EventArgs.Empty);
            return true;
        }
    }

    public static bool Rename(string profile, string newName)
    {
        profile = GetCanonicalProfileName(profile);
        newName = NormalizeProfileName(newName);

        if (
            profile == null
            || string.Equals(profile, "Default", StringComparison.OrdinalIgnoreCase)
            || !IsValidNewProfileName(newName)
        )
            return false;

        if (string.Equals(profile, newName, StringComparison.Ordinal))
            return true;

        lock (Sync)
        {
            var existing = GetCanonicalProfileName(newName);
            if (existing != null && !string.Equals(existing, profile, StringComparison.OrdinalIgnoreCase))
                return false;

            if (
                !string.Equals(profile, newName, StringComparison.OrdinalIgnoreCase)
                && (
                    File.Exists(GetProfileFile(newName))
                    || File.Exists(GetProfileFile(newName) + ".bak")
                    || Directory.Exists(GetProfileDirectory(newName))
                )
            )
                return false;

            var temporaryName = ".profile-rename-" + Guid.NewGuid().ToString("N");
            var oldFile = GetProfileFile(profile);
            var newFile = GetProfileFile(newName);
            var oldBackup = oldFile + ".bak";
            var newBackup = newFile + ".bak";
            var temporaryFile = GetProfileFile(temporaryName);
            var oldDirectory = GetProfileDirectory(profile);
            var newDirectory = GetProfileDirectory(newName);
            var temporaryDirectory = GetProfileDirectory(temporaryName);
            var fileMoved = false;
            var backupMoved = false;
            var directoryMoved = false;

            try
            {
                if (File.Exists(oldFile))
                {
                    File.Move(oldFile, temporaryFile, true);
                    File.Move(temporaryFile, newFile, true);
                    fileMoved = true;
                }

                if (File.Exists(oldBackup))
                {
                    if (
                        !OperatingSystem.IsWindows()
                        || !string.Equals(oldBackup, newBackup, StringComparison.OrdinalIgnoreCase)
                    )
                    {
                        File.Move(oldBackup, newBackup, true);
                        backupMoved = true;
                    }
                }

                if (Directory.Exists(oldDirectory))
                {
                    Directory.Move(oldDirectory, temporaryDirectory);
                    Directory.Move(temporaryDirectory, newDirectory);
                    directoryMoved = true;
                }

                var index = _profiles.IndexOf(profile);
                _profiles[index] = newName;

                if (string.Equals(_config.Data.SelectedProfile, profile, StringComparison.OrdinalIgnoreCase))
                    _config.Data.SelectedProfile = newName;

                SaveCatalog();
            }
            catch (Exception ex)
            {
                Log.Warn($"[ProfileManager] Could not rename profile '{profile}': {ex.Message}");

                try
                {
                    if (directoryMoved && Directory.Exists(newDirectory))
                        Directory.Move(newDirectory, oldDirectory);
                    if (fileMoved && File.Exists(newFile))
                        File.Move(newFile, oldFile, true);
                    if (backupMoved && File.Exists(newBackup))
                        File.Move(newBackup, oldBackup, true);
                }
                catch (Exception rollbackException)
                {
                    Log.Warn($"[ProfileManager] Profile rename rollback failed: {rollbackException.Message}");
                }

                return false;
            }

            ProfilesChanged?.Invoke(null, EventArgs.Empty);
            return true;
        }
    }

    public static bool Remove(string profile, bool deleteData = false)
    {
        profile = GetCanonicalProfileName(profile);
        if (profile == null || string.Equals(profile, "Default", StringComparison.OrdinalIgnoreCase))
            return false;

        lock (Sync)
        {
            if (!_profiles.Remove(profile))
                return false;

            if (string.Equals(_config.Data.SelectedProfile, profile, StringComparison.OrdinalIgnoreCase))
                _config.Data.SelectedProfile = "Default";

            SaveCatalog();

            if (deleteData)
                ArchiveProfileData(profile);

            ProfilesChanged?.Invoke(null, EventArgs.Empty);
            return true;
        }
    }

    public static bool Delete(string profile)
    {
        return Remove(profile, deleteData: true);
    }

    public static string GetProfileConfigFileName()
    {
        return Path.Combine(Kernel.BasePath, "User", "Profiles.json");
    }

    public static string GetProfileFile(string profileName)
    {
        return Path.Combine(Kernel.BasePath, "User", $"{EnsureSafeProfileName(profileName)}.json");
    }

    public static string GetProfileDirectory(string profileName)
    {
        return Path.Combine(Kernel.BasePath, "User", EnsureSafeProfileName(profileName));
    }

    public static string GetProfileRuntimeDirectory(string profileName)
    {
        return Path.Combine(GetProfileDirectory(profileName), ".runtime");
    }

    public static string GetProfileStatusFile(string profileName)
    {
        return Path.Combine(GetProfileRuntimeDirectory(profileName), "status.json");
    }

    private static void CreateProfileStorage(string profile, string sourceProfile)
    {
        var directory = GetProfileDirectory(profile);
        Directory.CreateDirectory(directory);

        var destinationFile = GetProfileFile(profile);
        if (sourceProfile != null && File.Exists(GetProfileFile(sourceProfile)))
        {
            File.Copy(GetProfileFile(sourceProfile), destinationFile, true);
        }
        else
        {
            // Create the same default JSON document GlobalConfig would create. Doing this here
            // prevents a newly-created selected profile from falling back to Default on restart.
            var config = new Config<GlobalConfig.GlobalConfigProfile>(destinationFile);
            config.Load();
        }

        if (sourceProfile == null)
            return;

        var sourceDirectory = GetProfileDirectory(sourceProfile);
        if (!Directory.Exists(sourceDirectory))
            return;

        foreach (var sourceEntry in Directory.EnumerateFileSystemEntries(sourceDirectory))
        {
            var name = Path.GetFileName(sourceEntry);
            if (string.Equals(name, ".runtime", StringComparison.OrdinalIgnoreCase))
                continue;

            var destinationEntry = Path.Combine(directory, name);
            if (Directory.Exists(sourceEntry))
                CopyDirectory(sourceEntry, destinationEntry);
            else
                File.Copy(sourceEntry, destinationEntry, true);
        }
    }

    private static void EnsureProfileStorage()
    {
        foreach (var profile in _profiles)
        {
            Directory.CreateDirectory(GetProfileDirectory(profile));
            if (!File.Exists(GetProfileFile(profile)))
            {
                var config = new Config<GlobalConfig.GlobalConfigProfile>(GetProfileFile(profile));
                config.Load();
            }
        }
    }

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);

        foreach (var file in Directory.GetFiles(source))
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), true);

        foreach (var directory in Directory.GetDirectories(source))
        {
            if (string.Equals(Path.GetFileName(directory), ".runtime", StringComparison.OrdinalIgnoreCase))
                continue;

            CopyDirectory(directory, Path.Combine(destination, Path.GetFileName(directory)));
        }
    }

    private static void ArchiveProfileData(string profile)
    {
        try
        {
            var trashRoot = Path.Combine(Kernel.BasePath, "User", ".deleted");
            var archiveDirectory = Path.Combine(trashRoot, DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
            Directory.CreateDirectory(archiveDirectory);

            var file = GetProfileFile(profile);
            var directory = GetProfileDirectory(profile);

            if (File.Exists(file))
                File.Move(file, Path.Combine(archiveDirectory, profile + ".json"), true);

            var backupFile = file + ".bak";
            if (File.Exists(backupFile))
                File.Move(backupFile, Path.Combine(archiveDirectory, profile + ".json.bak"), true);

            if (Directory.Exists(directory))
                Directory.Move(directory, Path.Combine(archiveDirectory, profile));

            Log.Notify($"[ProfileManager] Profile '{profile}' was removed; its data was archived in User/.deleted.");
        }
        catch (Exception ex)
        {
            Log.Warn(
                $"[ProfileManager] Profile '{profile}' was removed, but its data could not be archived: {ex.Message}"
            );
        }
    }

    private static void NormalizeCatalog()
    {
        var names = (_config.Data.Profiles ?? new List<string>())
            .Select(NormalizeProfileName)
            .Where(IsSafeProfileName)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var defaultProfile = names.FirstOrDefault(name => name.Equals("Default", StringComparison.OrdinalIgnoreCase));
        if (defaultProfile == null)
        {
            names.Insert(0, "Default");
        }
        else if (!string.Equals(defaultProfile, "Default", StringComparison.Ordinal))
        {
            names[names.IndexOf(defaultProfile)] = "Default";
        }

        _config.Data.Profiles = names;
        _config.Data.SelectedProfile =
            names.FirstOrDefault(name => name.Equals(_config.Data.SelectedProfile, StringComparison.OrdinalIgnoreCase))
            ?? "Default";
        _config.Data.SchemaVersion = ProfileConfig.CurrentSchemaVersion;
    }

    private static bool IsDefaultOnlyCatalog(ProfileConfig config)
    {
        var names = config.Profiles?.Where(name => !string.IsNullOrWhiteSpace(name)).ToArray() ?? Array.Empty<string>();
        return names.Length == 0
            || (names.Length == 1 && names[0].Equals("Default", StringComparison.OrdinalIgnoreCase));
    }

    private static List<string> MergeProfiles(List<string> preferred, List<string> current)
    {
        var result = new List<string>();
        AddAll(preferred);
        AddAll(current);

        if (result.Count == 0 || !result.Any(name => name.Equals("Default", StringComparison.OrdinalIgnoreCase)))
            result.Insert(0, "Default");

        return result;

        void AddAll(IEnumerable<string> source)
        {
            if (source == null)
                return;

            foreach (var item in source)
            {
                var name = NormalizeProfileName(item);
                if (
                    IsSafeProfileName(name)
                    && !result.Any(existing => existing.Equals(name, StringComparison.OrdinalIgnoreCase))
                )
                    result.Add(name);
            }
        }
    }

    private static void ArchiveLegacyCatalog()
    {
        try
        {
            var legacyPath = Path.Combine(Kernel.BasePath, "User", "Profiles.rs");
            var archivePath = Path.Combine(
                Kernel.BasePath,
                "User",
                $"Profiles.rs.migrated-{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}"
            );
            File.Move(legacyPath, archivePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Debug($"[Profile] Could not archive legacy catalog: {ex.Message}");
        }
    }

    private static ProfileConfig ReadLegacyCatalog()
    {
        var oldPath = Path.Combine(Kernel.BasePath, "User", "Profiles.rs");
        if (!File.Exists(oldPath))
            return null;

        var result = new ProfileConfig();

        try
        {
            foreach (var line in File.ReadAllLines(oldPath))
            {
                if (string.IsNullOrWhiteSpace(line) || !line.Contains('{'))
                    continue;

                var parts = line.Split('{', 2);
                if (parts.Length != 2)
                    continue;

                var key = parts[0].Trim();
                var value = parts[1].TrimEnd('}').Trim();

                if (key == "RSBot.Profiles" && !string.IsNullOrEmpty(value))
                    result.Profiles = value.Split('|', StringSplitOptions.RemoveEmptyEntries).ToList();
                else if (key == "RSBot.SelectedProfile" && !string.IsNullOrEmpty(value))
                    result.SelectedProfile = value;
                else if (key == "RSBot.ShowProfileDialog" && bool.TryParse(value, out var show))
                    result.ShowProfileDialog = show;
            }

            return result;
        }
        catch (Exception ex)
        {
            Log.Warn($"[ProfileManager] Error reading old profiles: {ex.Message}");
            return null;
        }
    }

    private static string NormalizeProfileName(string profile)
    {
        return profile?.Trim();
    }

    private static bool IsValidNewProfileName(string profile)
    {
        return IsSafeProfileName(profile)
            && !profile.Equals("Default", StringComparison.OrdinalIgnoreCase)
            && !profile.Equals("Profiles", StringComparison.OrdinalIgnoreCase)
            && !profile.Equals("Settings", StringComparison.OrdinalIgnoreCase)
            && !profile.Equals("Logs", StringComparison.OrdinalIgnoreCase)
            && !profile.Equals(".deleted", StringComparison.OrdinalIgnoreCase)
            && !profile.Equals(".runtime", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsSafeProfileName(string profile)
    {
        return !string.IsNullOrWhiteSpace(profile)
            && !profile.Equals(".", StringComparison.Ordinal)
            && !profile.Equals("..", StringComparison.Ordinal)
            && profile.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
    }

    private static string EnsureSafeProfileName(string profileName)
    {
        if (!IsSafeProfileName(profileName))
            throw new ArgumentException("Invalid profile name.", nameof(profileName));

        return profileName;
    }

    private static void TryDeletePath(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
            else if (Directory.Exists(path))
                Directory.Delete(path, true);
        }
        catch (Exception ex)
        {
            Log.Warn($"[ProfileManager] Could not clean up '{path}': {ex.Message}");
        }
    }

    public class ProfileConfig
    {
        public const int CurrentSchemaVersion = 2;
        public int SchemaVersion { get; set; } = CurrentSchemaVersion;
        public List<string> Profiles { get; set; } = ["Default"];
        public string SelectedProfile { get; set; } = "Default";
        public bool ShowProfileDialog { get; set; } = false;
    }
}
