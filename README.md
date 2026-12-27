# PulseBeat

Jeu de rythme **original, gratuit et open source**, avec 3 modes de jeu et des beatmaps
partagées par la communauté. Aucun asset, logo ou code d'osu! n'est utilisé : le nom, le logo
(une onde de pouls sur une tuile sombre), les musiques et les beatmaps sont créés par ce projet.

- **Coeur Rust** (`core/`) : jugement, combo, score, précision, chargement des beatmaps.
  Zéro dépendance, compilé en DLL native `pulsebeat_core.dll` (≈ 145 Ko).
- **Client C#** (`app/`) : jeu Windows (WinForms, rendu GDI+), appel au coeur Rust par P/Invoke.
  Les musiques sont des WAV synthétisés à la volée (kick, hi-hat, mélodie).
- **Installateur Windows** (`installer/`) : `PulseBeat-Setup.exe`, fenêtre sombre avec logo en tuile
  rose, texte « Installation en cours... » et barre de progression verte.
  Installe dans `%LOCALAPPDATA%\Programs\PulseBeat`, crée les raccourcis Bureau et Menu Démarrer,
  s'enregistre dans « Applications et fonctionnalités ». Désinstallation : `PulseBeat-Uninstall.exe`
  (installé avec le jeu) ou `PulseBeat-Setup.exe --uninstall`.
- **Site web** (`docs/`) : page d'accueil en français, modes, beatmaps de la communauté, menu
  « autres plateformes » (Windows 10+, Android 7+, iOS 13.4+, Linux x64, macOS 12+).
  Protégé contre le XSS (CSP stricte, pas de `innerHTML`, liens vérifiés) — voir `SECURITY.md`.
- **Licence MIT** — voir `LICENSE`.

## Les 3 modes de jeu

| Mode | Gameplay | Commandes |
|---|---|---|
| **Pulse!Standard** | Cercles à cliquer en rythme, **sliders** (glissières) et **spinners** (toupies) | Souris : clic gauche sur le cercle quand l'anneau le touche ; maintiens/clique sur les sliders et spinners |
| **Pulse!Catch** | Un panier (personnage) se déplace horizontalement pour attraper les fruits qui tombent en rythme | Souris : bouge à gauche/droite |
| **Pulse!mania** | Notes verticales sur **4 colonnes** (style piano / VSRG) | Clavier : `D` `F` `J` `K` |

Fenêtres de timing : Parfait ±45 ms, Bien ±90 ms, OK ±140 ms. Score avec bonus de combo
(jusqu'à x2 à 100 de combo), précision et rang S/A/B/C/D.

## Jouer

Télécharge `PulseBeat-Setup.exe` depuis les releases GitHub, puis lance l'installateur.

Menu du jeu :
- `Gauche`/`Droite` ou `1` `2` `3` : choisir le mode (ou clic sur les boutons de mode).
- `Haut`/`Bas` : choisir la beatmap (ou clic sur la liste).
- `Entrée`/`Espace` : jouer. `R` : recommencer. `Échap` : menu / quitter.
- `R` dans le menu : recharger les beatmaps de la communauté.

## Beatmaps de la communauté (`.pbmap`)

Dépose un fichier `.pbmap` dans le dossier `Beatmaps` à côté de `PulseBeat.exe` ou dans
`%LOCALAPPDATA%\PulseBeat\Beatmaps`. Il apparaît dans le menu du mode choisi.

Format texte :

```
# commentaire
@mode:standard        # standard, catch ou mania
@title:Starlight Steps
@artist:Communaute PulseBeat
@creator:Demo
@bpm:96               # sert à synthétiser la musique si pas de fichier audio
@length:40            # durée en secondes
@audio:ma_musique.wav # optionnel, WAV dans le même dossier que le .pbmap
# objets : temps_ms,x,y,kind[,fin_ms[,x2,y2]]
2500,0.30,0.35,0
3750,0.45,0.65,1,4375,0.75,0.70
10000,0.50,0.50,2,11875
```

- **Standard** : `kind 0` cercle (`x,y` entre 0 et 1), `kind 1` slider (`fin_ms`, `x2,y2` = fin du
  glissement), `kind 2` spinner (`fin_ms` = fin).
- **Catch** : `temps_ms,x,0,0` — `x` = position horizontale entre 0 et 1.
- **mania** : `temps_ms,colonne,0,0` — `colonne` = 0, 1, 2 ou 3 (`D` `F` `J` `K`).

3 beatmaps d'exemple sont dans `beatmaps/` (`starlight_steps.pbmap`, `fruit_garden.pbmap`,
`piano_rush.pbmap`) et sont installées avec le jeu. Pour partager une beatmap, ouvre une
discussion ou une pull request sur le dépôt GitHub.

## Structure

| Chemin | Rôle |
|---|---|
| `core/` | Coeur Rust (crate `pulsebeat_core`, tests `cargo test`) |
| `app/` | Jeu C# (WinForms) — `PulseBeat.exe`, mode `--selftest` |
| `installer/` | Installateur C# (WinForms) — `PulseBeat-Setup.exe`, modes `--selftest`, `--uninstall` |
| `beatmaps/` | Beatmaps de la communauté livrées avec le jeu (`.pbmap`) |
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
| `pb_game_load(game, ptr, len)` | Charge un beatmap texte (lignes `#` et `@` ignorées) ; renvoie le nombre d'objets ou -1 |
| `pb_game_len` / `pb_game_object` | Lit un objet : `time_ms, end_ms, x, y, x2, y2, kind` (kind 0 objet, 1 slider, 2 spinner) |
| `pb_game_judge(game, delta_ms)` | Juge une frappe : 0 Parfait, 1 Bien, 2 OK, 3 Raté |
| `pb_game_miss(game)` | Compte un objet manqué |
| `pb_game_stats(game, out)` | Score, combo, combo max, compteurs, précision, progression |
| `pb_game_reset(game)` | Remet la partie à zéro |

## Plateformes

Windows 10 ou plus (x64) est disponible. Android, iOS, Linux et macOS sont dans la feuille de
route : le choix de la plateforme sur le site renvoie vers les releases GitHub en attendant.
