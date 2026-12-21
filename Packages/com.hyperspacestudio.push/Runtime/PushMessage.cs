using System.Collections.Generic;

namespace HyperSpace.Push
{
    /// <summary>One push message. <see cref="Opened"/>: the player tapped it in the phone's notification shade.</summary>
    public sealed class PushMessage
    {
        public string Title = "";
        public string Body = "";
        public Dictionary<string, string> Data = new Dictionary<string, string>();
        public bool Opened;

        /// <summary>A data value, or <paramref name="fallback"/> when the message has none.</summary>
        public string Get(string key, string fallback = null) => Data != null && Data.TryGetValue(key, out var v) ? v : fallback;

        public override string ToString() => (Opened ? "[opened] " : "") + Title + " - " + Body;
    }
}
