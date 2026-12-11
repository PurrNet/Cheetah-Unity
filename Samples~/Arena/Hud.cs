using PurrNet.Simulation.Unity;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
// The simulation's API has names Unity/System have too (Button, Debug, Time, Path, File, Directory): plain C# takes the ones it uses by alias
using Session = PurrNet.Simulation.Session;

namespace Arena
{
    // Plain C# on the scene's Canvas: the scores, this machine's health, and the menu that hosts or joins a match.
    // It reads the match and asks the session for things; it never changes the match's state itself.
    public class Hud : MonoBehaviour
    {
        public Text scores;
        public Text health;
        public Text status;
        public Button host;
        public InputField code;
        public Button join;

        void OnEnable()
        {
            host.onClick.AddListener(Host);
            join.onClick.AddListener(Join);
            // A click reaches a button through an EventSystem, made here with the input module the project reads with
            if (EventSystem.current == null)
            {
                var events = new GameObject("EventSystem", typeof(EventSystem));
#if ENABLE_INPUT_SYSTEM && ARENA_INPUT_SYSTEM
                events.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
#elif ENABLE_LEGACY_INPUT_MANAGER
                events.AddComponent<StandaloneInputModule>();
#endif
                events.transform.SetParent(transform, false);
            }
        }

        void OnDisable()
        {
            host.onClick.RemoveListener(Host);
            join.onClick.RemoveListener(Join);
        }

        // Others can join the match this machine plays: a room on PurrNet's relay, whose code the status line shows
        void Host() => Session.Open();

        // Leaves this machine's own match for the one whose code was typed
        void Join()
        {
            var room = code.text.Trim();
            if (room.Length > 0) Session.Join(room);
        }

        void Update()
        {
            var text = "";
            health.text = "";
            foreach (var p in FindObjectsByType<Player>(FindObjectsSortMode.None))
            {
                text += $"Player {p.color + 1}: {p.score}\n";
                if (p.isOwner) health.text = $"You are player {p.color + 1}. Health: {p.health}";
            }
            scores.text = text;
            status.text = Status();
        }

        static string Status()
        {
            var runner = PurrRunner.Current;
            if (runner == null || !runner.Running) return "";
            var session = runner.Status;
            switch (runner.State)
            {
            case PurrSessionState.Connecting:
                return "Joining...";
            case PurrSessionState.Connected when session.server != 0 && session.open != 0:
                return runner.Room.Length > 0 ? "Hosting. Others join with: " + runner.Room : "Opening the match...";
            case PurrSessionState.Connected when session.server != 0:
                return "Playing alone: Host to let others in.";
            case PurrSessionState.Connected:
                return "In the match " + runner.Room + ", " + session.pingMs + " ms.";
            default:
                return runner.Message;
            }
        }
    }
}
