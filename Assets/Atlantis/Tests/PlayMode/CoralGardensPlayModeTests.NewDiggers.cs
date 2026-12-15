#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Atlantis.Core;
using Atlantis.Player;
using Atlantis.Presentation;
using NUnit.Framework;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace Atlantis.Tests.PlayMode
{
    public sealed partial class CoralGardensPlayModeTests
    {
        private static readonly int[] ContactHandLevels = { 1, 2, 3 };
        private static readonly int[] MixedFleetCounts = { 10, 25, 50, 64 };
        private static readonly string[] ContactSpecies = { CreatureGrowthDefinition.OctopusId, CreatureGrowthDefinition.LobsterId };

        [UnityTest]
        public IEnumerator ContactDiggerPurchasesRespectShipCapacityAndChargeEachLevelOnce()
        {
            GameplayRules.LegacySystems = false;
            yield return Load(Prototype);
            var tool = player.GetComponent<ExcavationTool>();
            var economy = SalvageWorld.Find(scene).Economy;
            var shop = NewDiggerShop();
            var octopus = inventory.Content.FindGrowth(CreatureGrowthDefinition.OctopusId);
            var lobster = inventory.Content.FindGrowth(CreatureGrowthDefinition.LobsterId);
            var snail = inventory.Content.FindGrowth(ExcavationToolKind.Vacuum);
            economy.CreditIncome(150_000);

            Assert.That(tool.Companions.FleetCount, Is.EqualTo(1));
            Assert.That(tool.SelectEquipmentSlot(tool.EquipmentSlotForSpecies(octopus.id)), Is.False);
            Assert.That(shop.Buy(inventory, octopus.ownership), Is.EqualTo(EconomyResult.Success));
            Assert.That(shop.Buy(inventory, snail.ownership), Is.EqualTo(EconomyResult.Success));
            Assert.That(tool.Companions.FleetCount, Is.EqualTo(3));
            long balance = economy.Balance;
            Assert.That(shop.Buy(inventory, lobster.ownership), Is.EqualTo(EconomyResult.CapacityFull));
            Assert.That(shop.BuyFleetCreature(inventory, octopus, 2), Is.EqualTo(EconomyResult.CapacityFull));
            Assert.That(shop.Buy(inventory, octopus.ownership), Is.EqualTo(EconomyResult.MaxLevel));
            Assert.That(economy.Balance, Is.EqualTo(balance));
            Assert.That(shop.BuyShip(inventory), Is.EqualTo(EconomyResult.Success));
            Assert.That(shop.Buy(inventory, lobster.ownership), Is.EqualTo(EconomyResult.Success));

            FreezeForEquipment();
            Assert.That(tool.SelectEquipmentSlot(tool.EquipmentSlotForSpecies(octopus.id)), Is.True);
            Assert.That(tool.SelectedToolId, Is.EqualTo(octopus.id));
            yield return Tap(UnityEngine.InputSystem.Key.R);
            Assert.That(tool.SelectedToolId, Is.EqualTo(lobster.id));
            Assert.That(tool.ActiveSpecies, Is.SameAs(lobster));

            foreach (var growth in new[] { octopus, lobster })
            {
                for (int level = 2; level <= 5; level++)
                {
                    balance = economy.Balance;
                    Assert.That(shop.BuyGrowth(inventory, growth, level), Is.EqualTo(EconomyResult.Success));
                    Assert.That(tool.CreatureLevel(growth), Is.EqualTo(level));
                    Assert.That(shop.BuyGrowth(inventory, growth, level), Is.Not.EqualTo(EconomyResult.Success));
                    Assert.That(economy.Balance, Is.EqualTo(balance - growth.At(level).price));
                }

                balance = economy.Balance;
                Assert.That(shop.BuyFleetCreature(inventory, growth, 2), Is.EqualTo(EconomyResult.Success));
                Assert.That(shop.BuyFleetCreature(inventory, growth, 2), Is.Not.EqualTo(EconomyResult.Success));
                Assert.That(economy.Balance, Is.EqualTo(balance - growth.fleetPrice));
                Assert.That(tool.Companions.CaptureFleet().creatures.Single(row => row.id == FleetCreature.MakeId(growth.id, 2)).level,
                    Is.EqualTo(4));
            }
        }

        [UnityTest]
        public IEnumerator HandDiggerStrokeCommitsEveryContactAndConservesSand([ValueSource(nameof(ContactHandLevels))] int level)
        {
            GameplayRules.LegacySystems = false;
            yield return Load(Prototype);
            var tool = player.GetComponent<ExcavationTool>();
            var site = RequireLargeDig();
            var economy = SalvageWorld.Find(scene).Economy;
            var crab = inventory.Content.FindGrowth(ExcavationToolKind.Shovel);
            var octopus = inventory.Content.FindGrowth(CreatureGrowthDefinition.OctopusId);
            var lobster = inventory.Content.FindGrowth(CreatureGrowthDefinition.LobsterId);
            BuyDiggerLevel(economy, crab, level);
            BuyDiggerLevel(economy, octopus, level);
            BuyDiggerLevel(economy, lobster, level);

            long crabGrams = 0, lobsterGrams = 0;
            yield return Stroke(crab, 1, 45f, grams => crabGrams = grams);
            yield return Stroke(octopus, new[] { 1, 2, 4 }[level - 1], 49f, _ => { });
            yield return Stroke(lobster, level == 3 ? 2 : 1, 53f, grams => lobsterGrams = grams);
            Assert.That(lobsterGrams, Is.GreaterThan(crabGrams));

            IEnumerator Stroke(CreatureGrowthDefinition species, int expected, float z, Action<long> result)
            {
                PlaceForFleet(site, site.transform.position + new Vector3(9f, 0f, z));
                Assert.That(tool.SelectEquipmentSlot(tool.EquipmentSlotForSpecies(species.id)), Is.True);
                yield return null;
                Assert.That(tool.Target, Is.EqualTo(ExcavationTarget.Diggable));
                CreatureToolVisual visual = null;
                if (species.UsesContactRig)
                {
                    visual = player.GetComponentsInChildren<CreatureToolVisual>().Single(rig => rig.UsesContactRig);
                    yield return ClipAdvances(visual, "Equip");
                    yield return ClipAdvances(visual, "Idle");
                }
                long stockBefore = tool.Stock.Grams;
                long removedBefore = site.State.RemovedGrams;
                var frames = new List<int>();
                tool.Dug += OnDig;
                try
                {
                    tool.SetEquipmentProbeUse(true);
                    yield return null;
                    tool.SetEquipmentProbeUse(false);
                    if (visual != null)
                        yield return ClipAdvances(visual, CreatureDigStroke.Clip(species.id, expected, field: false));
                    yield return FleetWait(() => frames.Count > 0, 4d, species.id);
                    if (visual != null)
                    {
                        // The hand rig pins the bite in LateUpdate after the gameplay commit.
                        if (Time.frameCount == frames[0])
                            yield return null;
                        AssertBite(visual, species.id, expected, field: false);
                    }
                    for (int i = 0; i < 55; i++)
                        yield return null;
                    if (visual != null)
                        yield return ClipAdvances(visual, "Idle");
                }
                finally
                {
                    tool.SetEquipmentProbeUse(false);
                    tool.Dug -= OnDig;
                }
                Assert.That(frames, Has.Count.EqualTo(expected), species.id);
                Assert.That(frames.Distinct().Count(), Is.EqualTo(1), "Every cut belongs to the same update.");
                long gained = tool.Stock.Grams - stockBefore;
                Assert.That(gained, Is.Positive);
                Assert.That(site.State.RemovedGrams - removedBefore, Is.EqualTo(gained));
                result(gained);

                void OnDig(ExcavationToolDefinition definition, DigOutcome outcome, Vector3 point)
                {
                    if (definition.Species == species)
                        frames.Add(Time.frameCount);
                }
            }
        }

        [UnityTest]
        public IEnumerator HandContactCanSkipABlockedArmAndStopsAtFullStock()
        {
            GameplayRules.LegacySystems = false;
            yield return Load(Prototype);
            var tool = player.GetComponent<ExcavationTool>();
            var site = RequireLargeDig();
            var growth = inventory.Content.FindGrowth(CreatureGrowthDefinition.OctopusId);
            BuyDiggerLevel(SalvageWorld.Find(scene).Economy, growth, 2);
            Assert.That(tool.SelectEquipmentSlot(tool.EquipmentSlotForSpecies(growth.id)), Is.True);
            Vector3 centre = site.transform.position + new Vector3(9f, 0f, 49f);
            PlaceForFleet(site, centre);
            Vector3 blockedPoint = centre - Vector3.forward * growth.At(2).digReach;
            Assert.That(site.TryGroundHeight(blockedPoint, out blockedPoint.y), Is.True);
            var barrier = new GameObject("Blocked arm test");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(barrier, scene);
            barrier.transform.position = blockedPoint + Vector3.up * 0.22f;
            barrier.AddComponent<BoxCollider>().size = new Vector3(0.15f, 0.40f, 0.16f);
            Physics.SyncTransforms();

            int cuts = 0;
            Vector3 dugPoint = default;
            tool.Dug += Cut;
            try
            {
                tool.SetEquipmentProbeUse(true);
                yield return null;
                tool.SetEquipmentProbeUse(false);
                yield return FleetWait(() => cuts > 0, 4d, "The other arm can still dig.");
                Assert.That(cuts, Is.EqualTo(1));
                Assert.That(dugPoint.z, Is.GreaterThan(centre.z));
                long full = tool.Stock.Grams;
                Assert.That(full, Is.Positive);
                tool.Stock.CapacityGrams = full;
                for (int i = 0; i < 40; i++)
                    yield return null;
                tool.SetEquipmentProbeUse(true);
                for (int i = 0; i < 40; i++)
                    yield return null;
                Assert.That(cuts, Is.EqualTo(1));
                Assert.That(tool.Stock.Grams, Is.EqualTo(full));
                Assert.That(tool.Target, Is.EqualTo(ExcavationTarget.Full));
            }
            finally
            {
                tool.SetEquipmentProbeUse(false);
                tool.Dug -= Cut;
                UnityEngine.Object.Destroy(barrier);
            }

            void Cut(ExcavationToolDefinition definition, DigOutcome outcome, Vector3 point)
            {
                cuts++;
                dugPoint = point;
            }
        }

        [UnityTest]
        public IEnumerator ContactDiggersReserveEachArmAndDeliverToTheShellOnce()
        {
            GameplayRules.LegacySystems = false;
            Time.captureDeltaTime = 0.10f;
            yield return Load(Prototype);
            var tool = player.GetComponent<ExcavationTool>();
            var commands = tool.Companions;
            var site = RequireLargeDig();
            var economy = SalvageWorld.Find(scene).Economy;
            var boat = InScene<BoatSedimentProcessor>().Single();
            foreach (string species in ContactSpecies)
                BuyDiggerLevel(economy, inventory.Content.FindGrowth(species), 4);

            Vector3 centre = site.transform.position + new Vector3(12f, 0f, 46f);
            PlaceForFleet(site, centre);
            Assert.That(commands.TryCreateArea(site, centre, Vector2.one * 12f, out string area), Is.True);
            var diggers = new List<CreatureCompanion>();
            foreach (string species in ContactSpecies)
            {
                Assert.That(commands.TryAssignArea(species, area, out string message), Is.True, message);
                diggers.Add(commands.Get(species));
            }
            Assert.That(economy.Balance, Is.Zero);

            var claimCounts = new int[diggers.Count];
            var claims = new HashSet<int>();
            var cutsPerFrame = new Dictionary<int, int>();
            site.Dug += CountCut;
            try
            {
                yield return FleetWait(() =>
                {
                    AssertExclusiveClaims(diggers, claims);
                    for (int i = 0; i < diggers.Count; i++)
                        claimCounts[i] = Mathf.Max(claimCounts[i], diggers[i].ClaimedCells.Count);
                    return diggers.All(actor => actor.Stock.Grams > 0) && claimCounts[0] == 4 && claimCounts[1] == 2;
                }, 35d, "Both species claim their full stroke and store sand.");
            }
            finally
            {
                site.Dug -= CountCut;
            }
            Assert.That(cutsPerFrame.Values.Max(), Is.GreaterThan(1));
            foreach (var digger in diggers)
                digger.Stock.CapacityGrams = digger.Stock.Grams;
            yield return FleetWait(() =>
            {
                AssertExclusiveClaims(diggers, claims);
                return diggers.All(actor => actor.Stock.Grams == 0);
            }, 145d, "Both companions deliver to the shell.");
            Assert.That(economy.Balance, Is.Positive);
            long paid = economy.Balance;
            foreach (var digger in diggers)
            {
                Assert.That(commands.TryCancelArea(digger.CreatureId), Is.True);
                Assert.That(digger.ClaimedCells, Is.Empty);
            }
            for (int frame = 0; frame < 30; frame++)
                yield return null;
            Assert.That(economy.Balance, Is.EqualTo(paid));
            AssertFleetMass(tool, boat, economy);

            void CountCut(DigOutcome result, Vector3 point)
            {
                cutsPerFrame.TryGetValue(Time.frameCount, out int count);
                cutsPerFrame[Time.frameCount] = count + 1;
            }
        }

        [UnityTest]
        public IEnumerator FullAssignedContactDiggerStaysForTheWholeWhaleHandoff([ValueSource(nameof(ContactSpecies))] string species)
        {
            GameplayRules.LegacySystems = false;
            Time.captureDeltaTime = 0.11f; // Both authored bite times fall between these updates.
            yield return Load(Prototype);
            var tool = player.GetComponent<ExcavationTool>();
            var commands = tool.Companions;
            var site = RequireLargeDig();
            var economy = SalvageWorld.Find(scene).Economy;
            var growth = inventory.Content.FindGrowth(species);
            BuyDiggerLevel(economy, growth, 4);
            var grid = site.State.Grid;
            Vector3 centre = site.transform.position +
                new Vector3(grid.CellsX * 0.5f, 0f, grid.CellsZ * 0.5f) * grid.Spacing;
            PlaceForFleet(site, centre);
            Assert.That(commands.TryCreateArea(site, centre, Vector2.one * commands.MaxDigAreaSize, out string area), Is.True);
            var whale = BuyWhale(commands, economy, 4);
            Assert.That(commands.TryAssignArea(species, area, out string message), Is.True, message);
            var digger = commands.Get(species);
            var visual = digger.GetComponentInChildren<CreatureToolVisual>(true);
            site.enabled = false;
            try
            {
                yield return ClipAdvances(visual, "Wait");
                Assert.That(digger.ClaimedCells, Is.Empty);
            }
            finally
            {
                site.enabled = true;
            }
            int points = growth.At(4).DigPoints;
            string digClip = CreatureDigStroke.Clip(species, points, field: true);
            var cutPoints = new HashSet<Vector3>();
            int cuts = 0, biteFrame = -1;
            site.Dug += FirstAreaBite;
            try
            {
                yield return ClipAdvances(visual, digClip, 35d);
                yield return FleetWait(() => cuts > 0, 4d, "The worker reaches the first bite with all contacts.");
                Assert.That(cuts, Is.EqualTo(points));
                Assert.That(cutPoints, Has.Count.EqualTo(points));
            }
            finally
            {
                site.Dug -= FirstAreaBite;
            }
            PlaceWhaleAtService(whale, digger.transform.position, shell: false);
            Assert.That(commands.TryWhaleOrder(whale.CreatureId, WhaleOrder.ToggleAutoHaul, out message), Is.True, message);
            digger.Stock.CapacityGrams = digger.Stock.Grams;
            yield return ClipAdvances(visual, "Wait", 5d);

            // The area keeps claimable cells, so a released worker could walk off while the whale is still loading.
            yield return FleetWait(() => whale.Phase == WhalePhase.Collecting && whale.TargetDiggerId == digger.CreatureId,
                240d, "A whale started collecting from the full digger.");
            long load = digger.Stock.Grams;
            Assert.That(load, Is.Positive);
            Vector3 handoff = digger.transform.position;
            while (whale.Phase == WhalePhase.Collecting && whale.TargetDiggerId == digger.CreatureId)
            {
                Assert.That(digger.ClaimedCells.Count, Is.Zero, "No new cells while the whale loads.");
                Assert.That(Vector3.Distance(digger.transform.position, handoff), Is.LessThan(0.05f), "The worker stays put.");
                yield return null;
            }
            Assert.That(digger.Stock.Grams, Is.Zero, "The whale took the whole load before the worker resumed.");
            Assert.That(whale.Stock.Grams, Is.GreaterThanOrEqualTo(load));
            site.Dug += ResumedBite;
            try
            {
                yield return FleetWait(() => digger.Stock.Grams > 0, 25d, "The first stroke after Transfer commits.");
            }
            finally
            {
                site.Dug -= ResumedBite;
            }
            AssertFleetMass(tool, InScene<BoatSedimentProcessor>().Single(), economy);

            void FirstAreaBite(DigOutcome result, Vector3 point)
            {
                AssertBite(visual, species, points, field: true);
                if (biteFrame < 0)
                    biteFrame = Time.frameCount;
                Assert.That(Time.frameCount, Is.EqualTo(biteFrame));
                cutPoints.Add(point);
                cuts++;
            }

            void ResumedBite(DigOutcome result, Vector3 point) =>
                AssertBite(visual, species, digger.ClaimedCells.Count, field: true);
        }

        [UnityTest]
        public IEnumerator FullOctopusDeliversWhenTheAutoWhaleIsAlreadyDelivering()
        {
            GameplayRules.LegacySystems = false;
            Time.captureDeltaTime = 0.1f;
            yield return Load(Prototype);
            var commands = player.GetComponent<ExcavationTool>().Companions;
            var site = RequireLargeDig();
            var economy = SalvageWorld.Find(scene).Economy;
            var octopus = inventory.Content.FindGrowth(CreatureGrowthDefinition.OctopusId);
            BuyDiggerLevel(economy, octopus, 4);
            Vector3 centre = site.transform.position + new Vector3(10f, 0f, 49f);
            PlaceForFleet(site, centre);
            Assert.That(commands.TryCreateArea(site, centre, Vector2.one * 8f, out string area), Is.True);
            var whale = BuyWhale(commands, economy, 4);
            var cut = new DigBrush(8f, 51f, 0.8f, 0.15f, targetGrams: 25_000, mask: DigMask.Disc);
            Assert.That(site.State.Dig(site.State.NextCommandId, cut, whale.Stock).Result, Is.EqualTo(DigResult.Dug));
            Assert.That(whale.Stock.Free, Is.Positive);
            Assert.That(commands.TryWhaleOrder(whale.CreatureId, WhaleOrder.ToggleAutoHaul, out string message), Is.True, message);
            yield return FleetWait(() => whale.Phase == WhalePhase.GoingToShip, 3d, "The whale is carrying a partial load to the ship.");

            Assert.That(commands.TryAssignArea(octopus.id, area, out message), Is.True, message);
            var digger = commands.Get(octopus.id);
            LoadFleetSand(site, digger, 10f, 51f, 25_000);
            digger.Stock.CapacityGrams = digger.Stock.Grams;
            yield return FleetWait(() => digger.State == CompanionState.GoingToDelivery, 1d,
                "The full octopus starts its own delivery while the whale is outbound.");
        }

        [UnityTest]
        public IEnumerator WhaleCollectsFromContactDiggerMouth([ValueSource(nameof(ContactSpecies))] string species)
        {
            GameplayRules.LegacySystems = false;
            Time.captureDeltaTime = 0.05f;
            yield return Load(Prototype);
            var tool = player.GetComponent<ExcavationTool>();
            var commands = tool.Companions;
            var site = RequireLargeDig();
            var economy = SalvageWorld.Find(scene).Economy;
            BuyDiggerLevel(economy, inventory.Content.FindGrowth(species), 4);
            PlaceForFleet(site, site.transform.position + new Vector3(8f, 0f, 51f));
            Assert.That(commands.TryDeploy(species, out string message), Is.True, message);
            Assert.That(commands.TryOrder(species, CompanionOrder.Wait, out message), Is.True, message);
            var digger = commands.Get(species);
            LoadFleetSand(site, digger, 8f, 51f, 25_350);
            long cargo = digger.Stock.Grams;
            var whale = BuyWhale(commands, economy, 1);
            PlaceWhaleAtService(whale, digger.transform.position, shell: false);
            Assert.That(commands.TryWhaleOrder(whale.CreatureId, WhaleOrder.Collect, out message, species), Is.True, message);
            yield return FleetWait(() => whale.Stock.Grams > 0, 12d, "Whale received sand.");
            yield return null;
            Assert.That(digger.TransferSocket.name, Is.EqualTo("MouthTip"));
            var visual = digger.GetComponentInChildren<CreatureToolVisual>();
            Assert.That(visual.CurrentClip.name, Is.EqualTo("Transfer"));
            yield return ClipAdvances(visual, "Transfer");
            yield return FleetWait(() => digger.Stock.Grams == 0, 6d, "Whale received the full load.");
            yield return ClipAdvances(visual, "Wait");
            Assert.That(whale.Stock.Grams, Is.EqualTo(cargo));
            Assert.That(WhaleEffect(whale, "EmittedSandGrams"), Is.EqualTo(cargo));
            AssertFleetMass(tool, InScene<BoatSedimentProcessor>().Single(), economy);
        }

        [UnityTest]
        public IEnumerator RecallCancelsContactDiggerTransferOnTheNextUpdate([ValueSource(nameof(ContactSpecies))] string species)
        {
            GameplayRules.LegacySystems = false;
            Time.captureDeltaTime = 0.05f;
            yield return Load(Prototype);
            var tool = player.GetComponent<ExcavationTool>();
            var commands = tool.Companions;
            var site = RequireLargeDig();
            var economy = SalvageWorld.Find(scene).Economy;
            BuyDiggerLevel(economy, inventory.Content.FindGrowth(species), 4);
            PlaceForFleet(site, site.transform.position + new Vector3(8f, 0f, 51f));
            Assert.That(commands.TryDeploy(species, out string message), Is.True, message);
            Assert.That(commands.TryOrder(species, CompanionOrder.Wait, out message), Is.True, message);
            var digger = commands.Get(species);
            LoadFleetSand(site, digger, 8f, 51f, 25_350);
            var whale = BuyWhale(commands, economy, 1);
            PlaceWhaleAtService(whale, digger.transform.position, shell: false);
            Assert.That(commands.TryWhaleOrder(whale.CreatureId, WhaleOrder.Collect, out message, species), Is.True, message);
            yield return FleetWait(() => whale.Stock.Grams > 0, 12d, "The first transfer tick moves sand.");
            Assert.That(digger.Stock.Grams, Is.Positive, "The handoff is still in progress.");

            PlaceForFleet(site, site.transform.position + new Vector3(13f, 0f, 49f));
            Vector3 start = digger.transform.position;
            long collected = whale.Stock.Grams;
            Assert.That(commands.TryOrder(species, CompanionOrder.Recall, out message), Is.True, message);
            Assert.That(digger.State, Is.EqualTo(CompanionState.Returning));
            yield return null;

            Vector3 step = Vector3.ProjectOnPlane(digger.transform.position - start, Vector3.up);
            Assert.That(step.sqrMagnitude > 0.000001f || digger.IsShortSwimming, Is.True, "Recall starts on the next update.");
            Assert.That(digger.GetComponentInChildren<CreatureToolVisual>().CurrentClip.name, Is.Not.EqualTo("Transfer"));
            Assert.That(whale.Stock.Grams, Is.EqualTo(collected));
            AssertFleetMass(tool, InScene<BoatSedimentProcessor>().Single(), economy);
        }

        [UnityTest]
        public IEnumerator ContactDiggerFollowsTurnsCarriesAndRestoresWait([ValueSource(nameof(ContactSpecies))] string species)
        {
            GameplayRules.LegacySystems = false;
            yield return Load(Prototype);
            var commands = player.GetComponent<ExcavationTool>().Companions;
            var site = RequireLargeDig();
            var economy = SalvageWorld.Find(scene).Economy;
            BuyDiggerLevel(economy, inventory.Content.FindGrowth(species), 4);
            PlaceForFleet(site, site.transform.position + new Vector3(10f, 0f, 49f));
            Assert.That(commands.TryDeploy(species, out string message), Is.True, message);
            var actor = commands.Get(species);
            var visual = actor.GetComponentInChildren<CreatureToolVisual>();
            Vector3 heading = Vector3.ProjectOnPlane(actor.transform.forward, Vector3.up).normalized;
            PlaceFollowGoal(actor.transform.position);
            yield return ClipAdvances(visual, "Idle");

            actor.transform.Rotate(Vector3.up, 65f, Space.World);
            yield return ClipAdvances(visual, "Turn");
            yield return ClipAdvances(visual, "Idle");

            PlaceFollowGoal(actor.transform.position + heading * 3f);
            yield return ClipAdvances(visual, "Walk");
            LoadFleetSand(site, actor, 8f, 51f, 25_000);
            actor.Stock.CapacityGrams = actor.Stock.Grams * 2;
            yield return ClipAdvances(visual, "Carry");
            AssertGaitClipPhases(visual);

            Assert.That(commands.TryOrder(species, CompanionOrder.Wait, out message), Is.True, message);
            yield return ClipAdvances(visual, "Wait");
            Vector3 centre = site.transform.position + new Vector3(9f, 0f, 45f);
            Assert.That(commands.TryCreateArea(site, centre, Vector2.one * 4f, out string area), Is.True);
            Assert.That(commands.TryAssignArea(species, area, out message), Is.True, message);
            yield return ClipAdvances(visual, "Carry");
            Assert.That(actor.AreaId, Is.EqualTo(area));
            Assert.That(actor.ClaimedCell, Is.GreaterThanOrEqualTo(0));
            Assert.That(actor.State, Is.EqualTo(CompanionState.MovingToTarget));

            Assert.That(commands.TryOrder(species, CompanionOrder.Wait, out message), Is.True, message);
            yield return ClipAdvances(visual, "Wait");
            Assert.That(visual.CurrentClipWeight, Is.GreaterThan(0f).And.LessThan(1f));
            yield return FleetWait(() => visual.CurrentClipWeight >= 0.9999f, 1d, "Wait completes its crossfade.");
            Saves.SaveOnExit();
            yield return Load(Prototype);
            Assert.That(Saves.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            actor = player.GetComponent<ExcavationTool>().Companions.Get(species);
            Assert.That(actor.State, Is.EqualTo(CompanionState.Waiting));
            yield return ClipAdvances(actor.GetComponentInChildren<CreatureToolVisual>(), "Wait");

            void PlaceFollowGoal(Vector3 goal)
            {
                Quaternion facing = Quaternion.LookRotation(heading);
                player.GetComponent<FirstPersonLook>().SetView(facing.eulerAngles.y, 20f);
                Place(goal + heading * 2.5f + Vector3.up * 1.3f, facing);
            }
        }

        [UnityTest]
        public IEnumerator LevelFiveRiderDigsAndDismounts([ValueSource(nameof(ContactSpecies))] string species)
        {
            GameplayRules.LegacySystems = false;
            yield return Load(Prototype);
            var tool = player.GetComponent<ExcavationTool>();
            var site = RequireLargeDig();
            var economy = SalvageWorld.Find(scene).Economy;
            var growth = inventory.Content.FindGrowth(species);
            BuyDiggerLevel(economy, growth, 5);
            PlaceForFleet(site, site.transform.position + new Vector3(12f, 0f, 49f));
            Assert.That(tool.Companions.TryDeploy(species, out string message), Is.True, message);
            var actor = tool.Companions.Get(species);
            Physics.SyncTransforms();
            var mountTarget = actor.GetComponent<BoxCollider>();
            Assert.That(mountTarget, Is.Not.Null);
            Assert.That(mountTarget.enabled && mountTarget.isTrigger, Is.True);
            Bounds target = mountTarget.bounds;
            foreach (var side in new[] { Vector3.right, Vector3.left, Vector3.back, Vector3.forward })
            {
                // Start outside the trigger and far enough from the seabed for the player's capsule.
                float edge = side.x != 0f ? target.extents.x : target.extents.z;
                Vector3 eye = target.center + side * (edge + 1.2f);
                if (!site.TryGroundHeight(eye, out float ground))
                    continue;
                eye.y = Mathf.Max(eye.y, ground + 1.9f);
                PlaceEye(eye, target.center);
                yield return null;
                if (ReferenceEquals(interactor.Current, actor))
                    break;
            }
            Assert.That(interactor.Current, Is.SameAs(actor), "The mount prompt must be reachable from outside the body target.");
            swim.enabled = true;
            interactor.Interact();
            Assert.That(tool.Companions.Mounted, Is.SameAs(actor));
            var visual = actor.GetComponentInChildren<CreatureToolVisual>();
            yield return ClipAdvances(visual, "Idle");
            Vector3 posePosition = actor.transform.position;
            Quaternion poseRotation = actor.transform.rotation;
            try
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
                yield return null;
                yield return ClipAdvances(visual, "Walk");
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.A));
                yield return null;
                yield return ClipAdvances(visual, "Turn");
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.D));
                yield return null;
                yield return ClipAdvances(visual, "TurnRight");
            }
            finally
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            }
            yield return ClipAdvances(visual, "Idle");
            actor.transform.SetPositionAndRotation(posePosition, poseRotation);
            Physics.SyncTransforms();
            int contacts = 0;
            long removed = site.State.RemovedGrams;
            tool.RideDug += CountCut;
            try
            {
                yield return Click(MouseButton.Left);
                yield return ClipAdvances(visual, CreatureDigStroke.Clip(species, growth.At(5).DigPoints, field: true));
                yield return FleetWait(() => contacts > 0, 4d, "Mounted strike contacts.");
                yield return ClipAdvances(visual, "Idle");
                Assert.That(contacts, Is.EqualTo(growth.At(5).DigPoints));
                Assert.That(site.State.RemovedGrams - removed, Is.EqualTo(actor.Stock.Grams));
                Assert.That(actor.TryDismount(), Is.True);
                Assert.That(tool.IsMounted, Is.False);
            }
            finally
            {
                tool.RideDug -= CountCut;
            }
            Assert.That(actor.ClaimedCells, Is.Empty);

            void CountCut(CreatureCompanion ridden, DigOutcome outcome, Vector3 point, Vector3 normal)
            {
                if (ridden == actor && outcome.ChangedSamples > 0)
                {
                    AssertBite(visual, species, growth.At(5).DigPoints, field: true);
                    contacts++;
                }
            }
        }

        [UnityTest]
        public IEnumerator ContactDiggerSaveRestoresSpeciesInstanceLevelStockAndArea()
        {
            GameplayRules.LegacySystems = false;
            yield return Load(Prototype);
            var tool = player.GetComponent<ExcavationTool>();
            var commands = tool.Companions;
            var economy = SalvageWorld.Find(scene).Economy;
            var site = RequireLargeDig();
            var octopus = inventory.Content.FindGrowth(CreatureGrowthDefinition.OctopusId);
            var lobster = inventory.Content.FindGrowth(CreatureGrowthDefinition.LobsterId);
            Assert.That(octopus.IsOwned(economy), Is.False);
            Assert.That(lobster.IsOwned(economy), Is.False);
            BuyDiggerLevel(economy, octopus, 1);
            BuyDiggerLevel(economy, lobster, 4);
            economy.CreditIncome(octopus.fleetPrice + octopus.At(5).price);
            string copy = FleetCreature.MakeId(octopus.id, 2);
            Assert.That(commands.TryBuyExtra(octopus, 2), Is.EqualTo(EconomyResult.Success));
            Assert.That(commands.TryUpgrade(copy, 5), Is.EqualTo(EconomyResult.Success));

            Vector3 centre = site.transform.position + new Vector3(10f, 0f, 46f);
            PlaceForFleet(site, centre);
            Assert.That(commands.TryCreateArea(site, centre, new Vector2(10f, 10f), out string area), Is.True);
            var ids = new[] { copy, lobster.id };
            var grams = new long[ids.Length];
            for (int i = 0; i < ids.Length; i++)
            {
                Assert.That(commands.TryAssignArea(ids[i], area, out string message), Is.True, message);
                var actor = commands.Get(ids[i]);
                LoadFleetSand(site, actor, 8f + i * 2f, 48f, 24_250 + i * 2_000);
                grams[i] = actor.Stock.Grams;
            }
            Assert.That(tool.SelectEquipmentSlot(tool.EquipmentSlotForSpecies(octopus.id)), Is.True);
            Saves.SaveOnExit();
            yield return Load(Prototype);

            tool = player.GetComponent<ExcavationTool>();
            Assert.That(Saves.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            Assert.That(tool.SelectedToolId, Is.EqualTo(octopus.id));
            Assert.That(tool.CreatureLevel(octopus), Is.EqualTo(1));
            for (int i = 0; i < ids.Length; i++)
            {
                var actor = tool.Companions.Get(ids[i]);
                Assert.That(actor, Is.Not.Null, ids[i]);
                Assert.That(actor.Growth.id, Is.EqualTo(i == 0 ? octopus.id : lobster.id));
                Assert.That(actor.Level, Is.EqualTo(i == 0 ? 5 : 4));
                Assert.That(actor.Stock.Grams, Is.EqualTo(grams[i]));
                Assert.That(actor.AreaId, Is.EqualTo(area));
            }
            AssertExclusiveClaims(ids.Select(tool.Companions.Get).ToArray(), new HashSet<int>());
            var held = player.GetComponentsInChildren<CreatureToolVisual>().Single(rig => rig.UsesContactRig);
            yield return ClipAdvances(held, "Idle");
            foreach (string id in ids)
            {
                var actor = tool.Companions.Get(id);
                var visual = actor.GetComponentInChildren<CreatureToolVisual>(true);
                yield return FleetWait(() => actor.State == CompanionState.Digging && actor.ClaimedCells.Count > 0 &&
                    visual.CurrentClip.name == CreatureDigStroke.Clip(actor.Growth.id, actor.ClaimedCells.Count, field: true),
                    35d, "Restored worker starts the clip for its reclaimed cells.");
                yield return ClipAdvances(visual, visual.CurrentClip.name);
            }
        }

        [UnityTest]
        public IEnumerator MixedDiggerFleetPreservesMassAndUniqueClaims([ValueSource(nameof(MixedFleetCounts))] int count)
        {
            GameplayRules.LegacySystems = false;
            Time.captureDeltaTime = 0.1f;
            yield return Load(Prototype);
            var tool = player.GetComponent<ExcavationTool>();
            var commands = tool.Companions;
            var site = RequireLargeDig();
            var economy = SalvageWorld.Find(scene).Economy;
            var boat = InScene<BoatSedimentProcessor>().Single();
            var ship = commands.Ship;
            economy.Restore(new EconomySaveData
                { upgrades = new[] { new UpgradeLevelSaveData { upgradeId = ship.id, level = ship.MaxLevel } } });
            PlaceForFleet(site, site.transform.position + new Vector3(12f, 0f, 47f));
            Assert.That(commands.DeveloperAssignMixedFleet(site, count, out string message), Is.True, message);
            Assert.That(commands.FleetCount, Is.EqualTo(count));
            var diggers = InScene<CreatureCompanion>().ToArray();
            var whales = InScene<WhaleCompanion>().ToArray();
            Assert.That(diggers.Length + whales.Length, Is.EqualTo(count));
            Assert.That(whales, Is.Not.Empty);
            Assert.That(diggers.Select(actor => actor.Growth.id).Distinct().Count(), Is.EqualTo(4));
            foreach (var actor in diggers)
                actor.Stock.CapacityGrams = 500_000;

            var frames = new List<double>(3000);
            var claimed = new HashSet<int>(count * CreatureGrowthLevel.MaxDigPoints);
            bool octopusClaimedFour = false, lobsterClaimedTwo = false;
            long gcBytes = 0;
            long maxGcBytes = 0;
            var frameGc = new List<long>(3000);
            int spikeFrames = 0, saveSpikes = 0;
            long largestNonSaveSpike = 0, saves = Saves.SaveSequence;
            using var allocations = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            double end = Time.timeAsDouble + 280d;
            while (Time.timeAsDouble < end)
            {
                double start = Time.realtimeSinceStartupAsDouble;
                yield return null;
                frames.Add((Time.realtimeSinceStartupAsDouble - start) * 1000d);
                if (allocations.Valid)
                {
                    long frameBytes = allocations.LastValue;
                    gcBytes += frameBytes;
                    maxGcBytes = Math.Max(maxGcBytes, frameBytes);
                    frameGc.Add(frameBytes);
                    bool saved = Saves.SaveSequence != saves;
                    saves = Saves.SaveSequence;
                    if (frameBytes > 1_000_000)
                    {
                        spikeFrames++;
                        if (saved)
                            saveSpikes++;
                        else
                            largestNonSaveSpike = Math.Max(largestNonSaveSpike, frameBytes);
                    }
                }
                AssertExclusiveClaims(diggers, claimed);
                foreach (var actor in diggers)
                {
                    if (actor.Growth.id == CreatureGrowthDefinition.OctopusId && actor.ClaimedCells.Count == 4)
                        octopusClaimedFour = true;
                    if (actor.Growth.id == CreatureGrowthDefinition.LobsterId && actor.ClaimedCells.Count == 2)
                        lobsterClaimedTwo = true;
                }
            }
            frames.Sort();
            int p99 = Mathf.CeilToInt(frames.Count * 0.99f) - 1;
            string gc = allocations.Valid
                ? FormattableString.Invariant($"avgGcBytes={gcBytes / (double)frames.Count:F0} p50GcBytes={Median(frameGc)} p90GcBytes={Percentile(frameGc, 0.9f)} maxGcBytes={maxGcBytes} spikeFrames={spikeFrames} saveSpikes={saveSpikes} largestNonSaveSpike={largestNonSaveSpike}")
                : "gcCounter=unavailable";
            Debug.Log(FormattableString.Invariant($"[MixedFleetStress] total={count} diggers={diggers.Length} whales={whales.Length} avgMs={frames.Average():F2} p99Ms={frames[p99]:F2} maxMs={frames[^1]:F2} {gc} paid={economy.Balance}"));
            Assert.That(octopusClaimedFour && lobsterClaimedTwo, Is.True);

            // Steady-state allocation: a few setup or terrain-publication frames dominate the average.
            static long Median(List<long> values) => Percentile(values, 0.5f);
            static long Percentile(List<long> values, float fraction)
            {
                if (values.Count == 0)
                    return 0;
                values.Sort();
                return values[Mathf.Clamp(Mathf.CeilToInt(values.Count * fraction) - 1, 0, values.Count - 1)];
            }
            Assert.That(tool.Stock.DepositedGrams, Is.Positive);
            AssertFleetMass(tool, boat, economy);
        }

        private BoatTerminal NewDiggerShop() =>
            InScene<BoatTerminal>().Single(terminal => terminal.Kind == BoatTerminalKind.Shop);

        // ATL-C05-A balance evidence (draft data): three Sv4 diggers of one species in one 8 x 8 m area, with and
        // without an auto-hauling whale. Logs dug and delivered litres per minute and the area completion time.
        private static readonly string[] EfficiencyCases =
        {
            "creature.crab/0", "creature.crab/1", "creature.snail/0", "creature.snail/1",
            CreatureGrowthDefinition.OctopusId + "/0", CreatureGrowthDefinition.OctopusId + "/1",
            CreatureGrowthDefinition.LobsterId + "/0", CreatureGrowthDefinition.LobsterId + "/1"
        };

        // ATL-C05-A balance evidence (draft data): three Sv4 diggers of one species in one 8 x 8 m area, with and
        // without an auto-hauling whale. Logs dug and delivered litres per minute and the area completion time.
        // Each case starts from a fresh save; compare the [SpeciesEfficiency] lines across cases.
        [UnityTest]
        public IEnumerator SpeciesEfficiencyComparesDugDeliveredAndAreaCompletion([ValueSource(nameof(EfficiencyCases))] string spec)
        {
            const double seconds = 240d;
            string species = spec.Split('/')[0];
            int whales = int.Parse(spec.Split('/')[1]);
            double litresDug = 0d, litresDelivered = 0d, complete = double.NaN;
            yield return MeasureSpecies(species, whales, seconds, (a, b, c) => (litresDug, litresDelivered, complete) = (a, b, c));
            Debug.Log(FormattableString.Invariant(
                $"[SpeciesEfficiency] species={species} diggers=3 whales={whales} dugLitresPerMinute={litresDug:F1} deliveredLitresPerMinute={litresDelivered:F1} areaComplete={(double.IsNaN(complete) ? $">{seconds:F0}" : complete.ToString("F0"))}s"));
            Assert.That(litresDug, Is.Positive);
            // Draft balance after ATL-C05-A-R01 (stroke matches the clip length); +-10% guards later changes.
            double baseline = species switch
            {
                CreatureGrowthDefinition.OctopusId => whales == 0 ? 13_189d : 13_585d,
                CreatureGrowthDefinition.LobsterId => whales == 0 ? 13_313d : 13_952d,
                _ => 0d
            };
            if (baseline > 0d)
                Assert.That(litresDug, Is.InRange(baseline * 0.9d, baseline * 1.1d));
        }

        private static IEnumerator ClipAdvances(CreatureToolVisual visual, string clip, double timeout = 4d)
        {
            Assert.That(visual, Is.Not.Null);
            double end = Time.timeAsDouble + timeout;
            float previous = float.NaN;
            while (Time.timeAsDouble < end)
            {
                if (visual.isActiveAndEnabled && visual.CurrentClip.name == clip)
                {
                    float sample = visual.CurrentClipTime;
                    Assert.That(sample, Is.InRange(0f, visual.CurrentClip.length));
                    if (Mathf.Abs(sample - previous) > 0.0001f)
                        yield break;
                    previous = sample;
                }
                else
                    previous = float.NaN;
                yield return null;
            }
            Assert.Fail($"{clip} did not advance before the timeout. Current clip: {visual.CurrentClip.name}.");
        }

        private static void AssertBite(CreatureToolVisual visual, string species, int points, bool field)
        {
            Assert.That(visual.CurrentClip.name, Is.EqualTo(CreatureDigStroke.Clip(species, points, field)));
            Assert.That(visual.CurrentClipTime, Is.EqualTo(CreatureDigStroke.Bite(species, points, field) * visual.CurrentClip.length)
                .Within(0.0001f));
            Assert.That(visual.CurrentClipWeight, Is.EqualTo(1f).Within(0.0001f));
        }

        private IEnumerator MeasureSpecies(string species, int whaleCount, double seconds, Action<double, double, double> result)
        {
            GameplayRules.LegacySystems = false;
            Time.captureDeltaTime = 0.1f;
            yield return Load(Prototype);
            var tool = player.GetComponent<ExcavationTool>();
            var commands = tool.Companions;
            var site = RequireLargeDig();
            var economy = SalvageWorld.Find(scene).Economy;
            var growth = inventory.Content.FindGrowth(species);
            BuyDiggerLevel(economy, growth, 4);
            var grid = site.State.Grid;
            Vector3 centre = site.transform.position + new Vector3(grid.CellsX * 0.5f, 0f, grid.CellsZ * 0.5f) * grid.Spacing;
            PlaceForFleet(site, centre);
            Assert.That(commands.TryCreateArea(site, centre, Vector2.one * 8f, out string area), Is.True);
            Assert.That(commands.TryDeploy(growth.id, out string message), Is.True, message);
            var ids = new List<string> { growth.id };
            for (int i = 0; i < 2; i++)
            {
                int number = commands.NextFleetNumber(growth);
                economy.CreditIncome(growth.fleetPrice);
                Assert.That(commands.TryBuyExtra(growth, number), Is.EqualTo(EconomyResult.Success));
                ids.Add(FleetCreature.MakeId(growth.id, number));
            }
            foreach (string id in ids)
                Assert.That(commands.TryAssignArea(id, area, out message), Is.True, message);
            for (int i = 0; i < whaleCount; i++)
            {
                var whale = BuyWhale(commands, economy, 4);
                Assert.That(commands.TryWhaleOrder(whale.CreatureId, WhaleOrder.ToggleAutoHaul, out message), Is.True, message);
            }
            var areas = (System.Collections.IEnumerable)typeof(CreatureCompanionCommands).GetField("areas", PrivateInstance).GetValue(commands);
            DigArea grid0 = areas.Cast<object>().Select(item => (DigArea)item.GetType()
                .GetField("Grid", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public |
                    System.Reflection.BindingFlags.Instance).GetValue(item)).Single(candidate => candidate.Id == area);

            long removed = site.State.RemovedGrams, delivered = tool.Stock.DepositedGrams;
            double start = Time.timeAsDouble, complete = double.NaN, end = start + seconds;
            while (Time.timeAsDouble < end)
            {
                yield return null;
                if (double.IsNaN(complete) && grid0.IsComplete)
                    complete = Time.timeAsDouble - start;
            }
            var boat = InScene<BoatSedimentProcessor>().Single();
            double minutes = seconds / 60d;
            result((site.State.RemovedGrams - removed) / (double)boat.Density / minutes,
                (tool.Stock.DepositedGrams - delivered) / (double)boat.Density / minutes, complete);
            AssertFleetMass(tool, boat, economy);
        }

        private void BuyDiggerLevel(OperationEconomy economy, CreatureGrowthDefinition growth, int target)
        {
            var shop = NewDiggerShop();
            if (!growth.IsOwned(economy))
            {
                economy.CreditIncome(growth.ownership.At(2).price);
                Assert.That(shop.Buy(inventory, growth.ownership), Is.EqualTo(EconomyResult.Success),
                    $"Unlock {growth.id} while the diver is in range of the shop.");
            }
            for (int level = 2; level <= target; level++)
            {
                economy.CreditIncome(growth.At(level).price);
                Assert.That(shop.BuyGrowth(inventory, growth, level), Is.EqualTo(EconomyResult.Success),
                    $"Buy {growth.id} level {level} while the diver is in range of the shop.");
            }
        }

        private static void AssertExclusiveClaims(IReadOnlyList<CreatureCompanion> actors, HashSet<int> claimed)
        {
            claimed.Clear();
            for (int actorIndex = 0; actorIndex < actors.Count; actorIndex++)
            {
                var actor = actors[actorIndex];
                var cells = actor.ClaimedCells;
                for (int i = 0; i < cells.Count; i++)
                {
                    int cell = cells[i];
                    if (!claimed.Add(cell))
                        Assert.Fail($"Cell {cell} is claimed more than once, including {actor.CreatureId}.");
                    if (i == 0 && cell != actor.ClaimedCell)
                        Assert.Fail($"Cell {cell} should be the anchor for {actor.CreatureId}.");
                }
            }
        }
    }
}
#endif
