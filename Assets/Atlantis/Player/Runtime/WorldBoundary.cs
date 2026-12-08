using UnityEngine;

namespace Atlantis.Player
{
    [DefaultExecutionOrder(80)]
    [RequireComponent(typeof(PlayerVitals), typeof(PlayerInventory))]
    public sealed class WorldBoundary : MonoBehaviour
    {
        [SerializeField] private Vector2 halfExtents = new(125f, 125f);
        [SerializeField, Min(0f)] private float warningDistance = 12f;
        [SerializeField, Min(0f)] private float returnDelay = 1.5f;
        [SerializeField] private Terrain terrain;
        [SerializeField] private Seabed seabed;

        private PlayerVitals vitals;
        private PlayerInventory inventory;
        private float timeOutside;

        public bool IsOutside { get; private set; }
        public bool IsNearBoundary { get; private set; }
        public float WarningDistance => warningDistance;
        public string Warning => IsOutside ? "Bölge dışındasın · Güvenli noktaya dönülüyor"
            : IsNearBoundary ? "Bölge sınırına yaklaşıyorsun" : null;

        private void Awake()
        {
            vitals = GetComponent<PlayerVitals>();
            inventory = GetComponent<PlayerInventory>();
        }

        public bool Contains(Vector3 point, float margin = 0f) =>
            Mathf.Abs(point.x) <= halfExtents.x - margin && Mathf.Abs(point.z) <= halfExtents.y - margin;

        public Vector3 ClampInside(Vector3 point, float margin) =>
            new(Mathf.Clamp(point.x, -halfExtents.x + margin, halfExtents.x - margin), point.y,
                Mathf.Clamp(point.z, -halfExtents.y + margin, halfExtents.y - margin));

        public bool CanPlaceRecoveryBag(Vector3 point, float radius) =>
            Contains(point, radius) && HasTerrainClearance(point, radius);

        public void ConfigureSeabed(Seabed ground) => seabed = ground;

        internal bool IsSeabed(Collider collider) =>
            seabed != null ? seabed.IsGround(collider) : collider is TerrainCollider || ExcavationSite.OwnerOf(collider) != null;

        internal ExcavationSite ExcavationAt(Vector3 point) => seabed?.ExcavationAt(point);

        public bool HasTerrainClearance(Vector3 point, float clearance)
        {
            if (seabed != null)
                return seabed.TryGetSeabedHeight(point, out float ground) && point.y - clearance > ground;
            var site = GetComponent<ExcavationTool>()?.HomeSite;
            if (site != null && site.TryGroundHeight(point, out float testGround))
                return point.y - clearance > testGround;
            return terrain == null || point.y - clearance > terrain.transform.position.y + terrain.SampleHeight(point);
        }

        private void Update()
        {
            Vector3 position = transform.position;
            IsNearBoundary = !Contains(position, warningDistance);
            IsOutside = !Contains(position);
            if (!IsOutside)
            {
                timeOutside = 0f;
                return;
            }

            timeOutside += Time.timeScale == 0f ? Time.unscaledDeltaTime : Time.deltaTime;
            if (timeOutside < returnDelay)
                return;

            vitals.ReturnToCheckpoint();
            inventory.Report("Güvenli noktaya döndün");
            IsNearBoundary = IsOutside = false;
            timeOutside = 0f;
        }
    }
}
