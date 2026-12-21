using System;
using System.Runtime.InteropServices;

namespace PurrNet.Cheetah.Unity
{
    // purr/embed.h, laid out byte for byte: both structs have no padding the C
    // compiler adds, and purr/embed.h asserts their sizes.

    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct PurrEmbedTouch
    {
        public uint phase;  // 0 began, 1 moved, 2 ended, 3 canceled
        public uint source; // The system's number for the finger while it touches
        public float x, y;  // Logical pixels from the top left, y down
    }

    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct PurrEmbedInput
    {
        public const int TextMax = 32;
        public const int TouchMax = 32;

        public fixed byte keys[16]; // Held keys, a bit each, in Purr's keyboard order (PurrInputReader.Keys)
        public float mouseX, mouseY; // Logical pixels from the top left, y down
        public float wheelX, wheelY; // This frame's scroll, y positive away from the user
        public float movedX, movedY; // This frame's movement while the cursor is locked, y down
        public uint mouseButtons;    // Left, right, middle, back, forward
        public byte mouseLocked;
        public byte gamepad;
        public byte touchscreen;
        public byte pad;
        public float leftX, leftY, rightX, rightY; // Sticks, y down as gamepads report it
        public float leftTrigger, rightTrigger;
        public uint gamepadButtons; // purr/devices.h's order: purr_gamepad's buttons, the d-pad's after
        public uint textCount;
        public fixed uint text[TextMax];
        public uint touchCount;
        public fixed byte touches[TouchMax * 16]; // PurrEmbedTouch each

        public const int Size = 724;

        // Holds the key named as the Input System names it ("a", "space", "leftArrow": PurrInputReader.Keys), or lets
        // it go: false for a name Purr's keyboard hasn't.
        public bool Hold(string key, bool held = true)
        {
            var i = System.Array.IndexOf(PurrInputReader.Keys, key);
            if (i < 0) return false;
            if (held) keys[i / 8] |= (byte)(1 << (i % 8));
            else keys[i / 8] &= (byte)~(1 << (i % 8));
            return true;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct PurrEmbedStatus
    {
        public uint state;          // PurrSessionState
        public uint reason;         // Why it's offline again
        public uint player;         // This machine's player: its index + 1, 0 for none
        public uint pingMs;
        public uint verifiedTick;
        public uint predictedTick;
        public uint delayTicks;
        // The times the server sent this machine the world again, by why: `resyncs` after a tick the server confirmed
        // came out otherwise here (a fault: code that isn't deterministic, a world written from outside the
        // simulation), `worldResends` with nothing found wrong with its world (it fell more than four seconds
        // behind, as an editor that stood still does, or the build changed under the match). A game whose players
        // each see part of the world counts every world sent again as a `worldResends`, and in `repairs` what it
        // took in a world's place after a tick came out otherwise, which is no fault there (something hidden did it)
        public uint resyncs;
        public uint worldResends;
        public uint repairs;
        public ulong sentBytes;
        public ulong receivedBytes;
        public byte server;         // This machine runs the server
        public byte open;           // ...and other machines can join it
        // 1 while a Consensus room opens, the match going on meanwhile; 2 in one, whose match has no host among its players
        public byte consensus;
        public fixed byte pad[1];
        public fixed byte room[64];
        public fixed byte message[256];
        public byte quit;           // The game asked to quit (Application.Quit): PurrRunner.quitAsked
        public byte startHeld;      // A start waits for its opening (PurrRunner.OpenWithStartScenes)
        public ushort match;        // The match it's in or last was, counted: another as one ends and another begins
        public uint disconnects;    // Matches it has left, been sent out of or failed to join, counted as Disconnected is said
        public uint againTicks;     // Predicted ticks it ran again in this match, after one went otherwise than it guessed

        public const int Size = 392;
    }

    // purr_embed_travel_state: what time travel is doing (PurrRunner.travel)
    public enum PurrTravelState : uint
    {
        Off = 0,     // Nothing kept: PurrRunner.timeTravel is off
        None = 1,    // No match it can pause (PurrTravel.why says why), and no recording shown
        Live = 2,    // The match runs, recorded
        Paused = 3,  // Paused, showing PurrTravel.shown; with `background`, the match goes on behind it
        Replay = 4,  // Showing a recording; the match, if any, is paused
    }

    // purr_embed_travel: where time travel is. Tick n is the world after n ticks.
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct PurrTravel
    {
        public PurrTravelState state;
        public uint first;      // The first tick that shows
        public uint kept;       // ...the first that shows at once (the ones before are made again from the start)
        public uint last;       // ...and the last
        public uint shown;      // The tick shown
        public uint tickRate;
        public uint checkedTo;  // Replaying: ticks made again and checked so far
        public uint differs;    // ...the first whose world wasn't the recording's (0: none)
        public uint unreadable; // ...the first this build couldn't replay (0: none)
        public byte playing;    // Replaying: it plays at the tick rate
        public byte otherBuild; // The recording was made by a build whose simulation code was another (1), or whose
                                // data was laid out otherwise (2): its worlds carried over by name, its ticks unchecked
        public byte background; // Other machines are in the match: it goes on behind what's shown
        public byte followed;   // 1, 2: followed, not recorded: the ticks this machine had confirmed are kept (from
                                // `first`), and it can't be taken back or recorded from here. 1: another machine's
                                // match in a game that hides state; 2: a sharded match (each tick its player's home
                                // shard with the others beside it). 3: another machine's match recorded here from what
                                // it sends (a game that hides nothing): all but taking it back
        public ulong hash;      // The shown world's
        public ulong expected, got; // At `differs`: the recording's hash, and this build's
        public fixed byte whyBytes[128];
        public fixed byte refusedBytes[128];
        // A recording of another layout (otherBuild 2): what didn't carry over by name
        public uint fieldsReset;      // Fields whose type changed to one they don't convert to: at their defaults
        public uint entitiesDropped;  // Entities no storage of this build takes
        public uint tasksDropped;     // Waiting tasks whose code changed
        public uint padEnd;

        public const int Size = 336;

        // Why the match can't pause now, "" when it can
        public string why
        {
            get { fixed (byte* p = whyBytes) return Nul(p, 128); }
        }

        // Why the last recording given to replay wasn't, "" when it was
        public string refused
        {
            get { fixed (byte* p = refusedBytes) return Nul(p, 128); }
        }

        static string Nul(byte* bytes, int capacity)
        {
            var n = 0;
            while (n < capacity && bytes[n] != 0) n++;
            return System.Text.Encoding.UTF8.GetString(bytes, n);
        }
    }

    public enum PurrSessionState : uint
    {
        Offline = 0,
        Connecting = 1,
        Connected = 2,
    }

    // purr_session_request_kind: what Session calls ask.
    public enum PurrRequest : uint
    {
        Start = 1,   // Main's match
        Join = 2,    // A room, by its code
        Connect = 3, // A machine, by its address
        Leave = 4,
        Open = 5,    // Other machines can join the match this machine runs
        Close = 6,   // ...and no longer
        Kick = 7,    // A player of the match this machine runs, by its number, with a message
        KickAll = 8, // With a message
        End = 9,     // The match this machine runs ends, for everyone
        Ban = 13,    // A player, by its number, with a message: kicked, and kept out for the rest of the match
        Unban = 14,  // ...and let in again
    }

    // purr/embed.h's PURR_EMBED_NETWORK_*: what the match asks of the network Unity supplies
    public enum PurrNetworkAsk : uint
    {
        Idle = 0, // No match is on it: nothing to listen for or reach
        Host = 1, // The match this machine runs takes players (Session.Open): listen for them
        Join = 2, // This machine joins the match at `Text` (Session.Join): reach its host
    }

    // purr_disconnect_reason: why a machine left a match, as the game's Disconnected says it
    public enum PurrDisconnect : uint
    {
        Left = 0,
        TimedOut = 1,   // The host stopped answering, or never did
        WrongBuild = 2, // The host runs another build of the game
        ServerLeft = 3, // The host's machine left
        Failed = 4,     // It couldn't start: a port in use, an address that is none
        Ended = 5,
        Kicked = 6,
        Banned = 7,
        Full = 8,       // No room left
        Closed = 9,     // The match takes no new players
        Denied = 10,    // Who this player is wasn't accepted
    }

    // purr_embed_check, byte for byte
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct PurrEmbedCheck
    {
        public ulong id;    // Names it to the answer
        public byte* proof; // What the joining machine sent: until the next call
        public uint size;
        public uint peer;   // The player's number on the network Unity supplies; 0 on Purr's own
    }

    // purr_embed_network, byte for byte: purr/embed.h asserts its size
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct PurrEmbedNetwork
    {
        public uint ask;       // PurrNetworkAsk
        public uint serial;    // Another number each time what's asked is said anew: what's handed in names it
        public uint port;      // Host: port from Session.Open, 0 if unsaid. Consensus join: this build's player capacity.
        public uint datagram;  // The largest datagram the supplied network said it carries, 0 for 1,200 or more
        public byte supplied;  // Unity supplies the match's network
        public byte connected; // Join: the connection to the host is made
        public byte moved;     // The asking is of a match that changed hands: its host went, and it goes on here (Host) or at `text` (Join)
        public byte migrates;  // The game's matches change hands (settings { hostMigration = true; }): a host names who takes its match over
        public fixed byte text[256]; // Join: what the game passed Session.Join; a match that changed hands: where it goes on, as its host said it

        public const int Size = 276;

        public PurrNetworkAsk Ask => (PurrNetworkAsk)ask;

        // Join: what the game passed Session.Join. It makes a string: read it when `serial` changes, not every frame
        public string Text
        {
            get
            {
                fixed (byte* p = text)
                {
                    var n = 0;
                    while (n < 256 && p[n] != 0) n++;
                    return System.Text.Encoding.UTF8.GetString(p, n);
                }
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct PurrEmbedDesc
    {
        public IntPtr game;        // const purr_host_game *: a game linked in
        public IntPtr pack;        // const uint8_t *
        public UIntPtr packSize;
        public int tickRate;
        public int argc;
        public IntPtr argv;        // char **
        public IntPtr gameName;    // const char *
        public IntPtr relay;       // const char *
        public IntPtr libraryDir;  // const char *: the folder purr writes game-<n> libraries to
        public IntPtr projectKey;  // const char *: PurrLay's project key when standalone PurrRunner opens rooms (NULL for $PURR_PROJECT_KEY or shared test relay)
        public byte startHeld;     // bool: Main's match waits for the first frame, for its opening (purr_embed_opening)
        public IntPtr buildHint;   // const char *: what makes a build where libraryDir has none, in this editor's words
    }
}
