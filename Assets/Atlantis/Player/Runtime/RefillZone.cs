using UnityEngine;

namespace Atlantis.Player
{
    public sealed class RefillZone : MonoBehaviour
    {
        [SerializeField] private Transform respawnPoint;

        public Transform RespawnPoint => respawnPoint != null ? respawnPoint : transform;
    }
}
