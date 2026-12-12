using Atlantis.Core;
using UnityEngine;

namespace Atlantis.Player
{
    internal sealed class CreatureDigArea
    {
        private const int EdgeSegments = 12;
        internal readonly DigArea Grid;
        internal readonly ExcavationSite Site;
        internal readonly LineRenderer Outline;

        internal CreatureDigArea(DigArea grid, ExcavationSite site, LineRenderer outline, bool completionNotified)
        {
            Grid = grid;
            Site = site;
            Outline = outline;
            Name = $"Alan {grid.Number}";
            CompletionNotified = completionNotified;
        }

        internal string Name { get; }
        internal Vector3 Centre => SurfacePoint(Grid.X, Grid.Z);
        internal int Workers { get; set; }
        internal bool CompletionNotified { get; set; }
        internal bool OverlapBlocked { get; set; }
        internal bool IsAvailable => !OverlapBlocked && Site != null && Site.isActiveAndEnabled && Site.State != null;

        internal DigAreaSaveData Capture()
        {
            var data = Grid.Capture();
            data.completionNotified = CompletionNotified;
            return data;
        }

        internal Vector3 CellCentre(int index)
        {
            var (x, z) = Grid.CentreOf(index);
            return SurfacePoint(x, z);
        }

        private Vector3 SurfacePoint(float x, float z)
        {
            var point = new Vector3(x, Site.transform.position.y, z);
            if (Site.TryGroundHeight(point, out float y))
                point.y = y;
            return point;
        }

        internal static void Project(LineRenderer line, ExcavationSite site, Vector3 centre, float sizeX, float sizeZ)
        {
            float hx = sizeX * 0.5f, hz = sizeZ * 0.5f;
            for (int i = 0; i < EdgeSegments; i++)
            {
                float t = (float)i / EdgeSegments;
                Vertex(i, Mathf.Lerp(-hx, hx, t), -hz);
                Vertex(EdgeSegments + i, hx, Mathf.Lerp(-hz, hz, t));
                Vertex(2 * EdgeSegments + i, Mathf.Lerp(hx, -hx, t), hz);
                Vertex(3 * EdgeSegments + i, -hx, Mathf.Lerp(hz, -hz, t));
            }

            void Vertex(int index, float x, float z)
            {
                var point = centre + new Vector3(x, 0f, z);
                if (site.TryGroundHeight(point, out float y))
                    point.y = y;
                point.y += 0.08f;
                line.SetPosition(index, point);
            }
        }

        internal static LineRenderer MakeOutline(Transform parent, Material material, string label, Color colour)
        {
            var line = new GameObject(label).AddComponent<LineRenderer>();
            line.transform.SetParent(parent, worldPositionStays: false);
            line.sharedMaterial = material;
            line.startColor = line.endColor = colour;
            line.widthMultiplier = 0.085f;
            line.useWorldSpace = true;
            line.loop = true;
            line.positionCount = EdgeSegments * 4;
            line.enabled = false;
            return line;
        }
    }
}
