using System.Collections.Generic;
using Atlantis.Core;
using Atlantis.Player;
using UnityEngine;

namespace Atlantis.Presentation
{
    [RequireComponent(typeof(AudioSource), typeof(SedimentProcessingStation))]
    public sealed class SedimentStationEffects : MonoBehaviour
    {
        [SerializeField] private Transform tray;
        [SerializeField] private Transform outputAnchor;
        [SerializeField] private ParticleSystem sand;
        [SerializeField] private ParticleSystem water;
        [SerializeField] private GameObject nugget, gem, coin;
        [SerializeField] private GameContent content;

        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private readonly List<GameObject> pieces = new(12);
        private SedimentProcessingStation station;
        private AudioSource loop;
        private Quaternion rest;
        private SedimentBatchSaveData visibleBatch;
        private bool running;

        public void Configure(Transform shakingTray, Transform output, ParticleSystem sandFlow, ParticleSystem waterFlow,
            GameObject nuggetModel, GameObject gemModel, GameObject coinModel, GameContent gameContent)
        {
            tray = shakingTray;
            outputAnchor = output;
            sand = sandFlow;
            water = waterFlow;
            nugget = nuggetModel;
            gem = gemModel;
            coin = coinModel;
            content = gameContent;
        }

        private void Awake()
        {
            station = GetComponent<SedimentProcessingStation>();
            loop = GetComponent<AudioSource>();
            loop.playOnAwake = false;
            loop.loop = true;
            loop.spatialBlend = 1f;
            loop.maxDistance = 12f;
            loop.clip = station.Kind == SedimentStation.Manual ? ProceduralAudio.Sieve : ProceduralAudio.Sluice;
            if (tray != null)
                rest = tray.localRotation;
        }

        private void Update()
        {
            var processor = station.Processor;
            var batch = processor.State.Batch(station.Kind);
            bool active = batch != null && !batch.IsComplete;
            if (active != running)
            {
                running = active;
                if (running)
                {
                    sand.Play();
                    // Unity objects must use == null; ?. ignores Unity's fake-null for unassigned fields (manual sieve has no water).
                    if (water != null)
                        water.Play();
                    loop.Play();
                }
                else
                {
                    sand.Stop();
                    if (water != null)
                        water.Stop();
                    loop.Stop();
                }
            }
            if (tray != null)
                tray.localRotation = active
                    ? rest * Quaternion.Euler(3f * Mathf.Sin((float)batch.elapsed * 22f), 0f,
                        7f * Mathf.Sin((float)batch.elapsed * 34f))
                    : rest;

            var ready = processor.CanReveal(station.Kind) ? batch : null;
            if (ReferenceEquals(ready, visibleBatch))
                return;
            foreach (var piece in pieces)
                Destroy(piece);
            pieces.Clear();
            visibleBatch = ready;
            if (ready == null || ready.outputs.Length == 0)
                return;

            // Show each mineral type, then use the remaining slots for extra pieces. The HUD gives exact counts.
            for (int sample = 0; sample < 12 && pieces.Count < 12; sample++)
            {
                bool added = false;
                foreach (var item in ready.outputs)
                {
                    if (pieces.Count == 12)
                        break;
                    if (item.amount <= sample || content.FindItem(item.itemId) is not SedimentMineralDefinition mineral)
                        continue;
                    AddPiece(mineral);
                    added = true;
                }
                if (!added)
                    break;
            }
            loop.PlayOneShot(ProceduralAudio.Mineral, 0.8f);
        }

        private void AddPiece(SedimentMineralDefinition mineral)
        {
            GameObject model = mineral.shape switch { MineralShape.Gem => gem, MineralShape.Coin => coin, _ => nugget };
            int slot = pieces.Count;
            var piece = Instantiate(model, outputAnchor, false);
            piece.transform.localPosition = new Vector3((slot % 4 - 1.5f) * 0.12f, 0.01f, (slot / 4 - 1f) * 0.095f);
            piece.transform.localRotation = Quaternion.Euler(0f, slot * 37f, 0f);
            piece.transform.localScale = Vector3.one * (mineral.shape == MineralShape.Coin ? 0.38f : 0.72f);
            var block = new MaterialPropertyBlock();
            block.SetColor(BaseColor, mineral.colour);
            piece.GetComponent<Renderer>().SetPropertyBlock(block);
            pieces.Add(piece);
        }
    }
}
