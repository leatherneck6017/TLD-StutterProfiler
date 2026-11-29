# Changelog

All notable changes to **Stutter Profiler** will be documented in this file.

## [1.0.1] - Unreleased

### Added

- When the game first reaches the MAIN MENU, one MelonLoader log line reports how long the game took to load since the process started, the number of registered mods (plugins are not counted), and seconds per mod. The line is green under 0.3 s/mod, yellow from 0.3 to 0.6, and red above 0.6. If LOAD TIMING is on, it also includes the timed mod-code share. It prints once per session even if LOAD TIMING, ENABLED, or INSTRUMENT HARMONY PATCHES is off (without the mods-time figure when LOAD TIMING is off).

### Changed

- The MelonLoader log no longer gets a SPIKE line for every hitch. Each spike is still written to `UserData\StutterProfiler\log-<date>-<time>.txt`. About once a minute (MelonPreferences `SpikeLogInterval`, default 60 seconds, under `[StutterProfiler]`), the Melon log gets one summary in the same format, with the spike count, the worst frame, a merged GC and top-list, or nothing if there were no spikes. The periodic per-mod SUMMARY block now goes only to the log file; the final summary on quit still goes to both.

## [1.0.0] - 27-Nov-26

### Added

- **LOAD TIMING** (on by default): times other mods from MelonLoader startup through the main menu and save load, including their init callbacks and Harmony patches, then writes one ranked summary (top 25 mods and methods, with call counts) to the MelonLoader log and `UserData\StutterProfiler\load-<date>-<time>.txt` once you're in game. Stutter profiling takes over after that. The toggle lives on the MOD SETTINGS page and in `UserData\MelonPreferences.cfg` (saved as soon as the mod loads, so it is there even if you kill the game). Init callbacks are hooked on each mod's own override (MelonLoader itself can't be patched). `[HarmonyPatch]` class processing is timed as `HarmonyInit`. Patches in types with a static constructor are deferred until a save is loaded.
- Frame timing that finds which mod causes a stutter. Each frame over the **LOG THRESHOLD** (25 ms by default) writes one **SPIKE** line to the MelonLoader log and to `UserData\StutterProfiler\log-<date>-<time>.txt`, with the frame time, the time spent in mods versus the game, any .NET or IL2CPP garbage collection, and the top time users that frame.
- **IN-GAME ALERTS**: a HUD message such as `STUTTER: 142 MS - SOME MOD (ONUPDATE)` when a frame reaches the **ALERT THRESHOLD** (50 ms by default), naming the biggest culprit, or `GAME` when mods weren't to blame. **ALERT COOLDOWN** (10 s by default) limits how often it appears.
- Timing of other mods' `OnUpdate`, `OnLateUpdate`, `OnFixedUpdate` and `OnGUI`, plus the Update, LateUpdate, FixedUpdate and OnGUI methods of components that mods inject.
- Timing of Harmony prefixes, postfixes and finalizers installed by other mods, charged to the mod that owns them. New patches and mods are picked up again on every scene change. A `skippedMods` field in `Mods\StutterProfiler\StutterProfiler.json` (comma-separated mod names) leaves listed mods untimed.
- Exclusive timing, so nested calls between mods aren't counted twice.
- Frames during scene loads, loading screens and while the game window is unfocused are ignored. For 5 seconds after a scene change, while the game saves, switches scenes or loads, for 2 seconds after leaving the pause menu, and after an ignored long frame, game-only spikes aren't reported and stay out of the summary totals too. If a single mod used 5 ms or more of such a frame, it is still reported as a spike (and counts in the summaries), so mod hitches right after unpausing or loading aren't missed. Frames longer than 10 seconds (the game waiting on a load or hanging, not a stutter) are ignored too: they get a short "Ignored a ... s frame" log line and are kept out of the spike list and summary totals. Stutter profiling starts once a save is loaded. Load timing starts earlier, as soon as MelonLoader registers mods.
- Periodic summary (every 60 seconds by default) and a final summary on quit, with total time per mod, ms per minute, worst frame and spike top-list hits.
- MOD SETTINGS page with **ENABLED**, **LOAD TIMING**, **IN-GAME ALERTS**, **ALERT THRESHOLD**, **ALERT COOLDOWN**, **LOG THRESHOLD**, **TOP N**, **SUMMARY INTERVAL** and **INSTRUMENT HARMONY PATCHES**. Requires ModSettings. `skippedMods` is JSON-only because ModSettings has no text box.
- Ships as a MelonLoader subfolder mod (`Mods\StutterProfiler\StutterProfiler.dll` plus `manifest.json`).
