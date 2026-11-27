using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Atlantis.Core;
using Atlantis.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;

namespace Atlantis.Player.Editor
{
    // D01 backend decision: the same 200 dig commands drive the chunk-mesh surface (ExcavationSite) and an
    // equivalent pair of 33×33 Unity Terrains. Both read heights from one ExcavationGrid, so only the surface
    // update (mesh + MeshCollider cook vs SetHeightsDelayLOD + SyncHeightmap) is compared. Editor timing.
    public static class ExcavationBackendBenchmark
    {
        public const int Commands = 200;

        [MenuItem("Atlantis/Excavation Backend Benchmark")]
        private static void RunFromMenu() => Debug.Log(Run());

        public static string Run()
        {
            Scene previous = SceneManager.GetActiveScene();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            try
            {
                (float x, float z, float radius, float depth)[] brushes = Brushes();
                Result mesh = MeasureMesh(brushes, out float meshError);
                Result terrain = MeasureTerrain(brushes, out float terrainError);
                return $"[ExcavationBenchmark] commands={Commands} grid=2x1 chunks 33x33 @0.5 m\n" +
                    $"  mesh:    {mesh} maxHeightError={meshError * 1000f:0.0} mm\n" +
                    $"  terrain: {terrain} maxHeightError={terrainError * 1000f:0.0} mm";
            }
            finally
            {
                SceneManager.SetActiveScene(previous);
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        private readonly struct Result
        {
            public readonly double Mean, P95, Max, Total;
            public readonly long Bytes;
            public readonly int Updates;

            public Result(List<double> samples, long bytes)
            {
                samples.Sort();
                Updates = samples.Count;
                Total = samples.Sum();
                Mean = Updates > 0 ? Total / Updates : 0;
                P95 = Updates > 0 ? samples[Math.Min(Updates - 1, (int)(Updates * 0.95))] : 0;
                Max = Updates > 0 ? samples[Updates - 1] : 0;
                Bytes = bytes;
            }

            public override string ToString() =>
                $"updates={Updates} mean={Mean:0.000} ms p95={P95:0.000} ms max={Max:0.000} ms total={Total:0.0} ms gc={Bytes / 1024.0:0.0} KB ({Bytes / Math.Max(1, Updates)} B/update)";
        }

        // Shovel and vacuum strokes mixed, a third of them across the chunk border at x = 16 m.
        private static (float, float, float, float)[] Brushes()
        {
            var random = new System.Random(2026);
            var list = new (float, float, float, float)[Commands];
            for (int i = 0; i < Commands; i++)
            {
                bool shovel = i % 2 == 0;
                float x = i % 3 == 0 ? 16f + (float)(random.NextDouble() - 0.5) * 2f : 2f + (float)random.NextDouble() * 28f;
                float z = 2f + (float)random.NextDouble() * 12f;
                list[i] = shovel ? (x, z, 0.55f, 0.12f) : (x, z, 1.1f, 0.025f);
            }
            return list;
        }

        private static int[] Flat(int count, int value) => Enumerable.Repeat(value, count).ToArray();

        private static ExcavationSite MakeSite()
        {
            const int samples = 65 * 33;
            var go = new GameObject("Benchmark Site");
            ExcavationSite site = go.AddComponent<ExcavationSite>();
            site.Configure("bench", 1, 2, 1, 500, 1600, long.MaxValue, null, Flat(samples, 0), Flat(samples, -3000));
            site.Initialize();
            return site;
        }

        private static Result MeasureMesh((float x, float z, float radius, float depth)[] brushes, out float error)
        {
            ExcavationSite site = MakeSite();
            var samples = new List<double>();
            var watch = new Stopwatch();
            long bytes = 0;
            foreach (var b in brushes)
            {
                site.Dig(new Vector3(b.x, 0f, b.z), b.radius, b.depth);
                long before = GC.GetAllocatedBytesForCurrentThread();
                watch.Restart();
                site.RebuildAll();
                watch.Stop();
                bytes += GC.GetAllocatedBytesForCurrentThread() - before;
                samples.Add(watch.Elapsed.TotalMilliseconds);
            }
            error = MaxError(site.State.Grid, site.transform.position);
            UnityEngine.Object.DestroyImmediate(site.gameObject);
            return new Result(samples, bytes);
        }

        private static Result MeasureTerrain((float x, float z, float radius, float depth)[] brushes, out float error)
        {
            ExcavationSite site = MakeSite();
            // Keep the grid as authority, hide the mesh surface from the comparison.
            foreach (Collider collider in site.GetComponentsInChildren<Collider>())
                collider.enabled = false;
            ExcavationGrid grid = site.State.Grid;
            const float height = 6f, top = 3f; // terrain spans y -3..+3 around the base
            var terrains = new Terrain[2];
            var heights = new float[33, 33];
            for (int c = 0; c < 2; c++)
            {
                var data = new TerrainData { heightmapResolution = 33, size = new Vector3(16f, height, 16f) };
                GameObject go = Terrain.CreateTerrainGameObject(data);
                go.transform.position = new Vector3(c * 16f, -top, 0f);
                terrains[c] = go.GetComponent<Terrain>();
            }
            while (grid.TryTakeDirty(out _, out _)) { }

            var samples = new List<double>();
            var watch = new Stopwatch();
            long bytes = 0;
            foreach (var b in brushes)
            {
                site.State.Dig(site.State.NextCommandId, new DigBrush(b.x, b.z, b.radius, b.depth), site.Stock);
                long before = GC.GetAllocatedBytesForCurrentThread();
                watch.Restart();
                while (grid.TryTakeDirty(out int chunk, out _))
                {
                    for (int z = 0; z < 33; z++)
                    for (int x = 0; x < 33; x++)
                        heights[z, x] = (grid.HeightMm(chunk * 32 + x, z) / 1000f + top) / height;
                    terrains[chunk].terrainData.SetHeightsDelayLOD(0, 0, heights);
                    terrains[chunk].terrainData.SyncHeightmap();
                }
                watch.Stop();
                bytes += GC.GetAllocatedBytesForCurrentThread() - before;
                samples.Add(watch.Elapsed.TotalMilliseconds);
            }
            error = MaxError(grid, Vector3.zero);
            return new Result(samples, bytes);
        }

        // Largest difference between the physics surface (downward raycast) and the authority grid.
        private static float MaxError(ExcavationGrid grid, Vector3 origin)
        {
            Physics.SyncTransforms();
            var random = new System.Random(5);
            float worst = 0f;
            for (int i = 0; i < 400; i++)
            {
                float x = 0.2f + (float)random.NextDouble() * 31.6f, z = 0.2f + (float)random.NextDouble() * 15.6f;
                if (!Physics.Raycast(new Vector3(x, 10f, z) + origin, Vector3.down, out RaycastHit hit, 30f))
                    return float.PositiveInfinity;
                worst = Mathf.Max(worst, Mathf.Abs(hit.point.y - origin.y - grid.SampleHeight(x, z)));
            }
            return worst;
        }
    }
}
