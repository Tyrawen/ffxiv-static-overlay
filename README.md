# FF14 Static Voice Overlay

Overlay vocal Discord en jeu pour **Dalamud** (Final Fantasy XIV).

- Affiche en temps réel **qui parle sur Discord** directement en jeu avec l'**icône officielle de son job actuel** (lue depuis la *Party List*) et son **pseudo In-Game**.
- **Aucun bot Discord** ni droit administrateur sur le serveur requis : utilise l'API RPC locale de Discord Desktop.
- **Authentification 1-clic** via un Cloudflare Worker minimal (aucun secret dans le plugin).
- **Fond transparent par défaut**, position verrouillable (clic traversant), échelle réglable et **mode test** intégré.

## Installation dans Dalamud

1. Dans FF14, tape `/xlsettings`.
2. Va dans l'onglet **Experimental** → section **Custom Plugin Repositories**.
3. Ajoute cette URL puis sauvegarde :
   ```text
   https://raw.githubusercontent.com/Tyrawen/ffxiv-static-overlay/main/repo.json
   ```
4. Tape `/xlplugins`, recherche **Static Voice Overlay** et active-le.
5. Tape `/staticoverlay` pour ouvrir la configuration et clique une seule fois sur **Connecter à Discord** → **Autoriser**.

> Pense à désactiver l'overlay Discord natif pour FF14 afin d'éviter d'avoir les deux superposés.
