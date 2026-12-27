// What this API's members answer where plain C# calls one: a method Unity runs as it was compiled (a MonoBehaviour's
// own Update, a button's handler), which the lowering never saw. Purr's built-ins (PurrNet.Cheetah.Builtins.g.cs)
// are declarations for the simulation's code, and their bodies come here:
//
//   - Session's requests (Start(), Open, Close, Kick, KickAll, Ban, Unban, Join, Connect, Leave, End, and the ones that
//     are awaited) are asked of the running game: what the same call asks in a [View] method, taken at the frame's turn. The package's runtime sets
//     what takes them as a program starts (PurrNet.Cheetah.Runtime.CSharp's PurrCSharpRuntime), as it sets
//     Commands.Sink: this assembly doesn't know the runtime.
//   - Every other member says in words that it is the simulation's, and where it may be called
//     (PurrNet.Cheetah.PlainCSharp.Simulated.cs, which Godot's addon has too).
//

using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace PurrNet.Cheetah
{
    public static partial class PlainCSharp
    {
        // Session's requests, by purr_session_request_kind's numbers (purr/session.h), which PurrRequest has too
        internal const int Start = 1, Join = 2, Connect = 3, Leave = 4, Open = 5, Close = 6, Kick = 7, KickAll = 8, End = 9, Ban = 13, Unban = 14;
        // Session.Open() names no port: the network's own (PURR_PORT_UNSAID). An Open(0) says the same, as port 0 is
        // none others could find
        internal const int NoPort = 0;

        // What takes a request of Session's from plain C#: its kind, the member's name for what it says when it
        // can't, its text (a room's code, an address, a message; null for none) and its number (a port, or a player);
        // and for one that is awaited, the scene that takes the menu's place (null for none) and what its end is said to:
        // whether it's in, why not, the words, and the room
        internal static Action<int, string, string, uint, string, Action<bool, DisconnectReason, string, string>> Requests;

        // Session's events' handlers, and who is in the match. The package's runtime says each (PurrCSharpRuntime), and
        // forgets the handlers as the program stops playing, since an editor that keeps its domain keeps statics
        internal static Action Connected;
        internal static Action<DisconnectReason, string> Disconnected;
        internal static Action<string> RoomChanged;
        internal static Action<PlayerID> PlayerJoined, PlayerLeft;
        internal static Action<bool> HostChanged;
        internal static IReadOnlyList<PlayerID> Players = Array.Empty<PlayerID>();

        internal static void ForgetHandlers()
        {
            Connected = null;
            Disconnected = null;
            RoomChanged = null;
            PlayerJoined = PlayerLeft = null;
            HostChanged = null;
        }

        // Session.JoinAsync and the rest: the same request, and how it went. What a player typed is no exception here
        internal static Task<SessionResult> AskAsync(int kind, string member, string text = null, int number = 0, string scene = null)
        {
            if ((kind == Join || kind == Connect) && string.IsNullOrWhiteSpace(text))
            {
                return Task.FromResult(new SessionResult(false, DisconnectReason.Failed,
                    kind == Join ? "Enter the match's code." : "Enter the match's address.", ""));
            }
            var result = new TaskCompletionSource<SessionResult>();
            Ask(kind, member, text, number, scene, (ok, reason, message, room) => result.TrySetResult(new SessionResult(ok, reason, message, room)));
            return result.Task;
        }

        // A player as Session's requests name one from plain C#: PurrNet's id of it, which what takes the request
        // finds the match's player by (0 for none: PurrNet's server is no player of a match)
        internal static int Number(PlayerID player) => unchecked((int)(uint)player.id.value);

        internal static void Ask(int kind, string member, string text = null, int number = 0, string scene = null,
            Action<bool, DisconnectReason, string, string> done = null)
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
            requests(kind, member, text, unchecked((uint)number), scene, done);
        }
    }
}
