using System;
using System.Linq;
using System.Reflection;
using Atlantis.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;

namespace Atlantis.Player.Editor
{
    // ATL-A01: music import settings, the Master/Music/SFX/Ambience mixer, the Music Manager prefab and its scenes.
    internal static class MusicSetup
    {
        internal const string AudioFolder = "Assets/Audio";
        internal const string MusicFolder = AudioFolder + "/Music";
        internal const string MixerPath = AudioFolder + "/AtlantisMixer.mixer";
        internal const string PrefabPath = AudioFolder + "/MusicManager.prefab";
        internal const string ManagerName = "Music Manager";
        internal const string RuinsZoneName = "Music Zone - Ancient Ruins";
        internal static readonly string[] Channels = { "Music", "SFX", "Ambience" };
        internal static readonly Vector2 RuinsCenter = new(-80f, 60f);
        // Underwater only: the box tops out 2 m below the surface (y = 0) so the boat above keeps its music.
        internal static readonly Vector3 RuinsZoneSize = new(64f, 88f, 64f);

        // First assignment of the shipped Suno tracks; more tracks are added in the prefab's Inspector.
        private static readonly (string file, MusicCategory category)[] Tracks =
        {
            ("Where the Ocean Sleeps", MusicCategory.Surface),
            ("Beneath the Blue", MusicCategory.Underwater),
            ("Echoes of a Forgotten World", MusicCategory.AncientRuins)
        };

        private static readonly string[] Scenes =
        {
            "Assets/Atlantis/Scenes/CharacterSelection.unity",
            "Assets/Atlantis/Scenes/Prototype_CoralGardens.unity"
        };

        [MenuItem("Atlantis/Audio/Set Up Music")]
        public static void SetUp()
        {
            ConfigureMusicImports();
            AudioMixer mixer = EnsureMixer();
            GameObject prefab = EnsurePrefab(mixer);
            SceneSetup[] open = EditorSceneManager.GetSceneManagerSetup();
            try
            {
                foreach (string path in Scenes)
                {
                    Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                    AddToScene(scene, prefab);
                    if (!EditorSceneManager.SaveScene(scene))
                        throw new InvalidOperationException($"Could not save {path}.");
                }
            }
            finally
            {
                if (open.Length > 0)
                    EditorSceneManager.RestoreSceneManagerSetup(open);
            }
            AssetDatabase.SaveAssets();
        }

        // Batch entry: Unity.exe -batchmode -executeMethod Atlantis.Player.Editor.MusicSetup.SetUpBatch
        public static void SetUpBatch()
        {
            try
            {
                SetUp();
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        // Scene builders call this so a rebuilt scene keeps its music.
        internal static void AddToScene(Scene scene)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab != null)
                AddToScene(scene, prefab);
        }

        private static void AddToScene(Scene scene, GameObject prefab)
        {
            GameObject[] roots = scene.GetRootGameObjects();
            if (!roots.Any(root => root.GetComponent<MusicManager>() != null))
            {
                var manager = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                manager.name = ManagerName;
            }
            if (!scene.path.EndsWith("Prototype_CoralGardens.unity") ||
                roots.Any(root => root.GetComponent<MusicZone>() != null))
                return;

            var zone = new GameObject(RuinsZoneName);
            SceneManager.MoveGameObjectToScene(zone, scene);
            zone.transform.position = new Vector3(RuinsCenter.x, -2f - RuinsZoneSize.y * 0.5f, RuinsCenter.y);
            zone.AddComponent<MusicZone>().Configure(MusicCategory.AncientRuins, RuinsZoneSize);
            EditorSceneManager.MarkSceneDirty(scene);
        }

        internal static void ConfigureMusicImports()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:AudioClip", new[] { MusicFolder }))
            {
                var importer = (AudioImporter)AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid));
                if (MusicImport.Apply(importer))
                    importer.SaveAndReimport();
            }
        }

        private static GameObject EnsurePrefab(AudioMixer mixer)
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (existing != null)
                return existing;

            var root = new GameObject(ManagerName);
            try
            {
                var manager = root.AddComponent<MusicManager>();
                using var serialized = new SerializedObject(manager);
                serialized.FindProperty("mixer").objectReferenceValue = mixer;
                serialized.FindProperty("musicGroup").objectReferenceValue = Group(mixer, "Music");
                serialized.FindProperty("sfxGroup").objectReferenceValue = Group(mixer, "SFX");
                serialized.FindProperty("ambienceGroup").objectReferenceValue = Group(mixer, "Ambience");
                foreach (MusicCategory category in Enum.GetValues(typeof(MusicCategory)))
                {
                    AudioClip[] clips = Tracks.Where(track => track.category == category)
                        .Select(track => AssetDatabase.LoadAssetAtPath<AudioClip>($"{MusicFolder}/{track.file}.wav"))
                        .Where(clip => clip != null).ToArray();
                    string field = category switch
                    {
                        MusicCategory.Underwater => "underwaterTracks",
                        MusicCategory.AncientRuins => "ancientRuinsTracks",
                        _ => "surfaceTracks"
                    };
                    SerializedProperty list = serialized.FindProperty(field);
                    list.arraySize = clips.Length;
                    for (int i = 0; i < clips.Length; i++)
                        list.GetArrayElementAtIndex(i).objectReferenceValue = clips[i];
                }
                serialized.ApplyModifiedPropertiesWithoutUndo();
                return PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static AudioMixerGroup Group(AudioMixer mixer, string name) =>
            mixer.FindMatchingGroups("Master/" + name).FirstOrDefault(group => group.name == name);

        // Unity has no public API for building a mixer, so this drives the editor's own (internal) mixer controller.
        private static AudioMixer EnsureMixer()
        {
            var existing = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
            if (existing != null)
                return existing;

            const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance |
                BindingFlags.Static;
            Assembly editor = typeof(UnityEditor.Editor).Assembly;
            Type controllerType = editor.GetType("UnityEditor.Audio.AudioMixerController", true);
            Type groupType = editor.GetType("UnityEditor.Audio.AudioMixerGroupController", true);
            Type pathType = editor.GetType("UnityEditor.Audio.AudioGroupParameterPath", true);

            MethodInfo Method(Type type, string name) => type.GetMethod(name, Any) ??
                throw new MissingMethodException(type.FullName, name);

            var mixer = (AudioMixer)Method(controllerType, "CreateMixerControllerAtPath").Invoke(null,
                new object[] { MixerPath });
            object master = controllerType.GetProperty("masterGroup", Any)!.GetValue(mixer);
            MethodInfo createGroup = Method(controllerType, "CreateNewGroup");
            MethodInfo addChild = Method(controllerType, "AddChildToParent");
            MethodInfo addExposed = Method(controllerType, "AddExposedParameter");
            MethodInfo volumeGuid = Method(groupType, "GetGUIDForVolume");
            PropertyInfo exposedProperty = controllerType.GetProperty("exposedParameters", Any)!;

            void Expose(object group, string name)
            {
                var guid = (GUID)volumeGuid.Invoke(group, null);
                addExposed.Invoke(mixer, new[] { Activator.CreateInstance(pathType, group, guid) });
                var exposed = (Array)exposedProperty.GetValue(mixer);
                for (int i = 0; i < exposed.Length; i++)
                {
                    object parameter = exposed.GetValue(i);
                    Type parameterType = parameter.GetType();
                    if (!guid.Equals(parameterType.GetField("guid", Any)!.GetValue(parameter)))
                        continue;
                    parameterType.GetField("name", Any)!.SetValue(parameter, name);
                    exposed.SetValue(parameter, i);
                }
                exposedProperty.SetValue(mixer, exposed);
            }

            Expose(master, "MasterVolume");
            foreach (string name in Channels)
            {
                object group = createGroup.Invoke(mixer, new object[] { name, false });
                addChild.Invoke(mixer, new[] { group, master });
                Expose(group, name + "Volume");
            }
            EditorUtility.SetDirty(mixer);
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(MixerPath);
            return AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
        }
    }

    // Long music streams from disk as Vorbis 80 %, stereo, at the source sample rate.
    internal sealed class MusicImport : AssetPostprocessor
    {
        internal const float Quality = 0.8f;

        private void OnPreprocessAudio()
        {
            // Only a new file gets the defaults; later Inspector changes are kept.
            if (assetImporter.importSettingsMissing && assetPath.StartsWith(MusicSetup.MusicFolder + "/"))
                Apply((AudioImporter)assetImporter);
        }

        internal static bool Apply(AudioImporter importer)
        {
            AudioImporterSampleSettings settings = importer.defaultSampleSettings;
            bool changed = settings.loadType != AudioClipLoadType.Streaming ||
                settings.compressionFormat != AudioCompressionFormat.Vorbis ||
                !Mathf.Approximately(settings.quality, Quality) ||
                settings.sampleRateSetting != AudioSampleRateSetting.PreserveSampleRate || importer.forceToMono;
            if (!changed)
                return false;
            settings.loadType = AudioClipLoadType.Streaming;
            settings.compressionFormat = AudioCompressionFormat.Vorbis;
            settings.quality = Quality;
            settings.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
            importer.defaultSampleSettings = settings;
            importer.forceToMono = false;
            return true;
        }
    }
}
