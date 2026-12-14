using Atlantis.Core;
using UnityEngine;

namespace Atlantis.Player
{
    [DefaultExecutionOrder(150)]
    [RequireComponent(typeof(PlayerInventory))]
    public sealed class PlayerExploration : MonoBehaviour
    {
        [SerializeField] private string regionId = "region.coral_gardens";

        private PlayerInventory inventory;
        private PlayerVitals vitals;
        private PlayerInputReader input;
        private VisitedCell? previousCell;
        private Vector3 previousPosition;
        private bool? wasAtCamp;
        private float horizontalDistance, riseDistance, diveDistance;
        private const float WhaleTipSeconds = 7f;
        private float whaleGuideElapsed;
        public int WhaleGuideStep { get; private set; } = -1;

        public TutorialState Tutorial { get; private set; } = new();

        public DiscoveryState Discovery { get; private set; } = new();
        public MapState Map { get; private set; } = new();
        public string RegionId => regionId;
        public float SurfaceY => vitals != null ? vitals.Vitals?.Settings.waterSurfaceY ?? 0f : 0f;
        public VisitedCell? CurrentCell => previousCell;
        public int DiscoveredCaves => Discovery.Locations.Count;
        public int CollectedTablets => Discovery.Findings.Count;

        private void Awake()
        {
            inventory = GetComponent<PlayerInventory>();
            vitals = GetComponent<PlayerVitals>();
            input = GetComponent<PlayerInputReader>();
            previousPosition = transform.position;
        }

        private void OnEnable()
        {
            if (vitals == null)
                return;
            vitals.CheckpointReached += RecordRefill;
            vitals.Respawned += ResetTutorialPosition;
            vitals.ReturnedToCheckpoint += ResetTutorialPosition;
        }

        private void OnDisable()
        {
            if (vitals == null)
                return;
            vitals.CheckpointReached -= RecordRefill;
            vitals.Respawned -= ResetTutorialPosition;
            vitals.ReturnedToCheckpoint -= ResetTutorialPosition;
        }

        private void LateUpdate()
        {
            Vector3 position = transform.position;
            UpdateTutorial(position);
            UpdateWhaleGuide();
            float y = position.y - SurfaceY;
            if (!Map.TryGetCell(regionId, position.x, y, position.z, out VisitedCell cell) ||
                (previousCell.HasValue && previousCell.Value.Equals(cell)))
                return;

            previousCell = cell;
            Map.Visit(cell);
        }

        private void UpdateTutorial(Vector3 position)
        {
            Vector3 movement = position - previousPosition;
            previousPosition = position;
            if (!GameplayRules.LegacySystems || vitals?.Vitals == null || input == null || Tutorial.Finished)
                return;

            Tutorial.Tick(Time.deltaTime);
            if (vitals.IsAtCamp && !Tutorial.HasCompleted("refill"))
                RecordRefill();
            if (input.isActiveAndEnabled && !input.HasMenu)
            {
                if (input.AppliedLook)
                    CompleteTutorial("look");
                if (input.MoveInput.sqrMagnitude > 0f && !Tutorial.HasCompleted("swim"))
                {
                    horizontalDistance += new Vector2(movement.x, movement.z).magnitude;
                    if (horizontalDistance >= 1.5f)
                        CompleteTutorial("swim");
                }
                if (input.VerticalInput > 0f && !Tutorial.HasCompleted("ascend"))
                {
                    riseDistance += Mathf.Max(0f, movement.y);
                    if (riseDistance >= 0.65f)
                        CompleteTutorial("ascend");
                }
                if (input.VerticalInput < 0f && !Tutorial.HasCompleted("descend"))
                {
                    diveDistance += Mathf.Max(0f, -movement.y);
                    if (diveDistance >= 0.65f)
                        CompleteTutorial("descend");
                }
            }

            if (wasAtCamp == true && !vitals.IsAtCamp && Tutorial.LeaveCamp())
                inventory.RequestSave();
            if (vitals.IsAtCamp && (wasAtCamp == false || Tutorial.PrototypeGoalCompleted) && Tutorial.ReturnToCamp())
            {
                inventory.Report(Tutorial.Finished ? "Prototip tamamlandı" : "İlk sefer tamamlandı. İkinci sefere çık.");
                inventory.RequestSave();
            }
            wasAtCamp = vitals.IsAtCamp;
        }

        private void ResetTutorialPosition()
        {
            previousPosition = transform.position;
            wasAtCamp = vitals.IsAtCamp;
        }

        private void RecordRefill()
        {
            if (!vitals.IsAtCamp)
                return;
            if (!Tutorial.HasCompleted("refill"))
                inventory.Report("Kamp ikmalinde otomatik kayıt");
            CompleteTutorial("refill");
        }

        public void CompleteTutorial(string step)
        {
            if (Tutorial.Complete(step))
                inventory.RequestSave();
        }

        public void RecordHarvest(string itemId, int amount)
        {
            if (Tutorial.RecordHarvest(itemId, amount))
                inventory.RequestSave();
        }

        public void RestoreTutorial(TutorialSaveData data)
        {
            Tutorial = TutorialState.FromSaveData(data);
            WhaleGuideStep = -1;
            ResetTutorialPosition();
        }

        internal void StartWhaleGuide()
        {
            if (Tutorial.WhaleGuideSeen || Tutorial.WhaleGuidePending)
                return;
            Tutorial.WhaleGuidePending = true;
            inventory.RequestSave();
        }

        public void ShowPendingWhaleGuide()
        {
            if (!Tutorial.WhaleGuidePending)
                return;
            Tutorial.WhaleGuidePending = false;
            Tutorial.WhaleGuideSeen = true;
            whaleGuideElapsed = 0f;
            WhaleGuideStep = 0;
            inventory.RequestSave();
        }

        internal bool TryDismissWhaleGuide()
        {
            if (WhaleGuideStep < 0)
                return false;
            WhaleGuideStep = -1;
            return true;
        }

        private void UpdateWhaleGuide()
        {
            if (WhaleGuideStep < 0 || input == null || input.HasMenu || input.WheelCapturesInput)
                return;
            whaleGuideElapsed += Time.deltaTime;
            if (whaleGuideElapsed >= WhaleTipSeconds)
            {
                whaleGuideElapsed -= WhaleTipSeconds;
                WhaleGuideStep = WhaleGuideStep < 3 ? WhaleGuideStep + 1 : -1;
            }
        }

        public void MarkExpeditionResultShown()
        {
            if (Tutorial.MarkResultShown())
                inventory.RequestSave();
        }

        public void RecordJournalViewed()
        {
            if (Tutorial.HasCompleted("tablet"))
                CompleteTutorial("journal");
        }

        public bool MarkSignal(string id)
        {
            bool discovered = Discovery.MarkSignal(id);
            if (id == "signal.tablet_cave")
                CompleteTutorial("scan");
            if (discovered)
                inventory.RequestSave();
            return discovered;
        }

        public void Discover(ExplorationSite site)
        {
            if (!site.IsAvailableTo(this) || !Discovery.DiscoverLocation(site.LocationId))
                return;

            Discovery.AddJournalEntry(site.JournalEntryId);
            if (site.LocationId == "location.crystal_cave")
                CompleteTutorial("crystal_cave");
            if (site.LocationId == "location.tablet_cave")
                CompleteTutorial("tablet_cave");
            inventory.Report($"Keşfedildi: {site.DisplayName}");
            inventory.RequestSave();
        }

        public bool CollectTablet(string findingId, string displayName, string journalEntryId)
        {
            if (!Discovery.CollectFinding(findingId))
                return false;

            Discovery.AddJournalEntry(journalEntryId);
            if (findingId == "finding.first_tablet")
                CompleteTutorial("tablet");
            inventory.Report($"Günlüğe eklendi: {displayName}");
            inventory.RequestSave();
            return true;
        }

        public void PlaceMarker()
        {
            Vector3 position = transform.position;
            bool added = Map.TryAddMarker(regionId, position.x, position.y - SurfaceY, position.z, out string reason);
            if (added && vitals != null && vitals.IsAtCamp)
                CompleteTutorial("marker");
            inventory.Report(added ? $"Kişisel işaret {Map.Markers.Count}/{MapState.MarkerLimit} eklendi" : reason);
        }

        public ExplorationSaveData ToSaveData() => Map.ToSaveData(Discovery.ToSaveData());

        public void LoadSaveData(ExplorationSaveData data)
        {
            Discovery = DiscoveryState.FromSaveData(data);
            Map = MapState.FromSaveData(data, Map.DepthLayerSize);
            previousCell = null;
        }
    }
}
