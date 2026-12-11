using System;
using UnityEngine;

namespace Atlantis.Presentation
{
    // Declaration order is the priority order: a higher value wins when several apply.
    public enum MusicCategory { Surface, Underwater, AncientRuins }

    public enum AudioChannel { Master, Music, SFX, Ambience }

    // Turns the listener's raw surroundings into a steady music category.
    [Serializable]
    public sealed class MusicEnvironment
    {
        [Tooltip("Eye depth below the water surface that counts as underwater (m).")]
        [Min(0f)] public float enterDepth = 0.6f;
        [Tooltip("Eye height above the water surface that counts as surfaced again (m).")]
        [Min(0f)] public float exitHeight = 0.25f;
        [Tooltip("A new category must hold this long before the music follows it (s).")]
        [Min(0f)] public float settleSeconds = 2.5f;

        private MusicCategory candidate;
        private float held;

        public bool IsUnderwater { get; private set; }
        public MusicCategory Current { get; private set; }

        public void Reset(float depth, MusicCategory zone)
        {
            IsUnderwater = depth >= enterDepth;
            Current = candidate = Resolve(IsUnderwater, zone);
            held = 0f;
        }

        // depth is positive below the surface. zone is the highest category of the zones around the listener.
        // Returns true when Current changed.
        public bool Update(float depth, MusicCategory zone, float deltaTime)
        {
            if (!IsUnderwater && depth >= enterDepth)
                IsUnderwater = true;
            else if (IsUnderwater && depth <= -exitHeight)
                IsUnderwater = false;

            MusicCategory next = Resolve(IsUnderwater, zone);
            if (next == Current)
            {
                candidate = next;
                held = 0f;
                return false;
            }
            if (next != candidate)
            {
                candidate = next;
                held = 0f;
            }
            held += deltaTime;
            if (held < settleSeconds)
                return false;
            Current = next;
            held = 0f;
            return true;
        }

        public static MusicCategory Resolve(bool underwater, MusicCategory zone)
        {
            MusicCategory water = underwater ? MusicCategory.Underwater : MusicCategory.Surface;
            return zone > water ? zone : water;
        }
    }
}
