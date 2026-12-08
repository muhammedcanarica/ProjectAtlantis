using Atlantis.Core;
using Atlantis.Player;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Atlantis.Presentation
{
    public sealed class CreatureToolVisual : MonoBehaviour, ICreatureCompanionVisual
    {
        private enum Pose { Idle, Equip, Start, Loop, Stop }

        private const float StrikeContact = 11f / 30f;
        private const float HoldContact = 8f / 30f;
        private const float SuctionReleaseBlend = 0.14f;

        [SerializeField] private Animator rig;
        [SerializeField] private Transform effectSocket, leftGrip, rightGrip;
        [SerializeField] private AnimationClip idle, equip, start, loop, stop;

        private PlayableGraph graph;
        private AnimationPlayableOutput output;
        private AnimationMixerPlayable releaseMixer;
        private AnimationClipPlayable[] poses;
        private Transform modelOrientation;
        private Quaternion modelRestRotation;
        private Pose pose, releaseSource;
        private float elapsed, releaseSourceTime;
        private bool equipped, repeating;
        private double strokeStart = double.NegativeInfinity;

        public Animator Rig => rig;
        public Transform EffectSocket => effectSocket;
        public Transform LeftGrip => leftGrip;
        public Transform RightGrip => rightGrip;
        public bool IsSnail => stop != null;
        public AnimationClip IdleClip => idle;
        public AnimationClip CurrentClip => poses != null ? poses[(int)pose].GetAnimationClip() : idle;
        internal bool FinishingSuction => pose is Pose.Start or Pose.Loop or Pose.Stop;
        internal bool Equipping => !equipped || pose == Pose.Equip;

        public void Configure(Animator animator, Transform socket, AnimationClip idleClip, AnimationClip equipClip,
            AnimationClip startClip, AnimationClip loopClip, AnimationClip stopClip = null,
            Transform leftHand = null, Transform rightHand = null)
        {
            rig = animator;
            effectSocket = socket;
            leftGrip = leftHand;
            rightGrip = rightHand;
            idle = idleClip;
            equip = equipClip;
            start = startClip;
            loop = loopClip;
            stop = stopClip;
        }

        private void Awake()
        {
            modelOrientation = rig.transform.parent;
            modelRestRotation = modelOrientation.localRotation;
            graph = PlayableGraph.Create(name);
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            output = AnimationPlayableOutput.Create(graph, "Creature Tool", rig);
            poses = new AnimationClipPlayable[5];
            Add(Pose.Idle, idle);
            Add(Pose.Equip, equip);
            Add(Pose.Start, start);
            Add(Pose.Loop, loop);
            if (stop != null)
            {
                Add(Pose.Stop, stop);
                releaseMixer = AnimationMixerPlayable.Create(graph, 2);
                graph.Connect(poses[(int)Pose.Stop], 0, releaseMixer, 1);
            }
            graph.Play();

            void Add(Pose slot, AnimationClip clip)
            {
                var playable = AnimationClipPlayable.Create(graph, clip);
                playable.SetSpeed(0d);
                poses[(int)slot] = playable;
            }
        }

        // Turn the skin and its grip sockets together while the equipment root keeps its hold bearing.
        internal void SetModelFacing(Quaternion facing) => modelOrientation.rotation = facing * modelRestRotation;

        private void OnEnable() => equipped = false;

        private void OnDisable()
        {
            DisconnectReleaseSource();
            equipped = false;
            pose = Pose.Idle;
            elapsed = 0f;
            repeating = false;
            strokeStart = double.NegativeInfinity;
        }

        private void OnDestroy()
        {
            if (graph.IsValid())
                graph.Destroy();
        }

        internal void WarmUp()
        {
            Sample(Pose.Equip, 0f);
            Sample(Pose.Start, 0f);
            Sample(Pose.Loop, 0f);
            if (stop != null)
            {
                BeginRelease();
                SampleRelease(SuctionReleaseBlend);
            }
            Sample(Pose.Idle, 0f);
        }

        internal void MatchPose(CreatureToolVisual previous)
        {
            if (!previous.equipped)
                return;
            repeating = previous.repeating;
            strokeStart = previous.strokeStart;
            if (previous.pose == Pose.Stop)
            {
                Sample(previous.releaseSource, previous.releaseSourceTime);
                BeginRelease();
                SampleRelease(previous.elapsed);
            }
            else
                Sample(previous.pose, previous.elapsed);
        }

        internal void PoseCrab(float progress, double started, bool contact, float deltaTime)
        {
            bool wasDigging = pose is Pose.Start or Pose.Loop;
            bool wasRepeating = repeating;
            if (started != strokeStart)
            {
                repeating = !double.IsNegativeInfinity(started) && !double.IsNegativeInfinity(strokeStart);
                strokeStart = started;
            }
            if (progress >= 1f && !contact)
            {
                PoseRest(deltaTime);
                return;
            }

            // A long frame can apply the old bite and start the next stroke in the same Update.
            bool hold = contact && wasDigging ? wasRepeating : repeating;
            Pose dig = hold ? Pose.Loop : Pose.Start;
            float bite = ShovelStroke.BiteProgress;
            float hit = hold ? HoldContact : StrikeContact;
            float length = hold ? loop.length : start.length;
            float sample = contact ? hit : progress < bite ? hit * (progress / bite)
                : Mathf.Lerp(hit, length, (progress - bite) / (1f - bite));
            Sample(dig, sample);
        }

        public void PoseCompanion(CompanionState state, float strikeProgress, float deltaTime)
        {
            if (state != CompanionState.Digging)
                Sample(Pose.Idle, pose == Pose.Idle ? Mathf.Repeat(elapsed + deltaTime, idle.length) : 0f);
            else if (IsSnail)
                Sample(Pose.Loop, pose == Pose.Loop ? Mathf.Repeat(elapsed + deltaTime, loop.length) : 0f);
            else
            {
                float bite = ShovelStroke.BiteProgress;
                float seconds = strikeProgress < bite ? StrikeContact * strikeProgress / bite :
                    Mathf.Lerp(StrikeContact, start.length, (strikeProgress - bite) / (1f - bite));
                Sample(Pose.Start, seconds);
            }
        }

        internal void PoseSnail(bool sucking, float deltaTime)
        {
            if (sucking)
            {
                if (pose is not (Pose.Start or Pose.Loop))
                    Sample(Pose.Start, 0f);
                else if (pose == Pose.Start && elapsed + deltaTime >= start.length)
                    Sample(Pose.Loop, Mathf.Repeat(elapsed + deltaTime - start.length, loop.length));
                else
                    Sample(pose, pose == Pose.Start ? elapsed + deltaTime : Mathf.Repeat(elapsed + deltaTime, loop.length));
            }
            else if (pose is Pose.Start or Pose.Loop)
                BeginRelease();
            else if (pose == Pose.Stop && elapsed + deltaTime < stop.length)
                SampleRelease(elapsed + deltaTime);
            else
                PoseRest(deltaTime);
        }

        private void BeginRelease()
        {
            // Keep the last sampled pose frozen as the blend source.
            releaseSource = pose;
            releaseSourceTime = elapsed;
            graph.Connect(poses[(int)pose], 0, releaseMixer, 0);
            output.SetSourcePlayable(releaseMixer);
            SampleRelease(0f);
        }

        private void SampleRelease(float seconds)
        {
            float weight = Mathf.SmoothStep(0f, 1f, seconds / SuctionReleaseBlend);
            releaseMixer.SetInputWeight(0, 1f - weight);
            releaseMixer.SetInputWeight(1, weight);
            Evaluate(Pose.Stop, seconds);
        }

        private void PoseRest(float deltaTime)
        {
            if (!equipped)
                Sample(Pose.Equip, 0f);
            else if (pose == Pose.Equip && elapsed + deltaTime < equip.length)
                Sample(Pose.Equip, elapsed + deltaTime);
            else
                Sample(Pose.Idle, pose == Pose.Idle ? Mathf.Repeat(elapsed + deltaTime, idle.length) : 0f);
        }

        private void Sample(Pose next, float seconds)
        {
            if (!equipped || next != pose)
            {
                output.SetSourcePlayable(poses[(int)next]);
                if (pose == Pose.Stop)
                    DisconnectReleaseSource();
            }
            Evaluate(next, seconds);
        }

        private void DisconnectReleaseSource()
        {
            if (releaseMixer.IsValid() && releaseMixer.GetInput(0).IsValid())
                graph.Disconnect(releaseMixer, 0);
        }

        private void Evaluate(Pose next, float seconds)
        {
            pose = next;
            equipped = true;
            elapsed = seconds;
            poses[(int)next].SetTime(seconds);
            graph.Evaluate(0f);
        }
    }
}
