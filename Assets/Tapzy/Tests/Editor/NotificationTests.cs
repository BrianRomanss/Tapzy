using System;
using System.Collections.Generic;
using HyperSpace.Notifications;
using NUnit.Framework;
using Tapzy.Core;
using UnityEngine;

namespace Tapzy.Tests
{
    /// <summary>The HyperSpace Notifications package (quiet hours, plan rules, planning) and Tapzy's reminder list.</summary>
    public class NotificationTests
    {
        static readonly DateTime Mon = new DateTime(2026, 12, 21); // a Monday
        LogBackend log;
        Func<DateTime> oldClock;
        bool oldEnabled;

        [SetUp]
        public void SetUp()
        {
            oldClock = Notifications.Clock;
            oldEnabled = Notifications.Enabled;
            log = new LogBackend { Verbose = false };
            Notifications.UseBackend(log);
            Notifications.Enabled = true;
        }

        [TearDown]
        public void TearDown()
        {
            Notifications.CancelAll();
            Notifications.Clock = oldClock;
            Notifications.Enabled = oldEnabled;
            Notifications.UseBackend(null);
        }

        static NotificationsSettings Rules(int from = 22, int to = 9, int gap = 120, int perDay = 2)
        {
            var s = ScriptableObject.CreateInstance<NotificationsSettings>();
            s.quietFromHour = from;
            s.quietToHour = to;
            s.minMinutesBetween = gap;
            s.maxPerDay = perDay;
            return s;
        }

        [Test]
        public void QuietHoursMoveToMorning()
        {
            Assert.AreEqual(Mon.AddHours(21), Notifications.OutsideQuietHours(Mon.AddHours(21), 22, 9), "before quiet hours: kept");
            Assert.AreEqual(Mon.AddDays(1).AddHours(9), Notifications.OutsideQuietHours(Mon.AddHours(23), 22, 9), "late evening: next morning");
            Assert.AreEqual(Mon.AddHours(9), Notifications.OutsideQuietHours(Mon.AddHours(3), 22, 9), "small hours: same morning");
            Assert.AreEqual(Mon.AddHours(9), Notifications.OutsideQuietHours(Mon.AddHours(9), 22, 9), "the end hour is not quiet");
            Assert.AreEqual(Mon.AddHours(15), Notifications.OutsideQuietHours(Mon.AddHours(13), 13, 15), "daytime quiet hours");
            Assert.AreEqual(Mon.AddHours(23), Notifications.OutsideQuietHours(Mon.AddHours(23), 8, 8), "equal hours: none");
        }

        [Test]
        public void IdsAreStableAndPositive()
        {
            Assert.AreEqual(Notifications.IdFor("tapzy.new_day"), Notifications.IdFor("tapzy.new_day"));
            Assert.AreNotEqual(Notifications.IdFor("tapzy.new_day"), Notifications.IdFor("tapzy.comeback_3"));
            Assert.Greater(Notifications.IdFor(""), 0);
            Assert.Greater(Notifications.IdFor("tapzy.streak_ends"), 0);
        }

        [Test]
        public void PlanDropsPastSpacesOutAndCapsPerDay()
        {
            var plan = new NotificationPlan(Mon.AddHours(12));
            plan.Add("past", "t", "b", Mon.AddHours(11));
            plan.Add("a", "t", "b", Mon.AddHours(14), priority: 1);
            plan.Add("b", "t", "b", Mon.AddHours(15), priority: 2); // too close to a, but wins on priority
            plan.Add("c", "t", "b", Mon.AddHours(18));
            plan.Add("d", "t", "b", Mon.AddHours(20)); // third that day
            plan.Add("night", "t", "b", Mon.AddHours(23)); // moves to 09:00 tomorrow
            plan.Add("c", "t", "b", Mon.AddHours(18)); // same key replaces
            var keys = new List<string>();
            foreach (var i in plan.Resolve(Rules())) keys.Add(i.key + "@" + i.when.ToString("ddHH"));
            CollectionAssert.AreEqual(new[] { "b@2115", "c@2118", "night@2209" }, keys);
        }

        [Test]
        public void PlanNowSchedulesAndNextPlanReplacesIt()
        {
            Notifications.Clock = () => Mon.AddHours(12);
            Action<NotificationPlan> first = p => p.Add("one", "One", "b", Mon.AddHours(14));
            Notifications.Planning += first;
            Notifications.PlanNow();
            Notifications.Planning -= first;
            Assert.AreEqual(1, log.Pending.Count);

            Action<NotificationPlan> second = p => p.Add("two", "Two", "b", Mon.AddHours(16));
            Notifications.Planning += second;
            Notifications.PlanNow();
            Notifications.Planning -= second;
            Assert.AreEqual(1, log.Pending.Count, "the old plan was cancelled");
            Assert.IsTrue(log.Pending.ContainsKey(Notifications.IdFor("two")));
        }

        [Test]
        public void SwitchedOffSchedulesNothingAndClearsOneOffs()
        {
            Notifications.Clock = () => Mon.AddHours(12);
            Notifications.Schedule("gift", "Gift", "b", TimeSpan.FromHours(3));
            Assert.AreEqual(1, log.Pending.Count);
            Notifications.Enabled = false;
            Assert.AreEqual(0, log.Pending.Count, "turning off cancels one-offs");
            Action<NotificationPlan> h = p => p.Add("one", "One", "b", Mon.AddHours(14));
            Notifications.Planning += h;
            Notifications.PlanNow();
            Notifications.Planning -= h;
            Assert.AreEqual(0, log.Pending.Count);
        }

        // ---------- Tapzy's reminders ----------

        static PlayerState Player(bool checkedIn, int streak)
        {
            var s = new PlayerState();
            s.calendar.checkedInToday = checkedIn;
            s.calendar.streak = streak;
            return s;
        }

        static Dictionary<string, NotificationPlan.Item> TapzyPlan(PlayerState s, DateTime now)
        {
            var plan = new NotificationPlan(now);
            Reminders.Plan(s, now.Date.AddDays(1), plan);
            var d = new Dictionary<string, NotificationPlan.Item>();
            foreach (var i in plan.Resolve(Rules())) d[i.key] = i;
            return d;
        }

        [Test]
        public void StreakWarningTonightWhenNotCheckedIn()
        {
            var plan = TapzyPlan(Player(false, 4), Mon.AddHours(13));
            Assert.IsTrue(plan.ContainsKey("tapzy.checkin_today"));
            Assert.AreEqual(Mon.AddHours(19), plan["tapzy.checkin_today"].when);
            StringAssert.Contains("4-day streak", plan["tapzy.checkin_today"].title);
            Assert.AreEqual(Reminders.OpenCalendar, plan["tapzy.checkin_today"].data);
            Assert.AreEqual(Mon.AddDays(1).AddHours(10), plan["tapzy.new_day"].when);
        }

        [Test]
        public void CheckedInGetsTomorrowAndStreakEnding()
        {
            var plan = TapzyPlan(Player(true, 5), Mon.AddHours(13));
            Assert.IsFalse(plan.ContainsKey("tapzy.checkin_today"));
            StringAssert.Contains(Economy.CheckInCoins(5) + " coins", plan["tapzy.new_day"].body);
            Assert.AreEqual(Mon.AddDays(1).AddHours(19), plan["tapzy.streak_ends"].when);
            Assert.AreEqual(Mon.AddDays(3).AddHours(18), plan["tapzy.comeback_3"].when);
            Assert.AreEqual(Mon.AddDays(7).AddHours(18), plan["tapzy.comeback_7"].when);
        }

        [Test]
        public void NothingTonightWhenItIsAlreadyLate()
        {
            var plan = TapzyPlan(Player(false, 0), Mon.AddHours(18).AddMinutes(45));
            Assert.IsFalse(plan.ContainsKey("tapzy.checkin_today"), "19:00 is under 30 minutes away");
            foreach (var i in plan.Values)
                Assert.IsTrue(i.when.Hour >= 9 && i.when.Hour < 22, i.key + " outside quiet hours");
        }
    }
}
