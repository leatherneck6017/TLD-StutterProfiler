using System.Diagnostics;
using System.Reflection;
using System.Text;
using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using MelonLoader.Utils;

namespace StutterProfiler
{
    internal static class LoadTiming
    {
        private static readonly string[] callbacks =
        {
            "OnEarlyInitializeMelon", "OnPreSupportModule", "OnInitializeMelon", "OnLateInitializeMelon",
            "OnApplicationStart", "OnSceneWasLoaded", "OnSceneWasInitialized"
        };

        // MelonLoader.dll is PatchShield'd, so MelonBase.LoaderInitialized / HarmonyInit can't be hooked
        private static readonly FieldInfo patchClassType = AccessTools.Field(typeof(PatchClassProcessor), "containerType");
        private static readonly FieldInfo patchClassHarmony = AccessTools.Field(typeof(PatchClassProcessor), "instance");

        private static readonly Assembly self = typeof(LoadTiming).Assembly;
        private static readonly Dictionary<Assembly, string> melonByAsm = new();
        private static readonly List<(string name, long at, long mods)> phases = new();
        private static StreamWriter file;
        private static HarmonyLib.Harmony harmony;
        private static long processStart;
        private static long started;
        private static long firstScene;
        private static long menuReady;
        private static long saveLoadStart;
        private static long inGame;
        private static bool finished;
        private static bool patchedLoad;
        private static bool menuLogged;

        private const double GreenPerMod = 0.3;
        private const double RedPerMod = 0.6;

        internal static bool Active { get; private set; }
        // true until we are in a save, so early scans do not run static constructors too soon
        internal static bool DeferCctors => Active && inGame == 0;

        internal static void Start(HarmonyLib.Harmony instance)
        {
            if (Active || finished)
                return;
            harmony = instance;
            Active = true;
            Profiler.MainThread = Environment.CurrentManagedThreadId;
            started = Stopwatch.GetTimestamp();
            CaptureProcessStart();

            try
            {
                string dir = Path.Combine(MelonEnvironment.UserDataDirectory, "StutterProfiler");
                Directory.CreateDirectory(dir);
                file = new StreamWriter(Path.Combine(dir, $"load-{DateTime.Now:yyyyMMdd-HHmmss}.txt")) { AutoFlush = true };
            }
            catch (Exception e)
            {
                MelonLogger.Warning($"Couldn't create the load log file, logging to the console only: {e.Message}");
            }

            Instrumenter.Init(instance);
            SkipList.Load(Path.Combine(MelonEnvironment.ModsDirectory, "StutterProfiler", "StutterProfiler.json"));
            HookCallbacks();
            HookHarmonyPatching();
            // run after every other mod's OnInitializeMelon / OnLateInitializeMelon so their new patches are included
            MelonEvents.OnApplicationStart.Subscribe(AfterModsInitialized, int.MaxValue, true);
            MelonEvents.OnApplicationLateStart.Subscribe(AfterLateStart, int.MaxValue, true);
            Line($"Load timing started. Time before this (game + MelonLoader boot): {Secs(started - processStart):F1} s.");
        }

        // Il2Cpp is up here; watch the game methods that start a save load
        internal static void PatchLoadMethods(HarmonyLib.Harmony instance)
        {
            if (patchedLoad)
                return;
            patchedLoad = true;
            var prefix = new HarmonyMethod(AccessTools.Method(typeof(LoadTiming), nameof(LoadScenePrefix)));
            foreach (var name in new[] { "LoadScene", "LoadSceneWithLoadingScreen" })
            {
                foreach (var m in typeof(GameManager).GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.DeclaredOnly))
                {
                    if (m.Name != name || m.IsGenericMethod)
                        continue;
                    try { instance.Patch(m, prefix: prefix); }
                    catch (Exception e) { Line($"Couldn't watch GameManager.{name}: {e.Message}"); }
                }
            }
        }

        internal static void LoadScenePrefix()
        {
            if (!Active || menuReady == 0 || saveLoadStart != 0 || inGame != 0)
                return;
            Mark("Save load start", ref saveLoadStart);
        }

        internal static void OnSceneLoaded(string sceneName)
        {
            if (!Active)
                return;
            if (firstScene == 0)
                Mark($"First scene ({sceneName})", ref firstScene);
        }

        internal static void OnSceneInitialized(string sceneName)
        {
            if (!Active)
            {
                MaybeLogMainMenu(sceneName);
                return;
            }
            if (firstScene == 0)
                Mark($"First scene ({sceneName})", ref firstScene);
            if (menuReady == 0)
            {
                try
                {
                    if (GameManager.MatchesMainMenuSceneName(sceneName) || GameManager.IsMainMenuActive())
                        Mark("Main menu ready", ref menuReady);
                }
                catch { }
            }
            Scan("scene initialized");
        }

        // called from OnUpdate once Il2Cpp is safe to touch
        internal static void Tick()
        {
            if (!Active || inGame != 0)
                return;
            try
            {
                if (menuReady == 0 && GameManager.IsMainMenuActive())
                    Mark("Main menu ready", ref menuReady);
                if (GameManager.HasPlayerObject() && !GameManager.IsMainMenuActive() && !Il2Cpp.SceneManager.IsLoading())
                {
                    if (saveLoadStart == 0)
                        saveLoadStart = Stopwatch.GetTimestamp();
                    Mark("In game", ref inGame);
                    Finish(false);
                }
            }
            catch { }
        }

        internal static void OnQuit()
        {
            if (Active)
                Finish(true);
            file?.Dispose();
            file = null;
        }

        private static void AfterModsInitialized()
        {
            if (Active)
                Scan("all mods initialized");
        }

        private static void AfterLateStart()
        {
            if (Active)
                Scan("Unity Start");
        }

        private static void HookCallbacks()
        {
            var prefix = new HarmonyMethod(AccessTools.Method(typeof(LoadTiming), nameof(MelonPrefix)));
            var finalizer = new HarmonyMethod(AccessTools.Method(typeof(LoadTiming), nameof(MelonFinalizer)));
            int hooked = 0;
            foreach (var asm in MelonAssembly.LoadedAssemblies)
            {
                foreach (var melon in asm.LoadedMelons)
                {
                    if (melon.MelonAssembly.Assembly == self)
                        continue;
                    melonByAsm.TryAdd(melon.MelonAssembly.Assembly, melon.Info.Name);
                    var type = melon.GetType();
                    foreach (var name in callbacks)
                    {
                        var m = type.GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly);
                        if (m == null)
                            continue;
                        if (Patch(m, prefix, finalizer))
                            hooked++;
                    }
                }
            }
            Line($"Hooked {hooked} melon init methods.");
        }

        // times each mod's [HarmonyPatch] class processing (MelonBase.HarmonyInit is PatchShield'd)
        private static void HookHarmonyPatching()
        {
            var m = AccessTools.Method(typeof(PatchClassProcessor), "Patch", Type.EmptyTypes);
            if (m == null)
            {
                Line("Couldn't hook Harmony PatchClassProcessor.Patch; [HarmonyPatch] classes won't be timed during init.");
                return;
            }
            var prefix = new HarmonyMethod(AccessTools.Method(typeof(LoadTiming), nameof(HarmonyPatchPrefix)));
            var finalizer = new HarmonyMethod(AccessTools.Method(typeof(LoadTiming), nameof(HarmonyPatchFinalizer)));
            Patch(m, prefix, finalizer);
        }

        private static void HarmonyPatchPrefix(PatchClassProcessor __instance, ref bool __state)
        {
            __state = false;
            if (!Active || Environment.CurrentManagedThreadId != Profiler.MainThread)
                return;
            var type = patchClassType?.GetValue(__instance) as Type;
            var inst = patchClassHarmony?.GetValue(__instance) as HarmonyLib.Harmony;
            if (type == null || type.Assembly == self || (inst != null && inst.Id == harmony.Id))
                return;
            if (!melonByAsm.TryGetValue(type.Assembly, out var mod))
                mod = type.Assembly.GetName().Name;
            if (SkipList.Contains(mod) || SkipList.Contains(type.Assembly.GetName().Name))
                return;
            Profiler.Push(Profiler.Named(mod, "HarmonyInit"));
            __state = true;
        }

        private static void HarmonyPatchFinalizer(bool __state)
        {
            if (__state)
                Profiler.Finalizer();
        }

        private static bool Patch(MethodBase m, HarmonyMethod prefix, HarmonyMethod finalizer)
        {
            try
            {
                harmony.Patch(m, prefix: prefix, finalizer: finalizer);
                return true;
            }
            catch (Exception e)
            {
                Line($"Couldn't hook {m.DeclaringType?.Name}.{m.Name}: {e.Message}");
                return false;
            }
        }

        private static void MelonPrefix(MelonBase __instance, MethodBase __originalMethod, ref bool __state)
        {
            __state = false;
            if (!Active || __instance == null || __instance.MelonAssembly.Assembly == self)
                return;
            if (Environment.CurrentManagedThreadId != Profiler.MainThread)
                return;
            string mod = __instance.Info.Name;
            if (SkipList.Contains(mod) || SkipList.Contains(__instance.MelonAssembly.Assembly.GetName().Name))
                return;
            string label = __originalMethod.Name;
            Profiler.Push(Profiler.Named(mod, label));
            __state = true;
        }

        private static void MelonFinalizer(bool __state)
        {
            if (__state)
                Profiler.Finalizer();
        }

        private static void Scan(string reason)
        {
            if (!Active || !Instrumenter.Inited)
                return;
            bool patches = Settings.settings == null || Settings.settings.instrumentPatches;
            var sw = Stopwatch.StartNew();
            int added = Instrumenter.Scan(patches);
            int deferred = Instrumenter.Deferred;
            if (added > 0 || deferred > 0)
                Line($"Load scan ({reason}): instrumented {added} new methods in {sw.ElapsedMilliseconds} ms ({Profiler.Hooks.Count} total, {Instrumenter.Failures} failed, {deferred} deferred until a save is loaded).");
        }

        private static long ModsSoFar()
        {
            long t = 0;
            foreach (var h in Profiler.AllHooks())
                t += h.LoadTicks;
            return t;
        }

        // Stopwatch timestamp for the process start, so "time to MAIN MENU" includes Unity and MelonLoader boot
        internal static void CaptureProcessStart()
        {
            if (processStart != 0)
                return;
            long now = Stopwatch.GetTimestamp();
            try
            {
                double ago = (DateTime.Now - Process.GetCurrentProcess().StartTime).TotalSeconds;
                processStart = now - (long)(ago * Stopwatch.Frequency);
            }
            catch
            {
                processStart = now;
            }
        }

        // used when LOAD TIMING is off, so the one MAIN MENU line still appears
        internal static void MaybeLogMainMenu(string sceneName = null)
        {
            if (menuLogged)
                return;
            try
            {
                bool menu = GameManager.IsMainMenuActive();
                if (!menu && sceneName != null)
                    menu = GameManager.MatchesMainMenuSceneName(sceneName);
                if (!menu)
                    return;
            }
            catch { return; }
            LogMainMenu();
        }

        private static void LogMainMenu()
        {
            if (menuLogged || processStart == 0)
                return;
            menuLogged = true;
            long now = menuReady != 0 ? menuReady : Stopwatch.GetTimestamp();
            double total = Secs(now - processStart);
            int modCount = MelonMod.RegisteredMelons.Count;
            double perMod = modCount > 0 ? total / modCount : 0;

            var sb = new StringBuilder();
            sb.Append("Game loaded to MAIN MENU in ").Append(FormatDuration(total));
            sb.Append(" with ").Append(modCount).Append(modCount == 1 ? " mod" : " mods");
            sb.Append(" (").Append(perMod.ToString("0.00")).Append(" s/mod");
            if (Active)
                sb.Append(", mods ").Append(FormatDuration(Secs(ModsSoFar())));
            sb.Append(")");

            string text = sb.ToString();
            ConsoleColor color = perMod < GreenPerMod ? ConsoleColor.Green
                : perMod > RedPerMod ? ConsoleColor.Red
                : ConsoleColor.Yellow;
            MelonLogger.Msg(color, text);
            file?.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] {text}");
            Report.FileLine(text);
        }

        private static string FormatDuration(double secs)
        {
            if (secs >= 60)
                return $"{(int)(secs / 60)}m {secs % 60:F1}s";
            return $"{secs:F1}s";
        }

        private static void Mark(string name, ref long field)
        {
            long now = Stopwatch.GetTimestamp();
            field = now;
            long mods = ModsSoFar();
            phases.Add((name, now, mods));
            Line($"{name} at {Secs(now - processStart):F1} s (mods {Secs(mods):F1} s so far).");
            if (name == "Main menu ready")
                LogMainMenu();
            Scan(name);
        }

        private static void Finish(bool quitting)
        {
            if (finished)
                return;
            finished = true;
            Active = false;
            if (inGame == 0)
                inGame = Stopwatch.GetTimestamp();

            var sb = new StringBuilder(2048);
            double total = Secs(inGame - processStart);
            sb.AppendLine($"===== LOAD TIMING after {total:F1} s{(quitting ? " (quit before in game)" : "")} =====");
            sb.AppendLine("Phases (wall clock, and how much of that was timed mod code):");

            WritePhase(sb, "Process start -> MelonLoader (mod registration)", processStart, started, 0, 0, "Stutter Profiler wasn't running yet, so this is the game and MelonLoader boot only.");
            WritePhase(sb, "Mod registration -> first scene", started, firstScene != 0 ? firstScene : inGame, 0, ModsAt(firstScene != 0 ? firstScene : inGame));
            if (firstScene != 0)
                WritePhase(sb, "First scene -> main menu ready", firstScene, menuReady != 0 ? menuReady : inGame, ModsAt(firstScene), ModsAt(menuReady != 0 ? menuReady : inGame));
            if (menuReady != 0)
                WritePhase(sb, "Main menu ready -> save load start", menuReady, saveLoadStart != 0 ? saveLoadStart : inGame, ModsAt(menuReady), ModsAt(saveLoadStart != 0 ? saveLoadStart : inGame));
            if (saveLoadStart != 0)
                WritePhase(sb, "Save load start -> in game", saveLoadStart, inGame, ModsAt(saveLoadStart), ModsAt(inGame));

            long mods = ModsSoFar();
            sb.AppendLine($"  Total (process start -> {(quitting ? "quit" : "in game")}): {total:F1} s. Timed mod code: {Secs(mods):F1} s. The rest is the game, Unity, or something we couldn't attribute.");

            var perMod = new Dictionary<string, (long ticks, int calls, long max)>();
            var hooks = new List<Hook>();
            foreach (var h in Profiler.AllHooks())
            {
                if (h.LoadTicks == 0)
                    continue;
                hooks.Add(h);
                perMod.TryGetValue(h.Mod, out var m);
                perMod[h.Mod] = (m.ticks + h.LoadTicks, m.calls + h.LoadCalls, Math.Max(m.max, h.LoadMaxTicks));
            }
            hooks.Sort((a, b) => b.LoadTicks.CompareTo(a.LoadTicks));

            sb.AppendLine("Top 25 mods (total time during load, number of timed calls, worst single call):");
            int n = 0;
            foreach (var (mod, m) in perMod.OrderByDescending(p => p.Value.ticks).Take(25))
            {
                n++;
                sb.AppendLine($"  {n,2}. {mod}: {Ms(m.ticks):F0} ms, {m.calls} calls, worst {Ms(m.max):F0} ms");
            }
            if (n == 0)
                sb.AppendLine("  (no mod code was timed)");

            sb.AppendLine("Top 25 methods:");
            n = 0;
            foreach (var h in hooks.Take(25))
            {
                n++;
                sb.AppendLine($"  {n,2}. {h.Mod}: {h.Label} {Ms(h.LoadTicks):F0} ms, {h.LoadCalls} calls, worst {Ms(h.LoadMaxTicks):F0} ms");
            }

            sb.Append("Load timing is done; stutter profiling continues from here.");
            string text = sb.ToString();
            foreach (var line in text.Split('\n'))
                Line(line.TrimEnd('\r'));
        }

        private static void WritePhase(StringBuilder sb, string name, long from, long to, long modsFrom, long modsTo, string note = null)
        {
            if (from == 0 || to == 0 || to < from)
                return;
            double wall = Secs(to - from);
            double mods = Math.Max(0, Secs(modsTo - modsFrom));
            double game = Math.Max(0, wall - mods);
            sb.Append($"  {name}: {wall:F1} s (mods {mods:F1} s, game {game:F1} s)");
            if (!string.IsNullOrEmpty(note))
                sb.Append(" — ").Append(note);
            sb.AppendLine();
        }

        private static long ModsAt(long when)
        {
            if (when == 0)
                return 0;
            long best = 0;
            foreach (var p in phases)
            {
                if (p.at <= when)
                    best = p.mods;
            }
            if (when >= Stopwatch.GetTimestamp() - Stopwatch.Frequency / 10)
                return ModsSoFar();
            return best;
        }

        private static double Secs(long ticks) => ticks / (double)Stopwatch.Frequency;
        private static double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;

        private static void Line(string text)
        {
            MelonLogger.Msg(text);
            file?.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] {text}");
            // also land in the regular stutter log if it's already open
            Report.FileLine(text);
        }
    }
}
