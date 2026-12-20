using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using RSBot.Core.Components;

namespace RSBot.Profiles;

public sealed class ProfileSupervisor : IDisposable
{
    private static readonly TimeSpan StatusFreshness = TimeSpan.FromSeconds(12);
    private readonly object _sync = new();
    private readonly Dictionary<string, Process> _workers = new(StringComparer.OrdinalIgnoreCase);
    private bool _disposed;

    public event EventHandler StatusChanged;

    public ProfileRuntimeStatus GetStatus(string profile)
    {
        profile = ProfileManager.GetCanonicalProfileName(profile) ?? profile;
        var stored = ProfileStatusStore.Read(profile);

        Process worker = null;
        lock (_sync)
        {
            if (_workers.TryGetValue(profile, out var tracked))
            {
                if (IsProcessRunning(tracked))
                    worker = tracked;
                else
                    _workers.Remove(profile);
            }
        }

        if (stored != null && IsFresh(stored))
        {
            if (!stored.IsWorkerReady)
                return stored;

            if (TryGetProcess(stored.ProcessId, out var statusWorker))
            {
                statusWorker.Dispose();
                return stored;
            }
        }

        if (worker != null)
        {
            DateTime? startedAt = null;
            try
            {
                startedAt = worker.StartTime;
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // The process may have exited after the running check.
            }

            return new ProfileRuntimeStatus
            {
                Profile = profile,
                ProcessId = worker.Id,
                State = ProfileRuntimeStates.Starting,
                Message = "Worker is not responding",
                UpdatedAtUtc = DateTime.UtcNow,
                StartedAtUtc = startedAt,
            };
        }

        if (stored != null)
        {
            return ProfileRuntimeStatus.Offline(profile, stored.IsError ? stored.Message : "Worker stopped");
        }

        return ProfileRuntimeStatus.Offline(profile);
    }

    public bool IsWorkerActive(string profile)
    {
        var status = GetStatus(profile);
        if (status.IsOnline)
            return true;

        lock (_sync)
        {
            return _workers.TryGetValue(profile, out var worker) && IsProcessRunning(worker);
        }
    }

    public async Task<ProfileRuntimeStatus> EnsureWorkerAsync(
        string profile,
        CancellationToken cancellationToken = default
    )
    {
        profile =
            ProfileManager.GetCanonicalProfileName(profile)
            ?? throw new ArgumentException("The profile does not exist.", nameof(profile));

        var existing = GetStatus(profile);
        if (existing.IsWorkerReady)
            return existing;

        Process worker;
        lock (_sync)
        {
            if (_workers.TryGetValue(profile, out var tracked) && IsProcessRunning(tracked))
                worker = tracked;
            else
            {
                _workers.Remove(profile);
                worker = null;
            }
        }

        if (worker == null && TryGetProcess(existing.ProcessId, out var adoptedWorker))
        {
            worker = adoptedWorker;
            lock (_sync)
                _workers[profile] = worker;
        }

        if (worker == null)
        {
            ProfileStatusStore.Delete(profile);
            ProfileStatusStore.Write(
                new ProfileRuntimeStatus
                {
                    Profile = profile,
                    ProcessId = Environment.ProcessId,
                    State = ProfileRuntimeStates.Starting,
                    Message = "Launching profile worker",
                    UpdatedAtUtc = DateTime.UtcNow,
                }
            );

            var startInfo = new ProcessStartInfo
            {
                FileName = Application.ExecutablePath,
                WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
            };
            startInfo.ArgumentList.Add("--profile");
            startInfo.ArgumentList.Add(profile);
            startInfo.ArgumentList.Add("--worker");

            try
            {
                worker =
                    Process.Start(startInfo)
                    ?? throw new InvalidOperationException("The profile worker could not be started.");
            }
            catch (Exception ex)
            {
                var error = ProfileRuntimeStatus.Offline(profile, ex.Message);
                error.State = ProfileRuntimeStates.Error;
                ProfileStatusStore.Write(error);
                StatusChanged?.Invoke(this, EventArgs.Empty);
                throw;
            }

            lock (_sync)
                _workers[profile] = worker;
        }

        var deadline = DateTime.UtcNow.AddMinutes(3);
        while (DateTime.UtcNow < deadline)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var status = ProfileStatusStore.Read(profile) ?? GetStatus(profile);
            if (status.IsWorkerReady)
            {
                StatusChanged?.Invoke(this, EventArgs.Empty);
                return status;
            }

            if (status.IsError)
                throw new InvalidOperationException(status.Message);

            if (IsProcessRunning(worker) == false)
            {
                var finalStatus = ProfileStatusStore.Read(profile);
                var message =
                    finalStatus?.IsError == true
                        ? finalStatus.Message
                        : $"The profile worker exited with code {worker.ExitCode}.";
                var error = ProfileRuntimeStatus.Offline(profile, message);
                error.State = ProfileRuntimeStates.Error;
                ProfileStatusStore.Write(error);
                StatusChanged?.Invoke(this, EventArgs.Empty);
                throw new InvalidOperationException(message);
            }

            await Task.Delay(250, cancellationToken).ConfigureAwait(false);
        }

        var timeoutError = ProfileRuntimeStatus.Offline(profile, "The profile worker did not become ready in time.");
        timeoutError.State = ProfileRuntimeStates.Error;
        ProfileStatusStore.Write(timeoutError);
        throw new TimeoutException(timeoutError.Message);
    }

    public async Task<ProfileRuntimeStatus> SendCommandAsync(
        string profile,
        string command,
        CancellationToken cancellationToken = default
    )
    {
        profile =
            ProfileManager.GetCanonicalProfileName(profile)
            ?? throw new ArgumentException("The profile does not exist.", nameof(profile));

        Exception lastError = null;
        for (var attempt = 0; attempt < 24; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                var status = await ProfileWorkerClient
                    .SendCommandAsync(profile, command, cancellationToken)
                    .ConfigureAwait(false);
                ProfileStatusStore.Write(status);
                StatusChanged?.Invoke(this, EventArgs.Empty);
                return status;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or TimeoutException)
            {
                lastError = ex;
                await Task.Delay(250, cancellationToken).ConfigureAwait(false);
            }
        }

        throw new IOException($"Could not send '{command}' to profile '{profile}'.", lastError);
    }

    public async Task ConnectAsync(string profile, string mode, CancellationToken cancellationToken = default)
    {
        await EnsureWorkerAsync(profile, cancellationToken).ConfigureAwait(false);
        var command = string.Equals(mode, "client", StringComparison.OrdinalIgnoreCase)
            ? "connect-client"
            : "connect-clientless";
        await SendCommandAsync(profile, command, cancellationToken).ConfigureAwait(false);
    }

    public async Task StopWorkerAsync(string profile, CancellationToken cancellationToken = default)
    {
        profile =
            ProfileManager.GetCanonicalProfileName(profile)
            ?? throw new ArgumentException("The profile does not exist.", nameof(profile));

        Process worker = null;
        lock (_sync)
        {
            if (_workers.TryGetValue(profile, out var tracked))
            {
                if (IsProcessRunning(tracked))
                    worker = tracked;
                else
                    _workers.Remove(profile);
            }
        }

        if (worker == null)
        {
            var status = GetStatus(profile);
            if (TryGetProcess(status.ProcessId, out var adoptedWorker))
            {
                worker = adoptedWorker;
                lock (_sync)
                    _workers[profile] = worker;
            }
        }

        if (worker != null)
        {
            try
            {
                using var commandTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                using var commandCancellation = CancellationTokenSource.CreateLinkedTokenSource(
                    cancellationToken,
                    commandTimeout.Token
                );
                await ProfileWorkerClient
                    .SendCommandAsync(profile, "shutdown", commandCancellation.Token)
                    .ConfigureAwait(false);
            }
            catch (Exception ex)
                when (ex is IOException or UnauthorizedAccessException or OperationCanceledException or TimeoutException
                )
            {
                // The worker may already be shutting down or may have crashed.
            }

            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
                await worker.WaitForExitAsync(linked.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                try
                {
                    worker.Kill(true);
                    await worker.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                    // The process exited between the check and Kill.
                }
            }
        }

        lock (_sync)
            _workers.Remove(profile);

        var offline = ProfileRuntimeStatus.Offline(profile, "Session stopped");
        ProfileStatusStore.Write(offline);
        StatusChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task StopAllAsync(CancellationToken cancellationToken = default)
    {
        var profiles = new HashSet<string>(ProfileManager.Profiles, StringComparer.OrdinalIgnoreCase);
        lock (_sync)
        {
            foreach (var profile in _workers.Keys)
                profiles.Add(profile);
        }

        foreach (var profile in profiles)
        {
            if (IsWorkerActive(profile))
                await StopWorkerAsync(profile, cancellationToken).ConfigureAwait(false);
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        try
        {
            StopAllAsync(CancellationToken.None).GetAwaiter().GetResult();
        }
        catch
        {
            // Shutdown is best-effort; the worker also has an independent pipe lifetime.
        }

        lock (_sync)
        {
            foreach (var worker in _workers.Values)
                worker.Dispose();
            _workers.Clear();
        }
    }

    private static bool IsFresh(ProfileRuntimeStatus status)
    {
        return status.UpdatedAtUtc != default && DateTime.UtcNow - status.UpdatedAtUtc <= StatusFreshness;
    }

    private static bool IsProcessRunning(Process process)
    {
        try
        {
            return process != null && !process.HasExited;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    private static bool TryGetProcess(int processId, out Process process)
    {
        process = null;
        if (processId <= 0 || processId == Environment.ProcessId)
            return false;

        try
        {
            process = Process.GetProcessById(processId);
            if (
                !IsProcessRunning(process)
                || !process.ProcessName.Equals("OasisBot", StringComparison.OrdinalIgnoreCase)
            )
            {
                process.Dispose();
                process = null;
                return false;
            }

            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            process?.Dispose();
            process = null;
            return false;
        }
    }
}

internal static class ProfileStatusStore
{
    public static ProfileRuntimeStatus Read(string profile)
    {
        try
        {
            var path = ProfileManager.GetProfileStatusFile(profile);
            if (!File.Exists(path))
                return null;

            var json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<ProfileRuntimeStatus>(json, ProfileStatusJson.Options);
        }
        catch (Exception ex)
            when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            return null;
        }
    }

    public static void Write(ProfileRuntimeStatus status)
    {
        if (status == null)
            return;

        try
        {
            var path = ProfileManager.GetProfileStatusFile(status.Profile);
            var directory = Path.GetDirectoryName(path);
            Directory.CreateDirectory(directory);

            var temporaryPath = path + ".tmp-" + Guid.NewGuid().ToString("N");
            var json = JsonSerializer.Serialize(status, ProfileStatusJson.Options);
            File.WriteAllText(temporaryPath, json);
            File.Move(temporaryPath, path, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // Status reporting must never bring down a running bot.
        }
    }

    public static void Delete(string profile)
    {
        try
        {
            File.Delete(ProfileManager.GetProfileStatusFile(profile));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // Best-effort cleanup only.
        }
    }
}
