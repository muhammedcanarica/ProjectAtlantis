using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Atlantis.Core;
using Atlantis.Player;
using UnityEngine;

namespace Atlantis.Persistence
{
    internal static class SedimentLoopProbe
    {
        public const string Argument = SceneArgument.SedimentProbeArgument;
        internal const string ToolArgument = "-atlantisSedimentTool";

        internal static bool Requested(string[] args) => Array.Exists(args, IsArgument) || RequestsTool(args);
        internal static bool RequestsTool(string[] args) => Array.Exists(args, IsToolArgument);

        private static bool IsArgument(string arg) => arg == Argument ||
            arg?.StartsWith(Argument + "=", StringComparison.Ordinal) == true;

        private static bool IsToolArgument(string arg) => arg == ToolArgument ||
            arg?.StartsWith(ToolArgument + "=", StringComparison.Ordinal) == true;

        internal static bool TryParseTool(string[] args, out ExcavationToolKind kind)
        {
            kind = ExcavationToolKind.Shovel;
            int index = Array.FindIndex(args, IsToolArgument);
            if (index < 0)
                return true;
            if (!Array.Exists(args, IsArgument) || args[index] != ToolArgument ||
                index + 1 >= args.Length || Array.FindLastIndex(args, IsToolArgument) != index)
                return false;
            if (args[index + 1] == "vacuum")
                kind = ExcavationToolKind.Vacuum;
            return args[index + 1] is "shovel" or "vacuum";
        }

        // SaveManager also calls this before opening a writable store, so malformed launches stay read-only.
        internal static bool TryParseSyntax(string[] args, out int litres, out int count)
        {
            litres = count = 0;
            int index = Array.FindIndex(args, IsArgument);
            return index >= 0 && args[index] == Argument && index == Array.FindLastIndex(args, IsArgument) &&
                index + 2 < args.Length &&
                int.TryParse(args[index + 1], NumberStyles.None, CultureInfo.InvariantCulture, out litres) &&
                int.TryParse(args[index + 2], NumberStyles.None, CultureInfo.InvariantCulture, out count) &&
                litres > 0 && count > 0 && Array.IndexOf(args, "-atlantisDigProbe") < 0 &&
                Array.IndexOf(args, "-atlantisFpsAt") < 0;
        }

        public static void TryStart(SaveManager owner, string[] args, PlayerInventory actor,
            BoatSedimentProcessor processor, string root)
        {
            if (!Requested(args))
                return;
            if (!TryParseTool(args, out ExcavationToolKind kind))
            {
                Fail($"Use {ToolArgument} <shovel|vacuum> once with {Argument}.");
                return;
            }
            if (!TryParseSyntax(args, out int litres, out int count))
            {
                Fail($"{Argument} requires positive litres and manual batch count. Use a fresh isolated save.");
                return;
            }
            if (!EquipmentProbe.TryParseGrowthLevel(args, out int growthLevel, out string growthError))
            {
                Fail(growthError);
                return;
            }
            if (root == null)
            {
                Fail($"{Argument} requires -atlantisSaveRoot with a fresh isolated root.");
                return;
            }
            if (processor == null || owner.LoadResult != SaveLoadResult.Missing ||
                !actor.TryGetComponent(out ExcavationTool tool) || tool.HomeSite?.IsOceanPatch != true ||
                (long)litres * processor.Density > processor.State.CapacityGrams ||
                litres < (long)count * processor.CapacityLitres(SedimentStation.Manual) +
                    processor.CapacityLitres(SedimentStation.Sluice))
            {
                Fail("Use fresh Coral Gardens and enough litres for every full batch, within boat storage capacity.");
                return;
            }
            if (growthLevel > 0)
            {
                string error = EquipmentProbe.ApplyGrowthLevel(actor, tool, growthLevel);
                if (error != null)
                {
                    Fail(error);
                    return;
                }
                Log($"growthLevel={growthLevel}");
            }
            if (kind == ExcavationToolKind.Vacuum && !tool.HasVacuum)
            {
                Fail("The vacuum must be owned. Set -atlantisGrowthLevel <1|2|3> to measure an owned vacuum in a fresh session.");
                return;
            }

            try
            {
                string captures = GameViewCapture.PrepareMarks(args, root);
                int fpsIndex = Array.IndexOf(args, "-atlantisFpsProbe");
                bool fps = fpsIndex >= 0 && fpsIndex + 1 < args.Length &&
                    float.TryParse(args[fpsIndex + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out float seconds) &&
                    seconds > 0f && seconds <= 600f;
                processor.ProbeRunning = true;
                string savePath = SaveManager.SedimentProbeIsReadOnly(args)
                    ? null : Path.Combine(root, owner.WorldId, SaveFileStore.MainFile);
                owner.StartCoroutine(Run(owner, actor, tool, kind, processor, litres, count, captures, savePath, fps));
            }
            catch (Exception error) when (error is IOException or ArgumentException or UnauthorizedAccessException)
            {
                Fail(error.Message);
            }
        }

        private static IEnumerator Run(SaveManager owner, PlayerInventory actor, ExcavationTool tool, ExcavationToolKind digKind,
            BoatSedimentProcessor processor, int litres, int count, string captures, string savePath, bool fps)
        {
            var scene = owner.gameObject.scene;
            var terminals = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<BoatTerminal>()).ToArray();
            var shop = Array.Find(terminals, terminal => terminal.Kind == BoatTerminalKind.Shop);
            var sales = Array.Find(terminals, terminal => terminal.Kind == BoatTerminalKind.Sales);
            var stations = processor.GetComponentsInChildren<SedimentProcessingStation>();
            if (sales == null || shop == null || stations.Length != 2)
            {
                Fail("Rebuild Coral Gardens to wire both terminals and sediment stations.");
                yield break;
            }

            Application.runInBackground = true;
            actor.GetComponent<PlayerVitals>().FreezeVitals = true;
            actor.GetComponent<PlayerInputReader>().enabled = false;
            actor.GetComponent<PlayerSwimController>().enabled = false;
            actor.GetComponent<FirstPersonLook>().enabled = false;
            Vector3 terminalCenter = (sales.transform.position + shop.transform.position) * 0.5f;
            Vector3 terminalEye = terminalCenter + new Vector3(0.8f, 0.65f, 0f);
            Vector3 terminalFocus = terminalCenter + Vector3.up * 0.6f;
            SetView(actor, terminalEye, terminalFocus);

            // Let SaveManager restore and the frame sampler lock its origin before driving the world.
            yield return null;
            if (fps)
                yield return new WaitForSecondsRealtime(3.5f);
            var site = tool.HomeSite;
            long target = (long)litres * processor.Density;
            double started = Time.realtimeSinceStartupAsDouble;
            double gameStarted = Time.timeAsDouble;
            double nextDig = gameStarted;
            int digs = 0;
            bool vacuum = digKind == ExcavationToolKind.Vacuum;
            string toolName = vacuum ? "vacuum" : "shovel";
            long firstCommand = site.State.LastCommandId;
            if (vacuum)
            {
                if (!tool.SelectForEquipmentProbe(digKind) || tool.ActiveTool?.kind != digKind)
                {
                    Fail("Could not equip the owned vacuum.");
                    yield break;
                }
                yield return DigWithVacuum();
                if (CollectedGrams() < target)
                    yield break;
            }
            else
            {
                while (CollectedGrams() < target)
                {
                    if (Time.realtimeSinceStartupAsDouble - started > 300)
                    {
                        Fail($"Timed out digging the target volume with {toolName}.");
                        yield break;
                    }
                    if (Time.timeAsDouble >= nextDig)
                    {
                        if (tool.Stock.Free == 0)
                            processor.Deposit(actor);
                        Vector3 point = site.transform.position + new Vector3(2.5f + digs % 40 * 0.25f, 0f, 3f + digs / 40 % 32 * 0.25f);
                        if (site.Dig(point, tool.Shovel).Result == DigResult.Full)
                            processor.Deposit(actor);
                        nextDig = Time.timeAsDouble + site.IntervalSeconds(tool.Shovel);
                        digs++;
                    }
                    yield return null;
                }
            }
            long attempts = vacuum ? site.State.LastCommandId - firstCommand : digs;
            Log(FormattableString.Invariant($"stage=dig tool={toolName} targetL={litres} grams={tool.Stock.Grams} attempts={attempts} seconds={Time.realtimeSinceStartupAsDouble - started:0.00} gameSeconds={Time.timeAsDouble - gameStarted:0.00}"));

            if (vacuum)
                SetView(actor, terminalEye, terminalFocus);
            long dugGrams = tool.Stock.Grams + processor.State.RawGrams;
            long moved = processor.Deposit(actor);
            Log($"stage=deposit tool={toolName} movedGrams={moved} rawGrams={processor.State.RawGrams} carriedGrams={tool.Stock.Grams}");
            var economy = SalvageWorld.Find(actor.gameObject.scene).Economy;
            long manualEarnings = 0;
            for (int i = 0; i <= count; i++)
            {
                bool manual = i < count;
                SedimentStation kind = manual ? SedimentStation.Manual : SedimentStation.Sluice;
                if (!manual)
                {
                    manualEarnings = sales.SellAll(actor);
                    if (shop.Buy(actor, processor.Equipment) != EconomyResult.Success)
                    {
                        Fail($"Manual sales earned {manualEarnings}; sluice purchase failed.");
                        yield break;
                    }
                    Log($"stage=manual-sale tool={toolName} earned={manualEarnings} purchase={processor.Equipment.At(2).price} balance={economy.Balance}");
                }
                bool mark = captures != null && (i == 0 || !manual);
                string name = manual ? "sieve" : "sluice";
                if (mark)
                {
                    var station = Array.Find(stations, candidate => candidate.Kind == kind);
                    Vector3 focus = station.transform.position + Vector3.up * 0.82f;
                    SetView(actor, focus + new Vector3(-1.65f, 0.72f, 1.15f), focus);
                }
                if (!processor.TryStart(actor, kind))
                {
                    Fail($"Could not start {name} batch {i + 1}.");
                    yield break;
                }
                var batch = processor.State.Batch(kind);
                double batchStarted = Time.realtimeSinceStartupAsDouble;
                bool captured = false;
                while (!processor.CanReveal(kind))
                {
                    if (Time.realtimeSinceStartupAsDouble - batchStarted > batch.duration + 12d)
                    {
                        Fail($"{name} results timed out. Check the save write messages.");
                        yield break;
                    }
                    if (mark && !captured && batch.Progress >= 0.4f)
                    {
                        yield return new WaitForEndOfFrame();
                        if (!GameViewCapture.TryWriteFrame(Path.Combine(captures, $"{name}_working.png")))
                        {
                            Fail($"Could not capture {name} in action.");
                            yield break;
                        }
                        captured = true;
                    }
                    yield return null;
                }
                if (mark)
                {
                    yield return new WaitForEndOfFrame();
                    if (!captured || !GameViewCapture.TryWriteFrame(Path.Combine(captures, $"{name}_ready.png")))
                    {
                        Fail($"Could not capture {name} output.");
                        yield break;
                    }
                    SetView(actor, terminalEye, sales.transform.position + Vector3.up * 0.6f);
                }
                if (!processor.TryCollect(actor, kind))
                {
                    Fail($"Could not collect {name} output.");
                    yield break;
                }
                string outputs = string.Join(",", batch.outputs.Select(item => $"{item.itemId}={item.amount}"));
                Log(FormattableString.Invariant($"stage={name} tool={toolName} batch={i + 1} grams={batch.Grams} outputs=[{outputs}] gameSeconds={batch.elapsed:0.00} realSeconds={Time.realtimeSinceStartupAsDouble - batchStarted:0.00}"));
            }
            long earned = sales.SellAll(actor);
            long processed = ((long)count * processor.CapacityLitres(SedimentStation.Manual) +
                processor.CapacityLitres(SedimentStation.Sluice)) * processor.Density;
            if (processor.State.ProcessedGrams != processed ||
                processed + processor.State.RawGrams + tool.Stock.Grams != dugGrams || sales.SellAll(actor) != 0)
            {
                Fail("The requested processing volume or duplicate-sale check failed.");
                yield break;
            }
            if (savePath != null)
            {
                long previousSequence = owner.SaveSequence;
                owner.SaveOnExit();
                if (owner.SaveSequence <= previousSequence)
                {
                    Fail("The final sediment sale was not saved.");
                    yield break;
                }
                string saveError = VerifyFinalSnapshot();
                if (saveError != null)
                {
                    Fail(saveError);
                    yield break;
                }
            }
            double realSeconds = Time.realtimeSinceStartupAsDouble - started;
            long grossEarned = manualEarnings + earned;
            Log(FormattableString.Invariant($"stage=done tool={toolName} sluiceEarned={earned} balance={economy.Balance} rawGrams={processor.State.RawGrams} processedGrams={processor.State.ProcessedGrams} saveSequence={owner.SaveSequence} realSeconds={realSeconds:0.00} grossEarned={grossEarned} grossMoneyPerMinute={grossEarned * 60d / realSeconds:0.00}"));
            yield return null;
            processor.ProbeRunning = false;
            if (!fps)
                Application.Quit();

            long CollectedGrams() => tool.Stock.Grams + processor.State.RawGrams;

            IEnumerator DigWithVacuum()
            {
                var camera = actor.GetComponentInChildren<Camera>().transform;
                var grid = site.State.Grid;
                int pose = 0;
                try
                {
                    foreach (Vector3 offset in VacuumOffsets(grid.CellsX * grid.Spacing, grid.CellsZ * grid.Spacing))
                    {
                        pose++;
                        for (int attempt = 1; attempt <= 2; attempt++)
                        {
                            // Re-aim the same pose after LateUpdate has had time to publish pending colliders.
                            if (attempt == 2)
                                for (int frame = 0; frame < 2 || (frame < 16 && site.HasPendingRebuilds); frame++)
                                    yield return null;

                            long before = CollectedGrams();
                            string hitLabel = "none";
                            ExcavationTarget state = ExcavationTarget.Outside;
                            bool timedOut = Time.realtimeSinceStartupAsDouble - started > 300d;
                            if (!timedOut && TryAimVacuum(offset))
                            {
                                if (Physics.Raycast(camera.position, camera.forward, out RaycastHit hit, Mathf.Infinity,
                                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                                    hitLabel = $"{hit.collider.name}@{hit.point.ToString("F3")}";

                                tool.SetEquipmentProbeUse(true);
                                do
                                {
                                    yield return null; // Use the real held-input suction ticks.
                                    timedOut = Time.realtimeSinceStartupAsDouble - started > 300d;
                                    state = tool.Target;
                                    if (CollectedGrams() < target && (tool.Stock.Free == 0 || state == ExcavationTarget.Full))
                                        processor.Deposit(actor);
                                }
                                while (!timedOut && CollectedGrams() < target &&
                                    state is ExcavationTarget.Diggable or ExcavationTarget.Full);
                                tool.SetEquipmentProbeUse(false);
                            }
                            Log(FormattableString.Invariant($"stage=vacuum-pose pose={pose} attempt={attempt} offset=({offset.x:F3},{offset.z:F3}) hit={hitLabel} target={state} gainedGrams={CollectedGrams() - before} pendingColliders={site.HasPendingRebuilds}"));
                            if (CollectedGrams() >= target)
                                yield break;
                            if (timedOut)
                            {
                                Fail($"Timed out digging {CollectedGrams()}/{target} grams with the vacuum.");
                                yield break;
                            }
                        }
                    }
                    Fail($"The vacuum exhausted {pose} aim poses after collecting {CollectedGrams()}/{target} grams.");
                }
                finally
                {
                    tool.SetEquipmentProbeUse(false);
                }
            }

            bool TryAimVacuum(Vector3 offset)
            {
                Vector3 point = site.transform.position + offset;
                if (!site.TryGroundHeight(point, out float gridY))
                    return false;
                point.y = gridY + 4f; // Start the vertical query above both surfaces, even during collider lag.
                if (!site.TryPublishedGroundHeight(new Ray(point, Vector3.down), out float publishedY))
                    return false;
                point.y = publishedY;
                SetView(actor, point + new Vector3(0f, 1.73f, -0.85f), point);
                return true;
            }

            string VerifyFinalSnapshot()
            {
                try
                {
                    var save = SaveData.ParseJson(File.ReadAllText(savePath));
                    var processing = save?.sedimentProcessing;
                    var sediment = save?.playerStates?.Length == 1 ? save.playerStates[0]?.sediment : null;
                    bool matches = save != null && save.schemaVersion == SaveData.CurrentSchema &&
                        save.worldId == owner.WorldId && save.saveSequence == owner.SaveSequence &&
                        save.economy?.balance == economy.Balance &&
                        save.economy.upgrades?.Any(upgrade => upgrade?.upgradeId == processor.Equipment.id && upgrade.level == 2) == true &&
                        save.campBank?.All(item => actor.Content.FindItem(item.itemId) is not SedimentMineralDefinition) == true &&
                        sediment?.carriedGrams == tool.Stock.Grams && processing?.regions != null &&
                        processing.manual == null && processing.sluice == null &&
                        processing.manualCollectedThrough == count && processing.sluiceCollectedThrough == 1 &&
                        SedimentSaveData.Balances(save.excavationRegions, sediment, processing) &&
                        processing.regions.Sum(region => region.rawGrams) == processor.State.RawGrams &&
                        processing.regions.Sum(region => region.committedGrams) == processed;
                    return matches ? null : "The final main save does not match the sediment loop result.";
                }
                catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or OverflowException)
                {
                    return $"Could not verify the final main save: {error.Message}";
                }
            }
        }

        private static IEnumerable<Vector3> VacuumOffsets(float width, float depth)
        {
            yield return new Vector3(6.25f, 0f, 7.25f);
            // Sweep the entire patch on a coarse grid, then search the gaps on a denser grid.
            foreach (float spacing in new[] { 2f, 0.75f })
            {
                int columns = Mathf.CeilToInt(width / spacing);
                int rows = Mathf.CeilToInt(depth / spacing);
                for (int z = 0; z < rows; z++)
                for (int x = 0; x < columns; x++)
                    yield return new Vector3((x + 0.47f) * width / columns, 0f, (z + 0.53f) * depth / rows);
            }
        }

        private static void SetView(PlayerInventory actor, Vector3 eye, Vector3 target)
        {
            var camera = actor.GetComponentInChildren<Camera>();
            var controller = actor.GetComponent<CharacterController>();
            Vector3 angles = Quaternion.LookRotation(target - eye).eulerAngles;
            actor.GetComponent<FirstPersonLook>().SetView(angles.y, Mathf.DeltaAngle(0f, angles.x));
            bool enabled = controller.enabled;
            controller.enabled = false;
            actor.transform.position += eye - camera.transform.position;
            controller.enabled = enabled;
            Physics.SyncTransforms();
        }

        private static void Log(string message) => Debug.Log($"[SedimentLoopProbe] {message}");

        private static void Fail(string message)
        {
            Debug.LogError($"[SedimentLoopProbe] {message}");
            Application.Quit(1);
        }
    }
}
