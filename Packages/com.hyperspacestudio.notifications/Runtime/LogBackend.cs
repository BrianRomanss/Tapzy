using System;
using System.Collections.Generic;
using UnityEngine;

namespace HyperSpace.Notifications
{
    /// <summary>Editor and desktop stand-in: logs what would be posted and keeps it in <see cref="Pending"/>.</summary>
    public sealed class LogBackend : INotificationBackend
    {
        public struct Entry
        {
            public int id;
            public string title, body, data;
            public DateTime when;
        }

        public readonly Dictionary<int, Entry> Pending = new Dictionary<int, Entry>();
        public bool Verbose = true;
        NotificationPermission permission = NotificationPermission.NotAsked;

        public string Name => "Log";
        public void Initialize(NotificationsSettings settings) { }
        public NotificationPermission Permission => permission;

        public void RequestPermission(Action<bool> done)
        {
            permission = NotificationPermission.Granted;
            done?.Invoke(true);
        }

        public void Schedule(int id, string title, string body, DateTime when, string data)
        {
            Pending[id] = new Entry { id = id, title = title, body = body, when = when, data = data };
            if (Verbose) Debug.Log("[Notifications] " + when.ToString("ddd dd MMM HH:mm") + "  " + title + " - " + body);
        }

        public void Cancel(int id) => Pending.Remove(id);
        public void ClearDelivered() { }
        public void QueryOpened(Action<string> done) => done?.Invoke(null);
        public void OpenSystemSettings() => Debug.Log("[Notifications] (would open the phone's notification settings)");
    }
}
