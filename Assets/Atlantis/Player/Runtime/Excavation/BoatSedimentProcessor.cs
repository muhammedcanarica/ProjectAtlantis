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
        private OperationEconomy economy;
        private const double FleetSaveInterval = 5d;
        private bool fleetSavePending;
        private double nextFleetSave;
        private Transform deliveryShell;
        private Renderer deliveryLabel;
        private Transform labelView;

        public SedimentProcessing State { get; private set; }
        public bool ProbeRunning { get; set; }
        public int Density => definition.defaultRegion.profile.DensityKgPerM3;
        public int PricePerLitre => definition.pricePerLitre;
        internal BoatSedimentDefinition Definition => definition;
        public EquipmentUpgradeDefinition Equipment => definition.equipment;
        public bool HasSluice => SalvageWorld.Find(gameObject.scene)?.Economy.Level(Equipment.id) >= 2;
        public string Format(long grams) => $"{SedimentDepositZone.Litres(grams, Density)} L";
        public bool AllowsAreaSize(float x, float z) =>
            x >= definition.minDigAreaSize && x <= definition.maxDigAreaSize &&
            z >= definition.minDigAreaSize && z <= definition.maxDigAreaSize;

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
            economy = SalvageWorld.Find(gameObject.scene)?.Economy;
            if (economy != null)
                economy.Changed += ApplyCarryCapacity;
            ApplyCarryCapacity();
        }

        private void OnDestroy()
        {
            if (economy != null)
                economy.Changed -= ApplyCarryCapacity;
        }

        public ShipGrowthVisual ShipVisual { get; private set; }

        private void Start()
        {
            if (GameplayRules.LegacySystems)
                return;
            TryGetDeliveryPoint(out _);
            // The authored boat model becomes the anchor for the ship of the current level (ATL-C04).
            Transform boat = transform.Find("Salvage Boat");
            ShipGrowthDefinition ship = player != null ? player.Content?.ship : null;
            if (boat != null && ship != null && economy != null)
            {
                ShipVisual = gameObject.AddComponent<ShipGrowthVisual>();
                ShipVisual.Initialize(boat, ship, economy);
            }
        }

        public bool TryGetDeliveryPoint(out Vector3 position)
        {
            position = default;
            if (GameplayRules.LegacySystems || !isActiveAndEnabled)
                return false;
            if (deliveryShell == null)
            {
                var boundary = player != null ? player.GetComponent<WorldBoundary>() : null;
                var boatRefill = GetComponentInChildren<RefillZone>();
                if (boatRefill == null || !FindGround(boatRefill.transform.position, boundary, out position))
                {
                    var zone = GetComponentInChildren<SedimentDepositZone>();
                    if (zone == null || !FindGround(zone.transform.position, boundary, out position))
                        return false;
                }
                CreateDeliveryShell(position);
            }
            position = deliveryShell.position;
            return true;
        }

        private bool FindGround(Vector3 origin, WorldBoundary boundary, out Vector3 point)
        {
            float nearest = float.PositiveInfinity;
            point = default;
            foreach (var hit in Physics.RaycastAll(origin + Vector3.up * 6f, Vector3.down, 170f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (hit.distance >= nearest || hit.collider.gameObject.scene != gameObject.scene ||
                    !(boundary != null ? boundary.IsSeabed(hit.collider) :
                        hit.collider is TerrainCollider || ExcavationSite.OwnerOf(hit.collider) != null))
                    continue;
                nearest = hit.distance;
                point = hit.point;
            }
            return float.IsFinite(nearest);
        }

        private void CreateDeliveryShell(Vector3 position)
        {
            deliveryShell = new GameObject("Canlı teslim kabuğu").transform;
            deliveryShell.SetParent(transform, worldPositionStays: true);
            deliveryShell.SetPositionAndRotation(position, Quaternion.identity);
            AddShellHalf(new Vector3(0f, 0.13f, 0f), 0f);
            AddShellHalf(new Vector3(0f, 0.48f, -0.6f), -52f);

            var text = new GameObject("Teslim etiketi").AddComponent<TextMesh>();
            text.transform.SetParent(deliveryShell, worldPositionStays: false);
            text.transform.localPosition = Vector3.up * 1.25f;
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.anchor = TextAnchor.MiddleCenter;
            text.text = "Canlı teslim kabuğu";
            text.fontSize = 44;
            text.characterSize = 0.055f;
            definition.ApplyWorldLabelMaterial(text);
            deliveryLabel = text.GetComponent<Renderer>();
            deliveryLabel.enabled = false;
        }

        private void AddShellHalf(Vector3 offset, float pitch)
        {
            if (definition.deliveryShellMaterial == null)
                return;
            GameObject half = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            half.transform.SetParent(deliveryShell, worldPositionStays: false);
            half.transform.localPosition = offset;
            half.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
            half.transform.localScale = new Vector3(2.2f, 0.23f, 1.65f);
            var collider = half.GetComponent<Collider>();
            collider.enabled = false;
            Destroy(collider);
            var colour = new Color(0.95f, 0.61f, 0.39f);
            var properties = new MaterialPropertyBlock();
            properties.SetColor("_BaseColor", colour);
            properties.SetColor("_Color", colour);
            var renderer = half.GetComponent<Renderer>();
            renderer.sharedMaterial = definition.deliveryShellMaterial;
            renderer.SetPropertyBlock(properties);
        }

        private void LateUpdate()
        {
            if (deliveryLabel == null)
                return;
            if (labelView == null && Camera.main is Camera camera)
                labelView = camera.transform;
            if (labelView == null)
                return;
            Vector3 direction = deliveryLabel.transform.position - labelView.position;
            deliveryLabel.enabled = direction.sqrMagnitude < 16f * 16f;
            direction.y = 0f;
            if (deliveryLabel.enabled && direction.sqrMagnitude > 0.0001f)
                deliveryLabel.transform.rotation = Quaternion.LookRotation(direction);
        }

        internal long DeliverCompanion(SedimentStock stock) => DeliverFleetStock(stock).MovedGrams;

        internal (long MovedGrams, long PaidLitres, long Earned) DeliverFleetStock(SedimentStock stock)
        {
            var result = State.DeliverCreatureStock(stock, home.Stock, Density, definition.pricePerLitre, economy);
            if (result.MovedGrams > 0 || result.Earned > 0)
            {
                SalvageWorld.Find(gameObject.scene)?.Goals.Mark("deliver");
                // A whole fleet delivering would write the world every few frames; batch them (one snapshot keeps it consistent).
                fleetSavePending = true;
            }
            return result;
        }

        private void ApplyCarryCapacity()
        {
            if (home.Stock != null)
                home.Stock.CapacityGrams = (long)(player.Content?.UpgradeValue(economy, UpgradeStat.SedimentCarry,
                    definition.playerLitres) ?? definition.playerLitres) * Density;
        }

        public long Deposit(PlayerInventory actor) => Deposit(actor, out _, out _);

        public long Deposit(PlayerInventory actor, out long paidLitres, out long earned)
        {
            paidLitres = earned = 0;
            if (actor == null || actor != player || home.Stock == null)
                return 0;
            var (moved, litres, income) = State.Deliver(home.Stock, Density, definition.pricePerLitre, economy);
            paidLitres = litres;
            earned = income;
            if (moved > 0 || earned > 0)
            {
                if (!GameplayRules.LegacySystems)
                    SalvageWorld.Find(gameObject.scene)?.Goals.Mark("deliver");
                actor.RequestSave();
            }
            return moved;
        }

        public int CapacityLitres(SedimentStation station) =>
            Mathf.RoundToInt(Equipment.At(station == SedimentStation.Manual ? 1 : 2).value);

        private (long CapacityGrams, double FullSeconds) BatchSettings(SedimentStation station) =>
            ((long)CapacityLitres(station) * Density,
                station == SedimentStation.Manual ? definition.sieveSeconds : definition.sluiceSeconds);

        private SedimentDistribution DistributionFor(string id) =>
            distributions.TryGetValue(id, out var region) ? region : fallback;

        public bool IsValidSave(SedimentProcessingSaveData data, bool legacySnapshot) =>
            State.IsValidSave(data, BatchSettings, DistributionFor, LegacyBatchSettings, legacySnapshot);

        // The schema-5 rules remain readable for any reserved batch until it is collected.
        private (long, double) LegacyBatchSettings(SedimentStation station) =>
            station == SedimentStation.Manual ? (30L * Density, 4d) : (300L * Density, 14d);

        public bool TryStart(PlayerInventory actor, SedimentStation station)
        {
            if (actor == null || actor != player || (station == SedimentStation.Sluice && !HasSluice))
                return false;
            var (capacity, seconds) = BatchSettings(station);
            if (!State.TryStart(station, capacity, seconds, DistributionFor, SedimentProcessing.RateRule))
                return false;
            actor.RequestSave();
            return true;
        }

        public bool CanReveal(SedimentStation station)
        {
            var batch = State.Batch(station);
            return GameplayRules.LegacySystems && batch?.IsComplete == true && (!requirePersistence ||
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
            if (fleetSavePending && Time.unscaledTimeAsDouble >= nextFleetSave)
            {
                fleetSavePending = false;
                nextFleetSave = Time.unscaledTimeAsDouble + FleetSaveInterval;
                player.RequestSave();
            }
        }
    }
}
