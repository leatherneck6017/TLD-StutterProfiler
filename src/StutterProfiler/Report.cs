using System.Diagnostics;
using System.Text;
using MelonLoader;
using MelonLoader.Utils;

namespace StutterProfiler
{
    internal static class Report
    {
        private static StreamWriter file;
        private static readonly StringBuilder sb = new(512);
        private static readonly List<Hook> sorted = new(256);
        private static readonly Dictionary<string, long> perModFrame = new();
        private static long started;
        private static int spikes;
        private static int gcSpikes;
        private static int windowSpikes;
        private static int windowGcSpikes;
        private static int windowGc;
        private static bool windowIl2cppGc;
        private static long windowWorstFrame;
        private static long windowWorstModTicks;
        private static readonly Dictionary<Hook, long> windowHookMax = new();

        internal static void Open()
        {
            if (file != null)
                return;
            try
            {
                string dir = Path.Combine(MelonEnvironment.UserDataDirectory, "StutterProfiler");
                Directory.CreateDirectory(dir);
                file = new StreamWriter(Path.Combine(dir, $"log-{DateTime.Now:yyyyMMdd-HHmmss}.txt")) { AutoFlush = true };
            }
            catch (Exception e)
            {
                MelonLogger.Warning($"Couldn't create the log file, logging to the console only: {e.Message}");
            }
        }

        internal static void StartClock() => started = Stopwatch.GetTimestamp();

        internal static void Close()
        {
            file?.Dispose();
            file = null;
        }

        internal static void Line(string text)
        {
            MelonLogger.Msg(text);
            FileLine(text);
        }

        // already printed to the Melon log by the caller
        internal static void FileLine(string text)
        {
            file?.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] {text}");
        }

        // biggest hook of the frame so far, null if no mod code ran
        internal static Hook Top(out long modTicks)
        {
            Hook top = null;
            modTicks = 0;
            foreach (var h in Profiler.Touched)
            {
                modTicks += h.FrameTicks;
                if (top == null || h.FrameTicks > top.FrameTicks)
                    top = h;
            }
            return top;
        }

        // time of the mod that used the most of this frame, all of its hooks added together
        internal static double BiggestModMs()
        {
            perModFrame.Clear();
            long best = 0;
            foreach (var h in Profiler.Touched)
            {
                perModFrame.TryGetValue(h.Mod, out long t);
                t += h.FrameTicks;
                perModFrame[h.Mod] = t;
                if (t > best)
                    best = t;
            }
            return Ms(best);
        }

        internal static double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;

        internal static void Spike(long frameTicks, int gc, bool il2cppGc, int topN)
        {
            spikes++;
            if (gc > 0 || il2cppGc)
                gcSpikes++;

            long modTicks = 0;
            sorted.Clear();
            foreach (var h in Profiler.Touched)
            {
                modTicks += h.FrameTicks;
                sorted.Add(h);
            }
            sorted.Sort((a, b) => b.FrameTicks.CompareTo(a.FrameTicks));

            sb.Clear();
            sb.Append("SPIKE");
            AppendBreakdown(sb, frameTicks, modTicks, gc, il2cppGc);
            int n = Math.Min(topN, sorted.Count);
            for (int i = 0; i < n; i++)
            {
                var h = sorted[i];
                h.Spikes++;
                sb.Append(i == 0 ? " " : ", ").Append($"{h.Mod}: {h.Label} {Ms(h.FrameTicks):F1}");
            }
            if (n == 0)
                sb.Append(" no mod code ran");
            // the UserData file always gets every spike; INSTANT LOG also sends it to the Melon log
            if (Settings.settings != null && Settings.settings.instantLog)
                Line(sb.ToString());
            else
                FileLine(sb.ToString());

            windowSpikes++;
            if (gc > 0 || il2cppGc)
                windowGcSpikes++;
            if (frameTicks > windowWorstFrame)
            {
                windowWorstFrame = frameTicks;
                windowWorstModTicks = modTicks;
            }
            if (gc > windowGc)
                windowGc = gc;
            windowIl2cppGc |= il2cppGc;
            foreach (var h in Profiler.Touched)
            {
                windowHookMax.TryGetValue(h, out long t);
                if (h.FrameTicks > t)
                    windowHookMax[h] = h.FrameTicks;
            }
        }

        // one Melon log line for the window, same shape as a SPIKE line, skipped if nothing happened
        internal static void FlushSpikeWindow(int topN)
        {
            if (windowSpikes == 0)
                return;

            sb.Clear();
            sb.Append("SPIKES ").Append(windowSpikes);
            if (windowGcSpikes > 0)
                sb.Append(" (").Append(windowGcSpikes).Append(" with a GC)");
            sb.Append(", worst");
            AppendBreakdown(sb, windowWorstFrame, windowWorstModTicks, windowGc, windowIl2cppGc);
            sorted.Clear();
            foreach (var h in windowHookMax.Keys)
                sorted.Add(h);
            sorted.Sort((a, b) => windowHookMax[b].CompareTo(windowHookMax[a]));
            int n = Math.Min(topN, sorted.Count);
            for (int i = 0; i < n; i++)
            {
                var h = sorted[i];
                sb.Append(i == 0 ? " " : ", ").Append($"{h.Mod}: {h.Label} {Ms(windowHookMax[h]):F1}");
            }
            if (n == 0)
                sb.Append(" no mod code ran");
            Line(sb.ToString());

            windowSpikes = 0;
            windowGcSpikes = 0;
            windowGc = 0;
            windowIl2cppGc = false;
            windowWorstFrame = 0;
            windowWorstModTicks = 0;
            windowHookMax.Clear();
        }

        private static void AppendBreakdown(StringBuilder sb, long frameTicks, long modTicks, int gc, bool il2cppGc)
        {
            sb.Append($" {Ms(frameTicks):F1} ms | mods {Ms(modTicks):F1} ms, game {Ms(frameTicks - modTicks):F1} ms | GC ");
            if (gc == 0 && !il2cppGc)
                sb.Append("none");
            else
            {
                if (gc > 0)
                    sb.Append($".NET gen{gc - 1}");
                if (il2cppGc)
                    sb.Append(gc > 0 ? " + IL2CPP" : "IL2CPP");
            }
            sb.Append(" |");
        }

        internal static void Summary(bool final)
        {
            double secs = (Stopwatch.GetTimestamp() - started) / (double)Stopwatch.Frequency;

            var perMod = new Dictionary<string, (long ticks, long max, int spikes)>();
            sorted.Clear();
            foreach (var h in Profiler.Hooks.Values)
            {
                if (h.TotalTicks == 0)
                    continue;
                sorted.Add(h);
                perMod.TryGetValue(h.Mod, out var m);
                perMod[h.Mod] = (m.ticks + h.TotalTicks, Math.Max(m.max, h.MaxTicks), m.spikes + h.Spikes);
            }
            sorted.Sort((a, b) => b.TotalTicks.CompareTo(a.TotalTicks));

            // periodic session totals stay in the UserData file so they don't add Melon log noise
            void Out(string text)
            {
                if (final)
                    Line(text);
                else
                    FileLine(text);
            }

            Out($"===== {(final ? "FINAL SUMMARY" : "SUMMARY")} after {secs / 60:F1} min: {spikes} spikes ({gcSpikes} with a GC) =====");
            Out("Per mod (total ms, ms per minute, worst single frame, spike top-list hits):");
            foreach (var (mod, m) in perMod.OrderByDescending(p => p.Value.ticks).Take(15))
                Out($"  {mod}: {Ms(m.ticks):F0} ms total, {Ms(m.ticks) / (secs / 60):F1} ms/min, worst {Ms(m.max):F1} ms, {m.spikes} top-list hits");
            Out("Top hooks:");
            foreach (var h in sorted.Take(15))
                Out($"  {h.Mod}: {h.Label} {Ms(h.TotalTicks):F0} ms total, worst {Ms(h.MaxTicks):F1} ms, {h.Spikes} top-list hits");
        }
    }
}
