using System.Collections.Generic;
using UnityEngine;

namespace Atlantis.Player.Editor
{
    // Light environmental dressing: coral, seaweed, shells and wreck debris in clusters around the places players
    // visit. Decor has no colliders and keeps 3 m away from anything interactive, so it is never mistaken for loot
    // and never blocks it. Seeded random: every rebuild places the same pieces.
    internal static class SeabedDetails
    {
        private static readonly (Vector2 center, float radius, (string model, int count)[] pieces)[] Areas =
        {
            (new(-38f, -70f), 22f, new[] { ("Decor_CoralBranch", 6), ("Decor_CoralBrain", 4), ("Decor_CoralFan", 3), ("Decor_Seaweed", 10), ("Decor_Shell", 8) }),
            (new(45f, -70f), 17f, new[] { ("Decor_Plank", 5), ("Decor_Barrel", 3), ("Decor_CoralBranch", 4), ("Decor_Seaweed", 6), ("Decor_Shell", 4) }),
            (new(-85f, -40f), 15f, new[] { ("Decor_Shell", 7), ("Decor_Seaweed", 3), ("Decor_CoralBrain", 2) }),
            (new(-80f, 60f), 15f, new[] { ("Decor_Seaweed", 6), ("Decor_CoralFan", 3), ("Decor_Shell", 4) }),
            (new(80f, -35f), 11f, new[] { ("Decor_Seaweed", 3), ("Decor_CoralBranch", 2), ("Decor_Plank", 2) }),
            (new(0f, -20f), 95f, new[] { ("Decor_Seaweed", 10), ("Decor_CoralBranch", 6), ("Decor_CoralBrain", 4), ("Decor_CoralFan", 4) }),
        };

        internal static void Build(Transform reef, Terrain terrain)
        {
            var root = new GameObject("Seabed Details").transform;
            root.SetParent(reef, false);
            var avoid = new List<Vector3>();
            foreach (Behaviour behaviour in Object.FindObjectsByType<Behaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (behaviour is IInteractable || behaviour is RefillZone || behaviour is SalvageSpawnPoint || behaviour is SalvageDeliveryZone)
                    avoid.Add(behaviour.transform.position);

            var random = new System.Random(2026);
            foreach (var area in Areas)
                foreach ((string model, int count) in area.pieces)
                    for (int i = 0, tries = 0; i < count && tries < count * 20; tries++)
                    {
                        float angle = (float)random.NextDouble() * Mathf.PI * 2f;
                        float distance = Mathf.Sqrt((float)random.NextDouble()) * area.radius;
                        Vector2 xz = area.center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * distance;
                        if (Mathf.Abs(xz.x) > 110f || Mathf.Abs(xz.y) > 110f || Near(avoid, xz, 3f))
                            continue;
                        float ground = SalvageTestAreaBuilder.Ground(terrain, xz);
                        // Stay in the swimmable band; nothing on the deep slopes past the safe depth.
                        if (ground < -28f)
                            continue;
                        GameObject piece = ModelKit.Place(model, root, Vector3.zero,
                            new Vector3(0f, (float)random.NextDouble() * 360f, 0f), 0.7f + (float)random.NextDouble() * 0.6f);
                        piece.transform.position = new Vector3(xz.x, ground - 0.05f, xz.y);
                        piece.isStatic = true;
                        i++;
                    }
        }

        private static bool Near(List<Vector3> points, Vector2 xz, float radius)
        {
            foreach (Vector3 point in points)
                if ((new Vector2(point.x, point.z) - xz).sqrMagnitude < radius * radius)
                    return true;
            return false;
        }
    }
}
