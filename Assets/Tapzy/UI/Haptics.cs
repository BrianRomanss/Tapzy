using UnityEngine;

namespace Tapzy.UI
{
    /// <summary>
    /// Phone vibration in three strengths (GDD feedback toolkit): Light for a tick or a placement,
    /// Medium for a release or a clear, Strong for a big moment. Off in the editor and on desktop.
    /// The player can turn it off from the pause menu.
    /// </summary>
    public static class Haptics
    {
        const string Key = "tapzy_haptics";

        public static bool Enabled
        {
            get => PlayerPrefs.GetInt(Key, 1) == 1;
            set => PlayerPrefs.SetInt(Key, value ? 1 : 0);
        }

        public static void Light() => Pulse(12, 70);
        public static void Medium() => Pulse(25, 150);
        public static void Strong() => Pulse(45, 255);

#if UNITY_ANDROID && !UNITY_EDITOR
        static AndroidJavaObject vibrator;
        static int sdk;
        static bool failed;
#endif

        static void Pulse(long milliseconds, int amplitude)
        {
            if (!Enabled) return;
#if UNITY_ANDROID && !UNITY_EDITOR
            if (failed) return;
            try
            {
                if (vibrator == null)
                {
                    using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                    using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                        vibrator = activity.Call<AndroidJavaObject>("getSystemService", "vibrator");
                    using (var version = new AndroidJavaClass("android.os.Build$VERSION"))
                        sdk = version.GetStatic<int>("SDK_INT");
                }
                if (sdk >= 26)
                {
                    using (var effects = new AndroidJavaClass("android.os.VibrationEffect"))
                    using (var effect = effects.CallStatic<AndroidJavaObject>("createOneShot", milliseconds, amplitude))
                        vibrator.Call("vibrate", effect);
                }
                else vibrator.Call("vibrate", milliseconds);
            }
            catch (System.Exception)
            {
                failed = true; // no vibrator, or the call is not allowed: stay quiet from now on
            }
#elif UNITY_IOS && !UNITY_EDITOR
            if (amplitude >= 200) Handheld.Vibrate();
#endif
        }

#if UNITY_ANDROID || UNITY_IOS
        /// <summary>Never called. Referencing Handheld.Vibrate makes Unity add the VIBRATE permission to the Android manifest.</summary>
        internal static void KeepVibratePermission() => Handheld.Vibrate();
#endif
    }
}
