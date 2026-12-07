using System;

namespace AirSketch.Platform
{
    public static class AndroidHaptics
    {
        public static void Vibrate(int milliseconds, int amplitude)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (milliseconds <= 0)
                throw new ArgumentOutOfRangeException(nameof(milliseconds), "Duration must be positive.");
            if (amplitude < 1 || amplitude > 255)
                throw new ArgumentOutOfRangeException(nameof(amplitude), "Amplitude must be between 1 and 255.");

            try
            {
                using (var playerClass = new UnityEngine.AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = playerClass.GetStatic<UnityEngine.AndroidJavaObject>("currentActivity"))
                using (var versionClass = new UnityEngine.AndroidJavaClass("android.os.Build$VERSION"))
                {
                    int sdkVersion = versionClass.GetStatic<int>("SDK_INT");
                    UnityEngine.AndroidJavaObject vibrator;

                    if (sdkVersion >= 31)
                    {
                        using (var manager = activity.Call<UnityEngine.AndroidJavaObject>(
                                   "getSystemService", "vibrator_manager"))
                        {
                            vibrator = manager.Call<UnityEngine.AndroidJavaObject>("getDefaultVibrator");
                        }
                    }
                    else
                    {
                        vibrator = activity.Call<UnityEngine.AndroidJavaObject>(
                            "getSystemService", "vibrator");
                    }

                    using (vibrator)
                    {
                        if (sdkVersion >= 26)
                        {
                            using (var effectClass = new UnityEngine.AndroidJavaClass("android.os.VibrationEffect"))
                            {
                                int effectiveAmplitude = vibrator.Call<bool>("hasAmplitudeControl")
                                    ? amplitude
                                    : effectClass.GetStatic<int>("DEFAULT_AMPLITUDE");
                                using (var effect = effectClass.CallStatic<UnityEngine.AndroidJavaObject>(
                                           "createOneShot", (long)milliseconds, effectiveAmplitude))
                                {
                                    vibrator.Call("vibrate", effect);
                                }
                            }
                        }
                        else
                        {
                            vibrator.Call("vibrate", (long)milliseconds);
                        }
                    }
                }
            }
            catch (UnityEngine.AndroidJavaException exception)
            {
                UnityEngine.Debug.LogWarning(
                    $"Android vibration is unavailable: {exception.Message}");
            }
#endif
        }
    }
}
