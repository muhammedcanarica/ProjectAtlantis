using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Atlantis.Presentation
{
    public sealed class CharacterSelectionTransition : MonoBehaviour
    {
        private Material water;

        public static void Load(string scene, Material display)
        {
            var host = new GameObject("Underwater Transition", typeof(Canvas));
            DontDestroyOnLoad(host);
            var canvas = host.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32000;

            var curtain = new GameObject("Water Curtain", typeof(RectTransform), typeof(RawImage));
            var rect = curtain.GetComponent<RectTransform>();
            rect.SetParent(host.transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;

            var transition = host.AddComponent<CharacterSelectionTransition>();
            transition.water = new Material(display);
            transition.water.SetTexture("_LeftTex", Texture2D.blackTexture);
            transition.water.SetTexture("_RightTex", Texture2D.blackTexture);
            transition.water.SetFloat("_OnlyWater", 1);
            var image = curtain.GetComponent<RawImage>();
            image.material = transition.water;
            image.raycastTarget = false;
            transition.StartCoroutine(transition.Reveal(scene));
        }

        private IEnumerator Reveal(string scene)
        {
            yield return SceneManager.LoadSceneAsync(scene);
            float start = Time.unscaledTime;
            const float duration = 0.72f;
            while (Time.unscaledTime - start < duration)
            {
                float t = (Time.unscaledTime - start) / duration;
                water.SetFloat("_Dive", 1f - Mathf.SmoothStep(0, 1, t));
                water.SetFloat("_Clock", Time.unscaledTime);
                yield return null;
            }

            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            if (water != null)
                Destroy(water);
        }
    }
}
