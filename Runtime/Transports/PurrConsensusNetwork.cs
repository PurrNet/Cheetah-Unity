using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using PurrNet.Transports;

namespace PurrNet.Cheetah.Unity
{
    // Both roles are clients of the same PurrLay clock. The manager owns start
    // and stop, the native session owns the simulation and verified roster.
    internal sealed unsafe class PurrConsensusNetwork : IConsensusNetwork
    {
        delegate bool Bind(NetworkManager manager, out Func<(int serial, bool create, string room, int port)> request,
            out Action<int, uint, uint> applied, out Action<int, DisconnectReason> close);
        delegate bool BindRouted(NetworkManager manager, out Func<(int serial, bool create, string room, int port)> request,
            out Action<int, uint, uint> applied, out Action<int, DisconnectReason> close,
            out Func<(Uri balancer, string project, string region)> route);
        // Its players and the ones returning are a bit each in 32 bits. The two above have eight of each in one number.
        delegate bool BindWide(NetworkManager manager, out Func<(int serial, bool create, string room, int port)> request,
            out Action<int, uint, uint, uint> applied, out Action<int, DisconnectReason> close,
            out Func<(Uri balancer, string project, string region)> route);
        // A bit each in 64 bits: rooms of up to 64 players
        delegate bool BindSeats(NetworkManager manager, out Func<(int serial, bool create, string room, int port)> request,
            out Action<int, uint, ulong, ulong> applied, out Action<int, DisconnectReason> close,
            out Func<(Uri balancer, string project, string region)> route);

        // With every region to ask for a new room, nearest first where Region is Auto
        delegate bool BindRegions(NetworkManager manager, out Func<(int serial, bool create, string room, int port)> request,
            out Action<int, uint, ulong, ulong> applied, out Action<int, DisconnectReason> close,
            out Func<(Uri balancer, string project, string[] regions)> route);

        // Older PurrNet packages have no mode selector. Discover the optional
        // hook once and use typed delegates for the lifetime of the manager.
        static Bind Find(string name) => (Bind)typeof(NetworkManager)
            .GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance)?.CreateDelegate(typeof(Bind));
        static readonly Bind extended = Find("BindConsensusV3");
        static readonly Bind bind = extended ?? Find("BindConsensus");
        static readonly Action<PurrTransport, int> reportProtocol = (Action<PurrTransport, int>)typeof(PurrTransport)
            .GetMethod("ReportConsensusProtocol", BindingFlags.NonPublic | BindingFlags.Instance)
            ?.CreateDelegate(typeof(Action<PurrTransport, int>));
        static readonly BindRouted routed = (BindRouted)typeof(NetworkManager)
            .GetMethod("BindConsensusRouted", BindingFlags.NonPublic | BindingFlags.Instance)?.CreateDelegate(typeof(BindRouted));
        static readonly BindWide wide = (BindWide)typeof(NetworkManager)
            .GetMethod("BindConsensusWide", BindingFlags.NonPublic | BindingFlags.Instance)?.CreateDelegate(typeof(BindWide));
        static readonly BindSeats sixtyFour = (BindSeats)typeof(NetworkManager)
            .GetMethod("BindConsensusSeats", BindingFlags.NonPublic | BindingFlags.Instance)?.CreateDelegate(typeof(BindSeats));
        static readonly BindRegions everyRegion = (BindRegions)typeof(NetworkManager)
            .GetMethod("BindConsensusRegions", BindingFlags.NonPublic | BindingFlags.Instance)?.CreateDelegate(typeof(BindRegions));
        // How many players the installed PurrNet can be told of
        static readonly uint seatsMost = everyRegion != null || sixtyFour != null ? 64u : wide != null ? 32u : extended != null || routed != null ? 8u : 2u;

        internal static bool TryBind(NetworkManager manager, out IPurrNetwork network)
        {
            network = null;
            Func<(Uri balancer, string project, string region)> route = null;
            Func<(Uri, string, string[])> regions = null;
            Func<(int, bool, string, int)> request;
            Action<int, uint, ulong, ulong> applied;
            Action<int, DisconnectReason> close;
            if (everyRegion != null)
            {
                if (!everyRegion(manager, out request, out applied, out close, out regions)) return false;
            }
            else if (sixtyFour != null)
            {
                if (!sixtyFour(manager, out request, out applied, out close, out route)) return false;
            }
            else if (wide != null)
            {
                // Its rooms are of 32 players at most (seatsMost): the high bits are never set
                if (!wide(manager, out request, out var told, out close, out route)) return false;
                applied = (attempt, player, roster, returning) => told(attempt, player, (uint)roster, (uint)returning);
            }
            else
            {
                Action<int, uint, uint> narrow;
                if (routed != null)
                {
                    if (!routed(manager, out request, out narrow, out close, out route)) return false;
                }
                else if (bind == null || !bind(manager, out request, out narrow, out close)) return false;
                applied = (attempt, player, roster, returning) => narrow(attempt, player, (uint)(roster | returning << 8));
            }
            if (route != null)
                regions = () =>
                {
                    var (balancer, project, region) = route();
                    return (balancer, project, region == null ? null : new[] { region });
                };
            network = new PurrConsensusNetwork(manager, request, applied, close, regions);
            return true;
        }

        readonly NetworkManager manager;
        readonly Func<(int serial, bool create, string room, int port)> request;
        readonly Action<int, uint, ulong, ulong> applied;
        readonly Action<int, DisconnectReason> close;
        readonly Func<(Uri balancer, string project, string[] regions)> route;
        readonly byte[] packet = new byte[1208];
        PurrConsensusSocket socket;
        bool reported;
        int attempt;
        uint serial;
        // Even when several changes arrive together, deliver each after the
        // runner has refreshed its views. At most one update per closed tick.
        (ulong active, ulong returning)[] rosters = new (ulong, ulong)[8];
        int rosterCount;
        bool detached, farewell;
        string start;

        // The game and runner can be rebuilt between attempts. Keep credentials
        // in memory with the manager, never in scene data, logs or world state.
        sealed class Seat
        {
            public int port;
            public string room;
            public byte[] build; // The room was opened with this simulation, and the relay knows it by it...
            public byte[] runs;  // ...and its match runs this one, once its players changed the code
            public PurrConsensusSocket.Reservation reservation;
        }

        static readonly ConditionalWeakTable<NetworkManager, List<Seat>> seats = new();
        Seat seat;

        bool Open(PurrRunner runner, byte[] simulation, uint capacity)
        {
            var room = request();
            // PurrNet captured the endpoint and active project before raising Connecting.
            var (balancer, project, regions) = route == null ? default : route();
            // PurrNet gives an empty project in the editor alone: rooms of no project, which a build can't have
            if (balancer != null && (project == null || project.Length == 0 && !UnityEngine.Application.isEditor || capacity < 2)) return false;
            var saved = seats.GetOrCreateValue(manager);
            for (int i = saved.Count - 1; i >= 0; i--)
            {
                var candidate = saved[i];
                if (candidate.reservation.Expired)
                    saved.RemoveAt(i);
                else if (candidate.port == room.port && candidate.room == room.room &&
                         candidate.reservation.balancer == balancer && candidate.reservation.project == project &&
                         candidate.runs.AsSpan().SequenceEqual(simulation))
                    seat = candidate;
            }
            if (seat == null)
            {
                seat = new Seat { port = room.port, room = room.room, build = simulation, runs = simulation,
                    reservation = new PurrConsensusSocket.Reservation { balancer = balancer, project = project } };
                saved.Add(seat);
            }
            socket = new PurrConsensusSocket(room.port, room.room, room.create, seat.runs, seat.reservation,
                capacity, runner.ConsensusSnapshotBytes,
                regions, runner.ConsensusReady, capacity != 0 && runner.ConsensusMargin, runner.ConsensusRate,
                runner.ConsensusWorlds, runner.ConsensusOmit, runner.ConsensusTrip, seat.build);
            return true;
        }

        PurrConsensusNetwork(NetworkManager manager, Func<(int, bool, string, int)> request,
            Action<int, uint, ulong, ulong> applied, Action<int, DisconnectReason> close, Func<(Uri, string, string[])> route)
        {
            this.manager = manager;
            this.request = request;
            this.applied = applied;
            this.close = close;
            this.route = route;
        }

        public int Datagram => 1200;

        public string Start
        {
            get
            {
                if (manager == null) return null;
                var next = request();
                if (next.serial == 0) return null;
                if (attempt != next.serial)
                {
                    if (attempt != 0) return null;
                    attempt = next.serial;
                    start = "--join " + next.room;
                }
                return start;
            }
        }

        public bool Opens => manager != null && request().create;

        bool Current => manager != null && manager.transport is PurrTransport && attempt != 0 &&
                        request().serial == attempt;

        public void BeforeFrame(PurrRunner runner)
        {
            runner.NetworkState(out var state);
            if (state.Ask == PurrNetworkAsk.Idle) return;
            if (!Current)
            {
                runner.NetworkFailed(state.serial, PurrDisconnect.Left, "");
                return;
            }
            if (state.Ask != PurrNetworkAsk.Join || (serial != 0 && serial != state.serial))
            {
                runner.NetworkFailed(state.serial, PurrDisconnect.Failed,
                    "Use NetworkManager to start a new consensus room.");
                return;
            }
            serial = state.serial;
            if (state.connected == 0)
            {
                runner.NetworkFailed(serial, PurrDisconnect.Failed,
                    "This simulation build cannot join a consensus room. Update purr and rebuild the game.");
                return;
            }
            if (PurrAuthentication.Named != null || manager.authenticator != null)
            {
                runner.NetworkFailed(serial, PurrDisconnect.Denied,
                    "A server authenticator requires Player Hosted. The consensus relay cannot validate it.");
                return;
            }
            if (socket == null) return;

            // NetworkIn copies each record. Do not retain a borrowed socket buffer.
            int received = 0;
            while (received < 128 && socket.TryRead(packet, 8, out int size))
            {
                // A browser can open the data channel and receive its welcome
                // during the same poll. Report before applying that welcome.
                if (!reported && socket.Protocol != 0)
                {
                    reportProtocol?.Invoke((PurrTransport)manager.transport, socket.Protocol);
                    reported = true;
                }
                fixed (byte* bytes = packet)
                {
                    *(uint*)bytes = 0;
                    *(uint*)(bytes + 4) = (uint)size;
                }
                if (runner.NetworkIn(serial, packet, 8 + ((size + 3) & ~3)) != 1)
                {
                    runner.NetworkFailed(serial, PurrDisconnect.Failed, "The consensus input queue is full. Rejoin the room.");
                    return;
                }
                received++;
            }
            if (received == 0 && socket.Error is string error)
                runner.NetworkFailed(serial, PurrDisconnect.Failed, error);
        }

        static uint Word(byte* at) => at[0] | (uint)at[1] << 8 | (uint)at[2] << 16 | (uint)at[3] << 24;
        static ulong Words(byte* at) => Word(at) | (ulong)Word(at + 4) << 32;

        bool Flush(PurrRunner runner, uint capacity)
        {
            var bytes = runner.NetworkOut(out uint size);
            uint at = 0;
            bool opening = socket == null; // What comes with the simulation's ID
            while (at < size)
            {
                if (size - at < 8) return false;
                var length = *(uint*)(bytes + at + 4);
                at += 8;
                if (length == 0 || length > 1200 || length > size - at) return false;
                var data = bytes + at;
                if (socket == null)
                {
                    if (length != 33 || data[0] != 1 || !Current) return false;
                    var simulation = new byte[32];
                    fixed (byte* dest = simulation) Buffer.MemoryCopy(data + 1, dest, 32, 32);
                    if (!Open(runner, simulation, capacity)) return false;
                }
                else if (data[0] == 2 && (length == 17 || length == 9 || length == 2 || length == 3))
                {
                    // This local notification never goes over the socket: 64 bits each. A game built before that says
                    // 32, and one before that 8.
                    if (rosterCount == rosters.Length) Array.Resize(ref rosters, rosters.Length * 2);
                    rosters[rosterCount++] = length == 17 ? (Words(data + 1), Words(data + 9))
                        : length == 9 ? (Word(data + 1), Word(data + 5)) : (data[1], length == 3 ? data[2] : 0ul);
                }
                else if (data[0] == 3 && length == 33)
                {
                    // Another build of the simulation went into the match: coming back, it is this one that asks
                    var runs = new byte[32];
                    fixed (byte* dest = runs) Buffer.MemoryCopy(data + 1, dest, 32, 32);
                    seat.runs = runs;
                    // The relay takes in those who have it from now on. One from before 2026-12-24 passes over it
                    packet[0] = 0x1c;
                    Buffer.BlockCopy(runs, 0, packet, 1, 32);
                    if (!socket.Send(packet, 0, 33)) return false;
                }
#if UNITY_EDITOR
                else if (data[0] == 0x1b)
                {
                    // What this editor says to another's: the seat it goes to, and at least a byte
                    if (length < 3) return false;
                    fixed (byte* dest = packet) Buffer.MemoryCopy(data, dest, packet.Length, length);
                    socket.SendEdits(packet, (int)length);
                }
#endif
                else if (data[0] == 0x1a)
                {
                    // The world its player had before a lost connection, said
                    // once after the hello. A relay that wasn't told this
                    // player can come back with one never hears of it.
                    if (length != 45) return false;
                    if (socket.OffersWorlds)
                    {
                        fixed (byte* dest = packet) Buffer.MemoryCopy(data, dest, packet.Length, length);
                        if (!socket.SendFirst(packet, (int)length)) return false;
                    }
                }
                else
                {
                    // The native session answers a ready request in one packet
                    // and says farewell (0x19) in one byte when its player
                    // leaves on purpose. Only this adapter may construct a batch (0x17).
                    if (data[0] == 0x19 ? length != 1 :
                        data[0] == 0x18 ? !socket.OffersReady : data[0] < 0x10 || data[0] > 0x16) return false;
                    if (socket.Batches && size - at >= ((length + 3u) & ~3u) + 16u &&
                        (data[0] == 0x10 || data[0] == 0x13))
                    {
                        uint start = at - 8;
                        int window = (int)Math.Min(size - start, (uint)PurrConsensusSocket.BatchWindow);
                        int used = PurrConsensusSocket.PackBatch(new ReadOnlySpan<byte>(bytes + start, window), packet, out int n);
                        if (used != 0)
                        {
                            if (!socket.Send(packet, 0, n)) return false;
                            at = start + (uint)used;
                            continue;
                        }
                    }
                    fixed (byte* dest = packet) Buffer.MemoryCopy(data, dest, packet.Length, length);
                    // The room's opening goes right behind the hello, for its first tick to have it
                    if (!(data[0] == 0x11 && opening ? socket.SendFirst(packet, (int)length) : socket.Send(packet, 0, (int)length))) return false;
                    if (packet[0] == 0x19) farewell = true;
                }
                at += (length + 3u) & ~3u;
            }
            return at == size;
        }

        public void AfterFrame(PurrRunner runner)
        {
            if (attempt == 0) return;
            runner.NetworkState(out var state);
            detached = state.Ask != PurrNetworkAsk.Join;
            if (socket == null && !detached && state.port > seatsMost)
            {
                runner.NetworkFailed(serial, PurrDisconnect.Failed, $"This game takes up to {state.port} players and the installed PurrNet " +
                    $"plays Consensus with up to {seatsMost}. Update PurrNet, or set maxPlayers to {seatsMost} or fewer in [assembly: Settings].");
                return;
            }
            if (!Flush(runner, state.port) && Current)
                runner.NetworkFailed(serial, PurrDisconnect.Failed, socket?.Error ??
                    "Unable to send consensus data. Check the PurrLay service and rebuild the simulation.");
        }

        public void Applied(in PurrEmbedStatus status)
        {
            if (attempt == 0) return;
            if (status.state == (uint)PurrSessionState.Offline)
            {
                Finish((PurrDisconnect)status.reason switch
                {
                    PurrDisconnect.Left => DisconnectReason.ClientRequest,
                    PurrDisconnect.TimedOut => DisconnectReason.Timeout,
                    PurrDisconnect.Ended => DisconnectReason.ServerRequest,
                    _ => DisconnectReason.ConnectionFailed
                });
            }
            else if (detached || !Current) Finish(DisconnectReason.ClientRequest);
            else if (rosterCount != 0 && status.state == (uint)PurrSessionState.Connected)
            {
                var count = rosterCount;
                rosterCount = 0;
                for (int i = 0; i < count && Current; ++i)
                    applied(attempt, status.player, rosters[i].active, rosters[i].returning);
            }
        }

        void Finish(DisconnectReason reason)
        {
            int id = attempt;
            if (reason == DisconnectReason.ServerRequest && manager != null && seat != null)
                seats.GetOrCreateValue(manager).Remove(seat);
            // The close is queued behind the farewell. Creating this room
            // again straight away waits for the relay to free its name.
            if (farewell && socket != null && seat != null) PurrConsensusSocket.Departed(seat.reservation, seat.room);
            socket?.Dispose();
            socket = null;
            farewell = false;
            reported = false;
            seat = null;
            rosterCount = 0;
            serial = 0;
            detached = false;
            attempt = 0;
            start = null;
            if (manager != null && id != 0) close(id, reason);
        }

        // The runner asked the match to leave just before this. Its farewell
        // is in NetworkOut and has to reach the socket before the close.
        public void Stop(PurrRunner runner)
        {
            if (socket != null) Flush(runner, 0);
            Finish(DisconnectReason.ClientRequest);
        }
    }
}
