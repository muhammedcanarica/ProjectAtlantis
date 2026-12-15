using System;
using Atlantis.Core;
using UnityEngine;

namespace Atlantis.Player
{
    // Timing uses the authored FBX frame range, with frame 1 at time zero.
    public static class CreatureDigStroke
    {
        public const float BlendSeconds = 0.2f;

        public static string Clip(string species, int points, bool field) =>
            points <= 1 ? (field ? "DigHold" : "DigStrike") :
            species == CreatureGrowthDefinition.LobsterId ? "DualDig" :
            points <= 2 ? "MultiDig2" : points <= 4 ? "MultiDig4" : "MultiDig8";

        private static (int bite, int length) Frames(string species, int points, bool field) => Clip(species, points, field) switch
        {
            "DigStrike" => species == CreatureGrowthDefinition.LobsterId ? (23, 52) : (15, 35),
            "DigHold" => species == CreatureGrowthDefinition.LobsterId ? (19, 44) : (12, 30),
            "DualDig" => (24, 54),
            "MultiDig2" => (15, 36),
            "MultiDig4" => (18, 42),
            _ => (21, 48)
        };

        public static float Bite(string species, int points, bool field)
        {
            var (bite, length) = Frames(species, points, field);
            return (float)bite / length;
        }

        internal static float FieldSeconds(string species, CreatureGrowthLevel level, int points) => level.digInterval *
            ((float)Frames(species, points, field: true).length / Frames(species, level.DigPoints, field: true).length);

        internal struct Contact
        {
            public Vector3 Point;
            public DigOutcome Outcome;
            // A movable collider (salvage, a creature) covered the contact; the sand under it is still diggable later.
            public bool Obstructed;
        }

        internal static int Layout(Vector3 centre, Vector3 heading, CreatureGrowthLevel level, Span<Contact> contacts)
        {
            heading.y = 0f;
            heading = heading.sqrMagnitude > 0.0001f ? heading.normalized : Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, heading);
            int count = level.digReach > 0f ? level.DigPoints : 1;
            for (int i = 0; i < count; i++)
            {
                Vector3 offset;
                if (count == 1)
                    offset = Vector3.zero;
                else if (count == 2)
                    offset = i == 0 ? right : -right;
                else
                {
                    float angle = 2f * Mathf.PI * i / count - Mathf.PI / count;
                    if (count == 8)
                        angle += i == 0 ? 0.14f : i == 1 ? -0.14f : 0f;
                    offset = heading * Mathf.Cos(angle) + right * Mathf.Sin(angle);
                }
                contacts[i] = new Contact { Point = centre + offset * level.digReach };
            }
            return count;
        }

        internal static DigResult Evaluate(ExcavationSite site, ExcavationToolDefinition tool, Vector3 heading,
            SedimentStock stock, Span<Contact> contacts, bool commit, Vector3? handOrigin = null)
        {
            DigResult summary = DigResult.NothingToDig;
            float reach = tool.Reach(site.UsesArcadeMasks);
            for (int i = 0; i < contacts.Length; i++)
            {
                if (stock.Free == 0 || !site.State.HasDigCapacity(stock))
                    return summary == DigResult.Dug ? summary : DigResult.Full;

                ref Contact contact = ref contacts[i];
                Vector3 point = contact.Point;
                if (!site.TryGroundHeight(point, out point.y) ||
                    handOrigin is Vector3 origin && (point - origin).sqrMagnitude > reach * reach)
                {
                    contact.Outcome = new DigOutcome(DigResult.NothingToDig);
                    continue;
                }

                // The heightfield is authoritative between collider updates. Physical obstacles still block a contact.
                float probeY = Mathf.Max(point.y, contact.Point.y) + 0.7f;
                Vector3 probe = new(point.x, probeY, point.z);
                if (Physics.Raycast(probe, Vector3.down, out var hit, probeY - point.y + 0.1f,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
                    ExcavationSite.OwnerOf(hit.collider) != site)
                {
                    contact.Outcome = new DigOutcome(DigResult.HardLayer);
                    contact.Obstructed = true;
                }
                else
                {
                    contact.Point = point;
                    contact.Outcome = commit ? site.Dig(point, tool, heading, stock) :
                        new DigOutcome(site.Preview(point, tool, heading, stock));
                }

                if (contact.Outcome.Result == DigResult.Dug)
                {
                    if (!commit)
                        return DigResult.Dug;
                    summary = DigResult.Dug;
                }
                else if (summary == DigResult.NothingToDig)
                    summary = contact.Outcome.Result;
            }
            return summary;
        }
    }
}
