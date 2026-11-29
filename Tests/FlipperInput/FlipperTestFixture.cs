using System;
using System.Collections.Generic;
using UnityEngine;

// Only the isolated controller copy aliases Input to this deterministic keyboard.
// The production controller, flipper data, collision events and physics stay intact.
namespace BallARetro.FlipperTests
{
    public static class FlipperTestInput
    {
        private static readonly HashSet<KeyCode> held = new HashSet<KeyCode>();
        private static readonly HashSet<KeyCode> previous = new HashSet<KeyCode>();

        public static void NextFrame(params KeyCode[] keys)
        {
            previous.Clear();
            previous.UnionWith(held);
            held.Clear();
            held.UnionWith(keys);
        }

        public static bool GetKey(KeyCode key) => held.Contains(key);
        public static bool GetKeyDown(KeyCode key) => held.Contains(key) && !previous.Contains(key);
        public static bool GetKeyUp(KeyCode key) => !held.Contains(key) && previous.Contains(key);
        public static void Reset() { held.Clear(); previous.Clear(); }
    }
}

// Score progression is unrelated to the input regression; retain its respawn event.
public static class KHS_Script_ScoreManager
{
    public static event Action OnBallRespawned;
    public static void Respawn() => OnBallRespawned?.Invoke();
}
