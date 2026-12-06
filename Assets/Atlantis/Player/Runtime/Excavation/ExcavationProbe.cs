using System;
using System.Globalization;
using System.Collections.Generic;
using Atlantis.Core;
using UnityEngine;

namespace Atlantis.Player
{
    internal sealed class ExcavationProbe
    {
        private const double WarmUpSeconds = 3.0;
        private const double CompareSeconds = 10.0;
        private const double SweepSeconds = 10.0;
        private const string SurfaceLootId = "salvage.excavation.surface";
        private const string HardLootId = "salvage.excavation.hard";
        private ExcavationToolDefinition[] comparisonTools;
        private readonly ExcavationToolDefinition[] discoveryTools;
        private readonly Dictionary<string, Bounds> comparisonLoot;
        private static readonly int[] VacuumMarks = { 5, 15, 30 };
        private static readonly int[] ArcadeMarks = { 1, 5, 10, 20 };
        private readonly ExcavationSite site;
        private readonly ExcavationToolDefinition definition;
        private readonly string mode;
        private readonly double duration, interval;
        private readonly bool arcadeProgress, captureProgress, arcadeSweep;
        private readonly Action<ExcavationSite> regionCompleted;
        private readonly (ExcavationLoot Kind, Vector3 Aim, Vector3[] Vertices)[] discoveryTargets;
        private int[] startingHeights;
        private double elapsed, litres, nextUse;
        private int digs, attempts, deposits, nextVacuumMark;
        private int nextArcadeMark, tilesBroken;
        private long grams, minGrams = long.MaxValue, maxGrams, managedBytesAtStart;
        private long carriedGrams, discardedGrams;
        private bool started, reported, arcadeWorkFinished, initialCapturePending;

        public ExcavationToolDefinition Tool => definition;
        public ExcavationSite Site => site;
        public bool RegionProbe => regionCompleted != null;
        public DigOutcome LastDig { get; private set; }
        public Vector3 Point { get; private set; }
        public bool IsPending => !reported;
        public bool DrivesTool => definition != null && !reported;
        public bool Running => started && !reported && !arcadeWorkFinished && elapsed < WarmUpSeconds + duration;
        public int CaptureSeconds => captureProgress
            ? (nextArcadeMark == 0 ? 0 : ArcadeMarks[nextArcadeMark - 1]) : -1;

        public void SetInitialCapturePending(bool pending) => initialCapturePending = captureProgress && pending;

        private ExcavationProbe(ExcavationSite site, ExcavationToolDefinition definition, string mode, double duration, bool capture,
            Action<ExcavationSite> regionCompleted = null)
        {
            this.site = site;
            this.definition = definition;
            this.mode = mode;
            this.regionCompleted = regionCompleted;
            arcadeProgress = site.UsesArcadeMasks && (mode is "shovel" or "vacuum" or "jet" or "drill" ||
                (site.IsOceanPatch && capture && mode is "sweep" or "progress"));
            arcadeSweep = site.UsesArcadeMasks && mode == "sweep" && !RegionProbe;
            captureProgress = arcadeProgress && capture;
            this.duration = captureProgress ? ArcadeMarks[^1] : duration;
            interval = mode == "wide" ? 0.10d : Math.Max(0.01, site.IntervalSeconds(definition));
            if (arcadeProgress || arcadeSweep)
                interval = Math.Round(interval, 5);
            nextUse = mode == "shovel" ? interval * ExcavationTool.ShovelBiteProgress : 0;
            Point = GroundPoint(RegionProbe ? RegionSweepOffset(0f) : mode == "sweep" && site.IsOceanPatch
                ? new Vector3(5f, 0f, 5f) : ToolOffset(definition.kind));
        }

        internal static ExcavationProbe ForRegion(ExcavationSite site, ExcavationToolDefinition vacuum,
            string[] args, string mode, Action<ExcavationSite> completed) =>
            new(site, vacuum, mode, DurationFromArgs(args, SweepSeconds), capture: false, regionCompleted: completed);

        private ExcavationProbe(ExcavationSite site, ExcavationToolDefinition[] tools, bool discovery)
        {
            this.site = site;
            if (discovery)
            {
                mode = "discovery";
                discoveryTools = tools;
                discoveryTargets = new (ExcavationLoot, Vector3, Vector3[])[2];
                Physics.SyncTransforms();
                foreach (var item in UnityEngine.Object.FindObjectsByType<BuriedExcavationObject>(FindObjectsSortMode.None))
                {
                    if (item.Site != site || item.Loot is not (ExcavationLoot.Coin or ExcavationLoot.Chest))
                        continue;
                    MeshFilter model = item.GetComponentInChildren<MeshFilter>();
                    if (model == null || model.sharedMesh == null || !model.sharedMesh.isReadable)
                        continue;
                    Vector3[] vertices = model.sharedMesh.vertices;
                    for (int i = 0; i < vertices.Length; i++)
                        vertices[i] = site.ToLocal(model.transform.TransformPoint(vertices[i]));
                    Vector3 aim = site.ToLocal(item.GetComponent<Collider>().bounds.center);
                    discoveryTargets[item.Loot == ExcavationLoot.Coin ? 0 : 1] = (item.Loot, aim, vertices);
                }
                return;
            }
            mode = site.UsesArcadeMasks ? "progress" : "compare";
            comparisonTools = tools;
            if (site.UsesArcadeMasks)
                return;
            comparisonLoot = new Dictionary<string, Bounds>(StringComparer.Ordinal);
            // Start precedes SaveManager's restore, so trial targets use their authored footprints.
            Physics.SyncTransforms();
            foreach (var item in UnityEngine.Object.FindObjectsByType<BuriedExcavationObject>(FindObjectsSortMode.None))
            {
                string id = item.GetComponent<SalvageObject>().SalvageId;
                if (item.Site == site && (id == SurfaceLootId || id == HardLootId))
                    comparisonLoot.Add(id, item.GetComponent<Collider>().bounds);
            }
        }

        internal bool RefreshComparisonTools(ExcavationToolDefinition[] tools)
        {
            if (comparisonTools == null)
                return false;
            // Keep the comparison footprints captured before the save can remove authored loot.
            comparisonTools = tools;
            return true;
        }

        public static ExcavationProbe FromCommandLine(ExcavationSite site, ExcavationToolDefinition[] tools, string[] args)
        {
            int dig = Array.IndexOf(args, "-atlantisDigProbe");
            if (site == null || dig < 0 || ExcavationTool.RequestsRegionDigProbe(args))
                return null;

            string mode = dig + 1 < args.Length ? args[dig + 1] : string.Empty;
            bool capture = SceneArgument.RequestsCaptureMarks(args);
            if (mode == "discovery" && site.Profile != null && tools.Length > 0)
                return new ExcavationProbe(site, tools, discovery: true);
            if ((mode == "compare" || (mode == "progress" && site.UsesArcadeMasks && (!site.IsOceanPatch || !capture))) &&
                tools.Length > 0)
                return new ExcavationProbe(site, tools, discovery: false);
            ExcavationToolKind? kind = mode switch
            {
                "single" or "shovel" => ExcavationToolKind.Shovel,
                "sweep" or "vacuum" => ExcavationToolKind.Vacuum,
                "progress" when capture && site.IsOceanPatch => ExcavationToolKind.Vacuum,
                "jet" => ExcavationToolKind.Jet,
                "drill" => ExcavationToolKind.Drill,
                _ => null
            };
            var tool = Array.Find(tools, candidate => candidate.kind == kind);
            if (tool == null && kind is ExcavationToolKind.Vacuum or ExcavationToolKind.Jet or ExcavationToolKind.Drill)
            {
                tool = Array.Find(tools, candidate => candidate.kind == ExcavationToolKind.Shovel);
                mode = "shovel";
            }
            if (tool == null)
            {
                Debug.LogError("-atlantisDigProbe requires shovel, vacuum, jet, drill, compare, progress (C), discovery, single or sweep and a configured site.");
                return null;
            }

            double duration = site.UsesArcadeMasks && mode == "sweep" ? SweepSeconds :
                site.UsesArcadeMasks && mode is "shovel" or "vacuum" or "jet" or "drill" ? ArcadeMarks[^1] :
                mode == "shovel" ? 10d * site.IntervalSeconds(tool) : 30d;
            return new ExcavationProbe(site, tool, mode, DurationFromArgs(args, duration), capture);
        }

        private static double DurationFromArgs(string[] args, double fallback)
        {
            int fps = Array.IndexOf(args, "-atlantisFpsProbe");
            if (fps >= 0 && fps + 1 < args.Length && double.TryParse(args[fps + 1], NumberStyles.Float,
                    CultureInfo.InvariantCulture, out double seconds) && seconds > 0 && seconds <= 600)
                return seconds;
            return fallback;
        }

        public void Tick(float delta)
        {
            LastDig = new DigOutcome(DigResult.NothingToDig);
            if (reported || initialCapturePending || site == null || site.Stock == null)
                return;
            // Marks are a capture timeline, so even a run of slow frames must move past frame zero.
            if (!captureProgress && elapsed < WarmUpSeconds && delta > 0.25f)
                return;

            elapsed += delta;
            double running = elapsed - WarmUpSeconds;
            if (running < 0)
                return;
            if (!started)
            {
                site.ResetRebuildTimings();
                if (mode == "sweep")
                    managedBytesAtStart = GC.GetAllocatedBytesForCurrentThread();
                started = true;
                if (discoveryTargets != null)
                {
                    MeasureDiscovery();
                    Report();
                    return;
                }

                if (comparisonTools != null)
                {
                    if (site.UsesArcadeMasks)
                        MeasureArcadeComparison();
                    else
                        MeasureComparison();
                    Report();
                    return;
                }

                if (arcadeProgress || mode is "shovel" or "vacuum" or "jet" or "drill")
                {
                    ExcavationGrid grid = site.State.Grid;
                    startingHeights = new int[grid.SamplesX * grid.SamplesZ];
                    for (int z = 0; z < grid.SamplesZ; z++)
                    for (int x = 0; x < grid.SamplesX; x++)
                        startingHeights[grid.Index(x, z)] = grid.HeightMm(x, z);
                }
            }

            double measured = Math.Min(running, duration);
            if (arcadeProgress)
            {
                TickArcadeProgress(running, measured);
                return;
            }
            if (definition.mode == ExcavationToolMode.Hold)
                nextUse = ExcavationTool.ClampVacuumTickTime(nextUse, running, interval);
            for (; nextUse <= measured && nextUse < duration; nextUse += interval)
                Sample((float)nextUse);
            if (arcadeSweep)
                Point = GroundPoint(SweepOffset((float)measured));
            if (mode == "vacuum")
                while (nextVacuumMark < VacuumMarks.Length && VacuumMarks[nextVacuumMark] <= measured)
                    ReportPit($"seconds={VacuumMarks[nextVacuumMark++]}");
            if (running >= duration && !site.HasPendingRebuilds && (!(arcadeSweep || RegionProbe) || !site.IsSandSettling))
            {
                if (mode is "jet" or "drill")
                {
                    var (width, depth) = MeasurePit(site.State.Grid, startingHeights, 20);
                    Debug.Log(FormattableString.Invariant($"[ExcavationProbe] profile={site.ProfileChoice} mode={mode} collectedKg=0.000 dispersedKg={grams / 1000d:F3} widthAbove2cmM={width:F3} maxDepthCm={depth / 10d:F1} blocked={attempts - digs}"));
                }
                Report();
            }
        }

        private void TickArcadeProgress(double running, double measured)
        {
            double mark = nextArcadeMark < ArcadeMarks.Length ? ArcadeMarks[nextArcadeMark] : double.PositiveInfinity;
            double bite = definition.mode == ExcavationToolMode.Press ? interval * ExcavationTool.ShovelBiteProgress : 0;
            double limit = Math.Min(mark, measured);
            // Stop working when jet/drill exhaust this fixed target, but keep serving every capture mark.
            while (!arcadeWorkFinished && bite + attempts * interval < limit)
                Sample((float)(bite + attempts * interval));
            if (measured >= mark)
            {
                ReportArcadePit(site.State.Grid, startingHeights, definition, (int)mark, litres, tilesBroken, mode);
                nextArcadeMark++;
            }
            if (running >= duration && mark >= duration && !site.HasPendingRebuilds)
                Report();
        }

        private void Sample(float seconds)
        {
            Vector3 offset = RegionProbe ? RegionSweepOffset(seconds) : mode == "sweep"
                ? SweepOffset(seconds)
                : ToolOffset(definition.kind);
            Vector3 point = GroundPoint(offset);
            Point = point;
            attempts++;
            int previousStage = site.State.DrillStage;
            DigOutcome result = mode == "wide" ? site.DigWide(point) : site.Dig(point, definition, Vector3.forward);
            if (result.Result == DigResult.Full && !site.UsesArcadeMasks && !RegionProbe)
            {
                site.Stock.DepositAll();
                deposits++;
                result = site.Dig(point, definition);
            }

            if (result.Result == DigResult.Dug)
            {
                if (result.ChangedSamples > 0)
                {
                    LastDig = result;
                    digs++;
                }
                grams += result.Grams;
                carriedGrams += result.CarriedGrams;
                discardedGrams += result.DiscardedGrams;
                litres += result.VolumeLitres;
            }
            if (arcadeProgress && definition.kind == ExcavationToolKind.Drill)
            {
                ReportArcadeDrill(previousStage, site.State, result, seconds, ref tilesBroken, mode);
                arcadeWorkFinished = result.Result != DigResult.Drilling;
            }
            if (arcadeProgress && definition.kind == ExcavationToolKind.Jet)
                arcadeWorkFinished = result.Result != DigResult.Dug;
            minGrams = Math.Min(minGrams, result.Grams);
            maxGrams = Math.Max(maxGrams, result.Grams);

            if (!arcadeProgress && mode == "shovel" && attempts is 1 or 5 or 10)
                ReportPit($"strokes={attempts}");
        }

        private Vector3 RegionSweepOffset(float seconds)
        {
            var grid = site.State.Grid;
            float sizeX = grid.CellsX * grid.Spacing, sizeZ = grid.CellsZ * grid.Spacing;
            float progress = Mathf.Clamp01(seconds / (float)duration);
            float lane = Mathf.PingPong(progress * 4f, 1f);
            return new Vector3(Mathf.Lerp(sizeX * 0.18f, sizeX * 0.82f, lane), 0f,
                Mathf.Lerp(sizeZ * 0.18f, sizeZ * 0.82f, progress));
        }

        private Vector3 SweepOffset(float seconds)
        {
            if (site.IsOceanPatch)
            {
                float diagonalOcean = Mathf.Lerp(0.6f, 9.4f, seconds / (float)duration);
                return new Vector3(diagonalOcean, 0f, diagonalOcean);
            }
            if (!arcadeSweep)
                return new Vector3(12f + Mathf.PingPong(seconds, 8f), 0f, 8.16f);
            float diagonal = (seconds / (float)duration - 0.5f) * (6f * 0.70710678f);
            return new Vector3(16f + diagonal, 0f, 8f + diagonal);
        }

        private Vector3 ToolOffset(ExcavationToolKind kind)
        {
            if (!site.IsOceanPatch)
                return ExcavationTool.ProbeOffset(kind, site.UsesArcadeMasks);
            return kind switch
            {
                ExcavationToolKind.Shovel => new Vector3(3.25f, 0f, 3.25f),
                ExcavationToolKind.Vacuum => new Vector3(6.25f, 0f, 7.25f),
                ExcavationToolKind.Jet => new Vector3(9.25f, 0f, 8.25f),
                _ => new Vector3(13.25f, 0f, 10.25f)
            };
        }

        private Vector3 GroundPoint(Vector3 offset)
        {
            Vector3 point = site.transform.position + offset;
            if (site.TryGroundHeight(point, out float height))
                point.y = height;
            return point;
        }

        private void ReportPit(string mark)
        {
            var (width, maxDrop) = MeasurePit(site.State.Grid, startingHeights, 20);
            Debug.Log(FormattableString.Invariant($"[ExcavationProbe] profile={site.ProfileChoice} mode={mode} {mark} litres={litres:F2} kg={grams / 1000d:F3} widthAbove2cmM={width:F3} maxDepthCm={maxDrop / 10d:F1} deposits={deposits}"));
        }

        private static (float Width, int DepthMm) MeasurePit(ExcavationGrid grid, int[] before, int thresholdMm)
        {
            int minX = grid.CellsX, maxX = 0, minZ = grid.CellsZ, maxZ = 0, maxDrop = 0;
            for (int z = 0; z < grid.SamplesZ; z++)
            for (int x = 0; x < grid.SamplesX; x++)
            {
                int drop = (before?[grid.Index(x, z)] ?? grid.BaseMm(x, z)) - grid.HeightMm(x, z);
                maxDrop = Math.Max(maxDrop, drop);
                if (drop <= thresholdMm)
                    continue;
                minX = Math.Min(minX, x);
                maxX = Math.Max(maxX, x);
                minZ = Math.Min(minZ, z);
                maxZ = Math.Max(maxZ, z);
            }
            float width = Math.Max(0, Math.Max(maxX - minX, maxZ - minZ)) * grid.Spacing;
            return (width, maxDrop);
        }

        private void MeasureComparison()
        {
            foreach (var tool in comparisonTools)
            {
                MeasureGround(tool, "soft", ExcavationTool.FixedProbeOffset);
                MeasureGround(tool, "hard", ExcavationTool.HardProbeOffset);
            }
            MeasureNewDiscovery(ExcavationToolKind.Jet, SurfaceLootId);
            MeasureNewDiscovery(ExcavationToolKind.Drill, HardLootId);
        }

        private void MeasureArcadeComparison()
        {
            foreach (var tool in comparisonTools)
            {
                ExcavationState state = site.CreateState();
                var stock = new SedimentStock(site.Stock.CapacityGrams);
                Vector3 point = ToolOffset(tool.kind);
                DigBrush brush = site.Brush(tool, point.x, point.z, Vector3.forward);
                double cadence = Math.Round(site.IntervalSeconds(tool), 5);
                double bite = tool.mode == ExcavationToolMode.Press ? cadence * ExcavationTool.ShovelBiteProgress : 0;
                double volume = 0;
                int use = 0, breaks = 0;
                foreach (int mark in ArcadeMarks)
                {
                    for (; bite + use * cadence < mark; use++)
                    {
                        int previousStage = state.DrillStage;
                        DigOutcome result = brush.Mask == DigMask.HardTile
                            ? state.DrillTile(state.NextCommandId, brush, stock, tool.ArcadeTicksPerStage)
                            : state.Dig(state.NextCommandId, brush, stock);
                        volume += result.VolumeLitres;
                        if (brush.Mask == DigMask.HardTile)
                            ReportArcadeDrill(previousStage, state, result, bite + use * cadence, ref breaks, mode);
                    }
                    ReportArcadePit(state.Grid, null, tool, mark, volume, breaks, mode);
                }
            }
        }

        private static void ReportArcadeDrill(int previous, ExcavationState state, DigOutcome outcome, double seconds,
            ref int breaks, string probeMode)
        {
            if (outcome.Result == DigResult.Dug)
                Debug.Log(FormattableString.Invariant($"[ExcavationProbe] profile=C mode={probeMode} tool=drill tileBreak={++breaks} seconds={seconds:F2} litres={outcome.VolumeLitres:F2}"));
            else if (state.DrillStage > previous)
                Debug.Log(FormattableString.Invariant($"[ExcavationProbe] profile=C mode={probeMode} tool=drill crackStage={state.DrillStage} seconds={seconds:F2}"));
        }

        private static void ReportArcadePit(ExcavationGrid grid, int[] before, ExcavationToolDefinition tool,
            int seconds, double volume, int breaks, string probeMode)
        {
            int Drop(int x, int z) => (before?[grid.Index(x, z)] ?? grid.BaseMm(x, z)) - grid.HeightMm(x, z);
            double trianglesAbove = 0;
            int maxDepth = 0;
            for (int z = 0; z < grid.CellsZ; z++)
            for (int x = 0; x < grid.CellsX; x++)
            {
                int a = Drop(x, z), b = Drop(x + 1, z), c = Drop(x, z + 1), d = Drop(x + 1, z + 1);
                trianglesAbove += TriangleAbove(a, c, d, 20) + TriangleAbove(a, d, b, 20);
                maxDepth = Math.Max(maxDepth, Math.Max(Math.Max(a, b), Math.Max(c, d)));
            }
            double area = trianglesAbove * grid.Spacing * grid.Spacing * 0.5d;
            Debug.Log(FormattableString.Invariant($"[ExcavationProbe] profile=C mode={probeMode} tool={ToolName(tool)} seconds={seconds} litres={volume:F2} litresPerSecond={volume / seconds:F2} areaAbove2cmM2={area:F3} maxDepthCm={maxDepth / 10d:F1} tileBreaks={breaks}"));
        }

        // Samples are linearly interpolated on each triangle. The contour cuts off a similar triangle.
        private static double TriangleAbove(int a, int b, int c, int threshold)
        {
            if (a > b) (a, b) = (b, a);
            if (b > c) (b, c) = (c, b);
            if (a > b) (a, b) = (b, a);
            if (c <= threshold) return 0;
            if (a >= threshold) return 1;
            if (b <= threshold)
                return (c - threshold) / (double)(c - a) * (c - threshold) / (c - b);
            return 1d - (threshold - a) / (double)(b - a) * (threshold - a) / (c - a);
        }

        private void MeasureGround(ExcavationToolDefinition tool, string ground, Vector3 point)
        {
            // Same initial heightfield and simulated hold window for every trial.
            ExcavationState state = site.CreateState();
            var stock = new SedimentStock(site.Stock.CapacityGrams);
            DigBrush brush = site.Brush(tool, point.x, point.z, Vector3.forward);
            double cadence = site.IntervalSeconds(tool);
            double start = tool.mode == ExcavationToolMode.Press ? cadence * ExcavationTool.ShovelBiteProgress : 0d;
            double volume = 0d;
            int blocked = 0;
            for (int use = 0; start + use * cadence < CompareSeconds; use++)
            {
                DigOutcome result = state.Dig(state.NextCommandId, brush, stock);
                volume += result.VolumeLitres;
                if (result.Result != DigResult.Dug)
                    blocked++;
            }
            var (width, depth) = MeasurePit(state.Grid, null, 20);
            Debug.Log(FormattableString.Invariant($"[ExcavationProbe] profile={site.ProfileChoice} mode=compare ground={ground} tool={ToolName(tool)} seconds={CompareSeconds:F1} litres={volume:F2} collectedKg={stock.Grams / 1000d:F3} dispersedKg={state.DispersedGrams / 1000d:F3} widthAbove2cmM={width:F3} maxDepthCm={depth / 10d:F1} blocked={blocked}"));
        }

        private void MeasureNewDiscovery(ExcavationToolKind kind, string id)
        {
            var tool = Array.Find(comparisonTools, candidate => candidate.kind == kind);
            if (tool == null)
                return;
            if (comparisonLoot.TryGetValue(id, out Bounds world))
            {
                Vector3 min = site.ToLocal(world.min), max = site.ToLocal(world.max);
                int topMm = Mathf.RoundToInt(max.y * 1000f);
                Vector3 point = ExcavationTool.ProbeOffset(kind);
                ExcavationState state = site.CreateState();
                var stock = new SedimentStock(site.Stock.CapacityGrams);
                DigBrush brush = site.Brush(tool, point.x, point.z, Vector3.forward);
                double cadence = site.IntervalSeconds(tool);
                double volume = 0d;
                for (int i = 0; (i + 1) * cadence <= 30d; i++)
                {
                    DigOutcome result = state.Dig(state.NextCommandId, brush, stock);
                    if (result.Result != DigResult.Dug)
                        break;
                    volume += result.VolumeLitres;
                    if (state.Grid.ExposedFraction(min.x, min.z, max.x, max.z, topMm) < 0.6f)
                        continue;
                    Debug.Log(FormattableString.Invariant($"[ExcavationProbe] profile={site.ProfileChoice} mode=compare tool={ToolName(tool)} loot={id} surfaceExposureSeconds={i * cadence:F2} litres={volume:F2} dispersedKg={state.DispersedGrams / 1000d:F3}"));
                    return;
                }
            }
            Debug.LogWarning($"[ExcavationProbe] profile={site.ProfileChoice} mode=compare tool={ToolName(tool)} loot={id} surfaceExposureSeconds=unreached");
        }

        private static string ToolName(ExcavationToolDefinition tool) => tool.kind.ToString().ToLowerInvariant();

        private void MeasureDiscovery()
        {
            foreach ((ExcavationLoot kind, Vector3 aim, Vector3[] vertices) in discoveryTargets)
            {
                if (kind == ExcavationLoot.None)
                {
                    Debug.LogError("[ExcavationProbe] Missing discovery target or readable model. Rebuild Test_Excavation.");
                    continue;
                }
                MeasureExposure(kind, aim, vertices, ExcavationToolMode.Press);
                MeasureExposure(kind, aim, vertices, ExcavationToolMode.Hold);
            }
        }

        private void MeasureExposure(ExcavationLoot kind, Vector3 aim, Vector3[] vertices, ExcavationToolMode toolMode)
        {
            // First exposure is a model vertex above the cut. Taking the live item also requires published clearance.
            ExcavationState state = site.CreateState();
            var stock = new SedimentStock(site.Stock.CapacityGrams);
            var definition = Array.Find(discoveryTools, candidate => candidate.mode == toolMode && candidate.CollectsSediment);
            if (definition == null)
                return;
            DigBrush brush = site.Brush(definition, aim.x, aim.z);
            double cadence = site.IntervalSeconds(definition);
            double bite = toolMode == ExcavationToolMode.Press ? cadence * ExcavationTool.ShovelBiteProgress : 0;
            string tool = toolMode == ExcavationToolMode.Press ? "shovel" : "vacuum";
            double volume = 0;
            int emptyings = 0;
            for (int use = 0; use < Math.Ceiling(120 / cadence); use++)
            {
                DigOutcome result = state.Dig(state.NextCommandId, brush, stock);
                if (!site.UsesArcadeMasks && result.Result == DigResult.Full && stock.DepositAll() > 0)
                {
                    emptyings++;
                    result = state.Dig(state.NextCommandId, brush, stock);
                }
                if (result.Result != DigResult.Dug)
                    break;
                volume += result.VolumeLitres;
                foreach (Vector3 vertex in vertices)
                {
                    if (state.Grid.SampleHeight(vertex.x, vertex.z) >= vertex.y - 0.0005f)
                        continue;
                    long mass = stock.Grams + stock.DepositedGrams;
                    string legacyMass = site.UsesArcadeMasks ? string.Empty : FormattableString.Invariant($" kg={mass / 1000d:F3}");
                    Debug.Log(FormattableString.Invariant($"[ExcavationProbe] profile={site.ProfileChoice} mode=discovery loot={kind} tool={tool} firstExposureSeconds={bite + use * cadence:F2} litres={volume:F2}{legacyMass} deposits={emptyings}"));
                    return;
                }
            }
            Debug.LogWarning($"[ExcavationProbe] profile={site.ProfileChoice} mode=discovery loot={kind} tool={tool} firstExposureSeconds=unreached deposits={emptyings}");
        }

        public void Report()
        {
            if (reported || site == null)
                return;
            reported = true;
            if (definition == null)
                return;
            if (RegionProbe)
            {
                double meshAverage = site.TotalRenderMeshMs / Math.Max(1, site.RenderMeshUpdateCount);
                double cookAverage = site.TotalColliderMs / Math.Max(1, site.ColliderCookCount);
                Debug.Log(FormattableString.Invariant($"[ExcavationProbe] region={site.RegionId} gridVersion={site.State.GridVersion} mode={mode} seconds={Math.Clamp(elapsed - WarmUpSeconds, 0d, duration):F3} attempts={attempts} digs={digs} dugGrams={grams} carriedGrams={carriedGrams} discardedGrams={discardedGrams} chunksPublished={site.RebuildCount} avgMeshRebuildMs={meshAverage:F3} maxMeshRebuildMs={site.MaxRenderMeshMs:F3} colliderCooks={site.ColliderCookCount} cookBudget={site.ColliderCookBudgetPerFrame} maxColliderCooksPerFrame={site.MaxColliderCooksPerFrame} avgColliderCookMs={cookAverage:F3} maxColliderCookMs={site.MaxColliderMs:F3}"));
                Debug.Log(FormattableString.Invariant($"[ExcavationProbe] region={site.RegionId} maxPublishFrameMs={site.MaxPublishFrameMs:F3} maxPublishSwapMs={site.MaxPublishSwapMs:F3} maxRenderPreparationsPerFrame={site.MaxRenderMeshesPreparedPerFrame}"));
                if (elapsed >= WarmUpSeconds + duration)
                    regionCompleted(site);
                return;
            }
            if (site.UsesArcadeMasks)
                site.ResetDrill();
            int rebuilds = site.RebuildCount;
            double average = rebuilds > 0 ? site.TotalRebuildMs / rebuilds : 0.0;
            double actedSeconds = Math.Clamp(elapsed - WarmUpSeconds, 0.0, duration);
            double mean = attempts > 0 ? (double)grams / attempts : 0.0;
            long min = attempts > 0 ? minGrams : 0;
            string balance = definition.mode == ExcavationToolMode.Press
                ? FormattableString.Invariant($"meanGramsPerStroke={mean:F1} minGramsPerStroke={min} maxGramsPerStroke={maxGrams}")
                : FormattableString.Invariant($"gramsPerSecond={(actedSeconds > 0 ? grams / actedSeconds : 0):F1}");
            if (mode == "sweep")
            {
                long managedBytes = GC.GetAllocatedBytesForCurrentThread();
                string managed = managedBytes > 0 && managedBytes >= managedBytesAtStart
                    ? (managedBytes - managedBytesAtStart).ToString(CultureInfo.InvariantCulture) : "unavailable";
                double sandAverage = site.TotalSandInterpolationMs / Math.Max(1, site.SandInterpolationFrames);
                double colliderAverage = site.TotalColliderMs / Math.Max(1, site.ColliderCookCount);
                Debug.Log(FormattableString.Invariant($"[ExcavationProbe] mode=sweep interpolationFrames={site.SandInterpolationFrames} avgRenderInterpolationMsPerActiveFrame={sandAverage:F3} maxRenderInterpolationMsPerFrame={site.MaxSandInterpolationMs:F3} maxRenderVerticesRecomputedPerFrame={site.MaxSandVerticesPerFrame} colliderCooks={site.ColliderCookCount} avgColliderMsPerCook={colliderAverage:F3} maxColliderMsPerCook={site.MaxColliderMs:F3} managedMainThreadBytes={managed}"));
            }
            Debug.Log(FormattableString.Invariant($"[ExcavationProbe] mode={mode} seconds={actedSeconds:F3} attempts={attempts} digs={digs} grams={grams} {balance} rebuilds={rebuilds} avgRebuildMs={average:F3} maxRebuildMs={site.MaxRebuildMs:F3} maxFrameRebuildMs={site.MaxFrameRebuildMs:F3} maxChunksPerFrame={site.MaxChunksPerFrame} profile={site.ProfileChoice} litres={litres:F2} deposits={deposits}"));
        }
    }
}
