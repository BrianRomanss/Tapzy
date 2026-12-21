using System;

namespace HyperSpace.Notifications
{
    public enum NotificationPermission { NotAsked, Granted, Denied }

    /// <summary>What actually posts notifications: Unity Mobile Notifications on phones, a log in the editor.</summary>
    public interface INotificationBackend
    {
        string Name { get; }
        void Initialize(NotificationsSettings settings);
        NotificationPermission Permission { get; }
        void RequestPermission(Action<bool> done);
        /// <summary>Schedules (or replaces) notification <paramref name="id"/> at local time <paramref name="when"/>.</summary>
        void Schedule(int id, string title, string body, DateTime when, string data);
        void Cancel(int id);
        void ClearDelivered();
        /// <summary>Calls back with the data of the notification the player tapped to open the app, or null.</summary>
        void QueryOpened(Action<string> done);
        void OpenSystemSettings();
    }
}
