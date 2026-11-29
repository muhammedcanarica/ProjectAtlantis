using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Atlantis.Player.Editor
{
    internal static class CoralGardensGeometry
    {
        private const string WorldFolder = UnderwaterAtmosphereSetup.WorldFolder;
        private const float HalfTerrainSize = 1000f;
        private const float TerrainBaseY = -155f;
        private const float TerrainHeight = 165f;
        internal const float TerrainCeiling = -2f;
        internal const float TerrainSmoothness = 0.14f;
        // Keep the original terrain sample spacing while moving the perimeter past wide camera frusta.
        private const int HeightResolution = 1025;
        private const int LayerResolution = 512;

        internal static Terrain BuildTerrain()
        {
            const string materialPath = WorldFolder + "/CoralGardens_Terrain.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (material == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Terrain/Lit");
                if (shader == null)
                    throw new InvalidOperationException("Missing URP Terrain Lit.");
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, materialPath);
            }

            var layers = new[]
            {
                BuildLayer("Sand", new Color(0.49f, 0.52f, 0.41f), new Color(0.65f, 0.63f, 0.48f), 7f),
                BuildLayer("Stone", new Color(0.14f, 0.19f, 0.20f), new Color(0.34f, 0.41f, 0.39f), 15f),
                BuildLayer("Reef", new Color(0.36f, 0.34f, 0.28f), new Color(0.54f, 0.48f, 0.38f), 19f)
            };
            var heights = new float[HeightResolution, HeightResolution];
            for (int z = 0; z < HeightResolution; z++)
            for (int x = 0; x < HeightResolution; x++)
            {
                float worldX = Coordinate(x, HeightResolution);
                float worldZ = Coordinate(z, HeightResolution);
                heights[z, x] = (SeabedHeight(worldX, worldZ) - TerrainBaseY) / TerrainHeight;
            }

            var colors = new float[LayerResolution, LayerResolution, layers.Length];
            for (int z = 0; z < LayerResolution; z++)
            for (int x = 0; x < LayerResolution; x++)
            {
                float worldX = Coordinate(x, LayerResolution);
                float worldZ = Coordinate(z, LayerResolution);
                float slopeX = SeabedHeight(worldX + 3f, worldZ) - SeabedHeight(worldX - 3f, worldZ);
                float slopeZ = SeabedHeight(worldX, worldZ + 3f) - SeabedHeight(worldX, worldZ - 3f);
                float grade = new Vector2(slopeX, slopeZ).magnitude / 6f;
                float lip = TrenchCoordinate(worldX, worldZ);
                float cliffBand = Smooth(98f, 113f, lip) * (1f - Smooth(161f, 179f, lip));
                float stone = Mathf.Max(Smooth(0.12f, 0.62f, grade), cliffBand * 0.9f);
                float southernRock = Smooth(101f, 112f, -worldZ) * (1f - Smooth(136f, 158f, -worldZ))
                    * (1f - Smooth(104f, 122f, worldX));
                stone = Mathf.Max(stone, southernRock * Mathf.Lerp(0.92f, 1f, Smooth(0.16f, 0.42f, grade)));
                float macro = Mathf.PerlinNoise(worldX * 0.013f + 61f, worldZ * 0.013f + 37f);
                float reef = (1f - stone) * Mathf.Lerp(0.08f, 0.50f, Smooth(0.36f, 0.72f, macro));
                colors[z, x, 0] = 1f - stone - reef;
                colors[z, x, 1] = stone;
                colors[z, x, 2] = reef;
            }

            string path = WorldFolder + "/CoralGardens_Terrain.asset";
            TerrainData data = AssetDatabase.LoadAssetAtPath<TerrainData>(path);
            bool created = data == null;
            if (created)
                data = new TerrainData();
            if (data.heightmapResolution != HeightResolution)
                data.heightmapResolution = HeightResolution;
            data.alphamapResolution = LayerResolution;
            data.baseMapResolution = 512;
            data.size = new Vector3(2f * HalfTerrainSize, TerrainHeight, 2f * HalfTerrainSize);
            data.terrainLayers = layers;
            data.SetHeights(0, 0, heights);
            data.SetAlphamaps(0, 0, colors);
            SaveAsset(data, path, created);

            GameObject floor = Terrain.CreateTerrainGameObject(data);
            floor.name = "Coral Gardens Terrain";
            floor.transform.position = new Vector3(-HalfTerrainSize, TerrainBaseY, -HalfTerrainSize);
            floor.isStatic = true;
            Terrain terrain = floor.GetComponent<Terrain>();
            terrain.materialTemplate = material;
            terrain.drawInstanced = true;
            terrain.heightmapPixelError = 8f;
            terrain.basemapDistance = 135f;
            terrain.shadowCastingMode = ShadowCastingMode.Off;
            return terrain;
        }

        private static float SeabedHeight(float x, float z)
        {
            // A shallow reef gives way to a valley, divided from the outer basin by irregular ridges.
            float shelf = -23f - 4.5f * Smooth(-30f, 70f, z);
            shelf += 7f * Hill(x, z, -37f, -65f, 26f, 26f);
            shelf += 10f * Hill(x, z, -70f, 12f, 27f, 43f);
            shelf += 13f * Hill(x, z, 82f, -37f, 30f, 58f);
            shelf += 5.8f * Hill(x, z, 15f, 0f, 15f, 12f);
            shelf -= 4.5f * Hill(x, z, 10f, 19f, 30f, 17f);
            shelf -= 3.6f * Hill(x, z, 70f, 47f, 31f, 22f);
            shelf -= 3f * Hill(x, z, -6f, -8f, 18f, 56f);

            float radial = Mathf.Max(Mathf.Abs(x) * 0.94f, Mathf.Abs(z));
            float ridge = Smooth(84f, 130f, radial) * (1f - Smooth(157f, 260f, radial));
            float east = Smooth(104f, 123f, x);
            float south = Smooth(104f, 123f, -z);
            float west = Smooth(105f, 125f, -x);
            float ridgeVariation = Mathf.Sin(x * 0.045f + z * 0.031f);
            shelf += ridge * (16f + 7f * ridgeVariation) * (1f - east);
            // The warning band begins at 113 m. Break up the southern and western rim,
            // and let the eastern shelf descend into open water before the boundary.
            shelf += (south * (8f + 4f * ridgeVariation) + west * (5f - 3f * ridgeVariation))
                * (1f - Smooth(130f, 170f, radial)) * (1f - east);
            float eastLip = x + 6f * Mathf.Sin(z * 0.043f);
            shelf -= east * 56f * Smooth(112f, 178f, eastLip);
            float farRim = Smooth(200f, 445f, radial);
            shelf += farRim * (24f + 9f * Mathf.Cos(x * 0.025f - z * 0.017f)) * (1f - east);

            // The shelf breaks on the north side. Wiggle both edges of the trench across the map.
            float lip = TrenchCoordinate(x, z);
            float ledgeDistance = (lip - 102f) / 4.2f;
            shelf += (4.2f + 1.5f * Mathf.Sin(x * 0.071f)) * Mathf.Exp(-0.5f * ledgeDistance * ledgeDistance);
            float trench = Smooth(104f, 163f, lip) * (1f - Smooth(210f, 362f, lip));
            float abyss = -150f + 4f * Mathf.Sin(x * 0.036f);
            const float noiseOffset = 317f;
            float noise = (Mathf.PerlinNoise(x * 0.021f + noiseOffset, z * 0.021f + 97f) - 0.5f) * 3.5f;
            float height = Mathf.Lerp(shelf, abyss, trench) + noise;
            const float ceilingBlend = 8f;
            float shoulder = TerrainCeiling - ceilingBlend;
            if (height > shoulder)
                height = TerrainCeiling - ceilingBlend * Mathf.Exp((shoulder - height) / ceilingBlend);
            return Mathf.Max(height, TerrainBaseY);
        }

        private static float Coordinate(int index, int resolution) =>
            Mathf.Lerp(-HalfTerrainSize, HalfTerrainSize, (float)index / (resolution - 1));

        private static float TrenchCoordinate(float x, float z) =>
            z + 10f * Mathf.Sin(x * 0.023f) + 6f * Mathf.Cos(x * 0.047f);

        private static float Hill(float x, float z, float centerX, float centerZ, float width, float length)
        {
            float dx = (x - centerX) / width;
            float dz = (z - centerZ) / length;
            return Mathf.Exp(-0.5f * (dx * dx + dz * dz));
        }

        private static float Smooth(float start, float end, float value) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, end, value));

        private static TerrainLayer BuildLayer(string name, Color dark, Color light, float tile)
        {
            const int resolution = 64;
            string texturePath = $"{WorldFolder}/CoralGardens_{name}Texture.asset";
            Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
            bool createTexture = texture == null;
            if (createTexture)
                texture = new Texture2D(resolution, resolution, TextureFormat.RGBA32, true);
            else if (texture.width != resolution || texture.height != resolution)
                texture.Reinitialize(resolution, resolution, TextureFormat.RGBA32, true);

            var pixels = new Color32[resolution * resolution];
            for (int y = 0; y < resolution; y++)
            for (int x = 0; x < resolution; x++)
            {
                float u = (x + 0.5f) * 2f * Mathf.PI / resolution;
                float v = (y + 0.5f) * 2f * Mathf.PI / resolution;
                float mottling = 0.48f + 0.12f * Mathf.Sin(u + v * 2f + Mathf.Cos(2f * u)) +
                    0.11f * Mathf.Cos(u * 3f - v * 2f) + 0.15f * Mathf.Sin(u * 11f + v * 13f) *
                    Mathf.Cos(u * 7f - v * 5f);
                Color color = Color.Lerp(dark, light, mottling);
                // URP Terrain Lit reads smoothness from albedo alpha without a mask map; alpha 1 made the seabed a mirror.
                color.a = TerrainSmoothness;
                pixels[y * resolution + x] = color;
            }
            texture.wrapMode = TextureWrapMode.Repeat;
            texture.filterMode = FilterMode.Trilinear;
            texture.SetPixels32(pixels);
            texture.Apply();
            SaveAsset(texture, texturePath, createTexture);

            string layerPath = $"{WorldFolder}/CoralGardens_{name}.terrainlayer";
            TerrainLayer layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(layerPath);
            bool createLayer = layer == null;
            if (createLayer)
                layer = new TerrainLayer();
            layer.diffuseTexture = texture;
            layer.tileSize = Vector2.one * tile;
            layer.smoothness = TerrainSmoothness;
            SaveAsset(layer, layerPath, createLayer);
            return layer;
        }

        internal static Material RockMaterial(string name, Shader lit, Color color, float? smoothness = null)
        {
            string path = $"{WorldFolder}/CoralGardens_{name}.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null)
            {
                if (smoothness.HasValue && !Mathf.Approximately(material.GetFloat("_Smoothness"), smoothness.Value))
                {
                    material.SetFloat("_Smoothness", smoothness.Value);
                    SaveAsset(material, path, false);
                }
                return material;
            }

            material = new Material(lit) { color = color };
            material.SetFloat("_Smoothness", smoothness ?? 0.17f);
            material.enableInstancing = true;
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        internal static void BuildOutcrops(Transform parent, Terrain terrain, Material limestone, Material basalt, Material coral)
        {
            for (int variant = 0; variant < 3; variant++)
                MakeRockMesh(variant);

            // The clusters sit to the sides of the swim lanes and cave entrances.
            var clusters = new (float X, float Z, float Spread, int Count, Material Material)[]
            {
                (-53f, -63f, 8f, 5, coral), (-46f, -37f, 11f, 6, limestone), (-39f, -11f, 7f, 5, basalt),
                (13f, -32f, 10f, 5, coral), (28f, -3f, 10f, 5, limestone), (-15f, 27f, 8f, 5, coral),
                (31f, 45f, 8f, 5, basalt), (92f, 64f, 9f, 6, basalt), (-19f, 93f, 20f, 6, limestone),
                (-68f, 40f, 12f, 5, basalt), (89f, 15f, 12f, 5, basalt)
            };
            var random = new System.Random(217);
            int rock = 0;
            foreach (var cluster in clusters)
            for (int index = 0; index < cluster.Count; index++)
            {
                float angle = (float)random.NextDouble() * Mathf.PI * 2f;
                float radius = cluster.Spread * Mathf.Lerp(0.18f, 1f, (float)random.NextDouble());
                var position = new Vector3(cluster.X + Mathf.Cos(angle) * radius, 0f,
                    cluster.Z + Mathf.Sin(angle) * radius);
                position.y = terrain.transform.position.y + terrain.SampleHeight(position);
                float size = Mathf.Lerp(0.9f, 4f, (float)random.NextDouble());
                BuildRock(parent, $"Outcrop {++rock}", position,
                    new Vector3(size, size * 1.15f, size * 0.83f), angle * Mathf.Rad2Deg, cluster.Material, rock % 3);
            }

            for (int x = -96; x <= 108; x += 12)
            {
                // Leave a clear water lane near the outer refill's northward approach.
                if (x >= 54 && x <= 78)
                    continue;
                float z = 102f - TrenchCoordinate(x, 0f);
                var lip = new Vector3(x, 0f, z);
                lip.y = terrain.transform.position.y + terrain.SampleHeight(lip) - 1f;
                BuildRock(parent, $"Trench Rim {x}", lip, new Vector3(6f, 4.5f, 3.5f),
                    x * 1.7f, basalt, rock++ % 3);

                var spur = new Vector3(x + 3f, 0f, z + 13f);
                spur.y = terrain.transform.position.y + terrain.SampleHeight(spur) - 1.5f;
                BuildRock(parent, $"Trench Spur {x}", spur, new Vector3(5f, 7.5f, 4.2f),
                    -x * 1.1f, basalt, rock++ % 3);
            }

            BuildRock(parent, "Wreck Outcrop", new Vector3(-28f, -23f, -12f),
                new Vector3(5f, 4f, 3f), 28f, basalt, 2);
            Transform pass = new GameObject("Reef Pass").transform;
            pass.SetParent(parent, false);
            pass.SetPositionAndRotation(new Vector3(0f, -17f, 1f), Quaternion.Euler(0f, -90f, 0f));
            BuildShell(pass, "Natural Arch", "ReefArch", limestone, 5.3f, 5.2f,
                new Vector3(-4f, -0.7f, 0.1f), new Vector3(-1f, 0.2f, 0f), new Vector3(2f, 0.4f, -0.2f),
                new Vector3(5f, -0.5f, -0.4f));
        }

        internal static void BuildSouthernRidge(Transform parent, Terrain terrain, Material basalt)
        {
            for (int cluster = 0; cluster < 6; cluster++)
            for (int rock = 0; rock < 3; rock++)
            {
                float x = -99f + cluster * 36f + rock * 7f;
                float z = -120f - rock * 4f + 3f * Mathf.Sin(cluster * 2f);
                var point = new Vector3(x, 0f, z);
                var scale = new Vector3(5f + rock * 1.5f, 4f + (cluster + rock) % 3, 4f + rock);
                float floor = terrain.transform.position.y + terrain.SampleHeight(point);
                point.y = Mathf.Min(floor - 0.5f, TerrainCeiling - scale.y);
                BuildRock(parent, $"Southern Ridge {cluster + 1}.{rock + 1}", point, scale,
                    cluster * 27f + rock * 41f, basalt, (cluster + rock) % 3);
            }
        }

        internal static void BuildDistantSilhouettes(Transform parent, Material basalt)
        {
            var horizon = new GameObject("Distant Ocean Silhouettes").transform;
            horizon.SetParent(parent, false);
            BuildRock(horizon, "Southwest Sea Mount", new Vector3(-204f, -52f, -183f),
                new Vector3(58f, 39f, 30f), 18f, basalt, 2, collidable: false);
            BuildRock(horizon, "South Ridge", new Vector3(-97f, -38f, -184f),
                new Vector3(42f, 33f, 24f), -8f, basalt, 0, collidable: false);
            BuildRock(horizon, "South Tower", new Vector3(-61f, -34f, -202f),
                new Vector3(13f, 29f, 15f), 35f, basalt, 1, collidable: false);
            BuildRock(horizon, "Far Trench Wall", new Vector3(-29f, -91f, 240f),
                new Vector3(77f, 65f, 23f), -8f, basalt, 0, collidable: false);
            BuildRock(horizon, "Far Trench Spire", new Vector3(40f, -94f, 223f),
                new Vector3(23f, 65f, 23f), -32f, basalt, 1, collidable: false);
            BuildRock(horizon, "Outer Trench Ridge", new Vector3(95f, -84f, 281f),
                new Vector3(55f, 55f, 35f), 22f, basalt, 2, collidable: false);
        }

        internal static void BuildRock(Transform parent, string name, Vector3 position, Vector3 scale, float yaw,
            Material material, int variant, bool collidable = true)
        {
            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(RockMeshPath(variant));
            GameObject rock = MeshObject(parent, name, mesh, material, collidable);
            rock.transform.localPosition = position;
            rock.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            rock.transform.localScale = scale;
        }

        private static string RockMeshPath(int variant) => $"{WorldFolder}/CoralGardens_Rock{variant}.asset";

        private static void MakeRockMesh(int variant)
        {
            const int segments = 12;
            const int bands = 6;
            var vertices = new List<Vector3> { new(0f, 0.91f, 0f) };
            var triangles = new List<int>();
            for (int band = 1; band < bands; band++)
            for (int segment = 0; segment < segments; segment++)
            {
                float latitude = band * Mathf.PI / bands;
                float longitude = segment * 2f * Mathf.PI / segments;
                float bend = Mathf.Sin(segment * 7.31f + band * 3.43f + variant * 8.31f);
                float radius = 0.92f + 0.13f * bend;
                vertices.Add(new Vector3(radius * Mathf.Sin(latitude) * Mathf.Cos(longitude) +
                    0.14f * Mathf.Cos(latitude), radius * Mathf.Cos(latitude),
                    radius * Mathf.Sin(latitude) * Mathf.Sin(longitude)));
            }
            vertices.Add(new Vector3(0f, -0.94f, 0f));

            for (int segment = 0; segment < segments; segment++)
            {
                int next = (segment + 1) % segments;
                triangles.AddRange(new[] { 0, 1 + next, 1 + segment });
                for (int band = 0; band < bands - 2; band++)
                {
                    int a = 1 + band * segments + segment;
                    int b = 1 + band * segments + next;
                    Quad(triangles, a, b, b + segments, a + segments);
                }
                int last = 1 + (bands - 2) * segments;
                triangles.AddRange(new[] { vertices.Count - 1, last + segment, last + next });
            }
            SaveMesh(RockMeshPath(variant), vertices, triangles);
        }

        // A thick arch profile follows each authored tunnel. Walls extend below the valley floor.
        internal static Transform BuildShell(Transform parent, string name, string assetName, Material material,
            float width, float crown, params Vector3[] rings)
        {
            const int steps = 16;
            const int stride = steps + 1;
            const float depth = 13f;
            int layerSize = stride * rings.Length;
            var vertices = new List<Vector3>(2 * layerSize);
            var triangles = new List<int>();

            for (int layer = 0; layer < 2; layer++)
            for (int ring = 0; ring < rings.Length; ring++)
            for (int step = 0; step <= steps; step++)
            {
                float angle = step * Mathf.PI / steps;
                float roughness = Mathf.Sin(step * 1.8f + ring * 2.3f) * (layer == 0 ? 0.48f : 0.68f);
                float profile = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(angle)), 0.44f);
                Vector3 offset = new(Mathf.Cos(step * 0.75f + ring) * 0.34f,
                    Mathf.Lerp(-depth, crown + layer * 1.8f, profile) + roughness,
                    Mathf.Cos(angle) * (width + layer * 1.45f + roughness));
                vertices.Add(rings[ring] + offset);
            }

            for (int ring = 0; ring < rings.Length - 1; ring++)
            for (int step = 0; step < steps; step++)
            {
                int inner = ring * stride + step;
                int outer = inner + layerSize;
                Quad(triangles, inner, inner + 1, inner + 1 + stride, inner + stride);
                Quad(triangles, outer, outer + stride, outer + 1 + stride, outer + 1);
            }
            for (int step = 0; step < steps; step++)
            {
                int end = layerSize - stride + step;
                Quad(triangles, step, layerSize + step, layerSize + step + 1, step + 1);
                Quad(triangles, end, end + 1, layerSize + end + 1, layerSize + end);
            }
            for (int ring = 0; ring < rings.Length - 1; ring++)
            {
                int left = ring * stride;
                int right = left + steps;
                Quad(triangles, left, left + stride, layerSize + left + stride, layerSize + left);
                Quad(triangles, right, layerSize + right, layerSize + right + stride, right + stride);
            }
            Mesh mesh = SaveMesh($"{WorldFolder}/CoralGardens_{assetName}.asset", vertices, triangles);
            return MeshObject(parent, name, mesh, material).transform;
        }

        internal static void CaveLight(Transform parent, Vector3 position, Color color)
        {
            var lamp = new GameObject("Cave Fill").AddComponent<Light>();
            lamp.transform.SetParent(parent, false);
            lamp.transform.localPosition = position;
            lamp.type = LightType.Point;
            lamp.shadows = LightShadows.None;
            lamp.range = 10f;
            lamp.intensity = 1.2f;
            lamp.color = color;
        }

        private static void Quad(List<int> triangles, int a, int b, int c, int d)
        {
            triangles.Add(a);
            triangles.Add(b);
            triangles.Add(c);
            triangles.Add(a);
            triangles.Add(c);
            triangles.Add(d);
        }

        private static GameObject MeshObject(Transform parent, string name, Mesh mesh, Material material,
            bool collidable = true)
        {
            var rock = new GameObject(name);
            rock.transform.SetParent(parent, false);
            rock.isStatic = true;
            rock.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = rock.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            if (collidable)
                rock.AddComponent<MeshCollider>().sharedMesh = mesh;
            return rock;
        }

        private static Mesh SaveMesh(string path, List<Vector3> vertices, List<int> triangles)
        {
            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            bool created = mesh == null;
            if (created)
                mesh = new Mesh();
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            SaveAsset(mesh, path, created);
            return mesh;
        }

        private static void SaveAsset(UnityEngine.Object asset, string path, bool created)
        {
            if (created)
                AssetDatabase.CreateAsset(asset, path);
            else
            {
                EditorUtility.SetDirty(asset);
                AssetDatabase.SaveAssetIfDirty(asset);
            }
        }
    }
}
