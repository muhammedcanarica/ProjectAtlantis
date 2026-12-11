using System.IO;
using System.Linq;
using Atlantis.Player.Editor;
using Atlantis.Presentation;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace Atlantis.Tests.EditMode
{
    // ATL-A01: category rules, data and import settings of the dynamic music.
    public class MusicTests
    {
        [Test]
        public void PriorityIsAncientRuinsThenUnderwaterThenSurface()
        {
            Assert.That(MusicEnvironment.Resolve(false, MusicCategory.Surface), Is.EqualTo(MusicCategory.Surface));
            Assert.That(MusicEnvironment.Resolve(true, MusicCategory.Surface), Is.EqualTo(MusicCategory.Underwater));
            Assert.That(MusicEnvironment.Resolve(true, MusicCategory.AncientRuins), Is.EqualTo(MusicCategory.AncientRuins));
            Assert.That(MusicEnvironment.Resolve(false, MusicCategory.AncientRuins), Is.EqualTo(MusicCategory.AncientRuins));
        }

        [Test]
        public void DivingSwitchesOnlyAfterTheSettleTime()
        {
            var environment = new MusicEnvironment();
            environment.Reset(-1f, MusicCategory.Surface);
            Assert.That(environment.Current, Is.EqualTo(MusicCategory.Surface));

            Assert.That(environment.Update(3f, MusicCategory.Surface, 1f), Is.False);
            Assert.That(environment.IsUnderwater, Is.True);
            Assert.That(environment.Update(3f, MusicCategory.Surface, 1f), Is.False);
            Assert.That(environment.Update(3f, MusicCategory.Surface, 1f), Is.True);
            Assert.That(environment.Current, Is.EqualTo(MusicCategory.Underwater));
        }

        [Test]
        public void BobbingAtTheSurfaceNeverChangesTheMusic()
        {
            var environment = new MusicEnvironment();
            environment.Reset(-1f, MusicCategory.Surface);
            // Head dips and breaks the surface every half second for a minute.
            for (int i = 0; i < 120; i++)
                Assert.That(environment.Update(i % 2 == 0 ? 1.2f : -0.6f, MusicCategory.Surface, 0.5f), Is.False);
            Assert.That(environment.Current, Is.EqualTo(MusicCategory.Surface));

            environment.Reset(2f, MusicCategory.Surface);
            // Within the hysteresis band the water state itself never flips.
            for (int i = 0; i < 120; i++)
                Assert.That(environment.Update(i % 2 == 0 ? 0.2f : -0.2f, MusicCategory.Surface, 1f), Is.False);
            Assert.That(environment.Current, Is.EqualTo(MusicCategory.Underwater));
        }

        [Test]
        public void ZoneBoxUsesItsTransform()
        {
            var host = new GameObject("Zone");
            try
            {
                host.transform.SetPositionAndRotation(new Vector3(10f, -20f, 5f), Quaternion.Euler(0f, 45f, 0f));
                var zone = host.AddComponent<MusicZone>();
                zone.Configure(MusicCategory.AncientRuins, new Vector3(4f, 4f, 20f));
                Assert.That(zone.Contains(new Vector3(10f, -20f, 5f)), Is.True);
                Assert.That(zone.Contains(host.transform.TransformPoint(new Vector3(0f, 0f, 9.5f))), Is.True);
                Assert.That(zone.Contains(new Vector3(10f, -20f, 5f) + Vector3.forward * 9.5f), Is.False);
                Assert.That(zone.Contains(new Vector3(10f, -17.5f, 5f)), Is.False);
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void VolumeConvertsToMixerDecibels()
        {
            Assert.That(MusicManager.ToDecibels(1f), Is.EqualTo(0f).Within(0.001f));
            Assert.That(MusicManager.ToDecibels(0.5f), Is.EqualTo(-6.0206f).Within(0.001f));
            Assert.That(MusicManager.ToDecibels(0f), Is.EqualTo(-80f));
        }

        [Test]
        public void MusicImportsStreamAsStereoVorbisAtEightyPercent()
        {
            string[] guids = AssetDatabase.FindAssets("t:AudioClip", new[] { MusicSetup.MusicFolder });
            Assert.That(guids, Is.Not.Empty);
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var importer = (AudioImporter)AssetImporter.GetAtPath(path);
                AudioImporterSampleSettings settings = importer.defaultSampleSettings;
                Assert.That(settings.loadType, Is.EqualTo(AudioClipLoadType.Streaming), path);
                Assert.That(settings.compressionFormat, Is.EqualTo(AudioCompressionFormat.Vorbis), path);
                Assert.That(settings.quality, Is.EqualTo(0.8f).Within(0.001f), path);
                Assert.That(settings.sampleRateSetting, Is.EqualTo(AudioSampleRateSetting.PreserveSampleRate), path);
                Assert.That(importer.forceToMono, Is.False, path);
                Assert.That(AssetDatabase.LoadAssetAtPath<AudioClip>(path).channels, Is.EqualTo(2), path);
            }
        }

        [Test]
        public void MixerHasTheFourGroupsAndExposedVolumes()
        {
            var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MusicSetup.MixerPath);
            Assert.That(mixer, Is.Not.Null);
            Assert.That(mixer.FindMatchingGroups("Master").Select(group => group.name),
                Is.EquivalentTo(new[] { "Master", "Music", "SFX", "Ambience" }));
            string yaml = File.ReadAllText(MusicSetup.MixerPath);
            foreach (string channel in new[] { "Master", "Music", "SFX", "Ambience" })
                StringAssert.Contains($"name: {channel}Volume", yaml);
        }

        [Test]
        public void PrefabHasTracksForEveryCategoryAndAnEightSecondCrossfade()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(MusicSetup.PrefabPath);
            var manager = prefab.GetComponent<MusicManager>();
            using var serialized = new SerializedObject(manager);
            Assert.That(serialized.FindProperty("crossfadeSeconds").floatValue, Is.EqualTo(8f));
            Assert.That(serialized.FindProperty("silenceSeconds").vector2Value, Is.EqualTo(new Vector2(30f, 60f)));
            var music = (AudioMixerGroup)serialized.FindProperty("musicGroup").objectReferenceValue;
            Assert.That(music != null && music.name == "Music", Is.True);
            foreach (string field in new[] { "surfaceTracks", "underwaterTracks", "ancientRuinsTracks" })
            {
                SerializedProperty tracks = serialized.FindProperty(field);
                Assert.That(tracks.arraySize, Is.GreaterThanOrEqualTo(1), field);
                Assert.That(tracks.GetArrayElementAtIndex(0).objectReferenceValue, Is.Not.Null, field);
            }
        }

        [Test]
        public void GameScenesCarryTheMusicManagerAndCoralGardensMarksTheRuins()
        {
            string prefabGuid = AssetDatabase.AssetPathToGUID(MusicSetup.PrefabPath);
            string zoneGuid = AssetDatabase.FindAssets("MusicZone t:MonoScript")
                .Single(guid => AssetDatabase.GUIDToAssetPath(guid).EndsWith("/MusicZone.cs"));
            foreach (string scene in new[] { "CharacterSelection", "Prototype_CoralGardens" })
                StringAssert.Contains(prefabGuid, File.ReadAllText($"Assets/Atlantis/Scenes/{scene}.unity"), scene);
            string coral = File.ReadAllText("Assets/Atlantis/Scenes/Prototype_CoralGardens.unity");
            StringAssert.Contains(zoneGuid, coral);
            StringAssert.Contains(MusicSetup.RuinsZoneName, coral);
        }
    }
}
