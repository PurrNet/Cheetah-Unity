// What the simulation's code asks of the player's camera and screen (notes/csharp-front-end.md, "Built: a place on the
// screen, sent for the developer"): `Camera.main.ScreenPointToRay(Input.mousePosition)` in a [Simulate] method is a
// field of the player's input, which Unity works out on the player's machine every frame. The package's generator
// writes, for each assembly whose simulated code asks such things, a sampler that works each out with Unity's camera
// and hooks it up here as the game loads; the runner calls it every frame, before the game's frame, with where the
// pointer is as the runner read it (a test's, a bot's or a replay's where they set it: PurrRunner.EditInput), and keeps
// what it says in the game's local singleton `UnityScreen`, which the input's `Sample` copies.
//
// Public for the generated code and the runner alone: a game calls none of it.

using System.Collections.Generic;
using System.ComponentModel;
using UnityEngine;

namespace PurrNet.Simulation
{
    /// <summary>Samples the camera and screen for simulated code. Called by generated code only.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static class ScreenSampling
    {
        /// <summary>Writes the requested values in the order of the singleton's fields.</summary>
        public delegate void Sampler(float[] into);

        /// <summary>The mouse position this frame, in pixels from the bottom left.</summary>
        public static Vector3 mousePosition;

        /// <summary>
        /// The pointer position this frame: the first finger's if one is down, otherwise the mouse's.
        /// </summary>
        public static Vector2 pointerPosition;

        /// <summary>
        /// The position of finger <paramref name="n"/> this frame, in pixels from the bottom left. Zero if there is no
        /// such finger.
        /// </summary>
        public static Vector2 TouchPosition(int n) => n >= 0 && n < touchCount ? touchPositions[n] : default;

        /// <summary>The position of the primary touch this frame.</summary>
        public static Vector2 primaryTouchPosition;

        // The runner's (Runtime/CSharp/PurrScreen.cs): the fingers' places, as many as the simulation's touch screen has
        internal static readonly Vector2[] touchPositions = new Vector2[10];
        internal static int touchCount;

        struct Entry
        {
            public string Singleton;
            public int Numbers;
            public Sampler Sample;
        }

        static readonly List<Entry> samplers = new List<Entry>();
        static bool saidNoCamera;

        /// <summary>Registers the sampler of a local singleton, replacing any earlier one.</summary>
        public static void Add(string singleton, int numbers, Sampler sample)
        {
            for (var i = 0; i < samplers.Count; i++)
            {
                if (samplers[i].Singleton != singleton) continue;
                samplers[i] = new Entry { Singleton = singleton, Numbers = numbers, Sample = sample };
                return;
            }
            samplers.Add(new Entry { Singleton = singleton, Numbers = numbers, Sample = sample });
        }

        /// <summary>Warns once per Play session that no camera is tagged MainCamera.</summary>
        public static void NoCamera()
        {
            if (saidNoCamera) return;
            saidNoCamera = true;
            Debug.LogWarning("Purr: simulated code reads Camera.main, but no camera in this scene is tagged MainCamera, so it gets zero. Tag the player's camera MainCamera.");
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void StartOver() => saidNoCamera = false;

        // The runner's (Runtime/CSharp/PurrScreen.cs)
        internal static int Count => samplers.Count;
        internal static string SingletonAt(int i) => samplers[i].Singleton;
        internal static int NumbersAt(int i) => samplers[i].Numbers;
        internal static void SampleAt(int i, float[] into) => samplers[i].Sample(into);
    }
}
