#if ATLANTIS_ART05_REVIEW
using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq;
using Atlantis.Core;
using Atlantis.Persistence;
using Atlantis.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Atlantis.Presentation
{
    internal sealed class DigContactReview : MonoBehaviour
    {
        private const string Argument = "-atlantisDigContactReview";
        private static readonly WaitForEndOfFrame Rendered = new();
        private AtlanteanPlayerVisual visual;
        private ExcavationTool tool;
        private PlayerSwimController swim;
        private Camera eye;
        private ExcavationSite site;
        private PlayerInventory inventory;
        private BoatSedimentProcessor boat;
        private Vector3 point, normal;
        private int eventCount;
        private StreamWriter samples;
        private Mouse mouse;
        private Keyboard keyboard;
        private string output;
        private bool shots;
        private bool verify;
        private AudioSource crabAudio, suctionAudio;
        private ParticleSystem strikeSand, suctionSand;
        private float maxWorldGap;
        private int checkedImpacts, movingPresses;
        private bool failed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            string[] args = Environment.GetCommandLineArgs();
            int flag = Array.IndexOf(args, Argument);
            if (flag < 0)
                return;
            string live = Path.Combine(Application.persistentDataPath, "saves");
            if (flag + 4 >= args.Length || !Path.IsPathFullyQualified(args[flag + 1]) ||
                Array.IndexOf(args, "-atlantisSaveRoot") < 0 || SaveManager.ResolveSaveRoot(args, live) == null ||
                !CharacterSelectionEvidence.CheckPrivateDesktop(out string desktop) ||
                SystemInfo.graphicsDeviceType != GraphicsDeviceType.Direct3D11 ||
                SystemInfo.graphicsDeviceVendorID is 0 or 0x1414)
            {
                Debug.LogError("[DigContactReview] Requires a non-interactive private desktop, hardware D3D11, isolated save root and review arguments.");
                Application.Quit(7);
                return;
            }
            Debug.Log($"[DigContactReview] {desktop} UOI_IO=0; {SystemInfo.graphicsDeviceType} {SystemInfo.graphicsDeviceName}");
            var runner = new GameObject("Dig Contact Review").AddComponent<DigContactReview>();
            DontDestroyOnLoad(runner);
            runner.output = args[flag + 1];
            runner.shots = args[flag + 4] is "capture" or "verify-capture";
            runner.verify = args[flag + 4] is "verify" or "verify-capture";
            runner.StartCoroutine(runner.Run(args[flag + 2] == "shovel" ? ExcavationToolKind.Shovel :
                ExcavationToolKind.Vacuum, int.Parse(args[flag + 3], CultureInfo.InvariantCulture)));
        }

        private IEnumerator Run(ExcavationToolKind kind, int level)
        {
            Application.runInBackground = true;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            Time.captureFramerate = 30;
            QualitySettings.vSyncCount = 0;
            mouse = InputSystem.AddDevice<Mouse>("Dig Review Mouse");
            keyboard = InputSystem.AddDevice<Keyboard>("Dig Review Keyboard");
            Directory.CreateDirectory(output);
            if (shots)
                Directory.CreateDirectory(Path.Combine(output, "Frames"));
            float timeout = Time.realtimeSinceStartup + 35f;
            while (FindAnyObjectByType<SaveManager>()?.LoadResult == null)
            {
                if (Time.realtimeSinceStartup > timeout)
                {
                    Debug.LogError("[DigContactReview] Load timed out.");
                    Application.Quit(7);
                    yield break;
                }
                yield return null;
            }

            visual = FindAnyObjectByType<AtlanteanPlayerVisual>();
            eye = visual.EyeCamera;
            tool = visual.GetComponent<ExcavationTool>();
            swim = visual.GetComponent<PlayerSwimController>();
            visual.GetComponent<PlayerVitals>().FreezeVitals = true;
            inventory = visual.GetComponent<PlayerInventory>();
            boat = FindAnyObjectByType<BoatSedimentProcessor>();
            var growth = inventory.Content.FindGrowth(kind);
            var economy = SalvageWorld.Find(visual.gameObject.scene).Economy;
            var cash = economy.ToSaveData(null);
            cash.balance = 100000;
            economy.Restore(cash);
            if (!growth.IsOwned(economy))
                economy.TryPurchase(growth.ownership.id, 2, growth.ownership.MaxLevel, growth.ownership.At(2).price);
            for (int next = economy.Level(growth.id) + 1; next <= level; next++)
                Check(growth.TryPurchase(economy, next) == EconomyResult.Success, $"level {next}");
            visual.GetComponent<DiverEquipment>().Select(DiverTool.Excavation);
            Check(tool.SelectForEquipmentProbe(kind, previewLockedVacuum: true), $"equipment {kind}");
            Check(tool.HeldCreatureLevel(growth) == level, $"held level {level}");
            site = tool.HomeSite;
            tool.Dug += Dug;
            var emitters = visual.GetComponentsInChildren<AudioSource>();
            crabAudio = emitters.FirstOrDefault(source => source.name == "Crab Contact Audio");
            suctionAudio = emitters.FirstOrDefault(source => source.name == "Suction Contact Audio");
            var pools = visual.GetComponentsInChildren<ParticleSystem>();
            strikeSand = pools.FirstOrDefault(pool => pool.name == "Excavation Particles");
            suctionSand = pools.FirstOrDefault(pool => pool.name == "Excavation Suction Particles");
            samples = new StreamWriter(Path.Combine(output, "Contact.csv"));
            samples.WriteLine("case,frame,pitch,events,hitRange,tipRange,worldGap,screenGap,surfaceGap,gripError,lookAngle,centreX,centreY,tipX,tipY,vx,vy,vz,tipcamX,tipcamY,tipcamZ,audioGap,particles,swimSpeed");
            Vector3 centre = site.transform.position + (kind == ExcavationToolKind.Shovel
                ? new Vector3(3.25f, 0, 3.25f) : new Vector3(6.25f, 0, 7.25f));
            yield return Case(centre, 0f, 1.2f, "horizontal", 0, false);
            yield return Case(centre + Vector3.right, 45f, 1.35f, "flat45_tick", kind == ExcavationToolKind.Shovel ? 1 : 4, false);
            yield return Case(centre, 67f, 1.66f, "flat67_hold", 41, false);
            // Prepare a steep rim and a lowered floor without filling the test inventory.
            for (int cut = 0; cut < 3; cut++)
            {
                DepositTestSediment();
                site.Dig(centre, 0.70f, 0.19f);
                yield return Rendered;
            }
            yield return Case(centre + Vector3.left * 0.68f, 85f, 1.57f, "rim85_hold", 39, false);
            yield return Case(centre, 85f, 1.48f, "pit85_hold", 39, false);
            yield return Case(centre + Vector3.forward * 0.72f, 67f, 1.65f, "swim67_hold", 34, true);

            if (verify)
            {
                Check(checkedImpacts >= 6, "successful rendered impact samples");
                Check(movingPresses > 0, "pressed dig while still moving after swim");
                Debug.Log(FormattableString.Invariant($"[DigContactReview] contacts={checkedImpacts} maxWorldGap={maxWorldGap:F4} movingPresses={movingPresses}"));
            }
            samples.Dispose();
            samples = null;
            tool.Dug -= Dug;
            Debug.Log($"[DigContactReview] Complete {visual.Selected} {kind} level={level} validInput={!failed}");
            Application.Quit(failed ? 6 : 0);
        }

        private IEnumerator Case(Vector3 ground, float pitch, float height, string label, int holdFrames, bool move)
        {
            DepositTestSediment();
            Check(site.TryGroundHeight(ground, out float y), $"{label} floor");
            ground.y = y;
            Vector3 eyePosition = ground + new Vector3(0f, height, pitch > 0f ? -height / Mathf.Tan(pitch * Mathf.Deg2Rad) : -1f);
            visual.GetComponent<FirstPersonLook>().SetView(0f, pitch);
            var controller = visual.GetComponent<CharacterController>();
            controller.enabled = false;
            visual.transform.position += eyePosition - eye.transform.position;
            controller.enabled = true;
            Physics.SyncTransforms();
            int total = 30 + holdFrames + 18;
            for (int frame = 0; frame < total; frame++)
            {
                bool down = holdFrames > 0 && frame >= 30 && frame < 30 + holdFrames;
                bool drift = move && frame is >= 23 and < 32;
                InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left, down));
                InputSystem.QueueStateEvent(keyboard, drift ? new KeyboardState(Key.D) : default);
                int before = eventCount;
                yield return null;
                yield return Rendered;
                if (frame == 28)
                    Debug.Log($"[DigContactReview] {label} target={tool.Target} centre={ground:F3} eye={eye.transform.position:F3}");
                int events = eventCount - before;
                if (move && frame == 30 && swim.Velocity.magnitude > 0.08f)
                    movingPresses++;
                CreatureToolVisual creature = visual.GetComponentInChildren<CreatureToolVisual>();
                if (creature != null)
                    Measure(creature, label, frame, pitch, events);
                else if (events > 0)
                    Check(false, $"{label} visible creature at contact");
                if (shots && label == "flat67_hold" && frame >= 23)
                {
                    using var cleanup = new Shot(ScreenCapture.CaptureScreenshotAsTexture());
                    File.WriteAllBytes(Path.Combine(output, "Frames", $"{frame - 23:D04}.jpg"), cleanup.Texture.EncodeToJPG(90));
                }
                if (shots && events > 0 && firstImpact < 0)
                {
                    using var cleanup = new Shot(ScreenCapture.CaptureScreenshotAsTexture());
                    File.WriteAllBytes(Path.Combine(output, label + ".png"), cleanup.Texture.EncodeToPNG());
                }
                if (events > 0 && firstImpact < 0)
                    firstImpact = frame;
            }
            Debug.Log($"[DigContactReview] {label} pitch={pitch:F0} events={eventCount - startingCount}, floor={site.TryGroundHeight(ground, out float after)} change={ground.y - after:F3}");
            Check(holdFrames == 0 || eventCount > startingCount, $"{label} performed the requested input");
            startingCount = eventCount;
            firstImpact = -1;
        }

        private void DepositTestSediment()
        {
            if (boat != null)
                boat.Deposit(inventory);
            else
                site.Stock.DepositAll();
        }

        private int startingCount;
        private int firstImpact = -1;

        private void Dug(ExcavationToolDefinition definition, DigOutcome outcome, Vector3 hit)
        {
            eventCount++;
            point = hit;
            normal = tool.AimNormal;
        }

        private void Measure(CreatureToolVisual creature, string label, int frame, float pitch, int events)
        {
            var camera = eye.transform;
            Vector3 centre = events > 0 ? point : tool.AimPoint;
            Vector3 end = creature.EffectSocket.position;
            Vector3 endScreen = eye.WorldToViewportPoint(end);
            Vector3 shell = eye.WorldToViewportPoint(creature.transform.TransformPoint(creature.HoldCenter));
            Vector3 knownDepth = eye.ViewportToWorldPoint(new Vector3(endScreen.x, endScreen.y, eye.WorldToViewportPoint(centre).z));
            Ray ray = new(camera.position, (end - camera.position).normalized);
            float surfaceGap = Physics.Raycast(ray, out RaycastHit hit, 6, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore) && ExcavationSite.OwnerOf(hit.collider) == site ?
                Vector3.Distance(hit.point, centre) : -1f;
            float gripError = Mathf.Max(Vector3.Distance(creature.LeftGrip.position, visual.Character.LeftGrip.position),
                Vector3.Distance(creature.RightGrip.position, visual.Character.RightGrip.position));
            float angle = Vector3.Angle(creature.EffectSocket.forward, centre - end);
            Vector3 n = events > 0 ? normal : tool.AimNormal;
            Vector3 local = camera.InverseTransformPoint(end);
            AudioSource audio = creature.IsSnail ? suctionAudio : crabAudio;
            int particleCount = (creature.IsSnail ? suctionSand : strikeSand)?.particleCount ?? 0;
            float soundGap = audio != null ? Vector3.Distance(audio.transform.position, centre) : -1f;
            float gap = Vector3.Distance(end, centre);
            if (verify && events > 0)
            {
                checkedImpacts += events;
                maxWorldGap = Mathf.Max(gap, maxWorldGap);
                Check(gap <= 0.15f, $"{label} frame {frame} 15 cm geometry ({gap:F3} m)");
                Check(gripError < 0.035f, $"{label} frame {frame} grip");
                Check(endScreen.z > eye.nearClipPlane && endScreen.x is > 0f and < 1f &&
                    endScreen.y is > 0f and < 1f, $"{label} frame {frame} visible tip");
                Check(soundGap is >= 0f and <= 0.15f && particleCount > 0, $"{label} frame {frame} localized sound and sand");
                if (creature.IsSnail)
                    Check(angle < 30f, $"{label} frame {frame} mouth axis ({angle:F1}°)");
            }
            samples.WriteLine(FormattableString.Invariant($"{label},{frame},{pitch:F0},{events},{Vector3.Distance(camera.position, centre):F4},{Vector3.Distance(camera.position,end):F4},{Vector3.Distance(end,centre):F4},{Vector3.Distance(knownDepth,centre):F4},{surfaceGap:F4},{gripError:F4},{angle:F2},{shell.x:F4},{shell.y:F4},{endScreen.x:F4},{endScreen.y:F4},{n.x:F4},{n.y:F4},{n.z:F4},{local.x:F4},{local.y:F4},{local.z:F4},{soundGap:F4},{particleCount},{swim.Velocity.magnitude:F3}"));
        }

        private void Check(bool result, string label)
        {
            failed |= !result;
            if (!result)
                Debug.LogError($"[DigContactReview] Failed {label}");
        }

        private readonly struct Shot : IDisposable
        {
            public readonly Texture2D Texture;
            public Shot(Texture2D texture) => Texture = texture;
            public void Dispose() => Destroy(Texture);
        }
    }
}
#endif
