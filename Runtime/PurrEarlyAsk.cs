using UnityEngine;

namespace PurrNet.Cheetah.Unity
{
    // While a Session.Open() or Session.Join() asked in a menu waits for the first level (PurrRunner.AskEarly): says so
    // where no level comes, since nothing else would, and ends one that's awaited (PurrRunner.NoLevelCame).
    sealed class PurrEarlyAsk : MonoBehaviour
    {
        const float Seconds = 5f; // With no scene on its way
        static PurrEarlyAsk watch;
        float waited;

        // Another was asked: it has the whole wait
        internal static void Watch()
        {
            if (watch == null)
            {
                var made = new GameObject("Purr") { hideFlags = HideFlags.HideAndDontSave };
                watch = made.AddComponent<PurrEarlyAsk>();
                DontDestroyOnLoad(made);
            }
            watch.waited = 0f;
        }

        void Update()
        {
            var asked = PurrRunner.AskedEarly;
            if (asked == null || waited > Seconds)
            {
                if (asked == null) Destroy(gameObject);
                return;
            }
            waited = PurrRunner.SceneLoading() ? 0f : waited + Mathf.Min(Time.unscaledDeltaTime, 0.25f);
            if (waited > Seconds) PurrRunner.NoLevelCame();
        }
    }
}
