using System;

namespace HyperSpace.Push
{
    /// <summary>What talks to the push service. Callbacks may come from any thread: <see cref="Push"/> moves them to the main thread.</summary>
    public interface IPushBackend
    {
        string Name { get; }
        /// <summary>Starts the service. <paramref name="register"/>: get a push id now (false when the player switched push off).</summary>
        void Initialize(bool register, Action<string> idReceived, Action<PushMessage> messageReceived);
        void Register();
        void Unregister();
        void Subscribe(string topic);
        void Unsubscribe(string topic);
        void RequestPermission(Action<bool> done);
    }

    /// <summary>The stand-in in the editor, and on phones until the Firebase Messaging SDK is imported. Logs; use <see cref="Push.Simulate"/> to test.</summary>
    public sealed class StandInBackend : IPushBackend
    {
        public string Name => "Stand-in";
        public bool Verbose = true;
        public void Initialize(bool register, Action<string> idReceived, Action<PushMessage> messageReceived) { }
        public void Register() => Log("register");
        public void Unregister() => Log("unregister");
        public void Subscribe(string topic) => Log("subscribe to " + topic);
        public void Unsubscribe(string topic) => Log("unsubscribe from " + topic);
        public void RequestPermission(Action<bool> done) => done?.Invoke(true);
        void Log(string what)
        {
            if (Verbose) UnityEngine.Debug.Log("[Push] (stand-in) " + what);
        }
    }
}
