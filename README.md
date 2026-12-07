# Stutter Profiler

[![Total Downloads](https://img.shields.io/github/downloads/leatherneck6017/TLD-StutterProfiler/total.svg?label=total%20downloads)](https://github.com/leatherneck6017/TLD-StutterProfiler/releases)
[![Latest Downloads](https://img.shields.io/github/downloads/leatherneck6017/TLD-StutterProfiler/latest/total.svg?label=latest%20downloads)](https://github.com/leatherneck6017/TLD-StutterProfiler/releases/latest)

Running a big mod list and getting microstutters that have nothing to do with your FPS? Stutter Profiler is here to help!

Stutter Profiler is a diagnostic mod for The Long Dark. It times every other mod's code each frame, and whenever a frame takes too long it tells you which mod used the time, or whether it was the game or a garbage collection instead. A short message appears on screen when a big stutter happens, and a detailed line goes to the log. It can also time your mods during startup, the main menu and save load, and tell you where a long load is going. Install it while you hunt down a hitch or a slow load, then take it back out.

## Features

- Times every other mod's `OnUpdate`, `OnLateUpdate`, `OnFixedUpdate` and `OnGUI`.
- Times the Update, LateUpdate, FixedUpdate and OnGUI methods of Unity components that mods add to the game.
- Times the Harmony prefixes, postfixes and finalizers that other mods install, so a mod that hooks a busy game method shows up too.
- Time is exclusive: if one mod's code calls into another mod's patch, each mod is only charged for its own part.
- **IN-GAME ALERTS** (off by default): a message on the HUD, like `STUTTER: 142 MS - SOME MOD (ONUPDATE)`, naming the biggest culprit, or `GAME` if mods weren't to blame. It has a cooldown so a burst of stutters shows one message.
- Writes a **SPIKE** line to its own log file for every frame over the log threshold (25 ms by default). About once a minute, the MelonLoader log gets one summary in the same format, covering the spikes in that window (or nothing, if there weren't any). Turn on **INSTANT LOG** and each of those SPIKE lines also goes to the MelonLoader log as it happens.
- Reports .NET and IL2CPP garbage collections that happened during a spike.
- Ignores game-only stalls around loading screens, scene changes, saves and unpausing, frames while the game window isn't focused, and frames over 10 seconds.
- Writes a summary of total time per mod to the Stutter Profiler log file every 60 seconds, and a final one to the MelonLoader log and the file when you quit.
- When the game first reaches the MAIN MENU, one MelonLoader log line reports how long the game took to load since the process started, how many mods were loaded, and seconds per mod (green under 0.3 s/mod, yellow 0.3–0.6, red above 0.6). If LOAD TIMING is on, the line also includes the timed mod-code share. This prints once per session even if LOAD TIMING is off (without that mods-time figure).
- **LOAD TIMING** (on by default) times mods from MelonLoader startup through the main menu and save load, then writes one ranked summary once you're in game. After that, stutter profiling takes over.
- Most settings are on the MOD SETTINGS page. The Melon log spike-summary interval lives in MelonPreferences.

## Before You Report a Mod

Stutter Profiler shows where the time went, not whose fault it is. Plenty of what it catches is normal, so please check a few things before you contact a mod author:

- **One-off spikes are usually fine.** A lot of mods do some setup the first time a menu opens or right after a save loads. If it only happens once, it's probably not a bug.
- **Look at the pattern, not one bad frame.** A mod that keeps showing up, with a high ms/min in the summary, is worth reporting. A single high `worst` usually isn't.
- **A spike with a GC isn't always that mod's fault.** Garbage collection can land in whatever code happens to be running, so the mod at the top of that line may just have been unlucky.
- **Confirm it.** Disable the mod, play the same way for a bit, and see if the stutter actually goes away.
- **Be kind.** If you do report something, attach your Stutter Profiler log file and describe what you were doing. Mod authors make these in their free time, and a clear, friendly report is much more likely to get fixed.

## Settings

Everything is under OPTIONS > MOD SETTINGS > STUTTER PROFILER.

Settings are saved in `Mods/StutterProfiler/StutterProfiler.json`.

| Setting | Default | What it does |
| --- | --- | --- |
| **ENABLED** | On | Master switch for stutter profiling. While off, frames aren't logged and alerts don't show. Load timing still runs if it's on. |
| **LOAD TIMING** | On | Times mods during startup, the main menu and save load, then writes a summary once you're in game. Takes effect on the next game start. |
| **IN-GAME ALERTS** | Off | Shows the on-screen message. Leave it off to use the log only. |
| **ALERT THRESHOLD** | 50 MS | A frame at least this long shows an alert. |
| **ALERT COOLDOWN** | 10 S | Minimum time between alerts. |
| **LOG THRESHOLD** | 25 MS | A frame longer than this writes a SPIKE line to the Stutter Profiler log file. |
| **INSTANT LOG** | Off | When on, each frame over the log threshold also writes its SPIKE line immediately to the MelonLoader log, with the same detail as the Stutter Profiler log file. The once-a-minute Melon summary still runs. |
| **TOP N** | 5 | How many of the biggest time users each SPIKE line lists. |
| **SUMMARY INTERVAL** | 60 S | Time between per-mod summaries in the Stutter Profiler log file. 0 only writes that summary when you quit. |
| **INSTRUMENT HARMONY PATCHES** | On | Also times other mods' Harmony patches. Switching it off only fully takes effect after a restart. |

The alert and log thresholds are separate on purpose: the log catches every small hitch for later, while the on-screen message only interrupts you for the big ones.

ModSettings has no text box, so there is no **SKIPPED MODS** row on the page. To leave a mod untimed (for example if timing it causes a crash), edit `Mods\StutterProfiler\StutterProfiler.json` and set `skippedMods` to a comma-separated list of mod names as they appear in the MelonLoader log or a SPIKE line:

```
"skippedMods": "ExtraGraphicsSettings, Some Other Mod"
```

The name is not case sensitive. An empty string times every mod. The field is kept when you confirm other settings on the MOD SETTINGS page. Changes take full effect after a restart. Stutter Profiler logs a line for each skipped mod, and another if a name in the list doesn't match any loaded mod.

LOAD TIMING is also written to `UserData\MelonPreferences.cfg` under `[StutterProfiler]`, because it has to be read before the MOD SETTINGS page exists. Confirming the page keeps the two in sync. The same section has `SpikeLogInterval` (default `60`): seconds between MelonLoader log summaries of spikes. Set it to `0` if you don't want those summaries in the Melon log. Per-spike lines still go to the Stutter Profiler log file either way. **INSTANT LOG** is a separate MOD SETTINGS option (off by default) that also writes each SPIKE line to the Melon log as it happens, without changing SpikeLogInterval. The prefs are saved as soon as the mod loads, so they are there even if you kill the game later.

## Reading the Log

Every spike is written to `UserData\StutterProfiler\log-<date>-<time>.txt` (one file per game launch, every line timestamped). The MelonLoader log (`MelonLoader\Latest.log`) only gets one summary about every SpikeLogInterval seconds (60 by default), in the same format as a SPIKE line, covering the spikes in that window. If there were no spikes, it prints nothing. With **INSTANT LOG** on, each SPIKE line also goes to the MelonLoader log as soon as it happens; the once-a-minute summary still runs.

If LOAD TIMING is on, that work starts as soon as MelonLoader registers mods, including the main menu and save load. The stutter SPIKE lines still wait until you're in a save and the game has settled. Stutter Profiler tells you when stutter hooks are ready with a line like this:

```
Instrumented 214 new methods in 38 ms (214 total, 0 failed).
```

That is how many mod methods it is now timing, and how many it couldn't hook. It scans again on each scene change, so mods that register things late are picked up.

### A SPIKE line

Each hitch still gets a line like this in the Stutter Profiler log file (and in the MelonLoader log too, if INSTANT LOG is on):

```
SPIKE 48.2 ms | mods 31.5 ms, game 16.7 ms | GC none | SomeMod: OnUpdate 22.4, OtherMod: postfix PlayerManager.Update 6.1, ThirdMod: prefix Panel_HUD.Update 1.9
```

About once a minute, the MelonLoader log (and the file) get one summary in the same format for whatever spikes happened in that window:

```
SPIKES 3 (1 with a GC), worst 48.2 ms | mods 31.5 ms, game 16.7 ms | GC .NET gen1 | SomeMod: OnUpdate 22.4, OtherMod: postfix PlayerManager.Update 6.1, ThirdMod: prefix Panel_HUD.Update 1.9
```

- `SPIKES 3 (1 with a GC)`: how many frames in the window went over the log threshold, and how many of those had a garbage collection. The `(… with a GC)` part is left off if none did.
- `worst 48.2 ms`, `mods` and `game`: the longest spike in the window, and how that frame was split between mods and the game.
- `GC`: the highest .NET generation and/or IL2CPP collection seen on any spike in the window.
- The top list is merged across the window: each hook shows its worst time in any of those spikes, largest first, still limited to TOP N.

Field by field, a single SPIKE line in the file is:

- `SPIKE 48.2 ms`: how long the whole frame took. At 60 FPS a normal frame is about 16.7 ms, and at 30 FPS about 33 ms. Only frames longer than your LOG THRESHOLD are written.
- `mods 31.5 ms`: the part of that frame spent inside mod code that Stutter Profiler can see.
- `game 16.7 ms`: everything else. That is the game itself, Unity, rendering and physics, plus anything Stutter Profiler can't see (see Limitations). A frame with a big `game` and a tiny `mods` isn't a mod's fault, as far as the profiler can tell.
- `GC`: whether a garbage collection happened during the frame.
  - `none`: no collection.
  - `.NET gen0`, `.NET gen1`, `.NET gen2`: a collection in the .NET side, where mods run. Gen0 is cheap, gen1 is in between, and gen2 is the full and expensive one.
  - `IL2CPP`: a collection in the game's own memory. This one can take several milliseconds.
  - `.NET gen0 + IL2CPP`: both. The word that follows is only the highest .NET generation seen that frame.
- The rest is the top list: the biggest time users that frame, largest first, as `Mod: what ran milliseconds`. How many are listed is TOP N.
  - `OnUpdate`, `OnLateUpdate`, `OnFixedUpdate` and `OnGUI` are the mod's own callbacks.
  - `prefix`, `postfix` or `finalizer` followed by `Class.Method` is a Harmony patch the mod put on that game method. So `postfix PlayerManager.Update 6.1` means the mod's postfix on `PlayerManager.Update` took 6.1 ms.
  - `ClassName.Update` (or LateUpdate and so on) with no prefix is a Unity component the mod added to the game.
  - If a mod runs the same hook several times in a frame, the times are added together.
  - `no mod code ran` means none of the timed code ran in that frame.

### Alerts

An alert shows the same information in short form on the HUD: `STUTTER: 142 MS - SOME MOD (ONUPDATE)`. The name is the biggest time user of that frame. If mods used less than a quarter of the frame, or the biggest one was under 5 ms, it says `GAME` instead, and `GAME (GARBAGE COLLECTION)` if a collection happened. Alerts are only shown during gameplay and respect the cooldown. If a menu is open the game may hold the message back until you close it.

### A SUMMARY block

Every SUMMARY INTERVAL the Stutter Profiler log file gets this (and once more as a FINAL SUMMARY in the MelonLoader log and the file when you quit):

```
===== SUMMARY after 12.0 min: 37 spikes (9 with a GC) =====
Per mod (total ms, ms per minute, worst single frame, spike top-list hits):
  SomeMod: 8420 ms total, 701.7 ms/min, worst 61.3 ms, 31 top-list hits
  OtherMod: 1150 ms total, 95.8 ms/min, worst 9.8 ms, 4 top-list hits
  ThirdMod: 212 ms total, 17.7 ms/min, worst 1.9 ms, 2 top-list hits
Top hooks:
  SomeMod: OnUpdate 7980 ms total, worst 61.3 ms, 29 top-list hits
  SomeMod: postfix GearItem.Update 440 ms total, worst 8.2 ms, 2 top-list hits
  OtherMod: postfix PlayerManager.Update 1150 ms total, worst 9.8 ms, 4 top-list hits
```

- `after 12.0 min`: how long profiling has been running (since the first scan).
- `37 spikes (9 with a GC)`: how many frames went over the log threshold, and how many of those had a garbage collection.
- **Per mod**: one line per mod, biggest first (top 15).
  - `total ms`: all the time that mod's timed code used since profiling started.
  - `ms/min`: the same, as an average per minute. This is the number to compare between mods.
  - `worst`: the longest any one of its hooks took in a single frame.
  - `top-list hits`: how many times that mod appeared in a spike line's top list. It counts each of the mod's hooks separately, so it can be higher than the number of spikes.
- **Top hooks**: the same thing per individual hook, for the 15 most expensive. This tells you which part of a mod is the problem.

### What to look for

- **One mod keeps showing up first in SPIKE lines (in the log file) or in the minute summary with a big number** (tens of milliseconds, or most of the frame): that's very likely your culprit. Disable it and see if the stutter goes away.
- **A high `worst`**, say 20 ms or more, in the summary: that mod can cause a visible hitch on its own. A mod that is high on ms/min but has a low `worst` is just slow all the time. That costs FPS, not stutters.
- **For a rough idea of "normal"**: a well-behaved mod usually sits at a few ms per minute, or well under 1 ms in any frame. A mod over 100 ms/min, or one that ever takes more than a quarter of a 16.7 ms frame, is worth a look.
- **`mods` is small and `game` is large**: the time went somewhere mods can't be charged for, like asset loading or the game's own code. It may still be a mod causing it indirectly, for example by spawning a lot of objects. Check the GC column next.
- **`IL2CPP` or `.NET gen2` on most spikes**: garbage collection is the cause. A mod that allocates a lot every frame is the usual reason, and the one at the top of the list is the first suspect.
- **Spikes at a regular interval** (check the timestamps in the log file): something on a timer, like an autosave or a mod saving its data.
- **Spikes only right after a scene change, loading a save, or alt-tabbing back**: these are ignored on purpose, so if you see them they were a little later than that.
- **Stutter Profiler adds a little overhead of its own.** Each timed call costs a small fixed amount, so mods that patch methods called thousands of times a frame look slightly worse than they really are. Treat tiny numbers (under 1 ms) as noise. To check, switch ENABLED off and on and see if the game feels different.

## Reading the Load Summary

When the game first reaches the MAIN MENU, Stutter Profiler prints one line to the MelonLoader log (and to the load log file if LOAD TIMING is on), once per session:

```
Game loaded to MAIN MENU in 1m 20.1s with 152 mods (0.53 s/mod, mods 46.8s)
```

That's the wall time since the game process started, including Unity and MelonLoader boot. The mod count is MelonLoader's registered mods only; plugins are not counted. Seconds per mod is that total time divided by the mod count, and the line is colored green under 0.3 s/mod, yellow from 0.3 to 0.6, and red above 0.6. `mods 46.8s` is how much of the load was timed mod code; that part is left off if LOAD TIMING is off, but the rest of the line still prints. The line itself does not depend on ENABLED or INSTRUMENT HARMONY PATCHES.

When LOAD TIMING is on, Stutter Profiler also writes a `load-<date>-<time>.txt` file in `UserData\StutterProfiler\` and prints the same text to the MelonLoader log. You'll see short progress lines as each phase starts, then one ranked summary once you're in game (or a shorter one if you quit first).

A progress line looks like this:

```
Main menu ready at 42.8 s (mods 21.3 s so far).
```

That's wall-clock time since the game process started, and how much timed mod code has run up to that point.

The summary looks like this:

```
===== LOAD TIMING after 118.4 s =====
Phases (wall clock, and how much of that was timed mod code):
  Process start -> MelonLoader (mod registration): 24.1 s (mods 0.0 s, game 24.1 s) — Stutter Profiler wasn't running yet, so this is the game and MelonLoader boot only.
  Mod registration -> first scene: 18.2 s (mods 12.4 s, game 5.8 s)
  First scene -> main menu ready: 22.0 s (mods 15.1 s, game 6.9 s)
  Main menu ready -> save load start: 8.0 s (mods 0.4 s, game 7.6 s)
  Save load start -> in game: 46.1 s (mods 31.0 s, game 15.1 s)
  Total (process start -> in game): 118.4 s. Timed mod code: 58.9 s. The rest is the game, Unity, or something we couldn't attribute.
Top 25 mods (total time during load, number of timed calls, worst single call):
   1. ModComponent: 8200 ms, 412 calls, worst 5500 ms
   2. ModSettings: 1900 ms, 24 calls, worst 1700 ms
Top 25 methods:
   1. ModComponent: postfix Panel_Crafting.Initialize 5500 ms, 1 call, worst 5500 ms
   2. ModSettings: postfix Panel_MainMenu.InitializeAutosaveMenuItems 1700 ms, 1 call, worst 1700 ms
Load timing is done; stutter profiling continues from here.
```

Field by field:

- **Process start -> MelonLoader**: time before Stutter Profiler could hook anything. That's Unity, Il2Cpp generation and MelonLoader itself. No mod can be charged for this.
- **Mod registration -> first scene**: other mods' `OnEarlyInitializeMelon`, `HarmonyInit`, `OnInitializeMelon`, `OnLateInitializeMelon` and any Harmony patches that already ran.
- **First scene -> main menu ready**: first Unity scene through to the main menu being up.
- **Main menu ready -> save load start**: time spent sitting on the menu. If you lingered, most of this is you, not the mods.
- **Save load start -> in game**: from the moment a save (or a new game) starts loading until you're in the world with a player.
- **mods vs game** in a phase: `mods` is exclusive time inside hooks Stutter Profiler can see. `game` is the rest of that phase (the game itself, Unity, asset loading, and anything untimed).
- **Top 25 mods**: biggest first. `calls` is how many timed methods ran for that mod, and `worst` is its single most expensive call.
- **Top 25 methods**: the same breakdown per hook. `OnInitializeMelon` and friends are the mod's own MelonLoader callbacks. `prefix` / `postfix` / `finalizer Class.Method` is a Harmony patch, which is how something like `Panel_Crafting.Initialize` taking several seconds gets a name next to it.

A mod at the top of the method list with one huge call is usually a one-shot cost during load. A mod with a lot of calls and a high total is doing a lot of work over and over. Either way, try a launch without that mod if you want to confirm it. Load timing adds a little overhead of its own, same as stutter mode, so treat tiny numbers as noise.

## Limitations

- Only code that belongs to mods is timed. Time inside the game's own code or Unity (rendering, physics, asset loading) is counted as `game`. The first load-timing phase (process start until Stutter Profiler registers) can't be attributed to mods at all.
- Coroutines, background threads, async code and Unity events or callbacks a mod hooks up some other way are not timed.
- Transpilers can't be timed, because their code is merged into the game's method.
- If timing a particular mod causes a problem, add its name to `skippedMods` in `Mods\StutterProfiler\StutterProfiler.json` (see Settings). Those mods are left untimed and noted in the log.
- During load timing, Harmony patches in classes that have a static constructor are left alone until a save is loaded, so those constructors aren't run before the game is ready. They're picked up for stutter profiling after that.
- Very small patch methods can be inlined by the runtime and then aren't timed. They're too small to cause a stutter anyway.
- Quiet windows: for 5 seconds after a scene change, while the game saves, switches scenes or loads, for 2 seconds after leaving the pause menu, and after an ignored long frame, the game stalls on purpose (a scene change plus a save can take half a second or more). Spikes that are all game time are skipped there: no spike line, no alert, and they aren't counted in the summary totals. If one mod used 5 ms or more of the frame, it is still logged and alerted as normal, so mod hitches right after unpausing aren't hidden. Frames while the game window isn't focused are ignored too.
- A frame over 10 seconds is the game waiting on something, not a stutter. It is skipped (no spike line, no alert, not in the summary totals) and gets a one-line `Ignored a ... s frame` note in the log.

## Requirements

- The Long Dark (tested on v2.60)
- MelonLoader v0.7.2
- ModSettings

## Installation

<details><summary>Instructions</summary>

1. Install MelonLoader v0.7.2 for The Long Dark if you haven't already.
2. Install ModSettings if you haven't already.
3. Copy the `StutterProfiler` folder into your game's `Mods` folder (for example, `E:\SteamLibrary\steamapps\common\TheLongDark\Mods`), so it looks like this:

   ```
   TheLongDark
   └── Mods
       └── StutterProfiler
           ├── StutterProfiler.dll
           └── manifest.json
   ```

   MelonLoader only loads a mod in a subfolder when `manifest.json` is next to the DLL, so keep both files together.
4. Launch the game. Load timing starts on its own. Once you're in a save, play until the stutters happen, then check the log.

</details>

## Credits

- Hinterland Studio for creating this amazing game
- Other TLD modders for inspiration and reference materials
- The TLD Modding Discord server for guidance, testing, and feedback
- Modding Framework and Libraries: MelonLoader, Harmony (HarmonyLib), Il2CppInterop, and ModSettings

## Building from Source

<details><summary>Instructions</summary>

1. Clone or open the project in Visual Studio / .NET SDK targeting `net6.0`.
2. Update `TLDPath` in `src/StutterProfiler/StutterProfiler.csproj` to point to your The Long Dark installation directory (currently set to `E:\SteamLibrary\steamapps\common\TheLongDark`).
3. Build the project so references from `$(TLDPath)\MelonLoader\net6\*.dll` and `$(TLDPath)\MelonLoader\Il2CppAssemblies\*.dll` resolve, along with `$(TLDPath)\Mods\ModSettings.dll`.
4. On a successful build, `BuildActions.targets` copies `StutterProfiler.dll` and `manifest.json` into `Mods\StutterProfiler\` automatically.

</details>

## Issues

If you encounter any, please report them on the [GitHub Issues](https://github.com/leatherneck6017/TLD-StutterProfiler/issues) page or contact me directly on the [TLD Modding Discord](https://discord.gg/tldmodding) (@leatherneck6017).

## AI Disclaimer

AI tools were consulted during the development of this mod as part of my learning process for exploring The Long Dark's IL2CPP APIs and troubleshooting. All code was tested and verified in-game.

## License

This project is open source and available under the [MIT License](LICENSE.txt).
