namespace Atlantis.Core
{
    [System.Serializable]
    public sealed class VitalsSettings
    {
        public float oxygenCapacity = 120f;
        public float normalOxygenUse = 1f;
        public float sprintOxygenUse = 1.5f;
        public float oxygenRefillRate = 20f;
        public float lowOxygenFraction = 0.25f;
        public float maxHealth = 100f;
        public float suffocationDamage = 10f;
        public float healthRefillRate = 20f;
        public float safeDepth = 30f;
        public float pressureGraceSeconds = 5f;
        public float pressureDamage = 5f;
        public float waterSurfaceY = 0f;
        public float surfaceRefillDepth = 0.5f;
    }
}
