using System;
using System.Collections;
using System.Linq;
using System.Runtime.CompilerServices;
using Atlantis.Core;
using Atlantis.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Object = UnityEngine.Object;

[assembly: InternalsVisibleTo("Atlantis.Tests.PlayMode")]

namespace Atlantis.Persistence
{
    // Shared by the standalone capture and the PlayMode contract tests. Only input events move or use the diver.
    internal sealed class EquipmentPlaygroundRun
    {
        private static readonly WaitForEndOfFrame RenderedFrame = new();
        private readonly PlayerInventory player;
        private readonly Keyboard keyboard;
        private readonly Mouse mouse;
        private readonly Transform view;
        private readonly FirstPersonLook look;
        private readonly PlayerSwimController swim;
        private readonly ExcavationTool excavation;
        private readonly DiverEquipment equipment;
        private readonly DiverInstruments instruments;
        private readonly SalvageWorld world;
        private readonly Action<float> observe;
        private float useStarted;

        public EquipmentPlaygroundRun(PlayerInventory player, Keyboard keyboard, Mouse mouse, Action<float> observe = null)
        {
            this.player = player;
            this.keyboard = keyboard;
            this.mouse = mouse;
            this.observe = observe;
            view = player.GetComponentInChildren<Camera>().transform;
            look = player.GetComponent<FirstPersonLook>();
            swim = player.GetComponent<PlayerSwimController>();
            excavation = player.GetComponent<ExcavationTool>();
            equipment = player.GetComponent<DiverEquipment>();
            instruments = player.GetComponent<DiverInstruments>();
            world = SalvageWorld.Find(player.gameObject.scene);
        }

        public string Failure { get; private set; }
        public bool Completed { get; private set; }
        public bool Reset { get; private set; }

        public IEnumerator Run(int slot, bool reset)
        {
            if (!EquipmentPlayground.IsPlayground(player.gameObject.scene) ||
                (player.transform.position - EquipmentPlayground.Spawn).sqrMagnitude > 0.1f)
            {
                Failure = "The practice run must begin at the playground spawn.";
                yield break;
            }
            EquipmentPracticeStation station = Object.FindObjectsByType<EquipmentPracticeStation>(FindObjectsSortMode.None)
                .Single(candidate => candidate.Slot == slot && candidate.gameObject.scene == player.gameObject.scene);
            for (int i = 0; i < excavation.EquipmentSlotCount && excavation.EquipmentSlot != slot; i++)
                yield return Tap(Key.R);
            if (excavation.EquipmentSlot != slot)
            {
                Failure = $"Could not equip slot {slot} through R.";
                yield break;
            }

            Vector3 outward = station.Position;
            outward.y = 0f;
            outward.Normalize();
            Vector3 approach = station.Position - outward * (slot == 8 ? 2.1f : 1.7f);
            yield return SwimTo(approach);
            if (Failure != null)
                yield break;

            ExcavationSite patch = station.Patch;
            SalvageObject target = station.Targets.FirstOrDefault();
            useStarted = Time.unscaledTime;
            switch (slot)
            {
                case 0:
                case 1:
                    var buried = target.GetComponent<BuriedExcavationObject>();
                    float uncoverSeconds = 13f;
                    if (slot == 1 && excavation.ActiveTool is { } vacuum)
                    {
                        float depthPerTick = vacuum.ArcadeBrush(0f, 0f).Depth;
                        if (depthPerTick > 0f)
                        {
                            float cover = buried.RemainingDepth(Surface(patch, station.Position));
                            uncoverSeconds += Mathf.Ceil(cover / depthPerTick) * patch.IntervalSeconds(vacuum);
                        }
                    }
                    yield return UseUntil(() => Surface(patch, station.Position), () => buried.IsExposed, uncoverSeconds);
                    Completed = buried.IsExposed && patch.Stock.Grams > 0;
                    break;
                case 2:
                    var statue = patch.transform.parent.GetComponentInChildren<EquipmentPracticeStatue>();
                    foreach (Collider part in statue.GetComponentsInChildren<Collider>().Take(statue.SectionCount))
                    {
                        if (statue.CleanSections == statue.SectionCount)
                            break;
                        int clean = statue.CleanSections;
                        yield return UseUntil(() => part.bounds.center, () => statue.CleanSections > clean, 2.5f);
                    }
                    Completed = statue.CleanSections == statue.SectionCount && patch.State.DispersedGrams > 0;
                    break;
                case 3:
                    ExcavationRock[] rocks = patch.GetComponentsInChildren<ExcavationRock>();
                    foreach (ExcavationRock rock in rocks)
                    {
                        Collider body = rock.GetComponent<Collider>();
                        yield return UseUntil(() => body.bounds.center, () => !rock.gameObject.activeSelf, 3f);
                    }
                    Completed = rocks.Length == 3 && rocks.All(rock => patch.State.IsRockBroken(rock.Id));
                    break;
                case 4:
                    Vector3 side = Vector3.Cross(Vector3.up, outward);
                    foreach (float offset in new[] { -0.9f, 0.9f })
                    {
                        Vector3 sweep = station.Position + side * offset;
                        yield return SwimTo(sweep - outward * 0.4f);
                        if (Failure != null)
                            yield break;
                        Aim(sweep);
                        yield return Sample();
                    }
                    Completed = instruments.DetectorStrength > 0f &&
                        station.Targets.All(item => item.GetComponent<BuriedExcavationObject>().Pinpointed);
                    break;
                case 5:
                    Vector3 surface = Surface(patch, station.Position);
                    yield return Click(surface);
                    var scan = target.GetComponent<BuriedExcavationObject>();
                    Completed = equipment.Contacts.Any(contact =>
                        contact.Position.x == Mathf.Round(surface.x) && contact.Position.z == Mathf.Round(surface.z) &&
                        contact.Size == EquipmentRules.Size(target.Definition.weightClass) &&
                        contact.Depth == EquipmentRules.Depth(scan.RemainingDepth(surface)));
                    break;
                case 6:
                    yield return UseUntil(() => station.Position + Vector3.up * 0.2f,
                        () => station.Targets.All(item => IsCollected(item)), 6f);
                    Completed = station.Targets.Count == 3 && station.Targets.All(item => IsCollected(item));
                    break;
                case 7:
                    yield return UseUntil(() => station.Barrier.transform.position, () => station.Barrier.Opened, 5f);
                    if (!station.Barrier.Opened || target.AccessBlocked)
                        break;
                    if (reset)
                    {
                        yield return SwimTo(station.Position + outward * 0.4f);
                        if (Failure != null)
                            yield break;
                        Aim(target.GetComponent<Collider>().bounds.center);
                        yield return null;
                        yield return Tap(Key.E);
                        Completed = IsCollected(target);
                    }
                    else
                        Completed = true;
                    break;
                case 8:
                    Vector3 anchor = target.transform.position;
                    yield return Click(target.GetComponent<Collider>().bounds.center);
                    if (equipment.Towed != target)
                        break;
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.S));
                    float start = Time.time;
                    while (Time.time - start < 1.65f && Vector3.Dot(anchor - target.transform.position, outward) < 1.02f)
                        yield return Sample();
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                    Completed = equipment.Towed == target &&
                        Vector3.Dot(anchor - target.transform.position, outward) >= 1.02f;
                    break;
            }

            if (!Completed)
            {
                Failure = $"Slot {slot} did not complete. Dig={excavation.Target}, hint={equipment.ContextHint}, " +
                    $"magnet collections={equipment.MagnetCollections}, tow attachments={equipment.TowAttachments}, " +
                    $"tow releases={equipment.TowReleases}. {player.LastMessage}";
                yield break;
            }

            if (observe != null)
                while (Time.unscaledTime - useStarted < 3.35f)
                    yield return Sample();
            if (!reset)
                yield break;

            if (equipment.Towed != null)
                yield return Click(station.Position);
            Vector3 resetButton = station.transform.position;
            if ((view.position - resetButton).sqrMagnitude >= 2.7f * 2.7f)
                yield return SwimTo(resetButton - outward);
            if (Failure != null)
                yield break;
            Aim(station.transform.position);
            yield return null;
            int before = station.ResetCount;
            yield return Tap(Key.E);
            Reset = station.ResetCount == before + 1 && patch.State.LastCommandId == 0 &&
                (station.Barrier == null || !station.Barrier.Opened) &&
                station.Targets.All(item => world.Authority.Get(item.SalvageId).Status == SalvageStatus.InWorld &&
                    (!item.TryGetComponent(out BuriedExcavationObject buried) || (!buried.IsExposed && !buried.Pinpointed)));
            if (!Reset)
                Failure = $"Slot {slot} did not reset through E.";
        }

        private bool IsCollected(SalvageObject item) =>
            world.Authority.Get(item.SalvageId).Status == SalvageStatus.Collected;

        private static Vector3 Surface(ExcavationSite patch, Vector3 point)
        {
            if (patch.TryGroundHeight(point, out float y))
                point.y = y;
            return point;
        }

        private IEnumerator SwimTo(Vector3 position)
        {
            float deadline = Time.time + 9f;
            position.y = view.position.y;
            while (Time.time < deadline && (position - view.position).sqrMagnitude > 0.8f * 0.8f)
            {
                Aim(position);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
                yield return null;
            }
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            while (Time.time < deadline && swim.Velocity.sqrMagnitude > 0.01f)
                yield return null;
            if (Time.time >= deadline)
                Failure = $"Could not swim to the approach at {position}.";
        }

        private void Aim(Vector3 point, bool held = false)
        {
            Vector3 aim = Quaternion.LookRotation(point - view.position).eulerAngles;
            var state = new MouseState
            {
                delta = new Vector2(Mathf.DeltaAngle(player.transform.eulerAngles.y, aim.y),
                    -Mathf.DeltaAngle(look.Pitch, aim.x)) / look.Sensitivity
            };
            InputSystem.QueueStateEvent(mouse, held ? state.WithButton(MouseButton.Left) : state);
        }

        private IEnumerator UseUntil(Func<Vector3> focus, Func<bool> done, float seconds)
        {
            Aim(focus());
            yield return null;
            float deadline = Time.time + seconds;
            while (!done() && Time.time < deadline)
            {
                Aim(focus(), held: true);
                yield return Sample();
            }
            InputSystem.QueueStateEvent(mouse, new MouseState());
            yield return null;
        }

        private IEnumerator Click(Vector3 point)
        {
            Aim(point);
            yield return null;
            Aim(point, held: true);
            yield return Sample();
            InputSystem.QueueStateEvent(mouse, new MouseState());
            yield return null;
        }

        private IEnumerator Tap(Key key)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
        }

        private IEnumerator Sample()
        {
            if (observe == null)
            {
                yield return null;
                yield break;
            }
            yield return RenderedFrame;
            observe(Time.unscaledTime - useStarted);
            yield return null;
        }
    }
}
