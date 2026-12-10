#if ATLANTIS_ART05_REVIEW
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Atlantis.Core;
using Atlantis.Persistence;
using Atlantis.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Atlantis.Presentation
{
    internal sealed class NerisiSwimReview : MonoBehaviour
    {
        private const string Argument = "-atlantisArt05Swim";
        private const int Fps = 24;
        private static readonly WaitForEndOfFrame Rendered = new();
        private static readonly Vector3 OpenWater = new(-17f, -5f, -32f);

        private AtlanteanPlayerVisual visual;
        private FirstPersonLook look;
        private Camera eye;
        private Keyboard keyboard;
        private Gamepad gamepad;
        private Vector3? digFocus;
        private PlayerSwimController swim;
        private PlayerVitals vitals;
        private ExcavationTool tool;
        private string output;
        private bool capture, failed;
        private StreamWriter samples;
        private int blocked, nearCuts, insideCount, checkedFrames;
        private int frame;
        private readonly Dictionary<SkinnedMeshRenderer, MeshSample> cache = new();
        private float castLimit;
        private bool dug, sucked;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            string[] args = Environment.GetCommandLineArgs();
            int flag = Array.IndexOf(args, Argument);
            if (flag < 0)
                return;

            string live = Path.Combine(Application.persistentDataPath, "saves");
            if (flag + 2 >= args.Length || !Path.IsPathFullyQualified(args[flag + 1]) ||
                Array.IndexOf(args, "-atlantisSaveRoot") < 0 || SaveManager.ResolveSaveRoot(args, live) == null ||
                !CharacterSelectionEvidence.CheckPrivateDesktop(out _) ||
                SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Direct3D11 ||
                SystemInfo.graphicsDeviceVendorID is 0 or 0x1414)
            {
                Debug.LogError("[SwimReview] Requires a Codex private desktop, D3D11 hardware, output, mode and an isolated save root.");
                Application.Quit(7);
                return;
            }

            var host = new GameObject("ART05 Swimming Review").AddComponent<NerisiSwimReview>();
            DontDestroyOnLoad(host.gameObject);
            host.output = args[flag + 1];
            host.capture = args[flag + 2] == "capture";
            host.StartCoroutine(host.Run());
        }

        private IEnumerator Run()
        {
            Debug.Log($"[SwimReview] UOI_IO=false, {SystemInfo.graphicsDeviceName}, {SystemInfo.graphicsDeviceType}");
            Application.runInBackground = true;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            QualitySettings.vSyncCount = 0;
            keyboard = InputSystem.AddDevice<Keyboard>("Swim Review Keyboard");
            gamepad = InputSystem.AddDevice<Gamepad>("Swim Review Gamepad");
            Directory.CreateDirectory(output);
            if (capture)
                Directory.CreateDirectory(Path.Combine(output, "Frames"));

            float timeout = Time.realtimeSinceStartup + 35f;
            while (SceneManager.GetActiveScene().name != "Prototype_CoralGardens" ||
                   FindAnyObjectByType<SaveManager>()?.LoadResult == null)
            {
                if (Time.realtimeSinceStartup > timeout)
                {
                    Debug.LogError("[SwimReview] Coral Gardens did not finish loading.");
                    Application.Quit(7);
                    yield break;
                }
                yield return null;
            }

            visual = FindAnyObjectByType<AtlanteanPlayerVisual>();
            look = visual.GetComponent<FirstPersonLook>();
            swim = visual.GetComponent<PlayerSwimController>();
            vitals = visual.GetComponent<PlayerVitals>();
            tool = visual.GetComponent<ExcavationTool>();
            eye = visual.EyeCamera;
            vitals.FreezeVitals = true;
            tool.Dug += OnDug;
            Time.captureFramerate = Fps;
            samples = new StreamWriter(Path.Combine(output, "Samples.csv"));
            samples.WriteLine("frame,scenario,character,view,pitch,yaw,speed,vertical,depth,near,clip,blend,rootMotion,bodyY,chestPitch,headMeshes,nearMeshes,insideMeshes,aimHit,aimDistance,coverage,feet,hold,gripError,working");
            Check(visual.Character?.Nerisi != null, "player uses the selected Generic Nerisi");
            Check(!visual.Character.Rig.applyRootMotion && !eye.transform.IsChildOf(visual.Character.transform),
                "camera belongs to the player and the rig has root motion disabled");

            var equipment = visual.GetComponent<DiverEquipment>();
            tool.enabled = false; // The clip sweep starts with empty hands.
            equipment.Select(DiverTool.Excavation);
            PositionEye(OpenWater, 25f, 0f);
            yield return Shot("normal", 54, 25, 25, 0, 12, Key.W);
            yield return Shot("fast", 46, 25, 25, 12, -18, Key.W, Key.LeftShift);
            yield return Shot("ascend", 40, 25, 25, -18, -74, Key.Space);
            yield return Shot("descend", 44, 25, 25, -74, 70, Key.LeftCtrl);
            yield return Shot("backward", 38, 25, 25, 70, 22, Key.S);
            yield return Shot("strafe", 35, 25, 25, 22, 40, Key.A);
            yield return Shot("turn", 46, 25, 164, 40, 7, Key.W, Key.D);
            yield return Shot("vertical_down", 51, 164, 164, 7, 85, Key.W);
            yield return Shot("vertical_down_idle", 37, 164, 164, 85, 85);
            Keys();
            tool.enabled = true;
            tool.SelectForEquipmentProbe(ExcavationToolKind.Shovel);
            PositionEye(OpenWater, 25, 0);
            yield return Shot("crab_swim", 53, 25, 55, 0, 85, Key.W);
            BuyGrowth(ExcavationToolKind.Vacuum, 1);
            tool.SelectForEquipmentProbe(ExcavationToolKind.Vacuum, previewLockedVacuum: true);
            PositionEye(OpenWater, 25, 0);
            yield return Shot("snail_swim", 53, 25, 0, 0, 85, Key.D, Key.LeftShift);

            Keys();
            SetDigPosition(ExcavationToolKind.Shovel);
            yield return Shot("crab_ready", 16, 0, 0, 62, 62);
            tool.SetEquipmentProbeUse(true);
            PadMove(0.32f);
            yield return Shot("crab_dig", 44, 0, 0, 62, 73);
            PadMove(0);
            tool.SetEquipmentProbeUse(false);
            Check(dug, "moving shovel actually reaches the bite event");
            Keys();
            SetDigPosition(ExcavationToolKind.Vacuum);
            yield return Shot("snail_ready", 14, 0, 0, 64, 64);
            tool.SetEquipmentProbeUse(true);
            PadMove(0.32f);
            yield return Shot("snail_dig", 50, 0, 0, 64, 75);
            PadMove(0);
            tool.SetEquipmentProbeUse(false);
            digFocus = null;
            Check(sucked, "moving snail actually reaches active suction");

            equipment.Select(DiverTool.Excavation);
            tool.enabled = false;
            PositionEye(new Vector3(OpenWater.x, -1.3f, OpenWater.z), 30, -12);
            yield return Shot("surface_exit", 42, 30, 30, -12, 4, Key.Space);
            Check(vitals.Depth <= 0f, "eyes crossed above water");
            yield return Shot("surface_enter", 59, 30, 30, 4, 57, Key.LeftCtrl);
            Check(vitals.Depth > vitals.Vitals.Settings.surfaceRefillDepth, "eyes crossed back below water");

            if (!capture)
                yield return SweepPitches();

            Keys();
            tool.enabled = true;
            SetDigPosition(ExcavationToolKind.Shovel);
            digFocus = null;
            var growth = BuyGrowth(ExcavationToolKind.Shovel, CreatureGrowthDefinition.RideLevel);
            var companions = tool.Companions;
            bool deployed = companions.TryDeploy(growth, out string message);
            Check(deployed, "deploy rideable crab: " + message);
            if (deployed)
            {
                companions.TryOrder(growth, CompanionOrder.Wait, out _);
                var actor = companions.Get(growth.kind);
                Vector3 entry = actor.transform.position + new Vector3(0f, 1.1f, -2.6f);
                PositionEye(entry + Vector3.up * 0.5f, 0, 18);
                if (actor.TryMount(out message))
                {
                    yield return Shot("third_person_ride", 50, 0, 20, 22, 34);
                    Check(visual.IsMounted && (eye.cullingMask & LayerMask.GetMask(AtlanteanPlayerVisual.HeadLayer)) != 0,
                        "mount switches to third person and includes the full head");
                    Check(actor.TryDismount(force: true), "dismount returns control");
                    yield return Shot("first_person_return", 44, 20, 45, 0, 54, Key.W);
                    Check(!visual.IsMounted && (eye.cullingMask & LayerMask.GetMask(AtlanteanPlayerVisual.HeadLayer)) == 0,
                        "dismount restores the first person culling mask");
                }
                else
                    Check(false, "mount did not start: " + message);
            }

            yield return SpectatorSwim();

            samples.Dispose();
            samples = null;
            Debug.Log($"[SwimReview] {visual.Selected}: {frame} frames, sampled={checkedFrames}, " +
                $"aimBlocked={blocked}, nearGeometry={nearCuts}, cameraInside={insideCount}, capture={capture}, controlsPassed={!failed}");
            Application.Quit(failed ? 7 : 0);
        }

        private IEnumerator Shot(string name, int frames, float startYaw, float endYaw,
            float startPitch, float endPitch, params Key[] keys)
        {
            Keys(keys);
            for (int n = 0; n < frames; n++)
            {
                float fraction = Mathf.SmoothStep(0, 1, (float)n / (frames - 1));
                if (digFocus.HasValue)
                {
                    Vector3 angle = Quaternion.LookRotation(digFocus.Value - eye.transform.position).eulerAngles;
                    look.SetView(angle.y, Mathf.DeltaAngle(0, angle.x));
                }
                else
                    look.SetView(Mathf.Lerp(startYaw, endYaw, fraction), Mathf.Lerp(startPitch, endPitch, fraction));
                if (visual.ReviewCamera != null)
                {
                    Vector3 direction = visual.transform.forward;
                    Vector3 target = visual.transform.position + Vector3.up * 1.2f;
                    var cam = visual.ReviewCamera.transform;
                    cam.position = target + direction * 2.75f + visual.transform.right * 2.45f + Vector3.up * 1.38f;
                    cam.LookAt(target);
                }
                yield return Rendered;
                if (!capture || n % 3 == 0)
                    Observe(name);
                if (capture)
                {
                    Texture2D shot = ScreenCapture.CaptureScreenshotAsTexture();
                    File.WriteAllBytes(Path.Combine(output, "Frames", $"{frame:D05}.jpg"), shot.EncodeToJPG(86));
                    Destroy(shot);
                }

                frame++;
                yield return null;
            }
            Debug.Log($"[SwimReview] {name} frames={frames} speed={swim.Velocity.magnitude:F2} depth={vitals.Depth:F2}");
        }

        private IEnumerator SpectatorSwim()
        {
            Keys();
            tool.enabled = false;
            PositionEye(OpenWater, 52, 0);
            var review = new GameObject("Review camera").AddComponent<Camera>();
            review.CopyFrom(eye);
            review.tag = "Untagged";
            review.cullingMask |= LayerMask.GetMask(AtlanteanPlayerVisual.HeadLayer);
            review.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            visual.ReviewCamera = review;
            eye.enabled = false;
            try
            {
                yield return Shot("third_person_swim", 53, 52, 55, 0, 0, Key.W);
                Check(visual.Character.Nerisi.CurrentClip == NerisiClip.Swim &&
                    !visual.Character.Nerisi.IsLocalSwimPose, "third-person Swim uses the original full-body animation");
                yield return Shot("third_person_fast", 47, 55, 44, 0, 0, Key.W, Key.LeftShift);
                Check(visual.Character.Nerisi.CurrentClip == NerisiClip.FastSwim &&
                    !visual.Character.Nerisi.IsLocalSwimPose, "third-person FastSwim keeps the original root bank and rise");
            }
            finally
            {
                visual.ReviewCamera = null;
                if (visual != null)
                    eye.enabled = true;
                Destroy(review.gameObject);
            }
        }

        private IEnumerator SweepPitches()
        {
            tool.enabled = true;
            foreach (var kind in new[] { ExcavationToolKind.Shovel, ExcavationToolKind.Vacuum })
            {
                var growth = BuyGrowth(kind, CreatureGrowthDefinition.LastHandLevel);
                tool.SelectForEquipmentProbe(growth.kind, previewLockedVacuum: true);
                PositionEye(OpenWater + Vector3.back * 6f, 20, -85);
                string label = kind.ToString().ToLowerInvariant();
                yield return Shot(label + "_up_down", 97, 20, 42, -85, 85, Key.W);
                yield return Shot(label + "_down_up_fast", 97, 42, 20, 85, -85, Key.S, Key.LeftShift);
                yield return Shot(label + "_idle_down_up", 73, 20, 20, -85, 85);
            }

            tool.enabled = false;
            PositionEye(OpenWater, 50, 85);
            yield return Shot("unarmed_down_up", 116, 50, 72, 85, -85, Key.D, Key.LeftShift);
            yield return Shot("unarmed_up_down", 116, 72, 50, -85, 85, Key.A);
        }

        private void Observe(string scenario)
        {
            var character = visual.Character;
            var motion = character.Nerisi;
            var camera = eye.transform;
            var up = visual.transform.up;
            float pitch = look.Pitch;
            float yaw = look.transform.eulerAngles.y;
            float chestPitch = Vector3.Angle(character.ChestAnchor.rotation * Vector3.up, up);
            var head = new List<string>(4);
            var inside = new List<string>(2);
            var near = new List<string>(2);
            string aimHit = "";
            float aimDistance = float.PositiveInfinity, gripError = -1;
            int covered = 0, feet = 0;
            string hold = "";
            castLimit = Physics.Raycast(eye.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0)),
                out var ground, 4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                ? ground.distance + eye.nearClipPlane : 4f;
            if (!visual.IsMounted && visual.ReviewCamera == null)
            {
                var active = character.GetComponentsInChildren<SkinnedMeshRenderer>();
                var creature = character.GetComponentInChildren<CreatureToolVisual>();
                if (creature != null)
                {
                    hold = creature.IsSnail ? "snail" : "crab";
                    gripError = Mathf.Max(Vector3.Distance(character.LeftGrip.position, creature.LeftGrip.position),
                        Vector3.Distance(character.RightGrip.position, creature.RightGrip.position));
                }

                var rays = new Vector3[25];
                var distances = Enumerable.Repeat(float.PositiveInfinity, rays.Length).ToArray();
                for (int j = 0; j < rays.Length; j++)
                {
                    var ray = eye.ViewportPointToRay(new Vector3((j % 5 + 0.5f) * 0.2f, (j / 5 + 0.5f) * 0.2f));
                    rays[j] = camera.InverseTransformDirection(ray.direction);
                }

                foreach (var skin in active)
                {
                    if (!skin.enabled)
                        continue;
                    bool visible = (eye.cullingMask & (1 << skin.gameObject.layer)) != 0;
                    if (!visible)
                    {
                        head.Add(skin.name);
                        continue;
                    }

                    if (!cache.TryGetValue(skin, out var sample))
                        cache.Add(skin, sample = new MeshSample());
                    sample.Read(skin, camera);
                    HitField hit = sample.Observe(rays, distances, eye.nearClipPlane);
                    if (frame == 18 || frame == 219 || frame == 500 || frame == 557)
                        Debug.Log($"[SwimReview] {frame} {skin.name}: {sample.Summary}, visible Z={camera.InverseTransformPoint(skin.bounds.center).z:F3}, aim={hit.Aim:F3}, near={hit.Near}");
                    if (hit.Near)
                        near.Add(skin.name);
                    if (hit.Inside)
                        inside.Add(skin.name);
                    if (hit.Aim < aimDistance && hit.Aim < castLimit)
                    {
                        aimHit = skin.name;
                        aimDistance = hit.Aim;
                    }
                }
                covered = Array.FindAll(distances, value => value <= 1.6f).Length;
                foreach (Transform foot in new[] { motion.LeftFoot, motion.RightFoot })
                {
                    Vector3 viewport = eye.WorldToViewportPoint(foot.position + visual.transform.forward * 0.06f);
                    if (viewport.z > eye.nearClipPlane && viewport.x is > 0 and < 1 && viewport.y is > 0 and < 1)
                        feet++;
                }
            }
            if (scenario == "snail_dig" && tool.IsSuctionActive && swim.Velocity.magnitude > 0.08f)
                sucked = true;

            var culture = CultureInfo.InvariantCulture;
            bool thirdPerson = visual.IsMounted || visual.ReviewCamera != null;
            if (!thirdPerson)
            {
                checkedFrames++;
                if (aimHit.Length > 0) blocked++;
                if (near.Count > 0) nearCuts++;
                if (inside.Count > 0) insideCount++;
            }
            samples.WriteLine(string.Join(",", frame, scenario, visual.Selected, thirdPerson ? "third" : "first",
                pitch.ToString("F2", culture), yaw.ToString("F2", culture), swim.Velocity.magnitude.ToString("F3", culture),
                swim.Velocity.y.ToString("F3", culture), vitals.Depth.ToString("F3", culture),
                eye.nearClipPlane.ToString("F3", culture), motion.CurrentClip, character.Rig.IsInTransition(0),
                character.Rig.applyRootMotion, motion.Hips.position.y.ToString("F3", culture), chestPitch.ToString("F1", culture),
                string.Join("|", head), string.Join("|", near), string.Join("|", inside), aimHit,
                aimDistance.ToString("F4", culture), covered, feet, hold, gripError.ToString("F4", culture), tool.IsWorking));
        }

        private void Keys(params Key[] keys) => InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));

        private void PadMove(float sideways) =>
            InputSystem.QueueStateEvent(gamepad, new GamepadState { leftStick = new Vector2(sideways, 0) });

        private void PositionEye(Vector3 position, float yaw, float pitch)
        {
            look.SetView(yaw, pitch);
            var controller = visual.GetComponent<CharacterController>();
            controller.enabled = false;
            visual.transform.position += position - eye.transform.position;
            controller.enabled = true;
            Physics.SyncTransforms();
        }

        private void SetDigPosition(ExcavationToolKind kind)
        {
            tool.SelectForEquipmentProbe(kind, previewLockedVacuum: true);
            var site = tool.HomeSite;
            Vector3 focus = site.transform.position + (kind == ExcavationToolKind.Shovel
                ? new Vector3(3.25f, 0, 3.25f) : new Vector3(6.25f, 0, 7.25f));
            if (site.TryGroundHeight(focus, out float y))
                focus.y = y;
            digFocus = focus;
            PositionEye(focus + new Vector3(0f, 1.7f, -0.84f), 0, 63);
        }

        private CreatureGrowthDefinition BuyGrowth(ExcavationToolKind kind, int wanted)
        {
            var growth = visual.GetComponent<PlayerInventory>().Content.FindGrowth(kind);
            var economy = SalvageWorld.Find(visual.gameObject.scene).Economy;
            var cash = economy.ToSaveData(null);
            cash.balance = 100_000;
            economy.Restore(cash);
            if (!growth.IsOwned(economy))
                economy.TryPurchase(growth.ownership.id, 2, growth.ownership.MaxLevel, growth.ownership.At(2).price);
            for (int level = economy.Level(growth.id) + 1; level <= wanted; level++)
                Check(growth.TryPurchase(economy, level) == EconomyResult.Success, $"setup {kind} level {level}");
            return growth;
        }

        private void OnDug(ExcavationToolDefinition definition, DigOutcome outcome, Vector3 point)
        {
            if (swim.Velocity.magnitude > 0.08f && tool.ActiveTool?.kind == ExcavationToolKind.Shovel)
                dug = true;
        }

        private void Check(bool result, string label)
        {
            failed |= !result;
            Debug.Log($"[SwimReview] {(result ? "PASS" : "FAIL")} {label}");
        }

        private void OnDestroy()
        {
            samples?.Dispose();
            foreach (var mesh in cache.Values)
                Destroy(mesh.Baked);
            if (tool != null)
                tool.Dug -= OnDug;
            if (keyboard != null && keyboard.added)
                InputSystem.RemoveDevice(keyboard);
            if (gamepad != null && gamepad.added)
                InputSystem.RemoveDevice(gamepad);
        }

        private readonly struct HitField
        {
            public readonly float Aim;
            public readonly bool Near, Inside;

            public HitField(float aim, bool near, bool inside)
            {
                Aim = aim;
                Near = near;
                Inside = inside;
            }
        }

        private sealed class MeshSample
        {
            public readonly Mesh Baked = new();
            private readonly List<Vector3> vertices = new();
            private int[] triangles;
            private Vector3 min, max;
            internal string Summary => $"vertices={vertices.Count} triangles={triangles.Length / 3} cameraBounds={min:F3}..{max:F3}";

            public void Read(SkinnedMeshRenderer skin, Transform eye)
            {
                skin.BakeMesh(Baked, useScale: true);
                triangles ??= Baked.triangles;
                Baked.GetVertices(vertices);
                Matrix4x4 intoView = eye.worldToLocalMatrix * skin.transform.localToWorldMatrix;
                min = Vector3.one * float.MaxValue;
                max = -min;
                for (int i = 0; i < vertices.Count; i++)
                {
                    Vector3 point = intoView.MultiplyPoint3x4(vertices[i]);
                    vertices[i] = point;
                    min = Vector3.Min(min, point);
                    max = Vector3.Max(max, point);
                }
            }

            public HitField Observe(Vector3[] rays, float[] distances, float clip)
            {
                float aim = float.PositiveInfinity, first = float.PositiveInfinity;
                float nearestInside = float.PositiveInfinity;
                if (max.z < 0)
                    return new HitField(aim, false, false);
                uint candidates = 0;
                for (int index = 0; index < rays.Length; index++)
                    if (IntersectsBounds(rays[index]))
                        candidates |= 1u << index;
                if (candidates == 0)
                    return new HitField(aim, false, false);

                for (int i = 0; i < triangles.Length; i += 3)
                {
                    Vector3 a = vertices[triangles[i]], b = vertices[triangles[i + 1]], c = vertices[triangles[i + 2]];
                    if (a.z <= 0 && b.z <= 0 && c.z <= 0)
                        continue;
                    Vector3 v = b - a, w = c - a;
                    Vector3 cross = Vector3.Cross(a, v);
                    float signedDepth = -Vector3.Dot(w, cross);
                    uint pending = candidates;
                    while (pending != 0)
                    {
                        // Work only on rays that could reach this skin's baked bounds.
                        int index = 0;
                        uint offset = pending & (uint)-(int)pending;
                        for (uint bits = offset; (bits >>= 1) != 0; index++) { }
                        pending ^= offset;
                        Vector3 ray = rays[index];
                        Vector3 q = Vector3.Cross(ray, w);
                        float sign = Vector3.Dot(v, q);
                        if (Mathf.Abs(sign) < 0.00000002f)
                            continue;
                        float cast = signedDepth / sign;
                        if (cast <= 0f || cast > 4f)
                            continue;
                        float u = -Vector3.Dot(a, q) / sign;
                        if (u < 0 || u > 1)
                            continue;
                        float t = -Vector3.Dot(ray, cross) / sign;
                        if (t < 0 || u + t > 1f)
                            continue;

                        float distance = cast * ray.z;
                        first = Mathf.Min(first, distance);
                        if (index == 12 && cast < Mathf.Abs(nearestInside))
                            nearestInside = sign < 0f ? cast : -cast;
                        if (distance < clip || sign <= 0)
                            continue;
                        distances[index] = Mathf.Min(distances[index], distance);
                        if (index == 12)
                            aim = Mathf.Min(aim, cast);
                    }
                }
                return new HitField(aim, first <= clip + 0.015f,
                    nearestInside > 0 && nearestInside < float.PositiveInfinity && min.z < 0);
            }

            private bool IntersectsBounds(Vector3 ray)
            {
                float low = 0, high = 4f;
                for (int axis = 0; axis < 3; axis++)
                {
                    if (Mathf.Abs(ray[axis]) < 0.000001f)
                    {
                        if (min[axis] > 0 || max[axis] < 0)
                            return false;
                        continue;
                    }
                    float a = min[axis] / ray[axis], b = max[axis] / ray[axis];
                    low = Mathf.Max(low, Mathf.Min(a, b));
                    high = Mathf.Min(high, Mathf.Max(a, b));
                    if (low > high)
                        return false;
                }
                return true;
            }
        }
    }
}
#endif
