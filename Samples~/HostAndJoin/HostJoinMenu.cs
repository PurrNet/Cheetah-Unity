// The smallest menu of a match: a Host button, an address field, a Join button and a Leave button, with a line that
// says how it went. Every handler is plain C#, which Unity calls as a button is pressed: what it asks of the session
// is done as the runner's next frame begins, as the same call in a [View] method is done at the end of its frame,
// and nothing is returned. What came of it is read from the runner: its State, its Room, and why a match ended
// (Status.reason, Message). The game's own [On<Events.Connected>] and [On<Events.Disconnected>] handlers hear it too.
//
// The scene beside this file goes on top of a game's own: drag it into the Hierarchy, or load it with
// SceneManager.LoadScene("HostAndJoin", LoadSceneMode.Additive) once it is in the build's scenes. A scene loaded by
// hand is this machine's alone, so the menu is in no match and stays when one is joined or left.

using PurrNet.Simulation.Unity;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
// The simulation's API has names Unity/System have too (Button, Debug, Time, Path, File, Directory): a file of plain C# takes the ones it
// uses by alias, and leaves `using PurrNet.Simulation;` to the files that hold the simulation's code
using Session = PurrNet.Simulation.Session;

namespace HostAndJoin
{
    public class HostJoinMenu : MonoBehaviour
    {
        public Button host;
        public InputField address;
        public Button join;
        public Button leave;
        public Text status;

        void OnEnable()
        {
            host.onClick.AddListener(Host);
            join.onClick.AddListener(Join);
            leave.onClick.AddListener(Leave);
            // A click reaches a button through an EventSystem, and the game's own scene may have none
            if (EventSystem.current == null)
            {
                var events = new GameObject("EventSystem", typeof(EventSystem));
#if ENABLE_INPUT_SYSTEM && HOSTANDJOIN_INPUT_SYSTEM
                // The project reads input through the Input System package (Player Settings, Active Input Handling)
                events.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
#elif ENABLE_LEGACY_INPUT_MANAGER
                events.AddComponent<StandaloneInputModule>();
#else
                Debug.LogWarning("The Host and Join menu's buttons take no click: the project reads input through the Input System (Player Settings, Active Input Handling) and its package isn't installed. Add com.unity.inputsystem in the Package Manager, or put an EventSystem with an input module in the scene.", this);
#endif
                events.transform.SetParent(transform, false);
            }
        }

        void OnDisable()
        {
            host.onClick.RemoveListener(Host);
            join.onClick.RemoveListener(Join);
            leave.onClick.RemoveListener(Leave);
        }

        // Others can join the match this machine plays, on the network the runner has: a PurrNet transport in the
        // scene, or Purr's own rooms and port. A machine in no match starts its own first: the two are done in the
        // order they are asked.
        public void Host()
        {
            var runner = PurrRunner.Current;
            if (runner != null && runner.State == PurrSessionState.Offline) Session.Start();
            Session.Open(); // With no runner in the scene, this says so in the Console
        }

        // Joins the match at the address typed: what the host's line shows. It leaves the match it is in first; one
        // that can't be joined ends in no match, with the reason on the line.
        public void Join()
        {
            var where = address.text.Trim();
            if (where.Length == 0)
            {
                status.text = "Type the address the host's menu shows, then Join.";
                hintUntil = Time.unscaledTime + 3; // The line is the session's again after that
                return;
            }
            hintUntil = 0;
            Session.Join(where);
        }

        float hintUntil;

        // Out of the match it joined, or closing the one it hosts to everyone in it, and back to a match of its own
        public void Leave()
        {
            Session.Leave();
            Session.Start();
        }

        void Update()
        {
            if (Time.unscaledTime < hintUntil) return;
            var runner = PurrRunner.Current;
            if (runner == null || !runner.Running)
            {
                status.text = "No game is running: the scene needs a PurrRunner.";
                return;
            }
            var session = runner.Status;
            switch (runner.State)
            {
            case PurrSessionState.Connecting:
                status.text = "Joining...";
                break;
            case PurrSessionState.Connected when session.server != 0 && session.open != 0:
                status.text = runner.Room.Length > 0 ? "Hosting. Others join with: " + runner.Room : "Opening the match...";
                break;
            case PurrSessionState.Connected when session.server != 0:
                status.text = "Playing alone.";
                break;
            case PurrSessionState.Connected:
                status.text = "In the match at " + runner.Room + ", " + session.pingMs + " ms.";
                break;
            default:
                var why = (PurrDisconnect)session.reason;
                status.text = runner.Message.Length > 0 ? runner.Message : why == PurrDisconnect.Left ? "In no match." : "The match ended: " + why + ".";
                break;
            }
        }
    }
}
