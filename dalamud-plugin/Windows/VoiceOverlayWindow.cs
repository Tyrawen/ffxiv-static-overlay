using System.Numerics;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using Dalamud.Bindings.ImGui;
using StaticCompanion.Discord;
using StaticCompanion.Services;

namespace StaticCompanion.Windows;

public sealed class VoiceOverlayWindow : Window
{
    private readonly Configuration config;
    private readonly DiscordRpcClient discord;
    private readonly IPartyList partyList;
    private readonly IClientState clientState;
    private readonly IObjectTable objectTable;
    private readonly ITextureProvider textureProvider;

    public bool PreviewMode { get; set; }

    private sealed record DisplayEntry(string DisplayName, uint ClassJobId, bool IsSpeaking);

    public VoiceOverlayWindow(
        Configuration config,
        DiscordRpcClient discord,
        IPartyList partyList,
        IClientState clientState,
        IObjectTable objectTable,
        ITextureProvider textureProvider)
        : base("Static Companion Voice Overlay##StaticCompanionVoiceOverlay",
            ImGuiWindowFlags.NoTitleBar |
            ImGuiWindowFlags.NoScrollbar |
            ImGuiWindowFlags.AlwaysAutoResize |
            ImGuiWindowFlags.NoFocusOnAppearing |
            ImGuiWindowFlags.NoNav)
    {
        this.config = config;
        this.discord = discord;
        this.partyList = partyList;
        this.clientState = clientState;
        this.objectTable = objectTable;
        this.textureProvider = textureProvider;

        RespectCloseHotkey = false;
        IsOpen = config.EnableDiscordOverlay;
    }

    public override void PreDraw()
    {
        Flags = ImGuiWindowFlags.NoTitleBar |
                ImGuiWindowFlags.NoScrollbar |
                ImGuiWindowFlags.AlwaysAutoResize |
                ImGuiWindowFlags.NoFocusOnAppearing |
                ImGuiWindowFlags.NoNav;

        if (config.LockOverlayPosition)
            Flags |= ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoInputs;

        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, 10f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(6f, 6f));
        ImGui.PushStyleColor(ImGuiCol.WindowBg, new Vector4(0.08f, 0.10f, 0.14f, config.OverlayOpacity));
        ImGui.PushStyleColor(ImGuiCol.Border, new Vector4(0.25f, 0.30f, 0.40f, config.OverlayOpacity * 0.50f));
    }

    public override void PostDraw()
    {
        ImGui.PopStyleColor(2);
        ImGui.PopStyleVar(2);
    }

    public override bool DrawConditions()
    {
        if (!clientState.IsLoggedIn) return false;
        if (PreviewMode) return true;
        if (!config.EnableDiscordOverlay) return false;
        if (config.ShowOverlayOnlyWhenInParty && partyList.Length <= 1) return false;
        return discord.Members.Count > 0;
    }

    private List<DisplayEntry> BuildEntries()
    {
        if (PreviewMode)
        {
            var source = config.MemberMappings.Count > 0
                ? config.MemberMappings
                :
                [
                    new StaticMemberMapping { DisplayName = "Tank (exemple)", ExpectedRole = "Tank" },
                    new StaticMemberMapping { DisplayName = "Healer (exemple)", ExpectedRole = "Healer" },
                    new StaticMemberMapping { DisplayName = "Melee (exemple)", ExpectedRole = "Melee" },
                    new StaticMemberMapping { DisplayName = "Caster (exemple)", ExpectedRole = "Caster" },
                ];

            var list = new List<DisplayEntry>(source.Count);
            for (var i = 0; i < source.Count; i++)
            {
                var m = source[i];
                var name = !string.IsNullOrWhiteSpace(m.DisplayName)
                    ? m.DisplayName
                    : (!string.IsNullOrWhiteSpace(m.CharacterName)
                        ? m.CharacterName
                        : (!string.IsNullOrWhiteSpace(m.DiscordUsername) ? m.DiscordUsername : $"Membre {i + 1}"));

                var jobId = m.ExpectedRole.Trim().ToLowerInvariant() switch
                {
                    "tank" => 19u,   // PLD
                    "healer" => 33u, // AST
                    "melee" or "mele" => 34u, // SAM
                    "ranged" or "ranger" => 38u, // DNC
                    "caster" => 42u, // PCT
                    _ => 19u,
                };

                list.Add(new DisplayEntry(name, jobId, IsSpeaking: i < 2));
            }
            return list;
        }

        var entries = new List<DisplayEntry>(discord.Members.Count);
        foreach (var member in discord.Members.OrderByDescending(m => m.IsSpeaking).ThenBy(m => m.Username))
        {
            if (config.ShowOnlySpeakingMembers && !member.IsSpeaking)
                continue;

            var mapping = config.MemberMappings.FirstOrDefault(m => m.DiscordUserId == member.UserId);
            var displayName = !string.IsNullOrWhiteSpace(mapping?.DisplayName)
                ? mapping!.DisplayName
                : (!string.IsNullOrWhiteSpace(mapping?.CharacterName) ? mapping!.CharacterName : member.Username);

            uint classJobId = 0;
            if (mapping != null && !string.IsNullOrWhiteSpace(mapping.CharacterName))
            {
                var localPlayer = objectTable.LocalPlayer;
                if (localPlayer != null && string.Equals(localPlayer.Name.TextValue, mapping.CharacterName, StringComparison.OrdinalIgnoreCase))
                {
                    classJobId = localPlayer.ClassJob.RowId;
                }
                else
                {
                    var partyMember = partyList.FirstOrDefault(p =>
                        string.Equals(p.Name.TextValue, mapping.CharacterName, StringComparison.OrdinalIgnoreCase));
                    if (partyMember != null)
                        classJobId = partyMember.ClassJob.RowId;
                }
            }

            entries.Add(new DisplayEntry(displayName, classJobId, member.IsSpeaking));
        }

        return entries;
    }

    public override void Draw()
    {
        ImGui.SetWindowFontScale(config.OverlayScale);

        var iconSize = config.OverlayIconSize * config.OverlayScale;
        var drawList = ImGui.GetWindowDrawList();
        var entries = BuildEntries();
        var anyDrawn = false;

        foreach (var entry in entries)
        {
            if (PreviewMode && config.ShowOnlySpeakingMembers && !entry.IsSpeaking)
                continue;

            anyDrawn = true;
            var displayName = entry.DisplayName;
            var classJobId = entry.ClassJobId;
            var isSpeaking = entry.IsSpeaking;

            var role = JobCatalog.GetRoleFromClassJobId(classJobId);
            var roleColor = JobCatalog.GetRoleColor(role);
            var bgColor = isSpeaking
                ? new Vector4(roleColor.X * 0.25f, roleColor.Y * 0.25f, roleColor.Z * 0.25f, 0.90f)
                : new Vector4(0.14f, 0.17f, 0.22f, 0.65f);
            var borderColor = isSpeaking
                ? new Vector4(0.26f, 0.71f, 0.51f, 1.0f) // Bright speaking ring
                : new Vector4(0.30f, 0.35f, 0.42f, 0.35f);

            var pillWidth = Math.Max(175f * config.OverlayScale, iconSize + ImGui.CalcTextSize(displayName).X + 46f * config.OverlayScale);
            var pillHeight = iconSize + 10f * config.OverlayScale;

            var start = ImGui.GetCursorScreenPos();
            var end = new Vector2(start.X + pillWidth, start.Y + pillHeight);

            drawList.AddRectFilled(start, end, ImGui.ColorConvertFloat4ToU32(bgColor), pillHeight * 0.5f);
            drawList.AddRect(start, end, ImGui.ColorConvertFloat4ToU32(borderColor), pillHeight * 0.5f, ImDrawFlags.None, isSpeaking ? 2.0f : 1.0f);

            // Job icon
            var iconPos = new Vector2(start.X + 8f * config.OverlayScale, start.Y + 5f * config.OverlayScale);
            var iconId = JobCatalog.GetIconId(classJobId);
            if (iconId > 0)
            {
                var tex = textureProvider.GetFromGameIcon(new GameIconLookup(iconId));
                if (tex.TryGetWrap(out var wrap, out _))
                {
                    var tint = isSpeaking ? Vector4.One : new Vector4(0.75f, 0.75f, 0.75f, 0.75f);
                    drawList.AddImage(wrap.Handle, iconPos, iconPos + new Vector2(iconSize, iconSize), Vector2.Zero, Vector2.One, ImGui.ColorConvertFloat4ToU32(tint));
                }
            }

            // Player name
            var textPos = new Vector2(iconPos.X + iconSize + 8f * config.OverlayScale, start.Y + (pillHeight - ImGui.GetTextLineHeight()) * 0.5f);
            var textColor = isSpeaking ? new Vector4(1f, 1f, 1f, 1f) : new Vector4(0.72f, 0.76f, 0.82f, 0.85f);
            drawList.AddText(textPos, ImGui.ColorConvertFloat4ToU32(textColor), displayName);

            // Speaking dot indicator on right
            if (isSpeaking)
            {
                var dotCenter = new Vector2(end.X - 14f * config.OverlayScale, start.Y + pillHeight * 0.5f);
                drawList.AddCircleFilled(dotCenter, 4.5f * config.OverlayScale, ImGui.ColorConvertFloat4ToU32(new Vector4(0.26f, 0.85f, 0.55f, 1.0f)));
            }

            ImGui.Dummy(new Vector2(pillWidth, pillHeight + 4f * config.OverlayScale));
        }

        if (!anyDrawn)
            ImGui.TextDisabled("Personne ne parle");

        ImGui.SetWindowFontScale(1.0f);
    }
}
