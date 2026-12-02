using System.Collections.Generic;
using Atlantis.Presentation;
using UnityEngine;
using static Atlantis.Player.Editor.OceanLifeModels;

namespace Atlantis.Player.Editor
{
    internal sealed class SeabedDetails
    {
        private const float InteractionClearance = 3f;
        private const float WreckClearance = 12f;
        private const float RuinClearance = 40f;
        internal const float KelpFootprint = 2.4f;

        private readonly Terrain terrain;
        private readonly Transform root;
        private readonly System.Random random = new(2026);
        private readonly List<Vector2> interactions = new();
        private readonly List<Bounds> stations = new();
        private readonly List<Bounds> wrecks = new();

        internal static void Build(Transform reef, Terrain terrain) => new SeabedDetails(reef, terrain).Build();

        private SeabedDetails(Transform reef, Terrain terrain)
        {
            this.terrain = terrain;
            root = new GameObject("Seabed Details").transform;
            root.SetParent(reef, false);
            foreach (Behaviour behaviour in Object.FindObjectsByType<Behaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (behaviour is IInteractable || behaviour is RefillZone || behaviour is SalvageSpawnPoint || behaviour is SalvageDeliveryZone)
                    interactions.Add(XZ(behaviour.transform.position));

                // Include the full horizontal footprint of the scene's axis-aligned station triggers.
                if ((behaviour is RefillZone || behaviour is SalvageDeliveryZone) && behaviour.TryGetComponent(out BoxCollider box))
                    stations.Add(new Bounds(box.transform.TransformPoint(box.center), Vector3.Scale(box.size, box.transform.lossyScale)));
            }
            foreach (MeshFilter filter in reef.GetComponentsInChildren<MeshFilter>())
            {
                string mesh = filter.sharedMesh != null ? filter.sharedMesh.name : null;
                if ((mesh == MerchantWreckSite.HullModel || mesh == ResearchVesselSite.HullModel) &&
                    filter.TryGetComponent(out Renderer hull))
                    wrecks.Add(hull.bounds);
            }
        }

        private void Build()
        {
            CampCorals();
            CacheFringe();
            WreckTrail(new(9f, -77f), new(19f, -72f), "Decor_Plank");
            WreckTrail(new(50f, -13f), new(60f, -18f), "ResearchVessel_Debris");
            KelpForest();

            School("Camp Amber School", AmberFish, new(-44f, -60f), 2.65f, 22, 2.7f, 0.56f, 20261);
            School("Boat Blue School", BlueFish, new(-24f, -68f), 2.75f, 22, 2.6f, 0.49f, 20262);
            School("Camp East School", AmberFish, new(-30f, -63f), 2.9f, 20, 2.5f, 0.57f, 20263);
            School("Merchant Silver School", SilverFish, new(15f, -57f), 2.95f, 28, 3.4f, 0.28f, 20264);
            School("Research Blue School", BlueFish, new(62f, -11f), 2.72f, 26, 2.75f, 0.32f, 20265, 1.95f);
            School("Kelp South School", BlueFish, new(-80f, -13f), 2.5f, 21, 2.6f, 0.49f, 20266);
            School("Kelp North School", AmberFish, new(-78f, 6f), 2.9f, 20, 2.55f, 0.54f, 20267);

            Material sediment = ModelKit.FxMaterial("OceanSediment", new Color(0.65f, 0.72f, 0.62f, 0.30f));
            Material bubbles = ModelKit.FxMaterial("OceanBubbles", new Color(0.78f, 0.94f, 1f, 0.48f));
            Particles("Camp Bubbles", new(-48f, -76f), bubbles, 20268u, true);
            Particles("Kelp Sediment", new(-90f, -4f), sediment, 20269u, false);
            Particles("Wreck Approach Sediment", new(14f, -72f), sediment, 20270u, false);
        }

        private void CampCorals()
        {
            // Patch centres follow the east flank of the approach to the boat, with open water down the middle.
            Vector2[] patches = { new(-45f, -61f), new(-43f, -78f), new(-33f, -57f),
                new(-29f, -63f), new(-24f, -66f), new(-21f, -72f), new(-20f, -78f) };
            string[] pieces = { ReefRock, "Decor_CoralBranch", "Decor_CoralBrain", "Decor_CoralFan", "Decor_CoralBranch", ReefRock };
            foreach (Vector2 patch in patches)
            {
                for (int i = 0; i < pieces.Length; i++)
                {
                    float angle = i * Mathf.PI / 3f + Range(-0.27f, 0.27f);
                    Vector2 xz = patch + Polar(angle, Range(0.8f, 2.65f));
                    float size = Range(0.8f, 1.45f);
                    GroundPiece(pieces[i], xz, Range(0f, 360f), Vector3.one * size, 0.72f * size);
                }
            }

            // Place the taller heads and fans along the outside of the camp-to-boat swim line.
            GroundPiece(ReefCoralCluster, new(-43f, -60.5f), 24f, Vector3.one, 1.3f);
            GroundPiece(ReefCoralCluster, new(-29f, -63f), 152f, Vector3.one * 1.05f, 1.37f);
            GroundPiece(ReefCoralCluster, new(-24f, -65f), 82f, Vector3.one * 0.94f, 1.23f);
            GroundPiece(ReefCoralCluster, new(-20f, -73f), 203f, Vector3.one, 1.3f);
        }

        private void CacheFringe()
        {
            // Leave the inner 9 m empty and favor low forms at the edge of the search area.
            string[] pieces = { "Decor_Shell", ReefRock, "Decor_Shell", "Decor_Seaweed", SandRipple,
                "Decor_Shell", "Decor_Seaweed", "Decor_Shell", ReefRock, SandRipple, "Decor_Shell",
                "Decor_Seaweed", "Decor_Shell", ReefRock, "Decor_Shell", SandRipple };
            for (int i = 0; i < pieces.Length; i++)
            {
                float angle = i * 2f * Mathf.PI / pieces.Length + Range(-0.12f, 0.12f);
                string piece = pieces[i];
                float size = piece == SandRipple ? Range(0.9f, 1.16f) : Range(0.5f, 0.9f);
                Vector2 xz = ExpeditionAreaBuilder.CacheCenter + Polar(angle, Range(10.2f, 12.8f));
                GroundPiece(piece, xz, Range(0f, 360f), Vector3.one * size, size);
            }
        }

        private void WreckTrail(Vector2 from, Vector2 toward, string secondary)
        {
            Vector2 direction = (toward - from).normalized;
            var across = new Vector2(-direction.y, direction.x);
            float yaw = Mathf.Atan2(direction.x, direction.y) * Mathf.Rad2Deg;
            for (int i = 0; i < 7; i++)
            {
                Vector2 xz = Vector2.Lerp(from, toward, i / 6f) + across * Range(-2.1f, 2.1f);
                float size = Mathf.Lerp(0.48f, 1.05f, i / 6f) * Range(0.8f, 1f);
                GroundPiece(i % 2 == 0 ? WreckFragment : secondary, xz, yaw + Range(-35f, 35f), Vector3.one * size, size);
            }
        }

        private void KelpForest()
        {
            // The two banks follow a bend east, then turn back towards the ruins. Outside clusters obscure the flanks.
            Vector2[] clusters =
            {
                new(-85.5f, -16f), new(-76.5f, -16f), new(-84f, -8f), new(-74f, -8f),
                new(-82.5f, 0f), new(-72.5f, 0f), new(-83.5f, 8f), new(-73.5f, 8f),
                new(-86f, 16f), new(-76f, 16f),
                new(-94f, -12f), new(-94f, -2f), new(-94f, 9f),
                new(-64f, -10f), new(-63f, 2f), new(-64f, 14f),
            };
            var moving = new List<Transform>(clusters.Length);
            foreach (Vector2 xz in clusters)
            {
                Transform cluster = GroundPiece(TallKelp, xz, Range(0f, 360f), Vector3.one, KelpFootprint, moving: true);
                if (cluster != null)
                    moving.Add(cluster);
            }
            if (moving.Count > 0)
                root.gameObject.AddComponent<AmbientSway>().Configure(moving.ToArray());
        }

        private Transform GroundPiece(string recipe, Vector2 xz, float yaw, Vector3 scale, float footprint, bool moving = false)
        {
            if (!ClearOfSites(xz, footprint))
                return null;
            float clearance = InteractionClearance + footprint;
            float clearanceSquared = clearance * clearance;
            foreach (Vector2 point in interactions)
                if ((point - xz).sqrMagnitude < clearanceSquared)
                    return null;
            foreach (Bounds station in stations)
                if (HorizontalDistanceSquared(station, xz) < clearanceSquared)
                    return null;

            Vector3 ground = ExpeditionAreaBuilder.Ground3(terrain, xz);
            if (ground.y < -28f)
                return null;
            GameObject piece = ModelKit.Place(recipe, root, Vector3.zero, new Vector3(0f, yaw, 0f));
            piece.transform.position = ground + Vector3.down * 0.04f;
            piece.transform.localScale = scale;
            piece.isStatic = !moving;
            return piece.transform;
        }

        private void School(string name, string model, Vector2 xz, float altitude, int count, float radius, float speed,
            int seed, float scale = 1f)
        {
            // Reserve the whole orbit and the fish mesh, including the drift and separation offsets.
            if (!ClearOfSites(xz, radius * 1.35f + 1.2f))
                return;
            GameObject school = ModelKit.Place(model, root, Vector3.zero, Vector3.zero, scale);
            school.name = name;
            school.transform.position = ExpeditionAreaBuilder.Ground3(terrain, xz) + Vector3.up * altitude;
            school.AddComponent<FishSchool>().Configure(count, radius, speed, seed);
        }

        private void Particles(string name, Vector2 xz, Material material, uint seed, bool bubbles)
        {
            if (!ClearOfSites(xz, 2f))
                return;
            var host = new GameObject(name);
            host.transform.SetParent(root, false);
            host.transform.position = ExpeditionAreaBuilder.Ground3(terrain, xz) + Vector3.up * (bubbles ? 0.55f : 1.7f);
            var system = host.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            system.useAutoRandomSeed = false;
            system.randomSeed = seed;
            ParticleSystem.MainModule main = system.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.cullingMode = ParticleSystemCullingMode.Pause;
            main.startLifetime = bubbles ? new(3f, 5f) : new(5f, 8f);
            main.startSpeed = bubbles ? new(0.15f, 0.30f) : new(0.03f, 0.09f);
            main.startSize = bubbles ? new(0.045f, 0.095f) : new(0.025f, 0.07f);
            main.gravityModifier = bubbles ? -0.035f : 0f;
            main.maxParticles = 18;
            ParticleSystem.ShapeModule shape = system.shape;
            shape.shapeType = bubbles ? ParticleSystemShapeType.Cone : ParticleSystemShapeType.Sphere;
            shape.angle = 12f;
            shape.radius = bubbles ? 0.28f : 1.3f;
            if (bubbles)
                shape.rotation = new Vector3(-90f, 0f, 0f);
            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTime = bubbles ? 1.6f : 1.1f;
            host.GetComponent<ParticleSystemRenderer>().sharedMaterial = material;
        }

        private bool ClearOfSites(Vector2 xz, float footprint)
        {
            float ruinGap = RuinClearance + footprint;
            if (Mathf.Abs(xz.x) + footprint > 110f || Mathf.Abs(xz.y) + footprint > 110f ||
                (xz - ExpeditionAreaBuilder.RuinCenter).sqrMagnitude < ruinGap * ruinGap)
                return false;
            float wreckGap = WreckClearance + footprint;
            foreach (Bounds wreck in wrecks)
                if (HorizontalDistanceSquared(wreck, xz) < wreckGap * wreckGap)
                    return false;
            return true;
        }

        private float Range(float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());
        private static Vector2 XZ(Vector3 point) => new(point.x, point.z);
        private static Vector2 Polar(float angle, float radius) => new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;

        private static float HorizontalDistanceSquared(Bounds bounds, Vector2 xz)
        {
            Vector3 closest = bounds.ClosestPoint(new Vector3(xz.x, bounds.center.y, xz.y));
            return (XZ(closest) - xz).sqrMagnitude;
        }
    }
}
