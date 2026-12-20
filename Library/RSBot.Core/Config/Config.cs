using System;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace RSBot.Core;

public class Config<T>
    where T : class, new()
{
    private readonly string _path;

    public T Data { get; set; } = new();

    private static readonly JsonSerializerSettings _jsonSettings = new()
    {
        Formatting = Formatting.Indented,
        ObjectCreationHandling = ObjectCreationHandling.Replace,
        MissingMemberHandling = MissingMemberHandling.Ignore,
        Converters = { new StringEnumConverter() },
    };

    public Config(string file)
    {
        _path = file;
        CheckPath();
    }

    public void Load()
    {
        var directory = Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            Directory.CreateDirectory(directory);

        if (!File.Exists(_path))
        {
            Data = new T();
            Save();
            return;
        }

        if (new FileInfo(_path).Length == 0)
        {
            if (TryLoadBackup())
                return;

            Data = new T();
            Save();
            return;
        }

        try
        {
            var json = File.ReadAllText(_path);
            Data = JsonConvert.DeserializeObject<T>(json, _jsonSettings) ?? new T();
        }
        catch (Exception ex)
        {
            Log.Warn($"[Config] Error loading config from '{_path}': {ex.Message}");

            var recovered = TryLoadBackup();
            if (recovered)
                return;

            // Keep the original file untouched so it can be repaired or inspected. A later
            // explicit save will replace it atomically and refresh the recovery backup.
            Data = new T();
        }
    }

    public void Save()
    {
        string temporaryPath = null;

        try
        {
            var directory = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                Directory.CreateDirectory(directory);

            var json = JsonConvert.SerializeObject(Data, _jsonSettings);
            temporaryPath = _path + ".tmp-" + Guid.NewGuid().ToString("N");

            using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(stream))
                writer.Write(json);

            if (File.Exists(_path))
            {
                try
                {
                    File.Replace(temporaryPath, _path, null);
                }
                catch (PlatformNotSupportedException)
                {
                    File.Move(temporaryPath, _path, true);
                }
            }
            else
            {
                File.Move(temporaryPath, _path);
            }

            // Keep a known-good copy of the latest successful save. If the primary file is
            // corrupted later, Load() can recover the most recently persisted values.
            TryCreateBackup();
        }
        catch (Exception ex)
        {
            Log.Debug($"[Config] Error saving config to '{_path}': {ex.Message}");
        }
        finally
        {
            if (temporaryPath != null && File.Exists(temporaryPath))
            {
                try
                {
                    File.Delete(temporaryPath);
                }
                catch
                {
                    // Best-effort cleanup only.
                }
            }
        }
    }

    private bool TryLoadBackup()
    {
        var backupPath = _path + ".bak";
        if (!File.Exists(backupPath))
            return false;

        try
        {
            var json = File.ReadAllText(backupPath);
            Data = JsonConvert.DeserializeObject<T>(json, _jsonSettings) ?? new T();
            Log.Warn($"[Config] Recovered config from '{backupPath}'.");
            return true;
        }
        catch (Exception ex)
        {
            Log.Warn($"[Config] Could not recover backup '{backupPath}': {ex.Message}");
            return false;
        }
    }

    private void TryCreateBackup()
    {
        try
        {
            File.Copy(_path, _path + ".bak", true);
        }
        catch (Exception ex)
        {
            Log.Debug($"[Config] Could not create backup for '{_path}': {ex.Message}");
        }
    }

    private void CheckPath()
    {
        var directory = Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            Directory.CreateDirectory(directory);
    }
}
