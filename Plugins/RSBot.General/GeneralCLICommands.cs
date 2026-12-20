using System;
using System.Threading.Tasks;
using RSBot.Core;
using RSBot.Core.Components;
using RSBot.Core.Components.Command;

namespace RSBot.General;

public class StartClientCommand : ICLICommand
{
    public string Name => "start-client";
    public string Description => "Starts the Silkroad client.";

    public void Execute(string[] args)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                await GeneralPlugin.Instance.Manager.StartClientAsync().ConfigureAwait(false);
                Log.Notify("Client started");
            }
            catch (Exception ex)
            {
                var message = $"Failed to start client: {ex.Message}";
                RSBot.Core.Event.EventManager.FireEvent("OnSessionError", message);
                Log.Error(message);
            }
        });
    }
}

public class StartClientlessCommand : ICLICommand
{
    public string Name => "start-clientless";
    public string Description => "Starts a clientless Silkroad session.";

    public void Execute(string[] args)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                await GeneralManager.StartClientlessAsync().ConfigureAwait(false);
                Log.Notify("Clientless session started");
            }
            catch (Exception ex)
            {
                var message = $"Failed to start clientless session: {ex.Message}";
                RSBot.Core.Event.EventManager.FireEvent("OnSessionError", message);
                Log.Error(message);
            }
        });
    }
}

public class DisconnectCommand : ICLICommand
{
    public string Name => "disconnect";
    public string Description => "Disconnects the current Silkroad session.";

    public void Execute(string[] args)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                await GeneralManager.DisconnectAsync().ConfigureAwait(false);
                Log.Notify("Session disconnected");
            }
            catch (Exception ex)
            {
                var message = $"Failed to disconnect session: {ex.Message}";
                RSBot.Core.Event.EventManager.FireEvent("OnSessionError", message);
                Log.Error(message);
            }
        });
    }
}

public class ShowClientCommand : ICLICommand
{
    public string Name => "show";
    public string Description => "Shows the Silkroad client.";

    public void Execute(string[] args)
    {
        ClientManager.SetVisible(true);
    }
}

public class HideClientCommand : ICLICommand
{
    public string Name => "hide";
    public string Description => "Hides the Silkroad client.";

    public void Execute(string[] args)
    {
        ClientManager.SetVisible(false);
    }
}
