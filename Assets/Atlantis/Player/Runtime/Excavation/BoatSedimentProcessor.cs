using System;
using System.Collections.Generic;
using Atlantis.Core;
using UnityEngine;

namespace Atlantis.Player
{
    [DisallowMultipleComponent]
    public sealed class BoatSedimentProcessor : MonoBehaviour
    {
        [SerializeField] private BoatSedimentDefinition definition;
        [SerializeField] private ExcavationSite home;
        [SerializeField] private PlayerInventory player;

        private readonly Dictionary<string, SedimentDistribution> distributions = new(StringComparer.Ordinal);
        private SedimentDistribution fallback;
        private SedimentBatchSaveData savedManual, savedSluice;
        private bool requirePersistence;

        public SedimentProcessing State { get; private set; }
        public bool ProbeRunning { get; set; }
        public int Density => definition.defaultRegion.profile.DensityKgPerM3;
        public EquipmentUpgradeDefinition Equipment => definition.equipment;
        public bool HasSluice => SalvageWorld.Find(gameObject.scene)?.Economy.Level(Equipment.id) >= 2;
        public string Format(long grams) => $"{SedimentDepositZone.Litres(grams, Density)} L";

        public void Configure(BoatSedimentDefinition settings, ExcavationSite site, PlayerInventory owner)
        {
            definition = settings;
            home = site;
            player = owner;
        }

        private void Awake()
        {
            fallback = definition.defaultRegion.Build();
            distributions.Add(definition.defaultRegion.regionId, fallback);
            foreach (var region in definition.otherRegions ?? Array.Empty<SedimentRegionDefinition>())
                distributions.Add(region.regionId, region.Build());
            State = new SedimentProcessing((long)definition.storeLitres * Density, Guid.NewGuid().GetHashCode());
            if (home.Stock != null)
                home.Stock.CapacityGrams = (long)definition.playerLitres * Density;
        }

        public long Deposit(PlayerInventory actor)
        {
            if (actor == null || actor != player || home.Stock == null)
                return 0;
            long moved = State.Deposit(home.Stock);
            if (moved > 0)
                actor.RequestSave();
            return moved;
        }

        public int CapacityLitres(SedimentStation station) =>
            Mathf.RoundToInt(Equipment.At(station == SedimentStation.Manual ? 1 : 2).value);

        private (long CapacityGrams, double FullSeconds) BatchSettings(SedimentStation station) =>
            ((long)CapacityLitres(station) * Density,
                station == SedimentStation.Manual ? definition.sieveSeconds : definition.sluiceSeconds);

        private SedimentDistribution DistributionFor(string id) =>
            distributions.TryGetValue(id, out var region) ? region : fallback;

        public bool IsValidSave(SedimentProcessingSaveData data) => State.IsValidSave(data, BatchSettings, DistributionFor);

        public bool TryStart(PlayerInventory actor, SedimentStation station)
        {
            if (actor == null || actor != player || (station == SedimentStation.Sluice && !HasSluice))
                return false;
            var (capacity, seconds) = BatchSettings(station);
            if (!State.TryStart(station, capacity, seconds, DistributionFor))
                return false;
            actor.RequestSave();
            return true;
        }

        public bool CanReveal(SedimentStation station)
        {
            var batch = State.Batch(station);
            return batch?.IsComplete == true && (!requirePersistence ||
                ReferenceEquals(batch, station == SedimentStation.Manual ? savedManual : savedSluice));
        }

        public bool TryCollect(PlayerInventory actor, SedimentStation station)
        {
            if (actor == null || actor != player || !CanReveal(station) || !State.TryCollect(station, actor.State.Bank))
                return false;
            actor.RequestSave();
            return true;
        }

        public void RequireSavedResults(bool required) => requirePersistence = required;

        public void MarkSavedResults(SedimentProcessingSaveData snapshot)
        {
            // Keep the live batch's identity only when the saved snapshot records its completion.
            savedManual = snapshot?.manual?.IsComplete == true ? State.Manual : null;
            savedSluice = snapshot?.sluice?.IsComplete == true ? State.Sluice : null;
        }

        public string DescribeOutputs(SedimentBatchSaveData batch) => batch.outputs.Length == 0
            ? "Değerli parça çıkmadı"
            : string.Join(", ", Array.ConvertAll(batch.outputs,
                item => $"{player.DisplayName(item.itemId)} ×{item.amount}"));

        private void Update()
        {
            // A reserved batch runs to completion without a cancel action, even if the player leaves.
            // Only scaled game time advances it, and a saved partial batch resumes on load.
            if (State.Tick(Time.deltaTime))
                player.RequestSave();
        }
    }
}
