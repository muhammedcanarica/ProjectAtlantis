using UnityEngine;
using UnityEngine.Rendering;

namespace Atlantis.Presentation
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class FishSchool : MonoBehaviour
    {
        private const float VisibleDistance = 45f;
        private const float GoldenAngle = 2.399963f;

        [SerializeField, Range(18, 30)] private int count = 22;
        [SerializeField, Range(2.5f, 4f)] private float radius = 2.7f;
        [SerializeField, Min(0.05f)] private float turnRate = 0.5f;
        [SerializeField] private int seed = 2026;

        private (float phase, float rate, float ring, float height, float size)[] fish;
        private Vector3[] positions;
        private Matrix4x4[] matrices;
        private Mesh mesh;
        private Material material;
        private Camera view;
        private float age;
        private int submittedFrame = -1;

        public void Configure(int fishCount, float orbitRadius, float angularSpeed, int schoolSeed)
        {
            count = fishCount;
            radius = orbitRadius;
            turnRate = angularSpeed;
            seed = schoolSeed;
        }

        private void Awake()
        {
            mesh = GetComponent<MeshFilter>().sharedMesh;
            MeshRenderer preview = GetComponent<MeshRenderer>();
            material = preview.sharedMaterial;
            // The prefab shows one fish in Edit Mode and supplies shared instancing assets.
            preview.enabled = false;
            if (!SystemInfo.supportsInstancing || mesh == null || material == null || !material.enableInstancing)
            {
                enabled = false;
                return;
            }

            int size = Mathf.Clamp(count, 18, 30);
            fish = new (float, float, float, float, float)[size];
            positions = new Vector3[size];
            matrices = new Matrix4x4[size];
            var random = new System.Random(seed);
            float startAngle = (float)random.NextDouble() * Mathf.PI * 2f;
            for (int i = 0; i < size; i++)
            {
                fish[i] = (
                    startAngle + i * GoldenAngle + (float)random.NextDouble() * 0.3f,
                    turnRate * (0.86f + (float)random.NextDouble() * 0.28f),
                    0.43f + (float)random.NextDouble() * 0.41f,
                    ((float)random.NextDouble() - 0.5f) * 0.30f,
                    0.90f + (float)random.NextDouble() * 0.15f);
            }
        }

        private void OnEnable() => RenderPipelineManager.beginCameraRendering += BeforeCameraRender;

        private void OnDisable() => RenderPipelineManager.beginCameraRendering -= BeforeCameraRender;

        private void LateUpdate()
        {
            if (view == null || !view.isActiveAndEnabled)
                view = Camera.main;
            if (view != null)
                DrawIfNear(view);
        }

        private void BeforeCameraRender(ScriptableRenderContext context, Camera camera)
        {
            // Review captures can reposition the player and render to a texture between updates.
            if (camera.targetTexture != null && camera.CompareTag("MainCamera"))
                DrawIfNear(camera);
        }

        private void DrawIfNear(Camera camera)
        {
            if (submittedFrame == Time.frameCount)
                return;
            Vector3 origin = transform.position;
            if ((camera.transform.position - origin).sqrMagnitude > VisibleDistance * VisibleDistance)
                return;

            submittedFrame = Time.frameCount;
            age += Time.deltaTime;
            Vector3 center = origin + Drift(age);
            for (int i = 0; i < fish.Length; i++)
                positions[i] = Sample(i, age);

            const float lookAhead = 0.08f;
            Vector3 headingDrift = Drift(age + lookAhead) - (center - origin);
            float scale = transform.localScale.x;
            float separation = mesh.bounds.size.z * scale * 0.9f;
            for (int i = 0; i < fish.Length; i++)
            {
                Vector3 heading = Sample(i, age + lookAhead) - positions[i] + headingDrift;
                Quaternion rotation = Quaternion.LookRotation(heading.sqrMagnitude > 1e-6f ? heading : Vector3.forward);
                float wag = Mathf.Sin(age * fish[i].rate * 9f + fish[i].phase) * 7f;
                rotation *= Quaternion.Euler(0f, wag, wag * 0.45f);
                matrices[i] = Matrix4x4.TRS(center + positions[i] + Separation(i, separation), rotation,
                    Vector3.one * (fish[i].size * scale));
            }

            var parameters = new RenderParams(material)
            {
                camera = camera,
                layer = gameObject.layer,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false
            };
            Graphics.RenderMeshInstanced(in parameters, mesh, 0, matrices);
        }

        private Vector3 Drift(float time)
        {
            float offset = seed * 0.071f;
            float noiseX = Mathf.Clamp01(Mathf.PerlinNoise(time * 0.24f, offset)) - 0.5f;
            float noiseZ = Mathf.Clamp01(Mathf.PerlinNoise(offset + 19f, time * 0.19f)) - 0.5f;
            return new Vector3(noiseX, 0f, noiseZ) * (radius * 0.20f);
        }

        private Vector3 Sample(int index, float time)
        {
            var member = fish[index];
            float angle = member.phase + time * member.rate + 0.14f * Mathf.Sin(time * 0.9f + member.phase);
            float ring = radius * (member.ring + 0.08f * Mathf.Sin(time * 0.7f + member.phase * 2f));
            float height = member.height + 0.14f * Mathf.Sin(angle * 1.7f);
            return new Vector3(Mathf.Cos(angle) * ring, height, Mathf.Sin(angle) * ring * 0.72f);
        }

        private Vector3 Separation(int index, float distance)
        {
            Vector3 offset = Vector3.zero;
            for (int other = 0; other < positions.Length; other++)
            {
                Vector3 delta = positions[index] - positions[other];
                float square = delta.sqrMagnitude;
                if (square < 1e-6f || square >= distance * distance)
                    continue;

                float length = Mathf.Sqrt(square);
                float push = 1f - length / distance;
                offset += delta / length * (push * push * distance * 0.65f);
            }
            offset.y = 0f;
            return Vector3.ClampMagnitude(offset, distance * 0.75f);
        }
    }
}
