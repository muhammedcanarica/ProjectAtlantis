using System;
using UnityEngine;

namespace Atlantis.Player
{
    // Authored ground for one ocean scene. Ground queries use the same published meshes as swimming physics.
    public sealed class Seabed : MonoBehaviour
    {
        [Serializable]
        public struct Region
        {
            public ExcavationSite patch;
            public MeshCollider transition;
            public Rect hole;
        }

        [SerializeField] private Terrain terrain;
        [SerializeField] private Region[] regions;

        public void Configure(Terrain floor, params Region[] patches)
        {
            terrain = floor;
            regions = patches;
        }

        internal ExcavationSite ExcavationAt(Vector3 point)
        {
            foreach (Region region in regions)
                if (region.patch.isActiveAndEnabled && region.patch.Contains(point))
                    return region.patch;
            return null;
        }

        public bool TryGetSeabedHeight(Vector3 point, out float y)
        {
            y = default;
            var ray = new Ray(new Vector3(point.x, terrain.transform.position.y + terrain.terrainData.size.y + 1f,
                point.z), Vector3.down);
            foreach (Region region in regions)
            {
                bool inPatch = region.patch.Contains(point);
                if (inPatch && region.patch.TryPublishedGroundHeight(ray, out y))
                    return true;
                if (inPatch || InHole(region.hole, point))
                {
                    if (!region.transition.Raycast(ray, out RaycastHit hit, Mathf.Infinity))
                        return false;
                    y = hit.point.y;
                    return true;
                }
            }

            y = terrain.transform.position.y + terrain.SampleHeight(point);
            return true;
        }

        private static bool InHole(Rect hole, Vector3 point) =>
            point.x >= hole.xMin && point.x <= hole.xMax && point.z >= hole.yMin && point.z <= hole.yMax;

        public bool IsGround(Collider collider) =>
            collider is TerrainCollider || ExcavationSite.OwnerOf(collider) != null || IsTransition(collider);

        internal bool IsTransition(Collider collider)
        {
            foreach (Region region in regions)
                if (collider == region.transition)
                    return true;
            return false;
        }
    }
}
