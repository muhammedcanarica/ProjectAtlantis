using UnityEngine;

namespace Atlantis.Player
{
    public static class SwimMath
    {
        public static Vector3 DesiredVelocity(Vector2 move, float vertical, float yawDegrees, float speed)
        {
            Vector3 input = Vector3.ClampMagnitude(new Vector3(move.x, vertical, move.y), 1f);
            Quaternion yaw = Quaternion.Euler(0f, yawDegrees, 0f);
            return yaw * input * speed;
        }

        public static Vector3 StepVelocity(
            Vector3 current, Vector3 desired, float acceleration, float deceleration, float deltaTime)
        {
            float desiredSpeedSquared = desired.sqrMagnitude;
            float rate = desiredSpeedSquared == 0f || desiredSpeedSquared < current.sqrMagnitude
                ? deceleration
                : acceleration;
            return Vector3.MoveTowards(current, desired, rate * deltaTime);
        }
    }
}
