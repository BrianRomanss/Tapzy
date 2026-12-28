using UnityEngine;

namespace Tapzy.UI
{
    /// <summary>
    /// The player faces (Resources/Art/face_01 to face_12), each already in its own coloured circle. A name always
    /// gives the same face, on every phone, so nothing about faces needs to be sent or stored.
    /// </summary>
    public static class Faces
    {
        public const int Count = 12;

        /// <summary>The face that goes with a name, 0 to 11.</summary>
        public static int IndexFor(string name)
        {
            unchecked
            {
                var hash = 2166136261u;
                foreach (var c in name ?? "") hash = (hash ^ c) * 16777619u;
                return (int)((hash ^ (hash >> 15)) % Count);
            }
        }

        /// <summary>The picture for a face, or null while the art is missing.</summary>
        public static Sprite Get(int index) => Art.Get("face_" + ((index % Count + Count) % Count + 1).ToString("00"));

        public static Sprite For(string name) => Get(IndexFor(name));
    }
}
