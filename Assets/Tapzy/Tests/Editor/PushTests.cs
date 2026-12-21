using HyperSpace.Push;
using NUnit.Framework;
using Tapzy.Core;

namespace Tapzy.Tests
{
    /// <summary>The HyperSpace Push package (stand-in backend, message routing) and Tapzy's push link.</summary>
    public class PushTests
    {
        /// <summary>A backend the test drives by hand, like FCM would.</summary>
        sealed class FakeBackend : IPushBackend
        {
            public System.Action<string> Id;
            public System.Action<PushMessage> Message;
            public int Registers, Unregisters;
            public readonly System.Collections.Generic.List<string> Topics = new System.Collections.Generic.List<string>();
            public string Name => "Fake";
            public void Initialize(bool register, System.Action<string> idReceived, System.Action<PushMessage> messageReceived)
            {
                Id = idReceived;
                Message = messageReceived;
            }
            public void Register() => Registers++;
            public void Unregister() => Unregisters++;
            public void Subscribe(string topic) { if (!Topics.Contains(topic)) Topics.Add(topic); }
            public void Unsubscribe(string topic) => Topics.Remove(topic);
            public void RequestPermission(System.Action<bool> done) => done?.Invoke(true);
        }

        FakeBackend fake;
        bool wasEnabled;

        [SetUp]
        public void SetUp()
        {
            wasEnabled = Push.Enabled;
            fake = new FakeBackend();
            Push.UseBackend(fake);
        }

        [TearDown]
        public void TearDown()
        {
            Push.UseBackend(fake);
            Push.Enabled = wasEnabled;
            Push.UseBackend(null);
        }

        [Test]
        public void IdArrivesOnTheMainThreadQueue()
        {
            string got = null;
            System.Action<string> h = id => got = id;
            Push.IdChanged += h;
            fake.Id("fid-test-0001");
            Assert.IsNull(got, "queued until the main thread pumps");
            Push.Pump();
            Push.IdChanged -= h;
            Assert.AreEqual("fid-test-0001", got);
            Assert.AreEqual("fid-test-0001", Push.Id);
        }

        [Test]
        public void TappedAndForegroundMessagesGoToTheirEvents()
        {
            PushMessage opened = null, received = null;
            System.Action<PushMessage> o = m => opened = m, r = m => received = m;
            Push.Opened += o;
            Push.Received += r;
            var tap = new PushMessage { Title = "Asha joined your room", Opened = true };
            tap.Data["open"] = "match";
            fake.Message(tap);
            fake.Message(new PushMessage { Title = "News" });
            Push.Pump();
            Push.Opened -= o;
            Push.Received -= r;
            Assert.AreEqual("match", opened.Get("open"));
            Assert.AreSame(tap, Push.LastOpened);
            Assert.AreEqual("News", received.Title);
            Assert.AreEqual("x", received.Get("missing", "x"));
        }

        [Test]
        public void SwitchingOffUnregistersAndLeavesTopics()
        {
            Push.Enabled = true;
            fake.Subscribe("all");
            fake.Registers = 0;
            Push.Enabled = false;
            Assert.AreEqual(1, fake.Unregisters);
            CollectionAssert.DoesNotContain(fake.Topics, "all");
            Push.Enabled = true;
            Assert.AreEqual(1, fake.Registers);
            CollectionAssert.Contains(fake.Topics, "all");
        }

        [Test]
        public void TappedPushOpensItsPage()
        {
            Reminders.TakeOpened(); // clear anything earlier
            var raised = 0;
            System.Action h = () => raised++;
            Reminders.Tapped += h;
            Reminders.OpenPage(Reminders.OpenRedeem);
            Reminders.OpenPage("");
            Reminders.Tapped -= h;
            Assert.AreEqual(1, raised);
            Assert.AreEqual(Reminders.OpenRedeem, Reminders.TakeOpened());
            Assert.IsNull(Reminders.TakeOpened(), "taken once");
        }

        [Test]
        public void ThePhoneIsSentAgainOnlyWhenSomethingChanged()
        {
            Assert.AreEqual(PushLink.SentFor("p1", "fid", true), PushLink.SentFor("p1", "fid", true));
            Assert.AreNotEqual(PushLink.SentFor("p1", "fid", true), PushLink.SentFor("p2", "fid", true), "another account");
            Assert.AreNotEqual(PushLink.SentFor("p1", "fid", true), PushLink.SentFor("p1", "fid2", true), "a new id");
            Assert.AreNotEqual(PushLink.SentFor("p1", "fid", true), PushLink.SentFor("p1", "fid", false), "switched off");
        }
    }
}
