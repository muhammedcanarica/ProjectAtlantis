using Atlantis.Core;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Atlantis.Presentation
{
    public sealed class CreatureToolVisual : MonoBehaviour
    {
        private enum Pose { Idle, Equip, Start, Loop, Stop }

        private const float StrikeContact = 11f / 30f;
        private const float HoldContact = 8f / 30f;

        [SerializeField] private Animator rig;
        [SerializeField] private Transform effectSocket;
        [SerializeField] private AnimationClip idle, equip, start, loop, stop;

        private PlayableGraph graph;
        private AnimationPlayableOutput output;
        private AnimationClipPlayable[] poses;
        private Pose pose;
        private float elapsed;
        private bool equipped, repeating;
        private double strokeStart = double.NegativeInfinity;

        public Animator Rig => rig;
        public Transform EffectSocket => effectSocket;
        public AnimationClip IdleClip => idle;
        public AnimationClip CurrentClip => poses != null ? poses[(int)pose].GetAnimationClip() : idle;
        internal bool FinishingSuction => pose is Pose.Start or Pose.Loop or Pose.Stop;

        public void Configure(Animator animator, Transform socket, AnimationClip idleClip, AnimationClip equipClip,
            AnimationClip startClip, AnimationClip loopClip, AnimationClip stopClip = null)
        {
            rig = animator;
            effectSocket = socket;
            idle = idleClip;
            equip = equipClip;
            start = startClip;
            loop = loopClip;
            stop = stopClip;
        }

        private void Awake()
        {
            graph = PlayableGraph.Create(name);
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            output = AnimationPlayableOutput.Create(graph, "Creature Tool", rig);
            poses = new AnimationClipPlayable[5];
            Add(Pose.Idle, idle);
            Add(Pose.Equip, equip);
            Add(Pose.Start, start);
            Add(Pose.Loop, loop);
            if (stop != null)
                Add(Pose.Stop, stop);
            graph.Play();

            void Add(Pose slot, AnimationClip clip)
            {
                var playable = AnimationClipPlayable.Create(graph, clip);
                playable.SetSpeed(0d);
                poses[(int)slot] = playable;
            }
        }

        private void OnEnable() => equipped = false;

        private void OnDisable()
        {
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
                Sample(Pose.Stop, 0f);
            Sample(Pose.Idle, 0f);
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
                Sample(Pose.Stop, 0f);
            else if (pose == Pose.Stop && elapsed + deltaTime < stop.length)
                Sample(Pose.Stop, elapsed + deltaTime);
            else
                PoseRest(deltaTime);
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
            var playable = poses[(int)next];
            if (!equipped || next != pose)
                output.SetSourcePlayable(playable);
            pose = next;
            equipped = true;
            elapsed = seconds;
            playable.SetTime(seconds);
            graph.Evaluate(0f);
        }
    }
}
