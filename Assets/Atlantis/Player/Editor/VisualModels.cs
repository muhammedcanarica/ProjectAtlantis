using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using static Atlantis.Player.Editor.MeshBuilder;

namespace Atlantis.Player.Editor
{
    // Recipes for every V01 model. Units are metres, pivots sit at the bottom centre and models face +Z.
    // Regenerating is deterministic, so rebuilding the scene never brings back the old placeholders.
    public static class VisualModels
    {
        [MenuItem("Atlantis/Build Visual Models")]
        public static void BuildAll()
        {
            var recipes = new (string name, Action<MeshBuilder> build)[]
            {
                // Loot
                ("Loot_GoldCoin", GoldCoin), ("Loot_ScrapMetal", ScrapMetal), ("Loot_TreasureChest", TreasureChest),
                ("Loot_HeavyMetal", HeavyMetal), ("Loot_AncientStatue", AncientStatue), ("Loot_ShipPart", ShipPart),
                ("Loot_SmallChest", SmallChest), ("Loot_AncientCeramic", AncientCeramic), ("Loot_AncientRing", AncientRing),
                ("Loot_BronzeCannon", BronzeCannon),
                // Story items
                ("Story_CaptainsLog", CaptainsLog), ("Story_ResearchRecord", ResearchRecord), ("Story_AncientTablet", AncientTablet),
                // Boat and stations
                ("Boat_Salvage", SalvageBoat), ("Station_Sales", SalesTerminal), ("Station_Shop", ShopRack),
                ("Station_Oxygen", OxygenStation), ("Station_BalloonRack", BalloonRack), ("Station_Platform", Platform),
                ("Station_Workbench", Workbench), ("Station_Bank", BankChest), ("Station_DeliveryCradle", DeliveryCradle),
                // Wrecks and ruins
                ("Wreck_Merchant", MerchantWreck), ("Wreck_Research", ResearchWreck), ("Wreck_BrokenMast", BrokenMast),
                ("Ruin_Column", Column), ("Ruin_ColumnBroken", BrokenColumn), ("Ruin_ColumnDrum", ColumnDrum),
                ("Ruin_Wall", RuinWall), ("Ruin_GlyphSlab", GlyphSlab), ("Ruin_Dais", Dais),
                // Seabed
                ("Decor_CoralBranch", CoralBranch), ("Decor_CoralBrain", CoralBrain), ("Decor_CoralFan", CoralFan),
                ("Decor_Seaweed", Seaweed), ("Decor_Shell", Shell), ("Decor_Plank", Plank), ("Decor_Barrel", Barrel),
                // Diver gear (first-person view models and the lift balloon)
                ("Gear_Sonar", SonarDevice), ("Gear_Detector", MetalDetector), ("Gear_Shovel", Shovel),
                ("Gear_SandPump", SandPump), ("Gear_FoldedBalloon", FoldedBalloon), ("Gear_LiftBalloon", LiftBalloon),
                ("Gear_OxygenTank", OxygenTank), ("Gear_Fins", Fins), ("Gear_CarryHarness", CarryHarness),
                // Older harvest nodes and dig sites
                ("Node_ScrapPile", ScrapPile), ("Node_FiberKelp", FiberKelp), ("Node_Crystal", CrystalCluster),
                ("Dig_SandMound", SandMound),
            };
            foreach ((string name, Action<MeshBuilder> build) in recipes)
            {
                var builder = new MeshBuilder();
                build(builder);
                ModelKit.Save(name, builder);
            }

            // The lift bag carries its own inflate/rope/bubble visual.
            string balloonPath = $"{ModelKit.ModelFolder}/Gear_LiftBalloon.prefab";
            GameObject balloon = PrefabUtility.LoadPrefabContents(balloonPath);
            balloon.AddComponent<Atlantis.Presentation.LiftBalloonVisual>().Configure(ModelKit.Material("Rope"),
                ModelKit.FxMaterial("Bubble", new Color(0.85f, 0.95f, 1f, 0.7f)));
            PrefabUtility.SaveAsPrefabAsset(balloon, balloonPath);
            PrefabUtility.UnloadPrefabContents(balloon);
            AssetDatabase.SaveAssets();
        }

        private static Vector2[] P(params float[] xy)
        {
            var points = new Vector2[xy.Length / 2];
            for (int i = 0; i < points.Length; i++)
                points[i] = new Vector2(xy[i * 2], xy[i * 2 + 1]);
            return points;
        }

        // Maps lathe/extrude local axes onto chosen world axes.
        private static Matrix4x4 Axes(Vector3 position, Vector3 x, Vector3 y, Vector3 z)
        {
            // A mirrored basis would flip triangle winding (inside-out faces); flipping z keeps it a rotation.
            // Lathes are symmetric around y and extrusions are centred on z, so the shape is unchanged.
            if (Vector3.Dot(x, Vector3.Cross(y, z)) < 0f)
                z = -z;
            var m = new Matrix4x4();
            m.SetColumn(0, x);
            m.SetColumn(1, y);
            m.SetColumn(2, z);
            m.SetColumn(3, new Vector4(position.x, position.y, position.z, 1f));
            return m;
        }

        private static Vector2[] Arc(float radius, float from, float to, int steps)
        {
            var points = new Vector2[steps + 1];
            for (int i = 0; i <= steps; i++)
            {
                float a = Mathf.Lerp(from, to, (float)i / steps) * Mathf.Deg2Rad;
                points[i] = new Vector2(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius);
            }
            return points;
        }

        private static void Moss(MeshBuilder b, float x, float y, float z, float size) =>
            b.Sphere(At(x, y, z), new Vector3(size, size * 0.18f, size * 0.7f), 8, 4, "Moss");

        // ---------------------------------------------------------------------------------------------- Loot

        private static void GoldCoin(MeshBuilder b)
        {
            // Oversized (24 cm) so a single coin is findable on the sand; raised rim and a stamped boss.
            b.Lathe(At(0, 0, 0), P(0, 0, 0.12f, 0, 0.12f, 0, 0.12f, 0.03f, 0.12f, 0.03f, 0.1f, 0.03f, 0.095f, 0.02f,
                0.05f, 0.02f, 0.045f, 0.034f, 0f, 0.036f), 24, "Gold");
            b.Box(At(0, 0.036f, 0, 0, 45, 0), new Vector3(0.05f, 0.008f, 0.05f), "Gold");
        }

        private static void ScrapMetal(MeshBuilder b)
        {
            b.Box(At(0, 0.025f, 0, 0, 12, 0), new Vector3(0.75f, 0.04f, 0.42f), "Rust");
            b.Box(At(0.08f, 0.12f, 0.04f, 0, -25, 22), new Vector3(0.48f, 0.03f, 0.3f), "RustDark");
            b.Box(At(-0.2f, 0.1f, -0.12f, 70, 10, 0), new Vector3(0.3f, 0.025f, 0.18f), "Iron");
            b.Cylinder(TRS(new Vector3(-0.28f, 0.07f, 0.12f), new Vector3(0, 30, 90), Vector3.one), 0.055f, 0.055f, 0.5f, 10, "Iron");
            for (int i = 0; i < 4; i++)
                b.Cylinder(At(-0.25f + i * 0.17f, 0.045f, 0.12f), 0.018f, 0.018f, 0.03f, 6, "RustDark");
        }

        private static void TreasureChest(MeshBuilder b)
        {
            b.Box(At(0, 0.02f, 0), new Vector3(0.94f, 0.04f, 0.6f), "WoodDark");
            b.Box(At(0, 0.23f, 0), new Vector3(0.9f, 0.42f, 0.56f), "Wood");
            foreach (float x in new[] { -0.3f, 0.3f })
                b.Box(At(x, 0.23f, 0), new Vector3(0.06f, 0.44f, 0.58f), "Iron");
            Matrix4x4 lid = Axes(new Vector3(0, 0.44f, 0), Vector3.forward, Vector3.up, Vector3.right);
            b.Extrude(lid, Arc(0.28f, 0, 180, 10), 0.9f, "Wood");
            foreach (float x in new[] { -0.3f, 0.3f })
                b.Extrude(Axes(new Vector3(x, 0.44f, 0), Vector3.forward, Vector3.up, Vector3.right), Arc(0.295f, 0, 180, 10), 0.06f, "Iron");
            b.Box(At(0, 0.44f, 0.29f), new Vector3(0.13f, 0.15f, 0.03f), "Gold");
            b.Box(At(0, 0.42f, 0.307f), new Vector3(0.025f, 0.06f, 0.01f), "Paint");
            Moss(b, 0.25f, 0.71f, 0.02f, 0.14f);
        }

        private static void HeavyMetal(MeshBuilder b)
        {
            b.Box(At(0, 0.04f, 0), new Vector3(1.8f, 0.08f, 0.62f), "Rust");
            b.Box(At(0, 0.36f, 0), new Vector3(1.75f, 0.58f, 0.09f), "RustDark");
            b.Box(At(-0.05f, 0.68f, 0), new Vector3(1.7f, 0.08f, 0.6f), "Rust");
            b.Box(At(-0.9f, 0.36f, 0), new Vector3(0.07f, 0.74f, 0.68f), "Iron");
            b.Box(At(0.88f, 0.42f, 0, 0, 0, 28), new Vector3(0.08f, 0.62f, 0.64f), "RustDark");
            for (int i = 0; i < 8; i++)
            {
                b.Cylinder(At(-0.75f + i * 0.2f, 0.72f, 0.2f), 0.025f, 0.025f, 0.03f, 6, "Iron");
                b.Cylinder(At(-0.75f + i * 0.2f, 0.72f, -0.2f), 0.025f, 0.025f, 0.03f, 6, "Iron");
            }
        }

        private static void AncientStatue(MeshBuilder b)
        {
            b.Box(At(0, 0.15f, 0), new Vector3(1.05f, 0.3f, 1.05f), "StoneDark");
            b.Box(At(0, 0.38f, 0), new Vector3(0.82f, 0.16f, 0.82f), "Stone");
            b.Lathe(At(0, 0, 0), P(0.36f, 0.46f, 0.31f, 0.9f, 0.25f, 1.25f, 0.3f, 1.42f, 0.2f, 1.55f, 0.08f, 1.58f), 16, "Marble");
            b.Cylinder(At(0, 1.56f, 0), 0.07f, 0.07f, 0.06f, 8, "Marble");
            b.Sphere(At(0, 1.74f, 0), new Vector3(0.14f, 0.17f, 0.15f), 12, 8, "Marble");
            b.Box(At(0, 1.73f, 0.14f), new Vector3(0.03f, 0.06f, 0.05f), "Marble");
            b.Torus(At(0, 1.83f, 0), 0.13f, 0.03f, 14, 6, "Bronze");
            b.Cylinder(TRS(new Vector3(0.29f, 1.45f, 0), new Vector3(0, 0, 165), Vector3.one), 0.065f, 0.055f, 0.55f, 8, "Marble");
            b.Cylinder(TRS(new Vector3(-0.29f, 1.45f, 0), new Vector3(0, 0, -145), Vector3.one), 0.065f, 0.055f, 0.42f, 8, "Marble");
            b.Cylinder(At(-0.56f, 0.46f, 0.05f), 0.03f, 0.03f, 1.6f, 6, "Verdigris");
            b.Sphere(At(-0.56f, 2.08f, 0.05f), new Vector3(0.06f, 0.09f, 0.06f), 8, 4, "Verdigris");
            Moss(b, 0.32f, 0.31f, 0.4f, 0.22f);
            Moss(b, -0.1f, 0.47f, -0.3f, 0.18f);
        }

        private static void ShipPart(MeshBuilder b)
        {
            // Bronze propeller on a broken shaft: unmistakably "a big piece of a ship".
            Matrix4x4 alongX = Axes(new Vector3(-0.9f, 0.55f, 0), Vector3.up, Vector3.right, Vector3.forward);
            b.Lathe(alongX, P(0.1f, 0, 0.1f, 1.55f), 12, "Iron");
            b.Box(At(-0.4f, 0.27f, 0), new Vector3(0.32f, 0.5f, 0.4f), "RustDark");
            b.Lathe(Axes(new Vector3(-0.95f, 0.55f, 0), Vector3.up, Vector3.right, Vector3.forward), P(0.21f, 0, 0.21f, 0.09f), 14, "Iron");
            Matrix4x4 hub = Axes(new Vector3(0.62f, 0.55f, 0), Vector3.up, Vector3.right, Vector3.forward);
            b.Lathe(hub, P(0f, 0f, 0.17f, 0f, 0.19f, 0.15f, 0.15f, 0.32f, 0f, 0.4f), 14, "Bronze");
            for (int i = 0; i < 3; i++)
            {
                float angle = i * 120f;
                Quaternion spin = Quaternion.Euler(angle, 0, 0);
                Vector3 offset = spin * new Vector3(0, 0.33f, 0);
                b.Sphere(Matrix4x4.TRS(new Vector3(0.78f, 0.55f, 0) + offset, spin * Quaternion.Euler(0, 28, 0), Vector3.one),
                    new Vector3(0.045f, 0.3f, 0.2f), 10, 6, i == 0 ? "Bronze" : "Verdigris");
            }
        }

        private static void SmallChest(MeshBuilder b)
        {
            b.Box(At(0, 0.16f, 0), new Vector3(0.6f, 0.32f, 0.42f), "WoodDark");
            b.Box(At(0, 0.35f, 0), new Vector3(0.63f, 0.07f, 0.45f), "Wood");
            foreach (float x in new[] { -0.29f, 0.29f })
                foreach (float z in new[] { -0.2f, 0.2f })
                    b.Box(At(x, 0.18f, z), new Vector3(0.06f, 0.38f, 0.06f), "Iron");
            foreach (float x in new[] { -0.33f, 0.33f })
                b.Torus(TRS(new Vector3(x, 0.2f, 0), new Vector3(0, 0, 90), Vector3.one), 0.07f, 0.015f, 10, 5, "Rope", 180f);
            b.Torus(TRS(new Vector3(0, 0.25f, 0.24f), new Vector3(90, 0, 0), Vector3.one), 0.04f, 0.01f, 10, 5, "Iron");
            b.Box(At(0, 0.2f, 0.24f), new Vector3(0.08f, 0.07f, 0.03f), "Gold");
        }

        private static void AncientCeramic(MeshBuilder b)
        {
            b.Lathe(At(0, 0, 0), P(0.0f, 0f, 0.07f, 0f, 0.09f, 0.03f, 0.19f, 0.2f, 0.22f, 0.36f, 0.18f, 0.53f, 0.075f, 0.62f,
                0.065f, 0.7f, 0.09f, 0.72f, 0.09f, 0.76f, 0.06f, 0.76f, 0.055f, 0.66f), 16, "Terracotta", twoSided: true);
            b.Lathe(At(0, 0, 0), P(0.214f, 0.3f, 0.222f, 0.36f, 0.214f, 0.42f), 16, "Paint");
            foreach (float x in new[] { -0.1f, 0.1f })
                b.Torus(TRS(new Vector3(x * 1.05f, 0.6f, 0), new Vector3(90, 0, x > 0 ? -90 : 90), Vector3.one), 0.07f, 0.018f, 10, 5, "Terracotta", 180f);
            Moss(b, 0.12f, 0.33f, 0.12f, 0.08f);
        }

        private static void AncientRing(MeshBuilder b)
        {
            // Oversized (16 cm) and standing in the sand so it reads as a ring from swimming height.
            b.Torus(TRS(new Vector3(0, 0.085f, 0), new Vector3(90, 0, 0), Vector3.one), 0.07f, 0.014f, 20, 8, "Gold");
            b.Box(At(0, 0.158f, 0), new Vector3(0.04f, 0.02f, 0.03f), "Gold");
            b.Sphere(At(0, 0.18f, 0), new Vector3(0.026f, 0.026f, 0.026f), 6, 3, "Gem");
        }

        private static void BronzeCannon(MeshBuilder b)
        {
            Matrix4x4 barrel = Axes(new Vector3(0, 0.68f, -1.3f), Vector3.right, Vector3.forward, Vector3.up);
            b.Lathe(barrel, P(0f, 0f, 0.2f, 0f, 0.26f, 0.08f, 0.3f, 0.18f, 0.3f, 0.32f, 0.27f, 0.36f, 0.25f, 1.5f, 0.27f, 1.52f,
                0.27f, 1.6f, 0.23f, 1.62f, 0.2f, 2.5f, 0.24f, 2.55f, 0.24f, 2.68f, 0.11f, 2.68f, 0.11f, 2.2f, 0f, 2.2f), 18, "Bronze");
            b.Lathe(barrel, P(0.255f, 0.9f, 0.262f, 1.1f), 18, "Verdigris");
            b.Sphere(At(0, 0.68f, -1.38f), new Vector3(0.09f, 0.09f, 0.09f), 8, 4, "Bronze");
            b.Lathe(Axes(new Vector3(-0.42f, 0.68f, -0.4f), Vector3.up, Vector3.right, Vector3.forward), P(0.07f, 0, 0.07f, 0.84f), 8, "Bronze");
            foreach (float x in new[] { -0.33f, 0.33f })
                b.Box(At(x, 0.38f, -0.5f), new Vector3(0.1f, 0.5f, 1.5f), "WoodWreck");
            b.Box(At(0, 0.16f, -0.5f), new Vector3(0.6f, 0.12f, 1.5f), "WoodWreck");
            foreach (float z in new[] { -1.05f, 0.05f })
                foreach (float x in new[] { -0.45f, 0.45f })
                    b.Lathe(Axes(new Vector3(x - 0.05f, 0.22f, z), Vector3.up, Vector3.right, Vector3.forward), P(0.22f, 0, 0.22f, 0.1f), 12, "WoodDark");
            Moss(b, 0.25f, 0.62f, -0.6f, 0.16f);
        }

        // ---------------------------------------------------------------------------------------- Story items

        private static void CaptainsLog(MeshBuilder b)
        {
            b.Box(At(0, 0.012f, 0), new Vector3(0.34f, 0.024f, 0.26f), "Leather");
            b.Box(At(0.01f, 0.05f, 0), new Vector3(0.31f, 0.055f, 0.24f), "Paper");
            b.Box(At(0, 0.088f, 0, 0, 0, -2), new Vector3(0.34f, 0.022f, 0.26f), "Leather");
            b.Box(At(-0.17f, 0.05f, 0), new Vector3(0.035f, 0.1f, 0.27f), "Leather");
            b.Box(At(0.12f, 0.05f, 0), new Vector3(0.03f, 0.105f, 0.04f), "Bronze");
        }

        private static void ResearchRecord(MeshBuilder b)
        {
            b.Box(At(0, 0.07f, 0), new Vector3(0.5f, 0.14f, 0.36f), "CaseYellow");
            b.Box(At(0, 0.1f, 0), new Vector3(0.51f, 0.012f, 0.37f), "Rubber");
            b.Torus(TRS(new Vector3(0, 0.14f, 0), new Vector3(90, 0, 0), Vector3.one), 0.07f, 0.014f, 10, 5, "Rubber", 180f);
            foreach (float x in new[] { -0.17f, 0.17f })
                b.Box(At(x, 0.1f, 0.185f), new Vector3(0.05f, 0.05f, 0.02f), "Steel");
            b.Box(At(0, 0.141f, -0.05f), new Vector3(0.22f, 0.004f, 0.12f), "Paper");
        }

        private static void AncientTablet(MeshBuilder b)
        {
            var outline = new List<Vector2> { new(-0.25f, -0.32f), new(0.25f, -0.32f) };
            outline.AddRange(Arc(0.25f, 0, 180, 8));
            for (int i = 2; i < outline.Count; i++)
                outline[i] += new Vector2(0, 0.12f);
            b.Extrude(Axes(new Vector3(0, 0.045f, 0), Vector3.right, Vector3.forward, Vector3.up), outline, 0.09f, "StoneDark");
            float[][] glyphs = { new[] { -0.12f, 0.2f }, new[] { 0.08f, 0.2f }, new[] { -0.15f, 0f }, new[] { 0.02f, 0.02f },
                new[] { 0.16f, -0.02f }, new[] { -0.06f, -0.2f }, new[] { 0.12f, -0.2f } };
            foreach (float[] g in glyphs)
                b.Box(At(g[0], 0.092f, g[1], 0, g[0] * 300f, 0), new Vector3(0.09f, 0.006f, 0.02f), "Glyph");
            b.Torus(At(0, 0.092f, 0.27f), 0.05f, 0.008f, 12, 4, "Glyph");
        }

        // ------------------------------------------------------------------------------------ Boat & stations

        private static void SalvageBoat(MeshBuilder b)
        {
            // Pivot at the waterline. 9.5 m work boat: red below, white above, deck, wheelhouse, crane, rails.
            float[] heights = { -0.9f, -0.5f, 0f, 0.9f };
            var sections = new List<(float, float[])>
            {
                (-4.5f, new[] { 0.9f, 1.25f, 1.5f, 1.55f }), (-3f, new[] { 1.15f, 1.45f, 1.6f, 1.65f }),
                (0f, new[] { 1.2f, 1.5f, 1.62f, 1.68f }), (2.5f, new[] { 0.9f, 1.3f, 1.5f, 1.56f }),
                (3.8f, new[] { 0.4f, 0.8f, 1.1f, 1.22f }), (4.8f, new[] { 0.03f, 0.12f, 0.35f, 0.55f })
            };
            b.Hull(At(0, 0, 0), sections, heights, "HullRed", "HullWhite", 0f, false);
            b.Box(At(0, -0.9f, 0), new Vector3(1.9f, 0.08f, 8.6f), "HullRed");
            b.Box(At(0, -1.0f, 0.2f), new Vector3(0.12f, 0.25f, 9f), "Iron");
            b.Extrude(Axes(new Vector3(0, 0, -4.5f), Vector3.right, Vector3.up, Vector3.forward),
                new[] { new Vector2(-0.9f, -0.9f), new Vector2(0.9f, -0.9f), new Vector2(1.5f, 0f), new Vector2(1.55f, 0.9f), new Vector2(-1.55f, 0.9f), new Vector2(-1.5f, 0f) },
                0.1f, "HullWhite");
            b.Box(At(0, 0.85f, -0.6f), new Vector3(3.05f, 0.08f, 7.6f), "Deck");
            b.Box(At(0, 0.85f, 3.6f), new Vector3(2.0f, 0.08f, 1.4f), "Deck");
            // Wheelhouse
            b.Box(At(0, 1.55f, -1.3f), new Vector3(1.9f, 1.3f, 1.8f), "HullWhite");
            b.Box(At(0, 1.85f, -1.3f), new Vector3(1.94f, 0.42f, 1.84f), "Glass");
            b.Box(At(0, 2.25f, -1.3f), new Vector3(2.1f, 0.1f, 2.0f), "HullBlue");
            b.Cylinder(At(0.5f, 2.3f, -1.6f), 0.04f, 0.03f, 1.6f, 6, "Steel");
            b.Sphere(At(0.5f, 3.95f, -1.6f), new Vector3(0.1f, 0.1f, 0.1f), 8, 4, "Beacon");
            b.Lathe(At(-0.4f, 2.3f, -1.1f), P(0f, 0f, 0.05f, 0f, 0.05f, 0.25f, 0.3f, 0.3f, 0.3f, 0.32f, 0f, 0.36f), 10, "Steel");
            b.Torus(TRS(new Vector3(0, 1.4f, -0.38f), new Vector3(90, 0, 0), Vector3.one), 0.28f, 0.06f, 16, 6, "HullRed");
            // Rails and posts along both sides.
            for (int side = -1; side <= 1; side += 2)
            {
                for (float z = -4.2f; z <= 3.2f; z += 0.9f)
                    b.Cylinder(At(side * 1.52f, 0.89f, z), 0.025f, 0.025f, 0.55f, 6, "Steel");
                b.Lathe(Axes(new Vector3(side * 1.52f, 1.43f, -4.3f), Vector3.right, Vector3.forward, Vector3.up), P(0.03f, 0, 0.03f, 7.6f), 6, "Steel");
                b.Lathe(Axes(new Vector3(side * 1.52f, 1.15f, -4.3f), Vector3.right, Vector3.forward, Vector3.up), P(0.02f, 0, 0.02f, 7.6f), 6, "Steel");
            }
            // Diving ladder down the starboard side to the operation platform.
            foreach (float z in new[] { 0.9f, 1.4f })
                b.Cylinder(At(1.75f, -2.4f, z), 0.03f, 0.03f, 3.4f, 6, "Steel");
            for (float y = -2.2f; y < 0.9f; y += 0.35f)
                b.Lathe(Axes(new Vector3(1.75f, y, 0.9f), Vector3.right, Vector3.forward, Vector3.up), P(0.02f, 0, 0.02f, 0.5f), 6, "Steel");
            // Stern salvage crane with cable and hook.
            b.Cylinder(At(-0.9f, 0.9f, -3.7f), 0.22f, 0.18f, 0.9f, 10, "ShopOrange");
            // Boom from the post top (y 1.8, z -3.7) out over the stern to the tip (y 3.3, z -5.6).
            b.Box(TRS(new Vector3(-0.9f, 2.55f, -4.65f), new Vector3(38.3f, 0, 0), Vector3.one), new Vector3(0.18f, 0.2f, 2.6f), "ShopOrange");
            b.Cylinder(At(-0.9f, 1.25f, -5.65f), 0.012f, 0.012f, 2.1f, 4, "Rope");
            b.Torus(TRS(new Vector3(-0.9f, 1.1f, -5.65f), new Vector3(90, 0, 0), Vector3.one), 0.09f, 0.025f, 10, 5, "Iron", 270f);
            b.Sphere(At(-0.9f, 3.3f, -5.6f), new Vector3(0.08f, 0.08f, 0.08f), 8, 4, "Beacon");
            // Cargo crates, rope coil and buoys on the fore deck.
            b.Box(At(-0.5f, 1.2f, 1.6f), new Vector3(0.9f, 0.62f, 0.8f), "Wood");
            b.Box(At(-0.5f, 1.2f, 1.6f), new Vector3(0.92f, 0.08f, 0.82f), "Rope");
            b.Box(At(0.55f, 1.12f, 1.9f, 0, 15, 0), new Vector3(0.6f, 0.46f, 0.6f), "WoodDark");
            b.Torus(At(0.6f, 0.95f, 0.6f), 0.22f, 0.06f, 14, 6, "Rope");
            b.Sphere(At(-1.1f, 1.05f, 0.5f), new Vector3(0.2f, 0.2f, 0.2f), 10, 6, "Balloon");
        }

        private static void SalesTerminal(MeshBuilder b)
        {
            b.Box(At(0, 0.05f, 0), new Vector3(0.6f, 0.1f, 0.5f), "Steel");
            b.Box(At(0, 0.5f, -0.05f), new Vector3(0.32f, 0.8f, 0.26f), "Iron");
            b.Box(At(0, 0.95f, 0.05f, -30, 0, 0), new Vector3(0.72f, 0.08f, 0.48f), "SaleGreen");
            b.Box(At(0, 0.99f, 0.07f, -30, 0, 0), new Vector3(0.6f, 0.02f, 0.36f), "ScreenGreen");
            b.Box(At(0, 0.42f, 0.09f), new Vector3(0.34f, 0.05f, 0.02f), "SaleGreen");
            // Coin emblem on top: this station turns loot into money.
            b.Lathe(TRS(new Vector3(0, 1.32f, -0.05f), new Vector3(90, 0, 0), Vector3.one),
                P(0f, -0.02f, 0.14f, -0.02f, 0.14f, 0.02f, 0f, 0.02f), 18, "Gold");
            b.Cylinder(At(0, 1.12f, -0.05f), 0.02f, 0.02f, 0.1f, 6, "Steel");
        }

        private static void ShopRack(MeshBuilder b)
        {
            foreach (float x in new[] { -0.65f, 0.65f })
                b.Box(At(x, 0.75f, 0), new Vector3(0.08f, 1.5f, 0.3f), "ShopOrange");
            b.Box(At(0, 0.05f, 0), new Vector3(1.4f, 0.1f, 0.4f), "Iron");
            b.Box(At(0, 0.8f, -0.1f), new Vector3(1.24f, 1.1f, 0.04f), "WoodDark");
            b.Box(At(0, 1.48f, 0), new Vector3(1.4f, 0.12f, 0.34f), "ShopOrange");
            // Hanging gear: wrench, fins, small tank, shovel.
            b.Box(At(-0.42f, 0.95f, -0.04f, 0, 0, 20), new Vector3(0.06f, 0.42f, 0.03f), "Steel");
            b.Torus(TRS(new Vector3(-0.35f, 1.15f, -0.04f), new Vector3(90, 0, 0), Vector3.one), 0.06f, 0.02f, 10, 5, "Steel", 280f);
            b.Box(At(-0.1f, 0.75f, -0.04f, 0, 0, -8), new Vector3(0.18f, 0.5f, 0.03f), "Rubber");
            b.Box(At(0.05f, 0.75f, -0.04f, 0, 0, 8), new Vector3(0.18f, 0.5f, 0.03f), "Rubber");
            b.Cylinder(At(0.32f, 0.5f, 0.02f), 0.08f, 0.08f, 0.5f, 10, "TankBlue");
            b.Sphere(At(0.32f, 1.0f, 0.02f), new Vector3(0.08f, 0.08f, 0.08f), 10, 5, "TankBlue");
            b.Cylinder(At(0.5f, 0.35f, -0.03f), 0.02f, 0.02f, 0.8f, 6, "Wood");
            b.Box(At(0.5f, 0.32f, -0.03f), new Vector3(0.16f, 0.2f, 0.02f), "Steel");
        }

        private static void OxygenStation(MeshBuilder b)
        {
            b.Box(At(0, 0.05f, 0), new Vector3(1.1f, 0.1f, 0.6f), "Iron");
            for (int i = 0; i < 3; i++)
            {
                float x = -0.36f + i * 0.36f;
                b.Cylinder(At(x, 0.1f, 0), 0.14f, 0.14f, 0.85f, 12, "TankBlue");
                b.Sphere(At(x, 0.95f, 0), new Vector3(0.14f, 0.12f, 0.14f), 12, 6, "TankBlue");
                b.Cylinder(At(x, 1.05f, 0), 0.04f, 0.04f, 0.12f, 8, "Steel");
                b.Box(At(x, 0.55f, 0.145f), new Vector3(0.2f, 0.06f, 0.01f), "Paper");
            }
            b.Torus(TRS(new Vector3(0.55f, 0.75f, 0.1f), new Vector3(0, 0, 90), Vector3.one), 0.3f, 0.025f, 14, 5, "Rubber", 200f);
            b.Box(At(0.62f, 0.65f, 0.2f), new Vector3(0.2f, 0.3f, 0.1f), "Steel");
            b.Lathe(TRS(new Vector3(0.62f, 0.7f, 0.25f), new Vector3(90, 0, 0), Vector3.one), P(0f, 0f, 0.06f, 0f, 0.06f, 0.01f, 0f, 0.01f), 12, "ScreenBlue");
        }

        private static void BalloonRack(MeshBuilder b)
        {
            foreach (float x in new[] { -0.55f, 0.55f })
                b.Box(At(x, 0.7f, 0), new Vector3(0.07f, 1.4f, 0.07f), "Steel");
            b.Box(At(0, 1.38f, 0), new Vector3(1.2f, 0.07f, 0.12f), "Steel");
            b.Box(At(0, 0.05f, 0), new Vector3(1.2f, 0.1f, 0.4f), "Iron");
            for (int i = 0; i < 3; i++)
                b.Cylinder(At(-0.36f + i * 0.36f, 1.2f, 0), 0.02f, 0.02f, 0.18f, 6, "Steel");
            // Capacity plaque: three notches, one per balloon size.
            b.Box(At(0, 0.3f, 0.05f), new Vector3(0.7f, 0.18f, 0.02f), "ShopOrange");
            for (int i = 0; i < 3; i++)
                b.Box(At(-0.22f + i * 0.22f, 0.3f, 0.065f), new Vector3(0.05f, 0.06f + i * 0.03f, 0.01f), "Paint");
        }

        private static void Platform(MeshBuilder b)
        {
            b.Box(At(0, 0, 0), new Vector3(5.8f, 0.08f, 5.0f), "SafetyBlack");
            for (int side = -1; side <= 1; side += 2)
            {
                b.Box(At(side * 2.9f, 0.05f, 0), new Vector3(0.12f, 0.14f, 5.0f), "SafetyYellow");
                b.Box(At(0, 0.05f, side * 2.5f), new Vector3(5.8f, 0.14f, 0.12f), "SafetyYellow");
            }
            for (float x = -2.4f; x <= 2.4f; x += 0.6f)
                b.Box(At(x, 0.045f, 0), new Vector3(0.04f, 0.02f, 4.8f), "Steel");
            foreach (float x in new[] { -2.8f, 2.8f })
                foreach (float z in new[] { -2.4f, 2.4f })
                    b.Cylinder(At(x, 0f, z), 0.02f, 0.02f, 2.0f, 4, "Rope");
        }

        private static void Workbench(MeshBuilder b)
        {
            b.Box(At(0, 0.86f, 0), new Vector3(1.6f, 0.1f, 0.8f), "Wood");
            foreach (float x in new[] { -0.72f, 0.72f })
                foreach (float z in new[] { -0.32f, 0.32f })
                    b.Box(At(x, 0.41f, z), new Vector3(0.09f, 0.82f, 0.09f), "WoodDark");
            b.Box(At(0, 0.25f, 0), new Vector3(1.5f, 0.05f, 0.7f), "WoodDark");
            b.Box(At(-0.55f, 0.98f, 0.25f), new Vector3(0.22f, 0.14f, 0.14f), "Iron");
            b.Cylinder(TRS(new Vector3(-0.55f, 0.98f, 0.35f), new Vector3(90, 0, 0), Vector3.one), 0.02f, 0.02f, 0.2f, 6, "Steel");
            b.Box(At(0.3f, 0.93f, -0.1f, 0, 25, 0), new Vector3(0.35f, 0.04f, 0.06f), "Steel");
            b.Box(At(0.1f, 0.95f, 0.15f), new Vector3(0.3f, 0.08f, 0.2f), "Rust");
            b.Box(At(0, 1.35f, -0.38f), new Vector3(1.5f, 0.8f, 0.04f), "WoodDark");
        }

        private static void BankChest(MeshBuilder b)
        {
            // A locked strongbox for the camp bank: steel, rivets, a dial. Clearly not a treasure chest.
            b.Box(At(0, 0.42f, 0), new Vector3(0.9f, 0.84f, 0.7f), "Iron");
            b.Box(At(0, 0.42f, 0.355f), new Vector3(0.78f, 0.72f, 0.02f), "Steel");
            b.Lathe(TRS(new Vector3(0.15f, 0.5f, 0.37f), new Vector3(90, 0, 0), Vector3.one), P(0f, 0f, 0.09f, 0f, 0.09f, 0.03f, 0f, 0.03f), 14, "Gold");
            b.Box(At(-0.2f, 0.5f, 0.375f), new Vector3(0.05f, 0.25f, 0.03f), "Steel");
            for (int i = 0; i < 4; i++)
                b.Cylinder(TRS(new Vector3(-0.35f + i * 0.23f, 0.8f, 0.36f), new Vector3(90, 0, 0), Vector3.one), 0.02f, 0.02f, 0.02f, 6, "Steel");
        }

        private static void DeliveryCradle(MeshBuilder b)
        {
            // Hanging cargo cradle marking the drop zone: hazard-striped frame, corner beacons, ropes to the hull.
            const float w = 4.5f, d = 5.5f;
            for (int side = -1; side <= 1; side += 2)
            {
                for (float z = -d; z < d; z += 0.6f)
                    b.Box(At(side * w, 0, z + 0.3f), new Vector3(0.16f, 0.16f, 0.6f), ((int)((z + d) / 0.6f)) % 2 == 0 ? "SafetyYellow" : "SafetyBlack");
                for (float x = -w; x < w; x += 0.6f)
                    b.Box(At(x + 0.3f, 0, side * d), new Vector3(0.6f, 0.16f, 0.16f), ((int)((x + w) / 0.6f)) % 2 == 0 ? "SafetyYellow" : "SafetyBlack");
            }
            foreach (float x in new[] { -w, w })
                foreach (float z in new[] { -d, d })
                {
                    b.Cylinder(At(x, 0, z), 0.12f, 0.12f, 0.2f, 8, "SafetyBlack");
                    b.Sphere(At(x, 0.28f, z), new Vector3(0.12f, 0.12f, 0.12f), 8, 4, "Beacon");
                    b.Cylinder(At(x, 0.2f, z), 0.015f, 0.015f, 3.8f, 4, "Rope");
                }
        }

        // ------------------------------------------------------------------------------------ Wrecks & ruins

        private static void MerchantWreck(MeshBuilder b)
        {
            // Old wooden merchant hull in the existing wreck layout (beam 6.4 m, -10..13.5 m), open top,
            // broken starboard side between z 0..10 above 1.2 m so divers can swim in.
            float[] heights = { 0f, 0.6f, 1.2f, 2.2f, 3.2f };
            var sections = new List<(float, float[])>
            {
                (-10f, new[] { 2.2f, 2.6f, 2.8f, 2.95f, 3.0f }), (-6f, new[] { 2.5f, 2.95f, 3.1f, 3.2f, 3.2f }),
                (-2f, new[] { 2.6f, 3.05f, 3.2f, 3.25f, 3.25f }), (2f, new[] { 2.6f, 3.05f, 3.2f, 3.25f, 3.25f }),
                (6f, new[] { 2.3f, 2.85f, 3.05f, 3.15f, 3.2f }), (10f, new[] { 1.3f, 1.9f, 2.3f, 2.55f, 2.7f }),
                (12.5f, new[] { 0.3f, 0.6f, 1.0f, 1.3f, 1.5f }), (13.6f, new[] { 0.02f, 0.05f, 0.18f, 0.4f, 0.62f })
            };
            b.Hull(At(0, 0, 0), sections, heights, "WoodWreck", "WoodWreck", -1f, true, new Rect(2f, 1.2f, 8f, 2.2f));
            b.Extrude(Axes(new Vector3(0, 0, -10f), Vector3.right, Vector3.up, Vector3.forward),
                new[] { new Vector2(-2.2f, 0f), new Vector2(2.2f, 0f), new Vector2(3.0f, 3.2f), new Vector2(-3.0f, 3.2f) }, 0.2f, "WoodWreck");
            b.Box(At(0, 0.05f, 1f), new Vector3(4.6f, 0.1f, 21f), "WoodDark");
            // Gunwale caps and exposed ribs around the breach.
            for (int side = -1; side <= 1; side += 2)
                b.Box(At(side * 3.22f, 3.25f, -4f), new Vector3(0.16f, 0.1f, 12f), "WoodDark");
            for (float z = 1f; z < 10f; z += 1.5f)
            {
                b.Box(At(3.0f, 2.2f, z, 0, 0, -6), new Vector3(0.18f, 2.0f, 0.18f), "WoodDark");
                b.Box(At(0f, 3.25f, z), new Vector3(6.2f, 0.14f, 0.16f), "WoodDark");
            }
            // Aft deck with the captain's cabin (open towards the bow), as in the gameplay layout.
            b.Box(At(0, 3.35f, -6f), new Vector3(6.2f, 0.3f, 8f), "Wood");
            b.Box(At(0, 4.6f, -9.4f), new Vector3(4f, 2.2f, 0.25f), "WoodWreck");
            foreach (float x in new[] { -2f, 2f })
                b.Box(At(x, 4.6f, -7.6f), new Vector3(0.25f, 2.2f, 3.6f), "WoodWreck");
            b.Box(At(0, 5.85f, -7.6f, 0, 0, 4), new Vector3(4.3f, 0.25f, 3.9f), "WoodDark");
            b.Box(At(1.2f, 4.9f, -9.25f), new Vector3(0.6f, 0.5f, 0.06f), "Glass");
            // Lower half of the mast; the top lies on the sand as its own model.
            b.Cylinder(TRS(new Vector3(0.6f, 3.3f, 2f), new Vector3(0, 0, -24), Vector3.one), 0.2f, 0.17f, 4.6f, 10, "WoodWreck");
            b.Box(TRS(new Vector3(-0.4f, 5.3f, 2f), new Vector3(0, 0, -24), Vector3.one), new Vector3(2.6f, 0.12f, 0.12f), "WoodDark");
            Moss(b, 3.1f, 3.3f, -6f, 0.9f);
            Moss(b, -3.1f, 3.3f, 4f, 1.2f);
            Moss(b, -1f, 5.98f, -7.4f, 1.1f);
            Moss(b, 1.4f, 3.52f, -3.4f, 0.8f);
        }

        private static void ResearchWreck(MeshBuilder b)
        {
            // Modern steel research ship (built at 0.6 scale in the scene): blue/red paint, boxy lab, radar, A-frame.
            float[] heights = { 0f, 0.8f, 1.6f, 2.6f, 3.2f };
            var sections = new List<(float, float[])>
            {
                (-10f, new[] { 2.6f, 2.9f, 3.0f, 3.05f, 3.05f }), (-4f, new[] { 2.8f, 3.1f, 3.2f, 3.2f, 3.2f }),
                (3f, new[] { 2.7f, 3.05f, 3.15f, 3.2f, 3.2f }), (8f, new[] { 1.8f, 2.4f, 2.7f, 2.9f, 3.0f }),
                (11.5f, new[] { 0.4f, 0.9f, 1.5f, 2.0f, 2.3f }), (13f, new[] { 0.03f, 0.1f, 0.5f, 1.0f, 1.3f })
            };
            b.Hull(At(0, 0, 0), sections, heights, "HullRed", "HullBlue", 1.2f, true);
            b.Box(At(0, 1.6f, -10f), new Vector3(6.1f, 3.2f, 0.2f), "HullBlue");
            b.Box(At(0, 0.05f, 1f), new Vector3(5.4f, 0.1f, 21f), "Iron");
            b.Box(At(0, 3.25f, 6f), new Vector3(5.4f, 0.12f, 6f), "Steel");
            // Lab superstructure (record inside, open towards the bow) with a window band.
            b.Box(At(0, 3.35f, -6f), new Vector3(6f, 0.3f, 8f), "Steel");
            b.Box(At(0, 4.6f, -9.4f), new Vector3(4f, 2.2f, 0.2f), "HullWhite");
            foreach (float x in new[] { -2f, 2f })
            {
                b.Box(At(x, 4.6f, -7.6f), new Vector3(0.2f, 2.2f, 3.6f), "HullWhite");
                b.Box(At(x * 1.02f, 5.0f, -7.6f), new Vector3(0.05f, 0.5f, 3.0f), "Glass");
            }
            b.Box(At(0, 5.85f, -7.6f), new Vector3(4.3f, 0.2f, 3.9f), "HullWhite");
            b.Box(At(-1.2f, 3.95f, -8.6f), new Vector3(1.2f, 0.9f, 1.0f), "CaseYellow");
            // Antenna mast, radar dish and a tilted A-frame over the stern.
            b.Cylinder(At(0.8f, 5.95f, -7.4f), 0.06f, 0.04f, 2.6f, 6, "Steel");
            b.Box(At(0.8f, 7.6f, -7.4f), new Vector3(1.6f, 0.06f, 0.06f), "Steel");
            b.Lathe(TRS(new Vector3(-0.9f, 6.4f, -7f), new Vector3(-60, 0, 0), Vector3.one), P(0f, 0f, 0.5f, 0.18f, 0.55f, 0.22f), 14, "HullWhite", twoSided: true);
            b.Cylinder(At(-0.9f, 5.95f, -7f), 0.05f, 0.05f, 0.5f, 6, "Steel");
            foreach (float x in new[] { -2.2f, 2.2f })
                b.Box(TRS(new Vector3(x, 4.9f, -10.6f), new Vector3(-20, 0, 0), Vector3.one), new Vector3(0.25f, 3.4f, 0.25f), "ShopOrange");
            b.Box(At(0, 6.5f, -11.2f), new Vector3(4.7f, 0.25f, 0.25f), "ShopOrange");
            b.Cylinder(TRS(new Vector3(-1.5f, 3.6f, 1f), new Vector3(0, 0, 90), Vector3.one), 0.35f, 0.35f, 1.0f, 12, "Iron");
            Moss(b, 2.9f, 3.3f, 2f, 0.6f);
        }

        private static void BrokenMast(MeshBuilder b)
        {
            b.Cylinder(TRS(new Vector3(0, 0.18f, -2.5f), new Vector3(90, 0, 0), Vector3.one), 0.17f, 0.13f, 5f, 10, "WoodWreck");
            b.Box(At(0.6f, 0.15f, 0.6f, 0, 70, 0), new Vector3(2.2f, 0.1f, 0.1f), "WoodDark");
            Moss(b, 0, 0.32f, -1f, 0.5f);
        }

        private static readonly Func<float, float, float> Flutes = (angle, height) => 1f + 0.06f * Mathf.Cos(angle * 16f);

        private static void Column(MeshBuilder b)
        {
            b.Box(At(0, 0.15f, 0), new Vector3(1.3f, 0.3f, 1.3f), "Stone");
            b.Lathe(At(0, 0, 0), P(0.5f, 0.3f, 0.5f, 0.45f, 0.42f, 0.5f), 20, "Stone");
            b.Lathe(At(0, 0, 0), P(0.42f, 0.5f, 0.36f, 3.6f), 32, "Stone", radiusScale: Flutes);
            b.Lathe(At(0, 0, 0), P(0.36f, 3.6f, 0.48f, 3.8f, 0.48f, 3.85f), 20, "Stone");
            b.Box(At(0, 3.95f, 0), new Vector3(1.2f, 0.2f, 1.2f), "StoneDark");
            Moss(b, 0.3f, 4.07f, 0.2f, 0.35f);
            Moss(b, -0.4f, 0.31f, 0.4f, 0.3f);
        }

        private static void BrokenColumn(MeshBuilder b)
        {
            b.Box(At(0, 0.15f, 0), new Vector3(1.3f, 0.3f, 1.3f), "StoneDark");
            b.Lathe(At(0, 0, 0), P(0.42f, 0.3f, 0.4f, 1.5f), 32, "Stone", radiusScale: Flutes);
            b.Lathe(At(0, 0, 0), P(0.4f, 1.5f, 0.25f, 1.75f, 0.1f, 1.62f, 0f, 1.7f), 10, "StoneDark",
                radiusScale: (angle, h) => 1f + 0.35f * Mathf.Sin(angle * 3f));
            Moss(b, 0.1f, 1.7f, 0, 0.25f);
        }

        private static void ColumnDrum(MeshBuilder b)
        {
            b.Lathe(Axes(new Vector3(-0.6f, 0.38f, 0), Vector3.up, Vector3.right, Vector3.forward), P(0.38f, 0f, 0.38f, 1.2f), 28, "Stone", radiusScale: Flutes);
            b.Disc(Axes(new Vector3(-0.6f, 0.38f, 0), Vector3.up, Vector3.right, Vector3.forward), 0.38f, 0f, 14, "StoneDark", true);
            b.Disc(Axes(new Vector3(-0.6f, 0.38f, 0), Vector3.up, Vector3.right, Vector3.forward), 0.38f, 1.2f, 14, "StoneDark", false);
            Moss(b, 0.1f, 0.72f, 0.1f, 0.3f);
        }

        private static void RuinWall(MeshBuilder b)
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
                        new Vector3(0.9f - jitter, 0.42f, 0.55f), row % 2 == 0 ? "Stone" : "StoneDark");
                }
            b.Box(At(2.2f, 0.2f, 0.8f, 10, 30, 8), new Vector3(0.9f, 0.4f, 0.55f), "StoneDark");
            b.Box(At(1.6f, 0.15f, 1.3f, -6, 70, 4), new Vector3(0.8f, 0.3f, 0.5f), "Stone");
            for (int i = 0; i < 3; i++)
                b.Box(At(-1.4f + i * 1.1f, 0.9f, 0.285f), new Vector3(0.22f, 0.22f, 0.01f), "Glyph");
            Moss(b, -1.2f, 2.0f, 0f, 0.4f);
        }

        private static void GlyphSlab(MeshBuilder b)
        {
            b.Box(At(0, 0.12f, 0), new Vector3(1.4f, 0.24f, 0.7f), "StoneDark");
            b.Box(At(0, 1.1f, 0), new Vector3(1.1f, 1.8f, 0.3f), "Stone");
            float[][] glyphs = { new[] { -0.3f, 1.6f, 0f }, new[] { 0.25f, 1.6f, 45f }, new[] { 0f, 1.25f, 90f },
                new[] { -0.3f, 0.9f, 20f }, new[] { 0.3f, 0.9f, -20f }, new[] { 0f, 0.55f, 0f } };
            foreach (float[] g in glyphs)
                b.Box(At(g[0], g[1], 0.155f, 0, 0, g[2]), new Vector3(0.22f, 0.05f, 0.01f), "Glyph");
            b.Torus(TRS(new Vector3(0, 1.25f, 0.155f), new Vector3(90, 0, 0), Vector3.one), 0.14f, 0.015f, 16, 4, "Glyph");
            Moss(b, 0.35f, 2.0f, 0f, 0.25f);
        }

        private static void Dais(MeshBuilder b)
        {
            // Stepped ring around the ruin centre; the middle stays at ground level for the buried tablet.
            b.Lathe(At(0, 0, 0), P(3.0f, 0f, 3.0f, 0.22f, 3.0f, 0.22f, 2.4f, 0.22f, 2.4f, 0.22f, 2.4f, 0.42f, 2.4f, 0.42f,
                1.6f, 0.42f, 1.6f, 0.42f, 1.6f, 0.05f), 32, "Stone");
            for (int i = 0; i < 8; i++)
            {
                float a = i * 45f * Mathf.Deg2Rad;
                b.Box(TRS(new Vector3(Mathf.Cos(a) * 2.0f, 0.425f, Mathf.Sin(a) * 2.0f), new Vector3(0, -i * 45f, 0), Vector3.one),
                    new Vector3(0.25f, 0.01f, 0.06f), "Glyph");
            }
        }

        // ------------------------------------------------------------------------------------------- Seabed

        private static void CoralBranch(MeshBuilder b)
        {
            var random = new System.Random(3);
            for (int i = 0; i < 7; i++)
            {
                float yaw = i * 52f, tilt = 15f + (float)random.NextDouble() * 25f;
                float height = 0.4f + (float)random.NextDouble() * 0.5f;
                b.Cylinder(TRS(Vector3.zero, new Vector3(tilt, yaw, 0), Vector3.one), 0.05f, 0.025f, height, 6, i % 3 == 0 ? "CoralOrange" : "Coral");
                b.Sphere(TRS(Quaternion.Euler(tilt, yaw, 0) * new Vector3(0, height, 0), Vector3.zero, Vector3.one), new Vector3(0.035f, 0.035f, 0.035f), 6, 3, "CoralOrange");
            }
        }

        private static void CoralBrain(MeshBuilder b) =>
            b.Lathe(At(0, 0, 0), P(0.05f, 0f, 0.45f, 0.05f, 0.5f, 0.2f, 0.42f, 0.38f, 0.22f, 0.5f, 0f, 0.53f), 18, "CoralPurple",
                radiusScale: (angle, h) => 1f + 0.08f * Mathf.Sin(angle * 9f + h * 20f));

        private static void CoralFan(MeshBuilder b)
        {
            b.Extrude(Axes(new Vector3(0, 0.1f, 0), Vector3.right, Vector3.up, Vector3.forward), Arc(0.6f, 15, 165, 10), 0.03f, "CoralPurple");
            b.Cylinder(At(0, 0, 0), 0.04f, 0.03f, 0.2f, 6, "CoralPurple");
        }

        private static void Seaweed(MeshBuilder b)
        {
            for (int strand = 0; strand < 5; strand++)
            {
                Vector3 position = new(Mathf.Cos(strand * 1.3f) * 0.15f, 0, Mathf.Sin(strand * 1.3f) * 0.15f);
                float sway = 8f + strand * 3f;
                for (int segment = 0; segment < 5; segment++)
                {
                    var rotation = Quaternion.Euler(sway * (segment + 1) * 0.5f, strand * 70f, 0);
                    b.Box(Matrix4x4.TRS(position + rotation * new Vector3(0, 0.15f, 0), rotation, Vector3.one), new Vector3(0.08f, 0.32f, 0.015f), "Seaweed");
                    position += rotation * new Vector3(0, 0.3f, 0);
                }
            }
        }

        private static void Shell(MeshBuilder b) =>
            b.Lathe(At(0, 0, 0), P(0f, 0f, 0.09f, 0.01f, 0.07f, 0.05f, 0.03f, 0.09f, 0f, 0.12f), 10, "Shell",
                radiusScale: (angle, h) => 1f + 0.2f * Mathf.Sin(angle * 2f));

        private static void Plank(MeshBuilder b)
        {
            b.Box(At(0, 0.03f, 0, 0, 0, 3), new Vector3(1.8f, 0.06f, 0.22f), "WoodWreck");
            b.Box(At(0.3f, 0.05f, 0.25f, 0, 25, 0), new Vector3(1.1f, 0.06f, 0.2f), "WoodDark");
        }

        private static void Barrel(MeshBuilder b)
        {
            Matrix4x4 lying = Axes(new Vector3(-0.45f, 0.3f, 0), Vector3.up, Vector3.right, Vector3.forward);
            b.Lathe(lying, P(0.26f, 0f, 0.3f, 0.45f, 0.26f, 0.9f), 14, "WoodWreck");
            foreach (float y in new[] { 0.12f, 0.78f })
                b.Lathe(lying, P(0.285f, y, 0.29f, y + 0.04f), 14, "Rust");
        }

        // --------------------------------------------------------------------------- Harvest nodes & dig sites

        private static void ScrapPile(MeshBuilder b)
        {
            // A heap of several plates and pipes: bigger and messier than a single piece of salvage scrap.
            b.Lathe(At(0, 0, 0), P(0.7f, 0f, 0.55f, 0.12f, 0.2f, 0.25f, 0f, 0.27f), 12, "Sand");
            b.Box(At(-0.1f, 0.25f, 0, 10, 20, 15), new Vector3(0.7f, 0.04f, 0.45f), "Rust");
            b.Box(At(0.2f, 0.32f, 0.1f, -20, -30, 25), new Vector3(0.5f, 0.04f, 0.35f), "RustDark");
            b.Box(At(-0.25f, 0.35f, -0.15f, 40, 60, 0), new Vector3(0.4f, 0.04f, 0.3f), "Iron");
            b.Cylinder(TRS(new Vector3(0.1f, 0.3f, -0.25f), new Vector3(0, 70, 80), Vector3.one), 0.06f, 0.06f, 0.7f, 8, "Rust");
            b.Cylinder(TRS(new Vector3(-0.35f, 0.2f, 0.25f), new Vector3(0, -20, 75), Vector3.one), 0.04f, 0.04f, 0.5f, 6, "Iron");
        }

        private static void FiberKelp(MeshBuilder b)
        {
            // Harvestable kelp: thick blades with yellow air bulbs, unlike the plain decorative seaweed.
            for (int strand = 0; strand < 4; strand++)
            {
                Vector3 position = new(Mathf.Cos(strand * 1.6f) * 0.12f, 0, Mathf.Sin(strand * 1.6f) * 0.12f);
                for (int segment = 0; segment < 4; segment++)
                {
                    var rotation = Quaternion.Euler(6f * (segment + 1), strand * 90f, 0);
                    b.Box(Matrix4x4.TRS(position + rotation * new Vector3(0, 0.17f, 0), rotation, Vector3.one), new Vector3(0.14f, 0.36f, 0.02f), "Seaweed");
                    position += rotation * new Vector3(0, 0.34f, 0);
                    b.Sphere(At(position.x, position.y, position.z), new Vector3(0.05f, 0.06f, 0.05f), 6, 4, "CaseYellow");
                }
            }
            b.Lathe(At(0, 0, 0), P(0.25f, 0f, 0.15f, 0.08f, 0f, 0.1f), 10, "Rubber");
        }

        private static void CrystalCluster(MeshBuilder b)
        {
            for (int i = 0; i < 6; i++)
            {
                float yaw = i * 61f, tilt = i == 0 ? 0f : 22f + i * 4f;
                float height = i == 0 ? 0.9f : 0.45f + i * 0.06f;
                Matrix4x4 m = TRS(Vector3.zero, new Vector3(tilt, yaw, 0), Vector3.one);
                b.Lathe(m, P(0f, 0f, 0.09f, 0.05f, 0.09f, height * 0.8f, 0f, height), 6, "ScreenBlue");
            }
            b.Lathe(At(0, 0, 0), P(0.35f, 0f, 0.2f, 0.1f, 0f, 0.12f), 10, "StoneDark");
        }

        private static void SandMound(MeshBuilder b) =>
            b.Lathe(At(0, -0.2f, 0), P(0.85f, 0f, 0.7f, 0.12f, 0.45f, 0.3f, 0.15f, 0.4f, 0f, 0.42f), 16, "Sand",
                radiusScale: (angle, h) => 1f + 0.1f * Mathf.Sin(angle * 5f) + 0.05f * Mathf.Sin(angle * 11f));

        // ----------------------------------------------------------------------------------------- Diver gear

        private static void SonarDevice(MeshBuilder b)
        {
            b.Box(At(0, 0.06f, 0), new Vector3(0.14f, 0.09f, 0.2f), "Iron");
            b.Box(At(0, 0.108f, -0.02f), new Vector3(0.11f, 0.005f, 0.12f), "ScreenBlue");
            b.Lathe(TRS(new Vector3(0, 0.06f, 0.1f), new Vector3(90, 0, 0), Vector3.one), P(0f, 0f, 0.06f, 0.03f, 0.065f, 0.04f), 12, "Steel", twoSided: true);
            b.Cylinder(At(0, 0f, -0.08f), 0.025f, 0.025f, 0.04f, 8, "Rubber");
        }

        private static void MetalDetector(MeshBuilder b)
        {
            b.Cylinder(TRS(new Vector3(0, 0.02f, 0.1f), new Vector3(70, 0, 0), Vector3.one), 0.012f, 0.012f, 0.55f, 6, "Steel");
            b.Torus(At(0, 0.0f, 0.62f), 0.1f, 0.015f, 16, 5, "ShopOrange");
            b.Box(At(0, 0.04f, 0.1f), new Vector3(0.07f, 0.05f, 0.1f), "Iron");
            b.Box(At(0, 0.067f, 0.1f), new Vector3(0.05f, 0.004f, 0.06f), "ScreenOrange");
        }

        private static void Shovel(MeshBuilder b)
        {
            b.Cylinder(TRS(new Vector3(0, 0, -0.2f), new Vector3(80, 0, 0), Vector3.one), 0.015f, 0.015f, 0.45f, 6, "Wood");
            b.Extrude(TRS(new Vector3(0, 0.07f, 0.32f), new Vector3(80, 0, 0), Vector3.one),
                new[] { new Vector2(-0.07f, 0f), new Vector2(0.07f, 0f), new Vector2(0.06f, 0.14f), new Vector2(0f, 0.19f), new Vector2(-0.06f, 0.14f) }, 0.01f, "Steel");
        }

        private static void SandPump(MeshBuilder b)
        {
            b.Cylinder(TRS(new Vector3(0, 0.05f, -0.1f), new Vector3(85, 0, 0), Vector3.one), 0.05f, 0.05f, 0.3f, 12, "ShopOrange");
            b.Cylinder(TRS(new Vector3(0, 0.08f, 0.2f), new Vector3(85, 0, 0), Vector3.one), 0.04f, 0.02f, 0.25f, 10, "Steel");
            b.Torus(TRS(new Vector3(0.07f, 0.02f, -0.12f), new Vector3(0, 0, 90), Vector3.one), 0.08f, 0.012f, 10, 5, "Rubber", 180f);
        }

        private static void FoldedBalloon(MeshBuilder b)
        {
            b.Sphere(At(0, 0.1f, 0), new Vector3(0.16f, 0.1f, 0.12f), 10, 6, "Balloon");
            b.Box(At(0, 0.1f, 0), new Vector3(0.34f, 0.03f, 0.03f), "Rope");
            b.Box(At(0, 0.1f, 0), new Vector3(0.03f, 0.21f, 0.26f), "Rope");
        }

        private static void LiftBalloon(MeshBuilder b)
        {
            // Inflated lift bag: rounded top, tapering skirt and a harness ring at the bottom.
            b.Lathe(At(0, 0, 0), P(0.12f, 0f, 0.35f, 0.25f, 0.62f, 0.75f, 0.7f, 1.2f, 0.6f, 1.6f, 0.35f, 1.85f, 0f, 1.92f), 16, "Balloon");
            b.Torus(At(0, 0.02f, 0), 0.14f, 0.025f, 12, 5, "Rope");
            b.Torus(At(0, 0.25f, 0), 0.36f, 0.02f, 16, 4, "Rope");
        }

        private static void OxygenTank(MeshBuilder b)
        {
            b.Cylinder(At(0, 0, 0), 0.09f, 0.09f, 0.55f, 12, "TankBlue");
            b.Sphere(At(0, 0.55f, 0), new Vector3(0.09f, 0.07f, 0.09f), 12, 6, "TankBlue");
            b.Cylinder(At(0, 0.6f, 0), 0.03f, 0.03f, 0.08f, 8, "Steel");
        }

        private static void Fins(MeshBuilder b)
        {
            foreach (float x in new[] { -0.1f, 0.1f })
            {
                b.Box(At(x, 0.04f, 0), new Vector3(0.12f, 0.08f, 0.2f), "Rubber");
                b.Box(At(x, 0.02f, 0.3f, -5, 0, 0), new Vector3(0.18f, 0.012f, 0.45f), "ShopOrange");
            }
        }

        private static void CarryHarness(MeshBuilder b)
        {
            b.Box(At(0, 0.3f, 0), new Vector3(0.36f, 0.5f, 0.06f), "Rubber");
            foreach (float x in new[] { -0.13f, 0.13f })
                b.Box(At(x, 0.3f, 0.04f), new Vector3(0.05f, 0.6f, 0.02f), "SafetyYellow");
            b.Torus(TRS(new Vector3(0, 0.06f, 0.06f), new Vector3(90, 0, 0), Vector3.one), 0.05f, 0.01f, 10, 4, "Steel");
        }
    }
}
