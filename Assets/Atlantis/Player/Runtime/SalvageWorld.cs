using System;
using System.Collections.Generic;
using System.Linq;
using Atlantis.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Atlantis.Player
{
    // Scene owner of the salvage and economy authorities. A future host would own this object and route client
    // commands to it; clients would only mirror its state.
    [DefaultExecutionOrder(-100)]
    public sealed class SalvageWorld : MonoBehaviour
    {
        private static readonly Dictionary<SceneHandle, SalvageWorld> worldsByScene = new();
        private SceneHandle registeredScene;
        [SerializeField] private Seabed seabed;
        private readonly Dictionary<string, SalvageObject> objects = new();
        private readonly List<SalvageSpawnPoint> spawnPoints = new();
        private readonly List<PointOfInterest> pointsOfInterest = new();
        private readonly List<BuriedSalvage> buriedSites = new();
        private readonly List<IMetalDetectorTarget> detectorTargets = new();
        private readonly List<SalvageCarrier> carriers = new();
        private string[] savedRecovered = Array.Empty<string>();
        private SalvagePositionSaveData[] savedPositions = Array.Empty<SalvagePositionSaveData>();

        public SalvageAuthority Authority { get; } = new();
        public OperationEconomy Economy { get; } = new();
        public ExpeditionState Expedition { get; } = new();
        public OperationGoals Goals { get; } = new();
        // Visual hook: a load entered the boat's cargo.
        public event Action<SalvageObject> Delivered;
        public const float HeavyGoalKg = 80f;
        public IReadOnlyList<PointOfInterest> PointsOfInterest => pointsOfInterest;
        public IReadOnlyList<BuriedSalvage> BuriedSites => buriedSites;
        public IReadOnlyList<IMetalDetectorTarget> DetectorTargets => detectorTargets;
        public IReadOnlyList<SalvageCarrier> Carriers => carriers;
        public ClueDefinition LastClue { get; private set; }
        public float LastClueTime { get; private set; } = float.NegativeInfinity;
        public Dictionary<string, SalvageObject>.ValueCollection Objects => objects.Values;
        public IReadOnlyList<SalvageSpawnPoint> SpawnPoints => spawnPoints;
        internal Seabed Seabed => seabed;
        public void ConfigureSeabed(Seabed ground) => seabed = ground;

        public static SalvageWorld Find() => Find(SceneManager.GetActiveScene());
        public static SalvageWorld Find(Scene scene) =>
            worldsByScene.TryGetValue(scene.handle, out SalvageWorld world) ? world : null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void RegisterSceneFilter()
        {
            SceneManager.sceneLoaded -= HideLegacyContent;
            SceneManager.sceneLoaded += HideLegacyContent;
        }

        private static void HideLegacyContent(Scene scene, LoadSceneMode mode)
        {
            if (GameplayRules.LegacySystems)
                return;

            // Awake has registered authored IDs for the save loader. Disable gameplay before Start.
            foreach (GameObject root in scene.GetRootGameObjects())
                foreach (MonoBehaviour component in root.GetComponentsInChildren<MonoBehaviour>(true))
                    switch (component)
                    {
                        case PointOfInterest:
                        case ExplorationSite:
                            // Discovery volumes can share an object with architecture, a shop, or an entrance.
                            component.enabled = false;
                            break;
                        case SedimentProcessingStation:
                        case BoatTerminal { Kind: BoatTerminalKind.Sales }:
                        case SalvageObject:
                        case SalvageSpawnPoint:
                        case BuriedSalvage:
                        case BuriedExcavationObject:
                        case LiftBalloonRack:
                        case SalvageDeliveryZone:
                        case CluePickup:
                        case TabletPickup:
                        case PlanPickup:
                        case CampWorkbench:
                        case ResourceNode:
                        case EquipmentPracticeStation:
                        case ToolSwitchStation:
                            component.gameObject.SetActive(false);
                            break;
                    }
        }

        private void Awake()
        {
            registeredScene = gameObject.scene.handle;
            worldsByScene[registeredScene] = this;
        }

        private void OnDestroy()
        {
            if (worldsByScene.TryGetValue(registeredScene, out SalvageWorld world) && world == this)
                worldsByScene.Remove(registeredScene);
        }

        internal void Register(SalvageObject item)
        {
            if (Authority.Get(item.SalvageId) == null)
                Authority.Register(item.SalvageId, item.Definition.requiredLiftKg, item.Definition.methods,
                    item.Definition.liftSockets?.Select(socket => socket.id));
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

        // Registries replace per-frame FindObjectsByType scans (detector, carried loads).
        internal void Register(BuriedSalvage buried)
        {
            if (!buriedSites.Contains(buried))
                buriedSites.Add(buried);
            RegisterDetector(buried);
        }

        internal void RegisterDetector(IMetalDetectorTarget target) => detectorTargets.Add(target);
        internal void UnregisterDetector(IMetalDetectorTarget target) => detectorTargets.Remove(target);

        internal void Join(SalvageCarrier carrier)
        {
            if (!carriers.Contains(carrier))
                carriers.Add(carrier);
        }

        internal void Leave(SalvageCarrier carrier) => carriers.Remove(carrier);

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
        internal bool RecordDelivery(SalvageObject item)
        {
            bool added = Economy.TryAddCargo(new CargoEntry(item.SalvageId, item.Definition.id, item.Definition.baseValue,
                item.Definition.isStoryItem));
            if (added)
            {
                Delivered?.Invoke(item);
                if (GameplayRules.LegacySystems)
                {
                    Goals.Mark("deliver");
                    if (item.Definition.requiredLiftKg >= HeavyGoalKg)
                        Goals.Mark("heavy");
                }
            }
            return added;
        }

        // Fixed objects that left the world for good; spawned loot is tracked by its spawn point instead.
        public string[] RecoveredIds()
        {
            if (!GameplayRules.LegacySystems)
                return savedRecovered;
            var ids = new List<string>();
            foreach (SalvageRecord record in Authority.Records)
                if (record.IsGone && FindObject(record.Id) is { Spawned: false })
                    ids.Add(record.Id);
            return ids.ToArray();
        }

        public EconomySaveData CaptureEconomy() =>
            Economy.ToSaveData(spawnPoints.Select(point => point.ToSaveData()).ToArray());

        // Fixed salvage that was moved but not recovered keeps its spot across a reload. Ballooned loads keep
        // floating (rising or at the surface); a load in a diver's hands is dropped where it is and settles.
        public SalvagePositionSaveData[] CapturePositions() => !GameplayRules.LegacySystems ? savedPositions : objects.Values
            .Where(item => item != null && !item.Spawned && Authority.Get(item.SalvageId) is { IsGone: false } record &&
                (record.BalloonCapacityKg > 0f || item.TowedPositionChanged ||
                    (!item.NeedsExcavation && (item.transform.position - item.HomePosition).sqrMagnitude >
                        (item.HasLiftSockets ? 0.0001f : 0.25f))))
            .Select(item =>
            {
                SalvageRecord record = Authority.Get(item.SalvageId);
                int floating = !record.IsFloating || record.BalloonCapacityKg <= 0f
                    ? 0 : record.Status == SalvageStatus.Lifting ? 1 : 2;
                var attachments = record.Attachments.Count == 0 ? null : record.Attachments
                    .Select(entry => new BalloonAttachmentSaveData { socketId = entry.Key, capacityKg = entry.Value }).ToArray();
                return new SalvagePositionSaveData
                {
                    id = item.SalvageId, x = item.transform.position.x, y = item.transform.position.y,
                    z = item.transform.position.z, floating = floating, attachments = attachments,
                    balloonKg = attachments == null ? record.BalloonCapacityKg : 0f
                };
            }).ToArray();

        // Older saves have no economy block: their delivered loads become unsold cargo, nothing is paid out.
        public void RestoreSave(IEnumerable<string> recovered, EconomySaveData economy,
            ExpeditionSaveData expedition = null, SalvagePositionSaveData[] positions = null, string[] goals = null,
            bool legacyOperationPositions = false, ExcavationSaveData[] savedRegions = null)
        {
            Goals.Restore(goals);
            Economy.Restore(economy);
            // First: digs that were done reveal their hidden salvage in legacy play.
            Expedition.Restore(expedition);
            if (!GameplayRules.LegacySystems)
            {
                savedRecovered = recovered?.ToArray() ?? Array.Empty<string>();
                savedPositions = positions ?? Array.Empty<SalvagePositionSaveData>();
                if (economy == null)
                    foreach (string id in savedRecovered)
                        if (FindObject(id) is { Spawned: false, HasLiftSockets: false } item &&
                            (item.Definition.methods & SalvageTransport.Inventory) == 0)
                            RecordDelivery(item);
                RestoreSpawnPoints(economy);
                return;
            }

            var recoveredIds = (recovered ?? Array.Empty<string>())
                .Union(economy?.cargo?.Select(item => item.id) ?? Enumerable.Empty<string>());
            foreach (string id in recoveredIds)
            {
                SalvageObject item = FindObject(id);
                if (item == null || item.Spawned || Authority.Get(id).IsGone)
                    continue;

                bool collected = (item.Definition.methods & SalvageTransport.Inventory) != 0;
                Authority.MarkGone(id, collected ? SalvageStatus.Collected : SalvageStatus.Delivered);
                if (!collected && economy == null && !item.HasLiftSockets)
                    RecordDelivery(item);
                if (item.TryGetComponent(out BuriedExcavationObject _))
                    item.gameObject.SetActive(false);
            }

            foreach (SalvagePositionSaveData saved in positions ?? Array.Empty<SalvagePositionSaveData>())
                if (FindObject(saved.id) is { Spawned: false, AccessBlocked: false } item && !Authority.Get(saved.id).IsGone)
                {
                    if (saved.attachments?.Length > 0)
                    {
                        if (item.NeedsExcavation || !Authority.RestoreAttachments(saved.id, saved.attachments, saved.floating))
                            continue;
                    }
                    else
                    {
                        if (saved.floating > 0 && !Authority.RestoreFloating(saved.id, saved.balloonKg, surfaced: saved.floating == 2))
                            continue;
                        if (item.NeedsExcavation)
                        {
                            var burial = item.GetComponent<BuriedExcavationObject>();
                            // A load already moved before its excavation region was authored keeps that progress.
                            if (legacyOperationPositions || saved.floating > 0 ||
                                savedRegions?.Any(region => region.regionId == burial.Site.RegionId) != true)
                                burial.RestoreLegacyExposure();
                        }
                    }
                    if (item.NeedsExcavation)
                        continue;
                    item.RestorePosition(new Vector3(saved.x, saved.y, saved.z));
                }

            RestoreSpawnPoints(economy);
            InferGoals();
        }

        private void RestoreSpawnPoints(EconomySaveData economy)
        {
            if (economy?.spawnPoints != null)
                foreach (SpawnPointSaveData saved in economy.spawnPoints)
                    spawnPoints.FirstOrDefault(point => point.PointId == saved.pointId)?.Restore(saved);
        }

        // Saves from before the goal list (or with progress made another way) never show outdated first steps.
        private void InferGoals()
        {
            bool delivered = Economy.Cargo.Count > 0;
            foreach (SalvageRecord record in Authority.Records)
            {
                if (record.Status == SalvageStatus.Collected)
                    Goals.Mark("collect_small");
                if (record.Status == SalvageStatus.Delivered)
                {
                    delivered = true;
                    if (record.RequiredLiftKg >= HeavyGoalKg)
                        Goals.Mark("heavy");
                }
            }
            if (delivered)
            {
                Goals.Mark("carry");
                Goals.Mark("deliver");
            }
            foreach (int level in Economy.Levels.Values)
                if (level > 1)
                {
                    Goals.Mark("sell");
                    Goals.Mark("upgrade");
                }
            if (Economy.Balance > 0)
                Goals.Mark("sell");
            foreach (PointOfInterest point in pointsOfInterest)
            {
                PoiStatus status = Expedition.Status(point.Id);
                if (status != PoiStatus.Unknown && !point.Definition.startsLocated && point.Definition.requiredClue == null)
                    Goals.Mark("sonar");
                if (status >= PoiStatus.Discovered && point.Definition.kind == PoiKind.Shipwreck)
                    Goals.Mark("wreck");
            }
            if (Expedition.FoundClues.Count > 0)
                Goals.Mark("clue");
            if (Goals.CompletedCount > 0)
                Goals.Mark("swim");
        }
    }
}
