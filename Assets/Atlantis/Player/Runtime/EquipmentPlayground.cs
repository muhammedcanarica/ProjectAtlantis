using UnityEngine;
using UnityEngine.SceneManagement;

namespace Atlantis.Player
{
    [RequireComponent(typeof(PlayerVitals))]
    public sealed class EquipmentPlayground : MonoBehaviour
    {
        public const string SceneName = "Equipment_Playground";
        public const string WorldId = "world.equipment_playground";
        public const long SedimentCapacity = 1_000_000_000_000L;
        public const int StationCount = 9;
        public const float FloorY = -8f;
        public static readonly Vector3 Spawn = new(0f, -7f, 0f);

        public bool UnlimitedResources => IsPlayground(gameObject.scene);
        public static bool IsPlayground(Scene scene) => scene.name == SceneName;

        public static Vector3 StationPosition(int slot)
        {
            Vector2 direction = PlayerInputReader.EquipmentSlotDirection(slot, StationCount);
            return new Vector3(direction.x * 10f, FloorY, direction.y * 10f);
        }

        private void Awake()
        {
            if (UnlimitedResources)
                GetComponent<PlayerVitals>().FreezeVitals = true;
        }
    }
}
