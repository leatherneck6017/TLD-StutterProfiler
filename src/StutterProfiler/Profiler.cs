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
        public long LoadTicks;
        public long LoadMaxTicks;
        public int LoadCalls;
    }

    internal static class Profiler
    {
        private const int MaxDepth = 64;

        internal static readonly Dictionary<IntPtr, Hook> Hooks = new();
        internal static readonly List<Hook> Touched = new(256);
        // init callbacks share one MelonBase method across every mod, so they're keyed by name
        internal static readonly Dictionary<(string, string), Hook> NamedHooks = new();
        internal static int MainThread;
        internal static bool Active;

        private static readonly Hook[] stackHook = new Hook[MaxDepth];
        private static readonly long[] stackStart = new long[MaxDepth];
        private static readonly long[] stackChild = new long[MaxDepth];
        private static int depth;

        // Harmony prefix/finalizer pair put on every instrumented method.
        // The finalizer runs even if the method throws, so the stack can't get out of step.
        internal static bool Recording => Active || LoadTiming.Active;

        internal static Hook Named(string mod, string label)
        {
            var key = (mod, label);
            if (!NamedHooks.TryGetValue(key, out var hook))
            {
                hook = new Hook { Mod = mod, Label = label };
                NamedHooks[key] = hook;
            }
            return hook;
        }

        internal static IEnumerable<Hook> AllHooks()
        {
            foreach (var h in Hooks.Values)
                yield return h;
            foreach (var h in NamedHooks.Values)
                yield return h;
        }

        internal static void Prefix(MethodBase __originalMethod)
        {
            if (!Recording || Environment.CurrentManagedThreadId != MainThread)
                return;
            Hooks.TryGetValue(__originalMethod.MethodHandle.Value, out var hook);
            Push(hook);
        }

        // used for melon init callbacks, where one method (LoaderInitialized) serves every mod
        internal static void Push(Hook hook)
        {
            if (depth < MaxDepth)
            {
                stackHook[depth] = hook;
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
            long exclusive = elapsed - stackChild[depth];
            hook.FrameTicks += exclusive;
            if (!hook.Touched)
            {
                hook.Touched = true;
                Touched.Add(hook);
            }
            if (LoadTiming.Active)
            {
                hook.LoadTicks += exclusive;
                hook.LoadCalls++;
                if (exclusive > hook.LoadMaxTicks)
                    hook.LoadMaxTicks = exclusive;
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
