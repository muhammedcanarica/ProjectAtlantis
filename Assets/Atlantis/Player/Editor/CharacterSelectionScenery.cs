using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Atlantis.Player.Editor
{
    internal static class CharacterSelectionScenery
    {
        private static readonly Color TealStone = Tint("#23515B");
        private static readonly Color LightStone = Tint("#446E70");
        private static readonly Color ReefStone = Tint("#302A49");
        private static readonly Color KelpRoot = Tint("#123238");
        private static readonly Color KelpTip = Tint("#62C4A4");
        private static readonly Color[] CoralTips =
        {
            Tint("#F38CA9"), Tint("#A995E4"), Tint("#F5A089"), Tint("#C974A5"), Tint("#6EC4C4")
        };

        internal static void Build(Transform stage, bool reef, string path, Material material)
        {
            var mesh = new Sculpture(reef ? 405 : 1901);
            if (reef)
                Reef(mesh);
            else
                Ruins(mesh);

            var generated = mesh.Finish();
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(generated, path);
                existing = generated;
            }
            else
            {
                EditorUtility.CopySerialized(generated, existing);
                Object.DestroyImmediate(generated);
                EditorUtility.SetDirty(existing);
            }

            var garden = new GameObject(reef ? "Coral Garden" : "Sunken Arcade",
                typeof(MeshFilter), typeof(MeshRenderer));
            garden.transform.SetParent(stage, false);
            garden.GetComponent<MeshFilter>().sharedMesh = existing;
            var renderer = garden.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.lightProbeUsage = LightProbeUsage.Off;
        }

        private static void Ruins(Sculpture mesh)
        {
            mesh.Arch(new Vector3(0.69f, -0.1f, -5.2f), 1.04f, 1.45f);
            mesh.Arch(new Vector3(-2.03f, -0.14f, -7.7f), 0.78f, 1.71f);
            mesh.Column(new Vector3(-1.55f, -0.10f, -2.86f), 0.225f, 1.31f, true);
            mesh.Column(new Vector3(1.98f, -0.11f, -3.05f), 0.19f, 1.82f, true);
            mesh.Column(new Vector3(-2.64f, -0.17f, -5.97f), 0.24f, 1.49f, true);
            mesh.Column(new Vector3(2.35f, -0.15f, -5.8f), 0.285f, 2.12f, false);

            for (int i = 0; i < 24; i++)
            {
                float side = i % 2 == 0 ? -1 : 1;
                var root = new Vector3(side * mesh.Between(0.86f, 3.4f), -0.13f, mesh.Between(-7.85f, -0.34f));
                mesh.Stone(root, mesh.Between(0.16f, 0.39f), mesh.Between(0.055f, 0.23f), TealStone);
                if (i % 3 != 0)
                    mesh.Kelp(root, mesh.Between(0.29f, 0.87f));
            }
            mesh.Kelp(new Vector3(1.36f, -0.09f, -0.28f), 0.71f);
            mesh.Kelp(new Vector3(1.50f, -0.06f, -0.48f), 0.92f);
            mesh.Kelp(new Vector3(-1.22f, -0.1f, -1.25f), 0.65f);
            mesh.Coral(new Vector3(-0.93f, -0.12f, -2.10f), 0.40f, Tint("#5A9E9C"));
        }

        private static void Reef(Sculpture mesh)
        {
            for (int i = 0; i < 24; i++)
            {
                float side = i % 2 == 0 ? 1 : -1;
                float z = mesh.Between(-8.9f, -1.25f);
                float x = mesh.Between(1.00f, 3.3f) * side;
                float height = mesh.Between(0.32f, 1.19f) * Mathf.Lerp(0.82f, 1.45f, -z / 8.9f);
                var root = new Vector3(x, -0.13f, z);
                mesh.Stone(root, mesh.Between(0.18f, 0.42f), mesh.Between(0.08f, 0.25f), ReefStone);
                mesh.Coral(root + Vector3.up * 0.055f, height, CoralTips[i % CoralTips.Length]);
            }
            mesh.Coral(new Vector3(-1.54f, -0.08f, -0.51f), 0.91f, CoralTips[0]);
            mesh.Coral(new Vector3(-1.28f, -0.12f, -0.94f), 0.65f, CoralTips[1]);
            mesh.Coral(new Vector3(1.44f, -0.10f, -1.25f), 0.78f, CoralTips[2]);
            mesh.Coral(new Vector3(1.09f, -0.12f, -1.52f), 0.46f, CoralTips[3]);
            mesh.Kelp(new Vector3(-1.28f, -0.12f, -1.48f), 0.59f);
            mesh.Fan(new Vector3(1.47f, -0.1f, -2.68f), 1.15f, CoralTips[3]);
            mesh.Fan(new Vector3(-1.68f, -0.11f, -2.02f), 1.38f, CoralTips[1]);
        }

        private static Color Tint(string hex)
        {
            ColorUtility.TryParseHtmlString(hex, out var color);
            return color.linear;
        }

        private sealed class Sculpture
        {
            private readonly System.Random random;
            private readonly List<Vector3> vertices = new();
            private readonly List<int> triangles = new();
            private readonly List<Color> colors = new();
            private readonly List<Vector2> motion = new();

            internal Sculpture(int seed) => random = new System.Random(seed);

            internal float Between(float minimum, float maximum) => Mathf.Lerp(minimum, maximum, (float)random.NextDouble());

            internal Mesh Finish()
            {
                var mesh = new Mesh { name = "Stage Scenery", indexFormat = IndexFormat.UInt32 };
                mesh.SetVertices(vertices);
                mesh.SetColors(colors);
                mesh.SetUVs(0, motion);
                mesh.SetTriangles(triangles, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            }

            internal void Arch(Vector3 root, float span, float jamb)
            {
                var left = root - Vector3.right * span;
                var right = root + Vector3.right * span;
                Column(left, 0.235f, jamb, false);
                Column(right, 0.235f, jamb, false);
                for (int block = 0; block < 10; block++)
                {
                    var ring = new Vector3[4];
                    float seam = block is 0 or 9 ? 0.01f : Between(0.011f, 0.046f);
                    for (int ringIndex = 0; ringIndex < ring.Length; ringIndex++)
                    {
                        float t = (block + Mathf.Lerp(seam, 1f - seam, ringIndex / 3f)) * Mathf.PI / 10f;
                        ring[ringIndex] = root + new Vector3(Mathf.Cos(t) * span,
                            jamb + Mathf.Sin(t) * span * 0.95f, Mathf.Sin(block * 2.3f) * 0.015f);
                    }
                    Color rock = Color.Lerp(TealStone, LightStone, Between(0.26f, 0.85f));
                    Tube(ring, 0.22f * Between(0.92f, 1.09f), 8, rock, rock * 1.2f, exponent: 0f);
                }
            }

            internal void Column(Vector3 root, float radius, float height, bool broken)
            {
                float tilt = broken ? Between(-0.17f, 0.17f) * height : 0f;
                var foot = new[] { root, root + Vector3.up * 0.095f, root + Vector3.up * 0.16f };
                Tube(foot, radius * 1.25f, 10, TealStone, LightStone, exponent: 0f);
                var path = new Vector3[8];
                for (int level = 0; level < path.Length; level++)
                {
                    float t = (float)level / (path.Length - 1);
                    path[level] = root + new Vector3(t * tilt, Mathf.Lerp(0.12f, height, t), 0);
                }
                Tube(path, radius, 24, TealStone, LightStone, exponent: 0f, ridges: 0.045f);
                if (!broken)
                {
                    Vector3 cap = path[^1];
                    Tube(new[] { cap - Vector3.up * 0.09f, cap, cap + Vector3.up * 0.073f },
                        radius * 1.23f, 10, TealStone, LightStone, exponent: 0f);
                }
            }

            internal void Stone(Vector3 root, float radius, float height, Color fill)
            {
                var rings = new[]
                {
                    root - Vector3.up * 0.035f, root + Vector3.up * (height * 0.25f),
                    root + new Vector3(radius * 0.12f, height * 0.86f, -radius * 0.14f),
                    root + new Vector3(radius * -0.12f, height, 0)
                };
                Tube(rings, radius, 9, fill * 0.72f, fill * 1.45f, exponent: 0.7f, ridges: 0.08f);
            }

            internal void Coral(Vector3 root, float height, Color tip)
            {
                Color baseColor = Color.Lerp(ReefStone, tip, 0.19f);
                float yaw = Between(0f, 2f * Mathf.PI);
                Vector3 axis = new(Mathf.Sin(yaw), 0, Mathf.Cos(yaw));
                Tube(Curve(root, axis * height * 0.22f, height), height * 0.085f, 10,
                    baseColor, tip, tintAmount: 0.21f, rounded: true);
                for (int i = 0; i < 5; i++)
                {
                    float angle = yaw + i * 2.39996f;
                    Vector3 outwards = new(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                    Vector3 origin = root + Vector3.up * height * Between(0.15f, 0.51f);
                    float length = height * Between(0.22f, 0.53f);
                    Vector3 sway = outwards * height * Between(0.20f, 0.45f);
                    Vector3[] branch = Curve(origin, sway, length);
                    Tube(branch, height * Between(0.039f, 0.060f), 9, baseColor, tip, tintAmount: 0.23f, rounded: true);
                    if (i % 2 == 0)
                    {
                        Vector3 fork = branch[6];
                        Tube(Curve(fork, (outwards + axis * 0.6f) * height * 0.16f, length * 0.55f),
                            height * 0.027f, 8, Color.Lerp(baseColor, tip, 0.38f), tip, tintAmount: 0.25f, rounded: true);
                    }
                }
            }

            internal void Fan(Vector3 root, float size, Color tip)
            {
                Color baseColor = Color.Lerp(ReefStone, tip, 0.26f);
                for (int i = -5; i <= 5; i++)
                {
                    float r = i / 5f;
                    Vector3 bend = new(r * size * 0.53f, 0, r * size * 0.12f);
                    float height = size * (0.88f - 0.29f * r * r + Between(-0.05f, 0.07f));
                    var arm = Curve(root + new Vector3(r * 0.015f, 0, 0), bend, height);
                    Tube(arm, size * 0.024f, 7, baseColor, tip, tintAmount: 0.11f, rounded: true);
                    Vector3 fork = arm[6];
                    Tube(Curve(fork, new Vector3(Mathf.Sign(r + 0.1f) * size * 0.15f, 0, 0),
                        height * 0.39f), size * 0.014f, 6, baseColor, tip, tintAmount: 0.13f, rounded: true);
                }
            }

            internal void Kelp(Vector3 root, float height)
            {
                for (int leaf = 0; leaf < 5; leaf++)
                {
                    float side = leaf % 2 == 0 ? 1 : -1;
                    float length = height * Between(0.64f, 1.22f);
                    float bend = length * Between(0.28f, 0.57f) * side;
                    float width = length * Between(0.07f, 0.12f);
                    int start = vertices.Count;
                    for (int row = 0; row < 12; row++)
                    {
                        float t = row / 11f;
                        float leafWidth = width * Mathf.Pow(Mathf.Max(0f, Mathf.Sin(t * Mathf.PI)), 0.83f);
                        Vector3 spine = root + new Vector3(bend * (t * t) + Mathf.Sin(t * 7f) * width * t,
                            length * t, t * t * length * 0.23f + (leaf - 2.2f) * 0.025f);
                        for (int column = -1; column <= 1; column++)
                        {
                            float roll = t * 3.1f + leaf;
                            Vector3 offset = new(leafWidth * column,
                                Mathf.Sin(roll) * column * leafWidth * 0.19f,
                                Mathf.Cos(roll) * column * leafWidth * 0.75f + Mathf.Abs(column) * leafWidth * 0.25f);
                            Color shade = Color.Lerp(KelpRoot, KelpTip, (0.39f + 0.37f * t) * (column == 0 ? 1f : 0.82f));
                            Vertex(spine + offset, shade, 0f, t * t);
                        }
                        if (row == 0)
                            continue;
                        for (int column = 0; column < 2; column++)
                        {
                            int ix = start + row * 3 + column;
                            Quad(ix - 3, ix, ix + 1, ix - 2);
                        }
                    }
                }
            }

            private static Vector3[] Curve(Vector3 start, Vector3 bend, float height)
            {
                var path = new Vector3[13];
                for (int i = 0; i < path.Length; i++)
                {
                    float t = (float)i / (path.Length - 1);
                    path[i] = start + bend * (t * (1.25f - 0.25f * t)) +
                              Vector3.up * (height * Mathf.Pow(t, 1.38f));
                }
                return path;
            }

            private void Tube(Vector3[] path, float radius, int sides, Color begin, Color end,
                float exponent = 0.50f, float tintAmount = 0f, float ridges = 0f, bool rounded = false)
            {
                int start = vertices.Count;
                for (int row = 0; row < path.Length; row++)
                {
                    float t = (float)row / (path.Length - 1);
                    Vector3 direction = path[Mathf.Min(row + 1, path.Length - 1)] - path[Mathf.Max(0, row - 1)];
                    Quaternion pose = Quaternion.FromToRotation(Vector3.up, direction.normalized);
                    float taper = exponent == 0f ? 1 : Mathf.Max(0.024f, Mathf.Pow(1f - t, exponent));
                    if (rounded)
                    {
                        float cap = Mathf.Max(0, (t - 0.89f) / 0.11f);
                        taper = Mathf.Lerp(1f, 0.63f, t) * Mathf.Sqrt(Mathf.Max(0.001f, 1f - cap * cap));
                    }
                    for (int i = 0; i < sides; i++)
                    {
                        float angle = i * 2f * Mathf.PI / sides;
                        float edge = radius * taper * (1f + Mathf.Cos(angle * (sides / 2)) * ridges);
                        Vector3 offset = pose * new Vector3(Mathf.Cos(angle) * edge, 0, Mathf.Sin(angle) * edge);
                        Vertex(path[row] + offset, Color.Lerp(begin, end, Mathf.SmoothStep(0f, 1f, t)),
                            tintAmount * t * t, 0f);
                        if (row == 0)
                            continue;
                        int next = (i + 1) % sides;
                        Quad(start + (row - 1) * sides + i, start + row * sides + i,
                            start + row * sides + next, start + (row - 1) * sides + next);
                    }
                }
                for (int i = 1; i < sides - 1; i++)
                {
                    int last = start + (path.Length - 1) * sides;
                    triangles.Add(last);
                    triangles.Add(last + i + 1);
                    triangles.Add(last + i);
                }
            }

            private void Vertex(Vector3 position, Color color, float emission, float sway)
            {
                vertices.Add(position);
                colors.Add(new Color(color.r, color.g, color.b, emission));
                motion.Add(new Vector2(sway, 0));
            }

            private void Quad(int a, int b, int c, int d)
            {
                triangles.Add(a);
                triangles.Add(b);
                triangles.Add(c);
                triangles.Add(a);
                triangles.Add(c);
                triangles.Add(d);
            }
        }
    }
}
