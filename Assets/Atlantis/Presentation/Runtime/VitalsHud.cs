using Atlantis.Core;
using Atlantis.Player;
using UnityEngine;

namespace Atlantis.Presentation
{
    public sealed class VitalsHud : MonoBehaviour
    {
        [SerializeField] private PlayerVitals vitals;

        private float respawnMessageUntil;
        private GUIStyle labelStyle;

        private void OnEnable()
        {
            if (vitals != null)
                vitals.Respawned += ShowRespawnMessage;
        }

        private void OnDisable()
        {
            if (vitals != null)
                vitals.Respawned -= ShowRespawnMessage;
        }

        private void ShowRespawnMessage()
        {
            respawnMessageUntil = Time.unscaledTime + 3f;
        }

        private void OnGUI()
        {
            DiverVitals state = vitals != null ? vitals.Vitals : null;
            if (state == null)
                return;

            float scale = Mathf.Max(0.6f, Screen.height / 1080f);
            labelStyle ??= new GUIStyle(GUI.skin.label) { wordWrap = true };
            labelStyle.fontSize = Mathf.RoundToInt(24f * scale);
            float margin = 16f * scale;
            float width = Mathf.Min(560f * scale, Screen.width - 2f * margin);
            float oxygenPercent = state.Settings.oxygenCapacity > 0f
                ? 100f * state.Oxygen / state.Settings.oxygenCapacity
                : 0f;

            GUILayout.BeginArea(new Rect(margin, margin, width, Screen.height - 2f * margin));
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label($"Oksijen {state.Oxygen:0.0}/{state.Settings.oxygenCapacity:0} (%{oxygenPercent:0})", labelStyle);
            GUILayout.Label($"Sağlık {state.Health:0.0}/{state.Settings.maxHealth:0}", labelStyle);
            GUILayout.Label($"Derinlik {vitals.Depth:0.0} m / güvenli {state.Settings.safeDepth:0.##} m", labelStyle);

            if (vitals.IsRefilling)
                GUILayout.Label("İKMAL", labelStyle);
            if (state.IsLowOxygen)
                GUILayout.Label("OKSİJEN DÜŞÜK", labelStyle);
            if (state.IsTakingPressureDamage)
                GUILayout.Label("BASINÇ HASARI", labelStyle);
            else if (state.IsOverSafeDepth)
                GUILayout.Label($"BASINÇ UYARISI {state.Settings.pressureGraceSeconds - state.PressureSeconds:0.0} sn", labelStyle);
            if (Time.unscaledTime < respawnMessageUntil)
                GUILayout.Label("Bayıldın — son güvenli noktaya döndün", labelStyle);

            GUILayout.EndVertical();
            GUILayout.EndArea();
        }
    }
}
