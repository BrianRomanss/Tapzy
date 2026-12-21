using System;
using System.Collections.Generic;
using UnityEngine;

namespace HyperSpace.Notifications
{
    /// <summary>
    /// The whole notifications API. Nothing to set up: Unity Mobile Notifications on Android and iOS, a log in
    /// the editor. The usual way is to plan reminders each time the game goes to the background; they are
    /// cancelled again when it comes back, so nothing fires while the player is playing.
    /// <code>
    /// Notifications.Planning += plan =>
    /// {
    ///     plan.Add("daily", "Your reward is ready", "Tap to collect today's coins", plan.At(1, 10));
    ///     plan.Add("comeback", "We miss you", "New levels are waiting", TimeSpan.FromDays(3));
    /// };
    /// Notifications.RequestPermission(granted => { });   // at a good moment, not on first launch
    /// Notifications.Opened += data => { if (data == "daily") ShowDailyReward(); };
    /// </code>
    /// </summary>
    public static class Notifications
    {
        const string EnabledKey = "hyperspace.notifications.enabled";
        const string AskedKey = "hyperspace.notifications.asked";
        const string PlannedKey = "hyperspace.notifications.planned";
        const string ManualKey = "hyperspace.notifications.manual";

        static INotificationBackend backend;
        static bool openedHandled;

        /// <summary>Set before first use to post through something else. Return null to fall through.</summary>
        public static Func<INotificationBackend> BackendFactory;

        /// <summary>Set by the mobile part of this package on Android and iOS.</summary>
        internal static Func<INotificationBackend> MobileFactory;

        /// <summary>Local time used for planning. Tests replace it.</summary>
        public static Func<DateTime> Clock = () => DateTime.Now;

        /// <summary>Raised when the game goes to the background (and by <see cref="PlanNow"/>). Add reminders to the plan.</summary>
        public static event Action<NotificationPlan> Planning;

        /// <summary>Raised with a notification's data when the player opens the game by tapping it.</summary>
        public static event Action<string> Opened;

        /// <summary>The data of the notification that opened the game this time, or null.</summary>
        public static string OpenedWith { get; private set; }

        public static NotificationsSettings Settings => NotificationsSettings.Load();

        public static INotificationBackend Backend
        {
            get
            {
                if (backend != null) return backend;
                backend = BackendFactory?.Invoke();
                if (backend == null && !Application.isEditor) backend = MobileFactory?.Invoke();
                if (backend == null) backend = new LogBackend();
                try { backend.Initialize(Settings); }
                catch (Exception e)
                {
                    Debug.LogWarning("HyperSpace Notifications: " + backend.Name + " failed to start (" + e.Message + "); using the log.");
                    backend = new LogBackend();
                }
                return backend;
            }
        }

        /// <summary>Posts through <paramref name="b"/> from now on (tests, or your own backend). Null goes back to the default choice.</summary>
        public static void UseBackend(INotificationBackend b)
        {
            backend = b;
            b?.Initialize(Settings);
        }

        /// <summary>"Mobile", "Log", or your own backend's name.</summary>
        public static string BackendName => Backend.Name;

        /// <summary>The player's own switch, saved on the device (default on). Turning it off cancels everything this package scheduled.</summary>
        public static bool Enabled
        {
            get => PlayerPrefs.GetInt(EnabledKey, 1) == 1;
            set
            {
                PlayerPrefs.SetInt(EnabledKey, value ? 1 : 0);
                PlayerPrefs.Save();
                if (!value) CancelAll();
            }
        }

        public static NotificationPermission Permission => Backend.Permission;

        /// <summary>True once <see cref="RequestPermission"/> has been called on this device.</summary>
        public static bool PermissionAsked => PlayerPrefs.GetInt(AskedKey, 0) == 1;

        /// <summary>Shows the system prompt where the platform has one (Android 13+, iOS). Calls back at once when already decided.</summary>
        public static void RequestPermission(Action<bool> done = null)
        {
            PlayerPrefs.SetInt(AskedKey, 1);
            PlayerPrefs.Save();
            Backend.RequestPermission(granted => done?.Invoke(granted));
        }

        /// <summary>Records that the game offered notifications without showing the system prompt (the player said "not now" to your own popup).</summary>
        public static void MarkPermissionAsked()
        {
            PlayerPrefs.SetInt(AskedKey, 1);
            PlayerPrefs.Save();
        }

        /// <summary>Opens the phone's notification settings for this app (for a player who said no earlier).</summary>
        public static void OpenSystemSettings() => Backend.OpenSystemSettings();

        // ---------- one-off notifications ----------

        /// <summary>Schedules a notification at local time <paramref name="when"/>, replacing any earlier one with the same key. Kept until it fires or is cancelled.</summary>
        public static void Schedule(string key, string title, string body, DateTime when, string data = null, bool respectQuietHours = true)
        {
            if (!Enabled || string.IsNullOrEmpty(key)) return;
            if (respectQuietHours) when = OutsideQuietHours(when, Settings.quietFromHour, Settings.quietToHour);
            if (when <= Clock()) return;
            var id = IdFor(key);
            Backend.Schedule(id, title, body, when, data);
            Remember(ManualKey, id, true);
        }

        public static void Schedule(string key, string title, string body, TimeSpan delay, string data = null, bool respectQuietHours = true) =>
            Schedule(key, title, body, Clock() + delay, data, respectQuietHours);

        public static void Cancel(string key)
        {
            var id = IdFor(key);
            Backend.Cancel(id);
            Remember(ManualKey, id, false);
            Remember(PlannedKey, id, false);
        }

        /// <summary>Cancels every notification this package scheduled, planned or one-off.</summary>
        public static void CancelAll()
        {
            CancelPlanned();
            foreach (var id in Ids(ManualKey)) Backend.Cancel(id);
            PlayerPrefs.DeleteKey(ManualKey);
            PlayerPrefs.Save();
        }

        // ---------- planning ----------

        /// <summary>
        /// Cancels the last plan and builds a new one from the <see cref="Planning"/> handlers. Runs by itself when
        /// the game goes to the background; call it yourself only to test. Returns what was scheduled.
        /// </summary>
        public static List<NotificationPlan.Item> PlanNow()
        {
            CancelPlanned();
            var plan = new NotificationPlan(Clock());
            if (!Enabled || Backend.Permission == NotificationPermission.Denied) return new List<NotificationPlan.Item>();
            if (Planning != null)
                foreach (Action<NotificationPlan> handler in Planning.GetInvocationList())
                {
                    try { handler(plan); }
                    catch (Exception e) { Debug.LogException(e); }
                }
            var items = plan.Resolve(Settings);
            var ids = new List<int>();
            foreach (var i in items)
            {
                var id = IdFor(i.key);
                Backend.Schedule(id, i.title, i.body, i.when, i.data);
                ids.Add(id);
            }
            PlayerPrefs.SetString(PlannedKey, string.Join(",", ids));
            PlayerPrefs.Save();
            return items;
        }

        /// <summary>Cancels the reminders from the last plan (one-off notifications stay).</summary>
        public static void CancelPlanned()
        {
            foreach (var id in Ids(PlannedKey)) Backend.Cancel(id);
            PlayerPrefs.DeleteKey(PlannedKey);
            PlayerPrefs.Save();
        }

        // ---------- helpers ----------

        /// <summary>
        /// Moves <paramref name="when"/> out of the quiet hours [from, to) to <paramref name="to"/> o'clock.
        /// from == to means no quiet hours. Spans midnight when from > to (e.g. 22 to 9).
        /// </summary>
        public static DateTime OutsideQuietHours(DateTime when, int from, int to)
        {
            if (from == to) return when;
            var h = when.Hour;
            var quiet = from < to ? h >= from && h < to : h >= from || h < to;
            if (!quiet) return when;
            var day = when.Date;
            if (from > to && h >= from) day = day.AddDays(1); // evening part: wake up tomorrow
            return day.AddHours(to);
        }

        /// <summary>The platform id a key maps to: a stable positive hash, the same on every run and device.</summary>
        public static int IdFor(string key)
        {
            unchecked
            {
                var hash = 2166136261u;
                foreach (var c in key ?? "") hash = (hash ^ c) * 16777619u;
                var id = (int)(hash & 0x7fffffff);
                return id == 0 ? 1 : id;
            }
        }

        static IEnumerable<int> Ids(string prefKey)
        {
            foreach (var part in PlayerPrefs.GetString(prefKey, "").Split(','))
                if (int.TryParse(part, out var id)) yield return id;
        }

        static void Remember(string prefKey, int id, bool add)
        {
            var list = new List<int>(Ids(prefKey));
            list.Remove(id);
            if (add) list.Add(id);
            PlayerPrefs.SetString(prefKey, string.Join(",", list));
            PlayerPrefs.Save();
        }

        internal static void OnStart()
        {
            if (Settings.askPermissionOnStart && !PermissionAsked) RequestPermission();
            OnResume();
        }

        internal static void OnResume()
        {
            var b = Backend;
            if (Settings.clearWhenOpened)
            {
                CancelPlanned();
                b.ClearDelivered();
            }
            b.QueryOpened(data =>
            {
                if (string.IsNullOrEmpty(data)) return;
                OpenedWith = data;
                Opened?.Invoke(data);
            });
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            backend = null;
            openedHandled = false;
            OpenedWith = null;
            Planning = null;
            Opened = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoStart()
        {
            if (Application.isBatchMode || openedHandled) return;
            openedHandled = true;
            var go = new GameObject("HyperSpace Notifications");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideInHierarchy;
            go.AddComponent<NotificationsRunner>();
        }
    }

    /// <summary>Plans reminders when the game leaves the screen and clears them when it comes back.</summary>
    sealed class NotificationsRunner : MonoBehaviour
    {
        bool away;

        void Start() => Notifications.OnStart();

        void OnApplicationPause(bool paused)
        {
            if (paused == away) return;
            away = paused;
            if (paused) Notifications.PlanNow();
            else Notifications.OnResume();
        }

        void OnApplicationQuit()
        {
            if (!away) Notifications.PlanNow();
        }
    }
}
