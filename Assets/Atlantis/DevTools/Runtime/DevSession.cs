using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Atlantis.Core;
using Atlantis.Persistence;
using Atlantis.Player;
using UnityEngine;
using UnityEngine.SceneManagement;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Atlantis.DevTools.Tests.PlayMode")]
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Atlantis.DevTools.Tests.EditMode")]

namespace Atlantis.DevTools
{
    internal sealed partial class DevSession
    {
        private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");
        private const float RideMeasurementSeconds = 10f;
        private readonly Scene scene;
        private readonly PlayerInventory inventory;
        private readonly PlayerVitals vitals;
        private readonly PlayerSwimController swim;
        private readonly ExcavationTool excavation;
        private readonly Camera camera;
        private readonly SalvageWorld world;
        private readonly SaveManager save;
        private readonly BoatSedimentProcessor processor;
        private readonly ExcavationSite[] sites;
        private readonly RefillZone camp;
        private readonly BuriedExcavationObject hoard;
        private readonly bool automation;
        private readonly Func<AsyncOperation> reloadScene;
        private bool switchingScene;
        private bool companionCapturePose;
        private (CreatureCompanion Actor, double EndsAt, double LitresBefore, bool Saturated)? rideMeasurement;

        internal DevSession(PlayerInputReader input, bool automation = false, Func<AsyncOperation> reloadScene = null)
        {
            Input = input;
            this.automation = automation;
            this.reloadScene = reloadScene ?? ReloadScene;
            scene = Input.gameObject.scene;
            inventory = Input.GetComponent<PlayerInventory>();
            vitals = Input.GetComponent<PlayerVitals>();
            swim = Input.GetComponent<PlayerSwimController>();
            excavation = Input.GetComponent<ExcavationTool>();
            camera = Input.GetComponentInChildren<Camera>();
            world = SalvageWorld.Find(scene);
            save = InScene<SaveManager>().FirstOrDefault();
            processor = InScene<BoatSedimentProcessor>().FirstOrDefault();
            sites = InScene<ExcavationSite>().Where(site => site.isActiveAndEnabled).ToArray();
            camp = InScene<RefillZone>().FirstOrDefault(zone => zone.isActiveAndEnabled && zone.IsCamp);
            hoard = InScene<BuriedExcavationObject>()
                .FirstOrDefault(item => item.GetComponent<SalvageObject>().SalvageId == DeepHoard);
            RegisterCommands();
        }

        internal PlayerInputReader Input { get; }
        internal bool Enabled => !switchingScene && save != null &&
            (automation ? save.CanUseDeveloperAutomation : save.CanUseDeveloperMode) &&
            inventory != null && inventory.Content != null;
        internal bool CanStartAutomation => automation && Enabled && save.ValidateDeveloperAutomationRoot();
        internal AsyncOperation ReloadOperation { get; private set; }
        internal string SaveRoot => save != null ? save.ResolvedSaveRoot : null;
        internal bool IsIsolated => save != null && save.IsIsolatedSaveRoot;
        internal string Amount { get; set; } = "1000";
        internal long Balance => world?.Economy.Balance ?? 0;
        internal string BalanceText => Balance.ToString("N0", Turkish);
        internal string Message { get; private set; }
        internal bool IsMeasuringRide => rideMeasurement.HasValue;
        internal DevResult? RideMeasurementResult { get; private set; }
        internal bool HasSwim => swim != null;
        internal float Speed => swim != null ? swim.DeveloperSpeedMultiplier : 1f;
        internal void SetSpeed(float speed)
        {
            if (Enabled && swim != null)
                swim.DeveloperSpeedMultiplier = Mathf.Clamp(speed, 0.5f, 5f);
        }

        internal void RestorePlayer()
        {
            if (rideMeasurement is { } sample && sample.Actor != null)
                sample.Actor.CancelDeveloperAutoDrive(sample.EndsAt);
            rideMeasurement = null;
            if (vitals != null)
                vitals.DeveloperUnlimitedOxygen = vitals.DeveloperPressureImmunity = vitals.DeveloperImmortality = false;
            if (excavation != null && excavation.Stock != null)
                excavation.Stock.DeveloperUnlimitedCapacity = false;
            if (swim != null)
            {
                swim.DeveloperSpeedMultiplier = 1f;
                swim.SetDeveloperNoclip(false);
            }
        }

        private DevResult StartRideMeasurement(CreatureCompanion actor)
        {
            if (actor is not { IsRidden: true })
                return DevResult.Failed("Önce canlıya bin");
            if (IsMeasuringRide)
                return DevResult.Failed("Kazı ölçümü sürüyor");

            actor.DeveloperAutoDrive(RideMeasurementSeconds);
            rideMeasurement = (actor, actor.DeveloperAutoDriveUntil, actor.Stock.DeveloperDugLitres, actor.Stock.Free == 0);
            RideMeasurementResult = null;
            Input.CloseMenu(PlayerMenu.Developer);
            const string started = "10 sn kazı ölçümü başladı";
            inventory.Report(started);
            return DevResult.Ok(started);
        }

        internal void UpdateRideMeasurement()
        {
            if (rideMeasurement is not { } sample)
                return;
            CreatureCompanion actor = sample.Actor;
            bool cancelled = !Enabled || actor == null || !actor.IsRidden || Input.HasMenu || Input.WheelCapturesInput ||
                actor.DeveloperAutoDriveUntil != sample.EndsAt;
            if (!cancelled)
            {
                sample.Saturated |= actor.DeveloperRideSaturated || actor.Stock.Free == 0;
                if (Time.timeAsDouble < sample.EndsAt)
                {
                    rideMeasurement = sample;
                    return;
                }
            }

            rideMeasurement = null;
            if (actor != null)
                actor.CancelDeveloperAutoDrive(sample.EndsAt);
            if (cancelled)
                RideMeasurementResult = DevResult.Failed("Kazı ölçümü yarıda kesildi");
            else
            {
                SedimentStock stock = actor.Stock;
                double litres = stock.DeveloperDugLitres - sample.LitresBefore;
                double rate = litres / RideMeasurementSeconds;
                string fill = sample.Saturated ? "doygun" : FillEstimates(stock, 1000, rate);
                RideMeasurementResult = DevResult.Ok($"{actor.Growth.displayName} · 10 sn: {litres:0.0} L · {rate:0.0} L/sn · {fill}");
            }

            Message = RideMeasurementResult.Value.Message;
            if (inventory != null)
                inventory.Report(Message);
        }

        private GameContent Content => inventory != null ? inventory.Content : null;
        private OperationEconomy Economy => world != null ? world.Economy : null;
        private bool HasEconomy => Economy != null;
        private SedimentStock Stock => excavation != null ? excavation.Stock : null;
        private IEnumerable<T> InScene<T>() where T : Component =>
            UnityEngine.Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(item => item.gameObject.scene == scene);

        private bool CanAddAmount(out int amount) =>
            int.TryParse(Amount, NumberStyles.None, CultureInfo.InvariantCulture, out amount) && amount > 0;

        private DevResult AddMoney(int amount) =>
            Economy == null ? DevResult.Failed("Bu sahnede ekonomi yok") :
            Economy.AdjustDeveloperBalance(amount)
                ? DevResult.Ok($"Eklendi · {amount.ToString("N0", Turkish)} · Bakiye {BalanceText}")
                : DevResult.Failed("Geçersiz tutar veya bakiye sınırı");

        private string ClearMoney()
        {
            Economy.ClearDeveloperBalance();
            return "Bakiye sıfırlandı";
        }

        private bool SetUpgrade(EquipmentUpgradeDefinition upgrade, int level)
        {
            if (upgrade == null || upgrade.At(level) == null ||
                !Economy.SetDeveloperLevel(upgrade.id, level, upgrade.MaxLevel))
                return false;
            if (level >= 2 && upgrade.grantsItem != null)
                inventory.State.Equipment.Add(upgrade.grantsItem.id);
            return true;
        }

        private string UnlockEquipment()
        {
            foreach (var upgrade in Content.upgrades ?? Array.Empty<EquipmentUpgradeDefinition>())
                if (upgrade != null && (upgrade.grantsItem != null ||
                    upgrade.stat is UpgradeStat.EquipmentItem or UpgradeStat.Vacuum))
                    SetUpgrade(upgrade, Math.Max(Economy.Level(upgrade.id), 2));

            foreach (var growth in Content.creatureGrowth ?? Array.Empty<CreatureGrowthDefinition>())
                if (growth != null && !growth.IsOwned(Economy))
                    SetUpgrade(growth.ownership, CreatureGrowthDefinition.OwnershipLevel);

            foreach (var recipe in Content.recipes ?? Array.Empty<RecipeDefinition>())
                if (recipe != null && recipe.output != null)
                    inventory.GrantDeveloperRecipe(recipe);
            return "Ekipmanlar açıldı";
        }

        private string MaxUpgrades()
        {
            foreach (var upgrade in Content.upgrades ?? Array.Empty<EquipmentUpgradeDefinition>())
            {
                if (upgrade == null)
                    continue;
                int previous = Economy.Level(upgrade.id);
                if (SetUpgrade(upgrade, upgrade.MaxLevel) && previous < upgrade.MaxLevel)
                    BoatTerminal.MarkUpgradeGoal(world, EconomyResult.Success);
            }
            return "Yükseltmeler en yüksek seviyede";
        }

        private DevResult UnlockCreature(CreatureGrowthDefinition growth)
        {
            if (!HasEconomy)
                return DevResult.Failed("Bu sahnede ekonomi yok");
            if (growth.IsOwned(Economy))
                return DevResult.Ok($"{growth.displayName} zaten açık");
            return SetUpgrade(growth.ownership, CreatureGrowthDefinition.OwnershipLevel)
                ? DevResult.Ok($"{growth.displayName} açıldı") : DevResult.Failed("Sahiplik seviyesi bulunamadı");
        }

        private DevResult SetCreatureLevel(CreatureGrowthDefinition growth, int level)
        {
            if (!OwnsCreature(growth))
                return DevResult.Failed($"Önce {growth.displayName} açılmalı");
            int previous = Economy.Level(growth.id);
            var companion = excavation?.ExistingCompanions?.Get(growth.id);
            var target = growth.At(level);
            if (level < CreatureGrowthDefinition.CommandLevel)
            {
                if (companion is { IsHeld: false })
                    return DevResult.Failed("Önce canlıyı topla");
                if (companion?.Stock.Grams > 0)
                    return DevResult.Failed("Önce canlının tortusunu boşalt");
            }
            if (target == null)
                return DevResult.Failed("Canlı seviyesi değiştirilemedi");
            if (level < previous && companion?.Stock.Grams > target.CompanionCapacityGrams)
                return DevResult.Failed("Tortu, hedef seviyenin deposuna sığmıyor");
            if (!Economy.SetDeveloperLevel(growth.id, level, growth.MaxLevel))
                return DevResult.Failed("Canlı seviyesi değiştirilemedi");
            if (level > previous && excavation != null)
                excavation.NotifyCreatureGrowth(growth, previous, level);
            return DevResult.Ok($"{growth.displayName} · Sv {level}");
        }

        internal void StartCapture(string[] args)
        {
            if (Array.IndexOf(args, DevLaunchOptions.WhaleCaptureArgument) >= 0)
            {
                StartWhaleCapture(args);
                return;
            }
            if (Array.IndexOf(args, DevLaunchOptions.ShipCaptureArgument) >= 0)
            {
                StartShipCapture(args);
                return;
            }
            if (Array.IndexOf(args, DevLaunchOptions.DiggerCaptureArgument) >= 0)
            {
                StartDiggerCapture(args);
                return;
            }
            // A successful lookAt already sets the camera for this capture.
            if (companionCapturePose)
                args = Array.FindAll(args, arg => arg != "-atlantisCaptureFixed");
            save.StartDeveloperPanelCapture(args, excavation != null ? excavation.HomeSite : null);
        }

        private DevResult ReloadWorld()
        {
#if UNITY_EDITOR
            if (string.IsNullOrEmpty(scene.path))
                return DevResult.Failed("Sahnenin asset yolu yok");
#else
            if (scene.buildIndex < 0 || !Application.CanStreamedLevelBeLoaded(scene.buildIndex))
                return DevResult.Failed("Sahne build listesinde yok");
#endif
            switchingScene = true;
            ReloadOperation = save.ResetDeveloperWorld(reloadScene);
            switchingScene = ReloadOperation != null;
            return switchingScene ? DevResult.Ok("Test kaydı sıfırlandı") :
                DevResult.Failed("Test kaydı sıfırlanamadı");
        }

        private AsyncOperation ReloadScene()
        {
#if UNITY_EDITOR
            return EditorSceneManager.LoadSceneAsyncInPlayMode(scene.path, new LoadSceneParameters(LoadSceneMode.Single));
#else
            return SceneManager.LoadSceneAsync(scene.buildIndex);
#endif
        }

        private string ChangeScene(string name, bool arriveAtBoat = false)
        {
            if (!Application.CanStreamedLevelBeLoaded(name))
                return "Sahne build listesinde yok";
            if (!automation && !save.SaveDeveloperWorld())
                return "Sahne değişmeden önce kayıt yazılamadı";
            switchingScene = true;
            AsyncOperation load = SceneManager.LoadSceneAsync(name);
            if (arriveAtBoat)
                DeveloperMode.ArriveAtBoatAfter(load);
            return "Sahne yükleniyor";
        }
    }
}
