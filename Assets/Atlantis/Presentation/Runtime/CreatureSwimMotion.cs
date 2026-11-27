using UnityEngine;

namespace Atlantis.Presentation
{
    // Runs after the creature has moved and only changes the model and its fin pivots.
    public sealed class CreatureSwimMotion : MonoBehaviour
    {
        [SerializeField] private Transform tail;
        [SerializeField] private Transform leftWing;
        [SerializeField] private Transform rightWing;

        private CharacterController controller;
        private float effort;
        private float phase;

        public void ConfigureShark(Transform tailPivot) => tail = tailPivot;

        public void ConfigureManta(Transform leftPivot, Transform rightPivot)
        {
            leftWing = leftPivot;
            rightWing = rightPivot;
        }

        private void Awake() => controller = GetComponentInParent<CharacterController>();

        private void LateUpdate()
        {
            float speed = controller == null ? 0f : controller.velocity.magnitude;
            float target = Mathf.Clamp01(speed / 5f);
            effort = Mathf.MoveTowards(effort, target, Time.deltaTime * 2.5f);
            if (tail != null)
            {
                phase += Time.deltaTime * Mathf.Lerp(2.6f, 7.6f, effort);
                float beat = Mathf.Sin(phase);
                transform.localRotation = Quaternion.Euler(0f, -beat * Mathf.Lerp(1f, 3.2f, effort), 0f);
                tail.localRotation = Quaternion.Euler(0f, beat * Mathf.Lerp(8f, 25f, effort), 0f);
            }
            else if (leftWing != null && rightWing != null)
            {
                phase += Time.deltaTime * Mathf.Lerp(1.5f, 4.4f, effort);
                float beat = Mathf.Sin(phase);
                float flap = beat * Mathf.Lerp(8f, 26f, effort);
                leftWing.localRotation = Quaternion.Euler(0f, 0f, -flap);
                rightWing.localRotation = Quaternion.Euler(0f, 0f, flap);
                transform.localRotation = Quaternion.Euler(beat * Mathf.Lerp(1f, 3f, effort), 0f, 0f);
            }
        }
    }
}
