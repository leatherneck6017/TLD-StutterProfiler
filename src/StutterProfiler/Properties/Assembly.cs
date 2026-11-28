using MelonLoader;

[assembly: MelonInfo(typeof(StutterProfiler.StutterProfilerMod), "StutterProfiler", "1.0.0", "leatherneck6017")]
[assembly: MelonGame("Hinterland", "TheLongDark")]
// ModSettings has to load first so its settings page can be created
[assembly: MelonAdditionalDependencies("ModSettings")]
// run our OnUpdate before every other mod so one frame window covers all of their callbacks
[assembly: MelonPriority(-10000)]
