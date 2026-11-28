using System;
using System.Globalization;
using Atlantis.Core;
using UnityEngine;

namespace Atlantis.Player
{
    internal sealed class ExcavationProbe
    {
        private const double WarmUpSeconds = 3.0;
        private static readonly int[] VacuumMarks = { 5, 15, 30 };
        private readonly ExcavationSite site;
        private readonly ExcavationToolDefinition definition;
        private readonly string mode;
        private readonly double duration, interval;
        private readonly (ExcavationLoot Kind, Vector3 Aim, Vector3[] Vertices)[] discoveryTargets;
        private int[] startingHeights;
        private double elapsed, litres, nextUse;
        private int digs, attempts, deposits, nextVacuumMark;
        private long grams, minGrams = long.MaxValue, maxGrams;
        private bool started, reported;

        public ExcavationToolDefinition Tool => definition;

        private ExcavationProbe(ExcavationSite site, ExcavationToolDefinition definition, string mode, double duration)
        {
            this.site = site;
            this.definition = definition;
            this.mode = mode;
            this.duration = duration;
            interval = Math.Max(0.01, site.IntervalSeconds(definition));
            nextUse = mode == "shovel" ? interval * ExcavationTool.ShovelBiteProgress : 0;
        }

        private ExcavationProbe(ExcavationSite site)
        {
            this.site = site;
            mode = "discovery";
            discoveryTargets = new (ExcavationLoot, Vector3, Vector3[])[2];
            Physics.SyncTransforms();
            foreach (BuriedExcavationObject item in UnityEngine.Object.FindObjectsByType<BuriedExcavationObject>(FindObjectsSortMode.None))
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
        }

        public static ExcavationProbe FromCommandLine(ExcavationSite site, ExcavationToolDefinition shovel,
            ExcavationToolDefinition vacuum)
        {
            string[] args = Environment.GetCommandLineArgs();
            int dig = Array.IndexOf(args, "-atlantisDigProbe");
            if (site == null || dig < 0)
                return null;

            string mode = dig + 1 < args.Length ? args[dig + 1] : string.Empty;
            if (mode == "discovery" && site.Profile != null)
                return new ExcavationProbe(site);
            var tool = mode switch
            {
                "single" or "shovel" => shovel,
                "sweep" or "vacuum" => vacuum,
                _ => null
            };
            if (tool == null)
            {
                Debug.LogError("-atlantisDigProbe requires shovel, vacuum, discovery, single or sweep and a configured site.");
                return null;
            }

            double duration = mode == "shovel" ? 10d * site.IntervalSeconds(tool) : 30d;
            int fps = Array.IndexOf(args, "-atlantisFpsProbe");
            if (fps >= 0 && fps + 1 < args.Length && double.TryParse(args[fps + 1], NumberStyles.Float,
                    CultureInfo.InvariantCulture, out double seconds) && seconds > 0 && seconds <= 600)
                duration = seconds;
            return new ExcavationProbe(site, tool, mode, duration);
        }

        public void Tick()
        {
            float delta = Time.unscaledDeltaTime;
            if (reported || site == null || site.Stock == null || (elapsed < WarmUpSeconds && delta > 0.25f))
                return;

            elapsed += delta;
            double running = elapsed - WarmUpSeconds;
            if (running < 0)
                return;
            if (!started)
            {
                site.ResetRebuildTimings();
                started = true;
                if (discoveryTargets != null)
                {
                    MeasureDiscovery();
                    Report();
                    return;
                }

                if (mode is "shovel" or "vacuum")
                {
                    ExcavationGrid grid = site.State.Grid;
                    startingHeights = new int[grid.SamplesX * grid.SamplesZ];
                    for (int z = 0; z < grid.SamplesZ; z++)
                    for (int x = 0; x < grid.SamplesX; x++)
                        startingHeights[grid.Index(x, z)] = grid.HeightMm(x, z);
                }
            }

            double measured = Math.Min(running, duration);
            if (definition.mode == ExcavationToolMode.Hold)
                nextUse = ExcavationTool.ClampVacuumTickTime(nextUse, running, interval);
            for (; nextUse <= measured && nextUse < duration; nextUse += interval)
                Sample((float)nextUse);
            if (mode == "vacuum")
                while (nextVacuumMark < VacuumMarks.Length && VacuumMarks[nextVacuumMark] <= measured)
                    ReportPit($"seconds={VacuumMarks[nextVacuumMark++]}");
            if (running >= duration && !site.HasPendingRebuilds)
                Report();
        }

        private void Sample(float seconds)
        {
            Vector3 offset = mode == "sweep"
                ? new Vector3(12f + Mathf.PingPong(seconds, 8f), 0f, 8.16f)
                : ExcavationTool.FixedProbeOffset;
            Vector3 point = site.transform.position + offset;
            if (site.TryGroundHeight(point, out float height))
                point.y = height;
            attempts++;
            DigOutcome result = site.Dig(point, definition);
            if (result.Result == DigResult.Full)
            {
                site.Stock.DepositAll();
                deposits++;
                result = site.Dig(point, definition);
            }

            if (result.Result == DigResult.Dug)
            {
                digs++;
                grams += result.Grams;
                litres += result.VolumeLitres;
            }
            minGrams = Math.Min(minGrams, result.Grams);
            maxGrams = Math.Max(maxGrams, result.Grams);

            if (mode == "shovel" && attempts is 1 or 5 or 10)
                ReportPit($"strokes={attempts}");
        }

        private void ReportPit(string mark)
        {
            ExcavationGrid grid = site.State.Grid;
            int minX = grid.CellsX, maxX = 0, minZ = grid.CellsZ, maxZ = 0, maxDrop = 0;
            for (int z = 0; z < grid.SamplesZ; z++)
            for (int x = 0; x < grid.SamplesX; x++)
            {
                int drop = startingHeights[grid.Index(x, z)] - grid.HeightMm(x, z);
                maxDrop = Math.Max(maxDrop, drop);
                if (drop <= 20)
                    continue;
                minX = Math.Min(minX, x);
                maxX = Math.Max(maxX, x);
                minZ = Math.Min(minZ, z);
                maxZ = Math.Max(maxZ, z);
            }
            float width = Math.Max(0, Math.Max(maxX - minX, maxZ - minZ)) * grid.Spacing;
            Debug.Log(FormattableString.Invariant($"[ExcavationProbe] profile={site.ProfileChoice} mode={mode} {mark} litres={litres:F2} kg={grams / 1000d:F3} widthAbove2cmM={width:F3} maxDepthCm={maxDrop / 10d:F1} deposits={deposits}"));
        }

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
            var brush = site.Profile.Brush(toolMode, aim.x, aim.z);
            double cadence = site.Profile.Balance(toolMode).intervalSeconds;
            double bite = toolMode == ExcavationToolMode.Press ? cadence * ExcavationTool.ShovelBiteProgress : 0;
            string tool = toolMode == ExcavationToolMode.Press ? "shovel" : "vacuum";
            double volume = 0;
            int emptyings = 0;
            for (int use = 0; use < Math.Ceiling(120 / cadence); use++)
            {
                DigOutcome result = state.Dig(state.NextCommandId, brush, stock);
                if (result.Result == DigResult.Full && stock.DepositAll() > 0)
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
                    Debug.Log(FormattableString.Invariant($"[ExcavationProbe] profile={site.ProfileChoice} mode=discovery loot={kind} tool={tool} firstExposureSeconds={bite + use * cadence:F2} litres={volume:F2} kg={mass / 1000d:F3} deposits={emptyings}"));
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
            int rebuilds = site.RebuildCount;
            double average = rebuilds > 0 ? site.TotalRebuildMs / rebuilds : 0.0;
            double actedSeconds = Math.Clamp(elapsed - WarmUpSeconds, 0.0, duration);
            double mean = attempts > 0 ? (double)grams / attempts : 0.0;
            long min = attempts > 0 ? minGrams : 0;
            string balance = definition.mode == ExcavationToolMode.Press
                ? FormattableString.Invariant($"meanGramsPerStroke={mean:F1} minGramsPerStroke={min} maxGramsPerStroke={maxGrams}")
                : FormattableString.Invariant($"gramsPerSecond={(actedSeconds > 0 ? grams / actedSeconds : 0):F1}");
            Debug.Log(FormattableString.Invariant($"[ExcavationProbe] mode={mode} seconds={actedSeconds:F3} attempts={attempts} digs={digs} grams={grams} {balance} rebuilds={rebuilds} avgRebuildMs={average:F3} maxRebuildMs={site.MaxRebuildMs:F3} profile={site.ProfileChoice} litres={litres:F2} deposits={deposits}"));
        }
    }
}
