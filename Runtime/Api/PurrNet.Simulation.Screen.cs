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
    /// <summary>
    /// The samplers of what simulated code asks of the player's camera and screen: written by Purr's generator, called
    /// by Unity's runner. Not for a game's code.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static class ScreenSampling
    {
        /// <summary>Works out what the code asks, as numbers in the order of the singleton's fields.</summary>
        public delegate void Sampler(float[] into);

        /// <summary>Where the mouse is this frame, as `Input.mousePosition` says it: pixels from the bottom left.</summary>
        public static Vector3 mousePosition;

        /// <summary>...and the pointer, as `Pointer.current.position` says it: the first touch's place where a finger is down, the mouse's elsewhere.</summary>
        public static Vector2 pointerPosition;

        /// <summary>
        /// The nth finger on the screen this frame, the first to touch first, as `Input.GetTouch(n).position` names it
        /// in simulated code: pixels from the bottom left, and zero past the last finger. The runner's, from its touch events.
        /// </summary>
        public static Vector2 TouchPosition(int n) => n >= 0 && n < touchCount ? touchPositions[n] : default;

        /// <summary>...and the primary touch's place, as `Touchscreen.current.primaryTouch.position` says it.</summary>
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

        /// <summary>
        /// Hooks up an assembly's sampler, which fills the local singleton named with `numbers` numbers: one hooked up
        /// before for the same singleton is replaced (a Play started again without a domain reload).
        /// </summary>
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

        /// <summary>
        /// Said by a sampler that finds no camera tagged MainCamera, once a Play session: what it asks of the camera is
        /// zero until there is one.
        /// </summary>
        public static void NoCamera()
        {
            if (saidNoCamera) return;
            saidNoCamera = true;
            Debug.LogWarning("Purr: the simulation's code asks Camera.main about the screen (a ray or a place through the pointer), and this scene has no camera tagged MainCamera: what it asks is zero, sent as the player's input, until there is one. Tag the camera that shows the player's view MainCamera");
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
