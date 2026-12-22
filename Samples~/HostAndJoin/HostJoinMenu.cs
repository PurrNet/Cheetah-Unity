// A minimal menu with Host, Join and Leave buttons, an address field and a status line.
// The button methods are plain C#. Session calls run at the start of the next frame and return nothing:
// read PurrRunner's State, Room and Message to see what happened, or add a handler to Session.Disconnected.
//
// Copy this scene's Menu object into your own scene (a player starts with that scene alone), or add this scene to the
// Scene List and load it with SceneManager.LoadScene("HostAndJoin", LoadSceneMode.Additive). A scene you load this
// way isn't part of the match, so the menu stays when you join or leave one.

using PurrNet.Cheetah.Unity;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
// Unity has some of the same names as the simulation's API (like Button and Debug), so this file picks the ones it needs
// instead of `using PurrNet.Cheetah;`.
using Session = PurrNet.Cheetah.Session;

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
            // Buttons need an EventSystem, and your own scene may not have one
            if (EventSystem.current == null)
            {
                var events = new GameObject("EventSystem", typeof(EventSystem));
#if ENABLE_INPUT_SYSTEM && HOSTANDJOIN_INPUT_SYSTEM
                // For projects that use the Input System package
                events.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
#elif ENABLE_LEGACY_INPUT_MANAGER
                events.AddComponent<StandaloneInputModule>();
#else
                Debug.LogWarning("The Host and Join buttons can't be clicked: this project uses the Input System, but its package isn't installed. Add com.unity.inputsystem in the Package Manager.", this);
#endif
                events.transform.SetParent(transform, false);
            }
        }

        // This scene played by itself has nothing to look at: a plain background, where your game has no camera
        void Start()
        {
            if (Camera.allCamerasCount > 0) return;
            var background = new GameObject("Background", typeof(Camera)).GetComponent<Camera>();
            background.clearFlags = CameraClearFlags.SolidColor;
            background.backgroundColor = new Color(0.16f, 0.18f, 0.22f);
            background.cullingMask = 0;
            background.depth = -100;
            background.transform.SetParent(transform, false);
        }

        void OnDisable()
        {
            host.onClick.RemoveListener(Host);
            join.onClick.RemoveListener(Join);
            leave.onClick.RemoveListener(Leave);
        }

        // Lets others join this machine's match, through a PurrNet transport in the scene or PurrNet's relay and port.
        // If there is no match, it starts one first.
        public void Host()
        {
            var runner = PurrRunner.current;
            if (runner != null && runner.state == PurrSessionState.Offline) Session.Start();
            Session.Open(); // With no match in the scene, this says so in the Console
        }

        // Leaves the current match and joins the one at the typed address. If that fails, the status line says why.
        public void Join()
        {
            var where = address.text.Trim();
            if (where.Length == 0)
            {
                status.text = "Type the address shown in the host's menu, then press Join.";
                hintUntil = Time.unscaledTime + 3; // The line is the session's again after that
                return;
            }
            hintUntil = 0;
            Session.Join(where);
        }

        float hintUntil;

        // Leaves the match, or ends it for everyone if this machine hosts it, and starts a new one
        public void Leave()
        {
            Session.Leave();
            Session.Start();
        }

        void Update()
        {
            if (Time.unscaledTime < hintUntil) return;
            var runner = PurrRunner.current;
            if (runner == null || !runner.running)
            {
                status.text = "No match to play here. Put this menu in a scene with a simulated object.";
                return;
            }
            var session = runner.status;
            switch (runner.state)
            {
            case PurrSessionState.Connecting:
                status.text = "Joining...";
                break;
            case PurrSessionState.Connected when session.server != 0 && session.open != 0:
                status.text = runner.room.Length > 0 ? "Hosting. Others join with: " + runner.room
                    : runner.message.Length > 0 ? runner.message : "Opening the match..."; // The message: why it has no room
                break;
            case PurrSessionState.Connected when session.server != 0:
                status.text = "Playing alone.";
                break;
            case PurrSessionState.Connected:
                status.text = (runner.room.Length > 0 ? "In the match at " + runner.room : "In the match") + ", " + session.pingMs + " ms.";
                break;
            default:
                var why = (PurrDisconnect)session.reason;
                status.text = runner.message.Length > 0 ? runner.message : why == PurrDisconnect.Left ? "Not in a match." : "The match ended: " + why + ".";
                break;
            }
        }
    }
}
