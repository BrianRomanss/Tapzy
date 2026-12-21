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

        /// <summary>A barely-there tick: aim snapping, a countdown second, a selection.</summary>
        public static void Tick() => Pulse(6, 45);

        /// <summary>Two quick taps: a booster unlocked, a group assigned, a combo shot.</summary>
        public static void Double() => Pattern(new long[] { 0, 18, 70, 18 }, new[] { 0, 160, 0, 160 });

        /// <summary>A heavy, dull double buzz: a foul or an error.</summary>
        public static void Buzz() => Pattern(new long[] { 0, 50, 60, 50 }, new[] { 0, 210, 0, 210 });

        /// <summary>A long celebratory pulse and a light settle tap: a win, a level up, a perfect clear.</summary>
        public static void Celebrate() => Pattern(new long[] { 0, 90, 90, 16 }, new[] { 0, 255, 0, 90 });

        /// <summary>An impact that grows punchier with each combo step (1, 2, 3...).</summary>
        public static void Ramp(int step) => Pulse(10 + 5 * Mathf.Clamp(step, 0, 8), Mathf.Min(255, 70 + 25 * Mathf.Clamp(step, 0, 8)));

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

        /// <summary>Alternating off/on times in ms (starting with a delay) and their strengths, played once.</summary>
        static void Pattern(long[] timings, int[] amplitudes)
        {
            if (!Enabled) return;
#if UNITY_ANDROID && !UNITY_EDITOR
            if (failed) return;
            try
            {
                if (vibrator == null)
                {
                    Pulse(1, 1); // sets up the vibrator
                    if (vibrator == null) return;
                }
                if (sdk >= 26)
                {
                    using (var effects = new AndroidJavaClass("android.os.VibrationEffect"))
                    using (var effect = effects.CallStatic<AndroidJavaObject>("createWaveform", timings, amplitudes, -1))
                        vibrator.Call("vibrate", effect);
                }
                else vibrator.Call("vibrate", timings, -1);
            }
            catch (System.Exception)
            {
                failed = true;
            }
#elif UNITY_IOS && !UNITY_EDITOR
            var strongest = 0;
            foreach (var a in amplitudes) strongest = Mathf.Max(strongest, a);
            if (strongest >= 200) Handheld.Vibrate();
#endif
        }

#if UNITY_ANDROID || UNITY_IOS
        /// <summary>Never called. Referencing Handheld.Vibrate makes Unity add the VIBRATE permission to the Android manifest.</summary>
        internal static void KeepVibratePermission() => Handheld.Vibrate();
#endif
    }
}
