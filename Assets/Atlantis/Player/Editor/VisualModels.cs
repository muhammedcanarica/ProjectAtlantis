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
        internal const float BronzeCannonScale = 1.35f;

        [MenuItem("Atlantis/Build Visual Models")]
        public static void BuildAll()
        {
            ModelKit.AddColor("BurialSand", new Color(0.54f, 0.55f, 0.42f), smoothness: 0f);
            var recipes = new (string name, Action<MeshBuilder> build)[]
            {
                // Loot
                ("Loot_GoldCoin", GoldCoin), ("Loot_ScrapMetal", ScrapMetal), ("Loot_TreasureChest", TreasureChest),
                ("Loot_HeavyMetal", HeavyMetal), ("Loot_AncientStatue", AncientStatue), ("Loot_ShipPart", ShipPart),
                ("Loot_SmallChest", SmallChest), ("Loot_AncientCeramic", AncientCeramic), ("Loot_AncientRing", AncientRing),
                ("Loot_BronzeCannon", BronzeCannon),
                ("Loot_OperationStatue", OperationStatue),
                ("Loot_BoundCargoCrate", BoundCargoCrate), ("Loot_BronzeBell", BronzeBell),
                ("Loot_GoldenMask", GoldenMask), ("Loot_JeweledIdol", JeweledIdol),
                // Story items
                ("Story_CaptainsLog", CaptainsLog), ("Story_ResearchRecord", ResearchRecord), ("Story_AncientTablet", AncientTablet),
                // Boat and stations
                ("Boat_Salvage", SalvageBoat), ("Station_Sales", SalesTerminal), ("Station_Shop", ShopRack),
                ("Station_Oxygen", OxygenStation), ("Station_BalloonRack", BalloonRack), ("Station_Platform", Platform),
                ("Station_Workbench", Workbench), ("Station_Bank", BankChest), ("Station_DeliveryCradle", DeliveryCradle),
                // Seabed
                ("Decor_CoralBranch", CoralBranch), ("Decor_CoralBrain", CoralBrain), ("Decor_CoralFan", CoralFan),
                ("Decor_Seaweed", Seaweed), ("Decor_Shell", Shell), ("Decor_Plank", Plank), ("Decor_Barrel", Barrel),
                // Diver gear (first-person view models and the lift balloon)
                ("Gear_Sonar", SonarDevice), ("Gear_Detector", b => MetalDetector(b, forIcon: false)),
                ("Gear_FoldedBalloon", FoldedBalloon), ("Gear_LiftBalloon", LiftBalloon),
                ("Gear_LiftSocket", LiftSocketRing), ("Gear_LiftSocketLatch", LiftSocketLatch),
                ("Gear_LiftSocketReady", LiftSocketReady),
                ("Marker_HeavySalvage", HeavySalvageBuoy),
                ("Gear_OxygenTank", OxygenTank), ("Gear_Fins", Fins), ("Gear_CarryHarness", CarryHarness),
                // Older harvest nodes and dig sites
                ("Node_ScrapPile", ScrapPile), ("Node_FiberKelp", FiberKelp), ("Node_Crystal", CrystalCluster),
                ("Dig_SandMound", SandMound),
                ("Dig_OperationSandBank", OperationSandBank),
            };
            // Exploration sites own their models (one file per site, see Sites/).
            var all = new List<(string name, Action<MeshBuilder> build)>(recipes);
            all.AddRange(MerchantWreckSite.Recipes);
            all.AddRange(ResearchVesselSite.Recipes);
            all.AddRange(RuinSite.Recipes);
            all.AddRange(OceanLifeModels.Recipes);
            foreach ((string name, Action<MeshBuilder> build) in all)
            {
                var builder = new MeshBuilder();
                build(builder);
                ModelKit.Save(name, builder);
            }
            BuildEquipmentModels();

            // The lift bag carries its own inflate/rope/bubble visual.
            string balloonPath = $"{ModelKit.ModelFolder}/Gear_LiftBalloon.prefab";
            GameObject balloon = PrefabUtility.LoadPrefabContents(balloonPath);
            balloon.AddComponent<Atlantis.Presentation.LiftBalloonVisual>().Configure(ModelKit.Material("Rope"),
                ModelKit.FxMaterial("Bubble", new Color(0.85f, 0.95f, 1f, 0.7f)));
            PrefabUtility.SaveAsPrefabAsset(balloon, balloonPath);
            PrefabUtility.UnloadPrefabContents(balloon);
            AssetDatabase.SaveAssets();
        }

        internal static Vector2[] P(params float[] xy)
        {
            var points = new Vector2[xy.Length / 2];
            for (int i = 0; i < points.Length; i++)
                points[i] = new Vector2(xy[i * 2], xy[i * 2 + 1]);
            return points;
        }

        // Maps lathe/extrude local axes onto chosen world axes.
        internal static Matrix4x4 Axes(Vector3 position, Vector3 x, Vector3 y, Vector3 z)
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

        internal static Vector2[] Arc(float radius, float from, float to, int steps)
        {
            var points = new Vector2[steps + 1];
            for (int i = 0; i <= steps; i++)
            {
                float a = Mathf.Lerp(from, to, (float)i / steps) * Mathf.Deg2Rad;
                points[i] = new Vector2(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius);
            }
            return points;
        }

        internal static void Moss(MeshBuilder b, float x, float y, float z, float size) =>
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

        private static void OperationStatue(MeshBuilder b)
        {
            b.Box(At(0, 0.15f, 0), new Vector3(1.40f, 0.30f, 1.27f), "StoneAncientDark");
            b.Box(At(0, 0.41f, 0), new Vector3(1.24f, 0.26f, 1.10f), "StoneAncient");
            b.Box(At(0, 0.57f, 0), new Vector3(1.30f, 0.08f, 1.16f), "StoneAncientDark");
            foreach (float side in new[] { -1f, 1f })
            for (int i = -2; i <= 2; i++)
            {
                Matrix4x4 glyph = At(i * 0.20f, 0.41f, side * 0.552f);
                b.Box(glyph * At(0, 0, 0, 0, 0, i % 2 == 0 ? 36f : -36f),
                    new Vector3(0.13f, 0.026f, 0.017f), "StoneAncientDark");
                b.Box(glyph * At(0.025f, -0.042f, 0), new Vector3(0.038f, 0.018f, 0.016f), "GlyphDim");
            }

            b.Lathe(At(0, 0, 0), P(0.46f, 0.61f, 0.40f, 0.94f, 0.32f, 1.21f, 0.31f, 1.48f,
                0.45f, 1.73f, 0.51f, 1.93f, 0.46f, 2.06f, 0.20f, 2.18f), 12, "StoneAncient");
            b.Torus(At(0, 1.48f, 0), 0.32f, 0.046f, 14, 5, "StoneAncientDark");
            foreach (float side in new[] { -1f, 1f })
            {
                b.Box(At(side * 0.48f, 1.94f, 0, 0, 0, side * 14f),
                    new Vector3(0.28f, 0.32f, 0.51f), "StoneAncientDark");
                b.Box(At(side * 0.49f, 1.65f, 0.03f, -15f, 0, side * 13f),
                    new Vector3(0.20f, 0.58f, 0.30f), "StoneAncient");
                b.Box(At(side * 0.31f, 1.52f, 0.24f, 0, 0, side * -42f),
                    new Vector3(0.18f, 0.47f, 0.23f), "StoneAncient");
                b.Box(At(side * 0.11f, 2.36f, 0.184f),
                    new Vector3(0.11f, 0.035f, 0.035f), "StoneAncientDark");
                b.Extrude(At(side * 0.23f, 2.48f, -0.018f, 0, 0, side * -19f),
                    P(-0.09f, -0.15f, 0.12f, -0.1f, 0.13f, 0.23f, -0.05f, 0.30f), 0.28f, "StoneAncientDark");
            }
            b.Sphere(At(0, 2.37f, 0), new Vector3(0.22f, 0.26f, 0.19f), 12, 8, "StoneAncient");
            b.Box(At(0, 2.29f, 0.193f, -16f, 0, 0), new Vector3(0.06f, 0.13f, 0.071f), "StoneAncient");
            b.Torus(At(0, 2.58f, 0), 0.25f, 0.055f, 12, 5, "Bronze", 310f);
            b.Extrude(At(-0.035f, 2.65f, 0.16f), P(-0.18f, -0.08f, 0.16f, -0.08f, 0.10f, 0.14f,
                0.03f, 0.08f, -0.05f, 0.17f, -0.12f, 0.06f), 0.095f, "StoneAncientDark");
            b.Box(At(0.033f, 2.68f, 0.215f, 0, 0, 37f), new Vector3(0.027f, 0.16f, 0.015f), "StoneAncient");
            b.Box(At(0, 1.91f, 0.46f, 0, 0, 45f), new Vector3(0.24f, 0.24f, 0.05f), "Bronze");
            b.Sphere(At(0, 1.91f, 0.502f), new Vector3(0.084f, 0.084f, 0.035f), 9, 5, "GlyphDim");
            Moss(b, -0.45f, 0.54f, 0.24f, 0.23f);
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
            const float axisY = 0.95f;
            Matrix4x4 barrel = Axes(new Vector3(0, axisY, -1.30f), Vector3.right, Vector3.forward, Vector3.up);
            b.Lathe(barrel, P(0f, 0f, 0.23f, 0f, 0.32f, 0.12f, 0.345f, 0.28f, 0.32f, 0.43f,
                0.30f, 0.78f, 0.27f, 1.44f, 0.23f, 2.30f, 0.245f, 2.50f, 0.30f, 2.57f,
                0.30f, 2.69f, 0.155f, 2.69f, 0.145f, 2.30f, 0f, 2.30f), 20, "Bronze");
            Band(0.29f, 0.36f, "Gold");
            Band(0.91f, 0.311f, "Verdigris");
            Band(1.63f, 0.287f, "Gold");
            Band(2.59f, 0.316f, "Gold");
            b.Box(At(0, 1.245f, 0), new Vector3(0.18f, 0.11f, 0.20f), "Bronze");
            b.Sphere(At(0, axisY, -1.37f), new Vector3(0.11f, 0.11f, 0.10f), 10, 6, "Bronze");
            b.Lathe(Axes(new Vector3(-0.48f, axisY, -0.36f), Vector3.up, Vector3.right, Vector3.forward),
                P(0.11f, 0f, 0.11f, 0.96f), 12, "Bronze");
            foreach (float x in new[] { -0.33f, 0.33f })
                b.Extrude(Axes(new Vector3(x, 0f, 0f), Vector3.forward, Vector3.up, Vector3.right),
                    P(-1.14f, 0.16f, 0.69f, 0.16f, 0.66f, 0.46f, 0.43f, 0.76f,
                        -0.11f, 0.84f, -0.53f, 0.82f, -0.86f, 0.72f, -1.14f, 0.47f), 0.18f, "WoodWreck");
            foreach (float z in new[] { -0.93f, 0.38f })
            {
                float radius = z > 0f ? 0.41f : 0.44f;
                b.Box(At(0, radius, z), new Vector3(0.88f, 0.14f, 0.18f), "WoodDark");
                Wheel(-0.45f, z, radius);
                Wheel(0.45f, z, radius);
            }
            Moss(b, 0.21f, axisY - 0.12f, -0.6f, 0.13f);

            void Band(float z, float radius, string metal) =>
                b.Lathe(barrel, P(radius - 0.025f, z - 0.05f, radius, z - 0.033f,
                    radius, z + 0.04f, radius - 0.025f, z + 0.06f), 20, metal);

            void Wheel(float x, float z, float radius)
            {
                Matrix4x4 axle = Axes(new Vector3(x, radius, z), Vector3.up, Vector3.right, Vector3.forward);
                b.Lathe(axle, P(0f, -0.047f, radius - 0.025f, -0.047f, radius, -0.036f,
                    radius, 0.036f, radius - 0.025f, 0.047f, 0f, 0.047f), 12, "WoodDark");
                b.Lathe(axle, P(radius - 0.012f, -0.04f, radius, -0.031f, radius, 0.031f, radius - 0.012f, 0.04f),
                    12, "Iron");
                float face = x + Mathf.Sign(x) * 0.052f;
                for (int spoke = 0; spoke < 3; spoke++)
                    b.Box(At(face, radius, z, spoke * 60f, 0, 0),
                        new Vector3(0.018f, 0.048f, radius * 1.74f), "Wood");
                b.Sphere(At(face, radius, z), new Vector3(0.023f, 0.064f, 0.064f), 8, 5, "Bronze");
            }
        }

        private static void BoundCargoCrate(MeshBuilder b)
        {
            for (int plank = 0; plank < 5; plank++)
            {
                b.Box(At(0, 0.18f + plank * 0.205f, 0), new Vector3(1.50f, 0.198f, 1.43f),
                    plank % 2 == 0 ? "WoodWreck" : "WoodDark");
                b.Box(At((plank - 2) * 0.30f, 1.115f, 0), new Vector3(0.295f, 0.13f, 1.50f), "Wood");
            }
            foreach (float x in new[] { -0.55f, 0.55f })
            {
                b.Box(At(x, 0.075f, 0), new Vector3(0.22f, 0.15f, 1.60f), "WoodDark");
                b.Box(At(x, 1.19f, 0), new Vector3(0.14f, 0.055f, 1.62f), "Iron");
                foreach (float z in new[] { -0.755f, 0.755f })
                {
                    b.Box(At(x, 0.62f, z), new Vector3(0.14f, 1.15f, 0.07f), "Iron");
                    for (int rivet = 0; rivet < 3; rivet++)
                        b.Sphere(At(x, 0.33f + rivet * 0.29f, z * 1.058f),
                            new Vector3(0.04f, 0.04f, 0.022f), 7, 5, "Bronze");
                }
            }
            foreach (float x in new[] { -0.16f, 0.16f })
            {
                b.Cylinder(At(x, 1.20f, -0.75f, 90f, 0f, 0f), 0.028f, 0.028f, 1.50f, 7, "Rope");
                foreach (float z in new[] { -0.77f, 0.77f })
                    b.Cylinder(At(x, 0.12f, z), 0.028f, 0.028f, 1.08f, 7, "Rope");
            }
            b.Box(At(0, 0.82f, -0.79f), new Vector3(0.29f, 0.23f, 0.075f), "Bronze");
            b.Torus(At(0, 0.78f, -0.85f, 90f, 0f, 0f), 0.095f, 0.024f, 12, 6, "Bronze");
        }

        private static void BronzeBell(MeshBuilder b)
        {
            b.Lathe(At(0, 0, 0), P(1.12f, 0.23f, 1.16f, 0.30f, 1.10f, 0.40f, 0.88f, 0.63f,
                0.72f, 1.01f, 0.63f, 1.67f, 0.56f, 1.93f, 0.34f, 2.08f, 0.22f, 2.08f, 0.48f, 1.83f,
                0.55f, 1.65f, 0.62f, 1.0f, 0.78f, 0.59f, 1.01f, 0.34f, 1.03f, 0.23f, 1.12f, 0.23f), 24, "Bronze");
            b.Torus(At(0, 0.41f, 0), 1.073f, 0.035f, 24, 6, "Gold");
            b.Torus(At(0, 0.70f, 0), 0.85f, 0.03f, 24, 6, "Verdigris");
            b.Torus(At(0, 1.48f, 0), 0.67f, 0.027f, 24, 6, "Gold");
            for (int i = 0; i < 12; i++)
            {
                float angle = i * 30f;
                Matrix4x4 ring = At(0, 1.24f, 0, 0, angle, 0);
                b.Box(ring * At(0, 0, 0.71f, 0, 0, 45f), new Vector3(0.13f, 0.13f, 0.03f), "Verdigris");
            }
            b.Cylinder(At(0, 0.21f, 0), 0.07f, 0.07f, 1.29f, 8, "Iron");
            b.Sphere(At(0, 0.27f, 0), new Vector3(0.19f, 0.18f, 0.19f), 12, 7, "Iron");
            b.Torus(At(0, 2.19f, 0, 90f, 0f, 0f), 0.20f, 0.065f, 14, 6, "Bronze");
            foreach (float z in new[] { -0.94f, 0.94f })
                b.Box(At(0, 0.14f, z), new Vector3(2.24f, 0.28f, 0.28f), "WoodWreck");
            foreach (float x in new[] { -0.84f, 0.84f })
                b.Box(At(x, 0.08f, 0), new Vector3(0.25f, 0.16f, 2.24f), "WoodDark");
        }

        private static void GoldenMask(MeshBuilder b)
        {
            b.Box(At(0, 0.06f, 0), new Vector3(0.36f, 0.12f, 0.27f), "Bronze");
            b.Sphere(At(0, 0.32f, 0), new Vector3(0.24f, 0.30f, 0.09f), 14, 8, "Gold");
            foreach (float x in new[] { -0.11f, 0.11f })
            {
                b.Sphere(At(x, 0.39f, 0.082f), new Vector3(0.067f, 0.031f, 0.017f), 9, 5, "StoneDark");
                b.Sphere(At(x, 0.385f, 0.099f), new Vector3(0.022f, 0.023f, 0.011f), 8, 5, "Gem");
            }
            b.Box(At(0, 0.30f, 0.093f, -15f, 0f, 0f), new Vector3(0.047f, 0.12f, 0.055f), "Bronze");
            b.Torus(At(0, 0.58f, 0.004f, 90f, 0f, 0f), 0.175f, 0.025f, 12, 5, "Bronze", 180f);
            b.Sphere(At(0, 0.51f, 0.077f), new Vector3(0.047f, 0.052f, 0.028f), 10, 6, "Gem");
        }

        private static void JeweledIdol(MeshBuilder b)
        {
            b.Lathe(At(0, 0, 0), P(0.22f, 0f, 0.22f, 0.10f, 0.14f, 0.14f, 0.095f, 0.28f,
                0.17f, 0.37f, 0.14f, 0.49f, 0.07f, 0.52f), 12, "Bronze");
            b.Sphere(At(0, 0.58f, 0), new Vector3(0.11f, 0.11f, 0.095f), 12, 7, "Gold");
            b.Torus(At(0, 0.62f, 0), 0.108f, 0.018f, 12, 5, "Gold");
            b.Sphere(At(0, 0.39f, 0.164f), new Vector3(0.061f, 0.078f, 0.046f), 10, 6, "Gem");
            foreach (float x in new[] { -0.083f, 0.083f })
                b.Sphere(At(x, 0.33f, 0.12f), new Vector3(0.028f, 0.033f, 0.025f), 8, 5, "Glyph");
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

        internal static void BuildSedimentModels()
        {
            Save("Station_SieveStand", b => ProcessingStand(b, 0.9f, 0.65f));
            Save("Station_SieveTray", b =>
            {
                OpenTray(b, 0.9f, 0.65f, "Wood", "Steel");
                for (int i = -4; i <= 4; i++)
                    b.Box(At(i * 0.09f, 0.035f, 0), new Vector3(0.012f, 0.025f, 0.59f), "Steel");
            });
            Save("Station_Sluice", b =>
            {
                ProcessingStand(b, 0.88f, 1.74f);
                var ramp = Matrix4x4.TRS(new Vector3(0, 0.96f, 0.16f), Quaternion.Euler(14, 0, 0), Vector3.one);
                b.Box(ramp * At(0, 0, 0), new Vector3(0.62f, 0.08f, 1.25f), "HullBlue");
                for (int side = -1; side <= 1; side += 2)
                    b.Box(ramp * At(side * 0.32f, 0.07f, 0), new Vector3(0.06f, 0.2f, 1.25f), "HullBlue");
                for (int i = -2; i <= 2; i++)
                    b.Box(ramp * At(0, 0.047f, i * 0.18f), new Vector3(0.57f, 0.025f, 0.028f), "Steel");
                b.Box(At(0, 1.08f, -0.54f), new Vector3(0.72f, 0.16f, 0.28f), "HullWhite");
            });
            Save("Station_SluiceBox", b => OpenTray(b, 0.62f, 0.42f, "HullBlue", "Steel"));
            Save("Mineral_Nugget", b =>
                b.Sphere(At(0, 0.045f, 0, 17, 25, 33), new Vector3(0.062f, 0.042f, 0.051f), 5, 2, "HullWhite"));
            Save("Mineral_Gem", b =>
                b.Lathe(At(0, 0, 0), P(0, 0, 0.054f, 0.045f, 0.038f, 0.08f, 0, 0.08f), 6, "HullWhite"));
            Save("Mineral_Coin", b => GoldCoin(b));

            static void Save(string name, Action<MeshBuilder> draw)
            {
                var mesh = new MeshBuilder();
                draw(mesh);
                ModelKit.Save(name, mesh);
            }
        }

        private static void ProcessingStand(MeshBuilder b, float width, float length)
        {
            b.Box(At(0, 0.67f, 0), new Vector3(width, 0.1f, length), "Wood");
            for (int x = -1; x <= 1; x += 2)
                for (int z = -1; z <= 1; z += 2)
                    b.Box(At(x * (width / 2f - 0.075f), 0.34f, z * (length / 2f - 0.075f)),
                        new Vector3(0.1f, 0.68f, 0.1f), "Steel");
        }

        private static void OpenTray(MeshBuilder b, float width, float length, string sides, string bottom)
        {
            b.Box(At(0, 0.01f, 0), new Vector3(width, 0.03f, length), bottom);
            for (int side = -1; side <= 1; side += 2)
            {
                b.Box(At(side * width / 2f, 0.074f, 0), new Vector3(0.045f, 0.14f, length), sides);
                b.Box(At(0, 0.074f, side * length / 2f), new Vector3(width, 0.14f, 0.045f), sides);
            }
        }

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

        private static void OperationSandBank(MeshBuilder b) =>
            b.Lathe(At(0, 0, 0), P(1f, 0f, 0.92f, 0.22f, 0.72f, 0.57f, 0.43f, 0.84f, 0.17f, 0.96f, 0f, 1f),
                10, "BurialSand", radiusScale: (angle, height) =>
                    1f + 0.13f * Mathf.Sin(3f * angle + height) + 0.06f * Mathf.Cos(7f * angle));

        // ----------------------------------------------------------------------------------------- Diver gear

        private static void SonarDevice(MeshBuilder b)
        {
            b.Box(At(0, 0.06f, 0), new Vector3(0.14f, 0.09f, 0.2f), "Iron");
            b.Box(At(0, 0.108f, -0.02f), new Vector3(0.11f, 0.005f, 0.12f), "ScreenBlue");
            b.Lathe(TRS(new Vector3(0, 0.06f, 0.1f), new Vector3(90, 0, 0), Vector3.one), P(0f, 0f, 0.06f, 0.03f, 0.065f, 0.04f), 12, "Steel", twoSided: true);
            b.Cylinder(At(0, 0f, -0.08f), 0.025f, 0.025f, 0.04f, 8, "Rubber");
        }

        internal static void MetalDetector(MeshBuilder b, bool forIcon)
        {
            // The icon shows the exposed shaft joining the back rim of the coil.
            b.Cylinder(At(0f, 0.02f, 0.1f, forIcon ? 93f : 70f), 0.012f, 0.012f, forIcon ? 0.43f : 0.55f, 6, "Steel");
            b.Torus(At(0, 0.0f, 0.62f), 0.1f, 0.015f, 16, 5, "ShopOrange");
            b.Box(At(0, 0.04f, 0.1f), new Vector3(0.07f, 0.05f, 0.1f), "Iron");
            b.Box(At(0, 0.067f, 0.1f), new Vector3(0.05f, 0.004f, 0.06f), "ScreenOrange");
        }

        internal static void Shovel(MeshBuilder b, bool forIcon)
        {
            ToolTube(b, new(0f, 0.035f, forIcon ? -0.19f : 0.055f), 0.023f, forIcon ? 0.65f : 0.56f, "Iron");
            ToolTube(b, new(0f, 0.035f, 0f), 0.034f, 0.16f, "Rubber");
            b.Torus(At(0f, 0.035f, -0.26f), 0.075f, 0.017f, 8, 4, "ShopOrange");
            b.Box(At(0f, 0.035f, -0.314f), new Vector3(0.12f, 0.045f, 0.043f), "Rubber");
            b.Extrude(At(0f, 0.035f, 0.31f, 96f, 0f, 0f),
                P(-0.054f, 0f, 0.054f, 0f, 0.116f, 0.055f, 0.103f, 0.212f, 0.065f, 0.261f,
                    -0.065f, 0.261f, -0.103f, 0.212f, -0.116f, 0.055f), 0.016f, "Steel");
            b.Box(At(0f, 0.047f, 0.404f, 6f, 0f, 0f), new Vector3(0.045f, 0.024f, 0.168f), "Iron");
            b.Box(At(0f, 0.009f, 0.549f, 6f, 0f, 0f), new Vector3(0.13f, 0.023f, 0.025f), "Steel");
        }

        private static void SandPump(MeshBuilder b)
        {
            ToolTube(b, new(0f, 0.102f, -0.075f), 0.101f, 0.31f, "ShopOrange");
            for (int i = 0; i < 5; i++)
                ToolTube(b, new(0f, 0.102f, -0.19f + i * 0.051f), 0.105f, 0.018f, "Iron");
            ToolTube(b, new(0f, 0.102f, 0.19f), 0.042f, 0.26f, "Rubber");
            b.Box(At(0f, 0.102f, 0.36f), new Vector3(0.235f, 0.106f, 0.125f), "Iron");
            foreach (float x in new[] { -0.114f, 0.114f })
                b.Box(At(x, 0.102f, 0.423f), new Vector3(0.025f, 0.108f, 0.054f), "ShopOrange");
            foreach (float y in new[] { 0.055f, 0.151f })
                b.Box(At(0f, y, 0.423f), new Vector3(0.23f, 0.023f, 0.056f), "Steel");
            ToolGrip(b, -0.085f);
            b.Torus(At(0.085f, 0.066f, -0.22f, 0f, 0f, 90f), 0.1f, 0.032f, 10, 6, "Rubber", 235f);
        }

        internal static void BuildEquipmentModels()
        {
            foreach ((string name, Action<MeshBuilder> build) in new (string, Action<MeshBuilder>)[]
            {
                ("Gear_Shovel", b => Shovel(b, forIcon: false)), ("Gear_SandPump", SandPump), ("Gear_VacuumHose", VacuumHose),
                ("Gear_WaterJet", WaterJet),
                ("Gear_Drill", HydraulicDrill), ("Gear_DrillBit", DrillBit), ("Gear_GroundScanner", GroundScanner),
                ("Gear_Magnet", Magnet), ("Gear_Cutter", Cutter), ("Gear_Winch", Winch),
                ("Loot_TowAnchor", TowAnchor)
            })
            {
                var mesh = new MeshBuilder();
                build(mesh);
                ModelKit.Save(name, mesh);
            }
        }

        private static void VacuumHose(MeshBuilder b)
        {
            ToolTube(b, Vector3.zero, 0.051f, 0.24f, "Rubber");
            for (int i = 0; i < 6; i++)
                ToolTube(b, new(0f, 0f, -0.094f + i * 0.036f), 0.058f, 0.016f, "Iron");
        }

        private static void ToolTube(MeshBuilder b, Vector3 position, float radius, float length, string material) =>
            b.Cylinder(TRS(position, new Vector3(90f, 0f, 0f), Vector3.one), radius, radius, length, 8, material);

        private static void ToolGrip(MeshBuilder b, float z) =>
            b.Box(At(0f, -0.022f, z, 19f, 0f, 0f), new Vector3(0.074f, 0.17f, 0.082f), "Rubber");

        private static void WaterJet(MeshBuilder b)
        {
            b.Box(At(0f, 0.078f, 0.04f), new Vector3(0.119f, 0.108f, 0.264f), "TankBlue");
            b.Box(At(0f, 0.131f, 0.007f), new Vector3(0.1f, 0.024f, 0.142f), "Iron");
            ToolGrip(b, -0.025f);
            b.Box(At(0f, 0.006f, 0.059f, -21f, 0f, 0f), new Vector3(0.03f, 0.074f, 0.022f), "SafetyYellow");
            b.Torus(At(0f, -0.01f, 0.052f, 0f, 0f, 90f), 0.052f, 0.009f, 8, 4, "Iron");
            ToolTube(b, new(0f, 0.078f, 0.258f), 0.021f, 0.23f, "Steel");
            ToolTube(b, new(0f, 0.078f, 0.392f), 0.038f, 0.065f, "TankBlue");
            ToolTube(b, new(0f, 0.078f, 0.426f), 0.024f, 0.023f, "Rubber");
            b.Torus(At(0f, -0.145f, -0.112f, 0f, 0f, 90f), 0.099f, 0.019f, 12, 6, "Rubber", 218f);
        }

        private static void HydraulicDrill(MeshBuilder b)
        {
            ToolTube(b, new(0f, 0.075f, 0.054f), 0.101f, 0.302f, "SafetyYellow");
            ToolTube(b, new(0f, 0.075f, 0.212f), 0.078f, 0.09f, "Iron");
            ToolGrip(b, -0.091f);
            b.Box(At(0f, 0.098f, 0.11f), new Vector3(0.34f, 0.037f, 0.045f), "Steel");
            foreach (float x in new[] { -0.155f, 0.155f })
                ToolTube(b, new(x, 0.098f, 0.069f), 0.032f, 0.155f, "Rubber");
            for (int i = 0; i < 4; i++)
                b.Box(At(0f, 0.167f, -0.056f + i * 0.038f), new Vector3(0.09f, 0.015f, 0.016f), "Iron");
        }

        private static void DrillBit(MeshBuilder b)
        {
            ToolTube(b, new(0f, 0f, 0.111f), 0.027f, 0.22f, "Steel");
            for (int i = 0; i < 5; i++)
                b.Box(At(0f, 0f, 0.04f + i * 0.037f, 0f, 0f, i * 40f),
                    new Vector3(0.101f, 0.025f, 0.035f), "Iron");
        }

        private static void GroundScanner(MeshBuilder b)
        {
            b.Box(At(0f, 0.07f, 0.07f), new Vector3(0.17f, 0.082f, 0.27f), "Iron");
            b.Box(At(0f, 0.115f, 0.02f), new Vector3(0.137f, 0.012f, 0.12f), "ScreenBlue");
            b.Box(At(0f, 0.07f, 0.21f), new Vector3(0.22f, 0.061f, 0.043f), "TankBlue");
            ToolGrip(b, -0.033f);
        }

        private static void Magnet(MeshBuilder b)
        {
            ToolTube(b, new(0f, 0.069f, 0.034f), 0.067f, 0.23f, "ShopOrange");
            ToolGrip(b, -0.026f);
            b.Box(At(0f, 0.069f, 0.161f), new Vector3(0.255f, 0.082f, 0.053f), "Iron");
            foreach (float x in new[] { -0.101f, 0.101f })
            {
                b.Box(At(x, 0.069f, 0.233f), new Vector3(0.056f, 0.077f, 0.16f), "Iron");
                b.Box(At(x, 0.069f, 0.314f), new Vector3(0.057f, 0.078f, 0.038f), "Steel");
            }
        }

        private static void Cutter(MeshBuilder b)
        {
            ToolTube(b, new(0f, 0.071f, 0.05f), 0.067f, 0.232f, "SafetyYellow");
            ToolGrip(b, -0.02f);
            ToolTube(b, new(0f, 0.071f, 0.236f), 0.028f, 0.173f, "Steel");
            ToolTube(b, new(0f, 0.071f, 0.321f), 0.042f, 0.04f, "Rubber");
            ToolTube(b, new(0f, 0.071f, 0.357f), 0.017f, 0.056f, "ScreenOrange");
        }

        private static void Winch(MeshBuilder b)
        {
            b.Box(At(0f, 0.052f, 0.064f), new Vector3(0.183f, 0.089f, 0.259f), "TankBlue");
            ToolGrip(b, -0.064f);
            b.Cylinder(At(0f, 0.095f, 0.094f, 0f, 0f, 90f), 0.076f, 0.076f, 0.147f, 10, "Rope");
            foreach (float x in new[] { -0.08f, 0.08f })
                b.Cylinder(At(x, 0.098f, 0.094f, 0f, 0f, 90f), 0.086f, 0.086f, 0.035f, 10, "Iron");
            ToolTube(b, new(0f, 0.097f, 0.225f), 0.038f, 0.079f, "Steel");
        }

        private static void TowAnchor(MeshBuilder b)
        {
            b.Box(At(0f, 0.145f, 0f), new Vector3(0.135f, 0.21f, 1.05f), "Iron");
            b.Box(At(0f, 0.157f, 0.32f), new Vector3(0.79f, 0.13f, 0.115f), "Steel");
            b.Torus(At(0f, 0.145f, 0.62f), 0.14f, 0.037f, 10, 5, "Iron");
            foreach (float side in new[] { -1f, 1f })
            {
                b.Box(At(side * 0.26f, 0.14f, -0.49f, 0f, side * 20f, 0f),
                    new Vector3(0.57f, 0.21f, 0.165f), "Iron");
                b.Extrude(At(side * 0.53f, 0.21f, -0.56f, 88f, 0f, 0f),
                    P(-0.14f, -0.13f, 0.14f, -0.13f, 0f, 0.2f), 0.11f, "Steel");
            }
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

        private static void LiftSocketRing(MeshBuilder b)
        {
            b.Torus(At(0, 0.06f, 0, 90, 0, 0), 0.10f, 0.026f, 12, 5, "Bronze");
            b.Cylinder(At(0, 0.13f, 0), 0.025f, 0.025f, 0.12f, 7, "Rope");
        }

        private static void LiftSocketLatch(MeshBuilder b) =>
            b.Box(At(0, 0.06f, 0), new Vector3(0.13f, 0.13f, 0.065f), "ShopOrange");

        private static void LiftSocketReady(MeshBuilder b) =>
            b.Torus(At(0, 0.06f, 0, 90, 0, 0), 0.133f, 0.011f, 12, 6, "Glyph");

        private static void HeavySalvageBuoy(MeshBuilder b)
        {
            b.Sphere(At(0, 0.05f, 0), new Vector3(0.48f, 0.25f, 0.48f), 12, 8, "ShopOrange");
            b.Cylinder(At(0, 0.11f, 0), 0.028f, 0.028f, 1.1f, 8, "Steel");
            b.Box(At(0.22f, 1.04f, 0), new Vector3(0.44f, 0.28f, 0.035f), "SafetyYellow");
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
