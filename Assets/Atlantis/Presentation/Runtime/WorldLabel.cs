using UnityEngine;

namespace Atlantis.Presentation
{
    // Station name plate: turns to face the camera (never mirrored) and only shows up close, because text is not
    // affected by the underwater fog and would otherwise float visibly through it.
    [RequireComponent(typeof(TextMesh))]
    public sealed class WorldLabel : MonoBehaviour
    {
        [SerializeField, Min(1f)] private float visibleDistance = 16f;

        private Renderer text;
        private Transform view;

        private void Awake() => text = GetComponent<Renderer>();

        private void LateUpdate()
        {
            if (view == null)
            {
                Camera camera = Camera.main;
                if (camera == null)
                    return;
                view = camera.transform;
            }
            Vector3 toLabel = transform.position - view.position;
            bool near = toLabel.sqrMagnitude < visibleDistance * visibleDistance;
            if (text.enabled != near)
                text.enabled = near;
            if (near)
            {
                toLabel.y = 0f;
                if (toLabel.sqrMagnitude > 0.0001f)
                    transform.rotation = Quaternion.LookRotation(toLabel);
            }
        }
    }
}
