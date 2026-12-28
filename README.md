# PulseBeat

**Original, free and open source** rhythm game with 3 game modes and community beatmaps.
No osu! asset, logo or code is used: the name, the logo (a pulse wave on a dark tile), the
music and the beatmaps are made by this project.

- **Rust core** (`core/`): judgement, combo, score, accuracy, beatmap loading.
  Zero dependencies, compiled into the native DLL `pulsebeat_core.dll` (~145 KB).
- **C# client** (`app/`): Windows game (WinForms, GDI+ rendering), calls the Rust core by P/Invoke.
  The music is WAV synthesized on the fly (kick, hi-hat, melody).
- **Windows installer** (`installer/`): `PulseBeat-Setup.exe`, dark window with the tile logo,
  "Now installing..." text and a green progress bar.
  Installs into `%LOCALAPPDATA%\Programs\PulseBeat`, creates Desktop and Start Menu shortcuts,
  registers in "Apps and features". Uninstall: `PulseBeat-Uninstall.exe` (installed with the
  game) or `PulseBeat-Setup.exe --uninstall`.
- **Website** (`docs/`): English by default with 16 languages, game modes, community beatmaps,
  "other platforms" menu (Windows 10+, Android 7+, iOS 13.4+, Linux x64, macOS 12+).
  XSS protection (strict CSP, no `innerHTML`, checked links) — see `SECURITY.md`.
- **MIT license** — see `LICENSE`.

## The 3 game modes

| Mode | Gameplay | Controls |
|---|---|---|
| **Pulse!Standard** | Click circles on the beat, **sliders** and **spinners** | Mouse: left click on the circle when the ring reaches it; hold/click sliders and spinners |
| **Pulse!Catch** | A basket (character) moves left and right to catch fruits falling on the beat | Mouse: move left/right |
| **Pulse!mania** | Vertical notes on **4 columns** (piano / VSRG style) | Keyboard: `D` `F` `J` `K` |

Timing windows: Perfect ±45 ms, Good ±90 ms, OK ±140 ms. Score with combo bonus
(up to x2 at 100 combo), accuracy and rank S/A/B/C/D.

## Play

Download `PulseBeat-Setup.exe` from the GitHub releases, then run the installer.

Game menu:
- `Left`/`Right` or `1` `2` `3`: pick the mode (or click the mode buttons).
- `Up`/`Down`: pick the beatmap (or click the list).
- `Enter`/`Space`: play. `R`: restart. `Esc`: menu / quit.
- `R` in the menu: reload community beatmaps.

## Community beatmaps (`.pbmap`)

Put a `.pbmap` file in the `Beatmaps` folder next to `PulseBeat.exe` or in
`%LOCALAPPDATA%\PulseBeat\Beatmaps`. It appears in the menu of the selected mode.

Text format:

```
# comment
@mode:standard        # standard, catch or mania
@title:Starlight Steps
@artist:Community PulseBeat
@creator:Demo
@bpm:96               # used to synthesize the music when there is no audio file
@length:40            # duration in seconds
@audio:my_music.wav   # optional, WAV in the same folder as the .pbmap
# objects: time_ms,x,y,kind[,end_ms[,x2,y2]]
2500,0.30,0.35,0
3750,0.45,0.65,1,4375,0.75,0.70
10000,0.50,0.50,2,11875
```

- **Standard**: `kind 0` circle (`x,y` between 0 and 1), `kind 1` slider (`end_ms`, `x2,y2` = end of
  the slide), `kind 2` spinner (`end_ms` = end).
- **Catch**: `time_ms,x,0,0` — `x` = horizontal position between 0 and 1.
- **mania**: `time_ms,column,0,0` — `column` = 0, 1, 2 or 3 (`D` `F` `J` `K`).

3 sample beatmaps are in `beatmaps/` (`starlight_steps.pbmap`, `fruit_garden.pbmap`,
`piano_rush.pbmap`) and are installed with the game. To share a beatmap, open a
discussion or a pull request on the GitHub repository.

## Structure

| Path | Role |
|---|---|
| `core/` | Rust core (crate `pulsebeat_core`, tests `cargo test`) |
| `app/` | C# game (WinForms) — `PulseBeat.exe`, mode `--selftest` |
| `installer/` | C# installer (WinForms) — `PulseBeat-Setup.exe`, modes `--selftest`, `--uninstall` |
| `uninstaller/` | C# uninstaller (`PulseBeat-Uninstall.exe`, compiled with `csc.exe`) |
| `beatmaps/` | Community beatmaps shipped with the game (`.pbmap`) |
| `docs/` | Static website (minified HTML/CSS/JS) |
| `build.ps1` | Builds everything: Rust, game, archive, uninstaller, installer |
| `SECURITY.md` | Anti-XSS measures and security policy |

## Build

Requirements: Rust (stable, target `x86_64-pc-windows-msvc`), .NET SDK 11 with the Windows
Desktop pack.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1
```

Result: `dist\PulseBeat-Setup.exe` (standalone installer, no .NET to install) and
`dist\PulseBeat-win-x64.zip`.

## Rust core API

| C function | Role |
|---|---|
| `pb_game_new` / `pb_game_free` | Create / free a game |
| `pb_game_load(game, ptr, len)` | Load a text beatmap (lines `#` and `@` ignored); returns the object count or -1 |
| `pb_game_len` / `pb_game_object` | Read one object: `time_ms, end_ms, x, y, x2, y2, kind` (kind 0 object, 1 slider, 2 spinner) |
| `pb_game_judge(game, delta_ms)` | Judge a hit: 0 Perfect, 1 Good, 2 OK, 3 Miss |
| `pb_game_miss(game)` | Count a missed object |
| `pb_game_stats(game, out)` | Score, combo, max combo, counters, accuracy, progress |
| `pb_game_reset(game)` | Reset the game |

## Platforms

Windows 10 or later (x64) is available. Android, iOS, Linux and macOS are on the roadmap:
picking a platform on the website links to the GitHub releases in the meantime.
