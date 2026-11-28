using System.Diagnostics;
using System.Reflection;

namespace StutterProfiler
{
    internal class Hook
    {
        public string Mod;
        public string Label;
        public long FrameTicks;
        public long TotalTicks;
        public long MaxTicks;
        public int Spikes;
        public bool Touched;
    }

    internal static class Profiler
    {
        private const int MaxDepth = 64;

        internal static readonly Dictionary<IntPtr, Hook> Hooks = new();
        internal static readonly List<Hook> Touched = new(256);
        internal static int MainThread;
        internal static bool Active;

        private static readonly Hook[] stackHook = new Hook[MaxDepth];
        private static readonly long[] stackStart = new long[MaxDepth];
        private static readonly long[] stackChild = new long[MaxDepth];
        private static int depth;

        // Harmony prefix/finalizer pair put on every instrumented method.
        // The finalizer runs even if the method throws, so the stack can't get out of step.
        internal static void Prefix(MethodBase __originalMethod)
        {
            if (!Active || Environment.CurrentManagedThreadId != MainThread)
                return;
            if (depth < MaxDepth)
            {
                Hooks.TryGetValue(__originalMethod.MethodHandle.Value, out stackHook[depth]);
                stackChild[depth] = 0;
                stackStart[depth] = Stopwatch.GetTimestamp();
            }
            depth++;
        }

        internal static void Finalizer()
        {
            if (Environment.CurrentManagedThreadId != MainThread || depth == 0)
                return;
            depth--;
            if (depth >= MaxDepth)
                return;

            long elapsed = Stopwatch.GetTimestamp() - stackStart[depth];
            // exclusive time: a mod's OnUpdate that calls into another mod's patch only gets its own share
            if (depth > 0)
                stackChild[depth - 1] += elapsed;

            var hook = stackHook[depth];
            if (hook == null)
                return;
            hook.FrameTicks += elapsed - stackChild[depth];
            if (!hook.Touched)
            {
                hook.Touched = true;
                Touched.Add(hook);
            }
        }

        // throws away the current frame's timings without adding them to the totals
        internal static void DiscardFrame()
        {
            for (int i = 0; i < Touched.Count; i++)
            {
                Touched[i].FrameTicks = 0;
                Touched[i].Touched = false;
            }
            Touched.Clear();
            depth = 0;
        }

        // called once per frame, after the spike check has read FrameTicks
        internal static void EndFrame()
        {
            for (int i = 0; i < Touched.Count; i++)
            {
                var h = Touched[i];
                h.TotalTicks += h.FrameTicks;
                if (h.FrameTicks > h.MaxTicks)
                    h.MaxTicks = h.FrameTicks;
                h.FrameTicks = 0;
                h.Touched = false;
            }
            Touched.Clear();
            depth = 0;
        }
    }
}
