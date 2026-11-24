using Atlantis.Player;
using NUnit.Framework;
using UnityEngine;

namespace Atlantis.Tests.EditMode
{
    public class SwimMathTests
    {
        private const float Speed = 3f;
        private const float Tolerance = 0.0001f;

        [TestCase(0f, 0f, 1f)]
        [TestCase(90f, 1f, 0f)]
        public void ForwardInputFollowsYawAtFullSpeed(float yaw, float expectedX, float expectedZ)
        {
            Vector3 velocity = SwimMath.DesiredVelocity(Vector2.up, 0f, yaw, Speed);

            AssertVelocity(velocity, new Vector3(expectedX, 0f, expectedZ) * Speed);
            Assert.That(velocity.magnitude, Is.EqualTo(Speed).Within(Tolerance));
        }

        [Test]
        public void RightInputAtZeroYawMovesAlongPositiveX()
        {
            Vector3 velocity = SwimMath.DesiredVelocity(Vector2.right, 0f, 0f, Speed);

            AssertVelocity(velocity, Vector3.right * Speed);
        }

        [TestCase(1f, 0f)]
        [TestCase(-1f, 0f)]
        [TestCase(1f, 90f)]
        [TestCase(-1f, 90f)]
        public void VerticalInputFollowsWorldYRegardlessOfYaw(float vertical, float yaw)
        {
            Vector3 velocity = SwimMath.DesiredVelocity(Vector2.zero, vertical, yaw, Speed);

            AssertVelocity(velocity, Vector3.up * (vertical * Speed));
        }

        [Test]
        public void CombinedInputIsCappedAtSwimSpeed()
        {
            Vector3 velocity = SwimMath.DesiredVelocity(Vector2.one, 1f, 0f, Speed);

            Assert.That(velocity.magnitude, Is.LessThanOrEqualTo(Speed + Tolerance));
            AssertVelocity(velocity, Vector3.one * (Speed / Mathf.Sqrt(3f)));
        }

        [Test]
        public void HalfAnalogInputProducesHalfSpeed()
        {
            Vector3 velocity = SwimMath.DesiredVelocity(new Vector2(0.5f, 0f), 0f, 0f, Speed);

            AssertVelocity(velocity, Vector3.right * (Speed * 0.5f));
        }

        [Test]
        public void ZeroInputProducesZeroVelocity()
        {
            Assert.That(SwimMath.DesiredVelocity(Vector2.zero, 0f, 90f, Speed), Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void StepVelocityAcceleratesEachStepAndStopsAtTarget()
        {
            Vector3 target = Vector3.forward * 2.5f;
            Vector3 velocity = Vector3.zero;

            foreach (float expectedSpeed in new[] { 1f, 2f, 2.5f, 2.5f })
            {
                velocity = SwimMath.StepVelocity(velocity, target, 4f, 2f, 0.25f);

                AssertVelocity(velocity, Vector3.forward * expectedSpeed);
            }
        }

        [Test]
        public void StepVelocityBrakesEachStepAndStopsExactlyAtZero()
        {
            Vector3 velocity = Vector3.forward * 2.5f;

            foreach (float expectedSpeed in new[] { 1.5f, 0.5f, 0f, 0f })
            {
                velocity = SwimMath.StepVelocity(velocity, Vector3.zero, 6f, 4f, 0.25f);

                AssertVelocity(velocity, Vector3.forward * expectedSpeed);
                if (expectedSpeed == 0f)
                    Assert.That(velocity, Is.EqualTo(Vector3.zero));
            }
        }

        [Test]
        public void StepVelocityDoesNotChangeAtZeroDeltaTime()
        {
            Vector3 current = new Vector3(1f, -2f, 0.5f);

            Assert.That(SwimMath.StepVelocity(current, Vector3.forward * 5f, 4f, 2f, 0f), Is.EqualTo(current));
            Assert.That(SwimMath.StepVelocity(current, Vector3.zero, 4f, 2f, 0f), Is.EqualTo(current));
        }

        private static void AssertVelocity(Vector3 actual, Vector3 expected)
        {
            Assert.That(Vector3.Distance(actual, expected), Is.LessThanOrEqualTo(Tolerance),
                $"Expected velocity {expected}, got {actual}.");
        }
    }
}
