// What this API's members answer where plain C# calls one: a method Unity runs as it was compiled (a MonoBehaviour's
// own Update, a button's handler), which the lowering never saw. Purr's built-ins (PurrNet.Cheetah.Builtins.g.cs)
// are declarations for the simulation's code, and their bodies come here:
//
//   - Session's requests (Start(), Open, Close, Kick, KickAll, Ban, Unban, Join, Connect, Leave, End) are asked of the
//     running game: what the same call asks in a [View] method, taken at the frame's turn. The package's runtime sets
//     what takes them as a program starts (PurrNet.Cheetah.Runtime.CSharp's PurrCSharpRuntime), as it sets
//     Commands.Sink: this assembly doesn't know the runtime.
//   - Every other member says in words that it is the simulation's, and where it may be called.
//
// notes/unity-transports.md, "Host and Join from a button".

using System;
using System.ComponentModel;

namespace PurrNet.Cheetah
{
    /// <summary>What this API's members do when plain C# calls them. Not for game code.</summary>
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

        // Session.Disconnected's handlers. The package's runtime says each match left (PurrCSharpRuntime), and forgets
        // the handlers as the program stops playing, since an editor that keeps its domain keeps statics
        internal static Action<DisconnectReason, string> Disconnected;

        // A player as Session's requests name one from plain C#: PurrNet's id of it, which what takes the request
        // finds the match's player by (0 for none: PurrNet's server is no player of a match)
        internal static int Number(PlayerID player) => unchecked((int)(uint)player.id.value);

        internal static void Ask(int kind, string member, string text = null, int number = 0)
        {
            var requests = Requests;
            if (requests == null)
            {
                throw new InvalidOperationException(
                    $"{member} was called before the game started. Call it during Play, from Awake or later, on the main thread.");
            }
            if ((kind == Join || kind == Connect) && string.IsNullOrWhiteSpace(text))
            {
                throw new ArgumentException(
                    $"{member} needs {(kind == Join ? "a code" : "an address")}. Pass the host's Session.room.");
            }
            if ((kind == Open || kind == Connect) && (number < 0 || number > 65535))
            {
                throw new ArgumentOutOfRangeException("port", number, $"{member} takes a port from 0 to 65535.");
            }
            if ((kind == Kick || kind == Ban || kind == Unban) && number == 0)
            {
                throw new ArgumentException(
                    $"{member} needs a player of the match, like a simulated class's PlayerID field. The default PlayerID is the server.", "player");
            }
            requests(kind, member, text, unchecked((uint)number));
        }

        /// <summary>The exception for a member that only works in simulated code.</summary>
        public static Exception Simulated(string member)
        {
            // A [Worker]'s own C#, run where no game did its work (IdentityWeave.Works), reached what only the game has
            if (WorkerRunning() is string worker)
            {
                return new InvalidOperationException(
                    $"{worker} is a [Worker], and no running game has it, so its code ran as plain C#, where {member} doesn't work. " +
                    $"Await {worker} while a match runs, or build the game again if one does.");
            }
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
            case "Random": instead = " In plain C#, use UnityEngine.Random or System.Random, but never to decide match results."; break;
            case "File":
            case "Directory":
            case "Path": instead = " In plain C#, use System.IO."; break;
            case "Application": instead = " In plain C#, use UnityEngine.Application."; break;
            case "Clipboard": instead = " In plain C#, use UnityEngine.GUIUtility.systemCopyBuffer."; break;
            case "Web":
            case "WebRequest": instead = " In plain C#, use UnityEngine.Networking.UnityWebRequest."; break;
            case "Json": instead = " In plain C#, use UnityEngine.JsonUtility."; break;
            case "Session":
                instead = " From plain C#, call Session's Start(), Open, Close, Kick, KickAll, Ban, Unban, Join, Connect, Leave or End " +
                          "on the main thread. To start a match in a scene by name, call PurrRunner.Current.Request(PurrRequest.Start, name).";
                break;
            default: instead = ""; break;
            }
            return new InvalidOperationException(
                $"{member} only works in simulated code: a [Simulate], [On<T>], [View] or [Command] method, or a method one of those calls." + instead);
        }

        // The [Worker] method this was called in, by the stack: asked only as an exception is made
        static string WorkerRunning()
        {
            try
            {
                var frames = new System.Diagnostics.StackTrace(2, false).GetFrames();
                if (frames == null) return null;
                foreach (var frame in frames)
                {
                    var method = frame.GetMethod();
                    if (method != null && method.IsDefined(typeof(WorkerAttribute), false))
                        return (method.DeclaringType != null ? method.DeclaringType.Name + "." : "") + method.Name;
                }
            }
            catch (Exception)
            {
                // A platform that keeps no stack to read: the plain sentence is said
            }
            return null;
        }
    }
}
