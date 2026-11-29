using System.Diagnostics;
using System.Text;
using Il2Cpp;
using MelonLoader;
using UnityEngine;

namespace StutterProfiler
{
    public class StutterProfilerMod : MelonMod
    {
        private static StutterProfilerMod instance;

        // a frame this long is the game waiting on something (a load, a hang), not a stutter
        private const double MaxFrameMs = 10000;

        // inside a quiet window a spike is still reported when one mod used at least this much of the frame
        private const double ModHitchMs = 5;

        private bool started;
        private bool wasPaused;
        private bool running;
        private bool needScan;
        private bool scanned;
        private long frameStart;
        private long nextSummary;
        private long nextSpikeLog;
        private int skipFrames;
        private readonly int[] gcCounts = new int[3];
        private int il2cppGcCount = -1;
        private readonly StringBuilder alert = new(96);

        public override void OnEarlyInitializeMelon()
        {
            instance = this;
            LoadTiming.CaptureProcessStart();
            if (Prefs.LoadEarly())
                LoadTiming.Start(HarmonyInstance);
        }

        public override void OnInitializeMelon()
        {
            Settings.OnLoad();
            if (LoadTiming.Active)
                LoadTiming.PatchLoadMethods(HarmonyInstance);
        }

        public override void OnSceneWasLoaded(int buildIndex, string sceneName)
        {
            skipFrames = 60;
            SceneQuiet.Mark();
            LoadTiming.OnSceneLoaded(sceneName);
        }

        public override void OnSceneWasUnloaded(int buildIndex, string sceneName)
        {
            skipFrames = 60;
            SceneQuiet.Mark();
        }

        public override void OnSceneWasInitialized(int buildIndex, string sceneName)
        {
            // mods often patch late or register components on a new scene, pick those up too
            needScan = true;
            skipFrames = 60;
            SceneQuiet.Mark();
            LoadTiming.OnSceneInitialized(sceneName);
        }

        private void Start()
        {
            started = true;
            Profiler.MainThread = Environment.CurrentManagedThreadId;
            Report.Open();
            Instrumenter.Init(HarmonyInstance);
            SceneQuiet.Patch(HarmonyInstance);
            try { il2cppGcCount = Il2CppSystem.GC.CollectionCount(0); }
            catch (Exception e) { Report.Line($"IL2CPP GC count not available ({e.Message}), only .NET collections are reported."); }
            needScan = true;
        }

        // Patching compiles the methods, so it waits until a save is loaded and the game is settled
        private void Scan()
        {
            needScan = false;
            if (!scanned)
                Report.StartClock();
            scanned = true;
            var sw = Stopwatch.StartNew();
            int added = Instrumenter.Scan(Settings.settings.instrumentPatches);
            if (added > 0)
                Report.Line($"Instrumented {added} new methods in {sw.ElapsedMilliseconds} ms ({Profiler.Hooks.Count} total, {Instrumenter.Failures} failed).");
        }

        private void Resume()
        {
            for (int i = 0; i < 3; i++)
                gcCounts[i] = GC.CollectionCount(i);
            if (il2cppGcCount >= 0)
                il2cppGcCount = Il2CppSystem.GC.CollectionCount(0);
            Profiler.EndFrame();
            Profiler.Active = true;
            running = true;
            skipFrames = 60;
            SummaryIntervalChanged();
            ScheduleSpikeLog();
            frameStart = Stopwatch.GetTimestamp();
        }

        public override void OnUpdate()
        {
            if (LoadTiming.Active)
            {
                LoadTiming.Tick();
                if (LoadTiming.Active)
                {
                    Profiler.DiscardFrame();
                    frameStart = Stopwatch.GetTimestamp();
                    return;
                }
            }
            else
                LoadTiming.MaybeLogMainMenu();

            var s = Settings.settings;
            if (s == null || !s.enabled)
            {
                if (running)
                {
                    running = false;
                    Profiler.Active = false;
                    Report.FlushSpikeWindow(s?.topN ?? 5);
                }
                return;
            }
            if (!started)
                Start();

            if (!running)
            {
                Resume();
                return;
            }

            long now = Stopwatch.GetTimestamp();
            long frame = now - frameStart;
            double ms = frame * 1000.0 / Stopwatch.Frequency;

            int gc = 0;
            for (int i = 0; i < 3; i++)
            {
                int c = GC.CollectionCount(i);
                if (c != gcCounts[i])
                {
                    gcCounts[i] = c;
                    gc = i + 1;
                }
            }
            bool il2cppGc = false;
            if (il2cppGcCount >= 0)
            {
                int c = Il2CppSystem.GC.CollectionCount(0);
                il2cppGc = c != il2cppGcCount;
                il2cppGcCount = c;
            }

            // leaving the pause also starts a quiet window, whichever way the game got out of it
            bool paused = GameManager.m_IsPaused;
            if (wasPaused && !paused)
                SceneQuiet.Unpaused();
            wasPaused = paused;

            bool tooLong = ms > MaxFrameMs;
            bool quiet = SceneQuiet.Active || Il2Cpp.SceneManager.IsLoading();
            if (tooLong)
            {
                // not logged as a spike, and its timings stay out of the summary totals
                if (scanned && !IsLoading())
                    Report.Line($"Ignored a {ms / 1000:F1} s frame (over {MaxFrameMs / 1000:F0} s, so not counted as a stutter).");
                Profiler.DiscardFrame();
                // a frame this long is usually a pause or a load, the frames after it are noisy too
                SceneQuiet.Unpaused();
            }
            // around a scene change, save, load or unpause the game stalls on purpose. Only game time is
            // ignored there: when one mod used a real share of the frame it is still handled as a spike
            else if (quiet && Report.BiggestModMs() < ModHitchMs)
            {
                Profiler.DiscardFrame();
                if (skipFrames > 0)
                    skipFrames--;
            }
            else if (skipFrames > 0)
                skipFrames--;
            // nothing is hooked until the first scan, so earlier frames couldn't be blamed on anything
            else if (scanned && (ms > s.logThresholdMs || ms >= s.alertThresholdMs && s.alertsEnabled) && Application.isFocused)
            {
                if (ms > s.logThresholdMs)
                    Report.Spike(frame, gc, il2cppGc, s.topN);
                if (s.alertsEnabled && ms >= s.alertThresholdMs && Alert.Ready())
                    ShowAlert(frame, ms, gc > 0 || il2cppGc, s.alertCooldownSeconds);
            }

            Profiler.EndFrame();

            if (needScan && skipFrames == 0 && !GameManager.IsMainMenuActive() && GameManager.HasPlayerObject() && !Il2Cpp.SceneManager.IsLoading())
                Scan();

            if (nextSpikeLog > 0 && now >= nextSpikeLog)
            {
                Report.FlushSpikeWindow(s.topN);
                ScheduleSpikeLog();
            }

            if (nextSummary > 0 && now >= nextSummary)
            {
                Report.Summary(false);
                SummaryIntervalChanged();
            }

            // restart the clock after our own logging so writing a spike or summary can't show up as the next spike
            frameStart = Stopwatch.GetTimestamp();
        }

        // the game's own text is in capitals, so the alert is too
        private void ShowAlert(long frame, double ms, bool gc, int cooldown)
        {
            var top = Report.Top(out long modTicks);
            alert.Clear().Append("STUTTER: ").Append((int)ms).Append(" MS - ");
            // mods only get the blame if they used a real share of the frame
            if (top != null && modTicks * 4 >= frame && Report.Ms(top.FrameTicks) >= 5)
                alert.Append(top.Mod).Append(" (").Append(top.Label).Append(')');
            else
                alert.Append(gc ? "GAME (GARBAGE COLLECTION)" : "GAME");
            Alert.Show(alert.ToString().ToUpperInvariant(), cooldown);
        }

        // only checked when a frame is already over a threshold
        private static bool IsLoading() => Il2Cpp.SceneManager.IsLoading() || !Application.isFocused;

        internal static void SummaryIntervalChanged()
        {
            if (instance == null || Settings.settings == null)
                return;
            int s = Settings.settings.summaryIntervalSeconds;
            instance.nextSummary = s > 0 ? Stopwatch.GetTimestamp() + s * Stopwatch.Frequency : 0;
        }

        private static void ScheduleSpikeLog()
        {
            if (instance == null)
                return;
            int s = Prefs.SpikeLogInterval;
            instance.nextSpikeLog = s > 0 ? Stopwatch.GetTimestamp() + s * Stopwatch.Frequency : 0;
        }

        public override void OnApplicationQuit()
        {
            LoadTiming.OnQuit();
            if (!started)
                return;
            Report.FlushSpikeWindow(Settings.settings != null ? Settings.settings.topN : 5);
            Report.Summary(true);
            Report.Close();
        }
    }
}
