using System;
using System.IO;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace RSBot.Profiles;

public static class ProfileWorkerClient
{
    public static string GetPipeName(string profile)
    {
        using var sha = SHA256.Create();
        var identity = string.Join(
            "\n",
            Environment.MachineName,
            Environment.UserName,
            AppDomain.CurrentDomain.BaseDirectory,
            profile
        );
        var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(identity));
        var value = Convert.ToHexString(hash.AsSpan(0, 16));
        return "OasisBot.Profile." + value;
    }

    public static async Task<ProfileRuntimeStatus> SendCommandAsync(
        string profile,
        string command,
        CancellationToken cancellationToken = default
    )
    {
        var pipeName = GetPipeName(profile);
        await using var pipe = new NamedPipeClientStream(
            ".",
            pipeName,
            PipeDirection.InOut,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly
        );

        await pipe.ConnectAsync(1500, cancellationToken).ConfigureAwait(false);
        using var reader = new StreamReader(pipe, Encoding.UTF8, false, 1024, true);
        await using var writer = new StreamWriter(pipe, Encoding.UTF8, 1024, true) { AutoFlush = true };

        await writer.WriteLineAsync(command.AsMemory(), cancellationToken).ConfigureAwait(false);
        var response = await reader
            .ReadLineAsync(cancellationToken)
            .AsTask()
            .WaitAsync(TimeSpan.FromSeconds(15), cancellationToken)
            .ConfigureAwait(false);

        if (string.IsNullOrWhiteSpace(response))
            throw new IOException("The profile worker returned an empty response.");

        return JsonSerializer.Deserialize<ProfileRuntimeStatus>(response, ProfileStatusJson.Options)
            ?? throw new JsonException("The profile worker returned an invalid response.");
    }
}
