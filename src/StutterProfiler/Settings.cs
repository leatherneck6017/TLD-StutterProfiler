using System;
using System.IO;
using System.Reflection;
using System.Text;
using MelonLoader;
using ModSettings;

namespace StutterProfiler
{
    internal sealed class StutterProfilerSettings : JsonModSettings
    {
        // keep the json next to the dll in Mods/StutterProfiler instead of the Mods root
        public StutterProfilerSettings() : base(Path.Combine("StutterProfiler", "StutterProfiler")) { }

        [Section("General")]

        [Name("Enabled")]
        [Description("Turns the profiler on or off. While off it times nothing and logs nothing.")]
        public bool enabled = true;

        [Name("Load Timing")]
        [Description("Times mods during startup, the main menu and save load, then writes a summary once you're in game. Takes effect on the next game start.")]
        public bool loadTiming = true;

        [Section("In-Game Alerts")]

        [Name("In-Game Alerts")]
        [Description("Shows a short message on screen naming the likely cause when a big stutter happens. Turn this off to only use the log.")]
        public bool alertsEnabled = false;

        [Name("Alert Threshold")]
        [Description("A frame at least this long (in milliseconds) shows an alert. A normal frame at 60 FPS is about 17 ms.")]
        [Slider(25f, 500f, 20, NumberFormat = "{0,3:D} MS")]
        public int alertThresholdMs = 50;

        [Name("Alert Cooldown")]
        [Description("Minimum number of seconds between alerts, so a burst of stutters only shows one message.")]
        [Slider(5f, 60f, 12, NumberFormat = "{0,2:D} S")]
        public int alertCooldownSeconds = 10;

        [Section("Log")]

        [Name("Log Threshold")]
        [Description("A frame at least this long (in milliseconds) writes a SPIKE line to the Stutter Profiler log file.")]
        [Slider(10f, 100f, 19, NumberFormat = "{0,3:D} MS")]
        public int logThresholdMs = 25;

        [Name("Instant Log")]
        [Description("When a frame exceeds the log threshold, also write a SPIKE line immediately to the MelonLoader log. The once-a-minute summary still runs.")]
        public bool instantLog = false;

        [Name("Top N")]
        [Description("How many of the biggest time users each SPIKE line lists.")]
        [Slider(1f, 10f, 10, NumberFormat = "{0,2:D}")]
        public int topN = 5;

        [Name("Summary Interval")]
        [Description("Seconds between summaries of total time per mod. 0 only writes the summary when you quit the game.")]
        [Slider(0f, 300f, 11, NumberFormat = "{0,3:D} S")]
        public int summaryIntervalSeconds = 60;

        [Section("Advanced")]

        [Name("Instrument Harmony Patches")]
        [Description("Also times the Harmony patches other mods install, not just their update methods. Switching this off only takes full effect after a restart.")]
        public bool instrumentPatches = true;

        // not a menu field: ModSettings has no text box. Lives in this same JSON file as skippedMods.
        internal string skippedMods = "";

        internal string JsonPath => jsonPath;

        protected override void OnChange(FieldInfo field, object oldValue, object newValue)
        {
            if (field.Name == nameof(summaryIntervalSeconds))
                StutterProfilerMod.SummaryIntervalChanged();
        }

        protected override void OnConfirm()
        {
            base.OnConfirm();
            SkipList.Write(jsonPath, skippedMods);
            Prefs.SyncLoadTiming(loadTiming);
        }
    }

    internal static class Settings
    {
        internal static StutterProfilerSettings settings;

        internal static void OnLoad()
        {
            string dir = Path.Combine(MelonLoader.Utils.MelonEnvironment.ModsDirectory, "StutterProfiler");
            string dest = Path.Combine(dir, "StutterProfiler.json");
            string legacy = Path.Combine(MelonLoader.Utils.MelonEnvironment.ModsDirectory, "StutterProfiler.json");
            Directory.CreateDirectory(dir);
            // move an older Mods/StutterProfiler.json into the folder if we haven't already
            if (File.Exists(legacy) && !File.Exists(dest))
                File.Move(legacy, dest);
            try
            {
                settings = new StutterProfilerSettings();
            }
            catch (Exception e)
            {
                // an unreadable json would leave us with no settings, so start fresh
                MelonLogger.Warning("Couldn't read StutterProfiler.json, resetting to defaults: " + e.GetBaseException().Message);
                if (File.Exists(dest))
                    File.Delete(dest);
                settings = new StutterProfilerSettings();
            }
            SkipList.Load(settings.JsonPath);
            SkipList.Write(settings.JsonPath, settings.skippedMods);
            settings.AddToModSettings("Stutter Profiler");
            Prefs.SyncLoadTiming(settings.loadTiming);
        }
    }

    // Load timing has to be readable in OnEarlyInitializeMelon, before the Mod Settings page exists.
    // SaveToFile is called immediately so the entry is in MelonPreferences.cfg even if the game is killed later.
    internal static class Prefs
    {
        private static MelonPreferences_Entry<bool> loadTiming;
        private static MelonPreferences_Entry<int> spikeLogInterval;

        internal static bool HasLoadTiming => loadTiming != null;
        internal static bool LoadTiming => loadTiming != null && loadTiming.Value;
        internal static int SpikeLogInterval => spikeLogInterval != null ? Math.Max(0, spikeLogInterval.Value) : 60;

        internal static bool LoadEarly()
        {
            var cat = MelonPreferences.CreateCategory("StutterProfiler", "Stutter Profiler");
            loadTiming = cat.CreateEntry("LoadTiming", true, "Load Timing", "Times mods during startup, the main menu and save load, then writes a summary once you're in game. Takes effect on the next game start.");
            spikeLogInterval = cat.CreateEntry("SpikeLogInterval", 60, "Spike Log Interval",
                "Seconds between MelonLoader log summaries of spikes. Each spike is still written to the StutterProfiler log file. 0 never prints a spike summary to the Melon log.");
            cat.SaveToFile(false);
            return loadTiming.Value;
        }

        internal static void SyncLoadTiming(bool value)
        {
            if (loadTiming == null || loadTiming.Value == value)
                return;
            loadTiming.Value = value;
            loadTiming.Category.SaveToFile(false);
        }
    }

    // comma-separated list of mod names the profiler should leave alone
    internal static class SkipList
    {
        private static readonly HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> noted = new(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> missing = new(StringComparer.OrdinalIgnoreCase);

        internal static IEnumerable<string> Names => names;
        internal static bool Contains(string name) => name != null && names.Contains(name);

        internal static void Note(string mod)
        {
            if (noted.Add(mod))
                Report.Line($"Not timing {mod} (listed in skippedMods).");
        }

        internal static void NoteMissing(IEnumerable<string> loaded)
        {
            var have = new HashSet<string>(loaded, StringComparer.OrdinalIgnoreCase);
            foreach (var name in names)
            {
                if (!have.Contains(name) && missing.Add(name))
                    Report.Line($"skippedMods lists \"{name}\", but no loaded mod has that name.");
            }
        }

        internal static void Load(string path)
        {
            names.Clear();
            string raw = Read(path);
            if (Settings.settings != null)
                Settings.settings.skippedMods = raw;
            foreach (var part in raw.Split(','))
            {
                string n = part.Trim();
                if (n.Length > 0)
                    names.Add(n);
            }
        }

        internal static void Write(string path, string value)
        {
            if (!File.Exists(path))
                return;
            string json = File.ReadAllText(path);
            string entry = "\"skippedMods\": " + Quote(value ?? "");
            int key = IndexOfKey(json, "skippedMods");
            if (key >= 0)
            {
                int colon = json.IndexOf(':', key);
                int start = SkipSpace(json, colon + 1);
                int end = EndOfJsonString(json, start);
                if (end < 0)
                    return;
                json = json.Substring(0, start) + Quote(value ?? "") + json.Substring(end);
            }
            else
            {
                int close = json.LastIndexOf('}');
                if (close < 0)
                    return;
                string before = json.Substring(0, close).TrimEnd();
                string after = json.Substring(close);
                if (!before.EndsWith(','))
                    before += ",";
                json = before + "\n\t" + entry + "\n" + after;
            }
            File.WriteAllText(path, json);
        }

        private static string Read(string path)
        {
            if (!File.Exists(path))
                return "";
            string json = File.ReadAllText(path);
            int key = IndexOfKey(json, "skippedMods");
            if (key < 0)
                return "";
            int colon = json.IndexOf(':', key);
            int start = SkipSpace(json, colon + 1);
            int end = EndOfJsonString(json, start);
            return start >= 0 && end > start ? Unquote(json.Substring(start, end - start)) : "";
        }

        private static int IndexOfKey(string json, string key)
        {
            string token = "\"" + key + "\"";
            int i = 0;
            while ((i = json.IndexOf(token, i, StringComparison.Ordinal)) >= 0)
            {
                int after = SkipSpace(json, i + token.Length);
                if (after < json.Length && json[after] == ':')
                    return i;
                i += token.Length;
            }
            return -1;
        }

        private static int SkipSpace(string s, int i)
        {
            while (i < s.Length && char.IsWhiteSpace(s[i]))
                i++;
            return i;
        }

        // start points at the opening quote; returns the index just past the closing quote, or -1
        private static int EndOfJsonString(string s, int start)
        {
            if (start >= s.Length || s[start] != '"')
                return -1;
            for (int i = start + 1; i < s.Length; i++)
            {
                if (s[i] == '\\')
                {
                    i++;
                    continue;
                }
                if (s[i] == '"')
                    return i + 1;
            }
            return -1;
        }

        private static string Quote(string value)
        {
            var sb = new StringBuilder(value.Length + 2);
            sb.Append('"');
            foreach (char c in value)
            {
                if (c == '"' || c == '\\')
                    sb.Append('\\');
                sb.Append(c);
            }
            return sb.Append('"').ToString();
        }

        private static string Unquote(string quoted)
        {
            if (quoted.Length < 2 || quoted[0] != '"')
                return quoted;
            var sb = new StringBuilder(quoted.Length);
            for (int i = 1; i < quoted.Length - 1; i++)
            {
                if (quoted[i] == '\\' && i + 1 < quoted.Length - 1)
                    sb.Append(quoted[++i]);
                else
                    sb.Append(quoted[i]);
            }
            return sb.ToString();
        }
    }
}
