using Atlantis.Core;
using Atlantis.Player;
using UnityEngine;

namespace Atlantis.Presentation
{
    public sealed class VitalsHud : MonoBehaviour
    {
        [SerializeField] private PlayerVitals vitals;

        private float respawnMessageUntil;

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
            if (!GameplayRules.LegacySystems || state == null)
                return;

            float scale = HudStyle.Scale;
            GUIStyle labelStyle = HudStyle.Label;
            float margin = 16f * scale;
            float width = Mathf.Min(400f * scale, Screen.width * 0.27f);
            float oxygenPercent = state.OxygenCapacity > 0f
                ? 100f * state.Oxygen / state.OxygenCapacity
                : 0f;

            GUILayout.BeginArea(new Rect(margin, margin, width, Screen.height - 2f * margin));
            GUILayout.BeginVertical(HudStyle.Panel);
            GUILayout.Label($"Oksijen {state.Oxygen:0.0}/{state.OxygenCapacity:0} (%{oxygenPercent:0})", labelStyle);
            DrawBar(state.Oxygen / state.OxygenCapacity, new Color(0.28f, 0.75f, 0.93f), scale);
            GUILayout.Label($"Sağlık {state.Health:0.0}/{state.Settings.maxHealth:0}", labelStyle);
            DrawBar(state.Health / state.Settings.maxHealth, new Color(0.42f, 0.85f, 0.57f), scale);
            GUILayout.Label($"Derinlik {vitals.Depth:0.0} m / güvenli {state.SafeDepth:0.##} m", labelStyle);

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

        private static void DrawBar(float fraction, Color fill, float scale)
        {
            Rect bar = GUILayoutUtility.GetRect(0f, 8f * scale, GUILayout.ExpandWidth(true));
            if (Event.current.type != EventType.Repaint)
                return;
            Color old = GUI.color;
            GUI.color = new Color(0.1f, 0.14f, 0.18f, 0.9f);
            GUI.DrawTexture(bar, Texture2D.whiteTexture);
            bar.width *= Mathf.Clamp01(fraction);
            GUI.color = fill;
            GUI.DrawTexture(bar, Texture2D.whiteTexture);
            GUI.color = old;
        }
    }
}
