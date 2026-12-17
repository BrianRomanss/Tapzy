using System;
using NUnit.Framework;
using Tapzy.UI;
using UnityEngine;

namespace Tapzy.Tests.Editor
{
    /// <summary>Every sound cue has something to play, and the Sound and Music settings are kept apart.</summary>
    public class AudioTests
    {
        [Test]
        public void EveryCueHasClips()
        {
            foreach (Cue cue in Enum.GetValues(typeof(Cue)))
            {
                var clips = Sfx.ClipsFor(cue);
                Assert.Greater(clips.Length, 0, cue + ": no clips (a folder under Resources/Audio/Sfx, or a synthesised cue)");
                foreach (var clip in clips)
                {
                    Assert.IsNotNull(clip, cue + ": a clip failed to load");
                    Assert.Greater(clip.length, 0.01f, cue + ": " + clip.name + " is empty");
                    Assert.Less(clip.length, 4f, cue + ": " + clip.name + " is too long for an effect");
                }
            }
        }

        [Test]
        public void SynthesisedCuesAreAudibleAndNotClipping()
        {
            foreach (var cue in new[] { Cue.Whoosh, Cue.Splat, Cue.Boom, Cue.Hiss, Cue.Heartbeat, Cue.Pop, Cue.Rumble })
                foreach (var clip in Sfx.ClipsFor(cue))
                {
                    var data = new float[clip.samples];
                    clip.GetData(data, 0);
                    var peak = 0f;
                    foreach (var x in data) peak = Mathf.Max(peak, Mathf.Abs(x));
                    Assert.Greater(peak, 0.05f, cue + " is silent");
                    Assert.LessOrEqual(peak, 1f, cue + " clips");
                }
        }

        [Test]
        public void MusicTracksAreInPlaceAndStream()
        {
            foreach (var track in new[] { "hub", "board" })
            {
                var clip = Resources.Load<AudioClip>("Audio/Music/" + track);
                Assert.IsNotNull(clip, track + " music is missing from Resources/Audio/Music");
                Assert.Greater(clip.length, 30f, track + " is long enough not to grate");
                Assert.AreEqual(AudioClipLoadType.Streaming, clip.loadType, track + " streams instead of filling memory");
            }
        }

        [Test]
        public void SoundAndMusicSettingsAreSeparateAndSaved()
        {
            var sound = Sfx.Enabled;
            var music = Music.Enabled;
            try
            {
                Sfx.Enabled = true;
                Music.Enabled = false;
                Assert.IsTrue(Sfx.Enabled);
                Assert.IsFalse(Music.Enabled, "turning music off leaves sound on");
                Assert.AreEqual(0, PlayerPrefs.GetInt("tapzy_music", 1), "saved on the device");
                Music.Enabled = true;
                Assert.IsTrue(Music.Enabled);
            }
            finally
            {
                Sfx.Enabled = sound;
                Music.Enabled = music;
            }
        }
    }
}
