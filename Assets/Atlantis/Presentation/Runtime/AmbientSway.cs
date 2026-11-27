using UnityEngine;

namespace Atlantis.Presentation
{
    public sealed class AmbientSway : MonoBehaviour
    {
        private const float SwayDistance = 35f;

        [SerializeField] private Transform[] stems;

        private Quaternion[] restRotations;
        private float[] phases;
        private Camera view;

        public void Configure(Transform[] kelp) => stems = kelp;

        private void Awake()
        {
            if (stems == null || stems.Length == 0)
            {
                enabled = false;
                return;
            }

            restRotations = new Quaternion[stems.Length];
            phases = new float[stems.Length];
            for (int i = 0; i < stems.Length; i++)
            {
                if (stems[i] == null)
                    continue;
                restRotations[i] = stems[i].localRotation;
                Vector3 position = stems[i].position;
                phases[i] = position.x * 0.31f + position.z * 0.23f;
            }
        }

        private void LateUpdate()
        {
            if (view == null || !view.isActiveAndEnabled)
                view = Camera.main;
            if (view == null)
                return;

            Vector3 observer = view.transform.position;
            for (int i = 0; i < stems.Length; i++)
            {
                Transform stem = stems[i];
                if (stem == null || (stem.position - observer).sqrMagnitude > SwayDistance * SwayDistance)
                    continue;

                float phase = Time.time * 0.87f + phases[i];
                stem.localRotation = restRotations[i] *
                    Quaternion.Euler(Mathf.Sin(phase) * 2f, 0f, Mathf.Sin(phase * 0.79f + 0.6f) * 3f);
            }
        }
    }
}
