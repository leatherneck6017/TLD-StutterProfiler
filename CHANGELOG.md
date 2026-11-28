# Changelog

All notable changes to **Stutter Profiler** will be documented in this file.

## [1.0.0] - 27-Nov-26

### Added

- Frame timing that finds which mod causes a stutter. Each frame over the **LOG THRESHOLD** (25 ms by default) writes one **SPIKE** line to the MelonLoader log and to `UserData\StutterProfiler\log-<date>-<time>.txt`, with the frame time, the time spent in mods versus the game, any .NET or IL2CPP garbage collection, and the top time users that frame.
- **IN-GAME ALERTS**: a HUD message such as `STUTTER: 142 MS - SOME MOD (ONUPDATE)` when a frame reaches the **ALERT THRESHOLD** (50 ms by default), naming the biggest culprit, or `GAME` when mods weren't to blame. **ALERT COOLDOWN** (10 s by default) limits how often it appears.
- Timing of other mods' `OnUpdate`, `OnLateUpdate`, `OnFixedUpdate` and `OnGUI`, plus the Update, LateUpdate, FixedUpdate and OnGUI methods of components that mods inject.
- Timing of Harmony prefixes, postfixes and finalizers installed by other mods, charged to the mod that owns them. New patches and mods are picked up again on every scene change. A `skippedMods` field in `Mods\StutterProfiler\StutterProfiler.json` (comma-separated mod names) leaves listed mods untimed.
- Exclusive timing, so nested calls between mods aren't counted twice.
- Frames during scene loads, loading screens and while the game window is unfocused are ignored. For 5 seconds after a scene change, while the game saves, switches scenes or loads, for 2 seconds after leaving the pause menu, and after an ignored long frame, game-only spikes aren't reported and stay out of the summary totals too. If a single mod used 5 ms or more of such a frame, it is still reported as a spike (and counts in the summaries), so mod hitches right after unpausing or loading aren't missed. Frames longer than 10 seconds (the game waiting on a load or hanging, not a stutter) are ignored too: they get a short "Ignored a ... s frame" log line and are kept out of the spike list and summary totals. Profiling starts once a save is loaded.
- Periodic summary (every 60 seconds by default) and a final summary on quit, with total time per mod, ms per minute, worst frame and spike top-list hits.
- MOD SETTINGS page with **ENABLED**, **IN-GAME ALERTS**, **ALERT THRESHOLD**, **ALERT COOLDOWN**, **LOG THRESHOLD**, **TOP N**, **SUMMARY INTERVAL** and **INSTRUMENT HARMONY PATCHES**. Requires ModSettings. `skippedMods` is JSON-only because ModSettings has no text box.
- Ships as a MelonLoader subfolder mod (`Mods\StutterProfiler\StutterProfiler.dll` plus `manifest.json`).
