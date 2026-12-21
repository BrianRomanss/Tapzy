using System;
using System.Collections.Generic;

namespace HyperSpace.Notifications
{
    /// <summary>
    /// Reminders the game wants while it is away. Filled by <see cref="Notifications.Planning"/> handlers;
    /// quiet hours, spacing and the daily cap are applied after every handler has added its items.
    /// </summary>
    public sealed class NotificationPlan
    {
        public struct Item
        {
            public string key, title, body, data;
            public DateTime when;
            /// <summary>Higher wins when two are too close or a day is full.</summary>
            public int priority;
        }

        public readonly DateTime Now;
        readonly List<Item> items = new List<Item>();

        public NotificationPlan(DateTime now) => Now = now;

        public IReadOnlyList<Item> Items => items;

        /// <summary>Adds a reminder at local time <paramref name="when"/>. Times in the past are ignored. A second item with the same key replaces the first.</summary>
        public void Add(string key, string title, string body, DateTime when, string data = null, int priority = 0)
        {
            if (string.IsNullOrEmpty(key) || when <= Now) return;
            items.RemoveAll(i => i.key == key);
            items.Add(new Item { key = key, title = title, body = body, when = when, data = data, priority = priority });
        }

        /// <summary>Adds a reminder <paramref name="delay"/> from now.</summary>
        public void Add(string key, string title, string body, TimeSpan delay, string data = null, int priority = 0) =>
            Add(key, title, body, Now + delay, data, priority);

        /// <summary>The next time-of-day <paramref name="hour"/>:<paramref name="minute"/> that is <paramref name="daysAhead"/> days from today (0 = today, which may be past).</summary>
        public DateTime At(int daysAhead, int hour, int minute = 0) => Now.Date.AddDays(daysAhead).AddHours(hour).AddMinutes(minute);

        /// <summary>The final list: quiet hours applied, then spacing and the daily cap (by priority, then time).</summary>
        public List<Item> Resolve(NotificationsSettings s)
        {
            var moved = new List<Item>();
            foreach (var i in items)
            {
                var copy = i;
                copy.when = Notifications.OutsideQuietHours(i.when, s.quietFromHour, s.quietToHour);
                moved.Add(copy);
            }
            // most important first; ties go to the earlier one
            moved.Sort((a, b) => a.priority != b.priority ? b.priority.CompareTo(a.priority) : a.when.CompareTo(b.when));
            var kept = new List<Item>();
            foreach (var i in moved)
            {
                var ok = true;
                var sameDay = 0;
                foreach (var k in kept)
                {
                    if (s.minMinutesBetween > 0 && Math.Abs((k.when - i.when).TotalMinutes) < s.minMinutesBetween) ok = false;
                    if (k.when.Date == i.when.Date) sameDay++;
                }
                if (s.maxPerDay > 0 && sameDay >= s.maxPerDay) ok = false;
                if (ok) kept.Add(i);
            }
            kept.Sort((a, b) => a.when.CompareTo(b.when));
            return kept;
        }
    }
}
