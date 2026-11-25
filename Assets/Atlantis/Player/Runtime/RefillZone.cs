using UnityEngine;

namespace Atlantis.Player
{
    public sealed class RefillZone : MonoBehaviour
    {
        [SerializeField] private Transform respawnPoint;
        [SerializeField] private bool isCamp;

        public bool IsCamp => isCamp;

        public Transform RespawnPoint => respawnPoint != null ? respawnPoint : transform;
    }
}
