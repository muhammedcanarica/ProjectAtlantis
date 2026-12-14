using System.Collections;
using System.Reflection;
using Atlantis.Player;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Atlantis.Tests.PlayMode
{
    public class SwimPlayModeTests
    {
        private const float DirectionTestSeconds = 0.8f;
        private const float MaxOffAxisDisplacement = 0.05f;
        private const float RestSpeed = 0.01f;
        private const float AngleTolerance = 0.01f;

        private GameObject arena;
        private CharacterController capsule;
        private PlayerSwimController swim;
        private FirstPersonLook look;
        private Transform player;
        private Transform cameraPivot;
        private BoxCollider floor;
        private BoxCollider ceiling;
        private BoxCollider wall;

        [SetUp]
        public void SetUp()
        {
            Assert.That(Time.timeScale, Is.EqualTo(1f), "The swim tests require normal game time.");
            arena = new GameObject("Swim test arena");
            arena.transform.position = new Vector3(1000f, 1000f, 1000f);
            floor = CreateBox("Floor", new Vector3(0f, -12.5f, 0f), new Vector3(80f, 1f, 80f));
            ceiling = CreateBox("Ceiling", new Vector3(0f, 12.5f, 0f), new Vector3(80f, 1f, 80f));
            wall = CreateBox("Wall", new Vector3(0f, 0f, 30.5f), new Vector3(80f, 24f, 1f));

            player = new GameObject("Test swimmer").transform;
            player.SetParent(arena.transform, false);
            capsule = player.gameObject.AddComponent<CharacterController>();
            capsule.height = 1.8f;
            capsule.radius = 0.4f;
            capsule.center = Vector3.zero;
            swim = player.gameObject.AddComponent<PlayerSwimController>();
            look = player.gameObject.AddComponent<FirstPersonLook>();

            cameraPivot = new GameObject("Camera pivot").transform;
            cameraPivot.SetParent(player, false);
            SerializedField<FirstPersonLook>("cameraPivot").SetValue(look, cameraPivot);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.captureDeltaTime = 0f;
            if (arena != null)
                Object.Destroy(arena);
            yield return null;
        }

        [UnityTest]
        public IEnumerator ForwardInputAtZeroYawMovesAlongPositiveZ()
        {
            swim.MoveInput = Vector2.up;
            yield return new WaitForSeconds(DirectionTestSeconds);

            AssertDisplacementAlong(Vector3.forward);
        }

        [UnityTest]
        public IEnumerator RightInputAtZeroYawMovesAlongPositiveX()
        {
            swim.MoveInput = Vector2.right;
            yield return new WaitForSeconds(DirectionTestSeconds);

            AssertDisplacementAlong(Vector3.right);
        }

        [UnityTest]
        public IEnumerator AscendInputMovesAlongPositiveY()
        {
            swim.VerticalInput = 1f;
            yield return new WaitForSeconds(DirectionTestSeconds);

            AssertDisplacementAlong(Vector3.up);
        }

        [UnityTest]
        public IEnumerator DescendInputMovesAlongNegativeY()
        {
            swim.VerticalInput = -1f;
            yield return new WaitForSeconds(DirectionTestSeconds);

            AssertDisplacementAlong(Vector3.down);
        }

        [UnityTest]
        public IEnumerator ForwardInputAtNinetyDegreesYawMovesAlongPositiveX()
        {
            player.rotation = Quaternion.Euler(0f, 90f, 0f);
            swim.MoveInput = Vector2.up;
            yield return new WaitForSeconds(DirectionTestSeconds);

            AssertDisplacementAlong(Vector3.right);
        }

        [UnityTest]
        public IEnumerator NormalSwimReachesConfiguredCruiseSpeed()
        {
            swim.MoveInput = Vector2.up;
            yield return new WaitForSeconds(2f);

            AssertHorizontalSpeed(swim.SwimSpeed);
        }

        [UnityTest]
        public IEnumerator SprintReachesConfiguredSprintSpeed()
        {
            swim.MoveInput = Vector2.up;
            swim.SprintInput = true;
            yield return new WaitForSeconds(2f);

            AssertHorizontalSpeed(swim.SprintSpeed);
        }

        [UnityTest]
        public IEnumerator DiagonalSwimCapsVelocityAndMeasuredDisplacementSpeed()
        {
            swim.MoveInput = Vector2.one;
            swim.VerticalInput = 1f;
            yield return new WaitForSeconds(2f);

            float speedLimit = swim.SwimSpeed * 1.02f;
            Assert.That(swim.Velocity.magnitude, Is.GreaterThan(0f).And.LessThanOrEqualTo(speedLimit));

            Vector3 start = player.position;
            double startTime = Time.timeAsDouble;
            yield return new WaitForSeconds(0.25f);

            Vector3 displacement = player.position - start;
            Assert.That(displacement.x, Is.Positive);
            Assert.That(displacement.y, Is.Positive);
            Assert.That(displacement.z, Is.Positive);
            float measuredSpeed = displacement.magnitude / (float)(Time.timeAsDouble - startTime);
            Assert.That(measuredSpeed, Is.LessThanOrEqualTo(speedLimit));
        }

        [UnityTest]
        public IEnumerator WallStopsCapsuleAndClearsInwardVelocity()
        {
            Time.captureDeltaTime = 1f / 60f;
            wall.transform.localPosition = new Vector3(0f, 0f, 2.5f);
            Physics.SyncTransforms();
            float wallFace = wall.bounds.min.z;
            swim.MoveInput = Vector2.up;
            yield return new WaitForSeconds(3f);

            AssertCapsuleReachedSurface(wallFace - (player.position.z + capsule.radius));
            Vector3 wallNormal = -wall.transform.forward;
            const float maxInwardSpeed = 0.05f;
            double pushUntil = Time.timeAsDouble + 0.5d;
            do
            {
                float inwardSpeed = -Vector3.Dot(swim.Velocity, wallNormal);
                Assert.That(inwardSpeed, Is.LessThanOrEqualTo(maxInwardSpeed),
                    $"Inward speed while pushing against the wall (frame {Time.frameCount}).");
                yield return null;
            }
            while (Time.timeAsDouble < pushUntil);

            AssertCapsuleReachedSurface(wallFace - (player.position.z + capsule.radius));
            swim.MoveInput = Vector2.zero;
            yield return new WaitForSeconds(0.05f);

            Assert.That(Vector3.Dot(swim.Velocity, wallNormal), Is.EqualTo(0f).Within(RestSpeed),
                "Velocity along the wall normal after forward input is released.");
        }

        [UnityTest]
        public IEnumerator AngledCornerBlocksForwardMotionWhileAllowingAscent()
        {
            Vector3 corner = new Vector3(0f, 0f, 2f);
            // These two face normals form an obtuse angle, so the second projection can reopen the first constraint.
            Vector3 leftNormal = CreateCornerWall("Left corner wall", corner, -55f);
            Vector3 rightNormal = CreateCornerWall("Right corner wall", corner, 55f);
            Physics.SyncTransforms();

            swim.MoveInput = Vector2.up;
            swim.VerticalInput = 1f;
            yield return new WaitForSeconds(2f);

            Vector3 contactPosition = player.localPosition;
            AssertCapsuleReachedSurface(Vector3.Dot(contactPosition - corner, leftNormal) - capsule.radius);
            AssertCapsuleReachedSurface(Vector3.Dot(contactPosition - corner, rightNormal) - capsule.radius);

            yield return new WaitForSeconds(0.4f);

            Vector3 endPosition = player.localPosition;
            AssertCapsuleReachedSurface(Vector3.Dot(endPosition - corner, leftNormal) - capsule.radius);
            AssertCapsuleReachedSurface(Vector3.Dot(endPosition - corner, rightNormal) - capsule.radius);
            Assert.That(Mathf.Abs(endPosition.z - contactPosition.z), Is.LessThan(MaxOffAxisDisplacement));
            Assert.That(endPosition.y - contactPosition.y, Is.GreaterThan(0.3f));
            Assert.That(swim.Velocity.y, Is.Positive);
        }

        [UnityTest]
        public IEnumerator FloorStopsDescendingCapsule()
        {
            floor.transform.localPosition = new Vector3(0f, -2.5f, 0f);
            Physics.SyncTransforms();
            float floorFace = floor.bounds.max.y;
            swim.VerticalInput = -1f;
            yield return new WaitForSeconds(1.5f);

            AssertCapsuleReachedSurface(player.position.y - capsule.height * 0.5f - floorFace);
        }

        [UnityTest]
        public IEnumerator CeilingStopsAscendingCapsule()
        {
            ceiling.transform.localPosition = new Vector3(0f, 2.5f, 0f);
            Physics.SyncTransforms();
            float ceilingFace = ceiling.bounds.min.y;
            swim.VerticalInput = 1f;
            yield return new WaitForSeconds(1.5f);

            AssertCapsuleReachedSurface(ceilingFace - (player.position.y + capsule.height * 0.5f));
        }

        [UnityTest]
        public IEnumerator ReleasingInputBrakesToRestAndPositionStaysStill()
        {
            swim.MoveInput = Vector2.up;
            yield return new WaitForSeconds(0.8f);

            float releaseSpeed = swim.Velocity.magnitude;
            Assert.That(releaseSpeed, Is.GreaterThan(0.5f));
            float deceleration = (float)SerializedField<PlayerSwimController>("deceleration").GetValue(swim);
            Assert.That(deceleration, Is.Positive);
            float stopDeadline = releaseSpeed / deceleration + 0.12f;
            Assert.That(stopDeadline, Is.LessThanOrEqualTo(2.5f), "Braking must fit in the test time budget.");

            swim.MoveInput = Vector2.zero;
            yield return new WaitForSeconds(stopDeadline);

            Assert.That(swim.Velocity.magnitude, Is.LessThan(RestSpeed));
            Vector3 stoppedPosition = player.position;
            yield return new WaitForSeconds(0.5f);

            Assert.That(Vector3.Distance(player.position, stoppedPosition), Is.LessThanOrEqualTo(0.001f));
        }

        [UnityTest]
        public IEnumerator DisablingSwimClearsVelocityAndInputsBeforeReenable()
        {
            swim.MoveInput = Vector2.up;
            swim.VerticalInput = 1f;
            swim.SprintInput = true;
            yield return new WaitForSeconds(DirectionTestSeconds);
            Assert.That(swim.Velocity.magnitude, Is.GreaterThan(0.5f));

            swim.enabled = false;

            Assert.That(swim.Velocity, Is.EqualTo(Vector3.zero));
            Assert.That(swim.MoveInput, Is.EqualTo(Vector2.zero));
            Assert.That(swim.VerticalInput, Is.Zero);
            Assert.That(swim.SprintInput, Is.False);

            Vector3 stoppedPosition = player.position;
            swim.enabled = true;
            yield return new WaitForSeconds(0.5f);

            Assert.That(swim.Velocity.magnitude, Is.LessThan(RestSpeed));
            Assert.That(Vector3.Distance(player.position, stoppedPosition), Is.LessThanOrEqualTo(0.001f));
        }

        [UnityTest]
        public IEnumerator LargeLookDeltasClampCameraPivotAtBothPitchLimits()
        {
            const float minPitch = -65f;
            const float maxPitch = 75f;
            SerializedField<FirstPersonLook>("minPitch").SetValue(look, minPitch);
            SerializedField<FirstPersonLook>("maxPitch").SetValue(look, maxPitch);
            look.Sensitivity = 1f;

            look.LookInput = new Vector2(0f, -1000f);
            yield return null;
            AssertPitch(maxPitch);

            look.LookInput = new Vector2(0f, 1000f);
            yield return null;
            AssertPitch(minPitch);
        }

        [UnityTest]
        public IEnumerator HorizontalLookRotatesPlayerYawProportionallyToSensitivity()
        {
            Vector2 lookDelta = new Vector2(20f, 0f);
            float startYaw = player.eulerAngles.y;
            look.Sensitivity = 0.5f;
            look.LookInput = lookDelta;
            yield return null;

            float firstYaw = player.eulerAngles.y;
            float firstRotation = Mathf.DeltaAngle(startYaw, firstYaw);
            Assert.That(firstRotation, Is.EqualTo(10f).Within(AngleTolerance));

            look.Sensitivity = 1f;
            look.LookInput = lookDelta;
            yield return null;

            float secondRotation = Mathf.DeltaAngle(firstYaw, player.eulerAngles.y);
            Assert.That(secondRotation, Is.EqualTo(firstRotation * 2f).Within(AngleTolerance));
        }

        [UnityTest]
        public IEnumerator InputReaderLogsErrorAndDisablesItselfWithoutActions()
        {
            player.gameObject.SetActive(false);
            var reader = player.gameObject.AddComponent<PlayerInputReader>();
            SerializedField<PlayerInputReader>("swim").SetValue(reader, swim);
            SerializedField<PlayerInputReader>("look").SetValue(reader, look);
            LogAssert.Expect(LogType.Error, "PlayerInputReader requires an Input Action Asset with a Gameplay map.");

            player.gameObject.SetActive(true);
            yield return null;

            Assert.That(reader.enabled, Is.False);
        }

        private BoxCollider CreateBox(string name, Vector3 localPosition, Vector3 scale)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(arena.transform, false);
            box.transform.localPosition = localPosition;
            box.transform.localScale = scale;
            return box.GetComponent<BoxCollider>();
        }

        private Vector3 CreateCornerWall(string name, Vector3 corner, float yaw)
        {
            const float thickness = 1f;
            Quaternion rotation = Quaternion.Euler(0f, yaw, 0f);
            Vector3 faceNormal = rotation * Vector3.back;
            BoxCollider box = CreateBox(name, corner - faceNormal * (thickness * 0.5f),
                new Vector3(8f, 24f, thickness));
            box.transform.localRotation = rotation;
            return faceNormal;
        }

        private void AssertDisplacementAlong(Vector3 axis)
        {
            Vector3 displacement = player.localPosition;
            float distanceAlongAxis = Vector3.Dot(displacement, axis);
            Vector3 offAxis = displacement - axis * distanceAlongAxis;

            Assert.That(distanceAlongAxis, Is.GreaterThan(0.5f), $"Displacement: {displacement}");
            Assert.That(offAxis.magnitude, Is.LessThan(MaxOffAxisDisplacement), $"Displacement: {displacement}");
        }

        private void AssertHorizontalSpeed(float expectedSpeed)
        {
            float tolerance = expectedSpeed * 0.1f;
            var velocity = new Vector2(swim.Velocity.x, swim.Velocity.z);
            Assert.That(velocity.magnitude, Is.EqualTo(expectedSpeed).Within(tolerance), "Swim velocity");

            Vector3 actualVelocity = capsule.velocity;
            var actualHorizontalVelocity = new Vector2(actualVelocity.x, actualVelocity.z);
            // Intermittent in long full runs only (ATL-C03): the frame data helps tell a frame hitch from a collision.
            Assert.That(actualHorizontalVelocity.magnitude, Is.EqualTo(expectedSpeed).Within(tolerance),
                $"CharacterController velocity (dt {Time.deltaTime:F4}, unscaled dt {Time.unscaledDeltaTime:F4}, frame {Time.frameCount}, " +
                $"swim {swim.Velocity}, capsule {actualVelocity}, grounded {capsule.isGrounded}, flags {capsule.collisionFlags})");
        }

        private void AssertCapsuleReachedSurface(float surfaceGap)
        {
            Assert.That(surfaceGap, Is.GreaterThanOrEqualTo(-capsule.skinWidth - 0.001f), "Capsule crossed the surface.");
            Assert.That(surfaceGap, Is.LessThanOrEqualTo(capsule.skinWidth + 0.05f), "Capsule never reached the surface.");
        }

        private void AssertPitch(float expected)
        {
            Assert.That(look.Pitch, Is.EqualTo(expected).Within(AngleTolerance));
            float pivotPitch = Mathf.DeltaAngle(0f, cameraPivot.localEulerAngles.x);
            Assert.That(pivotPitch, Is.EqualTo(expected).Within(AngleTolerance));
        }

        private static FieldInfo SerializedField<T>(string name)
        {
            FieldInfo field = typeof(T).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, $"Expected serialized field {typeof(T).Name}.{name}.");
            return field;
        }
    }
}
