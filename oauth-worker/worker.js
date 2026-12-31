/**
 * Minimal Cloudflare Worker to securely exchange a Discord local RPC OAuth2 `code`
 * for an `access_token` without exposing `DISCORD_CLIENT_SECRET` inside the Dalamud plugin.
 *
 * Required Worker variables / secrets:
 * - DISCORD_CLIENT_ID     (plain var, e.g. "1588148269421166764")
 * - DISCORD_CLIENT_SECRET (secret, set via `wrangler secret put DISCORD_CLIENT_SECRET`)
 */
export default {
  async fetch(request, env) {
    if (request.method === "OPTIONS") {
      return new Response(null, {
        status: 204,
        headers: {
          "Access-Control-Allow-Origin": "*",
          "Access-Control-Allow-Methods": "POST, OPTIONS",
          "Access-Control-Allow-Headers": "Content-Type",
        },
      });
    }

    if (request.method !== "POST") {
      return new Response(JSON.stringify({ error: "Method not allowed" }), {
        status: 405,
        headers: { "Content-Type": "application/json" },
      });
    }

    let body;
    try {
      body = await request.json();
    } catch {
      return new Response(JSON.stringify({ error: "Invalid JSON body" }), {
        status: 400,
        headers: { "Content-Type": "application/json" },
      });
    }

    const code = typeof body?.code === "string" ? body.code.trim() : "";
    if (!code) {
      return new Response(JSON.stringify({ error: "Missing authorization code" }), {
        status: 400,
        headers: { "Content-Type": "application/json" },
      });
    }

    const form = new URLSearchParams({
      client_id: env.DISCORD_CLIENT_ID,
      client_secret: env.DISCORD_CLIENT_SECRET,
      grant_type: "authorization_code",
      code,
      redirect_uri: "http://127.0.0.1",
    });

    const discordRes = await fetch("https://discord.com/api/oauth2/token", {
      method: "POST",
      headers: { "Content-Type": "application/x-www-form-urlencoded" },
      body: form.toString(),
    });

    const data = await discordRes.json();
    if (!discordRes.ok || !data?.access_token) {
      return new Response(JSON.stringify({ error: "Discord token exchange failed", details: data }), {
        status: discordRes.status || 502,
        headers: { "Content-Type": "application/json" },
      });
    }

    return new Response(
      JSON.stringify({
        access_token: data.access_token,
        expires_in: data.expires_in,
      }),
      {
        status: 200,
        headers: { "Content-Type": "application/json" },
      }
    );
  },
};
