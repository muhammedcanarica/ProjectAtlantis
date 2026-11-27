using System;
using UnityEngine;
using static Atlantis.Player.Editor.MeshBuilder;
using static Atlantis.Player.Editor.VisualModels;

namespace Atlantis.Player.Editor
{
    // Merchant wreck: its models, loot layout (hull frame) and dressing. ExpeditionAreaBuilder places the hull
    // (anchor = point of interest, "Hull" child tilted 8°, hull mesh doubles as MeshCollider) and calls in here.
    internal static class MerchantWreckSite
    {
        internal const string HullModel = "Wreck_Merchant";
        internal const float Yaw = 35f;
        private const string BrokenMastModel = "Wreck_BrokenMast";
        private const string CrateFragmentModel = "Wreck_CrateFragment";
        private const string RiggingModel = "Wreck_CargoRigging";
        private const string LadderModel = "Wreck_BrokenLadder";
        private const string RockModel = "Wreck_ImpactRock";
        private const float HoldFloor = 1.35f;
        private const float LowerFloor = 1.84f;
        private const float BowFloor = 2.30f;

        internal static readonly (string name, Action<MeshBuilder> build)[] Recipes =
        {
            (HullModel, MerchantWreck), (BrokenMastModel, BrokenMast), ("Wreck_LeaningMast", LeaningMast), (CrateFragmentModel, CrateFragment),
            (RiggingModel, CargoRigging), (LadderModel, BrokenLadder), (RockModel, ImpactRock),
        };

        // Hull-frame positions (x right, z forward). y = 0: on the seabed below that point; y > 0: exact hull height.
        // Kinds and their order fix the salvage ids (salvage.wreck.<kind>.NN) — keep both.
        internal static readonly (string kind, Vector3 local)[] Loot =
        {
            ("GoldCoin", new(1.18f, HoldFloor + 0.04f, 3.1f)),
            ("GoldCoin", new(-1.7f, HoldFloor + 0.04f, -2.65f)),
            ("GoldCoin", new(0.72f, BowFloor + 0.04f, 9.42f)),
            ("ScrapMetal", new(-1.92f, HoldFloor + 0.07f, -0.15f)),
            ("ScrapMetal", new(-0.5f, LowerFloor + 0.07f, 6.5f)),
            ("TreasureChest", new(0.35f, HoldFloor + 0.10f, -2f)),
            ("TreasureChest", new(-1.38f, HoldFloor + 0.10f, 2.45f)),
            ("ShipPart", new(5.8f, 0f, 1.65f)),
            ("AncientStatue", new(5.65f, 0f, 4.4f)),
            ("BronzeCannon", new(-5.85f, 0f, -3.3f)),
        };

        internal static readonly Vector3 LogPosition = new(0f, 4.40f, -8.15f);

        internal static void Dress(Transform anchor, Transform hull, Terrain terrain)
        {
            // The bow rode up against the rock. Terrain already covers the keel towards the bow.
            GameObject rock = PlaceOnSeabed(RockModel, anchor, hull, terrain, 4.15f, 11.4f, -12f, 1f, -0.18f);
            rock.name = "Impact Rock";
            rock.AddComponent<MeshCollider>().sharedMesh = rock.GetComponent<MeshFilter>().sharedMesh;
            PlaceOnSeabed("Dig_SandMound", anchor, hull, terrain, 2.85f, 8.55f, 42f, 1.75f, -0.12f);
            PlaceOnSeabed("Dig_SandMound", anchor, hull, terrain, -2.85f, 4.85f, 108f, 1.6f, -0.10f);
            PlaceOnSeabed(BrokenMastModel, anchor, hull, terrain, -5.45f, 3.85f, Yaw + 28f, 1f, 0.10f).name = "Broken Mast";
            PlaceOnSeabed("Decor_CoralBranch", anchor, hull, terrain, -3.32f, 6.97f, 25f, 0.86f);
            PlaceOnSeabed("Decor_Seaweed", anchor, hull, terrain, 3.23f, 10.38f, 65f, 0.9f);

            ModelKit.Place(CrateFragmentModel, hull, new(-2.05f, HoldFloor, -3.28f), new(0f, 15f, 0f));
            ModelKit.Place(CrateFragmentModel, hull, new(1.83f, HoldFloor, 3.27f), new(0f, 34f, 0f));
            ModelKit.Place(CrateFragmentModel, hull, new(-0.08f, BowFloor, 9.85f), new(0f, 125f, 0f), 0.75f);
            ModelKit.Place("Decor_Barrel", hull, new(-2.13f, HoldFloor, 0.9f), new(0f, 82f, 0f));
            ModelKit.Place("Decor_Barrel", hull, new(-2.17f, LowerFloor, 5.76f), new(0f, 60f, 0f));
            ModelKit.Place(RiggingModel, hull, new(1.92f, HoldFloor, -2.91f), new(0f, 14f, 0f));
            ModelKit.Place(RiggingModel, hull, new(-2.08f, LowerFloor, 6.91f), new(0f, -12f, 0f), 0.85f);
            ModelKit.Place(LadderModel, hull, new(-1.20f, 1.84f, -1.95f), new(0f, 90f, 0f));
            // The main mast still stands, leaning hard to port: the silhouette that reads from far away.
            GameObject mast = ModelKit.Place("Wreck_LeaningMast", hull, new(-1.95f, 3.28f, 1.75f), new(0f, 0f, 24f));
            mast.name = "Leaning Main Mast";
            mast.isStatic = true;

            var random = new System.Random(2602);
            string[] debris = { "Decor_Plank", CrateFragmentModel, "Decor_Plank", "Decor_Barrel" };
            for (int i = 0; i < 18; i++)
            {
                float x = 6.9f + i * 0.28f + ((float)random.NextDouble() - 0.5f) * 1.6f;
                float z = 7.75f + i * 1.16f + ((float)random.NextDouble() - 0.5f) * 0.75f;
                float yaw = (float)random.NextDouble() * 360f;
                float scale = 0.65f + (float)random.NextDouble() * 0.55f;
                PlaceOnSeabed(debris[i % debris.Length], anchor, hull, terrain, x, z, yaw, scale);
            }
        }

        private static GameObject PlaceOnSeabed(string model, Transform anchor, Transform hull, Terrain terrain,
            float x, float z, float yaw, float scale, float heightOffset = -0.03f)
        {
            Vector3 world = hull.TransformPoint(new Vector3(x, 0f, z));
            world.y = SalvageTestAreaBuilder.Ground(terrain, new Vector2(world.x, world.z)) + heightOffset;
            GameObject prop = ModelKit.Place(model, anchor, anchor.InverseTransformPoint(world), new Vector3(0f, yaw, 0f), scale);
            prop.isStatic = true;
            return prop;
        }

        internal static void MerchantWreck(MeshBuilder b)
        {
            BuildHull(b);
            BuildMainDeck(b);
            BuildForecastle(b);
            BuildCabin(b);
            b.Cylinder(At(-1.95f, 3.28f, 1.75f, 0f, 0f, 24f), 0.21f, 0.14f, 3.35f, 10, "WoodWreck");
            b.Box(At(-2.77f, 5.28f, 1.75f, 0f, 0f, 24f), new Vector3(2f, 0.13f, 0.14f), "WoodDark");
            Moss(b, -2.85f, 3.48f, -4.35f, 0.50f);
            Moss(b, -1.68f, 4.58f, 7.1f, 0.56f);
            Moss(b, 2.38f, 2.62f, 10.46f, 0.37f);
            Moss(b, -1.22f, 6.26f, -8.8f, 0.57f);
        }

        private static void BuildHull(MeshBuilder b)
        {
            float[] heights = { 0f, 0.6f, 1.2f, 1.65f, 2.6f, 3.2f };
            float[] amidships = { 2.6f, 3.05f, 3.2f, 3.22f, 3.25f, 3.25f };
            var fore = new (float, float[])[]
            {
                (0f, amidships), (2f, amidships),
                (6f, new[] { 2.3f, 2.85f, 3.05f, 3.10f, 3.17f, 3.2f }),
                (10f, new[] { 1.3f, 1.9f, 2.3f, 2.42f, 2.61f, 2.7f }),
                (12.5f, new[] { 0.3f, 0.6f, 1.0f, 1.14f, 1.38f, 1.5f }),
                (13.6f, new[] { 0.02f, 0.05f, 0.18f, 0.28f, 0.49f, 0.62f })
            };
            b.Hull(At(0, 0, 0), fore, heights, "WoodDark", "WoodWreck", 0.6f,
                twoSided: true, starboardHole: new Rect(0f, 1.2f, 10f, 2f));

            // A half turn lets the same loft cut the cannon port on the port side of the aft section.
            float[] gunPort = { 2.55f, 3.01f, 3.16f, 3.20f, 3.22f, 3.23f };
            var aft = new (float, float[])[]
            {
                (0f, amidships), (2.6f, gunPort), (4f, gunPort),
                (6f, new[] { 2.5f, 2.95f, 3.1f, 3.15f, 3.2f, 3.2f }),
                (10f, new[] { 2.2f, 2.6f, 2.8f, 2.87f, 2.97f, 3.0f })
            };
            b.Hull(At(0, 0, 0, 0, 180f), aft, heights, "WoodDark", "WoodWreck", 0.6f,
                twoSided: true, starboardHole: new Rect(2.6f, 1.65f, 1.4f, 0.95f));
            b.Extrude(At(0, 0, -10f), P(-2.2f, 0f, 2.2f, 0f, 3f, 3.2f, -3f, 3.2f), 0.2f, "WoodWreck");
            b.Extrude(At(0, 0, 13.6f), P(-0.02f, 0f, 0.02f, 0f, 0.62f, 3.2f, -0.62f, 3.2f), 0.16f, "WoodDark");

            b.Box(At(-3.20f, 1.62f, -3.3f), new Vector3(0.22f, 0.14f, 1.57f), "Rust");
            b.Box(At(-3.23f, 2.63f, -3.3f), new Vector3(0.22f, 0.14f, 1.57f), "Rust");
            foreach (float z in new[] { -4f, -2.6f })
                b.Box(At(-3.21f, 2.13f, z), new Vector3(0.22f, 1.06f, 0.15f), "WoodDark");

            // Broken ribs mark the ends of the tear. Its middle remains clear of vertical ribs and crossbeams.
            b.Extrude(At(3.05f, 1.16f, 0.22f), P(-0.12f, 0f, 0.13f, 0f, 0.03f, 0.99f, -0.10f, 0.72f), 0.22f, "WoodDark");
            b.Extrude(At(2.36f, 1.17f, 9.66f), P(-0.14f, 0f, 0.13f, 0f, 0.30f, 0.84f, -0.02f, 0.55f), 0.24f, "WoodWreck");
            for (int i = 0; i < 5; i++)
            {
                float z = 0.7f + 1.76f * i;
                float x = 3.2f - 0.022f * z - 0.007f * z * z;
                b.Box(At(x, 1.11f, z, 9f, -10f), new Vector3(0.19f, 0.21f, 0.51f), "WoodDark");
                b.Box(At(x + 0.1f, 1.11f, z, 8f, -10f), new Vector3(0.06f, 0.22f, 0.21f), "Rust");
            }
        }

        private static void BuildMainDeck(MeshBuilder b)
        {
            b.Box(At(0f, 0.08f, -6.99f), new Vector3(4.46f, 0.16f, 5.94f), "WoodDark");
            b.Box(At(0f, 1.66f, -4.24f), new Vector3(6.28f, 3.24f, 0.2f), "WoodWreck");
            b.Box(At(0f, HoldFloor - 0.08f, 0.16f), new Vector3(5.15f, 0.16f, 8.88f), "WoodDark");
            b.Box(At(0f, 3.38f, -6.88f), new Vector3(6.05f, 0.24f, 6.16f), "Wood");
            for (int side = -1; side <= 1; side += 2)
                b.Box(At(side * 3.06f, 3.48f, -6.96f), new Vector3(0.18f, 0.16f, 6.02f), "WoodDark");

            var random = new System.Random(2603);
            for (int i = 0; i < 17; i++)
            {
                if (i == 6 || i == 13)
                    continue;
                float z = -3.57f + i * 0.43f;
                float end = -1.22f - (float)random.NextDouble() * 0.48f;
                float y = i < 12 ? 3.52f : 3.38f;
                b.Extrude(At(0f, y, z), P(-3.14f, -0.10f, end - 0.11f, -0.10f, end, 0.02f, end - 0.18f, 0.09f, -3.14f, 0.09f),
                    0.405f, i % 3 == 0 ? "WoodWreck" : "Wood");
            }

            // Hatch opening: x -1.1..1.1, z -2.92..-0.68. The deck has collapsed on its starboard side.
            foreach (float x in new[] { -1.20f, 1.20f })
                b.Box(At(x, 3.52f, -1.8f), new Vector3(0.2f, 0.24f, 2.4f), "WoodDark");
            foreach (float z in new[] { -3.02f, -0.58f })
                b.Box(At(0f, 3.52f, z), new Vector3(2.6f, 0.24f, 0.2f), "WoodDark");
            b.Box(At(2.20f, 3.27f, -2.10f, 8f, 0f, 15f), new Vector3(1.84f, 0.18f, 3.2f), "WoodWreck");
            b.Box(At(2.37f, 2.73f, -0.35f, 19f, 12f, 21f), new Vector3(1.34f, 0.16f, 1.08f), "WoodDark");
            foreach (float z in new[] { -2.9f, -1.3f })
            {
                b.Box(At(-1.26f, 3.66f, z), new Vector3(0.24f, 0.06f, 0.19f), "Rust");
                b.Cylinder(At(-1.26f, 3.69f, z), 0.024f, 0.024f, 0.022f, 6, "Rust");
            }
        }

        private static void BuildForecastle(MeshBuilder b)
        {
            // Higher deck keeps the lower hold above the rising seabed. Its bow pocket turns behind a partition.
            b.Box(At(-0.44f, LowerFloor - 0.075f, 6.39f), new Vector3(4.4f, 0.15f, 3.58f), "WoodDark");
            b.Box(At(-0.32f, BowFloor - 0.075f, 9.32f), new Vector3(4.17f, 0.15f, 2.28f), "WoodDark");
            b.Box(At(-0.44f, 4.45f, 7.62f), new Vector3(4.6f, 0.22f, 5.68f), "WoodWreck");
            b.Box(At(1.78f, 3.02f, 7.66f), new Vector3(0.18f, 2.43f, 5.72f), "WoodWreck");
            b.Box(At(-2.66f, 3.73f, 7.66f), new Vector3(0.18f, 1.24f, 5.72f), "WoodWreck");
            b.Box(At(-0.37f, 3.33f, 10.47f), new Vector3(4.30f, 2.05f, 0.18f), "WoodDark");
            // Pocket entrance at z 8.18, x -2.45..-0.36. The coin is behind the starboard half of the wall.
            b.Box(At(0.67f, 3.08f, 8.18f), new Vector3(2.06f, 2.52f, 0.18f), "WoodDark");
            b.Box(At(-2.61f, 3.08f, 8.18f), new Vector3(0.32f, 2.52f, 0.18f), "WoodDark");
            b.Box(At(-0.47f, 4.52f, 4.79f), new Vector3(4.65f, 0.16f, 0.23f), "WoodDark");
            b.Extrude(At(-1.87f, 4.46f, 4.61f), P(-0.66f, -0.09f, 0.61f, -0.09f, 0.69f, 0.04f, 0.32f, 0.13f, -0.66f, 0.13f),
                0.38f, "Wood");
            for (int i = 0; i < 5; i++)
                b.Box(At(-2.04f + i * 0.79f, 4.56f, 7.39f - i * 0.13f), new Vector3(0.58f, 0.05f, 4.95f - i * 0.36f), "Wood");
        }

        private static void BuildCabin(MeshBuilder b)
        {
            // Bow-facing doorway is 2.4 m wide. The stern window has lost its glazing and half its mullion.
            foreach (float side in new[] { -1f, 1f })
            {
                b.Box(At(side * 2.12f, 4.72f, -7.57f), new Vector3(0.20f, 2.44f, 3.78f), "WoodWreck");
                b.Box(At(side * 1.63f, 4.72f, -5.75f), new Vector3(0.86f, 2.44f, 0.18f), "WoodWreck");
                b.Box(At(side * 1.42f, 5.17f, -9.4f), new Vector3(1.55f, 1.55f, 0.22f), "WoodWreck");
            }
            b.Box(At(0f, 3.93f, -9.4f), new Vector3(4.36f, 0.86f, 0.22f), "WoodWreck");
            b.Box(At(0f, 5.75f, -9.4f), new Vector3(1.38f, 0.44f, 0.22f), "WoodWreck");
            b.Box(At(0.13f, 4.55f, -9.4f, 0f, 0f, 18f), new Vector3(0.11f, 0.47f, 0.18f), "WoodDark");
            b.Box(At(0f, 6.10f, -7.62f), new Vector3(4.58f, 0.24f, 3.98f), "WoodDark");

            b.Box(At(0f, 4.28f, -8.27f), new Vector3(1.42f, 0.12f, 0.84f), "Wood");
            foreach (float x in new[] { -0.53f, 0.53f })
                b.Box(At(x, 3.88f, -8.27f), new Vector3(0.13f, 0.76f, 0.61f), "WoodDark");
            foreach (float y in new[] { 4.06f, 4.63f, 5.16f })
                b.Box(At(-1.86f, y, -8.33f), new Vector3(0.48f, 0.10f, 1.15f), "Wood");
            foreach (float z in new[] { -8.87f, -7.79f })
                b.Box(At(-1.86f, 4.32f, z), new Vector3(0.46f, 1.64f, 0.11f), "WoodDark");
        }

        private static void CrateFragment(MeshBuilder b)
        {
            b.Box(At(0f, 0.055f, 0f), new Vector3(0.88f, 0.11f, 0.65f), "WoodWreck");
            b.Box(At(-0.40f, 0.23f, 0f), new Vector3(0.10f, 0.42f, 0.68f), "WoodWreck");
            b.Extrude(At(0f, 0f, 0.31f), P(-0.44f, 0.09f, 0.44f, 0.09f, 0.34f, 0.25f, -0.18f, 0.43f, -0.44f, 0.47f), 0.10f, "Wood");
            b.Box(At(0.18f, 0.27f, -0.11f, 20f, 31f, -30f), new Vector3(0.69f, 0.08f, 0.23f), "WoodDark");
            b.Box(At(-0.42f, 0.21f, 0.30f), new Vector3(0.06f, 0.39f, 0.08f), "Rust");
        }

        private static void CargoRigging(MeshBuilder b)
        {
            b.Sphere(At(0.15f, 0.20f, -0.06f, 0f, 22f), new Vector3(0.36f, 0.22f, 0.30f), 9, 5, "Rope");
            b.Sphere(At(0.32f, 0.20f, -0.32f), new Vector3(0.12f, 0.085f, 0.13f), 8, 4, "Rope");
            b.Torus(At(0.32f, 0.19f, -0.27f, 78f, 0f, -12f), 0.076f, 0.018f, 8, 5, "WoodDark");
            b.Torus(At(-0.33f, 0.055f, 0.15f), 0.25f, 0.036f, 14, 5, "Rope");
            b.Torus(At(-0.35f, 0.106f, 0.14f, -6f, 0f, 8f), 0.19f, 0.035f, 12, 5, "Rope");
        }

        private static void BrokenLadder(MeshBuilder b)
        {
            b.Box(At(-0.39f, 0.82f, 0.04f, -6f, 0f, 4f), new Vector3(0.10f, 1.66f, 0.12f), "WoodDark");
            b.Box(At(0.40f, 1.03f, 0.03f, 4f, 0f, -5f), new Vector3(0.11f, 1.28f, 0.12f), "WoodWreck");
            foreach (float y in new[] { 0.63f, 1.02f, 1.43f })
                b.Box(At(0f, y, 0.01f), new Vector3(0.83f, 0.11f, 0.11f), "WoodWreck");
            b.Box(At(-0.29f, 0.18f, 0.04f, 0f, 0f, -18f), new Vector3(0.29f, 0.11f, 0.10f), "WoodWreck");
        }

        private static void ImpactRock(MeshBuilder b)
        {
            b.Lathe(At(0, 0, 0), P(1.54f, 0f, 1.78f, 0.40f, 1.45f, 1.36f, 0.88f, 2.14f, 0.21f, 2.58f, 0f, 2.56f),
                9, "StoneDark", radiusScale: (angle, height) => 1f + 0.19f * Mathf.Cos(angle * 3f + height) + 0.08f * Mathf.Sin(angle * 5f));
        }

        // Upper main mast continuing the hull's mast stub (pivot at the stub base): ~9 m pole, crow's nest, a yard
        // snapped at one end, sagging rigging and a torn sail strip. Decor only.
        internal static void LeaningMast(MeshBuilder b)
        {
            ModelKit.AddColor("Sailcloth", new Color(0.55f, 0.52f, 0.42f), 0.05f);
            b.Cylinder(At(0, 3.1f, 0), 0.15f, 0.1f, 8.6f, 10, "WoodWreck");
            b.Cylinder(At(0, 8.2f, 0), 0.6f, 0.7f, 0.45f, 12, "WoodDark");
            b.Box(At(-0.9f, 7.0f, 0, 0, 0, 6), new Vector3(3.6f, 0.14f, 0.14f), "WoodDark");
            b.Box(At(1.3f, 6.6f, 0, 0, 0, -38), new Vector3(1.2f, 0.12f, 0.12f), "WoodDark");
            b.Box(At(-1.5f, 5.6f, 0.05f, 0, 0, 10), new Vector3(1.7f, 2.2f, 0.03f), "Sailcloth");
            b.Box(At(-0.5f, 5.9f, 0.05f, 0, 0, -6), new Vector3(0.6f, 1.4f, 0.03f), "Sailcloth");
            foreach (float z in new[] { -1f, 1f })
            {
                b.Cylinder(TRS(new Vector3(0, 8.1f, 0), new Vector3(z * 22f, 0, 0), Vector3.one), 0.025f, 0.025f, -6.2f, 4, "Rope");
                b.Cylinder(TRS(new Vector3(-2.6f, 7.0f, 0), new Vector3(z * 10f, 0, -8f), Vector3.one), 0.02f, 0.02f, -3.2f, 4, "Rope");
            }
            Moss(b, 0, 8.66f, 0, 0.5f);
        }

        internal static void BrokenMast(MeshBuilder b)
        {
            b.Cylinder(TRS(new Vector3(0, 0.18f, -2.5f), new Vector3(90, 0, 0), Vector3.one), 0.17f, 0.13f, 5f, 10, "WoodWreck");
            b.Box(At(0.6f, 0.15f, 0.6f, 0, 70, 0), new Vector3(2.2f, 0.1f, 0.1f), "WoodDark");
            Moss(b, 0, 0.32f, -1f, 0.5f);
        }
    }
}
