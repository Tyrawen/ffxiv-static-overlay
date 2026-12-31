using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
#if !DISCORD_OVERLAY_ONLY
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using StaticCompanion.StreamDeck;
#endif
using StaticCompanion.Discord;
using StaticCompanion.Services;
using StaticCompanion.Windows;

namespace StaticCompanion;

public sealed class Plugin : IDalamudPlugin
{
#if DISCORD_OVERLAY_ONLY
    public string Name => "Static Voice Overlay";
    private const string CommandName = "/staticoverlay";
#else
    public string Name => "Static Companion";
    private const string CommandName = "/staticcompanion";
#endif

    private readonly IDalamudPluginInterface pluginInterface;
    private readonly ICommandManager commandManager;
    private readonly IClientState clientState;
    private readonly IObjectTable objectTable;
    private readonly IPartyList partyList;
    private readonly IFramework framework;
    private readonly IPluginLog log;
    private readonly ITextureProvider textureProvider;

    private readonly Configuration config;
    private readonly WindowSystem windowSystem = new("StaticCompanion");
#if !DISCORD_OVERLAY_ONLY
    private readonly StreamDeckServer streamDeckServer;
    private uint lastJobId;
    private bool lastLoggedIn;
#endif
    private readonly DiscordRpcClient discordClient;
    private readonly ConfigWindow configWindow;
    private readonly VoiceOverlayWindow voiceOverlayWindow;

    public Plugin(
        IDalamudPluginInterface pluginInterface,
        ICommandManager commandManager,
        IClientState clientState,
        IObjectTable objectTable,
        IPartyList partyList,
        IFramework framework,
        IPluginLog log,
        ITextureProvider textureProvider)
    {
        this.pluginInterface = pluginInterface;
        this.commandManager = commandManager;
        this.clientState = clientState;
        this.objectTable = objectTable;
        this.partyList = partyList;
        this.framework = framework;
        this.log = log;
        this.textureProvider = textureProvider;

        config = pluginInterface.GetPluginConfig() as Configuration ?? new Configuration();

        discordClient = new DiscordRpcClient(log, token =>
        {
            config.DiscordAccessToken = token;
            SaveConfig();
        });
        voiceOverlayWindow = new VoiceOverlayWindow(config, discordClient, partyList, clientState, objectTable, textureProvider);

#if !DISCORD_OVERLAY_ONLY
        streamDeckServer = new StreamDeckServer(
            log,
            BuildPlayerState,
            SwitchJobById,
            OpenWindowById,
            ExecuteGameCommand);

        configWindow = new ConfigWindow(config, SaveConfig, streamDeckServer, discordClient, partyList, voiceOverlayWindow);
#else
        configWindow = new ConfigWindow(config, SaveConfig, discordClient, partyList, voiceOverlayWindow);
#endif

        windowSystem.AddWindow(configWindow);
        windowSystem.AddWindow(voiceOverlayWindow);

        commandManager.AddHandler(CommandName, new CommandInfo(OnCommand)
        {
#if DISCORD_OVERLAY_ONLY
            HelpMessage = "Ouvre la configuration de Static Voice Overlay (Overlay vocal Discord).",
#else
            HelpMessage = "Ouvre la configuration de Static Companion (Stream Deck + Overlay vocal Discord).",
#endif
        });

        pluginInterface.UiBuilder.Draw += windowSystem.Draw;
        pluginInterface.UiBuilder.OpenConfigUi += () => configWindow.IsOpen = true;
#if !DISCORD_OVERLAY_ONLY
        framework.Update += OnFrameworkUpdate;

        if (config.EnableStreamDeckServer)
            streamDeckServer.Start(config.WebSocketPort);
#endif

        if (config.EnableDiscordOverlay && config.AutoConnectDiscord && !string.IsNullOrWhiteSpace(config.DiscordClientId))
            discordClient.Connect(config.DiscordClientId, config.DiscordAccessToken, config.DiscordOAuthExchangeUrl);
    }

    private void OnCommand(string command, string args) => configWindow.IsOpen = !configWindow.IsOpen;

#if !DISCORD_OVERLAY_ONLY
    private void OnFrameworkUpdate(IFramework _)
    {
        var loggedIn = clientState.IsLoggedIn;
        var currentJobId = loggedIn ? objectTable.LocalPlayer?.ClassJob.RowId ?? 0 : 0;

        if (loggedIn != lastLoggedIn || currentJobId != lastJobId)
        {
            lastLoggedIn = loggedIn;
            lastJobId = currentJobId;
            streamDeckServer.BroadcastState(BuildPlayerState());
        }
    }

    private PlayerStatePayload BuildPlayerState()
    {
        var loggedIn = clientState.IsLoggedIn;
        var player = loggedIn ? objectTable.LocalPlayer : null;
        var jobId = player?.ClassJob.RowId ?? 0;
        var meta = JobCatalog.Jobs.FirstOrDefault(j => j.Id == jobId);
        var role = JobCatalog.GetRoleFromClassJobId(jobId);

        return new PlayerStatePayload(
            Type: "state",
            LoggedIn: loggedIn,
            JobId: jobId,
            JobAbbreviation: meta?.Abbreviation ?? string.Empty,
            JobName: meta?.Name ?? string.Empty,
            Role: role.ToString(),
            CharacterName: player?.Name.TextValue ?? string.Empty);
    }

    private unsafe void SwitchJobById(uint jobId, string jobAbbreviation)
    {
        framework.RunOnFrameworkThread(() =>
        {
            if (!clientState.IsLoggedIn) return;

            var gearsetModule = RaptureGearsetModule.Instance();
            if (gearsetModule == null) return;

            for (var i = 0; i < 100; i++)
            {
                if (!gearsetModule->IsValidGearset(i)) continue;
                var gs = gearsetModule->GetGearset(i);
                if (gs == null) continue;

                if (gs->ClassJob == jobId)
                {
                    gearsetModule->EquipGearset(i);
                    log.Information($"[StreamDeck] Equipped gearset #{i + 1} for jobId={jobId} ({jobAbbreviation})");
                    return;
                }
            }

            log.Warning($"[StreamDeck] No gearset found for jobId={jobId} ({jobAbbreviation})");
        });
    }

    private void OpenWindowById(string windowId)
    {
        if (JobCatalog.WindowCommands.TryGetValue(windowId, out var cmd))
            ExecuteGameCommand(cmd);
        else
            log.Warning($"[StreamDeck] Unknown windowId: {windowId}");
    }

    private void ExecuteGameCommand(string command)
    {
        framework.RunOnFrameworkThread(() =>
        {
            if (!clientState.IsLoggedIn || string.IsNullOrWhiteSpace(command)) return;
            var normalized = command.Trim();
            if (!normalized.StartsWith('/'))
                normalized = "/" + normalized;

            commandManager.ProcessCommand(normalized);
            log.Information($"[StreamDeck] Executed command: {normalized}");
        });
    }
#endif

    private void SaveConfig() => pluginInterface.SavePluginConfig(config);

    public void Dispose()
    {
#if !DISCORD_OVERLAY_ONLY
        framework.Update -= OnFrameworkUpdate;
#endif
        pluginInterface.UiBuilder.Draw -= windowSystem.Draw;
        commandManager.RemoveHandler(CommandName);
        windowSystem.RemoveAllWindows();

#if !DISCORD_OVERLAY_ONLY
        streamDeckServer.Dispose();
#endif
        discordClient.Dispose();
    }
}
