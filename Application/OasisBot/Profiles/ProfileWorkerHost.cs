using System;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using RSBot.Core;
using RSBot.Core.Components;
using RSBot.Core.Components.Command;
using RSBot.Core.Event;

namespace RSBot.Profiles;

public static class ProfileWorkerHost
{
    private static readonly object StatusLock = new();
    private static ProfileRuntimeStatus _status;
    private static volatile bool _shutdownRequested;

    public static void Run(string profile)
    {
        profile =
            ProfileManager.GetCanonicalProfileName(profile)
            ?? throw new ArgumentException("The profile does not exist.", nameof(profile));

        _status = new ProfileRuntimeStatus
        {
            Profile = profile,
            ProcessId = Environment.ProcessId,
            State = ProfileRuntimeStates.Starting,
            Message = "Initializing profile worker",
            StartedAtUtc = DateTime.UtcNow,
            UpdatedAtUtc = DateTime.UtcNow,
            Account = string.Empty,
            Botbase = string.Empty,
        };
        WriteStatus();
        var failed = false;

        try
        {
            ProfileManager.SetSelectedProfile(profile);
            GeneralConfig.Load();
            GlobalConfig.Load();
            Kernel.Language = GeneralConfig.Profile.Language;

            BotCL.Initialize(profile, loadViews: true);
            CommandManager.Initialize();
            SubscribeEvents();

            UpdateStatus(status =>
            {
                status.State = ProfileRuntimeStates.Ready;
                status.Message = "Ready to connect";
                status.Account = GlobalConfig.Profile.Bot.AutoLoginAccountUsername ?? string.Empty;
                status.Botbase = Kernel.Bot?.Botbase?.Name ?? GlobalConfig.Profile.Bot.BotbaseName;
            });

            using var shutdown = new CancellationTokenSource();
            var heartbeatTask = Task.Run(() => HeartbeatAsync(shutdown.Token));
            RunPipeServer(shutdown.Token).GetAwaiter().GetResult();
            shutdown.Cancel();
            heartbeatTask.GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            failed = true;
            UpdateStatus(status =>
            {
                status.State = ProfileRuntimeStates.Error;
                status.Message = ex.Message;
                status.BotRunning = false;
                status.InGame = false;
            });
            Log.Fatal(ex);

            try
            {
                var logPath = Path.Combine(ProfileManager.GetProfileDirectory(profile), "worker-error.log");
                Directory.CreateDirectory(Path.GetDirectoryName(logPath));
                File.AppendAllText(logPath, $"[{DateTime.Now:O}] {ex}{Environment.NewLine}");
            }
            catch
            {
                // The status file is the primary error channel for the dashboard.
            }
        }
        finally
        {
            _shutdownRequested = true;
            if (!failed)
            {
                UpdateStatus(status =>
                {
                    status.State = ProfileRuntimeStates.Stopping;
                    status.Message = "Stopping profile worker";
                });
            }

            try
            {
                Kernel.Bot?.Stop();
            }
            catch
            {
                // Best-effort shutdown.
            }

            try
            {
                Kernel.Proxy?.Shutdown();
            }
            catch
            {
                // Best-effort shutdown.
            }

            UpdateStatus(status =>
            {
                if (failed)
                {
                    status.State = ProfileRuntimeStates.Error;
                    status.Message = string.IsNullOrWhiteSpace(status.Message)
                        ? "The profile worker failed."
                        : $"Worker stopped: {status.Message}";
                }
                else
                {
                    status.State = ProfileRuntimeStates.Offline;
                    status.Message = "Session stopped";
                }

                status.BotRunning = false;
                status.InGame = false;
            });
        }
    }

    private static void SubscribeEvents()
    {
        EventManager.SubscribeEvent("OnAddLog", new Action<string, LogLevel>(OnAddLog));
        EventManager.SubscribeEvent("OnChangeStatusText", new Action<string>(OnChangeStatusText));
        EventManager.SubscribeEvent("OnLoadCharacter", new Action(OnLoadCharacter));
        EventManager.SubscribeEvent("OnStartBot", new Action(OnStartBot));
        EventManager.SubscribeEvent("OnStopBot", new Action(OnStopBot));
        EventManager.SubscribeEvent("OnClientConnected", new Action(OnClientConnected));
        EventManager.SubscribeEvent("OnClientDisconnected", new Action(OnClientDisconnected));
        EventManager.SubscribeEvent("OnAgentServerDisconnected", new Action(OnAgentServerDisconnected));
        EventManager.SubscribeEvent("OnSessionError", new Action<string>(OnSessionError));
    }

    private static async Task HeartbeatAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            UpdateStatus(status =>
            {
                status.UpdatedAtUtc = DateTime.UtcNow;
                status.BotRunning = Kernel.Bot?.Running ?? status.BotRunning;
                status.InGame = Game.Player != null && Game.Ready;
                status.Character = Game.Player?.Name ?? status.Character;
                status.Server = Game.JoinedServer ?? status.Server;
                status.Account = GlobalConfig.Profile.Bot.AutoLoginAccountUsername ?? status.Account;
                status.Botbase = Kernel.Bot?.Botbase?.Name ?? status.Botbase;
                status.Mode = Game.Clientless ? "Clientless" : "Client";

                if (status.BotRunning)
                    status.State = ProfileRuntimeStates.Running;
                else if (status.InGame)
                    status.State = ProfileRuntimeStates.InGame;
            });

            try
            {
                await Task.Delay(500, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private static async Task RunPipeServer(CancellationToken cancellationToken)
    {
        var pipeName = ProfileWorkerClient.GetPipeName(_status.Profile);
        using var server = new NamedPipeServerStream(
            pipeName,
            PipeDirection.InOut,
            1,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly
        );

        while (!cancellationToken.IsCancellationRequested && !_shutdownRequested)
        {
            try
            {
                await server.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);
                using var reader = new StreamReader(server, Encoding.UTF8, false, 1024, true);
                await using var writer = new StreamWriter(server, Encoding.UTF8, 1024, true) { AutoFlush = true };

                var command = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(command))
                    HandleCommand(command.Trim());

                var response = JsonSerializer.Serialize(_status, ProfileStatusJson.Options);
                await writer.WriteLineAsync(response.AsMemory(), cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException or OperationCanceledException)
            {
                if (cancellationToken.IsCancellationRequested || _shutdownRequested)
                    break;
            }
            finally
            {
                if (server.IsConnected)
                {
                    try
                    {
                        server.Disconnect();
                    }
                    catch
                    {
                        // The next iteration recreates the connection state when possible.
                    }
                }
            }
        }
    }

    private static void HandleCommand(string command)
    {
        switch (command.ToLowerInvariant())
        {
            case "ping":
                break;
            case "start":
                if (!Game.Ready || Game.Player == null || Kernel.Bot == null)
                {
                    UpdateStatus(status => status.Message = "Connect and enter the game before starting the bot.");
                    return;
                }

                Kernel.Bot.Start();
                UpdateStatus(status =>
                {
                    status.State = ProfileRuntimeStates.Running;
                    status.Message = "Bot started";
                    status.BotRunning = true;
                });
                break;
            case "stop":
                Kernel.Bot?.Stop();
                UpdateStatus(status =>
                {
                    status.State = Game.Ready ? ProfileRuntimeStates.InGame : ProfileRuntimeStates.Ready;
                    status.Message = "Bot stopped";
                    status.BotRunning = false;
                });
                break;
            case "connect-clientless":
                UpdateStatus(status =>
                {
                    status.State = ProfileRuntimeStates.Connecting;
                    status.Mode = "Clientless";
                    status.Message = "Starting clientless session";
                });
                CLIManager.Execute("start-clientless", Array.Empty<string>());
                break;
            case "connect-client":
                UpdateStatus(status =>
                {
                    status.State = ProfileRuntimeStates.Connecting;
                    status.Mode = "Client";
                    status.Message = "Starting game client";
                });
                CLIManager.Execute("start-client", Array.Empty<string>());
                break;
            case "disconnect":
                UpdateStatus(status =>
                {
                    status.State = ProfileRuntimeStates.Disconnected;
                    status.Message = "Disconnecting session";
                });
                CLIManager.Execute("disconnect", Array.Empty<string>());
                break;
            case "shutdown":
                _shutdownRequested = true;
                UpdateStatus(status =>
                {
                    status.State = ProfileRuntimeStates.Stopping;
                    status.Message = "Stopping profile worker";
                });
                break;
            default:
                UpdateStatus(status => status.Message = $"Unknown worker command: {command}");
                break;
        }
    }

    private static void OnAddLog(string message, LogLevel level)
    {
        if (level == LogLevel.Debug)
            return;

        var timestamp = DateTime.UtcNow;
        UpdateStatus(status =>
        {
            status.Activity.Insert(
                0,
                new ProfileActivityEntry
                {
                    TimestampUtc = timestamp,
                    Level = level.ToString(),
                    Message = message,
                }
            );

            while (status.Activity.Count > 40)
                status.Activity.RemoveAt(status.Activity.Count - 1);

            if (level >= LogLevel.Warning)
                status.Message = message;
        });
    }

    private static void OnChangeStatusText(string message)
    {
        UpdateStatus(status => status.Message = message);
    }

    private static void OnLoadCharacter()
    {
        UpdateStatus(status =>
        {
            status.InGame = true;
            status.Character = Game.Player?.Name ?? status.Character;
            status.Server = Game.JoinedServer ?? status.Server;
            status.State = Kernel.Bot?.Running == true ? ProfileRuntimeStates.Running : ProfileRuntimeStates.InGame;
            status.Message = Kernel.Bot?.Running == true ? "Bot running" : "In game";
        });
    }

    private static void OnStartBot()
    {
        UpdateStatus(status =>
        {
            status.BotRunning = true;
            status.State = ProfileRuntimeStates.Running;
            status.Message = "Bot running";
        });
    }

    private static void OnStopBot()
    {
        UpdateStatus(status =>
        {
            status.BotRunning = false;
            status.State = Game.Ready ? ProfileRuntimeStates.InGame : ProfileRuntimeStates.Ready;
            status.Message = "Bot stopped";
        });
    }

    private static void OnClientConnected()
    {
        UpdateStatus(status =>
        {
            status.State = ProfileRuntimeStates.Connecting;
            status.Message = "Client connected";
        });
    }

    private static void OnClientDisconnected()
    {
        UpdateStatus(status =>
        {
            status.BotRunning = false;
            status.InGame = false;
            status.State = ProfileRuntimeStates.Disconnected;
            status.Message = "Disconnected";
        });
    }

    private static void OnAgentServerDisconnected()
    {
        UpdateStatus(status =>
        {
            status.BotRunning = false;
            status.InGame = false;
            status.State = ProfileRuntimeStates.Disconnected;
            status.Message = "Disconnected";
        });
    }

    private static void OnSessionError(string message)
    {
        UpdateStatus(status =>
        {
            status.BotRunning = false;
            status.InGame = false;
            status.State = ProfileRuntimeStates.Disconnected;
            status.Message = message;
        });
    }

    private static void UpdateStatus(Action<ProfileRuntimeStatus> update)
    {
        lock (StatusLock)
        {
            update(_status);
            _status.UpdatedAtUtc = DateTime.UtcNow;
            WriteStatus();
        }
    }

    private static void WriteStatus()
    {
        lock (StatusLock)
        {
            try
            {
                var path = ProfileManager.GetProfileStatusFile(_status.Profile);
                var directory = Path.GetDirectoryName(path);
                Directory.CreateDirectory(directory);

                var temporaryPath = path + ".tmp-" + Guid.NewGuid().ToString("N");
                var json = JsonSerializer.Serialize(_status, ProfileStatusJson.Options);
                File.WriteAllText(temporaryPath, json);
                File.Move(temporaryPath, path, true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                // Status reporting must never bring down a running bot.
            }
        }
    }
}
