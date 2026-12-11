using System;
using System.IO;
using System.Linq;
using Atlantis.Presentation;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Atlantis.Player.Editor
{
    public static class CharacterSelectionSetup
    {
        private const string ScenePath = "Assets/Atlantis/Scenes/CharacterSelection.unity";
        private const string Content = "Assets/Atlantis/Content/CharacterSelection/";
        private static readonly Color Gold = ColorOf("#E1C89B");
        private static readonly Color Cream = ColorOf("#FBEDD2");
        private static readonly Color Aqua = ColorOf("#89EEE2");
        private static readonly Color Coral = ColorOf("#F5AECC");

        [MenuItem("Atlantis/Character Selection/Rebuild Scene")]
        public static void Rebuild()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode ||
                Enumerable.Range(0, SceneManager.sceneCount).Any(i => SceneManager.GetSceneAt(i).isDirty))
                throw new InvalidOperationException("Save open changes before rebuilding Character Selection.");

            SceneSetup[] open = EditorSceneManager.GetSceneManagerSetup();
            try
            {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                SetupRenderSettings();

                var root = new GameObject("Character Selection");
                var menu = root.AddComponent<CinematicCharacterSelection>();
                var stages = new[]
                {
                    BuildStage(root.transform, false, NerisiSetup.Prefab),
                    BuildStage(root.transform, true, NerisiSetup.ReefPrefab)
                };
                BuildInterface(root.transform, menu, stages);

                MusicSetup.AddToScene(scene);
                if (!EditorSceneManager.SaveScene(scene, ScenePath))
                    throw new BuildFailedException("Could not save the ART05 scene.");
                EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) }
                    .Concat(EditorBuildSettings.scenes.Where(item => item.path != ScenePath)).ToArray();
                AssetDatabase.SaveAssets();
            }
            finally
            {
                if (open.Length > 0)
                    EditorSceneManager.RestoreSceneManagerSetup(open);
            }
        }

        public static void InstallAndRebuild()
        {
            NerisiSetup.Install();
            Rebuild();
        }

        public static void RebuildAndBuildReview()
        {
            Rebuild();
            BuildReview();
        }

        [MenuItem("Atlantis/Character Selection/Build Windows Review")]
        public static void BuildReview()
        {
            const string folder = "Builds/ATL-ART05";
            Directory.CreateDirectory(folder);
            bool timings = PlayerSettings.enableFrameTimingStats;
            bool background = PlayerSettings.runInBackground;
            var mode = PlayerSettings.fullScreenMode;
            int width = PlayerSettings.defaultScreenWidth, height = PlayerSettings.defaultScreenHeight;
            BuildReport report;
            try
            {
                PlayerSettings.enableFrameTimingStats = true;
                PlayerSettings.runInBackground = true;
                PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
                PlayerSettings.defaultScreenWidth = 1920;
                PlayerSettings.defaultScreenHeight = 1080;
                report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    target = BuildTarget.StandaloneWindows64,
                    locationPathName = folder + "/ProjectAtlantis.exe",
                    scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray(),
                    extraScriptingDefines = new[] { "ATLANTIS_ART05_REVIEW" }
                });
            }
            finally
            {
                PlayerSettings.enableFrameTimingStats = timings;
                PlayerSettings.runInBackground = background;
                PlayerSettings.fullScreenMode = mode;
                PlayerSettings.defaultScreenWidth = width;
                PlayerSettings.defaultScreenHeight = height;
            }

            if (report.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException($"ATL-ART05 Windows build {report.summary.result}.");
            File.WriteAllText(folder + "/ATL-ART05.cmd", "@echo off\r\n" +
                "start \"\" \"%~dp0ProjectAtlantis.exe\" -atlantisSaveRoot \"%~dp0TestSaves\" -logFile \"%~dp0TestPlayer.log\"\r\n");
            Debug.Log($"[ATL-ART05] Windows build {report.summary.totalSize} bytes in {report.summary.totalTime}.");
        }

        private static void SetupRenderSettings()
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = ColorOf("#7A8A9F");
            RenderSettings.ambientEquatorColor = ColorOf("#465672");
            RenderSettings.ambientGroundColor = ColorOf("#354155");
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = ColorOf("#26394F");
            RenderSettings.fogStartDistance = 5.0f;
            RenderSettings.fogEndDistance = 12.8f;
            RenderSettings.reflectionIntensity = 0.25f;

            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(Content + "SelectionGrade.asset");
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, Content + "SelectionGrade.asset");
            }
            if (!profile.TryGet(out Bloom bloom))
                bloom = profile.Add<Bloom>();
            bloom.threshold.Override(1.03f);
            bloom.intensity.Override(0.26f);
            bloom.scatter.Override(0.59f);
            if (!profile.TryGet(out Tonemapping tone))
                tone = profile.Add<Tonemapping>();
            tone.mode.Override(TonemappingMode.Neutral);
            if (!profile.TryGet(out ColorAdjustments grade))
                grade = profile.Add<ColorAdjustments>();
            grade.postExposure.Override(0.18f);
            grade.contrast.Override(8f);
            grade.saturation.Override(8f);
            foreach (var item in profile.components)
            {
                if (!AssetDatabase.Contains(item))
                    AssetDatabase.AddObjectToAsset(item, profile);
                EditorUtility.SetDirty(item);
            }
            EditorUtility.SetDirty(profile);

            var volume = new GameObject("Underwater Grade").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = profile;
        }

        private static CharacterSelectionStage BuildStage(Transform root, bool reef, string characterPath)
        {
            string theme = reef ? "Reef" : "Ruins";
            var stage = Child(root, reef ? "Reef Keeper Stage" : "Explorer Stage");
            stage.localPosition = new Vector3(reef ? 48f : -48f, 0f, 0f);
            var preview = stage.gameObject.AddComponent<CharacterSelectionStage>();

            var camera = Child(stage, "Preview Camera").gameObject.AddComponent<Camera>();
            camera.enabled = false;
            camera.depth = -10;
            camera.nearClipPlane = 0.12f;
            camera.farClipPlane = 17f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = ColorOf(reef ? "#392647" : "#16364A");
            camera.allowMSAA = false;
            camera.allowHDR = true;
            camera.usePhysicalProperties = true;
            camera.sensorSize = new Vector2(36, 24);
            camera.focalLength = 42f;
            camera.gateFit = Camera.GateFitMode.Vertical;
            var cameraData = camera.GetUniversalAdditionalCameraData();
            cameraData.renderPostProcessing = true;
            cameraData.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            cameraData.requiresColorOption = CameraOverrideOption.Off;
            cameraData.requiresDepthOption = CameraOverrideOption.Off;
            cameraData.volumeLayerMask = 1;

            var pivot = Child(stage, "Character Pivot");
            var model = (GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(characterPath), pivot);
            var character = model.GetComponent<AtlanteanCharacter>();
            Material membrane = MaterialAsset(theme + "Membrane", "Atlantis/Character Selection/Membrane");
            membrane.SetColor("_Tint", ColorOf(reef ? "#D0C9FA" : "#9AE8F7"));
            character.Bubble.GetComponent<Renderer>().sharedMaterial = membrane;

            Material water = MaterialAsset(theme + "Water", "Atlantis/Character Selection/Water");
            water.SetColor("_Abyss", ColorOf(reef ? "#110E29" : "#061C31"));
            water.SetColor("_Scattering", ColorOf(reef ? "#5B497C" : "#1A6684"));
            water.SetColor("_Rays", ColorOf(reef ? "#F6B6CF" : "#95F5EA"));
            water.SetFloat("_Seed", reef ? 0.74f : 0.15f);
            Primitive(stage, "Deep Water", PrimitiveType.Quad, new Vector3(0, 1.2f, -10.4f), new Vector3(26, 15, 1), water);

            Material sand = MaterialAsset(theme + "Sand", "Atlantis/Character Selection/Caustics");
            sand.SetColor("_Stone", ColorOf(reef ? "#3C2C4A" : "#183848"));
            sand.SetColor("_Light", ColorOf(reef ? "#785F9B" : "#459A9A"));
            Primitive(stage, "Seabed", PrimitiveType.Cube, new Vector3(0, -0.184f, -3.9f), new Vector3(23, 0.17f, 16), sand);

            Material stone = Lit(theme + "Pedestal", reef ? "#4E3D63" : "#274A59", 0.43f);
            Material inlay = Lit(theme + "Engraving", reef ? "#BE8797" : "#73AAA7", 0.59f);
            inlay.EnableKeyword("_EMISSION");
            inlay.SetColor("_EmissionColor", ColorOf(reef ? "#AF6287" : "#66BDB7") * 0.38f);
            Primitive(stage, "Stone Foundation", PrimitiveType.Cylinder,
                new Vector3(0, -0.058f, -0.045f), new Vector3(1.18f, 0.055f, 1.13f), stone);
            var contact = Primitive(stage, "Foot Contact", PrimitiveType.Quad,
                new Vector3(0, -0.0011f, 0.044f), new Vector3(1.03f, 0.83f, 1),
                MaterialAsset("FootContact", "Atlantis/Character Selection/Contact"));
            contact.localRotation = Quaternion.Euler(90, 0, 0);
            Ring(stage, "Outer Engraving", 0.546f, 0.0042f, -0.0014f, inlay);
            Ring(stage, "Inner Engraving", 0.522f, 0.0017f, -0.0013f, inlay);

            for (int i = 0; i < 12; i++)
            {
                float angle = i * Mathf.PI / 6f;
                var mark = Primitive(stage, "Engraving", PrimitiveType.Cube,
                    new Vector3(Mathf.Cos(angle) * 0.534f, -0.001f, Mathf.Sin(angle) * 0.50f - 0.045f),
                    new Vector3(0.019f, 0.001f, 0.013f), inlay);
                mark.localRotation = Quaternion.Euler(0, -angle * Mathf.Rad2Deg + 45f, 0);
            }

            Material scenery = MaterialAsset(theme + "Scenery", "Atlantis/Character Selection/Scenery");
            scenery.SetColor("_Haze", ColorOf(reef ? "#392B5A" : "#1A4E63"));
            scenery.SetColor("_Rim", ColorOf(reef ? "#C783BF" : "#53BBB9"));
            CharacterSelectionScenery.Build(stage, reef, Content + theme + "Scenery.asset", scenery);

            Light key = Point(stage, "Soft Key", new Vector3(0.70f, 1.97f, 1.96f),
                ColorOf(reef ? "#FFF4E8" : "#FFF4DF"), 7.4f, 7f);
            Point(stage, "Water Fill", new Vector3(-1.43f, 0.80f, 1.19f),
                ColorOf(reef ? "#D2C0FC" : "#92DCEB"), 2.2f, 6f);
            Point(stage, "Colored Rim", new Vector3(-0.60f, 1.65f, -0.54f),
                ColorOf(reef ? "#F5A7E3" : "#86F4EC"), 6.2f, 6f);
            Point(stage, "Distant Glow", new Vector3(0.42f, 2.4f, -4.2f),
                ColorOf(reef ? "#D29BFF" : "#6CE1E8"), 6.0f, 8.3f);

            Material glint = MaterialAsset(theme + "Glints", "Atlantis/Character Selection/Glints");
            glint.SetColor("_Tint", ColorOf(reef ? "#F4AADF" : "#A0F9F4") * 1.4f);
            Particles(stage, "Slow Air Bubbles", glint, false, 0.039f);
            Particles(stage, "Drifting Plankton", glint, false, 0.012f);
            var burst = Particles(stage, "Selection Burst", glint, true, 0.061f);
            preview.Configure(camera, character, pivot, key, burst, reef ? 16.5f : -16.5f,
                reef ? NerisiClip.Cheer : NerisiClip.Wave,
                reef ? AtlanteanPlayerVisual.CharacterChoice.ReefKeeper : AtlanteanPlayerVisual.CharacterChoice.Nerisi);
            return preview;
        }

        private static ParticleSystem Particles(Transform stage, string name, Material material, bool burst, float size)
        {
            Transform emitter = Child(stage, name);
            emitter.localPosition = burst ? new Vector3(0, 0.63f, 0.17f) : new Vector3(0, 0.48f, -1.7f);
            var system = emitter.gameObject.AddComponent<ParticleSystem>();
            var main = system.main;
            main.loop = !burst;
            main.playOnAwake = !burst;
            main.useUnscaledTime = true;
            if (!burst)
                main.prewarm = true;
            main.maxParticles = burst ? 24 : 56;
            main.startLifetime = burst ? new ParticleSystem.MinMaxCurve(0.65f, 1.35f) : new ParticleSystem.MinMaxCurve(5, 9);
            main.startSpeed = burst ? new ParticleSystem.MinMaxCurve(0.13f, 0.56f) : new ParticleSystem.MinMaxCurve(0.02f, 0.10f);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.53f, size * 1.43f);
            main.startColor = new Color(1, 1, 1, burst ? 0.85f : size > 0.02f ? 0.45f : 0.32f);
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            var emission = system.emission;
            emission.rateOverTime = burst ? 0 : size > 0.02f ? 3.1f : 5.2f;
            var shape = system.shape;
            shape.shapeType = burst ? ParticleSystemShapeType.Sphere : ParticleSystemShapeType.Box;
            shape.radius = 0.59f;
            shape.scale = burst ? Vector3.one : new Vector3(6.7f, 2.6f, 6f);
            var velocity = system.velocityOverLifetime;
            velocity.enabled = true;
            velocity.x = new ParticleSystem.MinMaxCurve(-0.03f, 0.037f);
            velocity.y = new ParticleSystem.MinMaxCurve(0.064f, burst ? 0.29f : 0.16f);
            velocity.z = new ParticleSystem.MinMaxCurve(-0.02f, 0.02f);
            var color = system.colorOverLifetime;
            color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, 0.16f),
                    new GradientAlphaKey(0.88f, 0.67f), new GradientAlphaKey(0, 1) });
            color.color = gradient;
            system.GetComponent<ParticleSystemRenderer>().sharedMaterial = material;
            return system;
        }

        private static void BuildInterface(Transform root, CinematicCharacterSelection menu, CharacterSelectionStage[] stages)
        {
            var screen = Child(root, "Screen");
            var camera = screen.gameObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.cullingMask = 0;
            camera.allowHDR = false;
            camera.allowMSAA = false;
            camera.depth = 0;
            screen.gameObject.AddComponent<AudioListener>();
            var audio = Child(screen, "Menu Audio").gameObject;
            var ambience = audio.AddComponent<AudioSource>();
            ambience.playOnAwake = false;
            ambience.spatialBlend = 0f;
            ambience.loop = true;
            var sounds = audio.AddComponent<AudioSource>();
            sounds.playOnAwake = false;
            sounds.spatialBlend = 0f;

            var canvas = new GameObject("Character Selection Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvas.transform.SetParent(root, false);
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1;
            Transform ui = canvas.transform;

            var backdrop = Panel(ui, "Diagonal Water Composite", 0.5f, 0.5f, 0, 0);
            Stretch(backdrop);
            var raw = backdrop.gameObject.AddComponent<RawImage>();
            raw.raycastTarget = false;
            raw.material = MaterialAsset("Display", "Atlantis/Character Selection/Composite");

            Font serif = Load<Font>(Content + "Typography/CrimsonText-SemiBold.ttf");
            var picker = Group(ui, "Picker");
            var title = Label(picker.transform, serif, "KARAKTERİNİ SEÇ", 60, Cream, 0.5f, 0.933f, 750, 84);
            Shadow(title);
            Crest(picker.transform, 0.5f, 0.879f, 0.85f, Gold);

            var left = Name(picker.transform, serif, "Keşifçi", Aqua, 0.259f);
            var right = Name(picker.transform, serif, "Mercan Bekçisi", Coral, 0.741f);
            var start = Button(picker.transform, serif, "Oyuna başla", 0.5f, 0.078f, out var startFill, out var border, out var startLabel);
            var back = Label(picker.transform, serif, "‹   Geri dön", 29, Cream, 0.078f, 0.078f, 162, 55);
            Shadow(back);

            var landing = Group(ui, "Title");
            landing.alpha = 0;
            Crest(landing.transform, 0.5f, 0.686f, 1.55f, Aqua);
            Label(landing.transform, serif, "ATLANTIS", 96, Cream, 0.5f, 0.606f, 720, 130);
            Crest(landing.transform, 0.5f, 0.530f, 0.80f, Gold);
            var enter = Button(landing.transform, serif, "Karakter seç", 0.5f, 0.389f,
                out var titleFill, out _, out var enterLabel);
            var quit = Label(landing.transform, serif, "Çıkış", 30, Cream, 0.5f, 0.302f, 190, 56);

            menu.Configure(stages, new[] { left, right }, raw, picker, landing, start, back.rectTransform, enter,
                quit.rectTransform, startFill, border, titleFill, startLabel, back, enterLabel, quit, ambience, sounds);
        }

        private static CinematicCharacterSelection.ChoiceLabel Name(Transform parent, Font font, string name, Color accent, float x)
        {
            var holder = Panel(parent, name + " Nameplate", x, 0.154f, 440, 96);
            var label = Label(holder, font, name, 50, Cream, 0.5f, 0.50f, 440, 75);
            Shadow(label);
            var mark = Bar(holder, "Selection Jewel", new Color(accent.r, accent.g, accent.b, 0f), 0.5f, 0.94f, 8f, 8f);
            mark.rectTransform.localRotation = Quaternion.Euler(0, 0, 45);
            var line = Bar(holder, "Name Underline", new Color(accent.r, accent.g, accent.b, 0.32f), 0.5f, 0.09f, 90, 1.5f);
            return new CinematicCharacterSelection.ChoiceLabel { Name = label, Underline = line, Marker = mark, Accent = accent };
        }

        private static RectTransform Button(Transform parent, Font font, string name, float x, float y,
            out Image fill, out Image border, out Text label)
        {
            var rect = Panel(parent, name + " Button", x, y, 288, 64);
            border = Bar(rect, "Border", Gold, 0.5f, 0.5f, 276, 53);
            fill = Bar(rect, "Inset", ColorOf("#102735"), 0.5f, 0.5f, 273, 50);
            label = Label(rect, font, name, 31, Cream, 0.5f, 0.51f, 248, 55);
            foreach (float edge in new[] { 0.022f, 0.978f })
            {
                var bead = Bar(rect, "Inlay", Gold, edge, 0.5f, 7, 7);
                bead.rectTransform.localRotation = Quaternion.Euler(0, 0, 45);
            }
            return rect;
        }

        private static void Crest(Transform parent, float x, float y, float size, Color tint)
        {
            var crest = Panel(parent, "Atlantis Inlay", x, y, 318 * size, 28 * size);
            Bar(crest, "Left Rule", tint, 0.265f, 0.5f, 123 * size, size);
            Bar(crest, "Right Rule", tint, 0.735f, 0.5f, 123 * size, size);
            var outer = Bar(crest, "Center Diamond", tint, 0.5f, 0.5f, 13 * size, 13 * size);
            outer.rectTransform.localRotation = Quaternion.Euler(0, 0, 45);
            var inner = Bar(crest, "Center Cut", ColorOf("#1C374A"), 0.5f, 0.5f, 7.8f * size, 7.8f * size);
            inner.rectTransform.localRotation = outer.rectTransform.localRotation;
            foreach (float edge in new[] { 0.438f, 0.562f })
            {
                var dot = Bar(crest, "Small Diamond", tint, edge, 0.5f, 4 * size, 4 * size);
                dot.rectTransform.localRotation = outer.rectTransform.localRotation;
            }
        }

        private static Text Label(Transform parent, Font font, string text, int size, Color color, float x, float y, float w, float h)
        {
            var label = Panel(parent, text, x, y, w, h).gameObject.AddComponent<Text>();
            label.font = font;
            label.text = text;
            label.fontSize = size;
            label.color = color;
            label.alignment = TextAnchor.MiddleCenter;
            label.raycastTarget = false;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            return label;
        }

        private static void Shadow(Text label)
        {
            var shadow = label.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0, 0.03f, 0.06f, 0.79f);
            shadow.effectDistance = new Vector2(1, -2);
        }

        private static RectTransform Panel(Transform parent, string name, float x, float y, float w, float h)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(x, y);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(w, h);
            return rect;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        private static CanvasGroup Group(Transform parent, string name)
        {
            var group = Panel(parent, name, 0.5f, 0.5f, 0, 0);
            Stretch(group);
            return group.gameObject.AddComponent<CanvasGroup>();
        }

        private static Image Bar(Transform parent, string name, Color color, float x, float y, float w, float h)
        {
            var image = Panel(parent, name, x, y, w, h).gameObject.AddComponent<Image>();
            image.raycastTarget = false;
            image.color = color;
            return image;
        }

        private static Transform Child(Transform parent, string name)
        {
            Transform item = new GameObject(name).transform;
            item.SetParent(parent, false);
            return item;
        }

        private static Transform Primitive(Transform parent, string name, PrimitiveType shape, Vector3 position,
            Vector3 scale, Material material)
        {
            var item = GameObject.CreatePrimitive(shape);
            Object.DestroyImmediate(item.GetComponent<Collider>());
            item.name = name;
            item.transform.SetParent(parent, false);
            item.transform.localPosition = position;
            item.transform.localScale = scale;
            var renderer = item.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return item.transform;
        }

        private static void Ring(Transform parent, string name, float radius, float width, float y, Material material)
        {
            var line = Child(parent, name).gameObject.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.loop = true;
            line.numCornerVertices = 2;
            line.positionCount = 72;
            line.widthMultiplier = width;
            line.sharedMaterial = material;
            line.shadowCastingMode = ShadowCastingMode.Off;
            for (int i = 0; i < line.positionCount; i++)
            {
                float t = i * (2f * Mathf.PI / line.positionCount);
                line.SetPosition(i, new Vector3(Mathf.Cos(t) * radius, y, Mathf.Sin(t) * radius * 0.93f - 0.045f));
            }
        }

        private static Material Lit(string name, string tint, float smoothness)
        {
            var material = MaterialAsset(name, "Universal Render Pipeline/Lit");
            material.SetColor("_BaseColor", ColorOf(tint));
            material.SetFloat("_Smoothness", smoothness);
            return material;
        }

        private static Material MaterialAsset(string name, string shader)
        {
            string path = Content + name + ".mat";
            Material result = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (result == null)
            {
                result = new Material(Shader.Find(shader) ?? throw new InvalidOperationException("Missing shader " + shader));
                AssetDatabase.CreateAsset(result, path);
            }
            EditorUtility.SetDirty(result);
            return result;
        }

        private static Light Point(Transform parent, string name, Vector3 position, Color tint, float intensity, float range)
        {
            var light = Child(parent, name).gameObject.AddComponent<Light>();
            light.transform.localPosition = position;
            light.type = LightType.Point;
            light.range = range;
            light.intensity = intensity;
            light.color = tint;
            return light;
        }

        private static T Load<T>(string path) where T : Object => AssetDatabase.LoadAssetAtPath<T>(path)
            ?? throw new InvalidOperationException("ART05 asset is missing: " + path);

        private static Color ColorOf(string hex) =>
            ColorUtility.TryParseHtmlString(hex, out Color result) ? result : throw new ArgumentException(hex);
    }
}
