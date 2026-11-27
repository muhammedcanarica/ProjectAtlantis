using Atlantis.Presentation;
using UnityEngine;

namespace Atlantis.Player.Editor
{
    internal static class CreatureVisuals
    {
        internal static void Dress(Transform reef)
        {
            Transform shark = reef.Find("Shark");
            if (shark != null && shark.Find("Model") == null)
            {
                Transform model = PlaceModel(OceanLifeModels.Shark, shark);
                Transform tail = ModelKit.Place(OceanLifeModels.SharkTail, model, new(0f, 0f, -1.18f), Vector3.zero).transform;
                tail.name = "Tail";
                model.gameObject.AddComponent<CreatureSwimMotion>().ConfigureShark(tail);
                HideRenderer(shark, "Shark Body");
                HideRenderer(shark, "Shark Fin");
            }

            Transform manta = reef.Find("Manta");
            if (manta != null && manta.Find("Model") == null)
            {
                Transform model = PlaceModel(OceanLifeModels.Manta, manta);
                Transform left = ModelKit.Place(OceanLifeModels.MantaLeftWing, model, new(-0.38f, 0f, 0.06f), Vector3.zero).transform;
                Transform right = ModelKit.Place(OceanLifeModels.MantaRightWing, model, new(0.38f, 0f, 0.06f), Vector3.zero).transform;
                left.name = "Left Wing";
                right.name = "Right Wing";
                model.gameObject.AddComponent<CreatureSwimMotion>().ConfigureManta(left, right);
                HideRenderer(manta, "Manta Body");
            }
        }

        private static Transform PlaceModel(string recipe, Transform creature)
        {
            GameObject model = ModelKit.Place(recipe, creature, Vector3.zero, Vector3.zero);
            model.name = "Model";
            return model.transform;
        }

        private static void HideRenderer(Transform creature, string childName)
        {
            Transform child = creature.Find(childName);
            if (child != null && child.TryGetComponent(out Renderer placeholder))
                placeholder.enabled = false;
        }
    }
}
