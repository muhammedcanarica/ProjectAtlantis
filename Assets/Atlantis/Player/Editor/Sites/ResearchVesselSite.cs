using System;
using UnityEngine;
using static Atlantis.Player.Editor.MeshBuilder;
using static Atlantis.Player.Editor.VisualModels;

namespace Atlantis.Player.Editor
{
    // Meltem's models and layout in the tilted hull frame. ExpeditionAreaBuilder places the site and its loot.
    internal static class ResearchVesselSite
    {
        internal const string HullModel = "Wreck_Research";
        internal const float Yaw = -60f;
        internal const float Scale = 0.6f;
        private const string FittingsModel = "ResearchVessel_Fittings";
        private const string LabDetailsModel = "ResearchVessel_LabDetails";
        private const string BridgeDetailsModel = "ResearchVessel_BridgeDetails";
        private const string ContainerModel = "ResearchVessel_Container";
        private const string TowfishModel = "ResearchVessel_Towfish";
        private const string DebrisModel = "ResearchVessel_Debris";

        private const float HoldFloor = 1.05f;
        private const float StripeBottom = 1.48f;
        private const float StripeTop = 1.76f;
        private const float Deck = 4.90f;
        private const float LabAft = -3.35f;
        private const float LabFore = 1.45f;
        private const float LabCeiling = 8.75f;
        private const float BridgeFore = 5.75f;
        private const float BridgeCeiling = 9.45f;
        private const float TearAft = -7.65f;
        private const float TearFore = -4.10f;
        private const float HatchPortEdge = 0.25f;
        private const float HalfBeam = 3.25f;
        private const float TableTop = Deck + 1.08f;

        // Keel, hold floor, lower stripe, upper stripe, main deck.
        private static readonly (float z, float[] widths)[] HullSections =
        {
            (-10f, new[] { 2.55f, 2.83f, 2.92f, 2.98f, 3.05f }),
            (TearAft, new[] { 2.73f, 3.03f, 3.10f, 3.14f, HalfBeam }),
            (TearFore, new[] { 2.79f, 3.08f, 3.16f, 3.19f, HalfBeam }),
            (LabAft, new[] { 2.79f, 3.08f, 3.16f, 3.19f, HalfBeam }),
            (3f, new[] { 2.75f, 3.05f, 3.14f, 3.18f, HalfBeam }),
            (7.4f, new[] { 2.18f, 2.57f, 2.68f, 2.76f, 3.03f }),
            (10.65f, new[] { 0.84f, 1.31f, 1.48f, 1.61f, 2.08f }),
            (13f, new[] { 0.08f, 0.18f, 0.29f, 0.40f, 0.76f }),
        };

        internal static readonly (string name, Action<MeshBuilder> build)[] Recipes =
        {
            (HullModel, ResearchWreck), (FittingsModel, Fittings), (LabDetailsModel, LabDetails),
            (BridgeDetailsModel, BridgeDetails), (ContainerModel, Container), (TowfishModel, Towfish),
            (DebrisModel, Debris),
        };

        // Kind, order and count determine the existing salvage.vessel IDs. Positions are unscaled.
        internal static readonly (string kind, Vector3 local)[] Loot =
        {
            ("ScrapMetal", new(0.60f, Deck + 0.14f, 9.35f)),
            ("SmallChest", new(0.25f, HoldFloor + 0.25f, -5.80f)),
        };

        internal static readonly Vector3 RecordPosition = new(-2.02f, TableTop + 0.09f, -0.74f);

        internal static void Dress(Transform anchor, Transform hull, Terrain terrain)
        {
            ModelKit.Place(FittingsModel, hull, Vector3.zero, Vector3.zero);
            ModelKit.Place(LabDetailsModel, hull, Vector3.zero, Vector3.zero);
            ModelKit.Place(BridgeDetailsModel, hull, Vector3.zero, Vector3.zero);

            // The same container shell is lashed to the foredeck and torn loose on the aft port deck.
            PlaceContainer(hull, new(-1.42f, Deck, 7.85f), new(0f, 180f, 0f));
            PlaceContainer(hull, new(-1.08f, Deck + 0.91f, -6.45f), new(0f, 0f, 88f));

            PlaceOnSeabed(TowfishModel, anchor, hull, terrain, 5.1f, -9.6f, Yaw + 128f, 1f);
            var random = new System.Random(2605);
            for (int i = 0; i < 12; i++)
            {
                float x = 5.2f + i * 0.24f + (float)random.NextDouble() * 1.5f;
                float z = -8.5f + i * 0.70f + (float)random.NextDouble() * 0.6f;
                float yaw = (float)random.NextDouble() * 360f;
                float size = 0.55f + (float)random.NextDouble() * 0.55f;
                PlaceOnSeabed(DebrisModel, anchor, hull, terrain, x, z, yaw, size);
            }
        }

        private static void PlaceContainer(Transform hull, Vector3 position, Vector3 euler)
        {
            GameObject prop = ModelKit.Place(ContainerModel, hull, position, euler);
            prop.AddComponent<MeshCollider>().sharedMesh = prop.GetComponent<MeshFilter>().sharedMesh;
        }

        private static void PlaceOnSeabed(string model, Transform anchor, Transform hull, Terrain terrain,
            float x, float z, float yaw, float size)
        {
            Vector3 world = hull.TransformPoint(new Vector3(x, 0f, z));
            world.y = SalvageTestAreaBuilder.Ground(terrain, new Vector2(world.x, world.z)) - 0.04f;
            ModelKit.Place(model, anchor, anchor.InverseTransformPoint(world), new(0f, yaw, 0f), Scale * size).isStatic = true;
        }

        internal static void ResearchWreck(MeshBuilder b)
        {
            BuildHull(b);
            BuildDeckhouse(b);
            BuildFurniture(b);

            // Crumpled, attached deck edges stop short of the clear side breach and drop hatch.
            b.Extrude(At(-0.29f, Deck - 0.34f, -5.75f, 0f, 0f, -31f),
                P(-0.56f, -0.10f, 0.57f, -0.10f, 0.42f, 0.09f, -0.56f, 0.09f), 2.75f, "Steel");
            b.Box(At(2.40f, Deck - 0.48f, -3.93f, 62f, 0f, 9f), new(1.45f, 0.14f, 0.53f), "Steel");

            // Stern A-frame and winch; the legs flank the working deck.
            foreach (float x in new[] { -2.53f, 2.53f })
            {
                b.Box(At(x, Deck + 0.10f, -9.23f), new(0.68f, 0.20f, 0.82f), "Iron");
                Beam(b, new(x, Deck + 0.18f, -9.23f), new(x * 0.53f, Deck + 4.12f, -10.05f), 0.30f, "HullWhite");
            }
            b.Box(At(0f, Deck + 4.1f, -10.05f), new(2.98f, 0.37f, 0.37f), "HullWhite");
            b.Cylinder(At(-0.64f, Deck + 0.54f, -9.26f, 0f, 0f, -90f), 0.47f, 0.47f, 1.28f, 12, "Iron");
        }

        private static void BuildHull(MeshBuilder b)
        {
            var tear = new Rect(TearAft, HoldFloor, TearFore - TearAft, Deck - HoldFloor);
            b.Hull(Matrix4x4.identity, Array.ConvertAll(HullSections, section => (section.z, section.widths[..3])),
                new[] { 0f, HoldFloor, StripeBottom }, "HullRed", "HullRed", StripeBottom, twoSided: true, starboardHole: tear);
            b.Hull(Matrix4x4.identity, Array.ConvertAll(HullSections, section => (section.z, section.widths[2..])),
                new[] { StripeBottom, StripeTop, Deck }, "HullWhite", "HullBlue", StripeTop, twoSided: true, starboardHole: tear);

            float[] heights = { 0f, HoldFloor, StripeBottom, StripeTop, Deck };
            string[] paint = { "HullRed", "HullRed", "HullWhite", "HullBlue" };
            foreach (var (z, widths) in new[] { HullSections[0], HullSections[^1] })
            {
                for (int i = 0; i < paint.Length; i++)
                    b.Extrude(At(0f, 0f, z), P(-widths[i], heights[i], widths[i], heights[i],
                        widths[i + 1], heights[i + 1], -widths[i + 1], heights[i + 1]), 0.16f, paint[i]);
            }

            // The stem follows the loft. The service bay ends at the solid bulkhead beneath the lab.
            for (int i = 0; i < HullSections.Length - 1; i++)
            {
                var (rear, rearWidths) = HullSections[i];
                var (fore, foreWidths) = HullSections[i + 1];
                DeckPanel(b, HoldFloor, rear, fore, -rearWidths[1], -foreWidths[1], rearWidths[1], foreWidths[1], "Iron");
                bool atTear = rear == TearAft;
                DeckPanel(b, Deck, rear, fore, -rearWidths[4], -foreWidths[4],
                    atTear ? HatchPortEdge : rearWidths[4], atTear ? HatchPortEdge : foreWidths[4], "Steel");
            }
            b.Extrude(At(0f, 0f, LabAft), P(-3.08f, HoldFloor, 3.08f, HoldFloor, HalfBeam, Deck, -HalfBeam, Deck),
                0.20f, "Iron");
        }

        private static void DeckPanel(MeshBuilder b, float surface, float rear, float fore,
            float portRear, float portFore, float starboardRear, float starboardFore, string material)
        {
            // Outline in the hull XZ plane. The solid plate's upper face sits at surface.
            Matrix4x4 frame = Axes(new Vector3(0f, surface - 0.10f, 0f), Vector3.right, Vector3.forward, Vector3.down);
            b.Extrude(frame, P(portRear, rear, starboardRear, rear, starboardFore, fore, portFore, fore), 0.20f, material);
        }

        private static void BuildDeckhouse(MeshBuilder b)
        {
            const float sideX = 2.73f;
            foreach (float x in new[] { -sideX, sideX })
            {
                b.Box(At(x, (Deck + LabCeiling) * 0.5f, (LabAft + LabFore) * 0.5f),
                    new(0.22f, LabCeiling - Deck, LabFore - LabAft), "HullWhite");
                b.Box(At(x, (Deck + BridgeCeiling) * 0.5f, (LabFore + BridgeFore) * 0.5f),
                    new(0.22f, BridgeCeiling - Deck, BridgeFore - LabFore), "HullWhite");
            }

            // Aft door, interior bulkhead door and broken forward bridge window: each has a 3.3-unit clear span.
            CabinOpening(b, LabAft, Deck, LabCeiling - 0.16f, LabCeiling);
            CabinOpening(b, LabFore, Deck, LabCeiling - 0.16f, BridgeCeiling);
            CabinOpening(b, BridgeFore, Deck + 0.64f, BridgeCeiling - 0.20f, BridgeCeiling);
            b.Box(At(0f, LabCeiling + 0.12f, (LabAft + LabFore) * 0.5f), new(5.87f, 0.24f, LabFore - LabAft + 0.25f), "Steel");
            b.Box(At(0f, BridgeCeiling + 0.14f, (LabFore + BridgeFore) * 0.5f),
                new(6.04f, 0.28f, BridgeFore - LabFore + 0.50f), "HullWhite");
        }

        private static void CabinOpening(MeshBuilder b, float z, float sill, float lintel, float top)
        {
            foreach (float x in new[] { -2.245f, 2.245f })
                b.Box(At(x, (Deck + top) * 0.5f, z), new(1.19f, top - Deck, 0.22f), "HullWhite");
            if (sill > Deck)
                b.Box(At(0f, (Deck + sill) * 0.5f, z), new(3.30f, sill - Deck, 0.22f), "HullBlue");
            b.Box(At(0f, (lintel + top) * 0.5f, z), new(3.30f, top - lintel, 0.22f), "Steel");
        }

        private static void BuildFurniture(MeshBuilder b)
        {
            const float tableX = -2.10f;
            const float tableZ = -0.88f;
            b.Box(At(tableX, TableTop - 0.07f, tableZ), new(1.02f, 0.14f, 2.67f), "Steel");
            foreach (float end in new[] { tableZ - 1.06f, tableZ + 1.06f })
                b.Box(At(tableX, Deck + 0.48f, end), new(0.79f, 0.96f, 0.12f), "Iron");
            b.Box(At(2.26f, Deck + 1.16f, -1.14f), new(0.69f, 2.32f, 1.46f), "Steel");
            foreach (float side in new[] { -1f, 1f })
            {
                b.Box(At(side * 2.20f, Deck + 0.60f, 4.70f), new(0.89f, 1.20f, 1.60f), "Iron");
                b.Box(ConsoleFrame(side), new(0.93f, 0.22f, 1.55f), "Steel");
            }
        }

        private static void Fittings(MeshBuilder b)
        {
            const float roof = BridgeCeiling + 0.28f;
            b.Cylinder(At(0.65f, roof, 3.10f), 0.30f, 0.22f, 0.43f, 10, "HullBlue");
            Beam(b, new(0.65f, roof + 0.4f, 3.1f), new(0.94f, roof + 2.45f, 3.39f), 0.19f, "Steel");
            b.Extrude(At(0.94f, roof + 2.44f, 3.39f, 0f, 0f, 12f),
                P(-0.13f, -0.16f, 0.13f, -0.17f, 0.10f, 0.18f, -0.13f, 0.12f), 0.16f, "Rust");
            Beam(b, new(0.85f, roof + 1.63f, 3.27f), new(-0.47f, roof + 1.63f, 3.27f), 0.11f, "Steel");
            b.Box(At(-0.53f, roof + 1.78f, 3.27f, 0f, -24f, -12f), new(1.78f, 0.26f, 0.33f), "HullWhite");
            b.Lathe(At(-1.25f, roof + 0.42f, 2.54f, 58f, 0f, -22f), P(0.06f, 0f, 0.23f, 0.08f, 0.53f, 0.30f),
                12, "HullWhite", arcDegrees: 305f, twoSided: true);
            b.Cylinder(At(-1.25f, roof, 2.54f), 0.07f, 0.07f, 0.52f, 8, "Steel");
            Beam(b, new(0.72f, roof + 1.29f, 3.19f), new(1.55f, roof + 1.45f, 3.48f), 0.08f, "Steel");

            // Dead bridge glazing and torn metal stay outside the swimming aperture.
            foreach (float side in new[] { -1f, 1f })
            {
                b.Box(At(side * 2.85f, 7.16f, 3.66f), new(0.035f, 1.04f, 3.84f), "Glass");
                for (int i = 0; i < 3; i++)
                    b.Box(At(side * 2.88f, 7.16f, 2.48f + 1.16f * i), new(0.07f, 1.12f, 0.10f), "HullWhite");
                b.Box(At(side * 2.25f, 7.16f, BridgeFore + 0.13f), new(1.03f, 1.04f, 0.05f), "Glass");
            }
            b.Extrude(At(1.83f, 5.70f, BridgeFore + 0.14f),
                P(-0.16f, -0.13f, 0.29f, -0.13f, 0.20f, 0.38f, 0.03f, 0.20f), 0.05f, "Glass");
            b.Box(At(2.17f, Deck + 1.66f, LabAft - 0.18f, -7f, -16f), new(0.78f, 3.20f, 0.11f), "HullBlue");

            Vector3 pulley = new(0f, Deck + 3.91f, -10.12f);
            b.Cylinder(At(-0.16f, pulley.y, pulley.z, 0f, 0f, -90f), 0.27f, 0.27f, 0.32f, 10, "Iron");
            Vector3 kink = new(0.16f, Deck + 2.86f, -10.45f);
            Vector3 snapped = new(0.47f, Deck + 2.35f, -10.58f);
            Tube(b, pulley, kink, 0.049f, "Iron");
            Tube(b, kink, snapped, 0.043f, "Iron");
            Tube(b, snapped, snapped + new Vector3(0.12f, -0.18f, 0.02f), 0.014f, "Rust");
            Tube(b, snapped, snapped + new Vector3(-0.07f, -0.21f, 0.11f), 0.014f, "Steel");

            for (int i = 0; i < 3; i++)
            {
                float x = -2.91f + i * 0.16f;
                float y = Deck + 0.21f + i * 0.08f;
                Tube(b, new(x, y, -4f), new(x, y, 5.55f), 0.055f, i == 1 ? "Rust" : "Steel");
                Tube(b, new(x, y, 5.55f), new(x, y + 0.36f, 5.74f), 0.055f, "Steel");
                foreach (float z in new[] { -2.87f, 0.35f, 3.0f })
                    b.Box(At(x, y, z), new(0.15f, 0.15f, 0.11f), "Iron");
            }
            b.Torus(At(2.16f, Deck + 0.08f, -8.75f), 0.38f, 0.05f, 16, 5, "Iron", 315f);
            b.Torus(At(2.14f, Deck + 0.16f, -8.74f, 7f, 0f), 0.30f, 0.05f, 14, 5, "Iron", 260f);
            b.Box(At(2.05f, Deck + 0.75f, -8.82f), new(0.68f, 1.50f, 1.02f), "HullBlue");
            b.Box(At(2.05f, Deck + 0.82f, -8.28f), new(0.11f, 0.31f, 0.09f), "Steel");

            RustStreaks(b);
            foreach (float z in new[] { TearAft - 0.17f, TearFore + 0.17f })
                b.Extrude(At(3.20f, Deck - 0.51f, z, 0f, 12f, -17f),
                    P(-0.21f, -0.52f, 0.18f, -0.58f, 0.29f, 0.29f, -0.14f, 0.48f), 0.12f, "Rust");
        }

        private static void RustStreaks(MeshBuilder b)
        {
            var random = new System.Random(607);
            foreach (int side in new[] { -1, 1 })
            {
                for (int section = 0; section < HullSections.Length - 1; section++)
                {
                    var (rear, rearWidths) = HullSections[section];
                    var (fore, foreWidths) = HullSections[section + 1];
                    if (side > 0 && rear == TearAft)
                        continue;

                    for (int i = 0; i < 3; i++)
                    {
                        float along = (i + 0.3f + 0.4f * (float)random.NextDouble()) / 3f;
                        float depth = 0.36f + 1.26f * (float)random.NextDouble();
                        float width = 0.045f + 0.13f * (float)random.NextDouble();
                        float topWidth = Mathf.Lerp(rearWidths[4], foreWidths[4], along);
                        float bandWidth = Mathf.Lerp(rearWidths[3], foreWidths[3], along);
                        Vector3 down = new(side * (bandWidth - topWidth) / (Deck - StripeTop), -1f, 0f);
                        Vector3 alongHull = new(side * (foreWidths[4] - rearWidths[4]) / (fore - rear), 0f, 1f);
                        Vector3 start = new(side * (topWidth + 0.029f), Deck - 0.07f, Mathf.Lerp(rear, fore, along));
                        Matrix4x4 frame = Axes(start, alongHull, down, Vector3.Cross(alongHull, down).normalized);
                        b.Extrude(frame, P(-width, 0f, width, 0.01f, width * 0.45f, depth * 0.52f, -width * 0.18f, depth),
                            0.018f, "Rust");
                    }
                }
            }
        }

        private static void LabDetails(MeshBuilder b)
        {
            foreach (float y in new[] { Deck + 0.57f, Deck + 1.24f, Deck + 1.92f })
            {
                b.Box(At(1.89f, y, -1.14f), new(0.05f, 0.53f, 1.29f), "HullBlue");
                b.Box(At(1.84f, y + 0.15f, -1.14f), new(0.10f, 0.06f, 0.38f), "Iron");
            }

            var random = new System.Random(822);
            foreach (var (px, pz, angle) in new[] { (-2.17f, -1.94f, 27f), (-1.90f, -1.51f, -35f), (-1.94f, 0.16f, 13f) })
            {
                Matrix4x4 paper = At(px, TableTop + 0.014f, pz, 0f, angle);
                b.Box(paper, new(0.43f, 0.024f, 0.50f), "Paper");
                Script(b, paper * At(0f, 0.019f, 0.03f, -90f, 0f), random);
            }
            b.Box(At(-1.78f, Deck + 0.025f, -2.37f, 0f, -29f), new(0.43f, 0.025f, 0.49f), "Paper");
            Matrix4x4 shard = At(-2.23f, TableTop + 0.09f, 0.02f, -90f, 16f);
            b.Extrude(shard, P(-0.22f, -0.20f, 0.20f, -0.15f, 0.25f, 0.06f, 0.08f, 0.23f, -0.20f, 0.17f), 0.15f, "StoneDark");
            Script(b, shard * At(0f, 0f, 0.080f), random);

            // Sketch map on the port bulkhead: north up, survey route from the southeast to the northwest.
            Matrix4x4 map = Axes(new Vector3(-2.58f, Deck + 2.15f, -0.89f), Vector3.back, Vector3.up, Vector3.right);
            b.Box(map, new(2.08f, 1.34f, 0.09f), "Iron");
            b.Box(map * At(0f, 0f, 0.051f), new(1.92f, 1.19f, 0.024f), "Paper");
            for (int i = -1; i <= 1; i++)
            {
                b.Box(map * At(i * 0.46f, 0f, 0.069f), new(0.018f, 1.10f, 0.009f), "Steel");
                b.Box(map * At(0f, i * 0.28f, 0.069f), new(1.81f, 0.018f, 0.009f), "Steel");
            }
            b.Extrude(map * At(0.14f, -0.06f, 0.071f), P(-0.26f, -0.16f, 0.15f, -0.21f, 0.26f, 0.06f, 0.09f, 0.14f, -0.17f, 0.10f),
                0.02f, "HullBlue");
            b.Extrude(map * At(0.72f, 0.32f, 0.072f), P(-0.07f, -0.085f, 0.07f, -0.085f, 0f, 0.12f), 0.02f, "Iron");
            b.Torus(map * At(-0.58f, 0.30f, 0.082f, 90f, 0f), 0.135f, 0.017f, 12, 5, "HullRed");
            Beam(b, map.MultiplyPoint3x4(new(0.65f, -0.34f, 0.092f)), map.MultiplyPoint3x4(new(-0.43f, 0.22f, 0.092f)), 0.027f, "HullRed");
        }

        private static void Script(MeshBuilder b, Matrix4x4 frame, System.Random random)
        {
            // Ink rubbings use the same strokes, half rings and dots as the carved ruins.
            for (int i = 0; i < 3; i++)
            {
                Matrix4x4 mark = frame * At((i - 1) * 0.11f, (float)random.NextDouble() * 0.07f - 0.035f, 0f, 0f, 0f, random.Next(4) * 45f);
                switch (i)
                {
                    case 0: b.Box(mark, new(0.084f, 0.018f, 0.008f), "Iron"); break;
                    case 1: b.Torus(mark * At(0f, 0f, 0f, 90f, 0f), 0.038f, 0.009f, 8, 4, "Iron", 180f); break;
                    default: b.Sphere(mark, new(0.019f, 0.019f, 0.007f), 6, 4, "Iron"); break;
                }
            }
        }

        private static void BridgeDetails(MeshBuilder b)
        {
            foreach (float side in new[] { -1f, 1f })
            {
                Matrix4x4 console = ConsoleFrame(side);
                b.Box(console * At(0f, 0.125f, 0.19f), new(0.79f, 0.06f, 0.62f), "Rubber");
                for (int i = 0; i < 4; i++)
                    b.Box(console * At(-0.28f + i * 0.18f, 0.13f, -0.40f), new(0.09f, 0.064f, 0.07f), "HullWhite");
                if (side > 0f)
                {
                    b.Box(console * At(0.25f, 0.16f, 0.37f), new(0.13f, 0.021f, 0.019f), "ScreenBlue");
                    b.Box(console * At(-0.13f, 0.23f, -0.02f, 21f, 20f, 15f), new(0.45f, 0.032f, 0.48f), "Rubber");
                    Tube(b, new(2.23f, Deck + 1.19f, 4.03f), new(2.38f, Deck + 0.22f, 3.73f), 0.035f, "Iron");
                }
            }
        }

        private static Matrix4x4 ConsoleFrame(float side) =>
            At(side * 2.20f, Deck + 1.30f, 4.60f, side * -12f, side * -16f);

        private static void Container(MeshBuilder b)
        {
            b.Box(At(0f, 0.07f, 0f), new(1.80f, 0.14f, 2.50f), "Iron");
            b.Box(At(0f, 1.91f, 0f), new(1.80f, 0.16f, 2.50f), "HullBlue");
            b.Box(At(0f, 1.0f, -1.18f), new(1.80f, 1.86f, 0.14f), "HullBlue");
            foreach (float side in new[] { -1f, 1f })
            {
                b.Box(At(side * 0.83f, 1f, 0f), new(0.14f, 1.86f, 2.50f), "HullBlue");
                for (int i = 0; i < 7; i++)
                    b.Box(At(side * 0.90f, 1f, -1.04f + i * 0.33f), new(0.08f, 1.67f, 0.12f), "Steel");
                foreach (float end in new[] { -1.18f, 1.18f })
                    b.Box(At(side * 0.84f, 1.01f, end), new(0.18f, 1.99f, 0.17f), "Iron");
            }
            // One door has sheared off; the surviving leaf swings back against its side.
            Matrix4x4 leaf = At(0.79f, 1.01f, 1.20f, 0f, 112f) * At(0.40f, 0f, 0f);
            b.Box(leaf, new(0.80f, 1.71f, 0.13f), "HullBlue");
            b.Box(leaf * At(0.27f, 0f, 0.08f), new(0.054f, 1.43f, 0.06f), "Steel");
            b.Box(At(-0.85f, 0.41f, 1.27f), new(0.16f, 0.27f, 0.09f), "Rust");
            b.Box(At(0f, 1.93f, 1.26f), new(0.54f, 0.075f, 0.035f), "HullWhite");
        }

        private static void Towfish(MeshBuilder b)
        {
            b.Lathe(At(0f, 0.48f, -0.70f, 90f, 0f), P(0.38f, 0f, 0.39f, 0.62f, 0.30f, 1.28f, 0.11f, 1.60f, 0.02f, 1.71f),
                12, "HullWhite", twoSided: true);
            b.Lathe(At(0.53f, 0.43f, -2.05f, 78f, 23f), P(0.06f, 0f, 0.16f, 0.26f, 0.36f, 0.92f),
                10, "HullBlue", twoSided: true);
            b.Extrude(At(0.4f, 0f, -1.61f, -9f, 23f), P(-0.67f, 0.12f, 0.60f, 0.09f, 0.27f, 0.28f, -0.25f, 0.30f),
                0.48f, "HullBlue");
            foreach (float x in new[] { -0.31f, 0.31f })
                b.Box(At(x, 0.46f, -0.01f), new(0.16f, 0.33f, 1.18f), "Iron");
            b.Torus(At(0.04f, 0.88f, 0.11f, 90f, 0f), 0.11f, 0.038f, 10, 5, "Steel");
            Tube(b, new(0.04f, 0.96f, 0.11f), new(0.72f, 0.73f, -0.26f), 0.04f, "Iron");
            Tube(b, new(0.72f, 0.73f, -0.26f), new(1.12f, 0.12f, -0.39f), 0.034f, "Iron");
            b.Torus(At(1.40f, 0.07f, -0.44f), 0.31f, 0.035f, 14, 5, "Iron", 265f);
            foreach (float x in new[] { -0.16f, 0.04f, 0.17f })
                Tube(b, new(x, 0.5f, -0.72f), new(x - 0.12f, 0.42f, -1.12f), 0.032f, "Rust");
        }

        private static void Debris(MeshBuilder b)
        {
            b.Extrude(At(0f, 0.14f, 0f, 62f, 14f, 9f),
                P(-0.58f, -0.42f, 0.43f, -0.31f, 0.54f, 0.09f, 0.15f, 0.43f, -0.39f, 0.22f), 0.11f, "HullBlue");
            b.Box(At(-0.08f, 0.18f, -0.06f, -9f, 29f, 15f), new(0.89f, 0.10f, 0.14f), "Rust");
            b.Box(At(0.65f, 0.18f, 0.27f, 32f, -22f, 21f), new(0.48f, 0.10f, 0.33f), "HullWhite");
        }

        private static void Beam(MeshBuilder b, Vector3 from, Vector3 to, float width, string material)
        {
            Vector3 span = to - from;
            Matrix4x4 frame = Matrix4x4.TRS((from + to) * 0.5f, Quaternion.FromToRotation(Vector3.up, span), Vector3.one);
            b.Box(frame, new(width, span.magnitude, width), material);
        }

        private static void Tube(MeshBuilder b, Vector3 from, Vector3 to, float radius, string material)
        {
            Vector3 span = to - from;
            Matrix4x4 frame = Matrix4x4.TRS(from, Quaternion.FromToRotation(Vector3.up, span), Vector3.one);
            b.Cylinder(frame, radius, radius, span.magnitude, 7, material);
        }
    }
}
