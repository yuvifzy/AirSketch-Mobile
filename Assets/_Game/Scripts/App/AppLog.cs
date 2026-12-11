using System.Diagnostics;

namespace AirSketch.App
{
    /// <summary>
    /// Central logger for App/View/UI. Info logs are compiled out unless
    /// <c>AIRSKETCH_VERBOSE</c> is defined; Warnings and Errors are always enabled.
    /// </summary>
    public static class AppLog
    {
        [Conditional("AIRSKETCH_VERBOSE")]
        public static void Info(string message)
        {
#if UNITY_5_3_OR_NEWER
            UnityEngine.Debug.Log(message);
#endif
        }

        public static void Warning(string message)
        {
#if UNITY_5_3_OR_NEWER
            UnityEngine.Debug.LogWarning(message);
#endif
        }

        public static void Error(string message)
        {
#if UNITY_5_3_OR_NEWER
            UnityEngine.Debug.LogError(message);
#endif
        }
    }
}
