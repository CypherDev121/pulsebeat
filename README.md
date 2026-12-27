# PulseBeat

Jeu de rythme **original, gratuit et open source**, inspiré du genre « clique sur les cercles ».
Aucun asset, logo ou code d'osu! n'est utilisé : le nom, le logo « PB! », les musiques et les
beatmaps sont créés par ce projet.

- **Coeur Rust** (`core/`) : jugement, combo, score, précision, chargement des beatmaps.
  Zéro dépendance, compilé en DLL native `pulsebeat_core.dll` (≈ 145 Ko).
- **Client C#** (`app/`) : jeu Windows (WinForms, rendu GDI+), appel au coeur Rust par P/Invoke.
  Deux pistes originales générées à la volée (beatmap + WAV synthétisé).
- **Installateur Windows** (`installer/`) : `PulseBeat-Setup.exe`, fenêtre sombre avec logo rond
  rose, texte « Installation en cours... » et barre de progression verte.
  Installe dans `%LOCALAPPDATA%\Programs\PulseBeat`, crée les raccourcis Bureau et Menu Démarrer,
  s'enregistre dans « Applications et fonctionnalités ». Désinstallation :
  `PulseBeat.exe --uninstall` (ou `PulseBeat-Setup.exe --uninstall`).
- **Site web** (`docs/`) : page d'accueil en français, menu « autres plateformes » avec
  Windows 10+, Android 7+, iOS 13.4+, Linux x64, macOS 12+ (Apple Silicon / Intel).
  Protégé contre le XSS (CSP stricte, pas de `innerHTML`, liens vérifiés) — voir `SECURITY.md`.
- **Licence MIT** — voir `LICENSE`.

## Jouer

Télécharge `PulseBeat-Setup.exe` depuis les releases GitHub, puis lance l'installateur.
Dans le jeu : `Entrée`/`Espace` lance la piste, **clic gauche** sur le cercle quand l'anneau
touche le cercle, `R` recommence, `Échap` revient au menu.
Fenêtres de timing : Parfait ±45 ms, Bien ±90 ms, OK ±140 ms.

## Structure

| Chemin | Rôle |
|---|---|
| `core/` | Coeur Rust (crate `pulsebeat_core`, tests `cargo test`) |
| `app/` | Jeu C# (WinForms) — `PulseBeat.exe`, mode `--selftest` |
| `installer/` | Installateur C# (WinForms) — `PulseBeat-Setup.exe`, modes `--selftest`, `--uninstall` |
| `docs/` | Site vitrine statique (HTML/CSS/JS minifiés) |
| `build.ps1` | Construit tout : Rust, jeu, archive, installateur |
| `SECURITY.md` | Mesures anti-XSS et politique de sécurité |

## Construire

Prérequis : Rust (stable, cible `x86_64-pc-windows-msvc`), .NET SDK 11 avec le pack Windows
Desktop.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1
```

Résultat : `dist\PulseBeat-Setup.exe` (installateur autonome, sans .NET à installer) et
`dist\PulseBeat-win-x64.zip`.

## API du coeur Rust

| Fonction C | Rôle |
|---|---|
| `pb_game_new` / `pb_game_free` | Crée / libère une partie |
| `pb_game_load(game, ptr, len)` | Charge un beatmap texte `temps_ms,x,y` (lignes `#` ignorées) ; renvoie le nombre de notes ou -1 |
| `pb_game_len` / `pb_game_note` | Lit les notes (temps, x, y normalisés) |
| `pb_game_judge(game, delta_ms)` | Juge une frappe : 0 Parfait, 1 Bien, 2 OK, 3 Raté |
| `pb_game_miss(game)` | Compte une note manquée |
| `pb_game_stats(game, out)` | Score, combo, combo max, compteurs, précision, progression |
| `pb_game_reset(game)` | Remet la partie à zéro |

## Plateformes

Windows 10 ou plus (x64) est disponible. Android, iOS, Linux et macOS sont dans la feuille de
route : le choix de la plateforme sur le site renvoie vers les releases GitHub en attendant.
