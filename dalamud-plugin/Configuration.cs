using System.Reflection;
using System.Text.Json;
using Dalamud.Configuration;

namespace StaticCompanion;

[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    // --- Stream Deck local WebSocket ---
    public bool EnableStreamDeckServer { get; set; } = true;
    public int WebSocketPort { get; set; } = 42069;

    // --- Discord Local RPC ---
    // Personal Discord Application Client ID shared across the static (not a secret).
    public const string DefaultDiscordClientId = "1588148269421166764";
    // URL of the deployed Cloudflare Worker that securely exchanges OAuth codes (no secret in the DLL).
    public const string DefaultOAuthExchangeUrl = "https://ffxiv-static-discord-oauth.thyrawen.workers.dev/";

    public bool EnableDiscordOverlay { get; set; } = true;
    public string DiscordClientId { get; set; } = DefaultDiscordClientId;
    public string DiscordOAuthExchangeUrl { get; set; } = DefaultOAuthExchangeUrl;
    public string DiscordAccessToken { get; set; } = string.Empty;
    public bool AutoConnectDiscord { get; set; } = true;

    // --- Overlay Appearance ---
    public bool ShowOverlayOnlyWhenInParty { get; set; } = false;
    public bool ShowOnlySpeakingMembers { get; set; } = false;
    public bool LockOverlayPosition { get; set; } = false;
    public float OverlayScale { get; set; } = 1.0f;
    public float OverlayOpacity { get; set; } = 0.0f;
    public float OverlayIconSize { get; set; } = 26.0f;

    // --- Static Mapping (loaded from embedded static-members.json injected via GitHub Secret at build time) ---
    public static List<StaticMemberMapping> CreateDefaultMembers()
    {
        try
        {
            var asm = Assembly.GetExecutingAssembly();
            using var stream = asm.GetManifestResourceStream("StaticCompanion.static-members.json");
            if (stream == null) return [];

            using var reader = new StreamReader(stream);
            var json = reader.ReadToEnd();
            return JsonSerializer.Deserialize<List<StaticMemberMapping>>(json) ?? [];
        }
        catch
        {
            return [];
        }
    }

    [Newtonsoft.Json.JsonProperty(ObjectCreationHandling = Newtonsoft.Json.ObjectCreationHandling.Replace)]
    public List<StaticMemberMapping> MemberMappings { get; set; } = CreateDefaultMembers();
}

[Serializable]
public sealed class StaticMemberMapping
{
    public string DiscordUserId { get; set; } = string.Empty;
    public string DiscordUsername { get; set; } = string.Empty;
    public string CharacterName { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string ExpectedRole { get; set; } = string.Empty;
}
