using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using static Atlantis.Player.Editor.MeshBuilder;
using static Atlantis.Player.Editor.VisualModels;

namespace Atlantis.Player.Editor
{
    // Ancient temple complex around ExpeditionAreaBuilder.RuinCenter (V02). Approach from the south: a terrace
    // with a broken monumental gate and a colossus reads from far away; a short colonnade leads to a roofless
    // rotunda whose centre holds the buried tablet; roofed side passages lead to dark glyph chambers, and the
    // collapsed north wall is a second way out. Local frame: origin = RuinCenter on the seabed, +Z north.
    internal static class RuinSite
    {
        static RuinSite()
        {
            ModelKit.AddColor("StoneAncient", new Color(0.6f, 0.63f, 0.57f), 0.1f);
            ModelKit.AddColor("StoneAncientDark", new Color(0.36f, 0.4f, 0.38f), 0.08f);
            ModelKit.AddColor("GlyphDim", new Color(0.22f, 0.55f, 0.55f), 0.5f, 0f, new Color(0.1f, 0.42f, 0.4f));
            ModelKit.AddColor("Biolume", new Color(0.3f, 0.85f, 0.7f), 0.6f, 0f, new Color(0.25f, 0.95f, 0.7f));
        }

        internal static readonly (string name, Action<MeshBuilder> build)[] Recipes =
        {
            ("Ruin_Column", Column), ("Ruin_ColumnBroken", BrokenColumn), ("Ruin_ColumnDrum", ColumnDrum),
            ("Ruin_Wall", RuinWall), ("Ruin_GlyphSlab", GlyphSlab), ("Ruin_Dais", Dais),
            ("Ruin_GateTerrace", GateTerrace), ("Ruin_Gate", Gate), ("Ruin_Colossus", Colossus),
            ("Ruin_ColossusHead", ColossusHead), ("Ruin_Sanctum", Sanctum), ("Ruin_SideHall", SideHall),
            ("Ruin_Rubble", Rubble), ("Ruin_Glowcaps", Glowcaps),
            ("Ruin_AncientAnnex", AncientAnnex), ("Ruin_AnnexSandPlug", AnnexSandPlug),
        };

        // Gate line and sanctum radius in the local frame (also used by the review camera poses).
        internal const float GateZ = -22f;
        internal const float SanctumOuterRadius = 8f;
        private static readonly Vector3 AnnexFloorCenter = new(0f, -0.48f, 2.85f);
        private static readonly Vector3 AnnexFloorSize = new(5.28f, 0.96f, 5.8f);
        private static readonly Vector3 AnnexShelfSize = new(0.85f, 0.08f, 0.80f);

        private static Vector3 Ground3(Terrain terrain, Vector2 xz) => ExpeditionAreaBuilder.Ground3(terrain, xz);

        internal static Vector3 AnnexOrigin(Terrain terrain)
        {
            Vector2 at = ExpeditionAreaBuilder.RuinCenter + new Vector2(24f, 10f);
            // Set the floor just above the terrain across the interior, including beyond the cut.
            float y = Ground3(terrain, at).y;
            for (float z = 0f; z <= 6f; z += 0.5f)
            for (float x = -2.75f; x <= 2.75f; x += 0.5f)
                y = Mathf.Max(y, Ground3(terrain, at + new Vector2(x, z)).y);
            return new Vector3(at.x, y + 0.12f, at.y);
        }

        internal static void AnnexLights(Transform parent)
        {
            Light(parent, "Annex Entry Light", parent.TransformPoint(new Vector3(0f, 1.9f, 1.65f)), 1.4f, 4.2f);
            Light(parent, "Annex Relic Light", parent.TransformPoint(new Vector3(0f, 2.05f, 4.35f)), 2.1f, 4.8f,
                new Color(1f, 0.73f, 0.48f));
        }

        internal static void AddAnnexRelicSupports(GameObject room)
        {
            // Separate support colliders let the salvage rest ray find the shelves and floor beneath the roof.
            AddSupport(AnnexFloorCenter, AnnexFloorSize);
            AddSupport(AnnexShelfCenter(-1), AnnexShelfSize);
            AddSupport(AnnexShelfCenter(1), AnnexShelfSize);

            void AddSupport(Vector3 center, Vector3 size)
            {
                var support = room.AddComponent<BoxCollider>();
                support.center = center;
                support.size = size;
            }
        }

        private static Vector3 AnnexShelfCenter(int side) => new(side * 1.27f, 0.84f, 4.10f);

        internal static Transform Build(Transform reef, Terrain terrain, Vector2 center)
        {
            var ruin = new GameObject("Çökmüş sütunlar").transform;
            ruin.SetParent(reef, false);
            ruin.position = Ground3(terrain, center);
            Vector2 W(float x, float z) => center + new Vector2(x, z);

            // Big structures: one mesh each, the mesh doubles as the collider (static, non-convex).
            Piece(ruin, terrain, "Ruin_Sanctum", W(0f, 0f), 0f, 0.15f, true);
            Piece(ruin, terrain, "Ruin_Dais", W(0f, 0f), 0f, 0.15f, false);
            GameObject terrace = Piece(ruin, terrain, "Ruin_GateTerrace", W(0f, GateZ), 0f, 0.45f, true);
            GameObject gate = Piece(ruin, terrain, "Ruin_Gate", W(0f, GateZ), 0f, 0.45f, true);
            gate.transform.position = terrace.transform.position + Vector3.up * 2f;
            Piece(ruin, terrain, "Ruin_Colossus", W(12.5f, GateZ - 2f), 190f, 0.4f, true);
            GameObject head = Piece(ruin, terrain, "Ruin_ColossusHead", W(-12.5f, GateZ - 7f), 150f, 0.9f, true);
            head.transform.rotation *= Quaternion.Euler(-18f, 0f, 24f);
            Piece(ruin, terrain, "Ruin_SideHall", W(-SanctumOuterRadius + 0.3f, 0f), -90f, 0.15f, true);
            Piece(ruin, terrain, "Ruin_SideHall", W(SanctumOuterRadius - 0.3f, 0f), 90f, 0.15f, true);

            // Inner ring of tall columns (one broken, one a stump) and the colonnade avenue to the gate.
            (float angle, string model)[] ring =
            {
                (0f, "Ruin_Column"), (60f, "Ruin_Column"), (120f, "Ruin_Column"), (180f, "Ruin_Column"),
                (240f, "Ruin_ColumnBroken"), (300f, "Ruin_ColumnBroken"),
            };
            foreach ((float angle, string model) in ring)
            {
                float a = angle * Mathf.Deg2Rad;
                Column(ruin, terrain, model, W(Mathf.Cos(a) * 5f, Mathf.Sin(a) * 5f), angle * 0.7f, angle == 300f ? 1.1f : 1.75f);
            }
            Column(ruin, terrain, "Ruin_Column", W(-4.5f, -13.5f), 15f, 1.6f);
            Column(ruin, terrain, "Ruin_ColumnBroken", W(4.5f, -13.5f), 80f, 1.6f);
            Column(ruin, terrain, "Ruin_ColumnBroken", W(-4.5f, -10.5f), 140f, 1.6f);
            Column(ruin, terrain, "Ruin_Column", W(4.5f, -10.5f), 200f, 1.6f);
            Piece(ruin, terrain, "Ruin_ColumnDrum", W(6.8f, -12.6f), 65f, 0.2f, true, 1.6f);
            Piece(ruin, terrain, "Ruin_ColumnDrum", W(8.2f, -11.4f), 80f, 0.3f, true, 1.6f);
            Piece(ruin, terrain, "Ruin_GlyphSlab", W(-6.5f, -12f), 90f, 0.1f, true, 1.3f);
            Piece(ruin, terrain, "Ruin_GlyphSlab", W(0f, 10.5f), 180f, 0.1f, true, 1.3f);

            // Collapsed outer walls and half-buried rubble fields (decor: no colliders on the rubble).
            Piece(ruin, terrain, "Ruin_Wall", W(-10f, 11f), 35f, 0.3f, true, 1.4f);
            Piece(ruin, terrain, "Ruin_Wall", W(11f, 12f), -30f, 0.3f, true, 1.4f);
            Piece(ruin, terrain, "Ruin_Wall", W(-15f, -16f), 75f, 0.4f, true, 1.4f);
            (float x, float z, float yaw)[] rubble = { (-14f, -11f, 10f), (14f, -7f, 120f), (2f, 13f, 200f), (-7f, 15f, 300f), (9f, -30f, 40f), (-6f, -32f, 250f) };
            foreach ((float x, float z, float yaw) in rubble)
                Piece(ruin, terrain, "Ruin_Rubble", W(x, z), yaw, 0.25f, false);
            (float x, float z)[] glow = { (-2.8f, 3.2f), (3.1f, -2.6f), (-12.5f, 1.5f), (12.5f, -1.5f), (-15.5f, -1f), (15.5f, 1f), (0.5f, 9f) };
            foreach ((float x, float z) in glow)
                Piece(ruin, terrain, "Ruin_Glowcaps", W(x, z), x * 31f, 0.02f, false);

            // Controlled light: a soft cyan pool in the sanctum, dimmer ones in the dark chambers.
            Light(ruin, "Sanctum Light", Ground3(terrain, W(0f, 0f)) + Vector3.up * 4f, 2.2f, 13f);
            Light(ruin, "West Chamber Light", Ground3(terrain, W(-15.5f, 0f)) + Vector3.up * 2.2f, 1.2f, 6f);
            Light(ruin, "East Chamber Light", Ground3(terrain, W(15.5f, 0f)) + Vector3.up * 2.2f, 1.2f, 6f);
            Sediment(ruin, Ground3(terrain, W(0f, -6f)) + Vector3.up * 4f);
            return ruin;
        }

        private static GameObject Piece(Transform parent, Terrain terrain, string model, Vector2 xz, float yaw, float sink,
            bool solid, float scale = 1f)
        {
            GameObject piece = ModelKit.Place(model, parent, Vector3.zero, new Vector3(0f, yaw, 0f), scale);
            piece.name = model;
            piece.transform.position = Ground3(terrain, xz) + Vector3.down * sink;
            piece.isStatic = true;
            if (solid)
                piece.AddComponent<MeshCollider>().sharedMesh = piece.GetComponent<MeshFilter>().sharedMesh;
            return piece;
        }

        private static void Column(Transform parent, Terrain terrain, string model, Vector2 xz, float yaw, float scale)
        {
            GameObject column = Piece(parent, terrain, model, xz, yaw, 0.3f, false, scale);
            var capsule = column.AddComponent<CapsuleCollider>();
            capsule.radius = 0.5f;
            capsule.height = model == "Ruin_Column" ? 4f : 1.8f;
            capsule.center = new Vector3(0f, capsule.height * 0.5f, 0f);
        }

        private static void Light(Transform parent, string name, Vector3 position, float intensity, float range,
            Color? tint = null)
        {
            var light = new GameObject(name).AddComponent<UnityEngine.Light>();
            light.transform.SetParent(parent, true);
            light.transform.position = position;
            light.type = LightType.Point;
            light.color = tint ?? new Color(0.4f, 0.95f, 0.85f);
            light.intensity = intensity;
            light.range = range;
            light.shadows = LightShadows.None;
        }

        // Slow drifting silt in front of the sanctum: few large-lifetime particles, no collisions.
        private static void Sediment(Transform parent, Vector3 position)
        {
            var go = new GameObject("Sediment");
            go.transform.SetParent(parent, true);
            go.transform.position = position;
            var particles = go.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = particles.main;
            main.duration = 10f;
            main.loop = true;
            main.prewarm = true;
            main.startLifetime = 14f;
            main.startSpeed = 0.05f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.12f);
            main.startColor = new Color(0.75f, 0.9f, 0.85f, 0.35f);
            main.maxParticles = 120;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = particles.emission;
            emission.rateOverTime = 7f;
            var shape = particles.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(22f, 7f, 30f);
            var noise = particles.noise;
            noise.enabled = true;
            noise.strength = 0.08f;
            noise.frequency = 0.2f;
            go.GetComponent<ParticleSystemRenderer>().sharedMaterial =
                ModelKit.FxMaterial("Sediment", new Color(0.8f, 0.92f, 0.88f, 0.45f));
        }

        // ------------------------------------------------------------------------------------------ V02 models

        // Raised podium carrying the gate: 18 x 6 m core, three broad steps down on both sides, chipped edges.
        internal static void GateTerrace(MeshBuilder b)
        {
            var random = new System.Random(21);
            b.Box(At(0, 1f, 0), new Vector3(18f, 2f, 6f), "StoneAncient");
            for (int side = -1; side <= 1; side += 2)
                for (int i = 0; i < 3; i++)
                {
                    float top = 1.5f - i * 0.5f, z = side * (3.6f + i * 1.2f);
                    b.Box(At(0, top * 0.5f, z), new Vector3(15f - i * 0.6f, top, 1.2f), i % 2 == 0 ? "StoneAncientDark" : "StoneAncient");
                }
            // Edge blocks knocked loose.
            for (int i = 0; i < 6; i++)
            {
                float x = -8f + (float)random.NextDouble() * 16f, z = random.NextDouble() < 0.5 ? -7.6f : 7.6f;
                b.Box(At(x, 0.25f, z, (float)random.NextDouble() * 20f, (float)random.NextDouble() * 60f, 0),
                    new Vector3(1.2f, 0.5f, 0.8f), "StoneAncientDark");
            }
            Moss(b, -6f, 2.02f, 1.5f, 1.4f);
            Moss(b, 5f, 2.02f, -2f, 1.1f);
            Moss(b, 2f, 1.52f, 3.8f, 0.9f);
        }

        // Two tapered pylons with carved bands and glyph columns; the lintel's left half still spans, the right
        // half fell and leans on the ground beside the right pylon. Pivot on the terrace top.
        internal static void Gate(MeshBuilder b)
        {
            Vector2[] pylon = P(-1.75f, 0f, 1.75f, 0f, 1.4f, 9f, -1.4f, 9f);
            foreach (float x in new[] { -5.25f, 5.25f })
            {
                b.Extrude(At(x, 0, 0), pylon, 3f, "StoneAncient");
                b.Box(At(x, 0.4f, 0), new Vector3(4.2f, 0.8f, 3.6f), "StoneAncientDark");
                b.Box(At(x, 9.3f, 0), new Vector3(3.6f, 0.6f, 3.4f), "StoneAncientDark");
                foreach (float y in new[] { 3f, 6f })
                    b.Box(At(x, y, 0), new Vector3(3.6f - y * 0.06f, 0.25f, 3.15f), "StoneAncientDark");
                // Glyph column on the outward (south) face: clusters of short strokes, dots and arcs like an
                // unknown script, never the same twice (seeded per pylon).
                var script = new System.Random(x < 0f ? 31 : 37);
                for (int i = 0; i < 9; i++)
                {
                    float y = 1.3f + i * 0.82f;
                    for (int k = 0; k < 3; k++)
                    {
                        float gx = x - 0.45f + k * 0.45f + (float)script.NextDouble() * 0.1f;
                        switch (script.Next(4))
                        {
                            case 0: b.Box(At(gx, y, -1.52f, 0, 0, script.Next(4) * 45f), new Vector3(0.3f, 0.06f, 0.04f), "GlyphDim"); break;
                            case 1: b.Torus(TRS(new Vector3(gx, y, -1.52f), new Vector3(90, 0, script.Next(4) * 90f), Vector3.one), 0.12f, 0.03f, 10, 4, "GlyphDim", 180f); break;
                            case 2: b.Sphere(At(gx, y, -1.52f), new Vector3(0.05f, 0.05f, 0.03f), 6, 3, "GlyphDim"); break;
                            default: break;
                        }
                    }
                }
            }
            // Standing half of the lintel with a carved sun-eye disc.
            b.Box(At(-3.4f, 10.5f, 0), new Vector3(7.6f, 1.8f, 3.2f), "StoneAncient");
            b.Box(At(0.6f, 10.2f, 0, 0, 0, -12), new Vector3(1.1f, 1.2f, 3.0f), "StoneAncientDark");
            b.Torus(TRS(new Vector3(-3.4f, 10.5f, -1.62f), new Vector3(90, 0, 0), Vector3.one), 0.6f, 0.08f, 20, 4, "GlyphDim");
            b.Sphere(At(-3.4f, 10.5f, -1.62f), new Vector3(0.22f, 0.22f, 0.08f), 10, 5, "GlyphDim");
            // Fallen half, leaning outside the right pylon (the opening stays clear).
            b.Box(TRS(new Vector3(9.2f, 2.6f, 0.4f), new Vector3(0, 8, 58), Vector3.one), new Vector3(6.8f, 1.8f, 3f), "StoneAncient");
            Moss(b, -5.25f, 9.62f, 0.5f, 1.1f);
            Moss(b, -2.5f, 11.42f, 0.2f, 1.3f);
            Moss(b, 5.25f, 9.62f, -0.6f, 0.9f);
        }

        // Robed colossus (~11.5 m): plinth, draped body, shoulders, crowned head looking ahead, left hand on the
        // chest, right arm broken at the elbow. Faces +Z.
        internal static void Colossus(MeshBuilder b)
        {
            b.Box(At(0, 1f, 0), new Vector3(4.2f, 2f, 4.2f), "StoneAncientDark");
            b.Box(At(0, 2.15f, 0), new Vector3(3.6f, 0.3f, 3.6f), "StoneAncient");
            Func<float, float, float> drape = (a, h) => 1f + 0.06f * Mathf.Cos(a * 9f) * Mathf.Clamp01((8f - h) / 5f);
            b.Lathe(At(0, 0, 0), P(1.5f, 2.3f, 1.42f, 3.5f, 1.2f, 6f, 1.05f, 7.8f, 1.25f, 8.4f), 28, "StoneAncient", radiusScale: drape);
            b.Sphere(At(0, 8.6f, 0), new Vector3(1.75f, 0.75f, 0.95f), 16, 8, "StoneAncient");
            b.Cylinder(At(0, 9.1f, 0), 0.42f, 0.38f, 0.5f, 12, "StoneAncient");
            b.Sphere(At(0, 10.15f, 0.05f), new Vector3(0.62f, 0.78f, 0.66f), 16, 10, "StoneAncient");
            b.Box(At(0, 10.05f, 0.66f, -15, 0, 0), new Vector3(0.16f, 0.36f, 0.2f), "StoneAncient");
            b.Box(At(0, 10.38f, 0.58f), new Vector3(0.82f, 0.08f, 0.14f), "StoneAncientDark");
            foreach (float x in new[] { -0.24f, 0.24f })
                b.Box(At(x, 10.26f, 0.6f), new Vector3(0.2f, 0.07f, 0.06f), "Paint");
            b.Lathe(At(0, 10.55f, -0.05f), P(0.64f, 0f, 0.7f, 0.35f, 0.58f, 1.1f, 0.3f, 1.55f, 0.12f, 1.75f, 0f, 1.78f), 16, "StoneAncientDark");
            b.Torus(At(0, 10.75f, -0.05f), 0.69f, 0.05f, 16, 4, "GlyphDim");
            foreach (float x in new[] { -0.62f, 0.62f })
                b.Box(At(x, 9.75f, 0.05f, 0, 0, x * 8f), new Vector3(0.2f, 1.3f, 0.75f), "StoneAncientDark");
            // Left arm folded over the chest, right upper arm ending in a fracture.
            b.Cylinder(TRS(new Vector3(-1.45f, 8.4f, 0.1f), new Vector3(0, 0, 8), Vector3.one), 0.32f, 0.28f, -1.9f, 10, "StoneAncient");
            b.Cylinder(TRS(new Vector3(-1.2f, 6.7f, 0.35f), new Vector3(-80, 0, -55), Vector3.one), 0.27f, 0.24f, 1.6f, 10, "StoneAncient");
            b.Cylinder(TRS(new Vector3(1.45f, 8.4f, 0.1f), new Vector3(0, 0, -14), Vector3.one), 0.32f, 0.3f, -1.4f, 10, "StoneAncient");
            b.Sphere(At(1.6f, 7.05f, 0.1f), new Vector3(0.3f, 0.16f, 0.3f), 8, 4, "StoneAncientDark");
            Moss(b, 0.9f, 8.95f, -0.2f, 0.6f);
            Moss(b, -0.4f, 2.32f, 1.2f, 0.9f);
            Moss(b, 1.2f, 2.32f, -1f, 0.8f);
        }

        // Fallen colossal head (~3.4 m): face toward +Z, crown band, cracked; placed tilted and half sunk.
        internal static void ColossusHead(MeshBuilder b)
        {
            b.Sphere(At(0, 1.7f, 0), new Vector3(1.45f, 1.75f, 1.5f), 18, 10, "StoneAncient");
            b.Extrude(Axes(new Vector3(0, 1.55f, 1.45f), Vector3.right, Vector3.up, Vector3.forward),
                P(-0.3f, -0.45f, 0.3f, -0.45f, 0f, 0.55f), 0.55f, "StoneAncient");
            b.Box(At(0, 2.2f, 1.32f), new Vector3(1.9f, 0.22f, 0.4f), "StoneAncientDark");
            foreach (float x in new[] { -0.52f, 0.52f })
                b.Sphere(At(x, 1.95f, 1.36f), new Vector3(0.32f, 0.14f, 0.1f), 10, 5, "StoneAncientDark");
            b.Box(At(0, 0.95f, 1.32f), new Vector3(0.8f, 0.14f, 0.2f), "StoneAncientDark");
            b.Lathe(At(0, 2.85f, -0.1f), P(1.4f, 0f, 1.55f, 0.6f, 1.25f, 1.9f, 0.6f, 2.7f, 0f, 2.85f), 18, "StoneAncientDark");
            b.Torus(At(0, 3.25f, -0.1f), 1.5f, 0.07f, 20, 4, "GlyphDim");
            foreach (float x in new[] { -1.4f, 1.4f })
                b.Box(At(x, 1.2f, 0.1f), new Vector3(0.35f, 2.4f, 1.5f), "StoneAncientDark");
            b.Box(At(0.6f, 2.6f, 0.9f, 0, 30, 70), new Vector3(1.6f, 0.06f, 0.08f), "Paint");
            Moss(b, -0.6f, 3.47f, 0.2f, 0.9f);
            Moss(b, 1.1f, 2.6f, -0.9f, 0.7f);
        }

        // Roofless rotunda: ring wall (r 7..8) in three courses with ragged tops, openings south (main), west and
        // east (side passages), a collapsed north stretch (second exit); paved ring floor; glyph band inside;
        // two architrave spans resting on the inner column ring (columns placed separately, r 5).
        internal static void Sanctum(MeshBuilder b)
        {
            var random = new System.Random(5);
            const int steps = 48;
            for (int i = 0; i < steps; i++)
            {
                float angle = i * 360f / steps;
                float delta(float target) => Mathf.Abs(Mathf.DeltaAngle(angle, target));
                if (delta(270f) < 17f || delta(180f) < 12f || delta(0f) < 12f)
                    continue;
                float height = delta(90f) < 26f ? 0.6f + (float)random.NextDouble() * 1.2f
                    : 3.6f + (float)random.NextDouble() * 2.8f;
                float a = angle * Mathf.Deg2Rad;
                var position = new Vector3(Mathf.Cos(a) * 7.5f, 0f, Mathf.Sin(a) * 7.5f);
                float yaw = -angle + 90f;
                for (float y = 0f; y < height; y += 1.8f)
                {
                    float course = Mathf.Min(1.8f, height - y);
                    b.Box(TRS(position + Vector3.up * (y + course * 0.5f), new Vector3(0, yaw, 0), Vector3.one),
                        new Vector3(1.02f, course - 0.04f, 1f), random.NextDouble() < 0.22 ? "StoneAncientDark" : "StoneAncient");
                }
                if (height > 2.5f && i % 3 == 0)
                    Script(b, TRS(new Vector3(Mathf.Cos(a) * 6.97f, 2.3f, Mathf.Sin(a) * 6.97f), new Vector3(0, yaw, 0), Vector3.one), random, 3);
            }
            b.Lathe(At(0, 0, 0), P(7.05f, 0.08f, 3.05f, 0.08f), 40, "StoneAncientDark", twoSided: true);
            foreach (float mid in new[] { 30f, 150f })
            {
                float a = mid * Mathf.Deg2Rad;
                b.Box(TRS(new Vector3(Mathf.Cos(a) * 4.33f, 7.25f, Mathf.Sin(a) * 4.33f), new Vector3(0, -mid + 90f, 0), Vector3.one),
                    new Vector3(5.6f, 0.8f, 1.0f), "StoneAncient");
            }
            // Fallen architrave block inside, near the broken columns.
            b.Box(At(-1.5f, 0.45f, -4.4f, 0, 25, 8), new Vector3(4.8f, 0.8f, 1.0f), "StoneAncient");
            Moss(b, 3.9f, 7.67f, 2.2f, 1.2f);
            Moss(b, -4.6f, 7.67f, 2.0f, 1.0f);
        }

        // Roofed passage (3 m wide, 3.4 m high, 7 m long along +Z) ending in a 5 x 5 m chamber with a partly
        // fallen roof. The chamber's far wall carries a glyph panel; a hole in the far wall is another exit.
        internal static void SideHall(MeshBuilder b)
        {
            for (int side = -1; side <= 1; side += 2)
                b.Box(At(side * 1.9f, 1.2f, 3.5f), new Vector3(0.8f, 2.4f, 7f), "StoneAncientDark");
            for (float z = 0.5f; z < 7f; z += 1f)
                for (int k = 0; k <= 6; k++)
                {
                    if (z > 5f && k is 2 or 3)
                        continue;
                    float a = Mathf.PI * k / 6f;
                    b.Box(TRS(new Vector3(Mathf.Cos(a) * 1.95f, 2.4f + Mathf.Sin(a) * 1.0f, z), new Vector3(0, 0, k * 30f - 90f), Vector3.one),
                        new Vector3(0.8f, 0.55f, 0.96f), (k * 7 + (int)(z * 3f)) % 5 == 0 ? "StoneAncient" : "StoneAncientDark");
                }
            var marks = new System.Random(41);
            for (float z = 1.5f; z < 6.5f; z += 1.6f)
                for (int side = -1; side <= 1; side += 2)
                    Script(b, At(side * 1.49f, 1.5f, z, 0, 90, 0), marks, 2);
            // Chamber: z 7..12, x -2.5..2.5, walls 3.6 m, far wall with a breach, half a roof.
            for (int side = -1; side <= 1; side += 2)
            {
                b.Box(At(side * 2.9f, 1.8f, 9.5f), new Vector3(0.8f, 3.6f, 5.8f), "StoneAncient");
                b.Box(At(side * 2.3f, 1.2f, 7f), new Vector3(0.6f, 2.4f, 0.8f), "StoneAncientDark");
            }
            b.Box(At(-1.7f, 1.8f, 12.1f), new Vector3(2.4f, 3.6f, 0.8f), "StoneAncient");
            b.Box(At(2.2f, 1.8f, 12.1f), new Vector3(1.4f, 3.6f, 0.8f), "StoneAncient");
            b.Box(At(0.9f, 3.1f, 12.1f), new Vector3(1.4f, 1.0f, 0.8f), "StoneAncientDark");
            b.Box(At(0, 3.75f, 8.4f), new Vector3(6.6f, 0.4f, 2.9f), "StoneAncientDark");
            b.Box(At(1.2f, 0.4f, 10.6f, 6, 20, 14), new Vector3(2.4f, 0.6f, 1.2f), "StoneAncientDark");
            b.Box(At(-1.7f, 1.9f, 11.68f), new Vector3(1.8f, 2.0f, 0.06f), "StoneAncientDark");
            for (int i = 0; i < 6; i++)
            {
                float x = -2.3f + (i % 3) * 0.6f, y = 1.4f + (i / 3) * 0.8f;
                if (i % 2 == 0)
                    b.Torus(TRS(new Vector3(x, y, 11.64f), new Vector3(90, 0, 0), Vector3.one), 0.18f, 0.035f, 12, 4, "GlyphDim");
                else
                    b.Box(At(x, y, 11.64f, 0, 0, i * 25f), new Vector3(0.34f, 0.07f, 0.03f), "GlyphDim");
            }
            Moss(b, 2.9f, 3.62f, 10f, 0.8f);
            Moss(b, -1.9f, 2.4f, 3f, 0.5f);
        }

        private static void AncientAnnex(MeshBuilder b)
        {
            b.Box(Matrix4x4.Translate(AnnexFloorCenter), AnnexFloorSize, "StoneAncientDark");
            b.Box(At(0, 1.54f, 5.52f), new Vector3(5.3f, 3.08f, 0.50f), "StoneAncient");
            for (int side = -1; side <= 1; side += 2)
            {
                b.Box(At(side * 2.41f, 1.54f, 2.84f), new Vector3(0.46f, 3.08f, 5.78f), "StoneAncient");
                for (int row = 0; row < 4; row++)
                    b.Box(At(side * 1.66f, 0.385f + row * 0.77f, 0.08f),
                        new Vector3(1.54f, 0.77f, 0.60f), row % 2 == 0 ? "StoneAncientDark" : "StoneAncient");
                b.Box(At(side * 0.99f, 1.10f, -0.31f), new Vector3(0.18f, 2.2f, 0.18f), "StoneAncientDark");
                b.Box(At(side * 1.27f, 0.41f, 4.10f), new Vector3(0.73f, 0.82f, 0.68f), "StoneAncientDark");
                b.Box(Matrix4x4.Translate(AnnexShelfCenter(side)), AnnexShelfSize, "StoneAncient");
            }
            b.Box(At(0, 2.58f, -0.04f), new Vector3(2.74f, 0.72f, 0.77f), "StoneAncient");
            b.Box(At(0, 2.59f, -0.433f), new Vector3(2.10f, 0.30f, 0.025f), "StoneAncientDark");
            b.Box(At(0, 3.05f, 2.85f), new Vector3(5.51f, 0.43f, 6.03f), "StoneAncientDark");
            for (int i = 0; i < 5; i++)
                b.Box(At(0, 3.28f, 0.5f + i * 1.16f), new Vector3(5.28f, 0.17f, 0.72f), "StoneAncient");
            var marks = new System.Random(63);
            Script(b, At(0, 2.58f, -0.46f, 0f, 180f, 0f), marks, 8);
            b.Box(At(0, 1.72f, 5.24f), new Vector3(2.84f, 1.42f, 0.06f), "StoneAncientDark");
            b.Torus(At(0, 1.79f, 5.18f, 90f, 0f, 0f), 0.49f, 0.044f, 20, 5, "GlyphDim");
            b.Sphere(At(0, 1.79f, 5.16f), new Vector3(0.12f, 0.12f, 0.045f), 10, 6, "GlyphDim");
            foreach (float x in new[] { -0.98f, 0.98f })
                for (int row = 0; row < 3; row++)
                    Script(b, At(x, 1.38f + row * 0.35f, 5.18f, 0f, 180f, 0f), marks, 3);
        }

        private static void AnnexSandPlug(MeshBuilder b)
        {
            b.Extrude(At(0, 0, -0.2f), P(-0.91f, 0f, 0.91f, 0f, 0.91f, 2.14f, 0.40f, 2.12f,
                -0.13f, 2.17f, -0.47f, 2.11f, -0.91f, 2.14f), 0.25f, "Sand");
            b.Box(At(-0.44f, 0.64f, -0.36f, 9f, 0f, 8f), new Vector3(0.62f, 0.42f, 0.17f), "Sand");
            b.Box(At(0.36f, 0.43f, -0.35f, -6f, 0f, -11f), new Vector3(0.84f, 0.33f, 0.19f), "Sand");
        }

        // A short line of carved marks in the frame's XY plane (strokes, half rings, dots), centred on the origin.
        private static void Script(MeshBuilder b, Matrix4x4 frame, System.Random random, int count)
        {
            for (int k = 0; k < count; k++)
            {
                var offset = new Vector3((k - (count - 1) * 0.5f) * 0.24f, (float)random.NextDouble() * 0.1f - 0.05f, 0f);
                Matrix4x4 m = frame * Matrix4x4.Translate(offset);
                switch (random.Next(3))
                {
                    case 0: b.Box(m * Matrix4x4.Rotate(Quaternion.Euler(0, 0, random.Next(4) * 45f)), new Vector3(0.22f, 0.045f, 0.03f), "GlyphDim"); break;
                    case 1: b.Torus(m * Matrix4x4.Rotate(Quaternion.Euler(90, 0, 0) * Quaternion.Euler(0, random.Next(4) * 90f, 0)), 0.09f, 0.022f, 10, 4, "GlyphDim", 180f); break;
                    default: b.Sphere(m, new Vector3(0.04f, 0.04f, 0.025f), 6, 3, "GlyphDim"); break;
                }
            }
        }

        // Half-buried masonry: blocks, a column drum and a broken capital (decor, no collider).
        internal static void Rubble(MeshBuilder b)
        {
            var random = new System.Random(13);
            for (int i = 0; i < 9; i++)
            {
                float x = (float)random.NextDouble() * 6f - 3f, z = (float)random.NextDouble() * 6f - 3f;
                Vector3 size = new(0.7f + (float)random.NextDouble() * 0.9f, 0.4f + (float)random.NextDouble() * 0.5f, 0.6f + (float)random.NextDouble() * 0.6f);
                b.Box(At(x, size.y * 0.3f, z, (float)random.NextDouble() * 25f, (float)random.NextDouble() * 90f, (float)random.NextDouble() * 20f),
                    size, i % 3 == 0 ? "StoneAncientDark" : "StoneAncient");
            }
            b.Lathe(Axes(new Vector3(1.2f, 0.4f, -1.5f), Vector3.up, Vector3.right, Vector3.forward), P(0.45f, 0f, 0.45f, 1.1f), 20, "StoneAncient");
            b.Box(At(-1.4f, 0.25f, 1.6f, 12, 30, 0), new Vector3(1.3f, 0.35f, 1.3f), "StoneAncientDark");
            Moss(b, 0.4f, 0.55f, 0.3f, 0.6f);
        }

        // Small cluster of glowing tube anemones: the bioluminescent accent (sparingly placed).
        internal static void Glowcaps(MeshBuilder b)
        {
            var random = new System.Random(17);
            for (int i = 0; i < 7; i++)
            {
                float x = (float)random.NextDouble() * 0.8f - 0.4f, z = (float)random.NextDouble() * 0.8f - 0.4f;
                float h = 0.15f + (float)random.NextDouble() * 0.25f;
                b.Cylinder(At(x, 0, z), 0.04f, 0.03f, h, 6, "Seaweed");
                b.Sphere(At(x, h, z), new Vector3(0.06f, 0.05f, 0.06f), 6, 3, "Biolume");
            }
        }

        // ------------------------------------------------------------------------------------------ V01 models

        private static readonly Func<float, float, float> Flutes = (angle, height) => 1f + 0.06f * Mathf.Cos(angle * 16f);

        internal static void Column(MeshBuilder b)
        {
            b.Box(At(0, 0.15f, 0), new Vector3(1.3f, 0.3f, 1.3f), "StoneAncient");
            b.Lathe(At(0, 0, 0), P(0.5f, 0.3f, 0.5f, 0.45f, 0.42f, 0.5f), 20, "StoneAncient");
            b.Lathe(At(0, 0, 0), P(0.42f, 0.5f, 0.36f, 3.6f), 32, "StoneAncient", radiusScale: Flutes);
            b.Lathe(At(0, 0, 0), P(0.36f, 3.6f, 0.48f, 3.8f, 0.48f, 3.85f), 20, "StoneAncient");
            b.Box(At(0, 3.95f, 0), new Vector3(1.2f, 0.2f, 1.2f), "StoneAncientDark");
            Moss(b, 0.3f, 4.07f, 0.2f, 0.35f);
            Moss(b, -0.4f, 0.31f, 0.4f, 0.3f);
        }

        internal static void BrokenColumn(MeshBuilder b)
        {
            b.Box(At(0, 0.15f, 0), new Vector3(1.3f, 0.3f, 1.3f), "StoneAncientDark");
            b.Lathe(At(0, 0, 0), P(0.42f, 0.3f, 0.4f, 1.5f), 32, "StoneAncient", radiusScale: Flutes);
            b.Lathe(At(0, 0, 0), P(0.4f, 1.5f, 0.25f, 1.75f, 0.1f, 1.62f, 0f, 1.7f), 10, "StoneAncientDark",
                radiusScale: (angle, h) => 1f + 0.35f * Mathf.Sin(angle * 3f));
            Moss(b, 0.1f, 1.7f, 0, 0.25f);
        }

        internal static void ColumnDrum(MeshBuilder b)
        {
            b.Lathe(Axes(new Vector3(-0.6f, 0.38f, 0), Vector3.up, Vector3.right, Vector3.forward), P(0.38f, 0f, 0.38f, 1.2f), 28, "StoneAncient", radiusScale: Flutes);
            b.Disc(Axes(new Vector3(-0.6f, 0.38f, 0), Vector3.up, Vector3.right, Vector3.forward), 0.38f, 0f, 14, "StoneAncientDark", true);
            b.Disc(Axes(new Vector3(-0.6f, 0.38f, 0), Vector3.up, Vector3.right, Vector3.forward), 0.38f, 1.2f, 14, "StoneAncientDark", false);
            Moss(b, 0.1f, 0.72f, 0.1f, 0.3f);
        }

        internal static void RuinWall(MeshBuilder b)
        {
            // Stacked blocks with a collapsed top edge; deterministic jitter keeps rebuilds identical.
            var random = new System.Random(7);
            int[] counts = { 5, 5, 4, 3, 2 };
            for (int row = 0; row < counts.Length; row++)
                for (int i = 0; i < counts[row]; i++)
                {
                    float x = -2f + i * 0.95f + (row % 2) * 0.45f;
                    float jitter = (float)random.NextDouble() * 0.06f;
                    b.Box(At(x, 0.22f + row * 0.44f, (float)random.NextDouble() * 0.08f - 0.04f, 0, jitter * 40f, 0),
                        new Vector3(0.9f - jitter, 0.42f, 0.55f), row % 2 == 0 ? "StoneAncient" : "StoneAncientDark");
                }
            b.Box(At(2.2f, 0.2f, 0.8f, 10, 30, 8), new Vector3(0.9f, 0.4f, 0.55f), "StoneAncientDark");
            b.Box(At(1.6f, 0.15f, 1.3f, -6, 70, 4), new Vector3(0.8f, 0.3f, 0.5f), "StoneAncient");
            for (int i = 0; i < 3; i++)
                b.Box(At(-1.4f + i * 1.1f, 0.9f, 0.285f), new Vector3(0.22f, 0.22f, 0.01f), "GlyphDim");
            Moss(b, -1.2f, 2.0f, 0f, 0.4f);
        }

        internal static void GlyphSlab(MeshBuilder b)
        {
            b.Box(At(0, 0.12f, 0), new Vector3(1.4f, 0.24f, 0.7f), "StoneAncientDark");
            b.Box(At(0, 1.1f, 0), new Vector3(1.1f, 1.8f, 0.3f), "StoneAncient");
            float[][] glyphs = { new[] { -0.3f, 1.6f, 0f }, new[] { 0.25f, 1.6f, 45f }, new[] { 0f, 1.25f, 90f },
                new[] { -0.3f, 0.9f, 20f }, new[] { 0.3f, 0.9f, -20f }, new[] { 0f, 0.55f, 0f } };
            foreach (float[] g in glyphs)
                b.Box(At(g[0], g[1], 0.155f, 0, 0, g[2]), new Vector3(0.22f, 0.05f, 0.01f), "GlyphDim");
            b.Torus(TRS(new Vector3(0, 1.25f, 0.155f), new Vector3(90, 0, 0), Vector3.one), 0.14f, 0.015f, 16, 4, "GlyphDim");
            Moss(b, 0.35f, 2.0f, 0f, 0.25f);
        }

        internal static void Dais(MeshBuilder b)
        {
            // Stepped ring around the ruin centre; the middle stays at ground level for the buried tablet.
            b.Lathe(At(0, 0, 0), P(3.0f, 0f, 3.0f, 0.22f, 3.0f, 0.22f, 2.4f, 0.22f, 2.4f, 0.22f, 2.4f, 0.42f, 2.4f, 0.42f,
                1.6f, 0.42f, 1.6f, 0.42f, 1.6f, 0.05f), 32, "StoneAncient");
            for (int i = 0; i < 8; i++)
            {
                float a = i * 45f * Mathf.Deg2Rad;
                b.Box(TRS(new Vector3(Mathf.Cos(a) * 2.0f, 0.425f, Mathf.Sin(a) * 2.0f), new Vector3(0, -i * 45f, 0), Vector3.one),
                    new Vector3(0.25f, 0.01f, 0.06f), "GlyphDim");
            }
        }
    }
}
