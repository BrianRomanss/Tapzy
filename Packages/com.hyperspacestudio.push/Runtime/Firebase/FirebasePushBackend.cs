using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Firebase;
using Firebase.Messaging;
using UnityEngine;

namespace HyperSpace.Push
{
    /// <summary>
    /// Firebase Cloud Messaging (Firebase Unity SDK 13.16+, Installation IDs). Compiled only when the editor part of
    /// this package finds Firebase.Messaging.dll and sets HYPERSPACE_FIREBASE_MESSAGING.
    /// </summary>
    sealed class FirebasePushBackend : IPushBackend
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Hook() => Push.FirebaseFactory = () => new FirebasePushBackend();

        readonly object gate = new object();
        readonly List<Action> waiting = new List<Action>();
        bool ready, failed;

        public string Name => "Firebase";

        public void Initialize(bool register, Action<string> idReceived, Action<PushMessage> messageReceived)
        {
            // registering on init is decided before the first handler is added (that is what starts FCM)
            FirebaseMessaging.RegistrationOnInitEnabled = register;
            FirebaseApp.CheckAndFixDependenciesAsync().ContinueWith(t =>
            {
                if (t.IsFaulted || t.Result != DependencyStatus.Available)
                {
                    Debug.LogWarning("HyperSpace Push: Firebase is not available (" + (t.IsFaulted ? t.Exception?.GetBaseException().Message : t.Result.ToString()) + ").");
                    lock (gate) failed = true;
                    return;
                }
                FirebaseMessaging.RegistrationReceived += (_, e) => idReceived(e.InstallationId);
                FirebaseMessaging.MessageReceived += (_, e) => messageReceived(Convert(e.Message));
                Action[] queued;
                lock (gate)
                {
                    ready = true;
                    queued = waiting.ToArray();
                    waiting.Clear();
                }
                foreach (var a in queued) a();
            });
        }

        static PushMessage Convert(FirebaseMessage m)
        {
            var p = new PushMessage { Opened = m.NotificationOpened };
            if (m.Notification != null)
            {
                p.Title = m.Notification.Title ?? "";
                p.Body = m.Notification.Body ?? "";
            }
            if (m.Data != null)
                foreach (var kv in m.Data) p.Data[kv.Key] = kv.Value;
            // a tapped notification arrives as data only on Android: the server can repeat title/body in data
            if (p.Title.Length == 0 && p.Data.TryGetValue("title", out var title)) p.Title = title;
            if (p.Body.Length == 0 && p.Data.TryGetValue("body", out var body)) p.Body = body;
            return p;
        }

        /// <summary>Runs <paramref name="a"/> once Firebase is ready (at once if it is).</summary>
        void WhenReady(Action a)
        {
            lock (gate)
            {
                if (failed) return;
                if (!ready)
                {
                    waiting.Add(a);
                    return;
                }
            }
            a();
        }

        static void Watch(Task t, string what) => t.ContinueWith(r =>
        {
            if (r.IsFaulted) Debug.LogWarning("HyperSpace Push: " + what + " failed: " + r.Exception?.GetBaseException().Message);
        });

        public void Register() => WhenReady(() => Watch(FirebaseMessaging.RegisterAsync(), "register"));
        public void Unregister() => WhenReady(() => Watch(FirebaseMessaging.UnregisterAsync(), "unregister"));
        public void Subscribe(string topic) => WhenReady(() => Watch(FirebaseMessaging.SubscribeAsync(topic), "subscribe to " + topic));
        public void Unsubscribe(string topic) => WhenReady(() => Watch(FirebaseMessaging.UnsubscribeAsync(topic), "unsubscribe from " + topic));

        public void RequestPermission(Action<bool> done)
        {
            // the prompt appears on iOS only; on Android 13+ the game asks for POST_NOTIFICATIONS itself
            WhenReady(() => FirebaseMessaging.RequestPermissionAsync().ContinueWith(t => done?.Invoke(!t.IsFaulted)));
        }
    }
}
