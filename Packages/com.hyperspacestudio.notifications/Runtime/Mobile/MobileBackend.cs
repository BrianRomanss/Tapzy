using System;
using System.Collections;
using Unity.Notifications;
using UnityEngine;
#if UNITY_ANDROID
using Unity.Notifications.Android;
#endif

namespace HyperSpace.Notifications
{
    /// <summary>Unity Mobile Notifications (com.unity.mobile.notifications) through its unified API.</summary>
    sealed class MobileBackend : INotificationBackend
    {
        // drawable ids the editor part registers from the settings' icons
        internal const string SmallIconId = "hs_notify_small";
        internal const string LargeIconId = "hs_notify_large";

        NotificationPermission permission = NotificationPermission.NotAsked;
        Coroutines runner;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Register() => Notifications.MobileFactory = () => new MobileBackend();

        public string Name => "Mobile";

        public void Initialize(NotificationsSettings s)
        {
            NotificationCenter.Initialize(new NotificationCenterArgs
            {
                AndroidChannelId = string.IsNullOrEmpty(s.channelId) ? "reminders" : s.channelId,
                AndroidChannelName = string.IsNullOrEmpty(s.channelName) ? "Reminders" : s.channelName,
                AndroidChannelDescription = s.channelDescription ?? "",
                AndroidSmallIcon = s.androidSmallIcon != null ? SmallIconId : null,
                PresentationOptions = NotificationPresentation.Alert | NotificationPresentation.Badge |
                                      NotificationPresentation.Sound | NotificationPresentation.Vibrate,
            });
            var go = new GameObject("HyperSpace Notifications (mobile)");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideInHierarchy;
            runner = go.AddComponent<Coroutines>();
        }

        public NotificationPermission Permission
        {
            get
            {
#if UNITY_ANDROID
                switch (AndroidNotificationCenter.UserPermissionToPost)
                {
                    case PermissionStatus.Allowed: return NotificationPermission.Granted;
                    case PermissionStatus.Denied:
                    case PermissionStatus.DeniedDontAskAgain:
                    case PermissionStatus.NotificationsBlockedForApp: return NotificationPermission.Denied;
                    default: return NotificationPermission.NotAsked;
                }
#else
                return permission;
#endif
            }
        }

        public void RequestPermission(Action<bool> done) => runner.StartCoroutine(Ask(done));

        IEnumerator Ask(Action<bool> done)
        {
            var request = NotificationCenter.RequestPermission();
            yield return request;
            var granted = request.Status == NotificationsPermissionStatus.Granted;
            permission = granted ? NotificationPermission.Granted : NotificationPermission.Denied;
            done?.Invoke(granted);
        }

        public void Schedule(int id, string title, string body, DateTime when, string data)
        {
            var n = new Notification
            {
                Identifier = id,
                Title = title,
                Text = body,
                Data = data,
                ShowInForeground = false,
            };
#if UNITY_ANDROID
            // the unified API has no large icon: post through the Android API so it can carry one
            var a = (AndroidNotification)n;
            a.FireTime = when;
            a.SmallIcon = NotificationsSettings.Load().androidSmallIcon != null ? SmallIconId : null;
            if (NotificationsSettings.Load().androidLargeIcon != null) a.LargeIcon = LargeIconId;
            a.ShouldAutoCancel = true;
            AndroidNotificationCenter.SendNotificationWithExplicitID(a, ChannelId, id);
#else
            NotificationCenter.ScheduleNotification(n, new NotificationDateTimeSchedule(when));
#endif
        }

#if UNITY_ANDROID
        static string ChannelId
        {
            get
            {
                var c = NotificationsSettings.Load().channelId;
                return string.IsNullOrEmpty(c) ? "reminders" : c;
            }
        }
#endif

        public void Cancel(int id) => NotificationCenter.CancelScheduledNotification(id);

        public void ClearDelivered()
        {
            NotificationCenter.CancelAllDeliveredNotifications();
            NotificationCenter.ClearBadge();
        }

        public void QueryOpened(Action<string> done) => runner.StartCoroutine(Query(done));

        IEnumerator Query(Action<string> done)
        {
            var op = NotificationCenter.QueryLastRespondedNotification();
            yield return op;
            done?.Invoke(op.State == QueryLastRespondedNotificationState.HaveRespondedNotification ? op.Notification.Data : null);
        }

        public void OpenSystemSettings() => NotificationCenter.OpenNotificationSettings();

        sealed class Coroutines : MonoBehaviour { }
    }
}
