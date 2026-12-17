using System.Collections.Generic;
using UnityEngine;

namespace Tapzy.UI
{
    /// <summary>A named sound. Each one is a folder of clips under Resources/Audio/Sfx, or synthesised in code.</summary>
    public enum Cue
    {
        // clips (Resources/Audio/Sfx/<name in lower case>/), Kenney CC0 packs
        Click, Tick, Select, Confirm, Error, Glass, Hop, Pluck, Swish, Place, Clack, DiceShake, DiceThrow,
        Thunk, Slice, Draw, Clang, Step, Coin, PowerUp, Fall, Win, Jingle, Best,

        // synthesised here, so they need no files
        Whoosh, Splat, Boom, Hiss, Heartbeat, Pop, Rumble
    }

    /// <summary>
    /// Every sound in Tapzy. <see cref="Play"/> takes a <see cref="Cue"/>: a folder of real clips (several
    /// variants, picked at random, each nudged a few percent in pitch so repeats never sound mechanical),
    /// or a sound synthesised in code for the ones no pack covers. A cue whose clips are missing falls
    /// back to a beep, so a game is never silent. Sounds play from a small pool of voices, and the same
    /// cue cannot restart within a few milliseconds, so fast chains don't pile up.
    /// </summary>
    public static class Sfx
    {
        const string PrefKey = "tapzy_sound";
        const int Voices = 12;
        const float Cooldown = 0.03f;
        static bool loaded, enabled = true;

        /// <summary>The player's sound setting. Saved on the device, shared by the hub and every game.</summary>
        public static bool Enabled
        {
            get
            {
                if (!loaded)
                {
                    enabled = PlayerPrefs.GetInt(PrefKey, 1) == 1;
                    loaded = true;
                }
                return enabled;
            }
            set
            {
                enabled = value;
                loaded = true;
                PlayerPrefs.SetInt(PrefKey, value ? 1 : 0);
            }
        }

        static AudioSource[] voices;
        static int nextVoice;
        static readonly Dictionary<Cue, AudioClip[]> cueClips = new Dictionary<Cue, AudioClip[]>();
        static readonly Dictionary<Cue, float> lastPlayed = new Dictionary<Cue, float>();
        static readonly Dictionary<int, AudioClip> blips = new Dictionary<int, AudioClip>();

        // ---------- the original short-hands, now on real sounds ----------

        public static void Click() => Play(Cue.Click, 0.6f);
        public static void Good() => Play(Cue.Select, 0.7f);
        public static void Great() => Play(Cue.Confirm, 0.8f);
        public static void Bad() => Play(Cue.Error, 0.7f);
        public static void Coin() => Play(Cue.Coin, 0.8f);

        /// <summary>
        /// A note <paramref name="step"/> semitones up: chains of hits, pops and hops climb in pitch so a streak
        /// sounds like it is building (GDD feedback toolkit). A plucked note pitched from <paramref name="baseHz"/>;
        /// capped at two octaves.
        /// </summary>
        public static void Rise(int step, float baseHz = 440f, float duration = 0.05f, float volume = 0.22f) =>
            Start(Cue.Pluck, Mathf.Clamp01(volume * 3f), baseHz / 520f * Mathf.Pow(2f, Mathf.Clamp(step, 0, 24) / 12f), false, 0f); // chains are meant to be quick

        // ---------- cues ----------

        /// <summary>Plays a cue. <paramref name="pitch"/> 1 is as recorded; <paramref name="vary"/> nudges it a few percent.</summary>
        public static void Play(Cue cue, float volume = 1f, float pitch = 1f, bool vary = true) => Start(cue, volume, pitch, vary, Cooldown);

        static void Start(Cue cue, float volume, float pitch, bool vary, float cooldown)
        {
            if (!Enabled) return;
            var now = Time.unscaledTime;
            if (lastPlayed.TryGetValue(cue, out var last) && now - last < cooldown) return;
            lastPlayed[cue] = now;

            var clips = ClipsFor(cue);
            if (clips.Length == 0)
            {
                Blip(FallbackHz(cue), 0.08f, 0.3f * volume);
                return;
            }
            var voice = NextVoice();
            voice.clip = clips[Random.Range(0, clips.Length)];
            voice.pitch = Mathf.Clamp(pitch * (vary ? Random.Range(0.95f, 1.05f) : 1f), 0.3f, 3f);
            voice.volume = Mathf.Clamp01(volume);
            voice.Play();
        }

        /// <summary>The clips behind a cue (loaded once). Empty if a clip cue's folder is missing.</summary>
        public static AudioClip[] ClipsFor(Cue cue)
        {
            if (cueClips.TryGetValue(cue, out var clips) && clips.Length > 0 && clips[0] != null) return clips;
            clips = cue >= Cue.Whoosh ? Synth(cue) : Resources.LoadAll<AudioClip>("Audio/Sfx/" + cue.ToString().ToLowerInvariant());
            cueClips[cue] = clips;
            return clips;
        }

        static AudioSource NextVoice()
        {
            if (voices == null || voices[0] == null)
            {
                var go = new GameObject("Sfx");
                Object.DontDestroyOnLoad(go);
                voices = new AudioSource[Voices];
                for (var i = 0; i < Voices; i++)
                {
                    voices[i] = go.AddComponent<AudioSource>();
                    voices[i].playOnAwake = false;
                }
            }
            // a free voice if there is one, else the oldest
            for (var i = 0; i < Voices; i++)
            {
                var v = voices[(nextVoice + i) % Voices];
                if (v.isPlaying) continue;
                nextVoice = (nextVoice + i + 1) % Voices;
                return v;
            }
            var oldest = voices[nextVoice];
            nextVoice = (nextVoice + 1) % Voices;
            return oldest;
        }

        static float FallbackHz(Cue cue) =>
            cue == Cue.Error || cue == Cue.Fall || cue == Cue.Thunk || cue == Cue.Clang ? 180f
            : cue == Cue.Confirm || cue == Cue.Win || cue == Cue.Best || cue == Cue.Jingle || cue == Cue.PowerUp ? 1175f
            : cue == Cue.Coin || cue == Cue.Glass ? 1320f
            : 620f;

        // ---------- synthesis ----------

        const int Rate = 44100;

        /// <summary>Three variants of a synthesised cue, each from its own fixed seed.</summary>
        static AudioClip[] Synth(Cue cue)
        {
            var clips = new AudioClip[3];
            for (var v = 0; v < 3; v++)
            {
                var rng = new System.Random((int)cue * 31 + v);
                float[] data;
                switch (cue)
                {
                    case Cue.Whoosh: data = Whoosh(rng, 0.26f + v * 0.04f); break;
                    case Cue.Splat: data = Splat(rng, 0.2f + v * 0.03f); break;
                    case Cue.Boom: data = Boom(rng, 0.9f + v * 0.1f); break;
                    case Cue.Hiss: data = Hiss(rng, 0.6f); break;
                    case Cue.Heartbeat: data = Heartbeat(0.55f, 52f + v * 4f); break;
                    case Cue.Pop: data = Pop(rng, 0.09f, 820f + v * 90f); break;
                    default: data = Rumble(rng, 0.7f + v * 0.1f); break;
                }
                // scale every synthesised sound to the same safe peak, so none distorts and none is too quiet
                var peak = 0f;
                foreach (var x in data) peak = Mathf.Max(peak, Mathf.Abs(x));
                if (peak > 0f) for (var i = 0; i < data.Length; i++) data[i] *= 0.9f / peak;
                var clip = AudioClip.Create(cue + "_" + v, data.Length, 1, Rate, false);
                clip.SetData(data, 0);
                clips[v] = clip;
            }
            return clips;
        }

        static float Noise(System.Random rng) => (float)rng.NextDouble() * 2f - 1f;

        /// <summary>Air rushing past: noise through a filter that opens and closes, swelling and fading.</summary>
        static float[] Whoosh(System.Random rng, float seconds)
        {
            var n = (int)(Rate * seconds);
            var d = new float[n];
            float low = 0f, band = 0f;
            for (var i = 0; i < n; i++)
            {
                var t = (float)i / n;
                var cutoff = Mathf.Lerp(0.02f, 0.25f, Mathf.Sin(t * Mathf.PI)); // opens then closes
                low += cutoff * (Noise(rng) - low);
                band += cutoff * (low - band);
                d[i] = (low - band) * 3.2f * Mathf.Pow(Mathf.Sin(t * Mathf.PI), 1.5f);
            }
            return d;
        }

        /// <summary>Something wet landing: a dull noise burst over a short low thump.</summary>
        static float[] Splat(System.Random rng, float seconds)
        {
            var n = (int)(Rate * seconds);
            var d = new float[n];
            var low = 0f;
            for (var i = 0; i < n; i++)
            {
                var t = (float)i / Rate;
                low += 0.18f * (Noise(rng) - low);
                var env = Mathf.Exp(-t * 22f) * Mathf.Min(1f, t * 600f);
                d[i] = (low * 1.6f + Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(160f, 70f, t / seconds) * t) * 0.5f) * env;
            }
            return d;
        }

        /// <summary>An explosion: low rumbling noise and a falling sub tone.</summary>
        static float[] Boom(System.Random rng, float seconds)
        {
            var n = (int)(Rate * seconds);
            var d = new float[n];
            var low = 0f;
            var phase = 0f;
            for (var i = 0; i < n; i++)
            {
                var t = (float)i / Rate;
                low += 0.06f * (Noise(rng) - low);
                phase += 2f * Mathf.PI * Mathf.Lerp(70f, 30f, t / seconds) / Rate;
                var env = Mathf.Exp(-t * 4.5f) * Mathf.Min(1f, t * 300f);
                d[i] = Mathf.Clamp((low * 3.5f + Mathf.Sin(phase) * 0.8f) * env, -1f, 1f);
            }
            return d;
        }

        /// <summary>A fuse: bright crackling noise, steady, with soft ends so it can repeat.</summary>
        static float[] Hiss(System.Random rng, float seconds)
        {
            var n = (int)(Rate * seconds);
            var d = new float[n];
            var low = 0f;
            for (var i = 0; i < n; i++)
            {
                var t = (float)i / n;
                var x = Noise(rng);
                low += 0.3f * (x - low);
                var crackle = rng.NextDouble() < 0.002 ? 2.5f : 1f;
                d[i] = (x - low) * 0.35f * crackle * Mathf.Min(1f, Mathf.Min(t, 1f - t) * 12f);
            }
            return d;
        }

        /// <summary>Lub-dub: two soft low thumps.</summary>
        static float[] Heartbeat(float seconds, float hz)
        {
            var n = (int)(Rate * seconds);
            var d = new float[n];
            for (var i = 0; i < n; i++)
            {
                var t = (float)i / Rate;
                var beat = Thump(t, hz, 1f) + Thump(t - 0.2f, hz * 0.9f, 0.7f);
                d[i] = beat;
            }
            return d;
        }

        static float Thump(float t, float hz, float gain) =>
            t < 0f ? 0f : Mathf.Sin(2f * Mathf.PI * hz * t) * Mathf.Exp(-t * 18f) * Mathf.Min(1f, t * 400f) * gain;

        /// <summary>A bubble popping: a quick downward chirp with a tiny click.</summary>
        static float[] Pop(System.Random rng, float seconds, float hz)
        {
            var n = (int)(Rate * seconds);
            var d = new float[n];
            var phase = 0f;
            for (var i = 0; i < n; i++)
            {
                var t = (float)i / Rate;
                phase += 2f * Mathf.PI * Mathf.Lerp(hz, hz * 0.35f, t / seconds) / Rate;
                var click = i < 40 ? Noise(rng) * 0.4f : 0f;
                d[i] = (Mathf.Sin(phase) * 0.8f + click) * Mathf.Exp(-t * 45f);
            }
            return d;
        }

        /// <summary>The ground shaking: low, slow noise with a deep hum.</summary>
        static float[] Rumble(System.Random rng, float seconds)
        {
            var n = (int)(Rate * seconds);
            var d = new float[n];
            var low = 0f;
            for (var i = 0; i < n; i++)
            {
                var t = (float)i / n;
                low += 0.02f * (Noise(rng) - low);
                d[i] = (low * 6f + Mathf.Sin(2f * Mathf.PI * 45f * i / Rate) * 0.4f) * Mathf.Sin(t * Mathf.PI) * 0.8f;
            }
            return d;
        }

        // ---------- the beep synth (fallback, and custom tones) ----------

        public static void Blip(float frequency, float duration = 0.08f, float volume = 0.3f)
        {
            if (!Enabled) return;
            var key = Mathf.RoundToInt(frequency) * 1000 + Mathf.RoundToInt(duration * 1000f);
            if (!blips.TryGetValue(key, out var clip) || clip == null)
            {
                var n = Mathf.Max(1, Mathf.RoundToInt(Rate * duration));
                var data = new float[n];
                for (var i = 0; i < n; i++)
                {
                    var env = 1f - (float)i / n;
                    data[i] = Mathf.Sin(2f * Mathf.PI * frequency * i / Rate) * env * env;
                }
                clip = AudioClip.Create("blip" + key, n, 1, Rate, false);
                clip.SetData(data, 0);
                blips[key] = clip;
            }
            var voice = NextVoice();
            voice.clip = clip;
            voice.pitch = 1f;
            voice.volume = Mathf.Clamp01(volume);
            voice.Play();
        }
    }
}
