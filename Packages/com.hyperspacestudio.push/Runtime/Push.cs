using System;
using System.Collections.Concurrent;
using UnityEngine;

namespace HyperSpace.Push
{
    /// <summary>
    /// The whole push API. Nothing to set up in code: once the Firebase Messaging SDK is in the project the
    /// package uses it on Android and iOS; until then (and in the editor) a stand-in logs what would happen.
    /// <code>
    /// Push.IdChanged += id => myServer.SavePushId(id);        // send it to your server after sign-in
    /// Push.Received += m => ShowToast(m.Title);                // arrived while the game is open
    /// Push.Opened += m => OpenPage(m.Get("open"));             // the player tapped it
    /// Push.Enabled = false;                                    // the player's own switch
    /// </code>
    /// </summary>
    public static class Push
    {
        const string EnabledKey = "hyperspace.push.enabled";
        const string IdKey = "hyperspace.push.id";

        static IPushBackend backend;
        static readonly ConcurrentQueue<Action> inbox = new ConcurrentQueue<Action>();

        /// <summary>Set before first use to use another service. Return null to fall through.</summary>
        public static Func<IPushBackend> BackendFactory;

        /// <summary>Set by the Firebase part of this package when the Firebase Messaging SDK is present.</summary>
        internal static Func<IPushBackend> FirebaseFactory;

        /// <summary>The phone's push id (a Firebase Installation ID), or empty before registration. Saved between launches.</summary>
        public static string Id { get; private set; } = "";

        /// <summary>Raised on the main thread when the push id arrives or changes. Send it to your server.</summary>
        public static event Action<string> IdChanged;

        /// <summary>A message that arrived while the game was open (the phone shows nothing by itself then).</summary>
        public static event Action<PushMessage> Received;

        /// <summary>The player tapped a notification to open the game (also for one that started the game).</summary>
        public static event Action<PushMessage> Opened;

        /// <summary>The last tapped message, kept for screens that start after it arrived.</summary>
        public static PushMessage LastOpened { get; private set; }

        public static PushSettings Settings => PushSettings.Load();

        public static IPushBackend Backend
        {
            get
            {
                if (backend == null) Start();
                return backend;
            }
        }

        /// <summary>"Firebase", "Stand-in", or your own backend's name.</summary>
        public static string BackendName => Backend.Name;

        /// <summary>True when real pushes can arrive (the Firebase SDK is in a phone build).</summary>
        public static bool IsReal => !(Backend is StandInBackend);

        /// <summary>The player's switch, saved on the device (default on). Off unregisters the phone and leaves every topic.</summary>
        public static bool Enabled
        {
            get => PlayerPrefs.GetInt(EnabledKey, 1) == 1;
            set
            {
                if (value == Enabled) return;
                PlayerPrefs.SetInt(EnabledKey, value ? 1 : 0);
                PlayerPrefs.Save();
                var b = Backend;
                if (value)
                {
                    b.Register();
                    foreach (var t in Settings.topics) b.Subscribe(t);
                }
                else
                {
                    foreach (var t in Settings.topics) b.Unsubscribe(t);
                    b.Unregister();
                }
            }
        }

        /// <summary>Starts the service. Runs by itself at game start when <see cref="PushSettings.registerOnStart"/> is on.</summary>
        public static void Start()
        {
            if (backend != null) return;
            Id = PlayerPrefs.GetString(IdKey, "");
            backend = BackendFactory?.Invoke();
            if (backend == null && !Application.isEditor) backend = FirebaseFactory?.Invoke();
            if (backend == null) backend = new StandInBackend();
            EnsureRunner();
            try
            {
                backend.Initialize(Enabled, id => inbox.Enqueue(() => SetId(id)), m => inbox.Enqueue(() => Deliver(m)));
                if (Enabled)
                    foreach (var t in Settings.topics) backend.Subscribe(t);
            }
            catch (Exception e)
            {
                Debug.LogWarning("HyperSpace Push: " + backend.Name + " failed to start (" + e.Message + "); using the stand-in.");
                backend = new StandInBackend();
            }
        }

        /// <summary>Posts through <paramref name="b"/> from now on (tests, or your own service).</summary>
        public static void UseBackend(IPushBackend b)
        {
            backend = b;
            if (b == null) return;
            EnsureRunner();
            b.Initialize(Enabled, id => inbox.Enqueue(() => SetId(id)), m => inbox.Enqueue(() => Deliver(m)));
        }

        /// <summary>iOS shows a prompt; on Android 13+ ask with the HyperSpace Notifications package (one permission covers both).</summary>
        public static void RequestPermission(Action<bool> done = null) => Backend.RequestPermission(ok => inbox.Enqueue(() => done?.Invoke(ok)));

        public static void Subscribe(string topic) => Backend.Subscribe(topic);
        public static void Unsubscribe(string topic) => Backend.Unsubscribe(topic);

        /// <summary>Feeds a message in as if it had arrived (editor testing). Opened = as if tapped.</summary>
        public static void Simulate(PushMessage message) => Deliver(message);

        /// <summary>Runs queued callbacks now (the runner does this every frame; tests call it).</summary>
        public static void Pump()
        {
            while (inbox.TryDequeue(out var a))
            {
                try { a(); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }

        static void SetId(string id)
        {
            if (string.IsNullOrEmpty(id) || id == Id) return;
            Id = id;
            PlayerPrefs.SetString(IdKey, id);
            PlayerPrefs.Save();
            IdChanged?.Invoke(id);
        }

        static void Deliver(PushMessage m)
        {
            if (m == null) return;
            if (m.Opened)
            {
                LastOpened = m;
                Opened?.Invoke(m);
            }
            else Received?.Invoke(m);
        }

        static PushRunner runner;

        static void EnsureRunner()
        {
            if (runner != null || !Application.isPlaying) return;
            var go = new GameObject("HyperSpace Push");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideInHierarchy;
            runner = go.AddComponent<PushRunner>();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            backend = null;
            runner = null;
            Id = "";
            LastOpened = null;
            IdChanged = null;
            Received = null;
            Opened = null;
            while (inbox.TryDequeue(out _)) { }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoStart()
        {
            if (Settings.registerOnStart && !Application.isBatchMode) Start();
        }
    }

    sealed class PushRunner : MonoBehaviour
    {
        void Update() => Push.Pump();
    }
}
