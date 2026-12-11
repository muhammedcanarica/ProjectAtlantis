using System.Collections.Generic;
using UnityEngine;

namespace Atlantis.Presentation
{
    // A box (in this transform's space) where the music switches to its category, e.g. ancient ruins.
    [DisallowMultipleComponent]
    public sealed class MusicZone : MonoBehaviour
    {
        internal static readonly List<MusicZone> Active = new();

        [SerializeField] private MusicCategory category = MusicCategory.AncientRuins;
        [SerializeField] private Vector3 size = new(60f, 80f, 60f);

        public MusicCategory Category => category;

        public void Configure(MusicCategory zoneCategory, Vector3 zoneSize)
        {
            category = zoneCategory;
            size = zoneSize;
        }

        public bool Contains(Vector3 worldPoint)
        {
            Vector3 local = transform.InverseTransformPoint(worldPoint);
            Vector3 half = size * 0.5f;
            return Mathf.Abs(local.x) <= half.x && Mathf.Abs(local.y) <= half.y && Mathf.Abs(local.z) <= half.z;
        }

        // Highest category of the active zones that contain the point; Surface when there is none.
        public static MusicCategory At(Vector3 worldPoint)
        {
            MusicCategory best = MusicCategory.Surface;
            for (int i = 0; i < Active.Count; i++)
            {
                MusicZone zone = Active[i];
                if (zone.category > best && zone.Contains(worldPoint))
                    best = zone.category;
            }
            return best;
        }

        private void OnEnable() => Active.Add(this);

        private void OnDisable() => Active.Remove(this);

        private void OnDrawGizmosSelected()
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(0.3f, 0.9f, 0.8f, 0.6f);
            Gizmos.DrawWireCube(Vector3.zero, size);
        }
    }
}
