using System;
using System.Collections.Generic;
using Atlantis.Player;
using Atlantis.Core;
using UnityEngine;

namespace Atlantis.DevTools
{
    internal enum DevTab { Economy, Creatures, Player, World, Save }

    internal readonly struct DevResult
    {
        internal DevResult(bool success, string message)
        {
            Success = success;
            Message = message;
        }

        internal bool Success { get; }
        internal string Message { get; }
        internal static DevResult Ok(string message) => new(true, message);
        internal static DevResult Failed(string message) => new(false, message);
    }

    internal sealed class DevCommand
    {
        internal DevCommand(DevTab category, string label, Func<DevResult> action, Func<bool> enabled,
            Func<bool> confirm, bool saves, string automationId)
        {
            Category = category;
            Label = label;
            Action = action;
            Enabled = enabled;
            Confirm = confirm;
            Saves = saves;
            AutomationId = automationId;
        }

        internal DevTab Category { get; }
        internal string Label { get; }
        internal Func<DevResult> Action { get; }
        internal Func<bool> Enabled { get; }
        internal Func<bool> Confirm { get; }
        internal bool Saves { get; }
        internal string AutomationId { get; }
        internal string Group { get; set; }
    }

    internal sealed class DevToggle
    {
        internal DevToggle(string label, Func<bool> read, Action<bool> write, Func<bool> enabled)
        {
            Label = label;
            Read = read;
            Write = write;
            Enabled = enabled;
        }

        internal string Label { get; }
        internal Func<bool> Read { get; }
        internal Action<bool> Write { get; }
        internal Func<bool> Enabled { get; }
    }

    internal sealed partial class DevSession
    {
        internal static IReadOnlyList<(DevTab Tab, string Label)> Tabs { get; } = new[]
        {
            (DevTab.Economy, "Ekonomi"), (DevTab.Creatures, "Canlılar"), (DevTab.Player, "Oyuncu"),
            (DevTab.World, "Dünya"), (DevTab.Save, "Kayıt")
        };

        private readonly List<DevCommand> commands = new();
        private readonly List<DevToggle> toggles = new();
        private bool unlimitedSprint;
        internal IReadOnlyList<DevCommand> Commands => commands;
        internal IReadOnlyList<DevToggle> Toggles => toggles;

        private DevCommand Register(DevTab tab, string label, Func<string> action,
            Func<bool> enabled = null, Func<bool> confirm = null, bool saves = true) =>
            RegisterResult(tab, label, () => DevResult.Ok(action()), enabled, confirm, saves);

        private DevCommand RegisterResult(DevTab tab, string label, Func<DevResult> action,
            Func<bool> enabled = null, Func<bool> confirm = null, bool saves = true, string automationId = null)
        {
            var command = new DevCommand(tab, label, action, enabled, confirm, saves, automationId);
            commands.Add(command);
            return command;
        }

        internal bool CanRun(DevCommand command) => Enabled && (!automation || command.Category != DevTab.Save) &&
            (command.Enabled?.Invoke() ?? true);

        internal bool TryRun(DevCommand command, bool confirmed = false)
        {
            if (!CanRun(command) || (command.Confirm?.Invoke() == true && !confirmed))
                return false;
            return Run(command).Success;
        }

        internal DevResult RunAutomation(string id)
        {
            if (!CanStartAutomation)
                return DevResult.Failed("a valid isolated -atlantisSaveRoot is required");
            DevCommand command = commands.Find(candidate => candidate.AutomationId != null && candidate.AutomationId == id);
            const string whalePrefix = "fleet.whales.";
            if (command == null && id?.StartsWith(whalePrefix, StringComparison.Ordinal) == true &&
                int.TryParse(id.Substring(whalePrefix.Length), out int count) && count > 0)
                command = AutoWhalesCommand(count);
            const string mixedPrefix = "fleet.mixed.";
            if (command == null && id?.StartsWith(mixedPrefix, StringComparison.Ordinal) == true &&
                int.TryParse(id.Substring(mixedPrefix.Length), out int mixedCount))
                command = MixedFleetCommand(mixedCount);
            if (command == null)
                return DevResult.Failed("unknown command");
            if (command.Confirm?.Invoke() == true)
                return DevResult.Failed("destructive changes require panel confirmation");
            // The startup command reports idempotent actions (already unlocked/at level) as success.
            return Run(command);
        }

        private DevResult Run(DevCommand command)
        {
            DevResult result = command.Action();
            Message = result.Message;
            if (result.Success && command.Saves)
            {
                inventory.Report(Message, changed: true);
                if (!automation)
                    inventory.RequestSave();
            }
            return result;
        }

        internal bool CanSet(DevToggle toggle) => Enabled && toggle.Enabled();

        internal bool TrySet(DevToggle toggle, bool value)
        {
            if (!CanSet(toggle))
                return false;
            toggle.Write(value);
            return true;
        }

        private void RegisterCommands()
        {
            RegisterResult(DevTab.Economy, "+1.000", () => AddMoney(1_000), () => HasEconomy, automationId: "money.add.1000");
            RegisterResult(DevTab.Economy, "+10.000", () => AddMoney(10_000), () => HasEconomy, automationId: "money.add.10000");
            RegisterResult(DevTab.Economy, "+100.000", () => AddMoney(100_000), () => HasEconomy, automationId: "money.add.100000");
            RegisterResult(DevTab.Economy, "Ekle", () => CanAddAmount(out int amount) ? AddMoney(amount) : DevResult.Failed("Geçersiz tutar"),
                () => HasEconomy && CanAddAmount(out _));
            Register(DevTab.Economy, "Bakiyeyi sıfırla", ClearMoney, () => HasEconomy && Balance > 0, () => true);
            Register(DevTab.Economy, "Tüm ekipmanları aç", UnlockEquipment, () => HasEconomy);
            Register(DevTab.Economy, "Tüm yükseltmeleri en yüksek seviyeye çıkar", MaxUpgrades, () => HasEconomy);
            // ATL-C04: ship level for captures and capacity checks; creatures, stores and tasks are untouched.
            for (int level = 1; level <= (Content?.ship?.MaxLevel ?? 0); level++)
            {
                int target = level;
                RegisterResult(DevTab.Economy, $"Gemi · Sv {target}", () =>
                    Economy.SetDeveloperLevel(Content.ship.id, target, Content.ship.MaxLevel)
                        ? DevResult.Ok($"Gemi Sv {target} · {Content.ship.At(target).name}")
                        : DevResult.Failed("Gemi seviyesi değiştirilemedi"),
                    () => HasEconomy, automationId: $"ship.level.{target}");
            }

            foreach (var growth in Content?.creatureGrowth ?? Array.Empty<CreatureGrowthDefinition>())
                if (growth != null && !string.IsNullOrWhiteSpace(growth.id))
                    RegisterCreature(growth);

            toggles.Add(new DevToggle("Sınırsız oksijen", () => vitals != null && vitals.DeveloperUnlimitedOxygen,
                value => vitals.DeveloperUnlimitedOxygen = value, () => vitals != null));
            toggles.Add(new DevToggle("Sınırsız sprint · sprint süresi zaten sınırsız", () => unlimitedSprint,
                value => unlimitedSprint = value, () => swim != null));
            toggles.Add(new DevToggle("Basınç hasarı bağışıklığı", () => vitals != null && vitals.DeveloperPressureImmunity,
                value => vitals.DeveloperPressureImmunity = value, () => vitals != null));
            toggles.Add(new DevToggle("Ölümsüzlük", () => vitals != null && vitals.DeveloperImmortality,
                value => vitals.DeveloperImmortality = value, () => vitals != null));
            toggles.Add(new DevToggle("Sınırsız tortu kapasitesi", () => Stock?.DeveloperUnlimitedCapacity == true,
                value => Stock.DeveloperUnlimitedCapacity = value, () => Stock != null));
            toggles.Add(new DevToggle("Noclip", () => swim != null && swim.DeveloperNoclip,
                value => swim.SetDeveloperNoclip(value), () => swim != null));

            // Hand-hold checks look down at the angles the D06.2.1 review uses; the game caps pitch at 85°.
            foreach (int degrees in new[] { 0, 45, 67, 85 })
                RegisterResult(DevTab.Player, $"Aşağı bak {degrees}°", () => LookDown(degrees),
                    () => camera != null && Input.TryGetComponent(out FirstPersonLook _), saves: false,
                    automationId: $"player.look.{degrees}");

            Register(DevTab.World, "Tekneye ışınlan", Boat, saves: false);
            RegisterResult(DevTab.World, "Büyük kazı alanına ışınlan", TeleportLargeDig,
                () => world != null && LargeDig != null, saves: false, automationId: "world.teleport.largeDig");
            RegisterResult(DevTab.World, "Büyük kazı alanı ortasına ışınlan", TeleportLargeDigCenter,
                () => LargeDig?.State != null, saves: false, automationId: "world.teleport.largeDigCenter");
            // 54 diggers + 8 whales + the starter crab and snail fill the Sv5 ship (64, ATL-C04).
            foreach (int count in new[] { 1, 5, 10, 25, 50, 54 })
                RegisterResult(DevTab.World, $"Filo testi ×{count}", () =>
                {
                    int assigned = excavation?.Companions.DeveloperAssignFleet(LargeDig, count) ?? 0;
                    return assigned == count ? DevResult.Ok($"{assigned} canlı görevlendirildi") :
                        DevResult.Failed($"{assigned}/{count} canlı görevlendirildi");
                }, () => !GameplayRules.LegacySystems && excavation != null && LargeDig?.State != null,
                    automationId: $"fleet.stress.{count}");
            foreach (int count in new[] { 10, 25, 50, 64 })
                commands.Add(MixedFleetCommand(count));
            foreach (int count in new[] { 2, 4, 8 })
                commands.Add(AutoWhalesCommand(count));
            RegisterResult(DevTab.World, "Derin hazine (gömülü nokta)", TeleportDeepHoard,
                () => DeepHoardUnavailableReason() == null, saves: false, automationId: "world.teleport.deepHoard");
            Register(DevTab.World, "Eğitim alanına git", () => ChangeScene(EquipmentPlayground.SceneName),
                () => scene.name != EquipmentPlayground.SceneName, saves: false);
            Register(DevTab.World, "Kazı alanını başlangıç durumuna döndür", ResetDig,
                () => world != null && DigRegion is { IsLocked: false }, () => true);
            Register(DevTab.World, "Çantaya test mineralleri ekle", AddMinerals);
            Register(DevTab.World, "100 L test tortusu ekle", AddSediment, CanAddSediment);
            Register(DevTab.World, "Nişan alınan yere test hazinesi göm", SpawnTreasure,
                () => camera != null && world != null, saves: false);
            Register(DevTab.World, "Tortu stoklarını doldur", FillSediment, CanAddSediment);
            Register(DevTab.World, "Ham tortu stoklarını boşalt", EmptySediment, () => HasRawSediment, () => true);

            Register(DevTab.Save, "Şimdi kaydet", () => save.SaveDeveloperWorld() ? "Kaydedildi" : "Kayıt yazılamadı",
                saves: false);
            RegisterResult(DevTab.Save, "Test kaydını sıfırla", ReloadWorld, confirm: () => true, saves: false);
        }

        private bool CanAddSediment() => Stock != null && SedimentSource is { IsLocked: false };

        private DevResult HoldCreature(CreatureGrowthDefinition growth)
        {
            int slot = excavation.EquipmentSlotForSpecies(growth.id);
            if (slot < 0)
                return DevResult.Failed("Canlı yuvası yok");
            return excavation.SelectEquipmentSlotForDeveloper(slot)
                ? DevResult.Ok($"{growth.displayName} · elde")
                : DevResult.Failed(excavation.EquipmentSlotLockReason(slot) ?? "Seçilemedi");
        }

        private DevResult LookDown(int degrees)
        {
            if (!Input.TryGetComponent(out FirstPersonLook look))
                return DevResult.Failed("Bakış yok");
            look.SetView(Input.transform.eulerAngles.y, degrees);
            return DevResult.Ok($"Bakış {look.Pitch:0}°");
        }

        private DevCommand MixedFleetCommand(int count) =>
            new(DevTab.World, $"Karışık filo testi ×{count}", () =>
            {
                if (excavation == null)
                    return DevResult.Failed("Bu sahnede kazı aracı yok");
                return excavation.Companions.DeveloperAssignMixedFleet(LargeDig, count, out string message)
                    ? DevResult.Ok(message) : DevResult.Failed(message);
            }, () => !GameplayRules.LegacySystems && excavation != null && LargeDig?.State != null,
                confirm: null, saves: true, automationId: $"fleet.mixed.{count}");

        private DevCommand AutoWhalesCommand(int count) =>
            new(DevTab.World, $"Otomatik balina testi ×{count}", () =>
            {
                int added = !GameplayRules.LegacySystems ? excavation?.Companions.DeveloperAddAutoWhales(count) ?? 0 : 0;
                return added == count ? DevResult.Ok($"{added} otomatik balina eklendi") :
                    DevResult.Failed($"{added}/{count} otomatik balina eklendi");
            }, () => !GameplayRules.LegacySystems && excavation != null &&
                Content?.FindGrowth(FleetCreature.WhaleSpeciesId) != null, confirm: null, saves: true,
                automationId: $"fleet.whales.{count}");

        private void RegisterCreature(CreatureGrowthDefinition growth)
        {
            string id = growth.id;
            string species = id.StartsWith("creature.", StringComparison.Ordinal) ? id.Substring("creature.".Length) : id;
            if (growth.HasFleetOffer)
                RegisterResult(DevTab.Creatures, $"Ücretsiz ekle · Sv {growth.FleetStartLevel}", () =>
                    excavation.Companions.DeveloperAddCreature(growth) == EconomyResult.Success
                        ? DevResult.Ok($"{growth.displayName} filoya eklendi")
                        : DevResult.Failed("Canlı filoya eklenemedi"),
                    () => excavation != null && OwnsCreature(growth), automationId: $"creatures.{species}.add").Group = id;

            if (growth.role == CreatureRole.Hauler)
            {
                for (int level = 2; level <= growth.MaxLevel; level++)
                {
                    int target = level;
                    RegisterResult(DevTab.Creatures, $"Son balina · Sv {target}", () =>
                        excavation.Companions.DeveloperSetWhaleLevel(target) == EconomyResult.Success
                            ? DevResult.Ok($"Son balina · Sv {target}") : DevResult.Failed("Balina geliştirilemedi"),
                        () => excavation?.ExistingCompanions?.DeveloperLatestWhale is WhaleCompanion whale &&
                            whale.Level < target,
                        automationId: $"creatures.{species}.level.{target}").Group = id;
                }
                return;
            }

            RegisterResult(DevTab.Creatures, "Ücretsiz aç", () => UnlockCreature(growth),
                () => HasEconomy && !growth.IsOwned(Economy), automationId: $"creatures.{species}.unlock").Group = id;
            for (int i = 1; i <= growth.MaxLevel; i++)
            {
                int target = i;
                RegisterResult(DevTab.Creatures, $"Sv {target}", () => SetCreatureLevel(growth, target),
                    () => OwnsCreature(growth) && Economy.Level(id) != target && growth.At(target) != null,
                    () => HasEconomy && target < Economy.Level(id),
                    automationId: $"creatures.{species}.level.{target}").Group = id;
            }

            RegisterResult(DevTab.Creatures, "−", () => SetCreatureLevel(growth, Economy.Level(id) - 1),
                () => OwnsCreature(growth) && growth.At(Economy.Level(id) - 1) != null,
                () => true).Group = id;
            RegisterResult(DevTab.Creatures, "+", () => SetCreatureLevel(growth, Economy.Level(id) + 1),
                () => OwnsCreature(growth) && growth.At(Economy.Level(id) + 1) != null).Group = id;
            // Sv 1–3 go to the hand; Sv 4 reports that it only works in the field.
            RegisterResult(DevTab.Creatures, "Elde tut", () => HoldCreature(growth),
                () => OwnsCreature(growth) && excavation != null, saves: false,
                automationId: $"creatures.{species}.hold").Group = id;
            RegisterCompanion(growth, species);
            RegisterRide(growth, species);
        }

        private void RegisterCompanion(CreatureGrowthDefinition growth, string species)
        {
            if (growth.At(CreatureGrowthDefinition.CommandLevel)?.commandable != true)
                return;
            string prefix = $"creatures.{species}.companion";
            bool CanCommand() => excavation != null && excavation.Companions.CanCommand(growth);
            CreatureCompanion Actor() => excavation?.ExistingCompanions?.Get(growth.id);
            DevResult Order(CompanionOrder order) => excavation.Companions.TryOrder(growth, order, out string message)
                ? DevResult.Ok(message) : DevResult.Failed(message);

            RegisterResult(DevTab.Creatures, "Sahaya bırak", () =>
                excavation.Companions.TryDeploy(growth, out string message) ? DevResult.Ok(message) : DevResult.Failed(message),
                CanCommand,
                saves: false, automationId: prefix + ".deploy").Group = growth.id;
            RegisterResult(DevTab.Creatures, "Canlıya bak", () => LookAtCompanion(Actor()),
                () => Actor() is { IsHeld: false }, saves: false, automationId: prefix + ".lookAt").Group = growth.id;
            RegisterResult(DevTab.Creatures, "3 m ileriyi kaz", () =>
                excavation.Companions.TryDigAhead(growth, out string message) ? DevResult.Ok(message) : DevResult.Failed(message),
                CanCommand, saves: false, automationId: prefix + ".digAhead").Group = growth.id;
            RegisterResult(DevTab.Creatures, "Geri çağır", () => Order(CompanionOrder.Recall),
                () => Actor() is { IsHeld: false }, saves: false, automationId: prefix + ".recall").Group = growth.id;
            RegisterResult(DevTab.Creatures, "Topla", () => Order(CompanionOrder.PickUp),
                () => Actor() is { IsHeld: false }, saves: false, automationId: prefix + ".pickUp").Group = growth.id;
            RegisterResult(DevTab.Creatures, "Konumu oyuncunun yanına al", () =>
            {
                var actor = Actor();
                if (actor.IsRidden)
                    actor.TryDismount(force: true);
                return actor.TryPlace() ? Order(CompanionOrder.Wait) : DevResult.Failed("Yakında uygun zemin yok");
            },
                () => Actor() is { IsHeld: false }, saves: false, automationId: prefix + ".resetPosition").Group = growth.id;
            RegisterResult(DevTab.Creatures, "Tortuyu doldur", () =>
            {
                var companion = excavation.Companions.DeveloperCompanion(growth);
                return SedimentSource.State.AddDeveloperSediment(companion.Stock, companion.Stock.Free) > 0
                    ? DevResult.Ok(companion.Summary) : DevResult.Failed("Canlı tortusu zaten dolu");
            }, () => CanCommand() && SedimentSource is { IsLocked: false },
                automationId: prefix + ".fill").Group = growth.id;
            RegisterResult(DevTab.Creatures, "Tortuyu boşalt", () =>
            {
                var companion = Actor();
                Stock.DrainDeveloperCompanion(companion.Stock);
                return DevResult.Ok(companion.Summary);
            }, () => Stock != null && Actor()?.Stock.Grams > 0,
                confirm: () => true, automationId: prefix + ".empty").Group = growth.id;
            RegisterResult(DevTab.Creatures, "Eş zamanlı kazı testi", () => Order(CompanionOrder.Dig),
                () => CanCommand() && (excavation.ExistingCompanions?.Mounted is { } mount
                    ? mount.Growth != growth
                    : excavation.ActiveTool != null && excavation.ActiveTool.CollectsSediment &&
                        excavation.ActiveSpecies != growth &&
                        excavation.EquipmentSlotKind(excavation.EquipmentSlot) is EquipmentKind.Shovel or EquipmentKind.Vacuum),
                saves: false, automationId: prefix + ".digTogether").Group = growth.id;
        }

        private void RegisterRide(CreatureGrowthDefinition growth, string species)
        {
            if (growth.At(CreatureGrowthDefinition.RideLevel)?.rideable != true)
                return;
            string prefix = $"creatures.{species}.ride";
            CreatureCompanion Actor() => excavation?.ExistingCompanions?.Get(growth.id);
            RegisterResult(DevTab.Creatures, "Binilebilir canlı oluştur", () =>
            {
                if (excavation == null)
                    return DevResult.Failed("Bu sahnede kazı aracı yok");
                DevResult unlock = UnlockCreature(growth);
                if (!unlock.Success)
                    return unlock;
                if (Economy.Level(growth.id) != CreatureGrowthDefinition.RideLevel)
                {
                    DevResult raised = SetCreatureLevel(growth, CreatureGrowthDefinition.RideLevel);
                    if (!raised.Success)
                        return raised;
                }
                if (Actor() is { IsHeld: false } actor)
                    return DevResult.Ok(actor.Summary);
                return excavation.Companions.TryDeploy(growth, out string message)
                    ? DevResult.Ok(message) : DevResult.Failed(message);
            }, () => HasEconomy && excavation != null, automationId: prefix + ".spawn").Group = growth.id;
            RegisterResult(DevTab.Creatures, "Bin", () =>
            {
                var actor = Actor();
                if (actor == null)
                    return DevResult.Failed("Önce binilebilir canlıyı oluştur");
                return actor.DeveloperMount(out string message) ? DevResult.Ok(message) : DevResult.Failed(message);
            },
                () => Actor() is { IsRideable: true } && excavation.ExistingCompanions.Mounted == null,
                saves: false, automationId: prefix + ".mount").Group = growth.id;
            RegisterResult(DevTab.Creatures, "İn", () =>
            {
                var actor = Actor();
                if (actor is not { IsRidden: true })
                    return DevResult.Failed("Önce canlıya bin");
                return actor.TryDismount() ? DevResult.Ok(actor.Summary) : DevResult.Failed("Burada inilemez");
            },
                () => Actor() is { IsRidden: true }, saves: false, automationId: prefix + ".dismount").Group = growth.id;
            RegisterResult(DevTab.Creatures, "12 sn sür ve kaz", () =>
            {
                var actor = Actor();
                if (actor is not { IsRidden: true })
                    return DevResult.Failed("Önce canlıya bin");
                actor.DeveloperAutoDrive(12f);
                Input.CloseMenu(PlayerMenu.Developer);
                return DevResult.Ok("12 saniye ileri sürüş ve kazı");
            }, () => Actor() is { IsRidden: true }, saves: false, automationId: prefix + ".autoDrive").Group = growth.id;
            RegisterResult(DevTab.Creatures, "10 sn kazı ölçümü", () => StartRideMeasurement(Actor()),
                () => Actor() is { IsRidden: true } && !IsMeasuringRide,
                saves: false, automationId: prefix + ".measure").Group = growth.id;
            RegisterResult(DevTab.Creatures, "26 sn hareket gösterisi", () =>
            {
                var actor = Actor();
                if (actor is not { IsRidden: true })
                    return DevResult.Failed("Önce canlıya bin");
                actor.DeveloperRideDemo();
                Input.CloseMenu(PlayerMenu.Developer);
                return DevResult.Ok("26 saniye hareket gösterisi");
            }, () => Actor() is { IsRidden: true }, saves: false, automationId: prefix + ".demo").Group = growth.id;
        }

        internal string CreatureSummary(string group)
        {
            foreach (var growth in Content.creatureGrowth)
                if (growth != null && growth.id == group)
                {
                    if (growth.role == CreatureRole.Hauler)
                    {
                        var whale = excavation?.ExistingCompanions?.DeveloperLatestWhale;
                        return whale == null ? growth.displayName : $"{whale.DisplayName} · Sv {whale.Level} · {whale.FillText}";
                    }
                    if (!OwnsCreature(growth))
                        return $"{growth.displayName} · Kilitli";
                    int current = Economy.Level(growth.id);
                    string level = $"{growth.displayName} · Sv {current}/{growth.MaxLevel}";
                    var companion = excavation?.ExistingCompanions?.Get(growth.id);
                    if (companion != null)
                        level += companion.IsHeld || !Enabled ? $" · {companion.Status} · {companion.FillText}" : $" · {companion.Status}";
                    if (growth.At(current) is { rideable: true } ride)
                    {
                        float width = (excavation?.CreatureBaseWidth(growth) ?? 0f) * ride.width;
                        string widthText = width > 0f ? $"{width:0.##} m" : $"×{ride.width:0.##}";
                        level += $"\n{ride.walkSpeed:0.##} m/sn · Güç ×{ride.power:0.##} · Genişlik {widthText} · " +
                            $"{ride.digInterval:0.##} sn · {ride.companionCapacityLitres} L";
                    }
                    if (Enabled && companion is { IsHeld: false })
                        level += $"\n{DigStockSummary(companion.Stock, 1000)}";
                    else if (Enabled && Stock != null && excavation.ActiveSpecies == growth &&
                        excavation.EquipmentSlotKind(excavation.EquipmentSlot) is EquipmentKind.Shovel or EquipmentKind.Vacuum)
                        level += $"\n{DigStockSummary(Stock, excavation.DisplaySite?.State?.DensityKgPerM3 ?? 1000)}";
                    return level;
                }
            return group;
        }

        private static string DigStockSummary(SedimentStock stock, int density)
        {
            double rate = stock.DeveloperDigRate(Time.timeAsDouble);
            string capacity = stock.DeveloperUnlimitedCapacity ? "sınırsız" : $"{stock.CapacityGrams / (double)density:0.#}";
            return $"Depo {stock.Grams / (double)density:0.#}/{capacity} L · Son 5 sn {rate:0.0} L/sn\n" +
                FillEstimates(stock, density, rate);
        }

        private static string FillEstimates(SedimentStock stock, int density, double rate)
        {
            string full = Estimate(stock.CapacityGrams);
            string remaining = Estimate(stock.Free);
            return $"Boştan doluma {full} · Kalan {remaining}";

            string Estimate(long grams) => grams == 0 ? "0 sn" : stock.DeveloperUnlimitedCapacity || rate <= 0d
                ? "—" : $"{grams / (density * rate):0.0} sn";
        }

        private bool OwnsCreature(CreatureGrowthDefinition growth) => HasEconomy && growth.IsOwned(Economy);
    }
}
