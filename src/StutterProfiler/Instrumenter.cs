using System.Reflection;
using HarmonyLib;
using MelonLoader;
using UnityEngine;

namespace StutterProfiler
{
    internal static class Instrumenter
    {
        private static readonly string[] callbacks = { "OnUpdate", "OnLateUpdate", "OnFixedUpdate", "OnGUI" };
        private static readonly string[] unityMessages = { "Update", "LateUpdate", "FixedUpdate", "OnGUI" };
        private static readonly HashSet<IntPtr> done = new();
        private static readonly HashSet<string> warned = new();
        private static readonly Dictionary<Assembly, string> modNames = new();

        internal static int Failures;
        private static readonly HashSet<IntPtr> deferred = new();
        private static readonly HashSet<Assembly> skippedAssemblies = new();

        private static HarmonyLib.Harmony harmony;
        private static HarmonyMethod prefix;
        private static HarmonyMethod finalizer;

        internal static bool Inited => harmony != null;
        internal static int Deferred => deferred.Count;

        internal static void Init(HarmonyLib.Harmony instance)
        {
            if (harmony != null)
                return;
            harmony = instance;
            prefix = new HarmonyMethod(AccessTools.Method(typeof(Profiler), nameof(Profiler.Prefix)), Priority.First);
            finalizer = new HarmonyMethod(AccessTools.Method(typeof(Profiler), nameof(Profiler.Finalizer)), Priority.Last);
        }

        // safe to call repeatedly, only methods we haven't seen yet get patched
        internal static int Scan(bool patches)
        {
            int before = done.Count;
            var self = typeof(Instrumenter).Assembly;
            string json = Settings.settings != null
                ? Settings.settings.JsonPath
                : Path.Combine(MelonLoader.Utils.MelonEnvironment.ModsDirectory, "StutterProfiler", "StutterProfiler.json");
            SkipList.Load(json);

            var loaded = new List<string>();
            foreach (var melon in MelonBase.RegisteredMelons)
            {
                var asm = melon.MelonAssembly.Assembly;
                if (asm == self)
                    continue;
                string mod = melon.Info.Name;
                loaded.Add(mod);
                loaded.Add(asm.GetName().Name);
                if (SkipList.Contains(mod) || SkipList.Contains(asm.GetName().Name))
                {
                    skippedAssemblies.Add(asm);
                    SkipList.Note(mod);
                    continue;
                }
                modNames.TryAdd(asm, mod);

                var type = melon.GetType();
                foreach (var name in callbacks)
                {
                    var m = type.GetMethod(name, BindingFlags.Instance | BindingFlags.Public, null, Type.EmptyTypes, null);
                    // not overridden, still MelonBase's empty method
                    if (m == null || m.DeclaringType.Assembly == typeof(MelonBase).Assembly)
                        continue;
                    Wrap(m, mod, name);
                }
            }

            SkipList.NoteMissing(loaded);

            foreach (var (asm, mod) in modNames.ToList())
                ScanComponents(asm, mod);

            if (patches)
                ScanPatches(self);

            return done.Count - before;
        }

        // MonoBehaviours a mod registered with ClassInjector, their Update etc. are plain managed methods
        private static void ScanComponents(Assembly asm, string mod)
        {
            Type[] types;
            try { types = asm.GetTypes(); }
            catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); }

            foreach (var type in types)
            {
                if (type.ContainsGenericParameters || !type.IsSubclassOf(typeof(MonoBehaviour)))
                    continue;
                foreach (var name in unityMessages)
                {
                    var m = type.GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
                    if (m != null)
                        Wrap(m, mod, $"{type.Name}.{name}");
                }
            }
        }

        private static void ScanPatches(Assembly self)
        {
            foreach (var original in HarmonyLib.Harmony.GetAllPatchedMethods().ToList())
            {
                var info = HarmonyLib.Harmony.GetPatchInfo(original);
                if (info == null)
                    continue;
                string target = $"{original.DeclaringType?.Name}.{original.Name}";
                WrapPatches(info.Prefixes, "prefix", target, self);
                WrapPatches(info.Postfixes, "postfix", target, self);
                WrapPatches(info.Finalizers, "finalizer", target, self);
            }
        }

        private static void WrapPatches(IEnumerable<Patch> list, string kind, string target, Assembly self)
        {
            foreach (var patch in list)
            {
                var m = patch.PatchMethod;
                var asm = m.DeclaringType?.Assembly;
                if (patch.owner == harmony.Id || asm == null || asm == self || IsFramework(asm))
                    continue;
                if (m.ContainsGenericParameters || m.DeclaringType.ContainsGenericParameters || m.GetMethodBody() == null)
                    continue;
                // UserLibs helpers aren't melons, fall back to the harmony id / assembly name
                if (!modNames.TryGetValue(asm, out var mod))
                    mod = asm.GetName().Name;
                if (skippedAssemblies.Contains(asm) || SkipList.Contains(mod) || SkipList.Contains(asm.GetName().Name))
                {
                    skippedAssemblies.Add(asm);
                    SkipList.Note(mod);
                    continue;
                }
                Wrap(m, mod, $"{kind} {target}");
            }
        }

        private static bool IsFramework(Assembly asm)
        {
            string name = asm.GetName().Name;
            return name == "MelonLoader" || name == "0Harmony" || name.StartsWith("Il2CppInterop") || name.StartsWith("MonoMod");
        }

        // Harmony.Patch can run a type's static constructor. During startup that happens
        // before the game is ready, which is what broke ExtraGraphicsSettings. Those
        // methods are left for the scan after a save is loaded.
        private static bool ShouldDefer(MethodBase m)
        {
            return LoadTiming.DeferCctors && m.DeclaringType?.TypeInitializer != null;
        }

        private static void Wrap(MethodBase m, string mod, string label)
        {
            var key = m.MethodHandle.Value;
            if (ShouldDefer(m))
            {
                if (deferred.Add(key) && warned.Add("cctor " + mod))
                    MelonLogger.Msg($"Deferring {mod} methods in classes with a static constructor until a save is loaded (e.g. {m.DeclaringType.Name}.{m.Name}).");
                return;
            }
            // keyed by handle, the same method can come back as different MethodInfo objects
            if (!done.Add(key))
                return;
            deferred.Remove(key);
            try
            {
                Profiler.Hooks[key] = new Hook { Mod = mod, Label = label };
                harmony.Patch(m, prefix: prefix, finalizer: finalizer);
            }
            catch (Exception e)
            {
                Profiler.Hooks.Remove(key);
                if (warned.Add(mod))
                    MelonLogger.Warning($"Couldn't instrument {mod} ({label}): {e.Message}. Further failures for this mod are counted but not logged.");
                Failures++;
            }
        }
    }
}
