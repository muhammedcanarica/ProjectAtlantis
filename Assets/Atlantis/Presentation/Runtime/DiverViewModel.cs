using System;
using System.Collections.Generic;
using Atlantis.Core;
using Atlantis.Player;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Atlantis.Presentation
{
    // First-person gear shows the latest dig or scan, or the detector near buried metal.
    // The folded balloon stays on the other hand while the diver carries one.
    [DefaultExecutionOrder(-90)]
    public sealed class DiverViewModel : MonoBehaviour
    {
        private const float ScanVisibleSeconds = 2f;
        public const uint CreatureFillLayer = 1u << 7;
        public const uint HandFillLayer = 1u << 6;
        private const float CrabScale = 0.78f, SnailScale = 0.82f;
        private const float GrowthSeconds = 0.72f;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        private static readonly Vector3 SonarScreen = new(0f, 0.112f, -0.02f);
        private static readonly Vector3 DetectorPivot = new(0f, 0.071f, 0.087f);
        private static readonly Vector3 PumpIntake = new(0f, 0.102f, 0.449f);
        private static readonly Vector3 CrabGripOffset = new(0.12f, 0.09f, 0.25f);
        private static readonly Vector3 SnailGripOffset = new(0.11f, 0.09f, 0.26f);
        private static readonly Quaternion CrabRest = Quaternion.Euler(7f, -112f, -9f);
        private static readonly Quaternion SnailRest = Quaternion.Euler(-19f, -128f, -8f);

        [SerializeField] private GameObject sonar;
        [SerializeField] private GameObject detector;
        [SerializeField] private GameObject shovel;
        [SerializeField] private GameObject pump;
        [SerializeField] private GameObject balloon;
        [SerializeField] private GameObject jet, drill;
        [SerializeField] private Transform jetOutlet, drillBit, vacuumHose;
        [SerializeField] private GameObject scanner, magnet, cutter, winch;
        [SerializeField] private Vector3 toolAnchor = new(0.26f, -0.3f, 0.62f);
        [SerializeField] private Vector3 balloonAnchor = new(-0.3f, -0.34f, 0.6f);

        private DiverInstruments instruments;
        private SalvageCarrier carrier;
        private PlayerInventory inventory;
        private PlayerInputReader reader;
        private PlayerVitals vitals;
        private ExcavationTool excavation;
        private ExcavationToolDefinition lastExcavationTool;
        private CreatureToolVisual crab, snail, renderedSnail, heldContactRig;
        private readonly Dictionary<string, CreatureModels> contactModels = new();
        private Vector3 renderedIntake, renderedIntakeForward;
        private readonly CreatureModels[] creatureModels = new CreatureModels[2];
        private CreatureToolVisual pulsing;
        private Vector3 pulseRestScale;
        private float pulseStart, pulseFrom;
        private AtlanteanCharacter character;
        private Light creatureFill, handFill;
        private static readonly Vector3 BodyFillPosition = new(0.07f, 0.085f, 0.32f);
        private const float BodyFillRange = 1.25f, BodyCreatureFill = 0.78f, BodyHandFill = 0.31f;
        private Camera viewCamera;
        private int crabContactLevel;
        private bool CrabContact => crabContactLevel > 0;
        private HeldDigContact creatureContact;
        private int creatureContactFrame = -1;
        private HeldDigContact? suctionPoseContact;
        private float suctionContactWeight;
        private HeldContactView contactView;
        private bool projected;
        private Vector3 unprojectedPosition, unprojectedScale;
        private Quaternion unprojectedRotation;
#if UNITY_EDITOR
        private HeldDigContact? posedContact;
        private Vector3? posedWorkPoint;
#endif
        private bool hidden, wheelOpen, showExcavation;
        private float scanAge, digAge;
        private DiverEquipment equipment;
        private Vector3 cameraOffset;
        private float load;
        private float digStarted = float.NegativeInfinity;
        private float ignoreScansThrough = float.NegativeInfinity;
        private int hiddenFrame = -1;
        private int preparedFrame = -1;
        private bool diggingWithPump;
        private GameObject shown;
        private Quaternion sonarRest, detectorRest, shovelRest, pumpRest;
        private Renderer sonarScreen, detectorScreen;
        private int sonarSlot, detectorSlot;
        private MaterialPropertyBlock block;
        private Mesh displayQuad;
        private Transform sweep, contact, needle;

        private sealed class CreatureModels
        {
            public CreatureGrowthDefinition Growth;
            public CreatureToolVisual[] Levels;
            public int PreviousLevel, PendingLevel;
        }

        public event Action<ExcavationToolKind, Vector3> GrowthFeedbackStarted;

        public void Configure(GameObject sonarModel, GameObject detectorModel, GameObject shovelModel, GameObject pumpModel,
            GameObject balloonModel)
        {
            sonar = sonarModel;
            detector = detectorModel;
            shovel = shovelModel;
            pump = pumpModel;
            balloon = balloonModel;
        }

        public void ConfigureExcavationGear(GameObject jetModel, Transform outlet, GameObject drillModel, Transform bit,
            Transform hose = null)
        {
            jet = jetModel;
            jetOutlet = outlet;
            drill = drillModel;
            drillBit = bit;
            vacuumHose = hose;
        }

        public void ConfigureEquipment(GameObject scanModel, GameObject magnetModel, GameObject cutterModel, GameObject winchModel)
        {
            scanner = scanModel;
            magnet = magnetModel;
            cutter = cutterModel;
            winch = winchModel;
        }

        internal void AttachCharacter(AtlanteanCharacter body)
        {
            if (character == body)
                return;
            if (character != null)
            {
                RestoreContactPresentation();
                contactView?.Dispose();
                contactView = null;
                character.RestoreToolPose();
                Transform anchor = body != null ? body.ChestAnchor : transform;
                Move(crab);
                Move(snail);
                foreach (CreatureModels models in creatureModels)
                    if (models != null)
                        foreach (CreatureToolVisual level in models.Levels)
                            Move(level);
                foreach (CreatureModels models in contactModels.Values)
                    foreach (CreatureToolVisual level in models.Levels)
                        Move(level);

                void Move(CreatureToolVisual creature)
                {
                    if (creature != null && creature.transform.parent != anchor)
                        creature.transform.SetParent(anchor, true);
                }
            }
            character = body;
            SyncVacuumReach();
            preparedFrame = -1;
        }

        private void Awake()
        {
            viewCamera = GetComponentInParent<Camera>();
            instruments = GetComponentInParent<DiverInstruments>();
            carrier = GetComponentInParent<SalvageCarrier>();
            inventory = GetComponentInParent<PlayerInventory>();
            reader = GetComponentInParent<PlayerInputReader>();
            vitals = GetComponentInParent<PlayerVitals>();
            excavation = GetComponentInParent<ExcavationTool>();
            crab = shovel != null ? shovel.GetComponent<CreatureToolVisual>() : null;
            snail = pump != null ? pump.GetComponent<CreatureToolVisual>() : null;
            equipment = GetComponentInParent<DiverEquipment>();
            sonarRest = RestRotation(sonar);
            detectorRest = RestRotation(detector);
            shovelRest = RestRotation(shovel);
            pumpRest = RestRotation(pump);
            block = new MaterialPropertyBlock();
            SetUpDisplays();
            foreach (GameObject model in new[] { sonar, detector, shovel, pump, balloon, jet, drill, scanner, magnet, cutter, winch })
                if (model != null)
                    model.SetActive(false);
        }

        private void OnEnable()
        {
            BuriedSalvage.Dug += OnDug;
            if (instruments != null)
                instruments.Scanned += OnScanned;
            if (vitals != null)
                vitals.Died += OnDied;
            if (excavation != null)
            {
                excavation.Dug += OnExcavated;
                excavation.CreatureGrowthPurchased += QueueGrowth;
                SyncVacuumReach();
            }
        }

        private void SyncVacuumReach()
        {
            if (excavation != null)
                excavation.SetVacuumReachAnimation(isActiveAndEnabled && character != null && snail != null && viewCamera != null);
        }

        private void Start()
        {
            if (crab == null && snail == null)
                return;

            bool useFill = UniversalRenderPipeline.asset != null && UniversalRenderPipeline.asset.useRenderingLayers;
            if (useFill)
            {
                bool fullBody = character != null;
                Color warm = new(1f, 0.94f, 0.86f);
                Vector3 fillPosition = fullBody ? BodyFillPosition : new Vector3(0.16f, 0.09f, 0.35f);
                creatureFill = CreateFill("First Person Creature Fill", CreatureFillLayer, fillPosition,
                    fullBody ? BodyCreatureFill : 0.45f, fullBody ? warm : new Color(0.86f, 0.95f, 1f));
                if (fullBody)
                    handFill = CreateFill("First Person Hand Fill", HandFillLayer, fillPosition, BodyHandFill, warm);
            }

            PrepareSpecies(crab, ExcavationToolKind.Shovel, character != null ? 0.62f : CrabScale);
            PrepareSpecies(snail, ExcavationToolKind.Vacuum, character != null ? 0.70f : SnailScale);

            if (!GameplayRules.LegacySystems && inventory?.Content?.creatureGrowth is { } tracks)
                foreach (var growth in tracks)
                {
                    if (growth is not { UsesContactRig: true })
                        continue;
                    var levels = new CreatureToolVisual[CreatureGrowthDefinition.LastHandLevel];
                    for (int level = 1; level <= levels.Length; level++)
                    {
                        GameObject prefab = growth.At(level)?.prefab;
                        if (prefab == null || !prefab.TryGetComponent(out CreatureToolVisual visual))
                            continue;
                        var model = Instantiate(visual, crab != null ? crab.transform.parent : transform, false);
                        model.name = prefab.name;
                        int layer = crab != null ? crab.gameObject.layer : gameObject.layer;
                        foreach (Transform part in model.GetComponentsInChildren<Transform>(true))
                            part.gameObject.layer = layer;
                        Prepare(model, character != null ? 0.62f : CrabScale);
                        // The hold depth follows the span: an unmeasured or wider-than-crab body reaches the camera.
                        model.MeasureHold();
                        var crabs = creatureModels[(int)ExcavationToolKind.Shovel]?.Levels;
                        CreatureToolVisual crabLevel = crabs != null && level <= crabs.Length ? crabs[level - 1] : crab;
                        // Long bodies (lobster tail, octopus arms) reach toward the eye, so they stay a little under the crab.
                        float maxSpan = crabLevel != null ? crabLevel.HoldSpan * 0.9f : 0f;
                        // The measured span is in root space, so HoldSpan follows the new scale.
                        if (maxSpan > 0f && model.HoldSpan > maxSpan)
                            model.transform.localScale *= maxSpan / model.HoldSpan;
                        levels[level - 1] = model;
                    }
                    contactModels.Add(growth.id, new CreatureModels { Growth = growth, Levels = levels });
                }

            Light CreateFill(string name, uint layer, Vector3 position, float intensity, Color color)
            {
                var fill = new GameObject(name);
                fill.transform.SetParent(transform, false);
                fill.transform.localPosition = position;
                var light = fill.AddComponent<Light>();
                light.type = LightType.Point;
                light.range = BodyFillRange;
                light.intensity = intensity;
                light.color = color;
                light.shadows = LightShadows.None;
                light.GetUniversalAdditionalLightData().renderingLayers = layer;
                light.enabled = false;
                return light;
            }

            void Prepare(CreatureToolVisual creature, float scale)
            {
                if (creature == null)
                    return;
                if (character != null)
                    creature.transform.SetParent(character.ChestAnchor, true);
                creature.transform.localScale *= scale;
                if (useFill)
                    creature.GetComponentInChildren<SkinnedMeshRenderer>(true).renderingLayerMask |= CreatureFillLayer;
                creature.gameObject.SetActive(true);
                creature.WarmUp();
                creature.gameObject.SetActive(false);
            }

            void PrepareSpecies(CreatureToolVisual starter, ExcavationToolKind kind, float scale)
            {
                if (starter == null)
                    return;
                GameContent content = inventory != null ? inventory.Content : null;
                CreatureGrowthDefinition growth = content != null ? content.FindGrowth(kind) : null;
                if (growth != null && growth.MaxLevel > 0)
                {
                    var levels = new CreatureToolVisual[Mathf.Min(growth.MaxLevel, CreatureGrowthDefinition.LastHandLevel)];
                    levels[0] = starter;
                    for (int level = 2; level <= levels.Length; level++)
                    {
                        var prefab = growth.At(level)?.prefab;
                        if (prefab == null || !prefab.TryGetComponent(out CreatureToolVisual visual))
                            continue;
                        var model = Instantiate(visual, starter.transform.parent, false);
                        model.name = prefab.name;
                        foreach (Transform part in model.GetComponentsInChildren<Transform>(true))
                            part.gameObject.layer = starter.gameObject.layer;
                        Prepare(model, scale);
                        levels[level - 1] = model;
                    }
                    creatureModels[(int)kind] = new CreatureModels { Growth = growth, Levels = levels };
                }
                // The FBX carries the final size. All levels use the same presentation scale.
                Prepare(starter, scale);
            }
        }

        private void OnDisable()
        {
            BuriedSalvage.Dug -= OnDug;
            if (instruments != null)
                instruments.Scanned -= OnScanned;
            if (vitals != null)
                vitals.Died -= OnDied;
            if (excavation != null)
            {
                excavation.Dug -= OnExcavated;
                excavation.CreatureGrowthPurchased -= QueueGrowth;
                excavation.SetVacuumReachAnimation(false);
            }
            if (character != null)
                character.RestoreToolPose();
            RestoreContactPresentation();
            contactView?.Dispose();
            contactView = null;
            ClearCameraShake();
            OnDied();
        }

        private void OnDug(BuriedSalvage buried, PlayerInventory digger, bool done)
        {
            if (digger == inventory)
            {
                digStarted = Time.time;
                diggingWithPump = UsesPump(digger, SalvageWorld.Find(gameObject.scene)?.Economy);
            }
        }

        private void OnExcavated(ExcavationToolDefinition definition, DigOutcome outcome, Vector3 point)
        {
            if (definition.Species is { UsesContactRig: true } && creatureContactFrame == Time.frameCount)
                return;
            if (definition.kind is ExcavationToolKind.Shovel or ExcavationToolKind.Vacuum)
            {
                creatureContact = new HeldDigContact(point, excavation.AimNormal, definition.kind == ExcavationToolKind.Vacuum, definition.Reach(excavation.Site.UsesArcadeMasks));
                creatureContactFrame = Time.frameCount;
            }
            if (definition.kind == ExcavationToolKind.Shovel)
            {
                CreatureModels variants = ModelFor(definition.Species) ?? creatureModels[(int)ExcavationToolKind.Shovel];
                crabContactLevel = variants != null ? Mathf.Max(1, excavation.CreatureLevel(variants.Growth, definition)) : 1;
            }
        }

        private void OnScanned()
        {
            if (contact == null)
                return;
            PointOfInterest point = instruments.Contacts.Count > 0 ? instruments.Contacts[0] : null;
            if (point == null)
            {
                contact.gameObject.SetActive(false);
                return;
            }
            Vector3 bearing = instruments.transform.InverseTransformDirection(point.transform.position - instruments.transform.position);
            bearing.y = 0f;
            float radius = 0.045f * (1f - instruments.Strength(point));
            contact.localPosition = SonarScreen + Vector3.up * 0.001f + bearing.normalized * radius;
            contact.gameObject.SetActive(true);
        }

        private void OnDied()
        {
            digStarted = float.NegativeInfinity;
            crabContactLevel = 0;
            ignoreScansThrough = Time.time;
            hiddenFrame = Time.frameCount;
            ShowTool(null);
            if (balloon != null)
                balloon.SetActive(false);
        }

        private void ShowTool(GameObject tool)
        {
            if (tool != shown)
            {
                StopGrowthPulse();
                if (shown != null)
                    shown.SetActive(false);
                shown = tool;
                if (shown != null)
                    shown.SetActive(true);
                if (creatureFill != null)
                    creatureFill.enabled = (crab != null && shown == shovel) || (snail != null && shown == pump);
                if (handFill != null)
                    handFill.enabled = creatureFill.enabled;
            }
        }

        private void Update()
        {
            RestoreContactPresentation();
            ClearCameraShake();
        }

        private void ClearCameraShake()
        {
            if (cameraOffset != Vector3.zero && transform.parent != null)
                transform.parent.localPosition -= cameraOffset;
            cameraOffset = Vector3.zero;
        }

        internal void PrepareCharacterPose()
        {
            preparedFrame = Time.frameCount;
            SelectTool(Time.time);
            if ((!hidden && character.IsWaving) || character.Nerisi?.IsPreviewing == true)
            {
                character.SetArms(AtlanteanCharacter.Arms.Wave);
                return;
            }
            AtlanteanCharacter.Arms pose;
            CreatureToolVisual press = heldContactRig != null && shown == heldContactRig.gameObject
                ? heldContactRig : shown == shovel ? crab : null;
            if (press != null)
                pose = CrabProgress < 1f || CrabContact ? AtlanteanCharacter.Arms.DigCrab :
                    press.Equipping ? AtlanteanCharacter.Arms.Equip : AtlanteanCharacter.Arms.HoldCrab;
            else if (snail != null && shown == pump)
                pose = SuctionRunning || snail.FinishingSuction ? AtlanteanCharacter.Arms.SuckSnail :
                    snail.Equipping ? AtlanteanCharacter.Arms.Equip : AtlanteanCharacter.Arms.HoldSnail;
            else
                pose = !hidden && carrier?.Held != null ? AtlanteanCharacter.Arms.Carry : AtlanteanCharacter.Arms.Free;
            character.SetArms(pose, CrabContact ? ExcavationTool.ShovelBiteProgress : CrabProgress, !hidden && !wheelOpen);
        }

        private NerisiClip? Preview => character?.Nerisi?.PreviewClip;
        private float CrabProgress => Preview == NerisiClip.CrabDig ? character.Nerisi.PreviewPhase :
            showExcavation ? excavation.ShovelProgress : Mathf.Clamp01(ExcavationTool.ShovelBiteProgress + digAge / 0.75f);

        private bool SuctionRunning => Preview == NerisiClip.SnailSuction || (showExcavation ? excavation.IsVacuumRunning : digAge < 0.6f);

        private void SelectTool(float now)
        {
            SyncCreatureVisual(ExcavationToolKind.Shovel, ref crab, ref shovel);
            SyncCreatureVisual(ExcavationToolKind.Vacuum, ref snail, ref pump);
            heldContactRig = null;
            if (ModelFor(excavation?.ActiveSpecies) is { } contacts)
            {
                int level = CrabContact ? crabContactLevel : excavation.HeldCreatureLevel(contacts.Growth);
                heldContactRig = contacts.Levels[Mathf.Clamp(level, 1, contacts.Levels.Length) - 1] ?? contacts.Levels[0];
            }
            scanAge = instruments != null ? now - instruments.LastScanTime : float.PositiveInfinity;
            hidden = excavation?.IsMounted == true || (reader != null && reader.HasMenu) || (vitals != null && vitals.Vitals?.IsDead == true) ||
                Time.frameCount == hiddenFrame;
            wheelOpen = reader?.IsEquipmentWheelOpen == true;
            bool carrying = carrier?.Held != null;
            if (hidden || wheelOpen || excavation?.ActiveTool != lastExcavationTool)
                digStarted = float.NegativeInfinity;
            lastExcavationTool = excavation?.ActiveTool;
            digAge = now - digStarted;
            bool scanning = instruments != null && instruments.LastScanTime > ignoreScansThrough && scanAge < ScanVisibleSeconds;
            GameObject tool = null;
            DiverTool equipped = equipment != null ? equipment.Selected : DiverTool.Excavation;
            showExcavation = equipped == DiverTool.Excavation && excavation != null &&
                excavation.isActiveAndEnabled && excavation.ActiveTool != null &&
                (excavation.IsContinuousRunning || excavation.ShovelProgress < 1f ||
                 (excavation.ActiveTool.kind == ExcavationToolKind.Shovel && crab != null && CrabContact) ||
                 (excavation.ActiveTool.kind == ExcavationToolKind.Vacuum && snail != null && snail.FinishingSuction) ||
                 (!carrying && excavation.Site != null && excavation.Site.Contains(excavation.transform.position)));
            if (!hidden && equipped != DiverTool.Excavation)
                tool = equipped switch
                {
                    DiverTool.Detector => detector,
                    DiverTool.Scanner => scanner,
                    DiverTool.Magnet => magnet,
                    DiverTool.Cutter => cutter,
                    DiverTool.Winch => winch,
                    _ => null
                };
            else if (!hidden && showExcavation)
            {
                tool = excavation.ActiveTool.kind switch
                {
                    ExcavationToolKind.Vacuum => pump,
                    ExcavationToolKind.Jet => jet,
                    ExcavationToolKind.Drill => drill,
                    _ => heldContactRig != null ? heldContactRig.gameObject : shovel
                };
            }
            else if (!hidden && !wheelOpen && digAge < 1.1f && (!scanning || digAge <= scanAge))
                tool = diggingWithPump ? pump : shovel;
            else if (!hidden && scanning)
                tool = sonar;
            else if (!hidden && instruments != null && instruments.DetectorTarget != null)
                tool = detector;
            else if (!hidden && !carrying && excavation != null && excavation.isActiveAndEnabled)
                tool = excavation.ActiveTool?.kind switch
                {
                    ExcavationToolKind.Shovel when heldContactRig != null => heldContactRig.gameObject,
                    ExcavationToolKind.Shovel when crab != null => shovel,
                    ExcavationToolKind.Vacuum when snail != null => pump,
                    _ => null
                };
            if (wheelOpen && ((crab != null && tool == shovel) || (snail != null && tool == pump) ||
                (heldContactRig != null && tool == heldContactRig.gameObject)))
                tool = null;
            if (Preview.HasValue && excavation?.IsMounted != true && vitals?.Vitals?.IsDead != true)
                tool = Preview.Value switch
                {
                    NerisiClip.CrabHold or NerisiClip.CrabDig or NerisiClip.Equip => shovel,
                    NerisiClip.SnailHold or NerisiClip.SnailSuction => pump,
                    _ => null
                };
            else if (character != null && character.IsWaving)
                tool = null;
            ShowTool(tool);
        }

        private void LateUpdate()
        {
            float now = Time.time;
            if (preparedFrame != Time.frameCount)
                SelectTool(now);

            // Keep the rendered bite and mouth pose readable through Update until the next tool sample.
            if (character != null)
                character.RestoreToolPose();
#if UNITY_EDITOR
            posedContact = null;
            posedWorkPoint = null;
#endif
            if (shown != null)
            {
                CreatureToolVisual growing = AnimateGrowth();
                PoseTool(now, digAge, scanAge, showExcavation);
                if (growing != null)
                    GrowthFeedbackStarted?.Invoke(growing.IsSnail ? ExcavationToolKind.Vacuum : ExcavationToolKind.Shovel,
                        (growing.LeftGrip.position + growing.RightGrip.position) * 0.5f);
            }
            if (shown != pump)
            {
                suctionPoseContact = null;
                suctionContactWeight = 0f;
            }
            if (!projected)
                contactView?.Hide();
            crabContactLevel = 0;
            float shake = showExcavation && !hidden && !wheelOpen && excavation.IsWorking ? excavation.ActiveTool.kind switch
            {
                ExcavationToolKind.Vacuum => 0.0035f,
                ExcavationToolKind.Drill => 0.007f,
                _ => 0f
            } : 0f;
            cameraOffset = shake * new Vector3(Mathf.Sin(now * 63f), Mathf.Sin(now * 87f), 0f);
            transform.parent.localPosition += cameraOffset;

            // Keep the socket in the same rendered frame as the particles, including when Update restores the grip pose.
            renderedSnail = shown == pump ? snail : null;
            if (renderedSnail != null)
            {
                Transform mouth = renderedSnail.EffectSocket;
                renderedIntake = mouth.position;
                renderedIntakeForward = mouth.forward;
            }

            if (balloon != null)
            {
                bool holding = !hidden && carrier != null && carrier.BalloonCapacityKg > 0f;
                if (balloon.activeSelf != holding)
                    balloon.SetActive(holding);
                if (holding)
                    balloon.transform.localPosition = balloonAnchor + new Vector3(0f, Mathf.Sin(now * 1.7f) * 0.01f, 0f);
            }
        }

        private void SyncCreatureVisual(ExcavationToolKind kind, ref CreatureToolVisual creature, ref GameObject model)
        {
            CreatureModels variants = creatureModels[(int)kind];
            if (variants == null || excavation == null)
                return;
            // A long frame can finish the old stroke before this frame's bite has been posed.
            int level = kind == ExcavationToolKind.Shovel && CrabContact
                ? crabContactLevel
                : excavation.HeldCreatureLevel(variants.Growth);
            level = Mathf.Clamp(level, 1, variants.Levels.Length);
            CreatureToolVisual replacement = variants.Levels[level - 1];
            if (replacement == null)
                replacement = variants.Levels[0];
            if (replacement == creature)
                return;
            if (shown == model)
            {
                StopGrowthPulse();
                replacement.gameObject.SetActive(true);
                replacement.MatchPose(creature);
                model.SetActive(false);
                shown = replacement.gameObject;
            }
            creature = replacement;
            model = replacement.gameObject;
        }

        private CreatureModels ModelFor(CreatureGrowthDefinition growth) =>
            growth != null && contactModels.TryGetValue(growth.id, out var models) ? models : null;

        private void QueueGrowth(CreatureGrowthDefinition growth, int previous, int level)
        {
            if (level > CreatureGrowthDefinition.LastHandLevel)
                return;
            int kind = (int)growth.kind;
            CreatureModels models = ModelFor(growth) ??
                (kind >= 0 && kind < creatureModels.Length ? creatureModels[kind] : null);
            if (models == null)
                return;
            if (models.PendingLevel != previous)
                models.PreviousLevel = previous;
            models.PendingLevel = level;
        }

        private CreatureToolVisual AnimateGrowth()
        {
            CreatureToolVisual starting = null;
            if (shown == shovel || shown == pump || heldContactRig != null && shown == heldContactRig.gameObject)
            {
                CreatureModels models = shown == shovel ? creatureModels[(int)ExcavationToolKind.Shovel] :
                    shown == pump ? creatureModels[(int)ExcavationToolKind.Vacuum] : ModelFor(excavation.ActiveSpecies);
                if (models != null && models.PendingLevel != 0)
                {
                    int level = models.PendingLevel;
                    CreatureToolVisual next = models.Levels[level - 1];
                    if (next == null || excavation.CreatureLevel(models.Growth) != level)
                        models.PendingLevel = 0;
                    // A purchase can arrive after Update chose the old model. Consume it when the replacement is shown.
                    else if (next.gameObject == shown)
                    {
                        models.PendingLevel = 0;
                        StopGrowthPulse();
                        starting = pulsing = next;
                        pulseRestScale = next.transform.localScale;
                        CreatureToolVisual previous = models.Levels[models.PreviousLevel - 1];
                        pulseFrom = previous != null ? Mathf.Clamp(VisualSpan(previous) / VisualSpan(next), 0.35f, 1f) : 1f;
                        pulseStart = Time.time;
                    }
                }
            }
            if (pulsing == null)
                return starting;
            float progress = (Time.time - pulseStart) / GrowthSeconds;
            if (progress >= 1f)
                StopGrowthPulse();
            else
            {
                const float peak = 0.72f;
                float scale = progress <= peak ? Mathf.SmoothStep(pulseFrom, 1.04f, progress / peak) :
                    Mathf.SmoothStep(1.04f, 1f, (progress - peak) / (1f - peak));
                pulsing.transform.localScale = pulseRestScale * scale;
            }
            return starting;

            static float VisualSpan(CreatureToolVisual creature)
            {
                var skin = creature.GetComponentInChildren<SkinnedMeshRenderer>(true);
                return Mathf.Max(0.001f, skin.sharedMesh.bounds.size.magnitude);
            }
        }

        private void StopGrowthPulse()
        {
            if (pulsing != null)
                pulsing.transform.localScale = pulseRestScale;
            pulsing = null;
        }

        private void PoseTool(float now, float digAge, float scanAge, bool showExcavation)
        {
            Vector3 offset = IdleSway(now);
            Vector3 anchor = toolAnchor;
            Quaternion rotation;
            CreatureToolVisual press = heldContactRig != null && shown == heldContactRig.gameObject
                ? heldContactRig : shown == shovel ? crab : null;
            if (press != null)
            {
                float progress = CrabProgress;
                float gesture = showExcavation && CrabContact ? ExcavationTool.ShovelBiteProgress : progress;
                if (press.UsesContactRig && excavation.ActiveSpecies is { } species)
                {
                    int level = CrabContact ? crabContactLevel : excavation.HeldCreatureLevel(species);
                    int points = species.At(level)?.DigPoints ?? 1;
                    float bite = CreatureDigStroke.Bite(species.id, points, field: false);
                    float duration = excavation.Site != null ? excavation.Site.IntervalSeconds(excavation.ActiveTool) : 1f;
                    press.PoseHeldContacts(points, CrabContact ? bite : progress, CrabContact, duration, Time.deltaTime);
                }
                else
                    press.PoseCrab(progress, showExcavation ? excavation.ShovelStarted : double.NegativeInfinity,
                        showExcavation && CrabContact, Time.deltaTime);
                if (character != null && viewCamera != null)
                {
                    const float bite = ExcavationTool.ShovelBiteProgress;
                    float reach = CrabContact ? 1f : Mathf.SmoothStep(0f, 1f, gesture <= bite
                        ? Mathf.InverseLerp(0.18f, bite, gesture) : Mathf.InverseLerp(0.75f, bite, gesture));
                    float lift = 0.052f * Mathf.Sin(Mathf.PI * Mathf.InverseLerp(bite, 0.96f, gesture));
                    HeldDigContact? contact = ContactFor(press);
                    character.Hold(press, viewCamera, CrabContact || HasAim,
                        contact?.DigPoint ?? (excavation != null ? excavation.AimPoint : default), false, reach, lift);
                    AimContactPresentation(press, contact, reach);
                    return;
                }
                anchor += CrabGripOffset;
                ExcavationShovelPose(gesture, out Vector3 stroke, out float pitch);
                offset += new Vector3(-0.24f * stroke.z, 0.55f * stroke.y, 0.60f * stroke.z);
                rotation = Quaternion.Euler(pitch * 0.30f, 0f, 0f) * CrabRest;
            }
            else if (snail != null && shown == pump)
            {
                snail.PoseSnail(SuctionRunning, Time.deltaTime);
                if (character != null && viewCamera != null)
                {
                    bool working = showExcavation && snail.FinishingSuction;
                    HeldDigContact? contact = working && excavation.IsVacuumRunning ? ContactFor(snail) : null;
                    if (contact.HasValue)
                    {
                        suctionPoseContact = contact;
                        suctionContactWeight = Mathf.SmoothStep(0f, 1f, excavation.VacuumReachProgress);
                    }
                    else
                        suctionContactWeight = Mathf.MoveTowards(suctionContactWeight, 0f, Time.deltaTime / 0.16f);

                    character.Hold(snail, viewCamera, HasAim, contact?.DigPoint ?? (excavation != null ? excavation.AimPoint : default),
                        working, 0f);
                    AimContactPresentation(snail, suctionPoseContact, suctionContactWeight);
                    return;
                }
                anchor += SnailGripOffset;
                rotation = SnailRest;
            }
            else if (shown == shovel)
            {
                anchor += new Vector3(-0.035f, 0.015f, 0.023f);
                if (showExcavation)
                {
                    float progress = excavation.ShovelProgress;
                    ExcavationShovelPose(progress, out Vector3 stroke, out float pitch);
                    float scoop = Mathf.Sin(Mathf.PI * Mathf.InverseLerp(ExcavationTool.ShovelBiteProgress, 1f, progress));
                    offset += stroke;
                    offset.x += 0.065f * scoop;
                    rotation = shovelRest * Quaternion.Euler(pitch, 7f * scoop, -12f * scoop);
                }
                else
                {
                    float plunge = Bump(digAge, 0.18f);
                    float scoop = Bump(digAge - 0.12f, 0.4f);
                    offset += new Vector3(0f, -0.09f * plunge + 0.065f * scoop, 0.12f * plunge - 0.055f * scoop);
                    rotation = shovelRest * Quaternion.Euler(24f * plunge - 24f * scoop, 0f, 6f * scoop);
                }
            }
            else if (shown == pump)
            {
                anchor += new Vector3(0.025f, -0.012f, 0.055f);
                if (showExcavation)
                {
                    ExcavationPumpPose(now, out Vector3 vibration, out Quaternion tilt);
                    offset += vibration;
                    rotation = pumpRest * tilt;
                }
                else
                {
                    PumpKick(digAge, out Vector3 kick, out Quaternion recoil);
                    offset += kick;
                    rotation = pumpRest * recoil;
                }
            }
            else if (shown == jet || shown == drill)
            {
                bool drilling = shown == drill;
                anchor += new Vector3(drilling ? 0f : 0.008f, -0.015f, 0.04f);
                load = Mathf.MoveTowards(load, excavation.IsWorking ? 1f : 0f, Time.deltaTime * 7f);
                float pulse = excavation.IsWorking ? Mathf.Sin(now * (drilling ? 105f : 48f)) : 0f;
                offset += new Vector3(drilling ? pulse * 0.012f : 0f, pulse * 0.004f,
                    -(drilling ? 0.023f : 0.065f) * load - (drilling ? 0.019f : 0.009f) * pulse);
                rotation = Quaternion.Euler(3f - 5f * load + pulse, -8f, pulse * 0.8f);
                if (drilling && drillBit != null && excavation.IsWorking)
                    drillBit.Rotate(0f, 0f, 1440f * Time.deltaTime);
            }
            else if (shown == sonar)
            {
                float kick = Bump(scanAge, 0.26f);
                offset += new Vector3(0f, 0.055f * kick, -0.075f * kick);
                rotation = sonarRest * Quaternion.Euler(-12f * kick, 0f, 0f);
                AnimateSonar(scanAge);
            }
            else if (shown == detector)
            {
                offset.x += Mathf.Sin(now * 2.4f) * 0.027f;
                rotation = detectorRest * Quaternion.Euler(1.5f * Mathf.Sin(now * 2f), 4f * Mathf.Sin(now * 2.4f), 0f);
                AnimateDetector(instruments.DetectorStrength);
            }
            else
            {
                bool working = equipment != null && (equipment.Cutting || equipment.MagnetItem != null || equipment.Towed != null);
                float recoil = working ? Mathf.Sin(now * 29f) * 0.007f : 0f;
                offset.z += recoil;
                rotation = Quaternion.Euler((shown == scanner ? -18f : 5f) + 105f * recoil, -8f, 0f);
            }
            shown.transform.SetLocalPositionAndRotation(anchor + offset, rotation);
            if (snail != null && shown == pump && showExcavation && snail.FinishingSuction &&
                excavation.Target != ExcavationTarget.Outside)
                AimSnailFunnel(excavation.AimPoint);
        }

        private bool HasAim => excavation != null && excavation.Target != ExcavationTarget.Outside;

        private void AimContactPresentation(CreatureToolVisual creature, HeldDigContact? contact, float weight)
        {
            if (contact is not HeldDigContact dig || weight <= 0f ||
                AtlanteanPlayerVisual.ResolveDisplayCamera(viewCamera) != viewCamera)
                return;

            Transform body = character.transform;
            if (!creature.transform.IsChildOf(body))
                return;

            // An eye-centred rotation and uniform depth scale keep the grip, hand and creature proportions
            // intact. Only the first-person presentation moves. The player collider and aim ray stay where they are.
            Vector3 eye = viewCamera.transform.position;
            Vector3 resting = creature.EffectSocket.position - eye;
            Vector3 target = dig.WorkPoint(viewCamera, creature.HoldSpan) - eye;
            if (Vector3.Dot(resting, viewCamera.transform.forward) <= viewCamera.nearClipPlane ||
                Vector3.Dot(target, viewCamera.transform.forward) <= viewCamera.nearClipPlane)
                return;

#if UNITY_EDITOR
            posedWorkPoint = eye + target;
#endif
            unprojectedPosition = body.localPosition;
            unprojectedRotation = body.localRotation;
            unprojectedScale = body.localScale;
            Quaternion rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(resting, target), weight);
            projected = true;
            float projectionScale = Mathf.Lerp(1f, target.magnitude / resting.magnitude, weight);
            body.SetPositionAndRotation(eye + rotation * ((body.position - eye) * projectionScale), rotation * body.rotation);
            body.localScale *= projectionScale;

            Vector3 tip = creature.EffectSocket.position;
            Transform view = viewCamera.transform;
            // Keep the feet and the lower tunic in the lower field of view as the hands reach out.
            // Pivot at the established contact so the working end does not slide across the sand.
            float pitch = ContactBodyPitch(tip) * weight;
            Quaternion stance = Quaternion.AngleAxis(pitch, view.right);
            if (creature.IsSnail)
                stance *= Quaternion.AngleAxis(-20f * weight, view.up);
            body.SetPositionAndRotation(tip + stance * (body.position - tip), stance * body.rotation);
            if (creature.IsSnail)
                character.AimMouthAtSand(creature.EffectSocket, dig.DigPoint, weight);

            int viewLayer = LayerMask.NameToLayer("HeldCreatureView");
            if (viewLayer >= 0 && UniversalRenderPipeline.asset != null)
            {
                contactView ??= new HeldContactView(viewCamera, body, viewLayer);
                contactView.Show();
            }

            PositionFill(creatureFill, projectionScale, rotation);
            PositionFill(handFill, projectionScale, rotation);
        }

        private float ContactBodyPitch(Vector3 tip)
        {
            var motion = character.Nerisi;
            Animator rig = character.Rig;
            if (motion == null && (rig == null || !rig.isHuman))
                return 0f;

            Transform left = motion != null ? motion.LeftFoot : rig.GetBoneTransform(HumanBodyBones.LeftFoot);
            Transform right = motion != null ? motion.RightFoot : rig.GetBoneTransform(HumanBodyBones.RightFoot);
            Vector3 pivot = viewCamera.transform.InverseTransformPoint(tip);
            return Mathf.Clamp(Mathf.Max(LowerFoot(left), LowerFoot(right)), 0f, 44f);

            float LowerFoot(Transform foot)
            {
                if (foot == null)
                    return 0f;
                Vector3 screen = viewCamera.WorldToViewportPoint(foot.position);
                float depth = screen.z - pivot.z;
                if (screen.y < 0.20f || depth < 0.045f)
                    return 0f;
                Transform view = viewCamera.transform;
                float height = view.InverseTransformPoint(foot.position).y - pivot.y;
                float framed = view.InverseTransformPoint(viewCamera.ViewportToWorldPoint(new Vector3(0.5f, 0.13f, screen.z))).y -
                    pivot.y;
                return (Mathf.Atan2(height, depth) - Mathf.Atan2(framed, depth)) * Mathf.Rad2Deg;
            }
        }

        private void RestoreContactPresentation()
        {
            if (!projected)
                return;

            Transform body = character.transform;
            body.SetLocalPositionAndRotation(unprojectedPosition, unprojectedRotation);
            body.localScale = unprojectedScale;
            character.RestoreContactMouth();
            RestoreFill(creatureFill);
            RestoreFill(handFill);
            projected = false;
        }

        private void PositionFill(Light fill, float scale, Quaternion rotation)
        {
            if (fill == null)
                return;
            Transform view = viewCamera.transform;
            fill.transform.position = view.position + rotation * (view.TransformVector(BodyFillPosition) * scale);
            fill.range = BodyFillRange * scale;
            fill.intensity = (fill == creatureFill ? BodyCreatureFill : BodyHandFill) * scale * Mathf.Sqrt(scale);
        }

        private void RestoreFill(Light fill)
        {
            if (fill == null)
                return;
            fill.transform.localPosition = BodyFillPosition;
            fill.range = BodyFillRange;
            fill.intensity = fill == creatureFill ? BodyCreatureFill : BodyHandFill;
        }

        private HeldDigContact? ContactFor(CreatureToolVisual creature)
        {
            if (!showExcavation || hidden || wheelOpen)
                return null;

            HeldDigContact? contact = creatureContactFrame == Time.frameCount && creatureContact.Suction == creature.IsSnail
                ? creatureContact
                : excavation.Target == ExcavationTarget.Diggable
                    ? new HeldDigContact(excavation.AimPoint, excavation.AimNormal, creature.IsSnail,
                        excavation.ActiveTool.Reach(excavation.Site.UsesArcadeMasks)) : null;
#if UNITY_EDITOR
            posedContact = contact;
#endif
            return contact;
        }

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            if (posedContact is not HeldDigContact contact || viewCamera == null)
                return;

            CreatureToolVisual creature = contact.Suction ? snail : crab;
            if (creature == null)
                return;

            if (excavation.DebugAimRayHit is Vector3 rayHit)
            {
                Gizmos.color = Color.cyan;
                Gizmos.DrawLine(viewCamera.transform.position, rayHit);
                Gizmos.DrawWireSphere(rayHit, 0.055f);
            }

            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(contact.DigPoint, 0.035f);
            Vector3 tip = creature.EffectSocket.position;
            Vector3 visualContact = posedWorkPoint ?? contact.WorkPoint(viewCamera, creature.HoldSpan);
            Gizmos.color = Color.magenta;
            Gizmos.DrawWireSphere(tip, 0.018f);
            Gizmos.DrawLine(tip, visualContact);
            Gizmos.color = Color.green;
            Gizmos.DrawWireSphere(visualContact, 0.024f);
            Gizmos.DrawLine(visualContact, contact.DigPoint);
        }
#endif

        private void AimSnailFunnel(Vector3 target)
        {
            Transform mouth = snail.EffectSocket;
            Vector3 lip = transform.InverseTransformPoint(mouth.position);
            Vector3 aim = transform.InverseTransformPoint(target);
            if (lip.z <= 0.05f || aim.z <= 0.05f)
                return;

            // Steer the projected mouth axis toward the dig spot while keeping the funnel visible.
            Vector3 axis = transform.InverseTransformDirection(mouth.forward);
            Vector3 projectedAxis = axis - lip * (axis.z / lip.z);
            Vector3 projectedAim = aim * (lip.z / aim.z) - lip;
            float roll = Mathf.Clamp(Vector3.SignedAngle(projectedAxis, projectedAim, Vector3.forward), -12f, 12f);
            shown.transform.localRotation = Quaternion.AngleAxis(roll, Vector3.forward) * shown.transform.localRotation;
        }

        private static void ExcavationShovelPose(float progress, out Vector3 offset, out float pitch)
        {
            const float windupEnd = 0.23f, bite = ExcavationTool.ShovelBiteProgress, liftEnd = 0.72f;
            Vector3 windup = new(0f, 0.08f, -0.13f);
            Vector3 cut = new(0f, -0.16f, 0.2f);
            Vector3 lifted = new(0f, 0.125f, 0.04f);
            if (progress < windupEnd)
                Blend(0f, windupEnd, Vector3.zero, windup, 0f, -25f, out offset, out pitch);
            else if (progress < bite)
                Blend(windupEnd, bite, windup, cut, -25f, 32f, out offset, out pitch);
            else if (progress < liftEnd)
                Blend(bite, liftEnd, cut, lifted, 32f, -29f, out offset, out pitch);
            else
                Blend(liftEnd, 1f, lifted, Vector3.zero, -29f, 0f, out offset, out pitch);

            void Blend(float from, float to, Vector3 a, Vector3 b, float angleA, float angleB,
                out Vector3 position, out float angle)
            {
                float t = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, progress));
                position = Vector3.Lerp(a, b, t);
                angle = Mathf.Lerp(angleA, angleB, t);
            }
        }

        private void ExcavationPumpPose(float time, out Vector3 offset, out Quaternion tilt)
        {
            load = Mathf.MoveTowards(load, excavation.IsSuctionActive ? 1f : 0f, Time.deltaTime * 5f);
            float vibration = Mathf.Sin(time * 70f) * load;
            offset = new Vector3(vibration * 0.012f, vibration * 0.006f, load * 0.033f);
            tilt = Quaternion.Euler(vibration * 2f + 4f * load, 0f, vibration);
            if (vacuumHose != null)
            {
                float radial = 1f + (0.06f + Mathf.Sin(time * 43f) * 0.06f) * load;
                vacuumHose.localScale = new Vector3(radial, radial, 1f);
            }
        }

        internal Vector3 WinchOutlet => winch != null
            ? winch.transform.TransformPoint(new Vector3(0f, 0.097f, 0.265f)) : transform.position;

        internal bool TryGetJetOutlet(out Vector3 position)
        {
            bool visible = jetOutlet != null && jetOutlet.gameObject.activeInHierarchy;
            position = visible ? jetOutlet.position : default;
            return visible;
        }

        internal bool TryGetExcavationIntake(out Vector3 position, out Vector3 forward)
        {
            bool visible = pump != null && pump.activeInHierarchy;
            if (visible && snail != null && snail == renderedSnail)
            {
                position = renderedIntake;
                forward = renderedIntakeForward;
                return true;
            }
            position = !visible ? default : snail != null ? snail.EffectSocket.position : pump.transform.TransformPoint(PumpIntake);
            forward = visible && snail != null ? snail.EffectSocket.forward : default;
            return visible;
        }

        internal bool HasCrab => crab != null;
        internal bool HasSnail => snail != null;

        // Aim the particles at the nozzle's approximate pose when they arrive.
        internal bool TryGetPumpIntake(out Vector3 position)
        {
            if (snail != null)
            {
                if (character != null)
                    return TryGetExcavationIntake(out position, out _);
                position = pump.activeInHierarchy ? snail.EffectSocket.position :
                    transform.TransformPoint(toolAnchor + SnailGripOffset + SnailRest *
                        Vector3.Scale(pump.transform.localScale, pump.transform.InverseTransformPoint(snail.EffectSocket.position)));
                return true;
            }
            const float travelTime = 0.26f;
            PumpKick(travelTime, out Vector3 offset, out Quaternion rotation);
            position = transform.TransformPoint(toolAnchor + IdleSway(Time.time + travelTime) + offset + pumpRest * rotation * PumpIntake);
            return pump != null;
        }

        private static void PumpKick(float age, out Vector3 offset, out Quaternion rotation)
        {
            float kick = Mathf.Exp(-age * 18f);
            float vibration = Mathf.Sin(age * 95f) * Mathf.Clamp01(1f - age / 0.29f);
            offset = new Vector3(vibration * 0.007f, kick * 0.018f, -kick * 0.09f + vibration * 0.01f);
            rotation = Quaternion.Euler(-9f * kick, vibration * 2f, vibration * 2.5f);
        }

        private static Vector3 IdleSway(float t) => new(Mathf.Sin(t * 1.3f) * 0.01f, Mathf.Sin(t * 2.1f) * 0.008f, 0f);
        private static float Bump(float age, float duration) => Mathf.Sin(Mathf.PI * Mathf.Clamp01(age / duration));
        private static Quaternion RestRotation(GameObject model) => model != null ? model.transform.localRotation : Quaternion.identity;

        internal static bool UsesPump(PlayerInventory digger, OperationEconomy economy) =>
            digger != null && digger.Content != null && digger.Content.UpgradeValue(economy, UpgradeStat.DigPower, 1f) > 1f;

        private void SetUpDisplays()
        {
            Material sonarMaterial = FindScreen(sonar, "Visual_ScreenBlue", out sonarScreen, out sonarSlot);
            Material detectorMaterial = FindScreen(detector, "Visual_ScreenOrange", out detectorScreen, out detectorSlot);
            if (sonarMaterial == null && detectorMaterial == null)
                return;

            displayQuad = new Mesh { name = "Instrument Display Quad" };
            displayQuad.vertices = new[] { new Vector3(-0.5f, 0f, -0.5f), new Vector3(-0.5f, 0f, 0.5f),
                new Vector3(0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, -0.5f) };
            displayQuad.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            displayQuad.RecalculateNormals();
            if (sonarMaterial != null)
            {
                sweep = DisplayPart("Sweep", sonar.transform, sonarMaterial, new Vector3(0.003f, 1f, 0.044f),
                    new Color(0.22f, 1.3f, 1.6f));
                contact = DisplayPart("Contact", sonar.transform, sonarMaterial, new Vector3(0.009f, 1f, 0.009f),
                    new Color(1.8f, 1.3f, 0.42f));
                contact.gameObject.SetActive(false);
            }
            if (detectorMaterial != null)
                needle = DisplayPart("Needle", detector.transform, detectorMaterial, new Vector3(0.0035f, 1f, 0.023f),
                    new Color(1.65f, 0.95f, 0.26f));
        }

        private static Material FindScreen(GameObject model, string materialName, out Renderer screen, out int slot)
        {
            screen = model != null ? model.GetComponent<Renderer>() : null;
            slot = -1;
            if (screen == null)
                return null;
            Material[] materials = screen.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
            {
                if (materials[i] == null || materials[i].name != materialName)
                    continue;
                slot = i;
                return materials[i];
            }
            return null;
        }

        private Transform DisplayPart(string name, Transform parent, Material material, Vector3 scale, Color color)
        {
            var part = new GameObject(name);
            part.transform.SetParent(parent, false);
            part.transform.localScale = scale;
            part.AddComponent<MeshFilter>().sharedMesh = displayQuad;
            var renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            SetDisplayColor(renderer, -1, color, color);
            return part.transform;
        }

        private void AnimateSonar(float age)
        {
            if (sweep == null)
                return;
            float flash = Mathf.Exp(-age * 7f);
            SetDisplayColor(sonarScreen, sonarSlot, new Color(0.035f, 0.14f, 0.2f),
                new Color(0.08f, 0.32f, 0.57f) * (1f + 2.4f * flash));
            Quaternion heading = Quaternion.Euler(0f, age * 390f, 0f);
            sweep.SetLocalPositionAndRotation(SonarScreen + heading * (Vector3.forward * 0.022f), heading);
            float blink = Mathf.Repeat(age * 3.8f, 1f);
            float size = Mathf.Lerp(0.0035f, 0.01f, 1f - blink * blink);
            contact.localScale = new Vector3(size, 1f, size);
        }

        private void AnimateDetector(float strength)
        {
            if (needle == null)
                return;
            Color dim = new(0.25f, 0.09f, 0.025f);
            Color bright = new(1.15f, 0.54f, 0.08f);
            SetDisplayColor(detectorScreen, detectorSlot, dim, Color.Lerp(dim, bright, strength));
            Quaternion angle = Quaternion.Euler(0f, Mathf.Lerp(-53f, 53f, strength), 0f);
            needle.SetLocalPositionAndRotation(DetectorPivot + angle * (Vector3.forward * 0.0115f), angle);
        }

        private void SetDisplayColor(Renderer renderer, int slot, Color surface, Color emission)
        {
            if (slot >= 0)
                renderer.GetPropertyBlock(block, slot);
            else
                renderer.GetPropertyBlock(block);
            block.SetColor(BaseColor, surface);
            block.SetColor(EmissionColor, emission);
            if (slot >= 0)
                renderer.SetPropertyBlock(block, slot);
            else
                renderer.SetPropertyBlock(block);
        }

        private void OnDestroy()
        {
            if (displayQuad != null)
                Destroy(displayQuad);
        }
    }
}
