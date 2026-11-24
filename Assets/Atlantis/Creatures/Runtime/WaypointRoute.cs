using UnityEngine;

namespace Atlantis.Creatures
{
    public sealed class WaypointRoute : MonoBehaviour
    {
        public Transform[] points;

        private void OnDrawGizmos()
        {
            if (points == null || points.Length == 0)
                return;

            Gizmos.color = Color.cyan;
            for (int i = 0; i < points.Length; i++)
            {
                Transform point = points[i];
                if (point == null)
                    continue;

                Gizmos.DrawWireSphere(point.position, 0.25f);
                Transform next = points[(i + 1) % points.Length];
                if (next != null)
                    Gizmos.DrawLine(point.position, next.position);
            }
        }
    }
}
