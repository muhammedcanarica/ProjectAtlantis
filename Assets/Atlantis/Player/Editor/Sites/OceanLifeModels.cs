using System;
using UnityEngine;
using static Atlantis.Player.Editor.MeshBuilder;
using static Atlantis.Player.Editor.VisualModels;

namespace Atlantis.Player.Editor
{
    internal static class OceanLifeModels
    {
        internal const string AmberFish = "Fish_Amber";
        internal const string BlueFish = "Fish_Blue";
        internal const string SilverFish = "Fish_Silver";
        internal const string TallKelp = "Decor_TallKelp";
        internal const string ReefCoralCluster = "Decor_ReefCoralCluster";
        internal const string ReefRock = "Decor_ReefRock";
        internal const string SandRipple = "Decor_SandRipple";
        internal const string WreckFragment = "Decor_WreckFragment";
        internal const string Shark = "Creature_Shark";
        internal const string SharkTail = "Creature_SharkTail";
        internal const string Manta = "Creature_Manta";
        internal const string MantaLeftWing = "Creature_MantaLeftWing";
        internal const string MantaRightWing = "Creature_MantaRightWing";

        static OceanLifeModels()
        {
            ModelKit.AddColor("FishAmber", new Color(1f, 0.72f, 0.19f), 0.38f, 0f, new Color(0.22f, 0.09f, 0.015f));
            ModelKit.AddColor("FishBlue", new Color(0.42f, 0.86f, 1f), 0.4f, 0f, new Color(0.075f, 0.16f, 0.22f));
            ModelKit.AddColor("FishSilver", new Color(0.82f, 0.91f, 0.96f), 0.5f, 0.1f, new Color(0.10f, 0.13f, 0.15f));
            ModelKit.AddColor("SharkSlate", new Color(0.27f, 0.38f, 0.44f), 0.25f);
            ModelKit.AddColor("CreatureBelly", new Color(0.68f, 0.74f, 0.73f), 0.24f);
            ModelKit.AddColor("MantaSlate", new Color(0.19f, 0.31f, 0.37f), 0.27f);
            ModelKit.AddColor("KelpOlive", new Color(0.38f, 0.51f, 0.20f), 0.18f);
            ModelKit.AddColor("KelpDeep", new Color(0.19f, 0.34f, 0.15f), 0.16f);
        }

        internal static readonly (string name, Action<MeshBuilder> build)[] Recipes =
        {
            (AmberFish, b => Fish(b, "FishAmber", 0.37f, 0.086f)),
            (BlueFish, b => Fish(b, "FishBlue", 0.375f, 0.072f)),
            (SilverFish, b => Fish(b, "FishSilver", 0.76f, 0.098f)),
            (TallKelp, Kelp), (ReefCoralCluster, CoralCluster), (ReefRock, Rock), (SandRipple, Ripple),
            (WreckFragment, Fragment),
            (Shark, SharkBody), (SharkTail, SharkCaudalFin),
            (Manta, MantaBody), (MantaLeftWing, b => MantaWing(b, -1)), (MantaRightWing, b => MantaWing(b, 1)),
        };

        // A single material per fish keeps each school to one instanced draw.
        private static void Fish(MeshBuilder b, string material, float length, float halfHeight)
        {
            Matrix4x4 scale = Matrix4x4.Scale(new Vector3(length / 0.4f, halfHeight / 0.057f, length / 0.4f));
            b.Lathe(scale * Axes(Vector3.zero, Vector3.right, Vector3.forward, Vector3.down),
                P(0f, -0.112f, 0.021f, -0.095f, 0.057f, 0.015f, 0.045f, 0.091f, 0f, 0.16f), 6, material);
            b.Extrude(scale * Vertical(Vector3.zero), P(-0.24f, -0.080f, -0.086f, 0f, -0.24f, 0.094f), 0.024f, material);
            b.Extrude(scale * Vertical(Vector3.zero), P(-0.077f, 0.026f, 0.055f, 0.035f, -0.028f, 0.087f), 0.016f, material);
        }

        private static void SharkBody(MeshBuilder b)
        {
            Vector2[] profile = P(0f, -1.31f, 0.11f, -1.23f, 0.21f, -0.81f, 0.38f, -0.22f,
                0.43f, 0.42f, 0.32f, 0.97f, 0.18f, 1.30f, 0f, 1.50f);
            TwoToneBody(b, profile, 0.79f, "SharkSlate", 8);
            b.Extrude(Vertical(Vector3.zero), P(-0.54f, 0.27f, 0.32f, 0.29f, -0.16f, 1.02f, -0.33f, 0.86f),
                0.10f, "SharkSlate");
            foreach (int side in new[] { -1, 1 })
            {
                b.Extrude(WingPlane(new Vector3(side * 0.30f, -0.16f, 0.15f), side),
                    P(0f, -0.22f, 0.84f, 0.48f, 0.28f, 0.41f, 0f, 0.23f), 0.085f, "SharkSlate");
                b.Sphere(At(side * 0.26f, 0.085f, 1.10f), new Vector3(0.052f, 0.048f, 0.053f), 6, 4, "Paint");
                for (int gill = 0; gill < 3; gill++)
                {
                    float z = 0.51f - gill * 0.087f;
                    b.Box(At(side * (0.413f + gill * 0.004f), -0.04f, z, -18f, 0f, 0f),
                        new Vector3(0.024f, 0.17f, 0.017f), "SharkSlate");
                }
            }
        }

        private static void SharkCaudalFin(MeshBuilder b)
        {
            b.Lathe(Axes(Vector3.zero, Vector3.right, Vector3.forward, Vector3.down),
                P(0.045f, -0.31f, 0.073f, -0.21f, 0.128f, 0.16f), 8, "SharkSlate");
            b.Extrude(Vertical(Vector3.zero), P(-0.62f, 0.66f, -0.37f, -0.09f, -0.13f, -0.06f),
                0.075f, "SharkSlate");
            b.Extrude(Vertical(Vector3.zero), P(-0.59f, -0.46f, -0.16f, 0.04f, -0.37f, 0.055f),
                0.06f, "SharkSlate");
        }

        private static void MantaBody(MeshBuilder b)
        {
            TwoToneBody(b, P(0f, -0.85f, 0.26f, -0.59f, 0.53f, -0.11f, 0.56f, 0.34f,
                0.43f, 0.67f, 0.31f, 0.80f, 0f, 0.85f), 0.43f, "MantaSlate", 8);
            foreach (int side in new[] { -1, 1 })
            {
                var lobe = new Vector3(side * 0.24f, -0.18f, 0.95f);
                b.Lathe(Matrix4x4.TRS(new Vector3(side * 0.33f, -0.055f, 0.64f),
                        Quaternion.FromToRotation(Vector3.up, lobe), Vector3.one),
                    P(0.082f, 0f, 0.087f, 0.14f, 0.054f, 0.36f, 0f, 0.43f), 8, "MantaSlate");
                b.Sphere(At(side * 0.40f, 0.065f, 0.61f), new Vector3(0.045f, 0.033f, 0.053f), 6, 4, "Paint");
            }
            b.Cylinder(Axes(new Vector3(0f, -0.035f, -0.55f), Vector3.right, Vector3.back, Vector3.up),
                0.057f, 0.011f, 1.48f, 6, "MantaSlate");
        }

        private static void MantaWing(MeshBuilder b, int side)
        {
            // Taper the chord along the span and sweep it aft. The upper section has the deeper camber.
            Vector2[] chord = P(0.49f, -0.12f, 0.53f, 0.08f, 0.47f, 0.43f, 0.29f, 0.82f,
                0.14f, 1.08f, 0f, 1.27f);
            Matrix4x4 wing = Axes(new Vector3(0f, 0f, 0.06f), side * Vector3.forward, side * Vector3.right, Vector3.up);
            wing.SetColumn(1, new Vector4(side, 0.035f, -0.32f, 0f));
            b.Lathe(wing * Matrix4x4.Scale(new Vector3(1f, 1f, 0.27f)), chord, 6, "MantaSlate", arcDegrees: 180f);
            b.Lathe(wing * Matrix4x4.Rotate(Quaternion.Euler(0f, 180f, 0f)) * Matrix4x4.Scale(new Vector3(1f, 1f, 0.12f)),
                chord, 6, "CreatureBelly", arcDegrees: 180f);
        }

        private static void TwoToneBody(MeshBuilder b, Vector2[] profile, float flattening, string dorsal, int segments)
        {
            Matrix4x4 frame = Axes(Vector3.zero, Vector3.right, Vector3.forward, Vector3.down);
            Matrix4x4 scale = Matrix4x4.Scale(new Vector3(1f, 1f, flattening));
            b.Lathe(frame * scale, profile, segments, "CreatureBelly", arcDegrees: 180f);
            b.Lathe(frame * Matrix4x4.Rotate(Quaternion.Euler(0f, 180f, 0f)) * scale, profile, segments,
                dorsal, arcDegrees: 180f);
        }

        private static Matrix4x4 Vertical(Vector3 position) =>
            Axes(position, Vector3.forward, Vector3.up, Vector3.left);

        private static Matrix4x4 WingPlane(Vector3 position, int side) =>
            Axes(position, side * Vector3.right, Vector3.back, Vector3.up);

        // Six separately shaped, leafy stems share one mesh and one sway pivot at the seabed.
        private static void Kelp(MeshBuilder b)
        {
            float[] heights = { 7.45f, 5.15f, 6.4f, 7.65f, 4.65f, 5.75f };
            Vector2[] blade = P(0f, 0f, 0.25f, 0.16f, 0.48f, 0.46f, 0.57f, 0.92f, 0.33f, 0.78f, 0.11f, 0.45f);
            for (int i = 0; i < heights.Length; i++)
            {
                float height = heights[i];
                float yaw = i * 72f;
                Vector3 foot = i == 0 ? Vector3.zero : Quaternion.Euler(0f, yaw, 0f) * (Vector3.forward * 0.92f);
                Matrix4x4 stem = TRS(foot, new Vector3(1.5f, yaw, 0f), Vector3.one);
                b.Lathe(stem, P(0.068f, -0.55f, 0.060f, 0f, 0.042f, height * 0.42f,
                    0.023f, height * 0.8f, 0f, height), 6, "KelpDeep");
                for (int leaf = 0; leaf < 7; leaf++)
                {
                    float y = height * (0.19f + leaf * 0.096f);
                    float size = Mathf.Lerp(0.75f, 1f, Mathf.Sin(leaf * Mathf.PI / 7f));
                    Matrix4x4 fan = TRS(Vector3.up * y, new Vector3(0f, i * 37f + leaf * 137.5f, 0f),
                        new Vector3(size, size, 1f));
                    b.Extrude(stem * fan, blade, 0.027f, (i + leaf) % 3 == 0 ? "KelpDeep" : "KelpOlive");
                }
            }
        }

        private static void CoralCluster(MeshBuilder b)
        {
            b.Lathe(At(-0.43f, 0f, 0.13f), P(0.13f, 0f, 0.39f, 0.14f, 0.43f, 0.46f,
                0.29f, 0.72f, 0.12f, 0.80f, 0f, 0.80f), 11, "Coral",
                radiusScale: (angle, height) => 1f + 0.09f * Mathf.Sin(angle * 5f + height * 4f));
            b.Lathe(At(0.31f, 0f, 0.25f), P(0.15f, 0f, 0.35f, 0.15f, 0.36f, 0.40f,
                0.17f, 0.62f, 0f, 0.62f), 10, "CoralOrange");
            b.Cylinder(At(0.14f, 0f, -0.24f), 0.085f, 0.043f, 0.68f, 6, "CoralPurple");
            b.Extrude(At(0.14f, 0.65f, -0.24f, -4f, -24f, 6f), Arc(0.67f, 14f, 166f, 9),
                0.043f, "CoralPurple");
            b.Cylinder(At(0.63f, 0f, -0.03f, 0f, 0f, -13f), 0.066f, 0.03f, 0.59f, 6, "CoralOrange");
            b.Extrude(At(0.76f, 0.55f, -0.04f, 5f, 43f, -13f), Arc(0.48f, 17f, 166f, 8),
                0.036f, "CoralOrange");
        }

        private static void Rock(MeshBuilder b)
        {
            b.Lathe(TRS(Vector3.zero, Vector3.zero, new Vector3(1f, 1f, 0.78f)),
                P(0.48f, 0f, 0.59f, 0.20f, 0.38f, 0.54f, 0.13f, 0.62f, 0f, 0.62f), 7, "StoneDark",
                radiusScale: (angle, height) => 1f + 0.14f * Mathf.Sin(3f * angle + 4f * height));
            Moss(b, 0.17f, 0.52f, 0.10f, 0.22f);
        }

        private static void Ripple(MeshBuilder b) =>
            b.Lathe(TRS(Vector3.zero, Vector3.zero, new Vector3(1f, 1f, 0.47f)),
                P(0.92f, 0f, 0.77f, 0.06f, 0.48f, 0.16f, 0.15f, 0.22f, 0f, 0.22f), 12, "Sand");

        private static void Fragment(MeshBuilder b)
        {
            b.Extrude(At(0f, 0.10f, 0f, -74f), P(-0.14f, -0.7f, 0.22f, -0.62f,
                0.34f, 0.19f, 0.02f, 0.72f, -0.23f, 0.33f), 0.1f, "Iron");
            b.Box(At(0f, 0.18f, -0.08f, 9f, -14f, -12f), new Vector3(0.13f, 0.12f, 1.05f), "RustDark");
        }
    }
}
