using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Atlantis.Presentation
{
    // A first-person pose is displayed in front of the terrain so a pit wall cannot cut off the wrists.
    // The held creature, hands and effects still share the gameplay camera's projection.
    internal sealed class HeldContactView : IDisposable
    {
        private readonly Camera eye;
        private readonly Camera overlay;
        private readonly Transform body;
        private readonly UniversalAdditionalCameraData eyeData;
        private readonly List<VisibleRenderer> renderers = new();
        private readonly List<Renderer> members = new();
        private readonly int overlayLayer;
        private int eyeMask;
        private bool active;

        public HeldContactView(Camera eye, Transform body, int overlayLayer)
        {
            this.eye = eye;
            this.body = body;
            this.overlayLayer = overlayLayer;
            eyeData = eye.GetUniversalAdditionalCameraData();

            var node = new GameObject("Held Creature Contact View");
            node.transform.SetParent(eye.transform, false);
            overlay = node.AddComponent<Camera>();
            overlay.enabled = false;
            overlay.cullingMask = 1 << overlayLayer;
            overlay.useOcclusionCulling = false;
            var overlayData = overlay.GetUniversalAdditionalCameraData();
            overlayData.renderType = CameraRenderType.Overlay;
            overlayData.renderPostProcessing = false;
            overlayData.renderShadows = false;
            overlayData.volumeLayerMask = 0;
            eyeData.cameraStack.Add(overlay);
        }

        public void Show()
        {
            overlay.projectionMatrix = eye.projectionMatrix;
            overlay.nearClipPlane = eye.nearClipPlane;
            overlay.farClipPlane = eye.farClipPlane;
            if (active)
                return;
            active = true;
            eyeMask = eye.cullingMask;
            body.GetComponentsInChildren(true, members);
            foreach (Renderer renderer in members)
            {
                if ((eyeMask & (1 << renderer.gameObject.layer)) == 0)
                    continue;
                renderers.Add(new VisibleRenderer(renderer));
                renderer.gameObject.layer = overlayLayer;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
            eye.cullingMask &= ~(1 << overlayLayer);
            overlay.enabled = true;
        }

        public void Hide()
        {
            if (!active)
                return;
            active = false;
            if (overlay != null)
                overlay.enabled = false;
            if (eye != null)
                eye.cullingMask = eyeMask;
            foreach (VisibleRenderer member in renderers)
            {
                if (member.Renderer == null)
                    continue;
                member.Renderer.gameObject.layer = member.Layer;
                member.Renderer.shadowCastingMode = member.Shadows;
            }
            renderers.Clear();
        }

        public void Dispose()
        {
            Hide();
            if (eyeData != null)
                eyeData.cameraStack?.Remove(overlay);
            if (overlay != null)
                UnityEngine.Object.Destroy(overlay.gameObject);
        }

        private readonly struct VisibleRenderer
        {
            public readonly Renderer Renderer;
            public readonly int Layer;
            public readonly ShadowCastingMode Shadows;

            public VisibleRenderer(Renderer renderer)
            {
                Renderer = renderer;
                Layer = renderer.gameObject.layer;
                Shadows = renderer.shadowCastingMode;
            }
        }
    }
}
