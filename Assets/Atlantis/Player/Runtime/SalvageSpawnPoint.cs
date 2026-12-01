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
        [SerializeField, Min(1f)] private float respawnSeconds = 120f;
        [SerializeField, Min(0f)] private float hiddenDistance = 25f;
        [SerializeField] private float waterSurfaceY;

        private SalvageObject current;
        private bool restored;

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

        private void Awake()
        {
            if (string.IsNullOrWhiteSpace(pointId) || definition == null || template == null || definition.isStoryItem)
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
                Spawn(1);
        }

        private void Update()
        {
            SalvageWorld world = SalvageWorld.Find(gameObject.scene);
            if (world == null)
                return;

            if (Active)
            {
                SalvageRecord record = world.Authority.Get(CurrentId);
                if (record != null && record.IsGone)
                {
                    Active = false;
                    RemainingSeconds = respawnSeconds;
                }
                return;
            }

            RemainingSeconds = Mathf.Max(0f, RemainingSeconds - Time.deltaTime);
            if (RemainingSeconds <= 0f && !DiverNearby())
                Spawn(Generation + 1);
        }

        public SpawnPointSaveData ToSaveData() => new()
        {
            pointId = pointId, generation = Generation, active = Active, remainingSeconds = RemainingSeconds
        };

        public void Restore(SpawnPointSaveData saved)
        {
            restored = true;
            RemainingSeconds = Mathf.Min(saved.remainingSeconds, respawnSeconds);
            if (saved.active)
                Spawn(Mathf.Max(1, saved.generation));
            else
            {
                Despawn();
                Generation = saved.generation;
                Active = false;
            }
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
            GameObject item = Instantiate(template, transform.position, template.transform.rotation, transform);
            item.name = $"{definition.displayName} ({CurrentId})";
            current = item.AddComponent<SalvageObject>();
            current.Configure(definition, CurrentId, waterSurfaceY);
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
