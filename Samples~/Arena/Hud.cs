using PurrNet.Simulation.Unity;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
// Unity has some of the same names as the simulation's API (like Button and Debug), so this file picks the ones it needs.
using Session = PurrNet.Simulation.Session;

namespace Arena
{
    // Plain C# on the scene's Canvas: the scores, your health, and the menu to host or join a match.
    // It only reads the match and never changes it.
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
            // Buttons need an EventSystem, with the input module this project uses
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

        // Lets others join this match with the code in the status line
        void Host() => Session.Open();

        // Leaves this match and joins the one with the typed code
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
                return "Playing alone. Host to let others in.";
            case PurrSessionState.Connected:
                return "In the match " + runner.Room + ", " + session.pingMs + " ms.";
            default:
                return runner.Message;
            }
        }
    }
}
