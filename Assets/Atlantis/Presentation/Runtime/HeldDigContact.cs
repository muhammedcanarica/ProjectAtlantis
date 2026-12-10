using UnityEngine;

namespace Atlantis.Presentation
{
    // Snapshot of the sand before an accepted tick deforms it, also used to aim the wind-up.
    internal readonly struct HeldDigContact
    {
        public readonly Vector3 DigPoint;
        public readonly Vector3 Normal;
        public readonly bool Suction;
        private readonly float reach;

        public HeldDigContact(Vector3 point, Vector3 normal, bool suction, float reach)
        {
            DigPoint = point;
            Normal = normal;
            Suction = suction;
            this.reach = reach;
        }

        public Vector3 Surface => DigPoint + Normal * (Suction ? 0.022f : 0.016f);

        public Vector3 WorkPoint(Camera camera, float span)
        {
            // Keep the working tip just off the sight ray so the reticle and centre of the disturbed sand stay readable.
            Transform view = camera.transform;
            float side = Mathf.Clamp(span * 0.23f, 0.058f, 0.086f);
            Vector3 tangentRight = Vector3.ProjectOnPlane(view.right, Normal) * side;
            Vector3 tangentDown = Vector3.ProjectOnPlane(-view.up, Normal) * (side * 0.60f);
            Vector3 lifted = DigPoint + Normal * (Suction ? 0.091f : 0.064f);
            float maxReach = reach;
            Vector3 target = ClampReach(lifted + tangentRight + tangentDown);
            if (Occluded(target))
            {
                Vector3 left = ClampReach(lifted - tangentRight + tangentDown);
                target = Occluded(left)
                    ? ClampReach(DigPoint + (view.position - DigPoint).normalized * 0.11f + view.right * 0.025f)
                    : left;
            }
            return target;

            Vector3 ClampReach(Vector3 value) => view.position + Vector3.ClampMagnitude(value - view.position, maxReach);

            bool Occluded(Vector3 value)
            {
                Vector3 fromEye = value - view.position;
                return Physics.Raycast(view.position, fromEye, Mathf.Max(0f, fromEye.magnitude - 0.015f),
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            }
        }
    }
}
