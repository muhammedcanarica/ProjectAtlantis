using System.Collections;
using System.Linq;
using Atlantis.Presentation;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.TestTools;

namespace Atlantis.Tests.PlayMode
{
    // ATL-A01: crossfades, category requests, silence, volume and the listener's surroundings.
    // Managers are disabled and ticked by hand so the fades do not depend on the frame rate.
    public class MusicPlayModeTests
    {
        private const string MixerPath = "Assets/Audio/AtlantisMixer.mixer";
        private const string PrefabPath = "Assets/Audio/MusicManager.prefab";
        private const string MusicVolumeKey = "Atlantis.Audio.Volume.Music";

        private AudioClip surface, underwater, ruins, shortSurface;
        private GameObject ears;
        private bool hadVolume;
        private float savedVolume;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            if (MusicManager.Instance != null)
                Object.Destroy(MusicManager.Instance.gameObject);
            yield return null;
            ears = new GameObject("Music test listener", typeof(AudioListener));
            hadVolume = PlayerPrefs.HasKey(MusicVolumeKey);
            savedVolume = PlayerPrefs.GetFloat(MusicVolumeKey, 1f);
            surface = Clip("Surface test", 30f);
            underwater = Clip("Underwater test", 30f);
            ruins = Clip("Ruins test", 30f);
            shortSurface = Clip("Short surface test", 0.3f);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (MusicManager manager in Object.FindObjectsByType<MusicManager>())
                Object.Destroy(manager.gameObject);
            foreach (MusicZone zone in Object.FindObjectsByType<MusicZone>())
                Object.Destroy(zone.gameObject);
            if (ears != null)
                Object.Destroy(ears);
            yield return null;
            foreach (AudioClip clip in new[] { surface, underwater, ruins, shortSurface })
                Object.Destroy(clip);
            if (hadVolume)
                PlayerPrefs.SetFloat(MusicVolumeKey, savedVolume);
            else
                PlayerPrefs.DeleteKey(MusicVolumeKey);
        }

        [UnityTest]
        public IEnumerator SecondManagerIsDestroyedAndTheFirstSurvivesSceneChanges()
        {
            var first = new GameObject("Music A").AddComponent<MusicManager>();
            var second = new GameObject("Music B").AddComponent<MusicManager>();
            yield return null;

            Assert.That(second == null, Is.True);
            Assert.That(MusicManager.Instance, Is.SameAs(first));
            Assert.That(first.gameObject.scene.name, Is.EqualTo("DontDestroyOnLoad"));
            Assert.That(Object.FindObjectsByType<MusicManager>().Length, Is.EqualTo(1));

#if UNITY_EDITOR
            var copy = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath));
            yield return null;
            Assert.That(copy == null, Is.True);
            Assert.That(MusicManager.Instance, Is.SameAs(first));
#endif
        }

        [UnityTest]
        public IEnumerator CategoryChangeCrossfadesOverTheConfiguredTime()
        {
            MusicManager music = Manager();
            Assert.That(music.CrossfadeSeconds, Is.EqualTo(8f));
            music.Request(MusicCategory.Surface);
            music.Tick(8f);
            AudioSource first = Playing(music, surface);
            float full = first.volume;
            Assert.That(full, Is.GreaterThan(0f));

            music.Request(MusicCategory.Underwater);
            music.Tick(4f);
            AudioSource second = Playing(music, underwater);
            Assert.That(first.clip, Is.SameAs(surface));
            Assert.That(first.volume, Is.EqualTo(full * 0.7071f).Within(0.01f));
            Assert.That(second.volume, Is.EqualTo(full * 0.7071f).Within(0.01f));

            music.Tick(4.01f);
            Assert.That(first.clip, Is.Null);
            Assert.That(first.isPlaying, Is.False);
            Assert.That(second.volume, Is.EqualTo(full).Within(0.0001f));
            Assert.That(music.Category, Is.EqualTo(MusicCategory.Underwater));
            Assert.That(music.CurrentClip, Is.SameAs(underwater));
            yield return null;
        }

        [UnityTest]
        public IEnumerator SameCategoryKeepsTheCurrentTrack()
        {
            MusicManager music = Manager();
            music.Request(MusicCategory.Surface);
            music.Tick(9f);
            AudioSource source = Playing(music, surface);
            float volume = source.volume;

            music.Request(MusicCategory.Surface);
            music.Tick(0.01f);
            Assert.That(Playing(music, surface), Is.SameAs(source));
            Assert.That(source.volume, Is.EqualTo(volume));
            Assert.That(music.Sources.Count(item => item.clip != null), Is.EqualTo(1));
            yield return null;
        }

        [UnityTest]
        public IEnumerator RequestsDuringACrossfadeStayStable()
        {
            MusicManager music = Manager();
            music.Request(MusicCategory.Surface);
            music.Tick(8f);
            music.Request(MusicCategory.Underwater);
            music.Tick(2f);
            music.Request(MusicCategory.AncientRuins);

            // The quiet, just-started underwater source is reused; the louder surface track keeps fading out.
            Assert.That(music.Sources.Select(item => item.clip), Is.EquivalentTo(new[] { surface, ruins }));
            Assert.That(music.CurrentClip, Is.SameAs(ruins));
            for (int i = 0; i < 20; i++)
            {
                music.Request(i % 2 == 0 ? MusicCategory.Underwater : MusicCategory.AncientRuins);
                music.Tick(0.1f);
                Assert.That(music.Sources.Count(item => item.clip != null), Is.LessThanOrEqualTo(2));
            }
            music.Tick(8.1f);
            Assert.That(music.Category, Is.EqualTo(MusicCategory.AncientRuins));
            Assert.That(music.Sources.Where(item => item.clip != null).Select(item => item.clip),
                Is.EqualTo(new[] { ruins }));
            yield return null;
        }

        [UnityTest]
        public IEnumerator MissingTracksPlayNothingWithoutErrors()
        {
            MusicManager music = Manager(configure: false);
            music.Configure(null, new AudioClip[] { null }, new AudioClip[0]);
            foreach (MusicCategory category in new[]
                { MusicCategory.Surface, MusicCategory.Underwater, MusicCategory.AncientRuins })
            {
                music.Request(category);
                music.Tick(9f);
                Assert.That(music.CurrentClip, Is.Null);
                Assert.That(music.Sources.All(item => item.clip == null), Is.True);
            }

            // A category without tracks fades out the one that had them.
            music.Configure(new[] { surface }, null, null);
            music.Request(MusicCategory.Surface);
            music.Tick(8f);
            Assert.That(music.CurrentClip, Is.SameAs(surface));
            music.Request(MusicCategory.Underwater);
            music.Tick(8.1f);
            Assert.That(music.CurrentClip, Is.Null);
            Assert.That(music.Sources.All(item => item.clip == null), Is.True);

            var empty = new GameObject("Empty music").AddComponent<MusicManager>();
            yield return null;
            Assert.That(empty == null, Is.True, "The duplicate guard still applies without tracks.");
        }

        [UnityTest]
        public IEnumerator FinishedTrackWaitsInSilenceUnlessTheSurroundingsChange()
        {
            MusicManager music = Manager();
            music.Configure(new[] { shortSurface }, new[] { underwater }, new[] { ruins });
            music.ConfigureSilence(true, 30f, 30f);
            music.CrossfadeSeconds = 0f;
            music.Request(MusicCategory.Surface);
            Assert.That(music.CurrentClip, Is.SameAs(shortSurface));

            yield return new WaitForSecondsRealtime(0.5f);
            music.Tick(0.5f);
            Assert.That(music.InSilence, Is.True);
            Assert.That(music.CurrentClip, Is.Null);
            music.Tick(10f);
            music.Request(MusicCategory.Surface);
            Assert.That(music.InSilence, Is.True, "The same category does not cut the silence short.");

            music.Tick(20.1f);
            Assert.That(music.InSilence, Is.False);
            Assert.That(music.CurrentClip, Is.SameAs(shortSurface), "After the silence the category plays again.");

            yield return new WaitForSecondsRealtime(0.5f);
            music.Tick(0.5f);
            Assert.That(music.InSilence, Is.True);
            music.Request(MusicCategory.Underwater);
            Assert.That(music.InSilence, Is.False);
            Assert.That(Playing(music, underwater).volume, Is.GreaterThan(0f), "Surroundings changes skip the silence.");

            music.ConfigureSilence(false, 30f, 60f);
            music.Configure(new[] { shortSurface }, new[] { shortSurface }, null);
            music.Request(MusicCategory.Surface);
            yield return new WaitForSecondsRealtime(0.5f);
            music.Tick(0.5f);
            Assert.That(music.InSilence, Is.False);
            Assert.That(music.CurrentClip, Is.SameAs(shortSurface), "Without silence the next track follows at once.");
        }

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator MusicVolumeDrivesOnlyTheMusicMixerGroup()
        {
            var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
            var music = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath))
                .GetComponent<MusicManager>();
            yield return null;
            Assert.That(MusicManager.GroupFor(AudioChannel.Music).name, Is.EqualTo("Music"));
            Assert.That(MusicManager.GroupFor(AudioChannel.SFX).name, Is.EqualTo("SFX"));
            Assert.That(MusicManager.GroupFor(AudioChannel.Ambience).name, Is.EqualTo("Ambience"));
            Assert.That(music.Sources.All(source => source.outputAudioMixerGroup.name == "Music"), Is.True);
            Assert.That(mixer.GetFloat("SFXVolume", out float sfxBefore), Is.True);

            MusicManager.SetVolume(AudioChannel.Music, 0.5f);
            Assert.That(MusicManager.GetVolume(AudioChannel.Music), Is.EqualTo(0.5f));
            Assert.That(mixer.GetFloat("MusicVolume", out float half), Is.True);
            Assert.That(half, Is.EqualTo(-6.02f).Within(0.05f));
            MusicManager.SetVolume(AudioChannel.Music, 0f);
            Assert.That(mixer.GetFloat("MusicVolume", out float silent) && silent <= -79.9f, Is.True);
            Assert.That(mixer.GetFloat("SFXVolume", out float sfxAfter) && sfxAfter == sfxBefore, Is.True);
            MusicManager.SetVolume(AudioChannel.Music, 1f);
        }
#endif

        [UnityTest]
        public IEnumerator VolumeScalesTheSourcesWhenThereIsNoMixer()
        {
            MusicManager music = Manager();
            music.CrossfadeSeconds = 0f;
            music.Request(MusicCategory.Surface);
            float full = Playing(music, surface).volume;
            MusicManager.SetVolume(AudioChannel.Music, 0.25f);
            music.Tick(0.01f);
            Assert.That(Playing(music, surface).volume, Is.EqualTo(full * 0.25f).Within(0.0001f));
            yield return null;
        }

        [UnityTest]
        public IEnumerator ListenerSurroundingsPickTheCategory()
        {
            MusicManager music = Manager();
            var listener = new GameObject("Listener").transform;
            listener.position = new Vector3(0f, 1.5f, 0f);
            music.SetListener(listener, 0f);
            Assert.That(music.Category, Is.EqualTo(MusicCategory.Surface));

            listener.position = new Vector3(0f, -4f, 0f);
            music.Tick(1f);
            Assert.That(music.Category, Is.EqualTo(MusicCategory.Surface), "The dive must settle first.");
            music.Tick(1f);
            music.Tick(1f);
            Assert.That(music.Category, Is.EqualTo(MusicCategory.Underwater));

            var zone = new GameObject("Ruins zone").AddComponent<MusicZone>();
            zone.transform.position = new Vector3(0f, -10f, 0f);
            zone.Configure(MusicCategory.AncientRuins, new Vector3(20f, 16f, 20f));
            for (int i = 0; i < 3; i++)
                music.Tick(1f);
            Assert.That(music.Category, Is.EqualTo(MusicCategory.AncientRuins));

            listener.position = new Vector3(0f, -0.3f, 0f);
            for (int i = 0; i < 3; i++)
                music.Tick(1f);
            Assert.That(music.Category, Is.EqualTo(MusicCategory.Underwater), "Outside the zone, still under water.");

            for (int i = 0; i < 30; i++)
            {
                listener.position = new Vector3(0f, i % 2 == 0 ? 0.6f : -1f, 0f);
                music.Tick(0.5f);
            }
            Assert.That(music.Category, Is.EqualTo(MusicCategory.Underwater), "Surface bobbing does not flip the music.");

            listener.position = new Vector3(0f, 2f, 0f);
            for (int i = 0; i < 3; i++)
                music.Tick(1f);
            Assert.That(music.Category, Is.EqualTo(MusicCategory.Surface));
            Object.Destroy(listener.gameObject);
            yield return null;
        }

        [UnityTest]
        public IEnumerator MusicPausesWhileNoListenerCanHearIt()
        {
            MusicManager music = Manager();
            music.Request(MusicCategory.Surface);
            music.Tick(8f);
            AudioSource source = Playing(music, surface);
            Assert.That(music.IsPausedWithoutListener, Is.False);

            Object.DestroyImmediate(ears);
            music.Tick(1.1f);
            Assert.That(music.IsPausedWithoutListener, Is.True);
            Assert.That(source.isPlaying, Is.False);
            music.Tick(400f);
            Assert.That(Playing(music, surface), Is.SameAs(source), "A paused track is not counted as finished.");

            ears = new GameObject("Music test listener", typeof(AudioListener));
            music.Tick(1.1f);
            Assert.That(music.IsPausedWithoutListener, Is.False);
            Assert.That(music.CurrentClip, Is.SameAs(surface));
            yield return null;
        }

        [UnityTest]
        public IEnumerator OptionalLowPassFollowsTheWater()
        {
            MusicManager music = Manager();
            var listener = new GameObject("Listener").transform;
            listener.position = Vector3.up * 2f;
            music.SetListener(listener, 0f);
            Assert.That(music.LowPass.enabled, Is.False, "Off by default.");

            music.ConfigureLowPass(true, 2500f);
            listener.position = Vector3.down * 5f;
            for (int i = 0; i < 20; i++)
                music.Tick(0.25f);
            Assert.That(music.LowPass.cutoffFrequency, Is.EqualTo(2500f).Within(50f));
            listener.position = Vector3.up * 2f;
            for (int i = 0; i < 20; i++)
                music.Tick(0.25f);
            Assert.That(music.LowPass.cutoffFrequency, Is.GreaterThan(21000f));
            Object.Destroy(listener.gameObject);
            yield return null;
        }

        private MusicManager Manager(bool configure = true)
        {
            var music = new GameObject("Music Manager test").AddComponent<MusicManager>();
            music.enabled = false; // Ticked by hand.
            if (configure)
                music.Configure(new[] { surface }, new[] { underwater }, new[] { ruins });
            return music;
        }

        private static AudioSource Playing(MusicManager music, AudioClip clip) =>
            music.Sources.Single(source => source.clip == clip);

        private static AudioClip Clip(string name, float seconds)
        {
            const int Rate = 8000;
            var clip = AudioClip.Create(name, Mathf.CeilToInt(seconds * Rate), 1, Rate, false);
            var samples = new float[clip.samples];
            for (int i = 0; i < samples.Length; i++)
                samples[i] = 0.01f * Mathf.Sin(i * 0.2f);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
