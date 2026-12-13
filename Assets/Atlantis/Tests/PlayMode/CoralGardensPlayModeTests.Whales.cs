#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Atlantis.Core;
using Atlantis.Persistence;
using Atlantis.Player;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace Atlantis.Tests.PlayMode
{
    public sealed partial class CoralGardensPlayModeTests
    {
        private static readonly int[] WhaleStressCounts = { 10, 25, 50 };
        private static readonly bool[] RiddenDeliverySaveCases = { false, true };

        [UnityTest]
        public IEnumerator WhaleManualPickupAndDeliverySurviveTwoMidTaskSaves()
        {
            GameplayRules.LegacySystems = false;
            Time.captureDeltaTime = 0.1f;
            yield return Load(Prototype);
            var site = RequireLargeDig();
            var tool = player.GetComponent<ExcavationTool>();
            var commands = tool.Companions;
            var economy = SalvageWorld.Find(scene).Economy;
            var boat = InScene<BoatSedimentProcessor>().Single();
            Vector3 point = site.transform.position + new Vector3(8f, 0f, 51f);
            PlaceForFleet(site, point);
            var digger = BuyWaitingDigger(commands, economy);
            LoadFleetSand(site, digger, 8f, 51f, 6_350);
            long cargo = digger.Stock.Grams;
            var whale = BuyWhale(commands, economy, 1);
            string whaleId = whale.CreatureId;
            string diggerId = digger.CreatureId;
            Assert.That(commands.TryWhaleOrder(whaleId, WhaleOrder.ToggleAutoHaul, out _), Is.False);
            Assert.That(commands.TryWhaleOrder(whaleId, WhaleOrder.Collect, out string message, diggerId),
                Is.True, message);
            yield return FleetWait(() => whale.Phase == WhalePhase.Collecting && whale.Stock.Grams > 0,
                25d, "first transfer step");
            long inFlight = whale.Stock.Grams;
            Assert.That(inFlight, Is.LessThan(cargo));
            Assert.That(economy.Balance, Is.Zero);
            AssertFleetMass(tool, boat, economy);

            Saves.SaveOnExit();
            yield return Load(Prototype);
            tool = player.GetComponent<ExcavationTool>();
            commands = tool.Companions;
            whale = commands.GetWhale(whaleId);
            Assert.That(whale, Is.Not.Null);
            Assert.That(commands.Get(diggerId).Stock.Grams + whale.Stock.Grams, Is.EqualTo(cargo));
            yield return FleetWait(() => whale.Phase == WhalePhase.Waiting && whale.Stock.Grams == cargo,
                25d, "pickup resumed with both stocks after loading");
            economy = SalvageWorld.Find(scene).Economy;
            Assert.That(economy.Balance, Is.Zero);
            Assert.That(commands.TryWhaleOrder(whaleId, WhaleOrder.Deliver, out message), Is.True, message);
            yield return FleetWait(() => whale.Phase == WhalePhase.Delivering, 65d, "unpaid delivery at the shell");
            Assert.That(economy.Balance, Is.Zero);
            Saves.SaveOnExit();

            yield return Load(Prototype);
            tool = player.GetComponent<ExcavationTool>();
            commands = tool.Companions;
            whale = commands.GetWhale(whaleId);
            boat = InScene<BoatSedimentProcessor>().Single();
            economy = SalvageWorld.Find(scene).Economy;
            Assert.That(economy.Balance, Is.Zero);
            yield return FleetWait(() => whale.Stock.Grams == 0, 25d, "delivery resumed after loading");
            long paid = cargo / boat.Density * boat.PricePerLitre;
            Assert.That(economy.Balance, Is.EqualTo(paid));
            Assert.That(boat.State.RawGrams, Is.EqualTo(cargo % boat.Density));
            AssertFleetMass(tool, boat, economy);
            Saves.SaveOnExit();

            yield return Load(Prototype);
            Assert.That(SalvageWorld.Find(scene).Economy.Balance, Is.EqualTo(paid));
            Assert.That(player.GetComponent<ExcavationTool>().Companions.GetWhale(whaleId).Stock.Grams, Is.Zero);
            Assert.That(SaveData.ParseJson(File.ReadAllText(Path.Combine(saveRoot, Saves.WorldId, SaveFileStore.MainFile)))
                .schemaVersion, Is.EqualTo(7));
        }

        [UnityTest]
        public IEnumerator AutoWhalesReserveDistinctDiggersAndReplanAfterCancelAndTimeout()
        {
            GameplayRules.LegacySystems = false;
            Time.captureDeltaTime = 0.1f;
            yield return Load(Prototype);
            var site = RequireLargeDig();
            var commands = player.GetComponent<ExcavationTool>().Companions;
            var economy = SalvageWorld.Find(scene).Economy;
            Vector3 point = site.transform.position + new Vector3(8f, 0f, 51f);
            PlaceForFleet(site, point);
            var first = BuyWaitingDigger(commands, economy);
            var second = BuyWaitingDigger(commands, economy);
            LoadFleetSand(site, first, 8f, 51f, 6_300);
            LoadFleetSand(site, second, 10f, 51f, 3_100);
            first.Stock.CapacityGrams = first.Stock.Grams;
            second.Stock.CapacityGrams = second.Stock.Grams * 4 / 3;
            var whale = BuyWhale(commands, economy, 4);
            var other = BuyWhale(commands, economy, 4);
            first.transform.position += Vector3.right * 8f;
            Assert.That(commands.TryWhaleOrder(whale.CreatureId, WhaleOrder.ToggleAutoHaul, out _), Is.True);
            yield return FleetWait(() => whale.TargetDiggerId != null, 4d, "highest fill reserved");
            Assert.That(whale.TargetDiggerId, Is.EqualTo(first.CreatureId));
            Assert.That(commands.TryWhaleOrder(other.CreatureId, WhaleOrder.ToggleAutoHaul, out _), Is.True);
            yield return FleetWait(() => other.TargetDiggerId != null, 4d, "second whale gets the other digger");
            Assert.That(other.TargetDiggerId, Is.EqualTo(second.CreatureId));

            Assert.That(commands.TryWhaleOrder(other.CreatureId, WhaleOrder.Wait, out _), Is.True);
            Assert.That(other.TargetDiggerId, Is.Null);
            first.transform.position += Vector3.up * 600f;
            yield return FleetWait(() => whale.TargetDiggerId == second.CreatureId, 38d,
                "unreachable target times out and the released digger is selected");
            second.enabled = false;
            Assert.That(whale.TargetDiggerId, Is.Null);
            Assert.That(economy.Balance, Is.Zero);
        }

        [UnityTest]
        public IEnumerator FullDiggerWaitsBeforeReservationAndGetsPickupPriority()
        {
            GameplayRules.LegacySystems = false;
            Time.captureDeltaTime = 0.1f;
            yield return Load(Prototype);
            var site = RequireLargeDig();
            var commands = player.GetComponent<ExcavationTool>().Companions;
            var economy = SalvageWorld.Find(scene).Economy;
            Vector3 point = site.transform.position + new Vector3(9.0625f, 0f, 48.5625f);
            PlaceForFleet(site, point);
            Assert.That(commands.TryCreateArea(site, point, Vector2.one * 6f, out string area), Is.True);
            var first = BuyWaitingDigger(commands, economy);
            var waiting = BuyWaitingDigger(commands, economy);
            var other = BuyWaitingDigger(commands, economy);
            LoadFleetSand(site, first, 8f, 51f, 6_300);
            LoadFleetSand(site, waiting, 10f, 51f, 6_300);
            LoadFleetSand(site, other, 12f, 51f, 6_300);
            first.Stock.CapacityGrams = first.Stock.Grams;
            waiting.Stock.CapacityGrams = waiting.Stock.Grams;
            other.Stock.CapacityGrams = other.Stock.Grams;
            first.transform.position += Vector3.up * 600f;

            var whale = BuyWhale(commands, economy, 4);
            Assert.That(commands.TryWhaleOrder(whale.CreatureId, WhaleOrder.ToggleAutoHaul, out _), Is.True);
            // Keep only the first digger eligible until the whale has started its route.
            waiting.enabled = false;
            other.enabled = false;
            yield return FleetWait(() => whale.TargetDiggerId == first.CreatureId, 5d, "whale is already busy");
            waiting.enabled = true;
            other.enabled = true;
            Assert.That(commands.TryAssignArea(waiting.CreatureId, area, out string message), Is.True, message);
            yield return FleetWait(() => waiting.Status == "Balina bekleniyor", 4d, "full digger waits without a reservation");
            Assert.That(whale.TargetDiggerId, Is.EqualTo(first.CreatureId));
            other.transform.position = whale.transform.position;
            first.enabled = false;
            Assert.That(whale.TargetDiggerId, Is.EqualTo(waiting.CreatureId), "waiting wins over another full digger");

            Assert.That(commands.TryWhaleOrder(whale.CreatureId, WhaleOrder.Wait, out _), Is.True);
            yield return FleetWait(() => waiting.State == CompanionState.GoingToDelivery, 4d,
                "turning off the only auto whale restores C02 delivery");
        }

        [UnityTest]
        public IEnumerator AutoWhaleReachesBelowThresholdDiggerAfterTwoBlockedTargets()
        {
            GameplayRules.LegacySystems = false;
            Time.captureDeltaTime = 0.1f;
            yield return Load(Prototype);
            var site = RequireLargeDig();
            var commands = player.GetComponent<ExcavationTool>().Companions;
            var economy = SalvageWorld.Find(scene).Economy;
            PlaceForFleet(site, site.transform.position + new Vector3(8f, 0f, 51f));
            var first = BuyWaitingDigger(commands, economy);
            var second = BuyWaitingDigger(commands, economy);
            var reachable = BuyWaitingDigger(commands, economy);
            LoadFleetSand(site, first, 8f, 51f, 6_300);
            LoadFleetSand(site, second, 10f, 51f, 6_300);
            LoadFleetSand(site, reachable, 12f, 51f, 6_300);
            first.Stock.CapacityGrams = first.Stock.Grams;
            second.Stock.CapacityGrams = second.Stock.Grams * 5 / 4;
            reachable.Stock.CapacityGrams = reachable.Stock.Grams * 4;
            first.transform.position += Vector3.up * 600f;
            second.transform.position += Vector3.up * 600f;
            var whale = BuyWhale(commands, economy, 4);
            Assert.That(commands.TryWhaleOrder(whale.CreatureId, WhaleOrder.ToggleAutoHaul, out _), Is.True);
            yield return FleetWait(() => whale.TargetDiggerId == first.CreatureId, 3d, "first outbound route");
            yield return FleetWait(() => whale.TargetDiggerId == second.CreatureId, 28d, "first timeout selects the second");
            yield return FleetWait(() => whale.TargetDiggerId == reachable.CreatureId, 28d, "both failures stay excluded");
            yield return FleetWait(() => whale.Stock.Grams > 0, 15d, "reachable digger transfers cargo");
            Assert.That(economy.Balance, Is.Zero);
        }

        [UnityTest]
        public IEnumerator OneAutoWhaleCollectsFromTwoDiggersInTheSameRound()
        {
            GameplayRules.LegacySystems = false;
            Time.captureDeltaTime = 0.1f;
            yield return Load(Prototype);
            var site = RequireLargeDig();
            var tool = player.GetComponent<ExcavationTool>();
            var commands = tool.Companions;
            var economy = SalvageWorld.Find(scene).Economy;
            var boat = InScene<BoatSedimentProcessor>().Single();
            Vector3 point = site.transform.position + new Vector3(9.0625f, 0f, 48.5625f);
            PlaceForFleet(site, point);
            Assert.That(commands.TryCreateArea(site, point, Vector2.one * 6f, out string area), Is.True);

            var first = BuyWaitingDigger(commands, economy);
            var second = BuyWaitingDigger(commands, economy);
            LoadFleetSand(site, first, 8f, 51f, 35_000);
            LoadFleetSand(site, second, 10f, 51f, 27_000);
            first.Stock.CapacityGrams = first.Stock.Grams * 7 / 4;
            second.Stock.CapacityGrams = second.Stock.Grams * 7 / 4;
            var whale = BuyWhale(commands, economy, 4);
            Assert.That(commands.TryWhaleOrder(whale.CreatureId, WhaleOrder.ToggleAutoHaul, out _), Is.True);
            yield return FleetWait(() => whale.TargetDiggerId != null, 5d, "first reserved pickup");

            var firstTarget = commands.Get(whale.TargetDiggerId);
            var secondTarget = firstTarget == first ? second : first;
            Assert.That(commands.TryAssignArea(firstTarget.CreatureId, area, out string message), Is.True, message);
            long previousCargo = 0;
            bool keptDigging = false;
            double deadline = Time.timeAsDouble + 25d;
            while (Time.timeAsDouble < deadline && whale.TargetDiggerId != secondTarget.CreatureId)
            {
                yield return null;
                keptDigging |= whale.Stock.Grams > previousCargo && firstTarget.Status == "Kazıyor";
                previousCargo = whale.Stock.Grams;
            }
            Assert.That(keptDigging, Is.True, "the first digger continues digging during an actual transfer");
            Assert.That(whale.TargetDiggerId, Is.EqualTo(secondTarget.CreatureId));
            Assert.That(whale.Stock.Grams, Is.Positive);
            Assert.That(economy.Balance, Is.Zero);
            long afterFirst = whale.Stock.Grams;
            yield return FleetWait(() => whale.Stock.Grams > afterFirst, 15d, "second pickup adds sand to the same cargo");
            Assert.That(economy.Balance, Is.Zero);
            AssertFleetMass(tool, boat, economy);
        }

        [UnityTest]
        public IEnumerator WhaleRiderUsesSwimInputsAndInteractAtDiggerAndShell()
        {
            GameplayRules.LegacySystems = false;
            yield return Load(Prototype);
            var site = RequireLargeDig();
            var commands = player.GetComponent<ExcavationTool>().Companions;
            var economy = SalvageWorld.Find(scene).Economy;
            Vector3 point = site.transform.position + new Vector3(8f, 0f, 51f);
            PlaceForFleet(site, point);
            var digger = BuyWaitingDigger(commands, economy);
            LoadFleetSand(site, digger, 8f, 51f, 6_350);
            var outOfRange = BuyWaitingDigger(commands, economy);
            LoadFleetSand(site, outOfRange, 10f, 51f, 6_350);
            var whale = BuyWhale(commands, economy, 5);
            whale.transform.SetPositionAndRotation(digger.transform.position + Vector3.up * 3.5f, Quaternion.identity);
            yield return MountWhale(commands, whale);

            float originalY = whale.transform.position.y;
            yield return HoldWhaleInput(Key.Space, 12);
            float highY = whale.transform.position.y;
            Assert.That(highY, Is.GreaterThan(originalY + 0.1f));
            yield return HoldWhaleInput(Key.LeftCtrl, 12);
            Assert.That(whale.transform.position.y, Is.LessThan(highY - 0.1f));
            Vector3 shelfCentre = whale.transform.position - Vector3.up * 1.5f;
            var shelf = MakeWhaleObstacle("Whale dive shelf", shelfCentre, new Vector3(12f, 0.2f, 12f));
            float shelfTop = shelfCentre.y + 0.1f;
            yield return HoldWhaleInput(Key.LeftCtrl, 30);
            Assert.That(whale.transform.position.y, Is.GreaterThan(shelfTop - 0.15f), "descent cannot cross a thin shelf");
            shelf.enabled = false;

            Vector3 ceilingCentre = whale.transform.position + Vector3.up * 4.8f;
            var ceiling = MakeWhaleObstacle("Whale ceiling", ceilingCentre, new Vector3(12f, 0.2f, 12f));
            yield return HoldWhaleInput(Key.Space, 30);
            Assert.That(whale.transform.position.y + 3.6f, Is.LessThanOrEqualTo(ceilingCentre.y - 0.05f),
                "ascent cannot enter the underside of a shelf");
            ceiling.enabled = false;

            Vector3 beforeForward = whale.transform.position;
            yield return HoldWhaleInput(Key.W, 20);
            Assert.That(Vector3.ProjectOnPlane(whale.transform.position - beforeForward, Vector3.up).magnitude,
                Is.GreaterThan(0.3f));

            whale.transform.position = digger.transform.position + new Vector3(3f, 1.6f, 0f);
            outOfRange.transform.position = whale.transform.position + Vector3.up;
            interactor.Interact();
            Assert.That(whale.TargetDiggerId, Is.EqualTo(digger.CreatureId),
                "a closer digger outside the vertical envelope must not block pickup");
            yield return FleetWait(() => whale.Phase == WhalePhase.Collecting && whale.Stock.Grams > 0,
                4d, "ridden pickup has moved part of the cargo");
            var riddenSnapshot = whale.Capture();
            Assert.That(riddenSnapshot.whalePhase, Is.EqualTo(WhalePhase.Waiting));
            Assert.That(riddenSnapshot.targetDiggerId, Is.Null);
            Assert.That(commands.CaptureSediment().Single(entry => entry.creatureId == whale.CreatureId).grams,
                Is.EqualTo(whale.Stock.Grams));
            yield return FleetWait(() => whale.Phase == WhalePhase.Ridden && whale.Stock.Grams > 0,
                8d, "rider collects at the digger");
            Assert.That(economy.Balance, Is.Zero);
            var boat = InScene<BoatSedimentProcessor>().Single();
            Assert.That(boat.TryGetDeliveryPoint(out var shell), Is.True);
            whale.transform.position = shell + Vector3.up * 1.6f;
            yield return Tap(Key.E);
            yield return FleetWait(() => whale.Phase == WhalePhase.Ridden && whale.Stock.Grams == 0,
                8d, "rider delivers at the shell");
            Assert.That(economy.Balance, Is.Positive);

            yield return Tap(Key.E);
            Assert.That(commands.IsMounted, Is.False);
            Assert.That(player.enabled && swim.enabled, Is.True);
        }

        [UnityTest]
        public IEnumerator RiddenWhaleCannotPickUpOrPayThroughASolidWall()
        {
            GameplayRules.LegacySystems = false;
            Time.captureDeltaTime = 0.1f;
            yield return Load(Prototype);
            var site = RequireLargeDig();
            var tool = player.GetComponent<ExcavationTool>();
            var commands = tool.Companions;
            var economy = SalvageWorld.Find(scene).Economy;
            var boat = InScene<BoatSedimentProcessor>().Single();
            PlaceForFleet(site, site.transform.position + new Vector3(8f, 0f, 51f));
            var digger = BuyWaitingDigger(commands, economy);
            LoadFleetSand(site, digger, 8f, 51f, 24_350);
            long cargo = digger.Stock.Grams;
            var whale = BuyWhale(commands, economy, 5);
            whale.transform.position = digger.transform.position + Vector3.up * 3.5f;
            yield return MountWhale(commands, whale);

            whale.transform.position = digger.transform.position + new Vector3(3f, 1.6f, 0f);
            var wall = MakeWhaleObstacle("Whale service wall",
                digger.transform.position + new Vector3(1.5f, 1f, 0f), new Vector3(0.15f, 6f, 4f));
            interactor.Interact();
            Assert.That(whale.Phase, Is.EqualTo(WhalePhase.Ridden));
            Assert.That(whale.Stock.Grams, Is.Zero);
            Assert.That(digger.Stock.Grams, Is.EqualTo(cargo));

            wall.enabled = false;
            interactor.Interact();
            yield return FleetWait(() => whale.Phase == WhalePhase.Collecting && whale.Stock.Grams > 0,
                4d, "pickup starts with a clear path");
            wall.enabled = true;
            Physics.SyncTransforms();
            yield return FleetWait(() => whale.Phase == WhalePhase.Ridden, 4d, "the active pickup stops when blocked");
            Assert.That(whale.Stock.Grams, Is.LessThan(cargo));
            Assert.That(digger.Stock.Grams + whale.Stock.Grams, Is.EqualTo(cargo));
            Assert.That(economy.Balance, Is.Zero);

            Assert.That(boat.TryGetDeliveryPoint(out var shell), Is.True);
            whale.transform.position = shell + new Vector3(3f, 1.6f, 0f);
            wall.transform.position = shell + new Vector3(1.5f, 1f, 0f);
            Physics.SyncTransforms();
            long loaded = whale.Stock.Grams;
            Assert.That(loaded, Is.GreaterThanOrEqualTo(boat.Density));
            interactor.Interact();
            Assert.That(whale.Phase, Is.EqualTo(WhalePhase.Ridden));
            Assert.That(economy.Balance, Is.Zero);

            wall.enabled = false;
            interactor.Interact();
            Assert.That(whale.Phase, Is.EqualTo(WhalePhase.Delivering));
            wall.enabled = true;
            Physics.SyncTransforms();
            yield return FleetWait(() => whale.Phase == WhalePhase.Ridden, 4d, "a wall added before payout stops delivery");
            Assert.That(whale.Stock.Grams, Is.EqualTo(loaded));
            Assert.That(economy.Balance, Is.Zero);

            wall.enabled = false;
            interactor.Interact();
            yield return FleetWait(() => whale.Stock.Grams == 0, 4d, "cargo delivers with a clear path");
            Assert.That(economy.Balance, Is.EqualTo(loaded / boat.Density * boat.PricePerLitre));
            AssertFleetMass(tool, boat, economy);
        }

        [UnityTest]
        public IEnumerator RiddenWhaleDeliveryReloadsWaiting([ValueSource(nameof(RiddenDeliverySaveCases))] bool afterPayout)
        {
            GameplayRules.LegacySystems = false;
            Time.captureDeltaTime = 0.1f;
            yield return Load(Prototype);
            var site = RequireLargeDig();
            var tool = player.GetComponent<ExcavationTool>();
            var commands = tool.Companions;
            var boat = InScene<BoatSedimentProcessor>().Single();
            var economy = SalvageWorld.Find(scene).Economy;
            PlaceForFleet(site, site.transform.position + new Vector3(8f, 0f, 51f));
            var digger = BuyWaitingDigger(commands, economy);
            LoadFleetSand(site, digger, 8f, 51f, 6_350);
            var whale = BuyWhale(commands, economy, 5);
            long cargo = digger.Stock.TransferTo(whale.Stock);
            Assert.That(cargo, Is.GreaterThan(boat.Density));
            string whaleId = whale.CreatureId;
            whale.transform.position = digger.transform.position + Vector3.up * 3.5f;
            yield return MountWhale(commands, whale);

            Assert.That(boat.TryGetDeliveryPoint(out var shell), Is.True);
            whale.transform.position = shell + Vector3.up * 1.6f;
            interactor.Interact();
            Assert.That(whale.Phase, Is.EqualTo(WhalePhase.Delivering));
            if (afterPayout)
                yield return FleetWait(() => whale.Stock.Grams == 0, 4d, "rider finishes delivering");
            long expectedBalance = afterPayout ? cargo / boat.Density * boat.PricePerLitre : 0;
            long expectedCargo = afterPayout ? 0 : cargo;
            Assert.That(economy.Balance, Is.EqualTo(expectedBalance));
            Saves.SaveOnExit();

            yield return Load(Prototype);
            Assert.That(Saves.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            tool = player.GetComponent<ExcavationTool>();
            commands = tool.Companions;
            whale = commands.GetWhale(whaleId);
            Assert.That(whale, Is.Not.Null);
            // Give an incorrectly restored autonomous route enough time to pay at the same shell.
            for (int i = 0; i < 20; i++)
                yield return null;
            economy = SalvageWorld.Find(scene).Economy;
            Assert.That(commands.IsMounted, Is.False);
            Assert.That(whale.Phase, Is.EqualTo(WhalePhase.Waiting));
            Assert.That(whale.Stock.Grams, Is.EqualTo(expectedCargo));
            Assert.That(economy.Balance, Is.EqualTo(expectedBalance));
            AssertFleetMass(tool, InScene<BoatSedimentProcessor>().Single(), economy);
        }

        private IEnumerator MountWhale(CreatureCompanionCommands commands, WhaleCompanion whale)
        {
            var hitbox = whale.GetComponent<BoxCollider>();
            Physics.SyncTransforms();
            Vector3 centre = hitbox.bounds.center;
            PlaceEye(centre + Vector3.right * (hitbox.bounds.extents.x + 1.2f), centre);
            Physics.SyncTransforms();
            yield return Tap(Key.E);
            Assert.That(commands.MountedWhale, Is.SameAs(whale));
        }

        [UnityTest]
        public IEnumerator WhaleShellPayoutsInsideFiveSecondsCoalesceThroughAutomaticSaves()
        {
            GameplayRules.LegacySystems = false;
            Time.captureDeltaTime = 0.1f;
            yield return Load(Prototype);
            var site = RequireLargeDig();
            var tool = player.GetComponent<ExcavationTool>();
            var commands = tool.Companions;
            var economy = SalvageWorld.Find(scene).Economy;
            var boat = InScene<BoatSedimentProcessor>().Single();
            Assert.That(boat.TryGetDeliveryPoint(out Vector3 shell), Is.True);
            Vector3 digPoint = site.transform.position + new Vector3(8f, 0f, 51f);
            PlaceForFleet(site, digPoint);
            Vector3 towardsDig = Vector3.ProjectOnPlane(digPoint - shell, Vector3.up).normalized;
            var whales = new WhaleCompanion[3];
            for (int i = 0; i < whales.Length; i++)
            {
                var digger = BuyWaitingDigger(commands, economy);
                LoadFleetSand(site, digger, 8f + i * 2f, 51f, 2_750 + i * 400);
                whales[i] = BuyWhale(commands, economy, 1);
                Assert.That(digger.Stock.TransferTo(whales[i].Stock), Is.Positive);
            }
            long total = whales.Sum(whale => whale.Stock.Grams);
            for (int i = 0; i < whales.Length; i++)
            {
                whales[i].transform.position = shell + Vector3.up * 1.5f + towardsDig * (i * 16f);
                Assert.That(commands.TryWhaleOrder(whales[i].CreatureId, WhaleOrder.Deliver, out string message), Is.True, message);
            }

            yield return null; // Flush the order requests before the first payout.
            long orderSequence = Saves.SaveSequence;
            yield return FleetWait(() => whales[0].Stock.Grams == 0, 8d, "first whale delivers to the shell");
            yield return WaitForAutomaticSave(orderSequence);
            long firstSave = Saves.SaveSequence;
            Assert.That(whales[1].Stock.Grams, Is.Positive);
            Assert.That(whales[2].Stock.Grams, Is.Positive);

            whales[1].transform.position = shell + Vector3.up * 1.5f;
            yield return FleetWait(() => whales[1].Stock.Grams == 0, 3d, "second payout within the batch window");
            Assert.That(Saves.SaveSequence, Is.EqualTo(firstSave));
            whales[2].transform.position = shell + Vector3.up * 1.5f;
            yield return FleetWait(() => whales[2].Stock.Grams == 0, 3d, "third payout within the batch window");
            Assert.That(Saves.SaveSequence, Is.EqualTo(firstSave));
            yield return WaitForAutomaticSave(firstSave);
            Assert.That(Saves.SaveSequence, Is.EqualTo(firstSave + 1));
            long expectedPay = total / boat.Density * boat.PricePerLitre;
            Assert.That(economy.Balance, Is.EqualTo(expectedPay));
            AssertFleetMass(tool, boat, economy);

            yield return Load(Prototype);
            Assert.That(Saves.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            Assert.That(SalvageWorld.Find(scene).Economy.Balance, Is.EqualTo(expectedPay));
            Assert.That(InScene<WhaleCompanion>().Sum(whale => whale.Stock.Grams), Is.Zero);
        }

        [UnityTest]
        public IEnumerator WhaleStopsBlockedRecallAndRetriesBlockedDeliveryWithItsCargo()
        {
            GameplayRules.LegacySystems = false;
            Time.captureDeltaTime = 0.1f;
            yield return Load(Prototype);
            var site = RequireLargeDig();
            var tool = player.GetComponent<ExcavationTool>();
            var commands = tool.Companions;
            var economy = SalvageWorld.Find(scene).Economy;
            var boat = InScene<BoatSedimentProcessor>().Single();
            Vector3 point = site.transform.position + new Vector3(8f, 0f, 51f);
            PlaceForFleet(site, point);
            var digger = BuyWaitingDigger(commands, economy);
            LoadFleetSand(site, digger, 8f, 51f, 6_350);
            var whale = BuyWhale(commands, economy, 1);
            long cargo = digger.Stock.TransferTo(whale.Stock);
            Assert.That(cargo, Is.Positive);

            Vector3 centre = digger.transform.position + new Vector3(12f, 3f, 0f);
            whale.transform.position = centre;
            var walls = new[]
            {
                MakeWhaleObstacle("Whale north wall", centre + Vector3.forward * 4f, new Vector3(9f, 100f, 0.3f)),
                MakeWhaleObstacle("Whale south wall", centre - Vector3.forward * 4f, new Vector3(9f, 100f, 0.3f)),
                MakeWhaleObstacle("Whale east wall", centre + Vector3.right * 4f, new Vector3(0.3f, 100f, 9f)),
                MakeWhaleObstacle("Whale west wall", centre - Vector3.right * 4f, new Vector3(0.3f, 100f, 9f))
            };
            Assert.That(commands.TryWhaleOrder(whale.CreatureId, WhaleOrder.Recall, out _), Is.True);
            yield return FleetWait(() => whale.Status == "Geri çağırma rotası kapalı", 26d, "blocked recall stops");
            Assert.That(whale.Phase, Is.EqualTo(WhalePhase.Waiting));
            Assert.That(commands.TryWhaleOrder(whale.CreatureId, WhaleOrder.Deliver, out _), Is.True);
            yield return FleetWait(() => whale.Status == "Teslim rotası kapalı", 40d, "blocked delivery is reported");
            Assert.That(whale.Stock.Grams, Is.EqualTo(cargo));
            Assert.That(economy.Balance, Is.Zero);
            foreach (var wall in walls)
                wall.enabled = false;
            yield return FleetWait(() => whale.Stock.Grams == 0, 70d, "shell retries after the cooldown and the route clears");
            Assert.That(economy.Balance, Is.EqualTo(cargo / boat.Density * boat.PricePerLitre));
            AssertFleetMass(tool, boat, economy);
        }

        [UnityTest]
        public IEnumerator IdleWhaleUpgradeImmediatelyRevalidatesDepth()
        {
            GameplayRules.LegacySystems = false;
            yield return Load(Prototype);
            var site = RequireLargeDig();
            var commands = player.GetComponent<ExcavationTool>().Companions;
            var economy = SalvageWorld.Find(scene).Economy;
            Vector3 point = site.transform.position + new Vector3(8f, 0f, 51f);
            PlaceForFleet(site, point);
            var whale = BuyWhale(commands, economy, 1);
            float surface = vitals.Vitals.Settings.waterSurfaceY;
            whale.transform.position = new Vector3(point.x, surface - 0.75f, point.z);
            for (int level = 2; level <= 5; level++)
            {
                economy.CreditIncome(whale.Growth.At(level).price);
                Assert.That(commands.TryUpgrade(whale.CreatureId, level), Is.EqualTo(EconomyResult.Success));
            }
            Assert.That(whale.Phase, Is.EqualTo(WhalePhase.Waiting));
            Assert.That(whale.transform.position.y, Is.LessThanOrEqualTo(surface - 4.5f));
            Assert.That(InScene<WorldBoundary>().Single().HasTerrainClearance(whale.transform.position, 1.5f), Is.True);
        }

        private BoxCollider MakeWhaleObstacle(string name, Vector3 centre, Vector3 size)
        {
            var obstacle = new GameObject(name);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(obstacle, scene);
            obstacle.transform.position = centre;
            var collider = obstacle.AddComponent<BoxCollider>();
            collider.size = size;
            Physics.SyncTransforms();
            return collider;
        }

        [UnityTest]
        public IEnumerator WhaleEfficiencyImprovesThroughputAndDiggerWork()
        {
            (double LitresPerMinute, double WorkFraction, int Deliveries, int WhaleDeliveries, int Served, double DugPerMinute) baseline = default, assisted = default;
            yield return RunWhaleFleet(10, 0, values => baseline = values, EfficiencySeconds);
            // Each run starts from an independent save slot with the same unexcavated world.
            SaveManager.TestSaveRoot = Path.Combine(saveRoot, "whale-comparison");
            yield return RunWhaleFleet(10, 2, values => assisted = values, EfficiencySeconds);
            Debug.Log(FormattableString.Invariant($"[WhaleEfficiency] mode=none seconds={EfficiencySeconds:F0} dugLitresPerMinute={baseline.DugPerMinute:F2} litresPerMinute={baseline.LitresPerMinute:F2} diggerWorkFraction={baseline.WorkFraction:F4} deliveries={baseline.Deliveries}"));
            Debug.Log(FormattableString.Invariant($"[WhaleEfficiency] mode=whales seconds={EfficiencySeconds:F0} dugLitresPerMinute={assisted.DugPerMinute:F2} litresPerMinute={assisted.LitresPerMinute:F2} diggerWorkFraction={assisted.WorkFraction:F4} deliveries={assisted.Deliveries}"));
            Assert.That(assisted.WhaleDeliveries, Is.GreaterThanOrEqualTo(3), "Measure several whale delivery trips.");
            Assert.That(assisted.Served, Is.GreaterThanOrEqualTo(2));
            Assert.That(assisted.DugPerMinute, Is.GreaterThan(baseline.DugPerMinute));
            Assert.That(assisted.LitresPerMinute, Is.GreaterThan(baseline.LitresPerMinute));
            Assert.That(assisted.WorkFraction, Is.GreaterThan(baseline.WorkFraction));
        }

        [UnityTest]
        public IEnumerator WhaleFleetStressBalancesMassAndPayment([ValueSource(nameof(WhaleStressCounts))] int count)
        {
            int whales = count == 10 ? 2 : count == 25 ? 4 : 8;
            yield return RunWhaleFleet(count, whales, null);
        }

        // Long enough for the whales to reach a steady delivery cycle instead of holding the first loads.
        private const double EfficiencySeconds = 600d;

        private IEnumerator RunWhaleFleet(int count, int whaleCount,
            Action<(double LitresPerMinute, double WorkFraction, int Deliveries, int WhaleDeliveries, int Served, double DugPerMinute)> result, double seconds = 280d)
        {
            // Measured in Coral Gardens: a Sv4 crab in a shared area fills about 4.4 L/s, so 500 L takes
            // about 2 minutes, clearly longer than a whale round trip, and each digger still fills during the run.
            const long diggerCapacity = 500_000;
            GameplayRules.LegacySystems = false;
            Time.captureDeltaTime = 0.1f;
            yield return Load(Prototype);
            var site = RequireLargeDig();
            var tool = player.GetComponent<ExcavationTool>();
            var commands = tool.Companions;
            var economy = SalvageWorld.Find(scene).Economy;
            var boat = InScene<BoatSedimentProcessor>().Single();
            var growth = inventory.Content.FindGrowth("creature.crab");
            var grid = site.State.Grid;
            Vector3 centre = site.transform.position +
                new Vector3(grid.CellsX * 0.5f, 0f, grid.CellsZ * 0.5f) * grid.Spacing;
            PlaceForFleet(site, centre);
            Assert.That(commands.TryCreateArea(site, centre, Vector2.one * commands.MaxDigAreaSize, out string area), Is.True);
            var diggers = new CreatureCompanion[count];
            economy.CreditIncome(count * (long)growth.fleetPrice);
            for (int i = 0; i < count; i++)
            {
                int number = commands.NextFleetNumber(growth);
                string id = FleetCreature.MakeId(growth.id, number);
                Assert.That(commands.TryBuyExtra(growth, number), Is.EqualTo(EconomyResult.Success));
                Assert.That(commands.TryAssignArea(id, area, out string message), Is.True, message);
                diggers[i] = commands.Get(id);
                diggers[i].Stock.CapacityGrams = diggerCapacity;
            }
            var whales = new WhaleCompanion[whaleCount];
            for (int i = 0; i < whales.Length; i++)
            {
                whales[i] = BuyWhale(commands, economy, 4);
                Assert.That(commands.TryWhaleOrder(whales[i].CreatureId, WhaleOrder.ToggleAutoHaul, out _), Is.True);
            }
            Assert.That(economy.Balance, Is.Zero);

            var frameTimes = new List<double>();
            var usedTargets = new HashSet<string>();
            var served = new HashSet<string>();
            var previousStocks = new long[count + whaleCount];
            long removedAtStart = site.State.RemovedGrams;
            int diggerDeliveries = 0;
            int whaleDeliveries = 0;
            int working = 0;
            double end = Time.timeAsDouble + seconds;
            while (Time.timeAsDouble < end)
            {
                double frameStart = Time.realtimeSinceStartupAsDouble;
                yield return null;
                frameTimes.Add((Time.realtimeSinceStartupAsDouble - frameStart) * 1_000d);
                usedTargets.Clear();
                for (int i = 0; i < diggers.Length; i++)
                {
                    if (diggers[i].State == CompanionState.Digging && diggers[i].Status == "Kazıyor")
                        working++;
                    // Whales never collect from a burrowing digger, so a drop while burrowing is its own shell delivery.
                    if (diggers[i].IsBurrowing && diggers[i].Stock.Grams < previousStocks[i])
                        diggerDeliveries++;
                    previousStocks[i] = diggers[i].Stock.Grams;
                }
                for (int i = 0; i < whales.Length; i++)
                {
                    var whale = whales[i];
                    int index = count + i;
                    string target = whale.TargetDiggerId;
                    if (target != null)
                    {
                        Assert.That(usedTargets.Add(target), Is.True, target);
                        if (whale.Phase == WhalePhase.Collecting && whale.Stock.Grams > previousStocks[index])
                            served.Add(target);
                    }
                    if (whale.Stock.Grams == 0 && previousStocks[index] > 0)
                        whaleDeliveries++;
                    previousStocks[index] = whale.Stock.Grams;
                }
            }

            AssertFleetMass(tool, boat, economy);
            double dug = (double)(site.State.RemovedGrams - removedAtStart) / boat.Density;
            int deliveries = diggerDeliveries + whaleDeliveries;
            double litres = (double)tool.Stock.DepositedGrams / boat.Density;
            if (result != null)
                result((litres * 60d / seconds, (double)working / (count * frameTimes.Count), deliveries, whaleDeliveries, served.Count, dug * 60d / seconds));
            else
            {
                frameTimes.Sort();
                int p99 = Mathf.CeilToInt(frameTimes.Count * 0.99f) - 1;
                Debug.Log(FormattableString.Invariant($"[WhaleStress] diggers={count} whales={whaleCount} avgMs={frameTimes.Average():F2} p99Ms={frameTimes[p99]:F2} maxMs={frameTimes[^1]:F2} delivered={deliveries} paid={economy.Balance} whaleDeliveries={whaleDeliveries}"));
                Assert.That(whaleDeliveries, Is.Positive, "Whales must deliver cargo in each stress case.");
                Assert.That(served.Count, Is.GreaterThanOrEqualTo(2));
            }
            Assert.That(deliveries, Is.Positive);
        }

        private CreatureCompanion BuyWaitingDigger(CreatureCompanionCommands commands, OperationEconomy economy)
        {
            var growth = inventory.Content.FindGrowth("creature.crab");
            int number = commands.NextFleetNumber(growth);
            string id = FleetCreature.MakeId(growth.id, number);
            economy.CreditIncome(growth.fleetPrice);
            Assert.That(commands.TryBuyExtra(growth, number), Is.EqualTo(EconomyResult.Success));
            Assert.That(commands.TryDeploy(id, out string message), Is.True, message);
            Assert.That(commands.TryOrder(id, CompanionOrder.Wait, out message), Is.True, message);
            return commands.Get(id);
        }

        private WhaleCompanion BuyWhale(CreatureCompanionCommands commands, OperationEconomy economy, int level)
        {
            var growth = inventory.Content.FindGrowth(FleetCreature.WhaleSpeciesId);
            Assert.That(growth, Is.Not.Null, "Run Atlantis > Setup Whale.");
            int number = commands.NextFleetNumber(growth);
            string id = FleetCreature.MakeId(growth.id, number);
            economy.CreditIncome(growth.fleetPrice);
            Assert.That(commands.TryBuyExtra(growth, number), Is.EqualTo(EconomyResult.Success));
            for (int upgrade = 2; upgrade <= level; upgrade++)
            {
                economy.CreditIncome(growth.At(upgrade).price);
                Assert.That(commands.TryUpgrade(id, upgrade), Is.EqualTo(EconomyResult.Success));
            }
            return commands.GetWhale(id);
        }

        private IEnumerator HoldWhaleInput(Key key, int frames)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
            for (int i = 0; i < frames; i++)
                yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
        }
    }
}
#endif
