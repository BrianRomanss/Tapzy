using System;
using System.Collections;
using System.Collections.Concurrent;
using UnityEngine;

namespace Tapzy.Online
{
    /// <summary>
    /// Runs callbacks from Android and Firebase threads on Unity's main thread, and runs the
    /// coroutines that make server calls.
    /// </summary>
    public class MainThread : MonoBehaviour
    {
        static readonly ConcurrentQueue<Action> Queue = new ConcurrentQueue<Action>();
        static MainThread instance;

        /// <summary>Must be called once from the main thread before anything else here.</summary>
        public static void Init()
        {
            if (instance != null) return;
            var go = new GameObject("TapzyMainThread");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<MainThread>();
        }

        /// <summary>Safe from any thread.</summary>
        public static void Run(Action action)
        {
            if (action != null) Queue.Enqueue(action);
        }

        public static void Start(IEnumerator routine) => instance.StartCoroutine(routine);

        public static void After(float seconds, Action action) => instance.StartCoroutine(Delay(seconds, action));

        static IEnumerator Delay(float seconds, Action action)
        {
            yield return new WaitForSecondsRealtime(seconds);
            action();
        }

        void Update()
        {
            while (Queue.TryDequeue(out var action))
            {
                try
                {
                    action();
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                }
            }
        }
    }
}
