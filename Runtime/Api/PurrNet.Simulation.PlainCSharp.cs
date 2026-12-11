// What this API's members answer where plain C# calls one: a method Unity runs as it was compiled (a MonoBehaviour's
// own Update, a button's handler), which the lowering never saw. Purr's built-ins (PurrNet.Simulation.Builtins.g.cs)
// are declarations for the simulation's code, and their bodies come here:
//
//   - Session's requests (Start(), Open, Close, Kick, KickAll, Ban, Unban, Join, Connect, Leave, End) are asked of the
//     running game: what the same call asks in a [View] method, taken at the frame's turn. The package's runtime sets
//     what takes them as a program starts (PurrNet.Simulation.Runtime.CSharp's PurrCSharpRuntime), as it sets
//     Commands.Sink: this assembly doesn't know the runtime.
//   - Every other member says in words that it is the simulation's, and where it may be called.
//
// notes/unity-transports.md, "Host and Join from a button".

using System;
using System.ComponentModel;

namespace PurrNet.Simulation
{
    /// <summary>
    /// What Purr's built-ins do when plain C# calls them. Written into this API's own members; nothing a game calls.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static class PlainCSharp
    {
        // Session's requests, by purr_session_request_kind's numbers (purr/session.h), which PurrRequest has too
        internal const int Start = 1, Join = 2, Connect = 3, Leave = 4, Open = 5, Close = 6, Kick = 7, KickAll = 8, End = 9, Ban = 13, Unban = 14;
        // Session.Open() names no port: the network's own (PURR_PORT_UNSAID). An Open(0) says the same, as port 0 is
        // none others could find
        internal const int NoPort = 0;

        // What takes a request of Session's from plain C#: its kind, the member's name for what it says when it
        // can't, its text (a room's code, an address, a message; null for none) and its number (a port, or a player)
        internal static Action<int, string, string, uint> Requests;

        // A player as Session's requests name one from plain C#: PurrNet's id of it, which what takes the request
        // finds the match's player by (0 for none: PurrNet's server is no player of a match)
        internal static int Number(PlayerID player) => unchecked((int)(uint)player.id.value);

        internal static void Ask(int kind, string member, string text = null, int number = 0)
        {
            var requests = Requests;
            if (requests == null)
            {
                throw new InvalidOperationException(
                    $"{member} was called from plain C# before a game could take it: the package's runtime takes Session's " +
                    "calls from the moment a program starts playing (Play in the editor, or a player), and this was outside " +
                    "that, in the editor with nothing playing. Call it while the game plays: from Awake or later, on the " +
                    "main thread.");
            }
            if ((kind == Join || kind == Connect) && string.IsNullOrWhiteSpace(text))
            {
                throw new ArgumentException(
                    $"{member} was given no {(kind == Join ? "code" : "address")}: it joins the match its host's Session.room " +
                    "names (what a host's menu shows, and what a player types into an address field), and an empty one names none.");
            }
            if ((kind == Open || kind == Connect) && (number < 0 || number > 65535))
            {
                throw new ArgumentOutOfRangeException("port", number, $"{member} takes a port from 0 to 65535.");
            }
            if ((kind == Kick || kind == Ban || kind == Unban) && number == 0)
            {
                throw new ArgumentException(
                    $"{member} was given no player: a PlayerID that is its type's default is PurrNet's server, which is no " +
                    "player of a match. Pass a player of the match this machine runs, as the simulation's data has it (a " +
                    "simulated class's PlayerID field, read in plain C#).", "player");
            }
            requests(kind, member, text, unchecked((uint)number));
        }

        /// <summary>
        /// What a member of the simulation's API throws when plain C# calls it: where it may be called, and what
        /// plain C# has in its place where there is something.
        /// </summary>
        public static Exception Simulated(string member)
        {
            var dot = member.IndexOf('.');
            var type = dot < 0 ? member : member.Substring(0, dot);
            var angle = type.IndexOf('<');
            if (angle >= 0) type = type.Substring(0, angle);
            string instead;
            switch (type)
            {
            case "Math": instead = " In plain C#, use Unity.Mathematics.math or UnityEngine.Mathf."; break;
            case "Debug": instead = " In plain C#, use UnityEngine.Debug."; break;
            case "Time":
            case "Match": instead = " In plain C#, use UnityEngine.Time, and PurrRunner.Current.Status for the match's ticks."; break;
            case "Random": instead = " In plain C#, use UnityEngine.Random or System.Random: never for what the match decides."; break;
            case "File":
            case "Directory":
            case "Path": instead = " In plain C#, use System.IO."; break;
            case "Application": instead = " In plain C#, use UnityEngine.Application."; break;
            case "Clipboard": instead = " In plain C#, use UnityEngine.GUIUtility.systemCopyBuffer."; break;
            case "Web":
            case "WebRequest": instead = " In plain C#, use UnityEngine.Networking.UnityWebRequest."; break;
            case "Json": instead = " In plain C#, use UnityEngine.JsonUtility."; break;
            case "Session":
                instead = " Session's Start(), Open, Close, Kick, KickAll, Ban, Unban, Join, Connect, Leave and End can be called " +
                          "from plain C# on the main thread; this one is for a [View] method or an [On<T>, Local] handler. A match in " +
                          "a scene by its name: PurrRunner.Current.Request(PurrRequest.Start, name).";
                break;
            default: instead = ""; break;
            }
            return new InvalidOperationException(
                $"{member} was called from plain C#, and it is the simulation's: Purr compiles it where it is called " +
                "from a method marked [Simulate], [On<T>], [View] or [Command], or from a method one of those calls (the " +
                "compiler says which of them a call belongs in). A method Unity runs as it is, like a MonoBehaviour's " +
                "own Update or a button's handler, gets no answer from it." + instead);
        }
    }
}
