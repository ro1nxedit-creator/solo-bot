using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RSBot.Profiles;

public sealed class ProfileRuntimeStatus
{
    public string Profile { get; set; } = string.Empty;
    public int ProcessId { get; set; }
    public string State { get; set; } = ProfileRuntimeStates.Offline;
    public bool BotRunning { get; set; }
    public bool InGame { get; set; }
    public string Character { get; set; } = string.Empty;
    public string Account { get; set; } = string.Empty;
    public string Server { get; set; } = string.Empty;
    public string Botbase { get; set; } = string.Empty;
    public string Mode { get; set; } = string.Empty;
    public string Message { get; set; } = "Not started";
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? StartedAtUtc { get; set; }
    public List<ProfileActivityEntry> Activity { get; set; } = new();

    [JsonIgnore]
    public bool IsOnline =>
        State
            is ProfileRuntimeStates.Starting
                or ProfileRuntimeStates.Ready
                or ProfileRuntimeStates.Connecting
                or ProfileRuntimeStates.InGame
                or ProfileRuntimeStates.Running
                or ProfileRuntimeStates.Disconnected
                or ProfileRuntimeStates.Stopping;

    [JsonIgnore]
    public bool IsWorkerReady =>
        State
            is ProfileRuntimeStates.Ready
                or ProfileRuntimeStates.Connecting
                or ProfileRuntimeStates.InGame
                or ProfileRuntimeStates.Running
                or ProfileRuntimeStates.Disconnected;

    [JsonIgnore]
    public bool IsBusy =>
        State is ProfileRuntimeStates.Starting or ProfileRuntimeStates.Connecting or ProfileRuntimeStates.Stopping;

    [JsonIgnore]
    public bool IsError => State == ProfileRuntimeStates.Error;

    [JsonIgnore]
    public string DisplayState =>
        State switch
        {
            ProfileRuntimeStates.Starting => "Starting",
            ProfileRuntimeStates.Ready => "Ready",
            ProfileRuntimeStates.Connecting => "Connecting",
            ProfileRuntimeStates.InGame => InGame ? "In game" : "Connected",
            ProfileRuntimeStates.Running => "Bot running",
            ProfileRuntimeStates.Disconnected => "Disconnected",
            ProfileRuntimeStates.Stopping => "Stopping",
            ProfileRuntimeStates.Error => "Error",
            _ => "Offline",
        };

    public static ProfileRuntimeStatus Offline(string profile, string message = "Not started")
    {
        return new ProfileRuntimeStatus
        {
            Profile = profile,
            State = ProfileRuntimeStates.Offline,
            Message = message,
            UpdatedAtUtc = DateTime.UtcNow,
        };
    }
}

public sealed class ProfileActivityEntry
{
    public DateTime TimestampUtc { get; set; } = DateTime.UtcNow;
    public string Level { get; set; } = "Info";
    public string Message { get; set; } = string.Empty;
}

public static class ProfileRuntimeStates
{
    public const string Offline = "Offline";
    public const string Starting = "Starting";
    public const string Ready = "Ready";
    public const string Connecting = "Connecting";
    public const string InGame = "InGame";
    public const string Running = "Running";
    public const string Disconnected = "Disconnected";
    public const string Stopping = "Stopping";
    public const string Error = "Error";
}

public static class ProfileStatusJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
    };
}
