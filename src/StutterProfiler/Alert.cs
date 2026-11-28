using System.Diagnostics;
using Il2Cpp;

namespace StutterProfiler
{
    internal static class Alert
    {
        private static long nextAllowed;

        internal static bool Ready() => Stopwatch.GetTimestamp() >= nextAllowed && !GameManager.IsMainMenuActive() && GameManager.HasPlayerObject();

        internal static void Show(string text, int cooldownSeconds)
        {
            nextAllowed = Stopwatch.GetTimestamp() + cooldownSeconds * Stopwatch.Frequency;
            HUDMessage.AddMessage(text, 4f, true, false);
        }
    }
}
