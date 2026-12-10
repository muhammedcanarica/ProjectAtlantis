using UnityEngine;

namespace Atlantis.Player
{
    [DefaultExecutionOrder(-50)]
    public sealed class FirstPersonLook : MonoBehaviour
    {
        public const string CharacterHeadLayer = "AtlanteanHead";
        [SerializeField] private Transform cameraPivot;
        [SerializeField, Min(0f)] private float sensitivity = 0.1f;
        [SerializeField, Min(0f)] private float gamepadDegreesPerSecond = 180f;
        [SerializeField] private float minPitch = -85f;
        [SerializeField] private float maxPitch = 85f;

        public Vector2 LookInput { get; set; }
        public Vector2 AnalogInput { get; set; }
        public float Sensitivity
        {
            get => sensitivity;
            set => sensitivity = Mathf.Max(0f, value);
        }

        public float Pitch { get; private set; }
        public bool AppliedLook { get; private set; }
        internal bool ReceivedLookInput { get; private set; }
        private bool mounted;

        public void SetView(float yaw, float pitch) =>
            ApplyView(yaw, Mathf.Clamp(pitch, mounted ? -10f : minPitch, mounted ? 60f : maxPitch));

        internal void SetMountedView(bool value, float pitch)
        {
            mounted = value;
            SetView(transform.eulerAngles.y, pitch);
        }

        public void SetViewForEquipmentProbe(float yaw, float pitch) => ApplyView(yaw, pitch);

        private void ApplyView(float yaw, float pitch)
        {
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            Pitch = pitch;
            if (cameraPivot != null)
                cameraPivot.localRotation = Quaternion.Euler(Pitch, 0f, 0f);
        }

        private void Update()
        {
            ReceivedLookInput = LookInput.sqrMagnitude > 0f || AnalogInput.sqrMagnitude > 0f;
            Vector2 delta = LookInput * Sensitivity + AnalogInput * (gamepadDegreesPerSecond * Time.deltaTime);
            LookInput = Vector2.zero;
            AnalogInput = Vector2.zero;

            Quaternion previousRotation = transform.rotation;
            float previousPitch = Pitch;
            transform.Rotate(Vector3.up, delta.x, Space.World);
            Pitch = Mathf.Clamp(Pitch - delta.y, mounted ? -10f : minPitch, mounted ? 60f : maxPitch);
            if (cameraPivot != null)
                cameraPivot.localRotation = Quaternion.Euler(Pitch, 0f, 0f);
            AppliedLook = (delta.x != 0f && !transform.rotation.Equals(previousRotation)) ||
                (cameraPivot != null && Pitch != previousPitch);
        }
    }
}
