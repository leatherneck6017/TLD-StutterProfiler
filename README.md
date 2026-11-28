# Stutter Profiler

Running a big mod list and getting microstutters that have nothing to do with your FPS? Stutter Profiler is here to help!

Stutter Profiler is a diagnostic mod for The Long Dark. It times every other mod's code each frame, and whenever a frame takes too long it tells you which mod used the time, or whether it was the game or a garbage collection instead. A short message appears on screen when a big stutter happens, and a detailed line goes to the log. Install it while you hunt down a stutter, then remove it.

## Features

- Times every other mod's `OnUpdate`, `OnLateUpdate`, `OnFixedUpdate` and `OnGUI`.
- Times the Update, LateUpdate, FixedUpdate and OnGUI methods of Unity components that mods add to the game.
- Times the Harmony prefixes, postfixes and finalizers that other mods install, so a mod that hooks a busy game method shows up too.
- Time is exclusive: if one mod's code calls into another mod's patch, each mod is only charged for its own part.
- **IN-GAME ALERTS**: a message on the HUD, like `STUTTER: 142 MS - SOME MOD (ONUPDATE)`, naming the biggest culprit, or `GAME` if mods weren't to blame. It has a cooldown so a burst of stutters shows one message.
- Writes a **SPIKE** line to the MelonLoader log and to its own log file for every frame over the log threshold (25 ms by default).
- Reports .NET and IL2CPP garbage collections that happened during a spike.
- Ignores game-only stalls around loading screens, scene changes, saves and unpausing, frames while the game window isn't focused, and frames over 10 seconds.
- Writes a summary of total time per mod every 60 seconds and again when you quit.
- All settings are on the MOD SETTINGS page.

## Settings

Everything is under OPTIONS > MOD SETTINGS > STUTTER PROFILER.

| Setting | Default | What it does |
| --- | --- | --- |
| **ENABLED** | On | Master switch. While off, nothing is timed and nothing is logged. |
| **IN-GAME ALERTS** | On | Shows the on-screen message. Turn off to use the log only. |
| **ALERT THRESHOLD** | 50 MS | A frame at least this long shows an alert. |
| **ALERT COOLDOWN** | 10 S | Minimum time between alerts. |
| **LOG THRESHOLD** | 25 MS | A frame longer than this writes a SPIKE line to the log. |
| **TOP N** | 5 | How many of the biggest time users each SPIKE line lists. |
| **SUMMARY INTERVAL** | 60 S | Time between summaries. 0 only writes the summary when you quit. |
| **INSTRUMENT HARMONY PATCHES** | On | Also times other mods' Harmony patches. Switching it off only fully takes effect after a restart. |

The alert and log thresholds are separate on purpose: the log catches every small hitch for later, while the on-screen message only interrupts you for the big ones.

ModSettings has no text box, so there is no **SKIPPED MODS** row on the page. To leave a mod untimed (for example if timing it causes a crash), edit `Mods\StutterProfiler\StutterProfiler.json` and set `skippedMods` to a comma-separated list of mod names as they appear in the MelonLoader log or a SPIKE line:

```
"skippedMods": "ExtraGraphicsSettings, Some Other Mod"
```

The name is not case sensitive. An empty string times every mod. The field is kept when you confirm other settings on the MOD SETTINGS page. Changes take full effect after a restart. Stutter Profiler logs a line for each skipped mod, and another if a name in the list doesn't match any loaded mod.

## Reading the Log

Spike lines are written to the MelonLoader log (`MelonLoader\Latest.log`) and to a file of their own, `UserData\StutterProfiler\log-<date>-<time>.txt` (one file per game launch, every line timestamped).

Profiling starts once you have loaded a save and the game has settled, so the main menu isn't profiled. Stutter Profiler tells you when it is ready with a line like this:

```
Instrumented 214 new methods in 38 ms (214 total, 0 failed).
```

That is how many mod methods it is now timing, and how many it couldn't hook. It scans again on each scene change, so mods that register things late are picked up.

### A SPIKE line

```
SPIKE 48.2 ms | mods 31.5 ms, game 16.7 ms | GC none | SomeMod: OnUpdate 22.4, OtherMod: postfix PlayerManager.Update 6.1, ThirdMod: prefix Panel_HUD.Update 1.9
```

Field by field:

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

Every SUMMARY INTERVAL (and once more as a FINAL SUMMARY when you quit) you get this:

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

- **One mod keeps showing up first in SPIKE lines with a big number** (tens of milliseconds, or most of the frame): that's very likely your culprit. Disable it and see if the stutter goes away.
- **A high `worst`**, say 20 ms or more, in the summary: that mod can cause a visible hitch on its own. A mod that is high on ms/min but has a low `worst` is just slow all the time. That costs FPS, not stutters.
- **For a rough idea of "normal"**: a well-behaved mod usually sits at a few ms per minute, or well under 1 ms in any frame. A mod over 100 ms/min, or one that ever takes more than a quarter of a 16.7 ms frame, is worth a look.
- **`mods` is small and `game` is large**: the time went somewhere mods can't be charged for, like asset loading or the game's own code. It may still be a mod causing it indirectly, for example by spawning a lot of objects. Check the GC column next.
- **`IL2CPP` or `.NET gen2` on most spikes**: garbage collection is the cause. A mod that allocates a lot every frame is the usual reason, and the one at the top of the list is the first suspect.
- **Spikes at a regular interval** (check the timestamps in the log file): something on a timer, like an autosave or a mod saving its data.
- **Spikes only right after a scene change, loading a save, or alt-tabbing back**: these are ignored on purpose, so if you see them they were a little later than that.
- **Stutter Profiler adds a little overhead of its own.** Each timed call costs a small fixed amount, so mods that patch methods called thousands of times a frame look slightly worse than they really are. Treat tiny numbers (under 1 ms) as noise. To check, switch ENABLED off and on and see if the game feels different.

## Limitations

- Only code that belongs to mods is timed. Time inside the game's own code or Unity (rendering, physics, asset loading) is counted as `game`.
- Coroutines, background threads, async code and Unity events or callbacks a mod hooks up some other way are not timed.
- Transpilers can't be timed, because their code is merged into the game's method.
- If timing a particular mod causes a problem, add its name to `skippedMods` in `Mods\StutterProfiler\StutterProfiler.json` (see Settings). Those mods are left untimed and noted in the log.
- Very small patch methods can be inlined by the runtime and then aren't timed. They're too small to cause a stutter anyway.
- Quiet windows: for 5 seconds after a scene change, while the game saves, switches scenes or loads, for 2 seconds after leaving the pause menu, and after an ignored long frame, the game stalls on purpose (a scene change plus a save can take half a second or more). Spikes that are all game time are skipped there: no spike line, no alert, and they aren't counted in the summary totals. If one mod used 5 ms or more of the frame, it is still logged and alerted as normal, so mod hitches right after unpausing aren't hidden. Frames while the game window isn't focused are ignored too.
- A frame over 10 seconds is the game waiting on something, not a stutter. It is skipped (no spike line, no alert, not in the summary totals) and gets a one-line `Ignored a ... s frame` note in the log.

## Requirements

- The Long Dark (tested on v2.60)
- MelonLoader v0.7.2
- ModSettings

## Installation

1. Install MelonLoader v0.7.2 for The Long Dark if you have not already.
2. Install ModSettings if you have not already.
3. Copy the `StutterProfiler` folder into your game's `Mods` folder (for example, `E:\SteamLibrary\steamapps\common\TheLongDark\Mods`), so it looks like this:

   ```
   TheLongDark
   └── Mods
       └── StutterProfiler
           ├── StutterProfiler.dll
           └── manifest.json
   ```

   MelonLoader only loads a mod in a subfolder when `manifest.json` is next to the DLL, so keep both files together.
4. Launch the game, load a save and play until the stutters happen, then check the log.

## Credits

- Hinterland Studio for creating this amazing game
- Other TLD modders for inspiration and reference materials
- The TLD Modding Discord server for guidance, testing, and feedback
- Modding Framework and Libraries: MelonLoader, Harmony (HarmonyLib), Il2CppInterop, and ModSettings

## Building from Source

1. Clone or open the project in Visual Studio / .NET SDK targeting `net6.0`.
2. Update `TLDPath` in `src/StutterProfiler/StutterProfiler.csproj` to point to your The Long Dark installation directory (currently set to `E:\SteamLibrary\steamapps\common\TheLongDark`).
3. Build the project so references from `$(TLDPath)\MelonLoader\net6\*.dll` and `$(TLDPath)\MelonLoader\Il2CppAssemblies\*.dll` resolve, along with `$(TLDPath)\Mods\ModSettings.dll`.
4. On a successful build, `BuildActions.targets` copies `StutterProfiler.dll` and `manifest.json` into `Mods\StutterProfiler\` automatically.

## Issues

If you encounter any, please report them on the [GitHub Issues](https://github.com/leatherneck6017/TLD-StutterProfiler/issues) page or contact me directly on the [TLD Modding Discord](https://discord.gg/tldmodding) (@leatherneck6017).

## AI Disclaimer

AI tools were consulted during the development of this mod as part of my learning process for exploring The Long Dark's IL2CPP APIs and troubleshooting. All code was tested and verified in-game.

## License

This project is open source and available under the [MIT License](LICENSE.txt).
