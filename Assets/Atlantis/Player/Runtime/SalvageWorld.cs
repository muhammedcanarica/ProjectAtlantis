using System;
using System.Collections.Generic;
using System.Linq;
using Atlantis.Core;
using UnityEngine;

namespace Atlantis.Player
{
    // Scene owner of the salvage and economy authorities. A future host would own this object and route client
    // commands to it; clients would only mirror its state.
    [DefaultExecutionOrder(-100)]
    public sealed class SalvageWorld : MonoBehaviour
    {
        private static SalvageWorld instance;
        private readonly Dictionary<string, SalvageObject> objects = new();
        private readonly List<SalvageSpawnPoint> spawnPoints = new();
        private readonly List<PointOfInterest> pointsOfInterest = new();

        public SalvageAuthority Authority { get; } = new();
        public OperationEconomy Economy { get; } = new();
        public ExpeditionState Expedition { get; } = new();
        public IReadOnlyList<PointOfInterest> PointsOfInterest => pointsOfInterest;
        public ClueDefinition LastClue { get; private set; }
        public float LastClueTime { get; private set; } = float.NegativeInfinity;
        public IEnumerable<SalvageObject> Objects => objects.Values;
        public IReadOnlyList<SalvageSpawnPoint> SpawnPoints => spawnPoints;

        public static SalvageWorld Find()
        {
            if (instance == null)
                instance = FindFirstObjectByType<SalvageWorld>();
            return instance;
        }

        private void Awake() => instance = this;

        private void OnDestroy()
        {
            if (instance == this)
                instance = null;
        }

        internal void Register(SalvageObject item)
        {
            if (Authority.Get(item.SalvageId) == null)
                Authority.Register(item.SalvageId, item.Definition.requiredLiftKg, item.Definition.methods);
            else if (FindObject(item.SalvageId) != null)
                return; // a second live object must never share a record
            objects[item.SalvageId] = item;
        }

        internal void Unregister(SalvageObject item)
        {
            if (item != null && objects.TryGetValue(item.SalvageId, out SalvageObject known) && known == item)
                objects.Remove(item.SalvageId);
        }

        internal void Register(SalvageSpawnPoint point)
        {
            if (!spawnPoints.Contains(point))
                spawnPoints.Add(point);
        }

        internal void Register(PointOfInterest point)
        {
            if (pointsOfInterest.Contains(point))
                return;
            pointsOfInterest.Add(point);
            Expedition.RegisterPoi(PointOfInterest.Rule(point.Definition));
            if (point.Clue != null)
                Expedition.RegisterClue(PointOfInterest.Rule(point.Clue, point.Id));
        }

        public PointOfInterest FindPoint(string id) => pointsOfInterest.FirstOrDefault(point => point.Id == id);

        internal void NoteClueFound(ClueDefinition clue)
        {
            LastClue = clue;
            LastClueTime = Time.unscaledTime;
        }

        public SalvageObject FindObject(string id) => id != null && objects.TryGetValue(id, out SalvageObject item) ? item : null;

        // Delivery puts the load in the boat's cargo; it earns nothing until it is sold.
        internal bool RecordDelivery(SalvageObject item) =>
            Economy.TryAddCargo(new CargoEntry(item.SalvageId, item.Definition.id, item.Definition.baseValue,
                item.Definition.isStoryItem));

        // Fixed objects that left the world for good; spawned loot is tracked by its spawn point instead.
        public string[] RecoveredIds()
        {
            var ids = new List<string>();
            foreach (SalvageRecord record in Authority.Records)
                if (record.IsGone && FindObject(record.Id) is { Spawned: false })
                    ids.Add(record.Id);
            return ids.ToArray();
        }

        public EconomySaveData CaptureEconomy() =>
            Economy.ToSaveData(spawnPoints.Select(point => point.ToSaveData()).ToArray());

        // Fixed salvage that was moved but not recovered keeps its spot across a reload.
        public SalvagePositionSaveData[] CapturePositions() => objects.Values
            .Where(item => item != null && !item.Spawned && Authority.Get(item.SalvageId) is { IsGone: false } &&
                (item.transform.position - item.HomePosition).sqrMagnitude > 0.25f)
            .Select(item => new SalvagePositionSaveData
            {
                id = item.SalvageId, x = item.transform.position.x, y = item.transform.position.y, z = item.transform.position.z
            }).ToArray();

        // Older saves have no economy block: their delivered loads become unsold cargo, nothing is paid out.
        public void RestoreSave(IEnumerable<string> recovered, EconomySaveData economy,
            ExpeditionSaveData expedition = null, SalvagePositionSaveData[] positions = null)
        {
            Economy.Restore(economy);
            // First: digs that were done reveal their hidden salvage, which the recovered list may then remove.
            Expedition.Restore(expedition);
            if (recovered != null)
            {
                foreach (string id in recovered)
                {
                    SalvageObject item = FindObject(id);
                    if (item == null || item.Spawned || Authority.Get(id).IsGone)
                        continue;

                    bool collected = (item.Definition.methods & SalvageTransport.Inventory) != 0;
                    Authority.MarkGone(id, collected ? SalvageStatus.Collected : SalvageStatus.Delivered);
                    if (!collected && economy == null)
                        RecordDelivery(item);
                }
            }

            foreach (SalvagePositionSaveData saved in positions ?? Array.Empty<SalvagePositionSaveData>())
                if (FindObject(saved.id) is { Spawned: false } item && !Authority.Get(saved.id).IsGone)
                    item.RestorePosition(new Vector3(saved.x, saved.y, saved.z));

            if (economy?.spawnPoints == null)
                return;
            foreach (SpawnPointSaveData saved in economy.spawnPoints)
                spawnPoints.FirstOrDefault(point => point.PointId == saved.pointId)?.Restore(saved);
        }
    }
}
