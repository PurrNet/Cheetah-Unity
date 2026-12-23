// The match's ticks a second: one rate for a project, given to the game as it starts and never changed during a match
// (notes/unity/tick-rate.md). Where a PurrNet NetworkManager is, it is the manager's; elsewhere the runner's own.

using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
#if PURR_PURRNET
using PurrNet;
#endif
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
#endif

namespace PurrNet.Cheetah.Unity
{
    public sealed unsafe partial class PurrRunner
    {
        internal const int DefaultTickRate = 60, MostTickRate = 1000;
        internal const string TickRateField = nameof(ownTickRate);

        [Tooltip("Ticks per second of the match. Applies when the game starts and can't change during a match. Joining a match runs at that match's rate. Consensus rooms take up to 120.")]
        [Range(1, 120)]
        [SerializeField] int ownTickRate = DefaultTickRate;

        int givenTickRate; // What the running game was last given, 0 before one runs

        /// <summary>
        /// Ticks per second of the matches this machine starts. Where the project has a PurrNet NetworkManager, this is
        /// its Tick Rate: set it there. Setting it during a match applies from the next match on, and joining a match
        /// runs at that match's rate.
        /// </summary>
        public int tickRate
        {
            get => givenTickRate > 0 ? givenTickRate : FoundTickRate();
            set
            {
                if (value < 1 || value > MostTickRate)
                {
                    Debug.LogError($"Purr: PurrRunner.tickRate takes 1 to {MostTickRate} ticks per second, not {value}.", this);
                    return;
                }
#if PURR_PURRNET
                if (Manager() is { } manager)
                {
                    Debug.LogError("Purr: the match runs at the NetworkManager's Tick Rate, so PurrRunner.tickRate can't be set. Set NetworkManager.tickRate before it starts.", manager);
                    return;
                }
#endif
                ownTickRate = value;
                if (embed != System.IntPtr.Zero) GiveTickRate();
            }
        }

#if PURR_PURRNET
        static NetworkManager Manager()
        {
            var manager = NetworkManager.main != null ? NetworkManager.main : FindAnyObjectByType<NetworkManager>();
            return manager != null ? manager : null;
        }
#endif

        int FoundTickRate()
        {
#if PURR_PURRNET
            if (Manager() is { } manager) return Clamped(manager.tickRate);
#endif
            return Clamped(ownTickRate);
        }

        static int Clamped(int rate) => Mathf.Clamp(rate, 1, MostTickRate);

        // To a game that starts (purr/embed.h, --tick-rate), and to one that runs, for its next match
        void TickRateWords(List<string> words)
        {
            givenTickRate = FoundTickRate();
            words.Add("--tick-rate");
            words.Add(givenTickRate.ToString(CultureInfo.InvariantCulture));
        }

        void GiveTickRate()
        {
            givenTickRate = FoundTickRate();
            library.TickRate(embed, (uint)givenTickRate);
        }

#if UNITY_EDITOR
        // The rate of the matches of the project's build, for its dedicated server: the first NetworkManager's of its
        // scenes in Build Settings' order, else the first runner's, and `others` whether another has another rate. The
        // scenes open now where the build lists none.
        internal static int TickRateOfBuild(out bool others)
        {
            var managers = new List<int>();
            var runners = new List<int>();
            void Take(Scene scene)
            {
                foreach (var root in scene.GetRootGameObjects())
                {
#if PURR_PURRNET
                    foreach (var manager in root.GetComponentsInChildren<NetworkManager>(true)) managers.Add(Clamped(manager.tickRate));
#endif
                    foreach (var runner in root.GetComponentsInChildren<PurrRunner>(true)) runners.Add(Clamped(runner.ownTickRate));
                }
            }
            var listed = false;
            foreach (var one in EditorBuildSettings.scenes)
            {
                if (!one.enabled || !System.IO.File.Exists(one.path)) continue;
                listed = true;
                var open = SceneManager.GetSceneByPath(one.path);
                if (open.IsValid() && open.isLoaded)
                {
                    Take(open);
                    continue;
                }
                var preview = EditorSceneManager.OpenPreviewScene(one.path);
                try { Take(preview); }
                finally { EditorSceneManager.ClosePreviewScene(preview); }
            }
            for (var i = 0; !listed && i < SceneManager.sceneCount; i++)
            {
                var open = SceneManager.GetSceneAt(i);
                if (open.isLoaded) Take(open);
            }
            var rates = managers.Count > 0 ? managers : runners;
            others = rates.Exists(rate => rate != rates[0]);
            return rates.Count > 0 ? rates[0] : DefaultTickRate;
        }
#endif
    }
}
