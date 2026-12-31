# Mini Cloudflare Worker (Auth Discord 1-clic)

Permet à toute ta static de cliquer une seule fois sur **« Autoriser »** dans Discord, sans jamais exposer ton `DISCORD_CLIENT_SECRET` dans le plugin `.dll` et sans que tes mates n'aient de compte Cloudflare.

## Déploiement (1 seule fois, gratuit)

1. Installe Wrangler (ou utilise le tableau de bord Cloudflare en collant `worker.js`) :
   ```powershell
   npx wrangler login
   cd oauth-worker
   npx wrangler secret put DISCORD_CLIENT_SECRET
   npx wrangler deploy
   ```
2. Copie l'URL obtenue (ex. `https://ffxiv-static-discord-oauth.<ton-sous-domaine>.workers.dev`).
3. Colle-la dans `dalamud-plugin/Configuration.cs` dans la constante `DefaultOAuthExchangeUrl`.
4. Recompile `StaticVoiceOverlay.dll` (et `StaticCompanion.dll`).

C'est tout : sur le Discord Developer Portal, vérifie simplement que `http://127.0.0.1` est bien dans **OAuth2 → Redirects**.
