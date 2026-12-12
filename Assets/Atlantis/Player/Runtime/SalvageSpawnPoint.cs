using Atlantis.Core;
using UnityEngine;

namespace Atlantis.Player
{
    // A fixed recovery spot that renews ordinary loot. At most one item exists per point; a new one appears only
    // after the previous one left the world, the timer ran out and no diver is close enough to see it pop in.
    // The timer and generation are saved, so reloading neither speeds it up nor duplicates the item.
    public sealed class SalvageSpawnPoint : MonoBehaviour
    {
        [SerializeField] private string pointId;
        [SerializeField] private SalvageDefinition definition;
        [Tooltip("Inactive visual clone source: a primitive with renderer and collider, no SalvageObject.")]
        [SerializeField] private GameObject template;
        [SerializeField] private SalvageDefinition alternateDefinition;
        [SerializeField] private GameObject alternateTemplate;
        [SerializeField, Min(1f)] private float respawnSeconds = 120f;
        [SerializeField, Min(0f)] private float hiddenDistance = 25f;
        [SerializeField] private float waterSurfaceY;

        private SalvageObject current;
        private bool restored;
        private int seed;

        public string PointId => pointId;
        public SalvageDefinition Definition => definition;
        public int Generation { get; private set; }
        public bool Active { get; private set; }
        public float RemainingSeconds { get; private set; }
        public SalvageObject Current => current;
        public string CurrentId => $"{pointId}.{Generation}";

        public void Configure(string id, SalvageDefinition salvage, GameObject visual, float respawn, float surfaceY)
        {
            pointId = id;
            definition = salvage;
            template = visual;
            respawnSeconds = respawn;
            waterSurfaceY = surfaceY;
        }

        public void ConfigureAlternative(SalvageDefinition salvage, GameObject visual)
        {
            alternateDefinition = salvage;
            alternateTemplate = visual;
        }

        private void Awake()
        {
            if (string.IsNullOrWhiteSpace(pointId) || definition == null || template == null || definition.isStoryItem ||
                (alternateDefinition != null && (alternateDefinition.isStoryItem || alternateTemplate == null)))
            {
                // Story items are one of a kind and must never renew.
                Debug.LogError("SalvageSpawnPoint needs an id, a non-story definition and a template.", this);
                enabled = false;
                return;
            }
            SalvageWorld.Find(gameObject.scene)?.Register(this);
        }

        private void Start()
        {
            // A new game starts with every point stocked; a loaded save has already restored the state.
            if (!restored && enabled)
                SpawnNext();
        }

        private void Update()
        {
            SalvageWorld world = SalvageWorld.Find(gameObject.scene);
            if (world == null)
                return;

            if (Active)
            {
                RecordConsumption(world);
                return;
            }

            RemainingSeconds = Mathf.Max(0f, RemainingSeconds - Time.deltaTime);
            if (RemainingSeconds <= 0f && Generation < int.MaxValue && !DiverNearby())
                SpawnNext();
        }

        private void RecordConsumption(SalvageWorld world)
        {
            if (!Active || world?.Authority.Get(CurrentId)?.IsGone != true)
                return;
            Active = false;
            RemainingSeconds = respawnSeconds;
        }

        public SpawnPointSaveData ToSaveData()
        {
            // Consumption can happen after this component's Update and before SaveManager's LateUpdate.
            if (GameplayRules.LegacySystems)
                RecordConsumption(SalvageWorld.Find(gameObject.scene));
            return new SpawnPointSaveData
            {
                pointId = pointId, generation = Generation, active = Active, remainingSeconds = RemainingSeconds, seed = seed
            };
        }

        public void Restore(SpawnPointSaveData saved)
        {
            restored = true;
            seed = saved.seed;
            RemainingSeconds = Mathf.Min(saved.remainingSeconds, respawnSeconds);
            if (!GameplayRules.LegacySystems)
            {
                Generation = saved.generation;
                Active = saved.active;
                RemainingSeconds = saved.remainingSeconds;
            }
            else if (saved.active)
                Spawn(Mathf.Max(1, saved.generation));
            else
            {
                Despawn();
                Generation = saved.generation;
                Active = false;
            }
        }

        private void SpawnNext()
        {
            if (alternateDefinition != null && seed == 0)
                seed = Generation == 0 ? System.Guid.NewGuid().GetHashCode() | 1 : LegacySeed();
            Spawn(Generation + 1);
        }

        private int LegacySeed()
        {
            // Old saves had no seed. Use a stable value for their next generation, even before the next save.
            uint hash = 2166136261u;
            foreach (char character in pointId)
                hash = unchecked((hash ^ character) * 16777619u);
            return unchecked((int)hash) | 1;
        }

        // Test hook and designer shortcut: let the timer run out now.
        public void ExpireTimer() => RemainingSeconds = 0f;

        private bool DiverNearby()
        {
            float limit = hiddenDistance * hiddenDistance;
            foreach (SalvageCarrier carrier in SalvageWorld.Find(gameObject.scene).Carriers)
                if (carrier.isActiveAndEnabled && (carrier.transform.position - transform.position).sqrMagnitude < limit)
                    return true;
            return false;
        }

        private void Spawn(int generation)
        {
            Despawn();
            Generation = generation;
            Active = true;
            RemainingSeconds = 0f;

            // The template is inactive, so Awake on the new SalvageObject runs only after Configure.
            // Seed zero is an existing unseeded generation and keeps its authored type.
            uint roll = unchecked((uint)seed ^ ((uint)generation * 0x9e3779b9u));
            roll = unchecked((roll ^ (roll >> 16)) * 0x7feb352du);
            bool alternate = alternateDefinition != null && seed != 0 && ((roll ^ (roll >> 15)) & 1u) != 0;
            SalvageDefinition selected = alternate ? alternateDefinition : definition;
            GameObject visual = alternate ? alternateTemplate : template;
            GameObject item = Instantiate(visual, transform.position, visual.transform.rotation, transform);
            item.name = $"{selected.displayName} ({CurrentId})";
            current = item.AddComponent<SalvageObject>();
            current.Configure(selected, CurrentId, waterSurfaceY);
            current.Spawned = true;
            item.SetActive(true);
        }

        private void Despawn()
        {
            if (current != null)
            {
                SalvageWorld.Find(gameObject.scene)?.Unregister(current);
                current.gameObject.SetActive(false);
                Destroy(current.gameObject);
            }
            current = null;
        }
    }
}
