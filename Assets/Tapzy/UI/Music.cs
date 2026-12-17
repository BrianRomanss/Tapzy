using UnityEngine;

namespace Tapzy.UI
{
    /// <summary>
    /// Quiet background music. One loop for the hub, a livelier one for the arcade games and a calm one
    /// for the board games, from Resources/Audio/Music/hub, arcade and board (a missing arcade or board
    /// loop falls back to the hub's; no loops at all means silence). Tracks crossfade on scene change,
    /// sit low under the sound effects, dip while the game is paused, and stop for ads.
    /// The player's Music setting is saved on the device, apart from Sound.
    /// </summary>
    public static class Music
    {
        public enum Track { None, Hub, Arcade, Board }

        const string PrefKey = "tapzy_music";
        const float Level = 0.22f;    // under the effects: "subtle"
        const float DuckLevel = 0.35f; // share of Level while ducked
        const float FadeSeconds = 1.2f;

        static Player player;
        static Track current = Track.None;

        public static bool Enabled
        {
            get => PlayerPrefs.GetInt(PrefKey, 1) == 1;
            set
            {
                PlayerPrefs.SetInt(PrefKey, value ? 1 : 0);
                if (player != null) player.enabledByPlayer = value;
            }
        }

        /// <summary>Starts a track, crossfading from the one playing. Playing the current track again does nothing.</summary>
        public static void Play(Track track)
        {
            if (track == current && player != null) return;
            current = track;
            var p = Ensure();
            p.ducked = false;
            p.Switch(Load(track));
        }

        /// <summary>Dips the music, for the pause menu. A new track starts undipped.</summary>
        public static void Duck(bool on) => Ensure().ducked = on;

        /// <summary>Silences the music while something else owns the sound, such as an ad.</summary>
        public static void Mute(bool on) => Ensure().muted = on;

        static AudioClip Load(Track track)
        {
            if (track == Track.None) return null;
            var clip = Resources.Load<AudioClip>("Audio/Music/" + track.ToString().ToLowerInvariant());
            if (clip == null && track != Track.Hub) clip = Resources.Load<AudioClip>("Audio/Music/hub");
            return clip;
        }

        static Player Ensure()
        {
            if (player != null) return player;
            var go = new GameObject("Music");
            Object.DontDestroyOnLoad(go);
            player = go.AddComponent<Player>();
            player.enabledByPlayer = Enabled;
            return player;
        }

        /// <summary>Two sources: the outgoing track fades out while the new one fades in.</summary>
        sealed class Player : MonoBehaviour
        {
            public bool enabledByPlayer = true, muted, ducked;
            AudioSource a, b; // a is the live track
            float aGain, bGain;

            void Awake()
            {
                a = Source();
                b = Source();
            }

            AudioSource Source()
            {
                var s = gameObject.AddComponent<AudioSource>();
                s.loop = true;
                s.playOnAwake = false;
                s.volume = 0f;
                s.priority = 0; // music is never the voice that gets dropped
                return s;
            }

            public void Switch(AudioClip clip)
            {
                if (a.clip == clip) return;
                // the live track becomes the outgoing one
                (a, b) = (b, a);
                (aGain, bGain) = (bGain, aGain);
                a.clip = clip;
                aGain = 0f;
                if (clip != null) a.Play();
                else a.Stop();
            }

            void Update()
            {
                var step = Time.unscaledDeltaTime / FadeSeconds;
                aGain = Mathf.MoveTowards(aGain, a.clip != null ? 1f : 0f, step);
                bGain = Mathf.MoveTowards(bGain, 0f, step);
                if (bGain <= 0f && b.isPlaying) b.Stop();

                var master = !enabledByPlayer || muted ? 0f : Level * (ducked ? DuckLevel : 1f);
                // ease the master too, so ducking and muting never click
                var target = master;
                a.volume = Mathf.MoveTowards(a.volume, aGain * target, Time.unscaledDeltaTime * 0.6f);
                b.volume = Mathf.Min(b.volume, bGain * target);
            }
        }
    }
}
