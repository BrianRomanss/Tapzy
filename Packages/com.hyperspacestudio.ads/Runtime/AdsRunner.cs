using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace HyperSpace.Ads
{
    /// <summary>A hidden object that survives scene loads: runs the package's timers and draws the placeholder.</summary>
    public sealed class AdsRunner : MonoBehaviour
    {
        static AdsRunner instance;

        internal static AdsRunner Instance
        {
            get
            {
                if (instance == null)
                {
                    var go = new GameObject("HyperSpaceAds") { hideFlags = HideFlags.HideInHierarchy };
                    DontDestroyOnLoad(go);
                    instance = go.AddComponent<AdsRunner>();
                }
                return instance;
            }
        }

        internal Action onGui;

        /// <summary>Runs <paramref name="action"/> after <paramref name="seconds"/> of real time.</summary>
        public static void After(float seconds, Action action) => Instance.StartCoroutine(Wait(seconds, action));

        static IEnumerator Wait(float seconds, Action action)
        {
            yield return new WaitForSecondsRealtime(seconds);
            action?.Invoke();
        }

        static readonly Queue<Action> queue = new Queue<Action>();

        /// <summary>Runs <paramref name="action"/> on Unity's main thread at the next frame (safe from any thread).</summary>
        public static void OnMain(Action action)
        {
            lock (queue) queue.Enqueue(action);
        }

        void Update()
        {
            while (true)
            {
                Action next;
                lock (queue)
                {
                    if (queue.Count == 0) return;
                    next = queue.Dequeue();
                }
                try { next?.Invoke(); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }

        void OnGUI() => onGui?.Invoke();
    }
}
