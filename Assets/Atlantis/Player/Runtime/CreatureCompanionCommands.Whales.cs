using System;
using System.Collections.Generic;
using Atlantis.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Atlantis.Player
{
    public enum WhaleOrder { Follow, Wait, Recall, Collect, Deliver, ToggleAutoHaul }

    public sealed partial class CreatureCompanionCommands
    {
        private readonly Dictionary<string, WhaleCompanion> whales = new(StringComparer.Ordinal);
        private readonly HaulReservations<CreatureCompanion, WhaleCompanion> haulReservations = new();
        private static readonly string[] WhaleLabels =
            { "Takip et", "Bekle", "Geri çağır", "Kum topla", "Teslim et", "Otomatik taşıma" };

        public WhaleCompanion MountedWhale { get; internal set; }
        public bool IsMounted => Mounted != null || MountedWhale != null;
        internal float WaterSurfaceY => vitals?.Vitals?.Settings.waterSurfaceY ?? 0f;
        internal void ApplyWhaleLabelMaterial(TextMesh label) => AreaSettings?.ApplyWorldLabelMaterial(label);
        public WhaleCompanion GetWhale(string id) =>
            id != null && whales.TryGetValue(id, out var whale) && whale != null ? whale : null;

        private WhaleCompanion CreateWhale(CreatureGrowthDefinition growth, FleetCreature creature)
        {
            var whale = GetWhale(creature.Id);
            if (whale != null)
                return whale;

            var root = new GameObject(creature.DisplayName(growth.displayName));
            SceneManager.MoveGameObjectToScene(root, gameObject.scene);
            root.transform.SetPositionAndRotation(transform.position - transform.forward * 4f,
                Quaternion.Euler(0f, transform.eulerAngles.y, 0f));
            whale = root.AddComponent<WhaleCompanion>();
            whale.Initialize(this, growth, creature);
            if (storedSediment.Remove(creature.Id, out var stock))
                whale.Stock.Restore(stock.Grams, 0, carriedRegions: stock.CaptureRegions());
            whales.Add(creature.Id, whale);
            return whale;
        }

        public bool TryWhaleOrder(string id, WhaleOrder order, out string message, string diggerId = null)
        {
            var whale = GetWhale(id);
            if (GameplayRules.LegacySystems || whale == null || !whale.isActiveAndEnabled ||
                vitals?.Vitals?.IsDead == true)
            {
                message = "Balina şu anda görev alamıyor";
                return false;
            }
            var preferred = diggerId != null ? Get(diggerId) : interactor?.Current as CreatureCompanion;
            bool accepted = whale.Issue(order, preferred, out message);
            if (accepted)
                inventory.RequestSave();
            return accepted;
        }

        internal static bool CanHaulFrom(CreatureCompanion digger) =>
            digger != null && digger.isActiveAndEnabled && !digger.IsHeld && !digger.IsRidden && !digger.IsBurrowing &&
            digger.State != CompanionState.Delivering;

        internal bool TryReserveDigger(CreatureCompanion digger, WhaleCompanion whale)
        {
            if (!CanHaulFrom(digger))
                return false;
            return haulReservations.TryReserve(digger, whale);
        }

        internal void ReleaseDigger(CreatureCompanion digger, WhaleCompanion whale, bool cancelled)
        {
            if (ReferenceEquals(digger, null) || !haulReservations.TryGet(digger, out var reserved) || !ReferenceEquals(reserved, whale))
                return;
            haulReservations.Release(digger, whale);
            if (cancelled)
                digger.CancelWhaleTransfer();
        }

        internal void CancelHaulFor(CreatureCompanion digger)
        {
            digger.CancelWhaleTransfer();
            if (haulReservations.Cancel(digger, out var whale) && whale != null)
                whale.OnDiggerUnavailable(digger);
        }

        internal bool IsCollectingFrom(CreatureCompanion digger) =>
            haulReservations.TryGet(digger, out var whale) && whale != null && whale.isActiveAndEnabled &&
            whale.Phase == WhalePhase.Collecting;

        internal bool TryGetHaulWait(CreatureCompanion digger, out float seconds)
        {
            bool currentRoundOnly = digger.Growth.waitForCurrentHaulRoundOnly;
            seconds = 0f;
            if (haulReservations.TryGet(digger, out var reserved) && HasRoom(reserved))
                seconds = reserved.Growth.haulWaitSeconds;
            if (seconds <= 0f)
                foreach (var whale in whales.Values)
                    if (HasRoom(whale) && whale.AutoHaul && (!currentRoundOnly || HasPickupInThisRound(whale)))
                        seconds = Mathf.Max(seconds, whale.Growth.haulWaitSeconds);
            if (currentRoundOnly)
                seconds = Mathf.Min(seconds, digger.Growth.haulWaitSeconds);
            return seconds > 0f;

            bool HasPickupInThisRound(WhaleCompanion whale) =>
                whale.Phase is (WhalePhase.Waiting or WhalePhase.GoingToDigger or WhalePhase.Collecting) &&
                whale.CanVisit(digger, newRound: whale.Phase == WhalePhase.Waiting);

            static bool HasRoom(WhaleCompanion whale) =>
                whale != null && whale.isActiveAndEnabled && whale.CanReachWater && whale.Stock.Free > 0;
        }

        internal CreatureCompanion FindHaulTarget(WhaleCompanion whale, CreatureCompanion preferred,
            bool byFill, float minimumFill, bool preferWaiting = false, bool inServiceRange = false, bool newRound = false,
            bool requireClearance = false)
        {
            if (Eligible(preferred) && (!requireClearance || whale.CanServiceDigger(preferred.transform.position)))
                return preferred;
            CreatureCompanion best = null;
            Vector3 origin = inServiceRange ? whale.MouthPosition : whale.transform.position;
            float bestFill = -1f;
            float bestDistance = float.PositiveInfinity;
            foreach (var digger in companions.Values)
            {
                if (!Eligible(digger))
                    continue;
                float distance = (digger.transform.position - origin).sqrMagnitude;
                float fill = Fill(digger);
                bool waiting = preferWaiting && digger.WaitingForWhale;
                bool bestWaiting = preferWaiting && best != null && best.WaitingForWhale;
                bool better = waiting != bestWaiting ? waiting :
                    HaulReservations<CreatureCompanion, WhaleCompanion>.PreferTarget(byFill, fill, distance, bestFill, bestDistance);
                if (!better || requireClearance && !whale.CanServiceDigger(digger.transform.position))
                    continue;
                best = digger;
                bestDistance = distance;
                bestFill = fill;
            }
            return best;

            bool Eligible(CreatureCompanion digger) => CanHaulFrom(digger) && digger.Stock.Grams > 0 &&
                (preferWaiting && digger.WaitingForWhale || Fill(digger) >= minimumFill) &&
                (!inServiceRange || whale.InServiceRange(digger.transform.position)) &&
                (!haulReservations.TryGet(digger, out var reserved) || newRound && reserved == whale) &&
                whale.CanVisit(digger, newRound);
            static float Fill(CreatureCompanion digger) =>
                (float)digger.Stock.Grams / Math.Max(1L, digger.Stock.CapacityGrams);
        }

        internal int NextWhalePaymentSlot(WhaleCompanion source, BoatSedimentProcessor processor)
        {
            int slot = 0;
            while (SlotInUse(slot))
                slot++;
            return slot;

            bool SlotInUse(int candidate)
            {
                foreach (var whale in whales.Values)
                    if (whale != null && whale != source && whale.UsesWhalePaymentSlot(processor, candidate))
                        return true;
                return false;
            }
        }

        internal void Unregister(WhaleCompanion whale)
        {
            if (!whales.TryGetValue(whale.CreatureId, out var registered) || !ReferenceEquals(registered, whale))
                return;
            whales.Remove(whale.CreatureId);
            if (whale.Stock.Grams > 0)
                storedSediment[whale.CreatureId] = whale.Stock;
        }

        private void ClearWhales()
        {
            foreach (var whale in whales.Values)
                if (whale != null)
                {
                    whale.enabled = false;
                    Destroy(whale.gameObject);
                }
            whales.Clear();
            haulReservations.Clear();
        }

        private void RestoreWhales(FleetCreatureSaveData[] entries)
        {
            foreach (var entry in entries)
                if (entry.speciesId == FleetCreature.WhaleSpeciesId &&
                    GetWhale(entry.id) is WhaleCompanion whale)
                    whale.Restore(entry);
        }

#if UNITY_EDITOR || ATLANTIS_DEV
        internal WhaleCompanion DeveloperLatestWhale
        {
            get
            {
                WhaleCompanion latest = null;
                foreach (var whale in whales.Values)
                    if (whale != null && (latest == null || whale.Number > latest.Number))
                        latest = whale;
                return latest;
            }
        }

        internal EconomyResult DeveloperSetWhaleLevel(int targetLevel)
        {
            var latest = DeveloperLatestWhale;
            if (latest == null || latest.Growth.At(targetLevel) == null)
                return EconomyResult.UnknownItem;
            while (latest.Level < targetLevel)
            {
                var result = fleet.TryUpgrade(Tool.Economy, latest.CreatureId, latest.Level + 1, targetLevel, 0);
                if (result != EconomyResult.Success)
                    return result;
            }
            return latest.Level == targetLevel ? EconomyResult.Success : EconomyResult.AlreadyOwned;
        }

        internal int DeveloperAddAutoWhales(int count)
        {
            var growth = inventory.Content.FindGrowth(FleetCreature.WhaleSpeciesId);
            if (growth?.At(4)?.autoHaul != true)
                return 0;
            int added = 0;
            for (; added < count; added++)
            {
                int number = NextFleetNumber(growth);
                if (TryBuyExtra(growth, number, 0) != EconomyResult.Success ||
                    DeveloperSetWhaleLevel(4) != EconomyResult.Success)
                    break;
                TryWhaleOrder(FleetCreature.MakeId(growth.id, number), WhaleOrder.ToggleAutoHaul, out _);
            }
            return added;
        }
#endif
    }
}
