using System.Numerics;
using System.Text.Json;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using Dalamud.Bindings.ImGui;
using StaticCompanion.Discord;
#if !DISCORD_OVERLAY_ONLY
using StaticCompanion.StreamDeck;
#endif

namespace StaticCompanion.Windows;

public sealed class ConfigWindow : Window
{
    private readonly Configuration config;
    private readonly Action saveConfig;
#if !DISCORD_OVERLAY_ONLY
    private readonly StreamDeckServer streamDeckServer;
#endif
    private readonly DiscordRpcClient discord;
    private readonly IPartyList partyList;
    private readonly VoiceOverlayWindow overlayWindow;
    private string mappingStatusMessage = string.Empty;

#if DISCORD_OVERLAY_ONLY
    public ConfigWindow(
        Configuration config,
        Action saveConfig,
        DiscordRpcClient discord,
        IPartyList partyList,
        VoiceOverlayWindow overlayWindow)
        : base("Static Voice Overlay — Configuration###StaticCompanionConfig")
    {
        this.config = config;
        this.saveConfig = saveConfig;
        this.discord = discord;
        this.partyList = partyList;
        this.overlayWindow = overlayWindow;

        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(520, 420),
            MaximumSize = new Vector2(1000, 800),
        };
    }
#else
    public ConfigWindow(
        Configuration config,
        Action saveConfig,
        StreamDeckServer streamDeckServer,
        DiscordRpcClient discord,
        IPartyList partyList,
        VoiceOverlayWindow overlayWindow)
        : base("Static Companion — Configuration###StaticCompanionConfig")
    {
        this.config = config;
        this.saveConfig = saveConfig;
        this.streamDeckServer = streamDeckServer;
        this.discord = discord;
        this.partyList = partyList;
        this.overlayWindow = overlayWindow;

        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(520, 420),
            MaximumSize = new Vector2(1000, 800),
        };
    }
#endif

    public override void Draw()
    {
        if (!ImGui.BeginTabBar("StaticCompanionTabs"))
            return;

#if !DISCORD_OVERLAY_ONLY
        if (ImGui.BeginTabItem("Stream Deck"))
        {
            DrawStreamDeckTab();
            ImGui.EndTabItem();
        }
#endif

        if (ImGui.BeginTabItem("Discord & Overlay"))
        {
            DrawDiscordTab();
            ImGui.EndTabItem();
        }

        if (ImGui.BeginTabItem("Mapping Static"))
        {
            DrawMappingTab();
            ImGui.EndTabItem();
        }

        ImGui.EndTabBar();
    }

#if !DISCORD_OVERLAY_ONLY
    private void DrawStreamDeckTab()
    {
        var enabled = config.EnableStreamDeckServer;
        if (ImGui.Checkbox("Activer le serveur WebSocket local", ref enabled))
        {
            config.EnableStreamDeckServer = enabled;
            saveConfig();
            if (enabled) streamDeckServer.Start(config.WebSocketPort);
            else streamDeckServer.Stop();
        }

        var port = config.WebSocketPort;
        if (ImGui.InputInt("Port local", ref port))
        {
            config.WebSocketPort = Math.Clamp(port, 1024, 65535);
            saveConfig();
        }

        ImGui.Spacing();
        ImGui.Text($"Statut : {(streamDeckServer.IsRunning ? $"Actif (ws://127.0.0.1:{streamDeckServer.Port})" : "Arrêté")}");
        ImGui.Text($"Clients Stream Deck connectés : {streamDeckServer.ConnectedClients}");

        if (ImGui.Button("Redémarrer le serveur"))
            streamDeckServer.Start(config.WebSocketPort);
    }
#endif

    private void DrawDiscordTab()
    {
        var enableOverlay = config.EnableDiscordOverlay;
        if (ImGui.Checkbox("Activer l'overlay vocal Discord en jeu", ref enableOverlay))
        {
            config.EnableDiscordOverlay = enableOverlay;
            saveConfig();
        }

        var clientId = config.DiscordClientId;
        if (ImGui.InputText("Discord Client ID", ref clientId, 64))
        {
            config.DiscordClientId = clientId;
            saveConfig();
        }

        var oauthUrl = config.DiscordOAuthExchangeUrl;
        if (ImGui.InputText("URL Worker OAuth (1-clic)", ref oauthUrl, 256))
        {
            config.DiscordOAuthExchangeUrl = oauthUrl;
            saveConfig();
        }

        var token = config.DiscordAccessToken;
        if (ImGui.InputText("Discord Access Token (auto-rempli)", ref token, 256, ImGuiInputTextFlags.Password))
        {
            config.DiscordAccessToken = token;
            saveConfig();
        }

        ImGui.TextDisabled("Aucun bot ni droit admin requis : utilise uniquement ton client Discord Desktop local.");
        ImGui.Spacing();

        ImGui.Text($"Statut Discord : {discord.Status}");
        if (!string.IsNullOrEmpty(discord.ActiveChannelName))
            ImGui.Text($"Salon vocal : {discord.ActiveChannelName} ({discord.Members.Count} membres)");

        if (ImGui.Button("Connecter à Discord"))
            discord.Connect(config.DiscordClientId, config.DiscordAccessToken, config.DiscordOAuthExchangeUrl);

        ImGui.SameLine();
        if (ImGui.Button("Déconnecter"))
            discord.Disconnect();

        ImGui.Separator();
        ImGui.Text("Apparence de l'overlay");

        var previewMode = overlayWindow.PreviewMode;
        if (ImGui.Checkbox("Mode test (aperçu en jeu sans Discord ni groupe)", ref previewMode))
            overlayWindow.PreviewMode = previewMode;

        if (previewMode)
            ImGui.TextDisabled("Aperçu actif : déplacez et ajustez l'overlay librement. Se désactive au prochain redémarrage.");

        var onlyInParty = config.ShowOverlayOnlyWhenInParty;
        if (ImGui.Checkbox("Afficher uniquement en groupe / raid", ref onlyInParty))
        {
            config.ShowOverlayOnlyWhenInParty = onlyInParty;
            saveConfig();
        }

        var onlySpeaking = config.ShowOnlySpeakingMembers;
        if (ImGui.Checkbox("Afficher uniquement ceux qui parlent", ref onlySpeaking))
        {
            config.ShowOnlySpeakingMembers = onlySpeaking;
            saveConfig();
        }

        var lockPos = config.LockOverlayPosition;
        if (ImGui.Checkbox("Verrouiller la position (clic traversant)", ref lockPos))
        {
            config.LockOverlayPosition = lockPos;
            saveConfig();
        }

        var scale = config.OverlayScale;
        if (ImGui.SliderFloat("Échelle", ref scale, 0.7f, 1.8f, "%.2f"))
        {
            config.OverlayScale = scale;
            saveConfig();
        }

        var opacity = config.OverlayOpacity;
        if (ImGui.SliderFloat("Opacité du fond", ref opacity, 0.0f, 1.0f, "%.2f"))
        {
            config.OverlayOpacity = opacity;
            saveConfig();
        }
    }

    private void DrawMappingTab()
    {
        ImGui.TextWrapped("Associe chaque membre de ton salon vocal Discord à son personnage dans la Party List pour récupérer son job automatiquement.");
        ImGui.Spacing();

        if (ImGui.Button("Copier le mapping"))
        {
            var json = JsonSerializer.Serialize(config.MemberMappings, new JsonSerializerOptions { WriteIndented = true });
            ImGui.SetClipboardText(json);
            mappingStatusMessage = $"{config.MemberMappings.Count} membre(s) copié(s) dans le presse-papiers.";
        }

        ImGui.SameLine();
        if (ImGui.Button("Importer le mapping"))
        {
            try
            {
                var raw = ImGui.GetClipboardText();
                var imported = JsonSerializer.Deserialize<List<StaticMemberMapping>>(raw);
                if (imported != null)
                {
                    config.MemberMappings = imported;
                    saveConfig();
                    mappingStatusMessage = $"{imported.Count} membre(s) importé(s) avec succès.";
                }
                else
                {
                    mappingStatusMessage = "Presse-papiers vide ou format invalide.";
                }
            }
            catch
            {
                mappingStatusMessage = "Impossible de lire le mapping depuis le presse-papiers.";
            }
        }

        if (!string.IsNullOrEmpty(mappingStatusMessage))
            ImGui.TextDisabled(mappingStatusMessage);

        ImGui.Spacing();

        var partyNames = partyList.Select(p => p.Name.TextValue).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct().ToList();

        if (discord.Members.Count == 0)
        {
            ImGui.TextDisabled("Rejoins un salon vocal Discord et connecte-toi dans l'onglet précédent pour voir la liste des membres.");
        }
        else
        {
            foreach (var member in discord.Members.OrderBy(m => m.Username))
            {
                var mapping = config.MemberMappings.FirstOrDefault(m => m.DiscordUserId == member.UserId);
                if (mapping == null)
                {
                    mapping = new StaticMemberMapping
                    {
                        DiscordUserId = member.UserId,
                        DiscordUsername = member.Username,
                    };
                    config.MemberMappings.Add(mapping);
                }

                ImGui.PushID(member.UserId);
                ImGui.Text($"{(member.IsSpeaking ? "●" : "○")} {member.Username}");
                ImGui.SameLine(180);

                ImGui.SetNextItemWidth(160);
                var charName = mapping.CharacterName;
                if (ImGui.BeginCombo("##char", string.IsNullOrEmpty(charName) ? "(choisir...)" : charName))
                {
                    if (ImGui.Selectable("(aucun)"))
                    {
                        mapping.CharacterName = string.Empty;
                        saveConfig();
                    }
                    foreach (var pName in partyNames)
                    {
                        if (ImGui.Selectable(pName, pName == charName))
                        {
                            mapping.CharacterName = pName;
                            saveConfig();
                        }
                    }
                    ImGui.EndCombo();
                }

                ImGui.SameLine();
                ImGui.SetNextItemWidth(120);
                var display = mapping.DisplayName;
                if (ImGui.InputText("##display", ref display, 32))
                {
                    mapping.DisplayName = display;
                    saveConfig();
                }
                ImGui.PopID();
            }
        }
    }
}
