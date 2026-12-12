using System;
using Atlantis.Core;
using UnityEngine;

namespace Atlantis.Player
{
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(PlayerSwimController), typeof(CharacterController))]
    public sealed class PlayerVitals : MonoBehaviour
    {
        [SerializeField] private VitalsProfile profile;
        [SerializeField] private Transform initialCheckpoint;

        private PlayerSwimController swim;
        private CharacterController controller;
        private WorldBoundary boundary;
        private Collider[] overlaps = new Collider[8];

        public DiverVitals Vitals { get; private set; }
        public float Depth { get; private set; }
        public bool IsRefilling { get; private set; }
        public bool IsAtCamp { get; private set; }
        public Vector3 CheckpointPosition { get; private set; }
        public bool FreezeVitals { get; set; }
#if UNITY_EDITOR || ATLANTIS_DEV
        internal bool DeveloperUnlimitedOxygen { get; set; }
        internal bool DeveloperPressureImmunity { get; set; }
        internal bool DeveloperImmortality { get; set; }
#endif

        public event Action<VitalsEvents> VitalsChanged;
        public event Action Died;
        public event Action Respawned;
        public event Action ReturnedToCheckpoint;
        public event Action CheckpointReached;

        private void Awake()
        {
            if (profile == null || profile.settings == null)
            {
                Debug.LogError("PlayerVitals requires a Vitals Profile with settings.", this);
                enabled = false;
                return;
            }

            swim = GetComponent<PlayerSwimController>();
            controller = GetComponent<CharacterController>();
            TryGetComponent(out boundary);
            Vitals = new DiverVitals(profile.settings);
            CheckpointPosition = initialCheckpoint != null ? initialCheckpoint.position : transform.position;
            if (GetDepth(CheckpointPosition.y) > Vitals.SafeDepth)
                Debug.LogWarning("PlayerVitals initial checkpoint is below the safe depth.", this);
        }

        private void Update()
        {
            if (boundary != null && boundary.isActiveAndEnabled && boundary.IsOutside)
            {
                Depth = GetDepth(transform.position.y);
                IsRefilling = IsAtCamp = false;
                return;
            }

            bool wasRefilling = IsRefilling;
            Vector3 previousCheckpoint = CheckpointPosition;
            UpdateLocation();
            // Leave the legacy vitals values intact while keeping location and checkpoints available.
            if (!GameplayRules.LegacySystems || FreezeVitals)
                return;

            if (IsRefilling && Depth <= Vitals.SafeDepth &&
                (!wasRefilling || !previousCheckpoint.Equals(CheckpointPosition)))
                CheckpointReached?.Invoke();

            VitalsEvents events = Vitals.Tick(new VitalsInput
            {
                DeltaTime = Time.deltaTime,
                Sprinting = swim.enabled && swim.IsSprinting,
                Refilling = IsRefilling,
                Depth = Depth,
#if UNITY_EDITOR || ATLANTIS_DEV
                UnlimitedOxygen = DeveloperUnlimitedOxygen,
                IgnorePressureDamage = DeveloperPressureImmunity,
                Immortal = DeveloperImmortality
#endif
            });

            if (events != VitalsEvents.None)
                VitalsChanged?.Invoke(events);

            if (Vitals.IsDead)
            {
                Died?.Invoke();
                Respawn();
            }
        }

        public void RestoreCheckpoint(Vector3 position, float oxygenCapacity, float safeDepth)
        {
            CheckpointPosition = position;
            Vitals.ApplyDepthTier(oxygenCapacity, safeDepth);
            RestoreAtCheckpoint();
        }

        public void Respawn()
        {
            RestoreAtCheckpoint();
            Respawned?.Invoke();
        }

        private void RestoreAtCheckpoint()
        {
            MoveToCheckpoint();
            Vitals.RestoreFull();
            UpdateLocation();
        }

        public void ReturnToCheckpoint()
        {
            if (TryGetComponent(out PlayerInputReader input))
                input.CloseAllMenus();
            MoveToCheckpoint();
            ReturnedToCheckpoint?.Invoke();
        }

        private void MoveToCheckpoint()
        {
            bool swimWasEnabled = swim.enabled;
            bool controllerWasEnabled = controller.enabled;
            swim.enabled = false;
            controller.enabled = false;
            transform.position = CheckpointPosition;
            controller.enabled = controllerWasEnabled;
            swim.enabled = swimWasEnabled;
        }

        private void UpdateLocation()
        {
            Depth = GetDepth(transform.position.y);
            IsRefilling = Depth <= Vitals.Settings.surfaceRefillDepth;
            IsAtCamp = false;
            UpdateRefillZones();
        }

        private float GetDepth(float worldY) => Mathf.Max(0f, Vitals.Settings.waterSurfaceY - worldY);

        private void UpdateRefillZones()
        {
            Vector3 scale = transform.lossyScale;
            float radius = controller.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
            float halfHeight = controller.height * Mathf.Abs(scale.y) * 0.5f;
            Vector3 axis = transform.up * Mathf.Max(0f, halfHeight - radius);
            Vector3 center = transform.TransformPoint(controller.center);

            int count;
            while (true)
            {
                count = Physics.OverlapCapsuleNonAlloc(center - axis, center + axis, radius, overlaps,
                    Physics.AllLayers, QueryTriggerInteraction.Collide);
                if (count < overlaps.Length)
                    break;

                Array.Resize(ref overlaps, overlaps.Length * 2);
            }

            Vector3 playerPosition = transform.position;
            Transform nearestPoint = null;
            bool foundCurrentCheckpoint = false;
            float nearestDistance = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                Collider hit = overlaps[i];
                if (!hit.isTrigger || !(hit.GetComponentInParent<RefillZone>() is RefillZone zone) || !zone.isActiveAndEnabled)
                    continue;

                IsRefilling = true;
                IsAtCamp |= zone.IsCamp && Depth <= Vitals.SafeDepth;
                if (FreezeVitals)
                    continue;

                Transform point = zone.RespawnPoint;
                Vector3 position = point.position;
                if (GetDepth(position.y) > Vitals.SafeDepth)
                    continue;
                if (position.Equals(CheckpointPosition))
                {
                    foundCurrentCheckpoint = true;
                    continue;
                }

                float distance = (position - playerPosition).sqrMagnitude;
                if (nearestPoint == null || distance < nearestDistance ||
                    (distance == nearestDistance && EntityId.ToULong(point.GetEntityId()) < EntityId.ToULong(nearestPoint.GetEntityId())))
                {
                    nearestPoint = point;
                    nearestDistance = distance;
                }
            }

            if (!foundCurrentCheckpoint && nearestPoint != null)
                CheckpointPosition = nearestPoint.position;
        }
    }
}
