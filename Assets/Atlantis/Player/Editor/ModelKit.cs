using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Atlantis.Player.Editor
{
    // Small procedural modelling kit: primitives are appended into one mesh with one submesh per material, then
    // saved as a mesh asset and a prefab. Normals are recalculated, so shared vertices give smooth shading and
    // separate faces (boxes, caps, duplicated profile points) give hard edges. No tangents/UV2 to keep assets small.
    internal sealed class MeshBuilder
    {
        private readonly List<Vector3> vertices = new();
        private readonly List<Vector2> uvs = new();
        private readonly List<List<int>> triangles = new();
        private readonly List<string> materials = new();

        public IReadOnlyList<string> Materials => materials;

        private List<int> Tris(string material)
        {
            int index = materials.IndexOf(material);
            if (index >= 0)
                return triangles[index];
            materials.Add(material);
            triangles.Add(new List<int>());
            return triangles[^1];
        }

        private int Vertex(Matrix4x4 m, Vector3 point, Vector2 uv)
        {
            vertices.Add(m.MultiplyPoint3x4(point));
            uvs.Add(uv);
            return vertices.Count - 1;
        }

        private void Quad(List<int> t, int a, int b, int c, int d, bool twoSided)
        {
            t.Add(a); t.Add(b); t.Add(c);
            t.Add(a); t.Add(c); t.Add(d);
            if (!twoSided)
                return;
            // Back faces need their own vertices so their normals point the other way.
            int[] back = { Duplicate(a), Duplicate(b), Duplicate(c), Duplicate(d) };
            t.Add(back[0]); t.Add(back[2]); t.Add(back[1]);
            t.Add(back[0]); t.Add(back[3]); t.Add(back[2]);
        }

        private int Duplicate(int index)
        {
            vertices.Add(vertices[index]);
            uvs.Add(uvs[index]);
            return vertices.Count - 1;
        }

        public static Matrix4x4 TRS(Vector3 position, Vector3 euler, Vector3 scale) =>
            Matrix4x4.TRS(position, Quaternion.Euler(euler), scale);

        public static Matrix4x4 At(float x, float y, float z, float rx = 0f, float ry = 0f, float rz = 0f) =>
            Matrix4x4.TRS(new Vector3(x, y, z), Quaternion.Euler(rx, ry, rz), Vector3.one);

        public void Box(Matrix4x4 m, Vector3 size, string material)
        {
            List<int> t = Tris(material);
            Vector3 h = size * 0.5f;
            Vector3[] c =
            {
                new(-h.x, -h.y, -h.z), new(h.x, -h.y, -h.z), new(h.x, h.y, -h.z), new(-h.x, h.y, -h.z),
                new(-h.x, -h.y, h.z), new(h.x, -h.y, h.z), new(h.x, h.y, h.z), new(-h.x, h.y, h.z)
            };
            int[][] faces =
            {
                new[] { 0, 3, 2, 1 }, new[] { 5, 6, 7, 4 }, new[] { 4, 7, 3, 0 },
                new[] { 1, 2, 6, 5 }, new[] { 3, 7, 6, 2 }, new[] { 4, 0, 1, 5 }
            };
            foreach (int[] f in faces)
                Quad(t, Vertex(m, c[f[0]], new Vector2(0, 0)), Vertex(m, c[f[1]], new Vector2(0, 1)),
                    Vertex(m, c[f[2]], new Vector2(1, 1)), Vertex(m, c[f[3]], new Vector2(1, 0)), false);
        }

        // Surface of revolution around local Y. Profile points are (radius, height) from bottom to top; repeat a
        // point to get a hard edge. arcDegrees < 360 gives an open shell (e.g. a chest lid).
        public void Lathe(Matrix4x4 m, IReadOnlyList<Vector2> profile, int segments, string material,
            float arcDegrees = 360f, bool twoSided = false, Func<float, float, float> radiusScale = null)
        {
            List<int> t = Tris(material);
            bool closed = Mathf.Approximately(arcDegrees, 360f);
            int columns = closed ? segments : segments + 1;
            int start = vertices.Count;
            for (int row = 0; row < profile.Count; row++)
                for (int column = 0; column < columns; column++)
                {
                    float angle = arcDegrees * Mathf.Deg2Rad * column / segments;
                    float radius = profile[row].x * (radiusScale?.Invoke(angle, profile[row].y) ?? 1f);
                    Vertex(m, new Vector3(Mathf.Cos(angle) * radius, profile[row].y, Mathf.Sin(angle) * radius),
                        new Vector2((float)column / segments, (float)row / Mathf.Max(1, profile.Count - 1)));
                }

            for (int row = 0; row < profile.Count - 1; row++)
                for (int column = 0; column < segments; column++)
                {
                    int next = closed ? (column + 1) % segments : column + 1;
                    int a = start + row * columns + column, b = start + row * columns + next;
                    int c = start + (row + 1) * columns + next, d = start + (row + 1) * columns + column;
                    Quad(t, a, d, c, b, twoSided);
                }
        }

        public void Cylinder(Matrix4x4 m, float bottomRadius, float topRadius, float height, int segments, string material,
            bool caps = true)
        {
            Lathe(m, new[] { new Vector2(bottomRadius, 0f), new Vector2(topRadius, height) }, segments, material);
            if (!caps)
                return;
            Disc(m, bottomRadius, 0f, segments, material, down: true);
            Disc(m, topRadius, height, segments, material, down: false);
        }

        public void Disc(Matrix4x4 m, float radius, float y, int segments, string material, bool down)
        {
            List<int> t = Tris(material);
            int center = Vertex(m, new Vector3(0f, y, 0f), new Vector2(0.5f, 0.5f));
            int first = vertices.Count;
            for (int i = 0; i < segments; i++)
            {
                float angle = Mathf.PI * 2f * i / segments;
                Vertex(m, new Vector3(Mathf.Cos(angle) * radius, y, Mathf.Sin(angle) * radius), Vector2.zero);
            }
            for (int i = 0; i < segments; i++)
            {
                int a = first + i, b = first + (i + 1) % segments;
                if (down) { t.Add(center); t.Add(a); t.Add(b); }
                else { t.Add(center); t.Add(b); t.Add(a); }
            }
        }

        public void Sphere(Matrix4x4 m, Vector3 radii, int segments, int rings, string material)
        {
            var profile = new Vector2[rings + 1];
            for (int i = 0; i <= rings; i++)
            {
                float a = Mathf.PI * i / rings - Mathf.PI * 0.5f;
                profile[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            }
            Lathe(m * Matrix4x4.Scale(radii), profile, segments, material);
        }

        // Ring in the local XZ plane (rotate it to stand up).
        public void Torus(Matrix4x4 m, float major, float minor, int segments, int sides, string material, float arcDegrees = 360f)
        {
            List<int> t = Tris(material);
            bool closed = Mathf.Approximately(arcDegrees, 360f);
            int columns = closed ? segments : segments + 1;
            int start = vertices.Count;
            for (int i = 0; i < columns; i++)
            {
                float u = arcDegrees * Mathf.Deg2Rad * i / segments;
                for (int j = 0; j < sides; j++)
                {
                    float v = Mathf.PI * 2f * j / sides;
                    float r = major + Mathf.Cos(v) * minor;
                    Vertex(m, new Vector3(Mathf.Cos(u) * r, Mathf.Sin(v) * minor, Mathf.Sin(u) * r), Vector2.zero);
                }
            }
            for (int i = 0; i < segments; i++)
                for (int j = 0; j < sides; j++)
                {
                    int ni = closed ? (i + 1) % segments : i + 1, nj = (j + 1) % sides;
                    Quad(t, start + i * sides + j, start + i * sides + nj, start + ni * sides + nj, start + ni * sides + j, false);
                }
        }

        // Extrudes a convex outline (XY plane, counter-clockwise) along local Z by depth, centred on Z.
        public void Extrude(Matrix4x4 m, IReadOnlyList<Vector2> outline, float depth, string material)
        {
            List<int> t = Tris(material);
            float z = depth * 0.5f;
            int n = outline.Count;
            int front = vertices.Count;
            foreach (Vector2 p in outline)
                Vertex(m, new Vector3(p.x, p.y, -z), p);
            int back = vertices.Count;
            foreach (Vector2 p in outline)
                Vertex(m, new Vector3(p.x, p.y, z), p);
            for (int i = 1; i < n - 1; i++)
            {
                t.Add(front); t.Add(front + i + 1); t.Add(front + i);
                t.Add(back); t.Add(back + i); t.Add(back + i + 1);
            }
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                Quad(t, Vertex(m, new Vector3(outline[i].x, outline[i].y, -z), Vector2.zero),
                    Vertex(m, new Vector3(outline[j].x, outline[j].y, -z), Vector2.right),
                    Vertex(m, new Vector3(outline[j].x, outline[j].y, z), Vector2.one),
                    Vertex(m, new Vector3(outline[i].x, outline[i].y, z), Vector2.up), false);
            }
        }

        // Boat hull skin lofted through cross-sections along Z. Each section gives half-widths at a set of heights
        // (keel to sheer); faces inside `hole` (z, y ranges on the +X side) are left out for broken wrecks.
        public void Hull(Matrix4x4 m, IReadOnlyList<(float z, float[] halfWidths)> sections, float[] heights, string below,
            string above, float waterline, bool twoSided, Rect? starboardHole = null)
        {
            for (int side = -1; side <= 1; side += 2)
                for (int s = 0; s < sections.Count - 1; s++)
                    for (int h = 0; h < heights.Length - 1; h++)
                    {
                        float z0 = sections[s].z, z1 = sections[s + 1].z, y0 = heights[h], y1 = heights[h + 1];
                        if (side > 0 && starboardHole is Rect hole && hole.Contains(new Vector2((z0 + z1) * 0.5f, (y0 + y1) * 0.5f)))
                            continue;
                        string material = (y0 + y1) * 0.5f < waterline ? below : above;
                        List<int> t = Tris(material);
                        Vector3 a = new(side * sections[s].halfWidths[h], y0, z0);
                        Vector3 b = new(side * sections[s + 1].halfWidths[h], y0, z1);
                        Vector3 c = new(side * sections[s + 1].halfWidths[h + 1], y1, z1);
                        Vector3 d = new(side * sections[s].halfWidths[h + 1], y1, z0);
                        int ia = Vertex(m, a, Vector2.zero), ib = Vertex(m, b, Vector2.right);
                        int ic = Vertex(m, c, Vector2.one), id = Vertex(m, d, Vector2.up);
                        if (side > 0)
                            Quad(t, ia, id, ic, ib, twoSided);
                        else
                            Quad(t, ia, ib, ic, id, twoSided);
                    }
        }

        public Mesh ToMesh(string name)
        {
            var mesh = new Mesh { name = name };
            if (vertices.Count > 65000)
                mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = triangles.Count;
            for (int i = 0; i < triangles.Count; i++)
                mesh.SetTriangles(triangles[i], i);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    internal static class ModelKit
    {
        internal const string ModelFolder = "Assets/Atlantis/Content/Models";
        private const string MeshFolder = ModelFolder + "/Meshes";
        private const string MaterialFolder = ModelFolder + "/Materials";

        // Shared palette: muted, slightly rough surfaces so nothing reads as plastic under the water fog.
        private static readonly Dictionary<string, (Color color, float smoothness, float metallic, Color emission)> Palette = new()
        {
            ["Gold"] = (new Color(0.93f, 0.72f, 0.24f), 0.62f, 0.85f, Color.black),
            ["Bronze"] = (new Color(0.62f, 0.43f, 0.22f), 0.45f, 0.7f, Color.black),
            ["Verdigris"] = (new Color(0.33f, 0.55f, 0.47f), 0.25f, 0.3f, Color.black),
            ["Rust"] = (new Color(0.52f, 0.28f, 0.16f), 0.18f, 0.25f, Color.black),
            ["RustDark"] = (new Color(0.33f, 0.2f, 0.14f), 0.15f, 0.3f, Color.black),
            ["Iron"] = (new Color(0.32f, 0.33f, 0.35f), 0.3f, 0.6f, Color.black),
            ["Steel"] = (new Color(0.55f, 0.58f, 0.6f), 0.4f, 0.55f, Color.black),
            ["Wood"] = (new Color(0.5f, 0.33f, 0.18f), 0.15f, 0f, Color.black),
            ["WoodDark"] = (new Color(0.3f, 0.2f, 0.12f), 0.12f, 0f, Color.black),
            ["WoodWreck"] = (new Color(0.27f, 0.22f, 0.17f), 0.1f, 0f, Color.black),
            ["Stone"] = (new Color(0.72f, 0.69f, 0.6f), 0.12f, 0f, Color.black),
            ["StoneDark"] = (new Color(0.48f, 0.47f, 0.42f), 0.1f, 0f, Color.black),
            ["Marble"] = (new Color(0.84f, 0.82f, 0.76f), 0.3f, 0f, Color.black),
            ["Terracotta"] = (new Color(0.7f, 0.38f, 0.22f), 0.2f, 0f, Color.black),
            ["Paint"] = (new Color(0.12f, 0.1f, 0.08f), 0.2f, 0f, Color.black),
            ["Moss"] = (new Color(0.24f, 0.4f, 0.2f), 0.05f, 0f, Color.black),
            ["Coral"] = (new Color(0.86f, 0.42f, 0.42f), 0.1f, 0f, Color.black),
            ["CoralOrange"] = (new Color(0.92f, 0.56f, 0.25f), 0.1f, 0f, Color.black),
            ["CoralPurple"] = (new Color(0.55f, 0.35f, 0.68f), 0.1f, 0f, Color.black),
            ["Seaweed"] = (new Color(0.22f, 0.45f, 0.22f), 0.15f, 0f, Color.black),
            ["Shell"] = (new Color(0.92f, 0.84f, 0.74f), 0.35f, 0f, Color.black),
            ["Sand"] = (new Color(0.66f, 0.6f, 0.45f), 0.05f, 0f, Color.black),
            ["Leather"] = (new Color(0.33f, 0.2f, 0.12f), 0.2f, 0f, Color.black),
            ["Paper"] = (new Color(0.86f, 0.8f, 0.62f), 0.1f, 0f, Color.black),
            ["CaseYellow"] = (new Color(0.95f, 0.72f, 0.1f), 0.45f, 0f, Color.black),
            ["HullWhite"] = (new Color(0.86f, 0.87f, 0.85f), 0.35f, 0f, Color.black),
            ["HullRed"] = (new Color(0.65f, 0.14f, 0.12f), 0.3f, 0f, Color.black),
            ["HullBlue"] = (new Color(0.15f, 0.27f, 0.45f), 0.3f, 0.1f, Color.black),
            ["Deck"] = (new Color(0.55f, 0.47f, 0.36f), 0.15f, 0f, Color.black),
            ["Rope"] = (new Color(0.7f, 0.6f, 0.4f), 0.05f, 0f, Color.black),
            ["Rubber"] = (new Color(0.1f, 0.1f, 0.11f), 0.25f, 0f, Color.black),
            ["Glass"] = (new Color(0.15f, 0.3f, 0.35f), 0.9f, 0f, new Color(0.03f, 0.08f, 0.1f)),
            ["Balloon"] = (new Color(0.96f, 0.5f, 0.1f), 0.3f, 0f, Color.black),
            ["SafetyYellow"] = (new Color(0.98f, 0.8f, 0.1f), 0.3f, 0f, new Color(0.15f, 0.12f, 0f)),
            ["SafetyBlack"] = (new Color(0.08f, 0.08f, 0.08f), 0.3f, 0f, Color.black),
            ["TankBlue"] = (new Color(0.15f, 0.45f, 0.85f), 0.5f, 0.3f, Color.black),
            ["ShopOrange"] = (new Color(0.95f, 0.45f, 0.08f), 0.4f, 0f, new Color(0.12f, 0.05f, 0f)),
            ["SaleGreen"] = (new Color(0.2f, 0.75f, 0.35f), 0.4f, 0f, new Color(0.02f, 0.1f, 0.03f)),
            ["ScreenGreen"] = (new Color(0.2f, 0.9f, 0.45f), 0.8f, 0f, new Color(0.25f, 1.1f, 0.45f)),
            ["ScreenOrange"] = (new Color(1f, 0.6f, 0.2f), 0.8f, 0f, new Color(1.2f, 0.55f, 0.12f)),
            ["ScreenBlue"] = (new Color(0.3f, 0.7f, 1f), 0.8f, 0f, new Color(0.3f, 0.75f, 1.3f)),
            ["Beacon"] = (new Color(1f, 0.75f, 0.3f), 0.8f, 0f, new Color(2.2f, 1.4f, 0.4f)),
            ["Glyph"] = (new Color(0.3f, 0.9f, 0.9f), 0.6f, 0f, new Color(0.35f, 1.3f, 1.3f)),
            ["Gem"] = (new Color(0.75f, 0.08f, 0.15f), 0.85f, 0f, new Color(0.35f, 0.02f, 0.05f)),
        };

        // Site files add their own colours here (before building) instead of editing the shared palette.
        public static void AddColor(string key, Color color, float smoothness = 0.12f, float metallic = 0f, Color emission = default) =>
            Palette.TryAdd(key, (color, smoothness, metallic, emission));

        public static Material Material(string key)
        {
            EnsureFolder(MaterialFolder);
            string path = $"{MaterialFolder}/Visual_{key}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            (Color color, float smoothness, float metallic, Color emission) = Palette[key];
            bool created = material == null;
            material ??= new Material(Shader.Find("Universal Render Pipeline/Lit"));
            material.color = color;
            material.SetFloat("_Smoothness", smoothness);
            material.SetFloat("_Metallic", metallic);
            material.enableInstancing = true;
            if (emission.maxColorComponent > 0f)
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", emission);
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            if (created)
                AssetDatabase.CreateAsset(material, path);
            else
                EditorUtility.SetDirty(material);
            return material;
        }

        // Soft additive-looking particle material (URP Particles/Unlit, transparent, default particle sprite).
        public static Material FxMaterial(string key, Color color)
        {
            EnsureFolder(MaterialFolder);
            string path = $"{MaterialFolder}/Fx_{key}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool created = material == null;
            material ??= new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            material.SetOverrideTag("RenderType", "Transparent");
            material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetInt("_ZWrite", 0);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            material.SetColor("_BaseColor", color);
            material.SetTexture("_BaseMap", AssetDatabase.GetBuiltinExtraResource<Texture2D>("Default-Particle.psd"));
            if (created)
                AssetDatabase.CreateAsset(material, path);
            else
                EditorUtility.SetDirty(material);
            return material;
        }

        // Saves the mesh and a prefab (MeshFilter + MeshRenderer, no collider); returns the prefab asset.
        public static GameObject Save(string name, MeshBuilder builder)
        {
            EnsureFolder(MeshFolder);
            string meshPath = $"{MeshFolder}/{name}.asset";
            Mesh mesh = builder.ToMesh(name);
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (existing != null)
            {
                existing.Clear();
                EditorUtility.CopySerialized(mesh, existing);
                mesh = existing;
            }
            else
                AssetDatabase.CreateAsset(mesh, meshPath);

            var materials = new Material[builder.Materials.Count];
            for (int i = 0; i < materials.Length; i++)
                materials[i] = Material(builder.Materials[i]);

            var root = new GameObject(name);
            root.AddComponent<MeshFilter>().sharedMesh = mesh;
            root.AddComponent<MeshRenderer>().sharedMaterials = materials;
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{ModelFolder}/{name}.prefab");
            UnityEngine.Object.DestroyImmediate(root);
            return prefab;
        }

        public static GameObject Prefab(string name) =>
            AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelFolder}/{name}.prefab") ??
            throw new InvalidOperationException($"Missing model prefab {name}; run Atlantis/Build Visual Models.");

        // Places a model prefab instance as a child; models have their pivot at the bottom centre.
        public static GameObject Place(string name, Transform parent, Vector3 localPosition, Vector3 localEuler, float scale = 1f)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(Prefab(name), parent);
            instance.transform.localPosition = localPosition;
            instance.transform.localRotation = Quaternion.Euler(localEuler);
            instance.transform.localScale = Vector3.one * scale;
            return instance;
        }

        // A short world-space label (station names). Legacy TextMesh keeps this free of extra packages.
        public static TextMesh Label(Transform parent, string text, Vector3 localPosition, float yaw, Color color, float size = 0.12f)
        {
            var label = new GameObject($"Label {text}");
            label.transform.SetParent(parent, false);
            label.transform.localPosition = localPosition;
            label.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            var mesh = label.AddComponent<TextMesh>();
            mesh.text = text;
            mesh.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            mesh.GetComponent<MeshRenderer>().sharedMaterial = LabelMaterial(mesh.font);
            mesh.fontSize = 64;
            mesh.characterSize = size * 0.1f;
            mesh.anchor = TextAnchor.MiddleCenter;
            mesh.alignment = TextAlignment.Center;
            mesh.color = color;
            label.AddComponent<Atlantis.Presentation.WorldLabel>();
            return mesh;
        }

        // The font's own material draws 3D text with ZTest Always (through hulls and platforms); this copy depth-tests.
        private static Material LabelMaterial(Font font)
        {
            EnsureFolder(MaterialFolder);
            string path = $"{MaterialFolder}/Visual_LabelText.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool created = material == null;
            material ??= new Material(Shader.Find("Atlantis/WorldLabelText"));
            material.shader = Shader.Find("Atlantis/WorldLabelText");
            material.mainTexture = font.material.mainTexture;
            if (created)
                AssetDatabase.CreateAsset(material, path);
            else
                EditorUtility.SetDirty(material);
            return material;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
                return;
            string parent = System.IO.Path.GetDirectoryName(path)!.Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }
    }
}
