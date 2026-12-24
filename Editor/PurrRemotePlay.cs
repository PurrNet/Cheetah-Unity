using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using PurrNet.Cheetah.Unity;
using Kind = PurrNet.Cheetah.Editor.PurrPlayPacket.Kind;

namespace PurrNet.Cheetah.Editor
{
    // The host's edits in every editor of its match (notes/unity/shared-play.md). While others are in the match it
    // takes no build by itself: what the host saves is sent, built by each follower who said yes, and swapped in once
    // every machine has it. A match with nobody else in it takes the project's builds as they come.
    [InitializeOnLoad]
    internal sealed class PurrRemotePlay
    {
        static PurrRemotePlay current;
        // The match takes its builds from here and no longer from the project's build folder
        internal static bool Active => current != null && current.held || PurrMatchEdits.Active;
        // ...and its prefabs and scenes stay as they are, but where a room's players all took in the project's own build
        internal static bool KeepsMap => Active && !PurrMatchEdits.RunsTheProject;
        // A follower's own saves wait for the match's end, and the host's for the edit under way
        internal static bool HoldBuild =>
            current != null && current.held && (!current.host || current.phase != Phase.Idle) || PurrMatchEdits.HoldBuild;
        internal static bool Asking => current != null && current.asking || PurrMatchEdits.Asking;
        static double Now => EditorApplication.timeSinceStartup;

        struct Arrived
        {
            public IPlayLink link;
            public uint peer;
            public bool server;
            public byte[] packet;
        }

        // What came while PurrNet was pumping, read in the editor's update
        static readonly Queue<Arrived> arrived = new Queue<Arrived>();
        static readonly List<uint> peers = new List<uint>();
        static uint given; // The match this couldn't begin in, said once

        static PurrRemotePlay()
        {
            PlayLink.Receive = (link, peer, server, bytes, at, size) =>
            {
                var packet = new byte[size];
                Buffer.BlockCopy(bytes, at, packet, 0, size);
                arrived.Enqueue(new Arrived { link = link, peer = peer, server = server, packet = packet });
            };
            PurrRunner.Stopped += runner => { if (current?.runner == runner) Close(); };
            AssemblyReloadEvents.beforeAssemblyReload += Close;
            EditorApplication.playModeStateChanged += change =>
            {
                if (change != PlayModeStateChange.ExitingEditMode) return;
                PurrPlayBuild.Sweep();
                PurrPlayBuild.PlayBegins();
            };
            EditorApplication.update += Tick;
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying) return;
            var runner = PurrRunner.current;
            if (runner == null || !runner.running || !(runner.network is IPlayLink link))
            {
                Close();
                return;
            }
            runner.NetworkState(out var state);
            if (current != null && (current.runner != runner || current.link != link || current.serial != state.serial))
            {
                // A match that changed hands goes on with the host's edits, which the new host's project doesn't have
                if (state.moved != 0 && current.changed && current.runner == runner && current.link == link)
                {
                    current.serial = state.serial;
                    current.End("The match changed hosts. Edits are shared again in the next match");
                }
                else Close();
            }
            try
            {
                if (current == null && state.serial != given)
                {
                    if (state.Ask == PurrNetworkAsk.Host)
                    {
                        peers.Clear();
                        link.Peers(peers);
                        if (peers.Count > 0 || arrived.Count > 0) current = new PurrRemotePlay(runner, link, state.serial, true);
                    }
                    else if (state.Ask == PurrNetworkAsk.Join && state.connected != 0
                             && runner.state == PurrSessionState.Connected && runner.status.server == 0)
                    {
                        current = new PurrRemotePlay(runner, link, state.serial, false);
                        current.Send(0, Kind.Hello);
                    }
                }
                while (arrived.Count > 0)
                {
                    var next = arrived.Dequeue();
                    if (current != null && current.phase != Phase.Ended && next.link == link && next.server == current.host) current.Read(next);
                }
                current?.Update();
            }
            catch (Exception e)
            {
                // Nothing here may stop the match. What was under way is let go of, and the next save tries again.
                if (current == null)
                {
                    given = state.serial;
                    Debug.LogWarning($"Purr: can't share edits in this match: {e.Message}");
                }
                else current.Refuse(e.Message);
            }
        }

        static void Close()
        {
            arrived.Clear();
            if (current == null) return;
            var ended = current;
            current = null;
            PurrEditsPrompt.Dismiss();
            ended.build?.Dispose();
            if (ended.held && ended.runner != null) ended.runner.ReloadFrom(null);
        }

        // The project was built while its game plays
        internal static void Built()
        {
            if (PurrMatchEdits.Built()) return;
            if (!Active) PurrRunner.CheckBuild();
            else if (current.host) current.built = true;
        }

        // The answer to "The host changed the game's code. Run their edits on this machine?"
        internal static void Answer(bool yes, bool always = false)
        {
            if (PurrMatchEdits.Asking) PurrMatchEdits.Answer(yes, always);
            if (!Asking) return;
            if (yes && always)
            {
                PurrSettings.instance.takeHostEdits = true;
                PurrSettings.instance.Save();
            }
            current.Say(yes);
        }

        enum Phase { Idle, Sending, Receiving, Building, Waiting, Applying, Ended }

        // Another machine of a match this one hosts
        sealed class Other
        {
            public uint peer;
            public double since;
            public bool seen;             // The network has had it: gone from there, it left
            public bool editor, asked, accepted, declined, lost;
            public bool sent, ready, applied; // Of the edit under way
        }

        readonly PurrRunner runner;
        readonly IPlayLink link;
        readonly bool host;
        uint serial;
        PurrPlayBuild build;
        bool held, changed;
        Phase phase;
        int round, size, taken;
        double deadline;

        // The host's
        readonly List<Other> others = new List<Other>();
        bool built;
        byte[] edit; // The last save the others don't have
        int sent;
        string said;

        // A follower's
        readonly MemoryStream incoming = new MemoryStream();
        bool asked, asking, accepted, mains;

        PurrRemotePlay(PurrRunner runner, IPlayLink link, uint serial, bool host)
        {
            this.runner = runner;
            this.link = link;
            this.serial = serial;
            this.host = host;
            if (host) Hold(); // From the first other machine on, before another build can come
        }

        void Hold()
        {
            if (held) return;
            build = new PurrPlayBuild(host, runner.schema);
            runner.ReloadFrom(build.Watch);
            held = true;
        }

        void Send(uint peer, Kind kind, byte[] body = null, int at = 0, int length = 0)
        {
            link.Send(peer, PurrPlayPacket.Write(kind, round, body, at, length));
        }

        void Tell(Kind kind)
        {
            foreach (var other in others) if (other.sent) Send(other.peer, kind);
        }

        Other Find(uint peer)
        {
            foreach (var other in others) if (other.peer == peer) return other;
            var added = new Other { peer = peer, since = Now };
            others.Add(added);
            return added;
        }

        void Read(Arrived from)
        {
            if (!PurrPlayPacket.Read(from.packet, out var kind, out var of, out var body)) return;
            if (host) Heard(Find(from.peer), kind, of, body);
            else Told(kind, of, body);
        }

        // ---- The host ----

        void Heard(Other other, Kind kind, int of, ArraySegment<byte> body)
        {
            switch (kind)
            {
                case Kind.Hello:
                    other.editor = true;
                    Send(other.peer, Kind.Welcome);
                    return;
                case Kind.Accept:
                    other.accepted = true;
                    other.declined = false;
                    return;
                case Kind.Decline:
                    other.declined = true;
                    return;
            }
            if (of != round || !other.sent) return;
            if (kind == Kind.Ready && phase == Phase.Waiting) other.ready = true;
            if (kind == Kind.Applied && phase == Phase.Applying) other.applied = true;
            if (kind != Kind.Failed) return;
            if (phase == Phase.Applying) other.lost = other.applied = true;
            else if (phase != Phase.Idle)
                Refuse($"{link.Who(other.peer)} can't take it: {Encoding.UTF8.GetString(body.Array, body.Offset, body.Count)}");
        }

        void Host()
        {
            peers.Clear();
            link.Peers(peers);
            foreach (var peer in peers) Find(peer).seen = true;
            var came = false;
            for (var i = others.Count - 1; i >= 0; i--)
            {
                var other = others[i];
                if (!peers.Contains(other.peer) && (other.seen || Now - other.since > 5)) others.RemoveAt(i);
                else if (!other.sent) came = true;
            }
            if (others.Count == 0)
            {
                Close(); // Alone again: what the project builds is the match's, the last edit first
                return;
            }
            // Someone came with the build the others are about to leave: the edit is sent again, to all of them
            if (came && phase != Phase.Idle && phase != Phase.Applying)
            {
                Tell(Kind.Cancel);
                Reset();
            }
            if (built && phase == Phase.Idle && !PurrBuild.Building)
            {
                built = false;
                edit = null;
                said = null;
                edit = build.Prepare();
            }
            if (phase == Phase.Idle && edit != null && Everyone()) Begin();
            if (phase == Phase.Sending)
            {
                // Room is left for the match's own traffic, and the main thread isn't held by a large edit
                for (var i = 0; i < 12 && sent < edit.Length; i++)
                {
                    var count = Math.Min(PurrPlayPacket.Chunk, edit.Length - sent);
                    foreach (var other in others) Send(other.peer, Kind.Data, edit, sent, count);
                    sent += count;
                }
                if (sent == edit.Length) phase = Phase.Waiting;
            }
            if (phase == Phase.Waiting && others.TrueForAll(o => o.ready))
            {
                edit = null;
                Apply();
                Tell(Kind.Commit);
            }
            if (phase == Phase.Applying && runner.buildsTaken > taken)
            {
                if (Now > deadline)
                    foreach (var other in others) if (other.sent && !other.applied) other.lost = other.applied = true;
                if (others.TrueForAll(o => o.applied || !o.sent)) Reset();
            }
        }

        // Whether each machine can take the edit: those not asked yet are, and what the edit waits for is said once
        bool Everyone()
        {
            string waits = null, stuck = null;
            foreach (var other in others)
            {
                var why = other.lost ? "didn't take the last edit and has to join again"
                    : !other.editor ? "can't take edits because it isn't a Unity editor in the match"
                    : other.declined ? "said no to your edits" : null;
                if (why != null)
                {
                    if (!other.editor && Now - other.since < 3) return false; // It may only not have said yet
                    stuck = (stuck == null ? "" : stuck + "; ") + link.Who(other.peer) + " " + why;
                }
                else if (!other.accepted)
                {
                    if (!other.asked) Send(other.peer, Kind.Ask, build.Expected, 0, build.Expected.Length);
                    other.asked = true;
                    waits = (waits == null ? "" : waits + ", ") + link.Who(other.peer);
                }
            }
            if (stuck == null && waits == null) return true;
            var text = stuck ?? "Waiting for " + waits + " to accept your edits";
            if (text == said) return false;
            said = text;
            PurrBuild.Notify(stuck == null ? text : "Your edit waits: " + stuck);
            if (stuck != null)
                Debug.LogWarning($"Purr: your edit waits: {stuck}. The match takes it when that player leaves. To try it now, start Play again without them.");
            return false;
        }

        void Begin()
        {
            round++;
            sent = 0;
            said = null;
            phase = Phase.Sending;
            deadline = Now + 150;
            var length = BitConverter.GetBytes(edit.Length);
            foreach (var other in others)
            {
                other.sent = true;
                other.ready = other.applied = false;
                Send(other.peer, Kind.Begin, length, 0, 4);
            }
            PurrBuild.Notify("Sending your edit to the match");
        }

        // ---- A follower ----

        void Told(Kind kind, int of, ArraySegment<byte> body)
        {
            switch (kind)
            {
                case Kind.Welcome: // The host is an editor: what runs here is its code from now on
                    Hold();
                    return;
                case Kind.Ask:
                    if (!held || asked) return;
                    asked = true;
                    mains = !PurrSettings.instance.takeHostEdits && PurrPlayBuild.IsMains(body);
                    if (mains || PurrSettings.instance.takeHostEdits) Say(true);
                    else
                    {
                        asking = true;
                        PurrEditsPrompt.Open();
                    }
                    return;
                case Kind.Begin:
                    if (!accepted || of <= round || phase != Phase.Idle || body.Count != 4) return;
                    round = of;
                    size = BitConverter.ToInt32(body.Array, body.Offset);
                    if (size <= 0 || size > PurrPlayBuild.Limit) throw new InvalidDataException("the host's edit is malformed");
                    incoming.SetLength(0);
                    phase = Phase.Receiving;
                    deadline = Now + 150;
                    PurrBuild.Notify("Building the host's edit");
                    return;
            }
            if (of != round) return;
            if (kind == Kind.Data && phase == Phase.Receiving)
            {
                if (body.Count > size - incoming.Length) throw new InvalidDataException("the host's edit is malformed");
                incoming.Write(body.Array, body.Offset, body.Count);
            }
            if (kind == Kind.Commit && phase == Phase.Waiting) Apply();
            if (kind == Kind.Cancel && phase != Phase.Applying) Reset();
        }

        void Say(bool yes)
        {
            asking = false;
            accepted = yes;
            Send(0, yes ? Kind.Accept : Kind.Decline);
        }

        void Follow()
        {
            // Said no, and then yes in Project Settings
            if (asked && !asking && !accepted && PurrSettings.instance.takeHostEdits) Say(true);
            if (phase == Phase.Receiving && incoming.Length == size)
            {
                build.Start(incoming, mains && !PurrSettings.instance.takeHostEdits);
                phase = Phase.Building;
            }
            if (phase == Phase.Building && build.Built())
            {
                phase = Phase.Waiting;
                Send(0, Kind.Ready);
            }
            if (phase == Phase.Applying && runner.buildsTaken > taken)
            {
                Send(0, Kind.Applied);
                Reset();
            }
        }

        // ---- Both ----

        void Update()
        {
            if (phase == Phase.Ended) return;
            if (host) Host();
            else Follow();
            if (current != this || phase == Phase.Idle || phase == Phase.Ended || Now < deadline) return;
            if (phase == Phase.Applying && host && runner.buildsTaken > taken) return; // Only another is late (Host)
            Refuse("it took too long. Change something and save to try again");
        }

        void Apply()
        {
            taken = runner.buildsTaken;
            phase = Phase.Applying;
            deadline = Now + 30;
            changed = true;
            build.Commit();
        }

        void Reset()
        {
            build?.Stop();
            incoming.SetLength(0);
            phase = Phase.Idle;
            foreach (var other in others) other.sent = false;
        }

        void End(string text)
        {
            Reset();
            asking = false;
            PurrEditsPrompt.Dismiss();
            phase = Phase.Ended;
            PurrBuild.Notify(text);
        }

        // The edit under way isn't taken in, and the match stays on the last build everyone has
        void Refuse(string why)
        {
            var applying = phase == Phase.Applying;
            edit = null;
            try
            {
                if (host) Tell(Kind.Cancel);
                else if (phase != Phase.Idle)
                {
                    var text = Encoding.UTF8.GetBytes(why);
                    Send(0, Kind.Failed, text, 0, Math.Min(text.Length, PurrPlayPacket.Chunk));
                }
            }
            catch (Exception) { } // The connection is gone, which ends this by itself
            Reset();
            if (applying)
            {
                End("This machine couldn't take the edit. Start Play again");
                Debug.LogWarning($"Purr: this machine couldn't take the edit, so its code may differ from the rest of the match. Start Play again. {why}");
                return;
            }
            PurrBuild.Notify("The edit was skipped. See the Console");
            Debug.LogWarning($"Purr: {(host ? "your" : "the host's")} edit was skipped, so the match keeps the last build everyone has: {why}");
        }
    }
}
