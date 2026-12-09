using System;
using System.Collections.Generic;
using Atlantis.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Atlantis.Player
{
    [RequireComponent(typeof(ExcavationTool))]
    public sealed class CreatureCompanionCommands : MonoBehaviour
    {
        private static readonly string[] Labels = { "Takip et", "Burayı kaz", "Bekle", "Geri çağır", "Topla", "Tortuyu al" };
        private readonly Dictionary<ExcavationToolKind, CreatureCompanion> companions = new();
        private PlayerInventory inventory;
        private PlayerInteractor interactor;
        private PlayerInputReader input;
        private PlayerVitals vitals;
        private WorldBoundary boundary;
        private CreatureGrowthDefinition selected;
        private string feedback;
        private int previousSpeciesDirection;
        private OperationEconomy economy;

        public ExcavationTool Tool { get; private set; }
        public CreatureCompanion Mounted { get; internal set; }
        internal WorldBoundary Boundary => boundary;
        public int ActiveCount
        {
            get
            {
                int count = 0;
                foreach (var companion in companions.Values)
                    if (!companion.IsHeld)
                        count++;
                return count;
            }
        }

        private void Awake()
        {
            Tool = GetComponent<ExcavationTool>();
            inventory = GetComponent<PlayerInventory>();
            interactor = GetComponent<PlayerInteractor>();
            input = GetComponent<PlayerInputReader>();
            vitals = GetComponent<PlayerVitals>();
            boundary = GetComponent<WorldBoundary>();
        }

        public bool CanCommand(CreatureGrowthDefinition growth) =>
            growth != null && (growth.kind is ExcavationToolKind.Shovel or ExcavationToolKind.Vacuum) &&
            growth.IsOwned(Tool.Economy) && Tool.CreatureLevel(growth) >= CreatureGrowthDefinition.CommandLevel &&
            growth.At(Tool.CreatureLevel(growth)) is { commandable: true, walkSpeed: > 0f, digInterval: > 0f,
                companionCapacityLitres: > 0 };

        private void OnEnable()
        {
            economy = Tool.Economy;
            if (economy != null)
                economy.Changed += RefreshLevels;
        }

        private void RefreshLevels()
        {
            foreach (var companion in companions.Values)
                companion.RefreshLevel();
        }

        public CreatureCompanion Get(ExcavationToolKind kind) => companions.TryGetValue(kind, out var actor) ? actor : null;
        internal bool IsDeployed(ExcavationToolKind kind) => Get(kind) is { IsHeld: false };

        private CreatureCompanion GetOrCreate(CreatureGrowthDefinition growth)
        {
            if (companions.TryGetValue(growth.kind, out var companion))
                return companion;
            var root = new GameObject(growth.displayName + " · Sahada");
            SceneManager.MoveGameObjectToScene(root, gameObject.scene);
            companion = root.AddComponent<CreatureCompanion>();
            companion.Initialize(this, growth);
            companions.Add(growth.kind, companion);
            return companion;
        }

        public bool TryDeploy(CreatureGrowthDefinition growth, out string message) =>
            TryOrder(growth, CompanionOrder.Follow, out message, deployOnly: true);

        public bool TryOrder(CreatureGrowthDefinition growth, CompanionOrder order, out string message) =>
            TryOrder(growth, order, out message, deployOnly: false);

#if UNITY_EDITOR || ATLANTIS_DEV
        internal bool TryDigAhead(CreatureGrowthDefinition growth, out string message)
        {
            Vector3 ahead = transform.position + transform.forward * 3f + Vector3.up * 2f;
            if (Physics.Raycast(ahead, Vector3.down, out var hit, 120f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                return TryOrder(growth, CompanionOrder.Dig, out message, deployOnly: false, groundProbe: hit);

            message = "3 m ileride kazılabilir zemin bulunamadı";
            return false;
        }
#endif

        private bool TryOrder(CreatureGrowthDefinition growth, CompanionOrder order, out string message,
            bool deployOnly, RaycastHit? groundProbe = null)
        {
            if (!CanCommand(growth))
            {
                message = "Canlı komutları Sv 4'te açılır";
                return false;
            }
            if (vitals != null && vitals.Vitals?.IsDead == true)
            {
                message = "Şu anda komut verilemiyor";
                return false;
            }

            var companion = GetOrCreate(growth);
            companion.RefreshLevel();
            if (companion.Tool == null)
            {
                message = "Canlının kazı aracı hazır değil";
                return false;
            }
            bool held = companion.IsHeld;
            bool ridden = companion == Mounted;
            bool inRange = !held && (ridden || InPickupRange(companion));
            if (!CompanionOrders.TryResolve(ridden ? CompanionState.Waiting : companion.State, order, inRange, out _))
            {
                message = "Canlı elinde";
                return false;
            }
            int active = ActiveCount;
            if ((held || deployOnly) && !CompanionCapacity.CanDeploy(active))
            {
                message = $"Aktif canlı kapasitesi dolu · {active}/{CompanionCapacity.Current}";
                return false;
            }
            if (deployOnly && !held)
            {
                message = "Canlı zaten sahada";
                return false;
            }
            // Validate a dig target before dismounting so a refused order leaves the rider seated.
            ExcavationSite site = null;
            Vector3 point = default;
            if (order == CompanionOrder.Dig)
            {
                ExcavationTarget target = groundProbe.HasValue
                    ? Tool.DescribeCompanionGround(groundProbe.Value, companion.Tool, companion.Stock, out site, out point)
                    : Tool.DescribeCompanionAim(companion.Tool, companion.Stock, out site, out point);
                if (target != ExcavationTarget.Diggable)
                {
                    message = groundProbe.HasValue ? $"3 m ileride · {Tool.TargetHint(target)}" : Tool.TargetHint(target);
                    return false;
                }
            }

            if (ridden && !companion.TryDismount(force: order is CompanionOrder.PickUp or CompanionOrder.Recall))
            {
                message = "Burada inilemez";
                return false;
            }

            if (held && !companion.HasWorldVisual)
            {
                message = $"Sv {Tool.CreatureLevel(growth)} saha modeli hazır değil";
                return false;
            }
            if (held && !companion.TryPlace())
            {
                message = "Canlıyı bırakmak için uygun zemin yok";
                return false;
            }

            companion.Issue(order, site, point, inRange);
            message = order == CompanionOrder.PickUp && !inRange
                ? "Canlı geri çağrıldı · Toplamak için yaklaş" : companion.Summary;
            return true;
        }

        internal bool InPickupRange(CreatureCompanion companion) =>
            interactor != null && (Mounted != null
                ? interactor.IsInRange(companion.Interaction, transform.position)
                : interactor.IsInRange(companion.Interaction));

        internal bool CanTransfer(CreatureCompanion companion, PlayerInventory actor, bool fromMenu) =>
            actor != null && actor == inventory && input != null &&
            (!input.HasMenu || fromMenu && input.Menu == PlayerMenu.CreatureCommands) &&
            !input.WheelCapturesInput && vitals?.Vitals?.IsDead != true &&
            (companion == Mounted || InPickupRange(companion)) && Tool.Stock != null;

        public bool TryTakeSediment(CreatureGrowthDefinition growth, out string message)
        {
            var companion = growth != null ? Get(growth.kind) : null;
            if (companion == null || companion.IsHeld || !CanTransfer(companion, inventory, fromMenu: true))
            {
                message = "Tortuyu almak için canlıya yaklaş";
                return false;
            }
            message = companion.TransferSediment(inventory);
            return true;
        }

        internal bool IsGround(Collider collider) => collider.gameObject.scene == gameObject.scene &&
            (EquipmentPlayground.IsGround(collider) || (boundary != null ? boundary.IsSeabed(collider) :
                collider is TerrainCollider || ExcavationSite.OwnerOf(collider) != null));

        internal long ResetPracticeSediment(ExcavationSite patch)
        {
            long removed = 0;
            foreach (var companion in companions.Values)
            {
                companion.CancelPracticeDig(patch);
                removed += companion.Stock.RemoveCarriedRegion(patch.State.RegionId);
            }
            return removed;
        }

        internal void Report(string message) => inventory?.Report(message);

        public bool OpenMenu()
        {
            if (vitals?.Vitals?.IsDead == true)
                return false;
            var content = inventory != null ? inventory.Content : null;
            if (content == null)
                return false;
            var crab = content.FindGrowth(ExcavationToolKind.Shovel);
            var snail = content.FindGrowth(ExcavationToolKind.Vacuum);
            if (!CanCommand(crab) && !CanCommand(snail))
            {
                Report("Canlı komutları Sv 4'te açılır");
                return false;
            }
            var active = Tool.ActiveTool;
            selected = Mounted != null ? Mounted.Growth : active != null && active.kind == ExcavationToolKind.Vacuum && CanCommand(snail)
                ? snail : CanCommand(crab) ? crab : snail;
            feedback = null;
            previousSpeciesDirection = input.CreatureMenuSpeciesDirection;
            return input.TryOpenMenu(PlayerMenu.CreatureCommands, Labels.Length, SelectOrder);
        }

        private void SelectOrder(int row)
        {
            bool accepted = row == Labels.Length - 1
                ? TryTakeSediment(selected, out string message)
                : TryOrder(selected, (CompanionOrder)row, out message);
            Report(message);
            if (accepted)
                input.CloseMenu(PlayerMenu.CreatureCommands);
            else
                feedback = message;
        }

        private void Update()
        {
            if (input.Menu == PlayerMenu.CreatureCommands)
            {
                int direction = input.CreatureMenuSpeciesDirection;
                if (direction != 0 && direction != previousSpeciesDirection)
                {
                    var kind = direction < 0 ? ExcavationToolKind.Shovel : ExcavationToolKind.Vacuum;
                    var growth = inventory.Content.FindGrowth(kind);
                    if (CanCommand(growth))
                        SelectSpecies(growth);
                }
                previousSpeciesDirection = direction;
            }

            foreach (var companion in companions.Values)
                if (!companion.IsHeld && (!CanCommand(companion.Growth) || vitals?.Vitals?.IsDead == true))
                    companion.Hold();
        }

        private void OnGUI()
        {
            if (input == null)
                return;
            if (Mounted != null && !input.HasMenu)
            {
                // Bottom right: the centre keeps the interaction prompt and messages; the creature panel shows the state.
                float hintWidth = Mathf.Min(470f, Screen.width - 16f);
                GUILayout.BeginArea(new Rect(Screen.width - hintWidth - 12f, Screen.height - 44f, hintWidth, 34f), GUI.skin.box);
                GUILayout.Label($"WASD sür · Sol tık {Mounted.WorkVerb} · Space kenara sıçra · E in · G komut");
                GUILayout.EndArea();
            }
            if (input.Menu != PlayerMenu.CreatureCommands)
                return;
            var content = inventory.Content;
            var crab = content.FindGrowth(ExcavationToolKind.Shovel);
            var snail = content.FindGrowth(ExcavationToolKind.Vacuum);
            float width = Mathf.Min(360f, Screen.width - 24f);
            GUILayout.BeginArea(new Rect((Screen.width - width) * 0.5f, Mathf.Max(8f, Screen.height * 0.26f),
                width, Mathf.Min(350f, Screen.height * 0.73f)), GUI.skin.box);
            GUILayout.BeginHorizontal();
            DrawSpecies(crab, "Kazıcı Yengeç");
            DrawSpecies(snail, "Emici Salyangoz");
            GUILayout.EndHorizontal();
            var companion = Get(selected.kind);
            GUILayout.Label(companion != null ? companion.Summary : "Yanında");
            bool held = companion == null || companion.IsHeld;
            for (int i = 0; i < Labels.Length; i++)
            {
                GUI.enabled = CanCommand(selected) && (!held || i < 2);
                string label = held ? i == 0 ? "Bırak ve takip et" : i == 1 ? "Bırak ve kaz" : Labels[i] : Labels[i];
                if (GUILayout.Button((input.SelectedRow == i ? "› " : "") + label))
                    SelectOrder(i);
            }
            GUI.enabled = true;
            if (!string.IsNullOrEmpty(feedback))
                GUILayout.Label(feedback);
            GUILayout.EndArea();
        }

        private void DrawSpecies(CreatureGrowthDefinition growth, string label)
        {
            GUI.enabled = CanCommand(growth);
            if (GUILayout.Button(growth == selected ? $"[{label}]" : label))
                SelectSpecies(growth);
            GUI.enabled = true;
        }

        private void SelectSpecies(CreatureGrowthDefinition growth)
        {
            selected = growth;
            feedback = null;
        }

        public CompanionSedimentSaveData[] CaptureSediment()
        {
            var result = new List<CompanionSedimentSaveData>();
            foreach (var companion in companions.Values)
                if (companion.Stock.Grams > 0)
                    result.Add(new CompanionSedimentSaveData { creatureId = companion.Growth.id,
                        grams = companion.Stock.Grams, regions = companion.Stock.CaptureRegions() });
            result.Sort((left, right) => StringComparer.Ordinal.Compare(left.creatureId, right.creatureId));
            return result.Count > 0 ? result.ToArray() : null;
        }

        public void RestoreSediment(CompanionSedimentSaveData[] saved)
        {
            foreach (var companion in companions.Values)
            {
                companion.Hold();
                companion.Stock.Restore(0, 0);
                companion.RefreshLevel();
            }
            foreach (var entry in saved ?? Array.Empty<CompanionSedimentSaveData>())
            {
                foreach (var growth in inventory.Content.creatureGrowth)
                    if (growth != null && growth.id == entry.creatureId)
                        GetOrCreate(growth).Stock.Restore(entry.grams, 0, carriedRegions: entry.regions);
            }
        }

#if UNITY_EDITOR || ATLANTIS_DEV
        internal CreatureCompanion DeveloperCompanion(CreatureGrowthDefinition growth) =>
            CanCommand(growth) ? GetOrCreate(growth) : null;
#endif

        private void OnDisable()
        {
            if (economy != null)
                economy.Changed -= RefreshLevels;
            input?.CloseMenu(PlayerMenu.CreatureCommands);
            foreach (var companion in companions.Values)
                if (companion != null)
                    companion.Hold();
        }

        private void OnDestroy()
        {
            foreach (var companion in companions.Values)
                if (companion != null)
                    Destroy(companion.gameObject);
        }
    }
}
