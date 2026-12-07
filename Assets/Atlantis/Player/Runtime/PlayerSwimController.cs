using System.Collections.Generic;
using UnityEngine;

namespace Atlantis.Player
{
    [RequireComponent(typeof(CharacterController))]
    public sealed class PlayerSwimController : MonoBehaviour
    {
        private const float MinimumRate = 0.01f;
        private const float InwardTolerance = 0.0001f;
        private const float SameNormalDot = 0.9999f;

        [SerializeField, Min(0f)] private float swimSpeed = 3f;
        [SerializeField, Min(0f)] private float sprintSpeed = 4.5f;
        [SerializeField, Min(MinimumRate)] private float acceleration = 6f;
        [SerializeField, Min(MinimumRate)] private float deceleration = 5f;

        private readonly List<Vector3> hitNormals = new();
        private CharacterController controller;
        private DiverEquipment equipment;

        public Vector2 MoveInput { get; set; }
        public float VerticalInput { get; set; }
        public bool SprintInput { get; set; }
        public bool IsSprinting => SprintInput && (MoveInput != Vector2.zero || VerticalInput != 0f);

        public Vector3 Velocity { get; private set; }
        public float SwimSpeed => swimSpeed;
        public float SprintSpeed => sprintSpeed;
        // Load slowdown from carried salvage; 1 means unencumbered.
        public float SpeedMultiplier { get; set; } = 1f;
        // Fin upgrades; separate from SpeedMultiplier, which carried loads overwrite every frame.
        public float UpgradeSpeedMultiplier { get; set; } = 1f;
#if UNITY_EDITOR || ATLANTIS_DEV
        internal float DeveloperSpeedMultiplier { get; set; } = 1f;
        internal bool DeveloperNoclip { get; private set; }

        internal void SetDeveloperNoclip(bool enabled)
        {
            if (enabled == DeveloperNoclip)
                return;
            DeveloperNoclip = enabled;
            Velocity = Vector3.zero;
            hitNormals.Clear();
        }
#endif

        private void Awake()
        {
            acceleration = Mathf.Max(MinimumRate, acceleration);
            deceleration = Mathf.Max(MinimumRate, deceleration);
            controller = GetComponent<CharacterController>();
            equipment = GetComponent<DiverEquipment>();
            // Process small swim steps so they still generate collision callbacks.
            controller.minMoveDistance = 0f;
        }

        private void OnDisable()
        {
            Velocity = Vector3.zero;
            hitNormals.Clear();
            MoveInput = Vector2.zero;
            VerticalInput = 0f;
            SprintInput = false;
        }

        private void Update()
        {
            float deltaTime = Time.deltaTime;
            if (deltaTime <= 0f)
                return;

            float speed = (SprintInput ? sprintSpeed : swimSpeed) * Mathf.Clamp01(SpeedMultiplier) * Mathf.Clamp(UpgradeSpeedMultiplier, 1f, 2f);
            if (equipment != null && equipment.Towed != null)
                speed = Mathf.Min(speed, DiverEquipment.TowSwimSpeed);
#if UNITY_EDITOR || ATLANTIS_DEV
            speed *= DeveloperSpeedMultiplier;
            if (DeveloperNoclip)
            {
                FirstPersonLook look = GetComponent<FirstPersonLook>();
                Quaternion view = Quaternion.Euler(look != null ? look.Pitch : 0f, transform.eulerAngles.y, 0f);
                Vector3 direction = view * new Vector3(MoveInput.x, 0f, MoveInput.y) + Vector3.up * VerticalInput;
                Velocity = Vector3.ClampMagnitude(direction, 1f) * speed;
                transform.position += Velocity * deltaTime;
                return;
            }
#endif
            Vector3 desired = SwimMath.DesiredVelocity(MoveInput, VerticalInput, transform.eulerAngles.y, speed);
            // Use the previous move's contacts before spending any acceleration on blocked directions.
            desired = RemoveInwardVelocity(desired);
            Velocity = SwimMath.StepVelocity(Velocity, desired, acceleration, deceleration, deltaTime);

            hitNormals.Clear();
            controller.Move(Velocity * deltaTime);
            Velocity = RemoveInwardVelocity(Velocity);
        }

        private void OnControllerColliderHit(ControllerColliderHit hit)
        {
            foreach (Vector3 normal in hitNormals)
            {
                if (Vector3.Dot(normal, hit.normal) >= SameNormalDot)
                    return;
            }

            hitNormals.Add(hit.normal);
        }

        private Vector3 RemoveInwardVelocity(Vector3 velocity)
        {
            Vector3 adjustedVelocity = velocity;
            Vector3 lastProjectedNormal = Vector3.zero;
            foreach (Vector3 normal in hitNormals)
            {
                float normalSpeed = Vector3.Dot(adjustedVelocity, normal);
                if (normalSpeed < 0f)
                {
                    adjustedVelocity -= normal * normalSpeed;
                    lastProjectedNormal = normal;
                }
            }

            // At an angled corner, a later projection can point into an earlier surface.
            foreach (Vector3 normal in hitNormals)
            {
                if (Vector3.Dot(adjustedVelocity, normal) < -InwardTolerance)
                {
                    Vector3 edge = Vector3.Cross(normal, lastProjectedNormal);
                    if (edge.sqrMagnitude <= InwardTolerance * InwardTolerance)
                        return Vector3.ProjectOnPlane(adjustedVelocity, normal);

                    return ProjectAlongCorner(velocity, edge.normalized);
                }
            }

            return adjustedVelocity;
        }

        private Vector3 ProjectAlongCorner(Vector3 velocity, Vector3 edgeDirection)
        {
            Vector3 edgeVelocity = Vector3.Project(velocity, edgeDirection);
            foreach (Vector3 normal in hitNormals)
            {
                if (Vector3.Dot(edgeVelocity, normal) < -InwardTolerance)
                    return Vector3.zero;
            }

            return edgeVelocity;
        }
    }
}
