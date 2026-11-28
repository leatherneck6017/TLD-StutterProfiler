using System.Diagnostics;
using System.Reflection;
using HarmonyLib;
using Il2Cpp;
using MelonLoader;

namespace StutterProfiler
{
    // Scene changes, saves and unpausing make the game stall on purpose. Game-only spikes aren't
    // reported for a few seconds around them and stay out of the summary totals. A frame where one
    // mod used a real share of the time is still reported (see ModHitchMs in the mod class).
    internal static class SceneQuiet
    {
        private const double SceneSeconds = 5;
        private const double UnpauseSeconds = 2;
        private static long until;

        // a short window never cuts a longer one that is already running
        internal static void Mark(double seconds)
        {
            long end = Stopwatch.GetTimestamp() + (long)(seconds * Stopwatch.Frequency);
            if (end > until)
                until = end;
        }

        // prefix on the scene and save methods
        internal static void Mark() => Mark(SceneSeconds);

        // prefix on Panel_PauseMenu.Enable, closing the pause menu starts the window
        internal static void PauseMenu(bool enable)
        {
            if (!enable)
                Mark(UnpauseSeconds);
        }

        internal static void Unpaused() => Mark(UnpauseSeconds);

        internal static bool Active => Stopwatch.GetTimestamp() < until;

        // The scene events only fire once the new scene is up. The save and the scene switch themselves
        // run in the frame before that, so they get a prefix of our own to start the quiet period early.
        internal static void Patch(HarmonyLib.Harmony harmony)
        {
            var prefix = new HarmonyMethod(AccessTools.Method(typeof(SceneQuiet), nameof(Mark)));
            var flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            int patched = 0;
            patched += PatchAll(harmony, prefix, typeof(GameManager), flags, "LoadScene", "LoadSceneWithLoadingScreen");
            patched += PatchAll(harmony, prefix, typeof(SaveGameSystem), flags, "SaveGame", "SaveGlobalData", "SaveSceneData");
            // the pause menu closing, the game's pause flag is also polled in OnUpdate in case the menu isn't the way out
            foreach (var m in typeof(Panel_PauseMenu).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
            {
                if (m.Name != "Enable" || m.GetParameters().Length != 1)
                    continue;
                try
                {
                    harmony.Patch(m, prefix: new HarmonyMethod(AccessTools.Method(typeof(SceneQuiet), nameof(PauseMenu))));
                    patched++;
                }
                catch (Exception e)
                {
                    Report.Line($"Couldn't watch Panel_PauseMenu.Enable: {e.Message}");
                }
            }
            Report.Line($"Watching {patched} scene change, save and pause menu methods.");
        }

        private static int PatchAll(HarmonyLib.Harmony harmony, HarmonyMethod prefix, Type type, BindingFlags flags, params string[] names)
        {
            int count = 0;
            foreach (var name in names)
            {
                foreach (var m in type.GetMethods(flags))
                {
                    if (m.Name != name || m.IsGenericMethod)
                        continue;
                    try
                    {
                        harmony.Patch(m, prefix: prefix);
                        count++;
                    }
                    catch (Exception e)
                    {
                        Report.Line($"Couldn't watch {type.Name}.{name}: {e.Message}");
                    }
                }
            }
            return count;
        }
    }
}
