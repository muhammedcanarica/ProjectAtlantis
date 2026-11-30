using System;
using UnityEngine;

namespace Atlantis.Presentation
{
    // Manual-test convenience: -atlantisStartAt x,y,z,yawDeg,pitchDeg places the diver once after the save loads.
    // shortcut: applies only in the first loaded scene (not after -atlantisScene); extend if a test scene needs it.
    [DefaultExecutionOrder(400)]
    public sealed class StartPose : MonoBehaviour
    {
        public const string Argument = "-atlantisStartAt";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void FromCommandLine()
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), Argument) >= 0)
                new GameObject("Start Pose").AddComponent<StartPose>();
        }

        // Start runs after SaveManager has restored the saved or default spawn, so this wins once.
        private void Start()
        {
            if (!FrameRateProbe.TryParsePose(Environment.GetCommandLineArgs(), Argument, out Vector3 position, out Vector2 angles))
                Debug.LogError($"Invalid {Argument}. Expected x,y,z,yawDeg,pitchDeg.");
            else if (!FrameRateProbe.TryPlacePlayer(position, angles))
                Debug.LogError($"{Argument} needs a clear underwater position inside the world boundary.");
            else
                Debug.Log(FormattableString.Invariant($"[StartPose] Diver placed at {position.x:F1},{position.y:F1},{position.z:F1}."));
            Destroy(gameObject);
        }
    }
}
