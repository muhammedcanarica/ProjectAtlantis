using UnityEngine;

namespace Atlantis.Player
{
    [DefaultExecutionOrder(-50)]
    public sealed class FirstPersonLook : MonoBehaviour
    {
        [SerializeField] private Transform cameraPivot;
        [SerializeField, Min(0f)] private float sensitivity = 0.1f;
        [SerializeField] private float minPitch = -85f;
        [SerializeField] private float maxPitch = 85f;

        public Vector2 LookInput { get; set; }
        public float Sensitivity
        {
            get => sensitivity;
            set => sensitivity = Mathf.Max(0f, value);
        }

        public float Pitch { get; private set; }

        private void Update()
        {
            Vector2 delta = LookInput * Sensitivity;
            LookInput = Vector2.zero;

            transform.Rotate(Vector3.up, delta.x, Space.World);
            Pitch = Mathf.Clamp(Pitch - delta.y, minPitch, maxPitch);
            if (cameraPivot != null)
                cameraPivot.localRotation = Quaternion.Euler(Pitch, 0f, 0f);
        }
    }
}
