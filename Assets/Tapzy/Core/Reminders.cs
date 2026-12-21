using System;
using HyperSpace.Notifications;
using UnityEngine;

namespace Tapzy.Core
{
    /// <summary>
    /// Tapzy's local reminders, posted through the HyperSpace Notifications package
    /// (Packages/com.hyperspacestudio.notifications). They are planned each time the game goes to the
    /// background and cancelled when it comes back, so they only reach a player who is away:
    ///  - today 19:00 if today's check-in is not done (a streak warning when there is a streak),
    ///  - the next day 10:00: new check-in and free spin,
    ///  - the next day 19:00 if the streak is 2+ days and would end that night,
    ///  - day 3 and day 7 come-back nudges.
    /// The package's quiet hours (22:00 to 09:00), 2-hour spacing and 2-a-day cap apply on top.
    /// Tapping one opens the game on its <see cref="OpenCalendar"/> page.
    /// </summary>
    public static class Reminders
    {
        public const string OpenCalendar = "calendar";
        public const string OpenHome = "home";
        public const string OpenRedeem = "redeem";
        public const string OpenMatch = "match";

        static DateTime stateAt = DateTime.Now;
        static bool hooked;

        /// <summary>Hooks the planner up. Called once by <see cref="Services.Ensure"/>.</summary>
        public static void Start()
        {
            if (hooked) return;
            hooked = true;
            Services.Changed += () => stateAt = Notifications.Clock();
            pendingPage = Notifications.OpenedWith; // the tap may have been read before Tapzy started
            Notifications.Opened += OpenPage;
            Notifications.Planning += plan =>
            {
                var s = Services.State;
                if (s == null) return;
                var reset = stateAt.AddSeconds(Math.Max(0, s.dailyResetSeconds));
                if (s.dailyResetSeconds <= 0 || reset <= plan.Now) reset = plan.Now.Date.AddDays(1);
                Plan(s, reset, plan);
            };
        }

        /// <summary>The player's switch (Profile > Notifications), for reminders and server pushes. On only when the phone also allows notifications.</summary>
        public static bool On => Notifications.Enabled && Notifications.Permission != NotificationPermission.Denied;

        /// <summary>Settings toggle. Turning on may show the system prompt, or send the player to the phone's settings.</summary>
        public static void Toggle(Action<string> message)
        {
            if (On)
            {
                Notifications.Enabled = false;
                PushLink.SetEnabled(false);
                message?.Invoke("Notifications off.");
                return;
            }
            Notifications.Enabled = true;
            PushLink.SetEnabled(true);
            switch (Notifications.Permission)
            {
                case NotificationPermission.Denied:
                    message?.Invoke("Allow notifications for Tapzy in your phone's settings.");
                    Notifications.OpenSystemSettings();
                    break;
                case NotificationPermission.NotAsked:
                    Notifications.RequestPermission(ok => message?.Invoke(ok ? "Notifications on." : "Notifications stay off: the phone does not allow them."));
                    break;
                default:
                    message?.Invoke("Notifications on.");
                    break;
            }
        }

        /// <summary>True when Tapzy should offer reminders (once per device, never in batch mode, only if the phone has not decided yet).</summary>
        public static bool ShouldOffer =>
            !Application.isBatchMode && Notifications.Enabled && !Notifications.PermissionAsked &&
            Notifications.Permission == NotificationPermission.NotAsked;

        /// <summary>Shows the system prompt (after Tapzy's own popup said why).</summary>
        public static void Ask(Action<bool> done = null) => Notifications.RequestPermission(done);

        /// <summary>Marks the offer as made without asking the phone (the player said "not now").</summary>
        public static void Decline() => Notifications.MarkPermissionAsked();

        static string pendingPage;

        /// <summary>Raised when the player comes back by tapping a reminder; call <see cref="TakeOpened"/> to get its page.</summary>
        public static event Action Tapped;

        /// <summary>A tapped reminder or push asks for <paramref name="page"/>: kept for <see cref="TakeOpened"/>, and <see cref="Tapped"/> is raised.</summary>
        public static void OpenPage(string page)
        {
            if (string.IsNullOrEmpty(page)) return;
            pendingPage = page;
            Tapped?.Invoke();
        }

        /// <summary>The page a tapped reminder or push asks for, once; null otherwise.</summary>
        public static string TakeOpened()
        {
            var page = pendingPage;
            pendingPage = null;
            return page;
        }

        /// <summary>The reminders for this state. Pure, so tests can check it. <paramref name="reset"/>: when the day rolls over.</summary>
        public static void Plan(PlayerState s, DateTime reset, NotificationPlan plan)
        {
            var c = s.calendar;
            var streak = c != null ? c.streak : 0;
            var checkedIn = c != null && c.checkedInToday;
            var tomorrow = reset.Date;

            if (!checkedIn)
            {
                var evening = plan.Now.Date.AddHours(19);
                if (evening > plan.Now.AddMinutes(30) && evening < reset)
                {
                    if (streak > 0)
                        plan.Add("tapzy.checkin_today", "Don't lose your " + streak + "-day streak!",
                            "Check in before midnight to keep it and collect " + Economy.CheckInCoins(streak) + " coins.", evening, OpenCalendar, 3);
                    else
                        plan.Add("tapzy.checkin_today", "Your daily coins are waiting",
                            "Check in today for " + Economy.CheckInCoins(0) + " free coins.", evening, OpenCalendar, 1);
                }
            }

            var coinsTomorrow = Economy.CheckInCoins(checkedIn ? streak : 0);
            plan.Add("tapzy.new_day", "New day, new rewards",
                "Check in for " + coinsTomorrow + " coins and take your free spin.", tomorrow.AddHours(10), OpenCalendar, 2);

            if (checkedIn && streak >= 2)
                plan.Add("tapzy.streak_ends", "Your " + streak + "-day streak ends tonight",
                    "One tap keeps it going, and tomorrow pays more.", tomorrow.AddHours(19), OpenCalendar, 3);

            plan.Add("tapzy.comeback_3", "Tapzy misses you",
                "8 games, today's free spin and your daily coins are waiting.", plan.Now.Date.AddDays(3).AddHours(18), OpenHome, 0);
            plan.Add("tapzy.comeback_7", "Your free spin is ready",
                "Spin for coins, then beat your best score.", plan.Now.Date.AddDays(7).AddHours(18), OpenHome, 0);
        }
    }
}
