using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using Dalamud.Plugin.Services;

namespace StaticCompanion.Discord;

public sealed record VoiceMember(string UserId, string Username, bool IsSpeaking);

/// <summary>
/// Connects to the local Discord Desktop client via named pipe (\\.\pipe\discord-ipc-0..9).
/// Requires NO server admin rights and NO Discord bot — works on any voice channel you join.
/// </summary>
public sealed class DiscordRpcClient : IDisposable
{
    private const int OpHandshake = 0;
    private const int OpFrame = 1;
    private const int OpClose = 2;
    private const int OpPing = 3;
    private const int OpPong = 4;

    private readonly IPluginLog log;
    private readonly Action<string>? onTokenReceived;
    private readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(15) };
    private readonly ConcurrentDictionary<string, VoiceMember> voiceMembers = new();
    private readonly SemaphoreSlim sendLock = new(1, 1);

    private NamedPipeClientStream? pipe;
    private CancellationTokenSource? cts;
    private Task? readLoop;
    private string? activeChannelId;
    private string clientId = string.Empty;
    private string oauthExchangeUrl = string.Empty;
    private string accessToken = string.Empty;

    public string Status { get; private set; } = "Déconnecté";
    public bool IsConnected => pipe is { IsConnected: true };
    public string? ActiveChannelName { get; private set; }

    public IReadOnlyCollection<VoiceMember> Members => voiceMembers.Values.ToArray();

    public DiscordRpcClient(IPluginLog log, Action<string>? onTokenReceived = null)
    {
        this.log = log;
        this.onTokenReceived = onTokenReceived;
    }

    public void Connect(string discordClientId, string discordAccessToken, string discordOAuthExchangeUrl = "")
    {
        Disconnect();

        if (string.IsNullOrWhiteSpace(discordClientId))
        {
            Status = "Client ID manquant";
            return;
        }

        clientId = discordClientId.Trim();
        accessToken = discordAccessToken.Trim();
        oauthExchangeUrl = discordOAuthExchangeUrl.Trim();
        cts = new CancellationTokenSource();
        Status = "Connexion en cours...";

        _ = Task.Run(() => ConnectInternalAsync(cts.Token));
    }

    public void Disconnect()
    {
        try
        {
            cts?.Cancel();
        }
        catch { /* ignore */ }

        try
        {
            pipe?.Dispose();
        }
        catch { /* ignore */ }

        pipe = null;
        cts?.Dispose();
        cts = null;
        readLoop = null;
        activeChannelId = null;
        ActiveChannelName = null;
        voiceMembers.Clear();
        Status = "Déconnecté";
    }

    private async Task ConnectInternalAsync(CancellationToken token)
    {
        NamedPipeClientStream? connectedPipe = null;
        for (var i = 0; i < 10; i++)
        {
            try
            {
                var candidate = new NamedPipeClientStream(".", $"discord-ipc-{i}", PipeDirection.InOut, PipeOptions.Asynchronous);
                await candidate.ConnectAsync(800, token);
                connectedPipe = candidate;
                break;
            }
            catch
            {
                // Try next IPC slot.
            }
        }

        if (connectedPipe == null)
        {
            Status = "Discord Desktop introuvable";
            log.Warning("[Discord] Could not find discord-ipc-0..9 pipe. Is Discord running?");
            return;
        }

        pipe = connectedPipe;
        Status = "Connecté (authentification...)";

        await SendFrameAsync(OpHandshake, new
        {
            v = 1,
            client_id = clientId,
        }, token);

        readLoop = Task.Run(() => ReadLoopAsync(token), token);
    }

    private async Task ReadLoopAsync(CancellationToken token)
    {
        var header = new byte[8];
        try
        {
            while (pipe is { IsConnected: true } && !token.IsCancellationRequested)
            {
                if (!await ReadExactAsync(pipe, header, token))
                    break;

                var opcode = BitConverter.ToInt32(header, 0);
                var length = BitConverter.ToInt32(header, 4);
                if (length <= 0 || length > 10 * 1024 * 1024)
                    break;

                var payloadBytes = new byte[length];
                if (!await ReadExactAsync(pipe, payloadBytes, token))
                    break;

                var payload = Encoding.UTF8.GetString(payloadBytes);

                if (opcode == OpPing)
                {
                    await SendRawFrameAsync(OpPong, payloadBytes, token);
                    continue;
                }

                if (opcode == OpClose)
                    break;

                if (opcode == OpFrame)
                    await HandleMessageAsync(payload, token);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            log.Warning(ex, "[Discord] IPC read loop ended");
        }
        finally
        {
            Status = "Déconnecté";
            voiceMembers.Clear();
        }
    }

    private async Task HandleMessageAsync(string json, CancellationToken token)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var cmd = root.TryGetProperty("cmd", out var cmdEl) ? cmdEl.GetString() : null;
        var evt = root.TryGetProperty("evt", out var evtEl) ? evtEl.GetString() : null;

        if (evt == "READY")
        {
            if (!string.IsNullOrWhiteSpace(accessToken))
            {
                await SendFrameAsync(OpFrame, new
                {
                    cmd = "AUTHENTICATE",
                    args = new { access_token = accessToken },
                    nonce = Guid.NewGuid().ToString(),
                }, token);
            }
            else if (!string.IsNullOrWhiteSpace(oauthExchangeUrl))
            {
                Status = "En attente d'autorisation dans Discord...";
                await SendFrameAsync(OpFrame, new
                {
                    cmd = "AUTHORIZE",
                    args = new
                    {
                        client_id = clientId,
                        scopes = new[] { "rpc", "rpc.voice.read" },
                    },
                    nonce = Guid.NewGuid().ToString(),
                }, token);
            }
            else
            {
                Status = "Token OAuth ou URL Worker requis";
                log.Information("[Discord] READY received. Configure DiscordOAuthExchangeUrl or DiscordAccessToken.");
            }
            return;
        }

        if (cmd == "AUTHORIZE")
        {
            if (evt == "ERROR")
            {
                Status = "Autorisation Discord refusée";
                return;
            }

            if (root.TryGetProperty("data", out var authData) && authData.TryGetProperty("code", out var codeEl))
            {
                var code = codeEl.GetString();
                if (!string.IsNullOrWhiteSpace(code))
                {
                    var exchanged = await ExchangeCodeForTokenAsync(code, token);
                    if (!string.IsNullOrWhiteSpace(exchanged))
                    {
                        accessToken = exchanged;
                        onTokenReceived?.Invoke(exchanged);
                        await SendFrameAsync(OpFrame, new
                        {
                            cmd = "AUTHENTICATE",
                            args = new { access_token = accessToken },
                            nonce = Guid.NewGuid().ToString(),
                        }, token);
                    }
                }
            }
            return;
        }

        if (cmd == "AUTHENTICATE")
        {
            if (evt == "ERROR")
            {
                // Saved token may have expired or been revoked — clear it so next connect re-authorizes cleanly.
                accessToken = string.Empty;
                onTokenReceived?.Invoke(string.Empty);
                Status = "Token expiré, reconnectez-vous";
                return;
            }

            Status = "Connecté";
            await SendFrameAsync(OpFrame, new
            {
                cmd = "SUBSCRIBE",
                evt = "VOICE_CHANNEL_SELECT",
                nonce = Guid.NewGuid().ToString(),
            }, token);

            await RequestSelectedVoiceChannelAsync(token);
            return;
        }

        if (cmd == "GET_SELECTED_VOICE_CHANNEL" && root.TryGetProperty("data", out var chData))
        {
            await UpdateVoiceChannelAsync(chData, token);
            return;
        }

        if (evt == "VOICE_CHANNEL_SELECT")
        {
            await RequestSelectedVoiceChannelAsync(token);
            return;
        }

        if (evt == "SPEAKING_START" && root.TryGetProperty("data", out var startData))
        {
            var userId = startData.TryGetProperty("user_id", out var u) ? u.GetString() : null;
            if (userId != null && voiceMembers.TryGetValue(userId, out var existing))
                voiceMembers[userId] = existing with { IsSpeaking = true };
            return;
        }

        if (evt == "SPEAKING_STOP" && root.TryGetProperty("data", out var stopData))
        {
            var userId = stopData.TryGetProperty("user_id", out var u) ? u.GetString() : null;
            if (userId != null && voiceMembers.TryGetValue(userId, out var existing))
                voiceMembers[userId] = existing with { IsSpeaking = false };
            return;
        }

        if ((evt == "VOICE_STATE_CREATE" || evt == "VOICE_STATE_UPDATE") && root.TryGetProperty("data", out var stateData))
        {
            UpsertVoiceState(stateData);
            return;
        }

        if (evt == "VOICE_STATE_DELETE" && root.TryGetProperty("data", out var delData))
        {
            if (delData.TryGetProperty("user", out var u) && u.TryGetProperty("id", out var idEl))
            {
                var uid = idEl.GetString();
                if (uid != null) voiceMembers.TryRemove(uid, out _);
            }
        }
    }

    private async Task RequestSelectedVoiceChannelAsync(CancellationToken token)
    {
        await SendFrameAsync(OpFrame, new
        {
            cmd = "GET_SELECTED_VOICE_CHANNEL",
            args = new { },
            nonce = Guid.NewGuid().ToString(),
        }, token);
    }

    private async Task UpdateVoiceChannelAsync(JsonElement data, CancellationToken token)
    {
        if (data.ValueKind != JsonValueKind.Object || !data.TryGetProperty("id", out var idEl) || idEl.ValueKind != JsonValueKind.String)
        {
            await UnsubscribeChannelEventsAsync(token);
            activeChannelId = null;
            ActiveChannelName = null;
            voiceMembers.Clear();
            return;
        }

        var newChannelId = idEl.GetString();
        ActiveChannelName = data.TryGetProperty("name", out var nEl) ? nEl.GetString() : "Salon vocal";

        if (activeChannelId != newChannelId)
        {
            await UnsubscribeChannelEventsAsync(token);
            activeChannelId = newChannelId;
            await SubscribeChannelEventsAsync(activeChannelId!, token);
        }

        voiceMembers.Clear();
        if (data.TryGetProperty("voice_states", out var states) && states.ValueKind == JsonValueKind.Array)
        {
            foreach (var vs in states.EnumerateArray())
                UpsertVoiceState(vs);
        }
    }

    private void UpsertVoiceState(JsonElement vs)
    {
        if (!vs.TryGetProperty("user", out var user)) return;
        var uid = user.TryGetProperty("id", out var idEl) ? idEl.GetString() : null;
        if (string.IsNullOrEmpty(uid)) return;

        var nick = vs.TryGetProperty("nick", out var nickEl) && nickEl.ValueKind == JsonValueKind.String ? nickEl.GetString() : null;
        var username = user.TryGetProperty("global_name", out var gnEl) && gnEl.ValueKind == JsonValueKind.String
            ? gnEl.GetString()
            : user.TryGetProperty("username", out var unEl) ? unEl.GetString() : uid;

        var label = !string.IsNullOrWhiteSpace(nick) ? nick! : (username ?? uid);
        var speaking = voiceMembers.TryGetValue(uid, out var old) && old.IsSpeaking;
        voiceMembers[uid] = new VoiceMember(uid, label, speaking);
    }

    private async Task SubscribeChannelEventsAsync(string channelId, CancellationToken token)
    {
        string[] events = ["SPEAKING_START", "SPEAKING_STOP", "VOICE_STATE_CREATE", "VOICE_STATE_UPDATE", "VOICE_STATE_DELETE"];
        foreach (var ev in events)
        {
            await SendFrameAsync(OpFrame, new
            {
                cmd = "SUBSCRIBE",
                evt = ev,
                args = new { channel_id = channelId },
                nonce = Guid.NewGuid().ToString(),
            }, token);
        }
    }

    private async Task UnsubscribeChannelEventsAsync(CancellationToken token)
    {
        if (string.IsNullOrEmpty(activeChannelId)) return;
        string[] events = ["SPEAKING_START", "SPEAKING_STOP", "VOICE_STATE_CREATE", "VOICE_STATE_UPDATE", "VOICE_STATE_DELETE"];
        foreach (var ev in events)
        {
            await SendFrameAsync(OpFrame, new
            {
                cmd = "UNSUBSCRIBE",
                evt = ev,
                args = new { channel_id = activeChannelId },
                nonce = Guid.NewGuid().ToString(),
            }, token);
        }
    }

    private Task SendFrameAsync(int opcode, object payload, CancellationToken token)
    {
        var json = JsonSerializer.Serialize(payload);
        var bytes = Encoding.UTF8.GetBytes(json);
        return SendRawFrameAsync(opcode, bytes, token);
    }

    private async Task SendRawFrameAsync(int opcode, byte[] payload, CancellationToken token)
    {
        if (pipe is not { IsConnected: true }) return;

        await sendLock.WaitAsync(token);
        try
        {
            var header = new byte[8];
            BitConverter.TryWriteBytes(header.AsSpan(0, 4), opcode);
            BitConverter.TryWriteBytes(header.AsSpan(4, 4), payload.Length);
            await pipe.WriteAsync(header, token);
            await pipe.WriteAsync(payload, token);
            await pipe.FlushAsync(token);
        }
        finally
        {
            sendLock.Release();
        }
    }

    private static async Task<bool> ReadExactAsync(Stream stream, byte[] buffer, CancellationToken token)
    {
        var offset = 0;
        while (offset < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(offset), token);
            if (read == 0) return false;
            offset += read;
        }
        return true;
    }

    private async Task<string?> ExchangeCodeForTokenAsync(string code, CancellationToken token)
    {
        try
        {
            Status = "Finalisation de la connexion Discord...";
            var body = JsonSerializer.Serialize(new { code });
            using var content = new StringContent(body, Encoding.UTF8, "application/json");
            using var res = await http.PostAsync(oauthExchangeUrl, content, token);
            var json = await res.Content.ReadAsStringAsync(token);

            if (!res.IsSuccessStatusCode)
            {
                log.Warning($"[Discord] OAuth exchange failed ({res.StatusCode}): {json}");
                Status = "Échec de l'échange OAuth";
                return null;
            }

            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.TryGetProperty("access_token", out var tokEl) ? tokEl.GetString() : null;
        }
        catch (Exception ex)
        {
            log.Error(ex, "[Discord] OAuth exchange error");
            Status = "Erreur de connexion au Worker OAuth";
            return null;
        }
    }

    public void Dispose()
    {
        Disconnect();
        sendLock.Dispose();
        http.Dispose();
    }
}
