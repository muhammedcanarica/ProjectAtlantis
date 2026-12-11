using Atlantis.Player;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Atlantis.Tests.EditMode")]

namespace Atlantis.Presentation
{
    // One per game: plays background music by the local listener's surroundings and crossfades between two sources.
    // The listener is the local player's camera, so each client can follow its own diver later.
    [DefaultExecutionOrder(-1000)]
    [DisallowMultipleComponent]
    public sealed class MusicManager : MonoBehaviour
    {
        private const string VolumeKeyPrefix = "Atlantis.Audio.Volume.";
        private const float MinDecibels = -80f;
        private const float OpenCutoff = 22000f;
        private const float ListenerSearchSeconds = 1f;

        [Header("Mixer")]
        [SerializeField] private AudioMixer mixer;
        [SerializeField] private AudioMixerGroup musicGroup;
        [SerializeField] private AudioMixerGroup sfxGroup;
        [SerializeField] private AudioMixerGroup ambienceGroup;

        [Header("Tracks (any number per category)")]
        [SerializeField] private AudioClip[] surfaceTracks = new AudioClip[0];
        [SerializeField] private AudioClip[] underwaterTracks = new AudioClip[0];
        [SerializeField] private AudioClip[] ancientRuinsTracks = new AudioClip[0];

        [Header("Playback")]
        [SerializeField, Min(0f)] private float crossfadeSeconds = 8f;
        [Tooltip("Source volume at full fade. Keeps the music under the game's sound effects.")]
        [SerializeField, Range(0f, 1f)] private float musicLevel = 0.55f;
        [Tooltip("Category played until a local player is found, e.g. in character selection.")]
        [SerializeField] private MusicCategory startCategory = MusicCategory.Surface;
        [SerializeField] private bool silenceBetweenTracks = true;
        [Tooltip("Random silence after a track ends naturally (s). Surroundings changes skip it.")]
        [SerializeField] private Vector2 silenceSeconds = new(30f, 60f);

        [Header("Surroundings")]
        [SerializeField] private MusicEnvironment environment = new();
        [SerializeField] private bool underwaterLowPass;
        [SerializeField, Range(500f, OpenCutoff)] private float underwaterCutoff = 2500f;

        private readonly AudioSource[] sources = new AudioSource[2];
        private readonly float[] gains = new float[2];
        private readonly float[] targets = new float[2];
        private readonly float[] played = new float[2];
        private readonly AudioClip[] lastClips = new AudioClip[3];
        private readonly System.Random random = new();
        private AudioLowPassFilter lowPass;
        private int active;
        private bool requested;
        private float silenceLeft = -1f;
        private float searchLeft;
        private Transform eyes;
        private PlayerVitals vitals;
        private float? manualSurfaceY;
        private float sourceScale = 1f;
        private bool unheard;

        public static MusicManager Instance { get; private set; }

        public MusicCategory Category { get; private set; }
        public AudioClip CurrentClip => sources[active] != null && targets[active] > 0f ? sources[active].clip : null;
        public bool InSilence => silenceLeft >= 0f;
        public bool IsUnderwater => environment.IsUnderwater;
        public bool IsPausedWithoutListener => unheard;
        public float CrossfadeSeconds { get => crossfadeSeconds; set => crossfadeSeconds = Mathf.Max(0f, value); }
        internal AudioSource[] Sources => sources;
        internal MusicEnvironment Environment => environment;
        internal AudioLowPassFilter LowPass => lowPass;

        public static AudioMixerGroup GroupFor(AudioChannel channel)
        {
            MusicManager manager = Instance;
            if (manager == null)
                return null;
            return channel switch
            {
                AudioChannel.Music => manager.musicGroup,
                AudioChannel.SFX => manager.sfxGroup,
                AudioChannel.Ambience => manager.ambienceGroup,
                _ => null
            };
        }

        public static float GetVolume(AudioChannel channel) =>
            Mathf.Clamp01(PlayerPrefs.GetFloat(VolumeKeyPrefix + channel, 1f));

        public static void SetVolume(AudioChannel channel, float volume)
        {
            volume = Mathf.Clamp01(volume);
            PlayerPrefs.SetFloat(VolumeKeyPrefix + channel, volume);
            if (Instance != null)
                Instance.ApplyVolume(channel, volume);
        }

        public static float ToDecibels(float volume) =>
            volume <= 0.0001f ? MinDecibels : Mathf.Max(MinDecibels, 20f * Mathf.Log10(volume));

        public void Configure(AudioClip[] surface, AudioClip[] underwater, AudioClip[] ancientRuins)
        {
            surfaceTracks = surface ?? new AudioClip[0];
            underwaterTracks = underwater ?? new AudioClip[0];
            ancientRuinsTracks = ancientRuins ?? new AudioClip[0];
        }

        public void ConfigureSilence(bool enabled, float min, float max)
        {
            silenceBetweenTracks = enabled;
            silenceSeconds = new Vector2(Mathf.Max(0f, min), Mathf.Max(min, max));
        }

        public void ConfigureLowPass(bool enabled, float cutoff)
        {
            underwaterLowPass = enabled;
            underwaterCutoff = Mathf.Clamp(cutoff, 10f, OpenCutoff);
            lowPass.enabled = enabled;
        }

        // Follows this transform instead of the local player's camera (tests, cutscenes, future per-player clients).
        public void SetListener(Transform listener, float surfaceY)
        {
            eyes = listener;
            vitals = null;
            manualSurfaceY = surfaceY;
            if (listener != null)
                AdoptListener();
        }

        // Asks for a category. The same category never restarts the current track.
        public void Request(MusicCategory category)
        {
            if (requested && category == Category)
                return;
            requested = true;
            Category = category;
            silenceLeft = -1f;
            PlayNext();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                enabled = false; // No sources were made; never tick before the destroy lands.
                Destroy(gameObject);
                return;
            }
            Instance = this;
            if (transform.parent == null && Application.isPlaying)
                DontDestroyOnLoad(gameObject);

            for (int i = 0; i < sources.Length; i++)
            {
                AudioSource source = gameObject.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.loop = false;
                source.spatialBlend = 0f;
                source.volume = 0f;
                source.priority = 0;
                source.ignoreListenerPause = true;
                source.outputAudioMixerGroup = musicGroup;
                sources[i] = source;
            }
            // Filters on this GameObject process both music sources only.
            lowPass = gameObject.AddComponent<AudioLowPassFilter>();
            lowPass.cutoffFrequency = OpenCutoff;
            lowPass.enabled = underwaterLowPass;
            SceneManager.sceneLoaded += ForgetListener;
        }

        private void Start()
        {
            if (Instance != this)
                return;
            // AudioMixer.SetFloat is ignored before the first frame's Start.
            for (var channel = AudioChannel.Master; channel <= AudioChannel.Ambience; channel++)
                ApplyVolume(channel, GetVolume(channel));
            searchLeft = 0f;
            FollowListener(0f);
            if (!requested)
                Request(startCategory);
        }

        private void OnDestroy()
        {
            if (Instance != this)
                return;
            Instance = null;
            SceneManager.sceneLoaded -= ForgetListener;
        }

        private void Update() => Tick(Time.unscaledDeltaTime);

        internal void Tick(float deltaTime)
        {
            FollowListener(deltaTime);
            if (unheard)
                return;
            Fade(deltaTime);
            if (lowPass.enabled)
            {
                float target = environment.IsUnderwater && eyes != null ? underwaterCutoff : OpenCutoff;
                float blend = 1f - Mathf.Exp(-deltaTime * 3f);
                lowPass.cutoffFrequency = Mathf.Lerp(lowPass.cutoffFrequency, target, blend);
            }

            if (silenceLeft >= 0f)
            {
                silenceLeft -= deltaTime;
                if (silenceLeft < 0f)
                    PlayNext();
                return;
            }

            AudioSource current = sources[active];
            if (current.clip == null || targets[active] <= 0f)
                return;
            played[active] += deltaTime;
            // Without audio output isPlaying is false at once; wait for the track's length before moving on.
            if (current.isPlaying || played[active] < current.clip.length - 0.5f)
                return;
            current.Stop();
            current.clip = null;
            gains[active] = targets[active] = 0f;
            if (silenceBetweenTracks && silenceSeconds.y > 0f)
                silenceLeft = Mathf.Lerp(silenceSeconds.x, silenceSeconds.y, (float)random.NextDouble());
            else
                PlayNext();
        }

        private void FollowListener(float deltaTime)
        {
            if (eyes == null)
            {
                if (!ReferenceEquals(eyes, null))
                {
                    // The followed camera was destroyed (scene change): look again at once.
                    eyes = null;
                    vitals = null;
                    searchLeft = 0f;
                }
                if ((searchLeft -= deltaTime) > 0f)
                    return;
                searchLeft = ListenerSearchSeconds;
                // Nobody can hear the music without an AudioListener; pause instead of playing into the void.
                SetUnheard(FindAnyObjectByType<AudioListener>() == null);
                if (manualSurfaceY.HasValue)
                    return;
                vitals = FindAnyObjectByType<PlayerVitals>();
                if (vitals == null)
                    return;
                Camera view = vitals.GetComponentInChildren<Camera>();
                eyes = view != null ? view.transform : vitals.transform;
                SetUnheard(false);
                AdoptListener();
                return;
            }

            Vector3 position = eyes.position;
            if (environment.Update(SurfaceY() - position.y, MusicZone.At(position), deltaTime))
                Request(environment.Current);
        }

        // A newly found listener takes its surroundings at once; only later changes wait to settle.
        private void AdoptListener()
        {
            Vector3 position = eyes.position;
            environment.Reset(SurfaceY() - position.y, MusicZone.At(position));
            Request(environment.Current);
        }

        private float SurfaceY() =>
            manualSurfaceY ?? (vitals != null ? vitals.Vitals?.Settings.waterSurfaceY ?? 0f : 0f);

        // The next frame looks for the new scene's player instead of waiting for the search interval.
        private void ForgetListener(Scene scene, LoadSceneMode mode)
        {
            if (!manualSurfaceY.HasValue && eyes == null)
                searchLeft = 0f;
        }

        private void PlayNext()
        {
            AudioClip clip = Pick(Category);
            // Reuse the quieter source; the louder one keeps fading out under the new track.
            int next = gains[0] <= gains[1] ? 0 : 1;
            if (clip == null)
            {
                targets[0] = targets[1] = 0f;
                return;
            }
            AudioSource source = sources[next];
            source.Stop();
            source.clip = clip;
            source.time = 0f;
            gains[next] = 0f;
            played[next] = 0f;
            source.volume = 0f;
            source.Play();
            if (unheard)
                source.Pause();
            targets[next] = 1f;
            targets[1 - next] = 0f;
            active = next;
            if (crossfadeSeconds <= 0f)
                Fade(0f);
        }

        private void SetUnheard(bool value)
        {
            if (value == unheard)
                return;
            unheard = value;
            foreach (AudioSource source in sources)
            {
                if (source.clip == null)
                    continue;
                if (value)
                    source.Pause();
                else
                    source.UnPause();
            }
        }

        private void Fade(float deltaTime)
        {
            float step = crossfadeSeconds > 0f ? deltaTime / crossfadeSeconds : 1f;
            for (int i = 0; i < sources.Length; i++)
            {
                AudioSource source = sources[i];
                gains[i] = Mathf.MoveTowards(gains[i], targets[i], step);
                // Equal-power curve keeps the loudness steady through the crossfade.
                source.volume = musicLevel * sourceScale * Mathf.Sin(gains[i] * Mathf.PI * 0.5f);
                if (gains[i] <= 0f && targets[i] <= 0f && source.clip != null)
                {
                    source.Stop();
                    source.clip = null;
                }
            }
        }

        private AudioClip Pick(MusicCategory category)
        {
            AudioClip[] tracks = category switch
            {
                MusicCategory.Underwater => underwaterTracks,
                MusicCategory.AncientRuins => ancientRuinsTracks,
                _ => surfaceTracks
            };
            int count = 0;
            AudioClip last = lastClips[(int)category];
            for (int i = 0; i < tracks.Length; i++)
                if (tracks[i] != null && tracks[i] != last)
                    count++;
            AudioClip chosen = null;
            if (count == 0)
                chosen = last != null && System.Array.IndexOf(tracks, last) >= 0 ? last : null;
            else
            {
                int pick = random.Next(count);
                for (int i = 0; i < tracks.Length && chosen == null; i++)
                    if (tracks[i] != null && tracks[i] != last && pick-- == 0)
                        chosen = tracks[i];
            }
            lastClips[(int)category] = chosen;
            return chosen;
        }

        private void ApplyVolume(AudioChannel channel, float volume)
        {
            if (mixer != null)
                mixer.SetFloat(channel + "Volume", ToDecibels(volume));
            else if (channel == AudioChannel.Music)
                sourceScale = volume; // No mixer: scale the music sources directly.
        }
    }
}
