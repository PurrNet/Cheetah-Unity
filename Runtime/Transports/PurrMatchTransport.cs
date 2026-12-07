using System;
using System.Collections.Generic;
using System.Globalization;
using PurrNet.Transports;
using UnityEngine;

namespace PurrNet.Simulation.Unity
{
    /// <summary>
    /// The game's matches go on a PurrNet transport: <c>Session.Open()</c> listens on it, <c>Session.Join(text)</c>
    /// connects through it, and <c>Session.room</c> is what others join by. Nothing of PurrNet but the transport runs:
    /// no <c>NetworkManager</c>, and none should own the same transport component.
    /// <para>
    /// Add a PurrNet transport (UDP Transport) to a GameObject and play: one of these is added beside it. Add this by
    /// hand to name a transport that is somewhere else, or where the scene has several.
    /// </para>
    /// </summary>
    [AddComponentMenu("PurrNet Simulation/Match Transport")]
    [DisallowMultipleComponent]
    public unsafe class PurrMatchTransport : MonoBehaviour, IPurrNetwork
    {
        [Tooltip("The PurrNet transport the game's matches go on. Empty: the one on this GameObject")]
        public GenericTransport transport;

        [Tooltip("The largest message the transport carries unreliably in one piece, in bytes. 0: what is known of it (UDP Transport 1023, Purr Transport 1007), else what it says of itself. A match needs 800")]
        [Min(0)]
        public int datagram;

        // Datagrams sent and received since the component was made, with their bytes, and those dropped here (longer
        // than a session takes, or more in a frame than a batch holds): for a test, a graph or a bug report
        public long Sent { get; private set; }
        public long Received { get; private set; }
        public long SentBytes { get; private set; }
        public long ReceivedBytes { get; private set; }
        public long Dropped { get; private set; }

        // What the match asked of the transport last, and whether it has it: listening, or connected to the host
        public PurrNetworkAsk Doing => doing;
        public bool Up => up;

        // Hosting a game whose matches change hands: one of its players is named to take the match over
        public bool Named => named;
        // The match it carries changed hands: its host went, and it goes on here or on the machine this one joined
        public bool Moved => moved;

        const int Longest = 1200;             // PURR_NET_MTU: no session takes a longer datagram
        const int Most = 8 * 1024 * 1024;     // A frame's batch at the most, as the embed's own
        const uint OpenPort = 7777;           // What Session.Open() says where the game's code names no port

        struct End
        {
            public uint serial, peer;
            public bool match;                // The match ends here, for `reason`; else the player at `peer` is gone
            public PurrDisconnect reason;
            public string message;
        }

        GenericTransport heard;               // The transport whose events this is subscribed to...
        ITransport net;                       // ...and its interface
        PurrRunner runner;
        PurrNetworkAsk doing;                 // What the transport was started for
        uint acted;                           // ...and the number the match gave that asking
        ushort port;                          // Hosting: the port
        string joined = "";                   // Joining: what Session.Join was given
        Channel channel = Channel.Unreliable;
        bool up;                              // It listens, or the connection to the host is made...
        bool said;                            // ...and the match was told
        bool down;                            // The transport stopped with no reason given
        bool threw;                           // A send threw, which the Console was told once
        bool moved;                           // The asking is of a match that changed hands: its host went
        bool migrates;                        // The game's matches change hands: hosting, this names who takes one over...
        bool routes;                          // ...where the transport says how a player's machine is reached
        bool named;                           // ...and it has: the player at `successor`
        uint successor;
        float nameAt;                         // When to ask again, where nobody could be named
        float again;                          // A moved match's host wasn't there yet: when to try once more, 0 for never
        System.Threading.Tasks.Task<MigrationJoinInfo> claim; // A moved match's room, asked of its relay
        float claimAt;                        // ...and when to ask again where the relay said not yet, 0 for never
        byte[] incoming = new byte[16 * 1024]; // What arrived since the last frame, as purr/embed.h's records
        int incomingSize;
        byte[] outgoing = new byte[16 * 1024]; // The match's batch, where the transport can read it
        readonly List<End> ended = new List<End>(4);

        // The transport this carries on: the one named, else the one beside it
        public GenericTransport Transport
        {
            get
            {
                if (transport != null) return transport;
                TryGetComponent(out GenericTransport beside);
                return beside;
            }
        }

        public int Datagram
        {
            get
            {
                if (datagram > 0) return datagram;
                var t = Transport;
                return t != null ? Carries(t) : 0;
            }
        }

        // The largest datagram every connection of `t` carries unreliably, from its first moment: 0 for 1,200 or more.
        protected virtual int Carries(GenericTransport t)
        {
            // LiteNetLib starts every connection at 1,024 bytes with one of its own in front, and finding the path's
            // size only raises that. (UDPTransport.GetMTU says 1,024 with no connection: one more than a send takes.)
            if (t is UDPTransport) return 1023;
            // The relay keeps 16 bytes of each of those for itself; its WebRTC channels take 1,024
            if (t is PurrTransport) return 1007;
            int says;
            try
            {
                says = t.transport.GetMTU(default, Pick(t.transport), true);
            }
            catch (Exception)
            {
                says = 0;
            }
            return says <= 0 || says >= Longest ? 0 : says;
        }

        // Datagrams go unreliably where the transport has that; where it has only reliable channels (a WebSocket,
        // PurrNet's Local Transport) they go on one of those, and a lost packet then holds back the ones behind it.
        static Channel Pick(ITransport t)
        {
            if (t.SupportsChannel(Channel.Unreliable)) return Channel.Unreliable;
            if (t.SupportsChannel(Channel.ReliableUnordered)) return Channel.ReliableUnordered;
            return Channel.ReliableOrdered;
        }

        void OnEnable()
        {
            Hear(Transport);
            // Enabled, or added, while a game runs that has no network: its matches go on this from now on
            var running = PurrRunner.Current;
            if (running != null && running.Network == null) running.Network = this;
        }

        void OnDisable()
        {
            // A match that is on the transport ends here, saying why: nothing would carry it
            if (doing != PurrNetworkAsk.Idle && runner != null && runner.Running)
            {
                runner.NetworkFailed(acted, PurrDisconnect.Failed,
                    "The match's transport was disabled or destroyed (its GameObject or its scene went): keep the Match Transport and its transport on a GameObject that lasts as long as the match, as the runner's does.");
                Flush(runner);
            }
            Halt();
            Hear(null);
            if (runner != null && ReferenceEquals(runner.Network, this)) runner.Network = null;
            runner = null;
        }

        void Hear(GenericTransport from)
        {
            if (ReferenceEquals(heard, from)) return;
            if (net != null)
            {
                net.onDataReceived -= OnData;
                net.onConnected -= OnConnected;
                net.onDisconnected -= OnDisconnected;
                net.onConnectionState -= OnState;
            }
            heard = from;
            net = from != null ? from.transport : null;
            if (net == null) return;
            net.onDataReceived += OnData;
            net.onConnected += OnConnected;
            net.onDisconnected += OnDisconnected;
            net.onConnectionState += OnState;
            channel = Pick(net);
        }

        // ---- Each frame ----

        public void BeforeFrame(PurrRunner from)
        {
            runner = from;
            if (net == null || doing == PurrNetworkAsk.Idle) return;
            if (moved) Move();
            float delta = Time.unscaledDeltaTime;
            try
            {
                // As PurrNet pumps a transport that has no manager (GenericTransport.Ping)
                net.UnityUpdate(delta);
                net.ReceiveMessages(delta);
            }
            catch (Exception e)
            {
                Debug.LogException(e, this);
                ended.Add(new End { serial = acted, match = true, reason = PurrDisconnect.Failed,
                                    message = $"The transport ({heard.GetType().Name}) threw as it received: {e.Message}" });
            }
            if (up && !said) Say(from);
            if (incomingSize > 0)
            {
                from.NetworkIn(acted, incoming, incomingSize);
                incomingSize = 0;
            }
        }

        public void AfterFrame(PurrRunner from)
        {
            runner = from;
            // Which connections ended, said after the frame that read what arrived before they did: a goodbye that
            // came with its connection's end is the reason the game hears
            if (down)
            {
                down = false;
                if (!Waits()) ended.Add(Stopped());
            }
            for (var i = 0; i < ended.Count; i++)
            {
                var end = ended[i];
                if (end.match) from.NetworkFailed(end.serial, end.reason, end.message);
                else from.NetworkPeer(end.serial, end.peer, false);
            }
            ended.Clear();
            Flush(from);
            from.NetworkState(out var state);
            if (state.serial != acted) Follow(from, ref state);
            if (migrates && !named && up && doing == PurrNetworkAsk.Host) Name(from);
        }

        public void Stop(PurrRunner from)
        {
            Flush(from);
            Halt();
            ended.Clear();
            acted = 0;
            runner = null;
        }

        // What the match wrote goes out now, on the transport as it is
        void Flush(PurrRunner from)
        {
            var records = from.NetworkOut(out var size);
            if (net == null || doing == PurrNetworkAsk.Idle) return;
            try
            {
                if (records != null && size > 0) Send(records, (int)size);
                net.SendMessages(Time.unscaledDeltaTime);
            }
            catch (Exception e)
            {
                Threw(e);
            }
        }

        void Send(byte* records, int size)
        {
            if (size > outgoing.Length) outgoing = new byte[Math.Max(size, outgoing.Length * 2)];
            fixed (byte* to = outgoing) Buffer.MemoryCopy(records, to, outgoing.Length, size);
            var hosting = doing == PurrNetworkAsk.Host;
            for (var at = 0; at + 8 <= size;)
            {
                var peer = BitConverter.ToUInt32(outgoing, at);
                var length = (long)BitConverter.ToUInt32(outgoing, at + 4);
                if (length <= 0 || length > size - at - 8) break;
                var data = new ByteData(outgoing, at + 8, (int)length);
                if (hosting) net.SendToClient(new Connection((int)peer), data, channel);
                else net.SendToServer(data, channel);
                Sent++;
                SentBytes += length;
                at += 8 + (((int)length + 3) & ~3);
            }
        }

        void Threw(Exception e)
        {
            if (threw) return;
            threw = true;
            Debug.LogException(e, this);
            Debug.LogError($"Purr: the match's transport ({(heard != null ? heard.GetType().Name : "none")}) threw as it sent, and the datagrams of that frame are lost as a network loses them. " +
                           "If it says a message is too big, say what it carries in the Match Transport's Datagram field.", this);
        }

        // ---- What the match asks ----

        void Follow(PurrRunner from, ref PurrEmbedNetwork state)
        {
            Halt(); // What it had: its last datagrams went with the batch just sent
            acted = state.serial;
            var ask = (PurrNetworkAsk)state.ask;
            if (ask == PurrNetworkAsk.Idle) return;
            Hear(Transport);
            if (net == null)
            {
                ended.Add(new End { serial = acted, match = true, reason = PurrDisconnect.Failed,
                                    message = "The Match Transport has no transport to carry the match: add a PurrNet transport (UDP Transport) beside it, or name one in its Transport field." });
                return;
            }
            if (!heard.isSupported)
            {
                ended.Add(new End { serial = acted, match = true, reason = PurrDisconnect.Failed,
                                    message = $"{heard.GetType().Name} doesn't run on this platform ({Application.platform}): carry the match on a transport that does." });
                return;
            }
            moved = state.moved != 0;
            migrates = state.migrates != 0;
            string address = null;
            ushort placed = 0;
            if (moved && !Placed(state.Text, out address, out placed))
            {
                ended.Add(new End { serial = acted, match = true, reason = PurrDisconnect.Failed,
                                    message = $"The match's host left it to another machine, at a place this build's Match Transport can't read ('{state.Text}'): every player of a match needs the same build of the game." });
                return;
            }
            doing = ask;
            threw = false;
            try
            {
                if (ask == PurrNetworkAsk.Host)
                {
                    routes = heard is PurrTransport || (net is IHostMigrationPeerEndpointTransport says && says.supportsPeerHostMigration);
                    if (migrates && !routes)
                    {
                        Debug.LogWarning($"Purr: the game's matches change hands when their host leaves (settings {{ hostMigration = true; }}), and {heard.GetType().Name} doesn't say " +
                                         "how its players' machines are reached, so this match ends for everyone when its host goes. Carry it on UDP Transport, or override Where in a Match Transport of your own.", this);
                    }
                    // A match that changed hands is taken where its players were told it would be
                    port = moved && placed != 0 ? placed : Port(heard, state.port);
                    if (moved && heard is PurrTransport relay)
                    {
                        Claim(relay, from); // Its room, which the relay hands over: it listens once that's through (Move)
                        return;
                    }
                    Listen(heard, port);
                    if (net.listenerState == ConnectionState.Connected) up = true;
                }
                else
                {
                    joined = !moved ? state.Text
                        : heard is PurrTransport room ? room.roomName
                        : placed != 0 ? address + ":" + placed.ToString(CultureInfo.InvariantCulture) : address;
                    Connect(heard, joined);
                    if (net.clientState == ConnectionState.Connected) up = true;
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e, this);
                down = false;
                ended.Add(new End { serial = acted, match = true, reason = PurrDisconnect.Failed,
                                    message = $"The transport ({heard.GetType().Name}) threw as it started: {e.Message}" });
            }
        }

        // The transport stops, and what it says of its own stopping is nobody's news
        void Halt()
        {
            var was = doing;
            doing = PurrNetworkAsk.Idle;
            up = said = down = false;
            moved = migrates = routes = named = false;
            nameAt = again = claimAt = 0;
            claim = null;
            incomingSize = 0;
            if (net == null || was == PurrNetworkAsk.Idle) return;
            try
            {
                if (was == PurrNetworkAsk.Host)
                {
                    var all = net.connections;
                    for (var i = 0; all != null && i < all.Count; i++) net.FlushConnection(all[i], true);
                    net.StopListening();
                }
                else
                {
                    net.FlushConnection(default, false);
                    net.Disconnect();
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e, this);
            }
        }

        void Say(PurrRunner from)
        {
            said = true;
            // (For a match that changed hands, a host's address is also its word that it listens: the match is
            // taken over then, and not before)
            if (doing == PurrNetworkAsk.Host)
            {
                from.NetworkAddress(acted, Address(heard, port));
                return;
            }
            if (moved) from.NetworkAddress(acted, joined); // What the match is joined by now, for Session.room
            from.NetworkPeer(acted, 0, true);
        }

        // ---- A match that changes hands (settings { hostMigration = true; }) ----
        //
        // The host names one of its players, and where that player's machine would take the match over: every player
        // is told. When the host leaves, or its connection is lost, the match asks the one named to host there and
        // the others to join it (the state's `moved`), and goes on from the last tick each had, with nobody leaving
        // it but the host.

        // Hosting: who takes the match over. The first player in the transport's list whose machine the others can
        // reach and whom the match takes; one still being sent the world isn't yet, and is asked about again a
        // quarter of a second on. It stays the one named until its connection ends.
        void Name(PurrRunner from)
        {
            if (!routes) return;
            var now = Time.realtimeSinceStartup;
            if (now < nameAt) return;
            nameAt = now + 0.25f;
            var all = net.connections;
            for (var i = 0; all != null && i < all.Count; i++)
            {
                string where;
                try
                {
                    where = Where(heard, all[i]);
                }
                catch (Exception e)
                {
                    Debug.LogException(e, this);
                    routes = false; // Nobody is named: the match ends with its host
                    return;
                }
                if (where == null || !from.NetworkPlace(acted, (uint)all[i].connectionId, where)) continue;
                named = true;
                successor = (uint)all[i].connectionId;
                return;
            }
        }

        // What the other players reach `player`'s machine by once it hosts, as the letters and digits a match hands
        // its players (28 at the most), or null where that can't be said: a kind, then what the kind needs.
        //   "4", the port in four hex digits, an IPv4 address in eight: UDP Transport, which says the address the
        //        host sees the player at; the port is the one this host listens on, which the player's machine
        //        takes as it takes the match (the transport's own Server Port where this host has none)
        //   "n", the port, then an address that is letters and digits as it is (a Steam ID), 23 at the most
        //   "r": Purr Transport, whose room is the place: its relay hands the room to the player that claims it
        // A machine reads it back with Placed. An IPv6 address has no kind yet: such a player isn't named.
        protected virtual string Where(GenericTransport t, Connection player)
        {
            if (t is PurrTransport) return "r";
            if (!(t.transport is IHostMigrationPeerEndpointTransport says) || !says.supportsPeerHostMigration) return null;
            if (!says.TryGetPeerMigrationEndpoint(player, out var endpoint) || !endpoint.isValid) return null;
            return Place(endpoint.address, port != 0 ? port : endpoint.port);
        }

        protected static string Place(string address, ushort port)
        {
            var hex = port.ToString("x4", CultureInfo.InvariantCulture);
            if (string.IsNullOrEmpty(address)) return null;
            // (Digits alone are an ID, though IPAddress would read a small enough number as an address)
            if ((address.IndexOf('.') >= 0 || address.IndexOf(':') >= 0) && System.Net.IPAddress.TryParse(address, out var ip))
            {
                if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
                if (ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) return null;
                var b = ip.GetAddressBytes();
                return "4" + hex + b[0].ToString("x2", CultureInfo.InvariantCulture) + b[1].ToString("x2", CultureInfo.InvariantCulture)
                           + b[2].ToString("x2", CultureInfo.InvariantCulture) + b[3].ToString("x2", CultureInfo.InvariantCulture);
            }
            if (address.Length > 23) return null;
            foreach (var c in address)
            {
                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z'))) return null;
            }
            return "n" + hex + address;
        }

        // What Place wrote: false for anything else
        protected static bool Placed(string where, out string address, out ushort port)
        {
            address = null;
            port = 0;
            if (string.IsNullOrEmpty(where)) return false;
            if (where == "r") return true;
            if (where.Length < 6 || !ushort.TryParse(where.Substring(1, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out port)) return false;
            if (where[0] == 'n')
            {
                address = where.Substring(5);
                return true;
            }
            if (where[0] != '4' || where.Length != 13
                || !uint.TryParse(where.Substring(5), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var ip)) return false;
            address = string.Format(CultureInfo.InvariantCulture, "{0}.{1}.{2}.{3}", ip >> 24, (ip >> 16) & 255, (ip >> 8) & 255, ip & 255);
            return true;
        }

        // A match that changed hands, before a frame: what waits on time. Its new host may not listen yet when a
        // player first reaches for it (each machine learns of the move in its own frame), so a connection that was
        // never made is tried again half a second on, for as long as the match waits (30 seconds, then it ends
        // with TimedOut); and a relay's room is the new host's once the relay says so.
        void Move()
        {
            var now = Time.realtimeSinceStartup;
            if (again > 0 && now >= again && doing == PurrNetworkAsk.Join && !up)
            {
                again = 0;
                try
                {
                    Connect(heard, joined);
                }
                catch (Exception e)
                {
                    Debug.LogException(e, this);
                    ended.Add(new End { serial = acted, match = true, reason = PurrDisconnect.Failed,
                                        message = $"The transport ({heard.GetType().Name}) threw as it reached for the match's new host at {joined}: {e.Message}" });
                }
            }
            if (doing != PurrNetworkAsk.Host || !(heard is PurrTransport relay)) return;
            if (claim == null)
            {
                if (claimAt > 0 && now >= claimAt) Claim(relay, runner);
                return;
            }
            if (!claim.IsCompleted) return;
            var asked = claim;
            claim = null;
            if (asked.IsFaulted || asked.IsCanceled)
            {
                var why = asked.Exception != null ? asked.Exception.GetBaseException() : null;
                if (why is RelayMigrationRejectedException refused && refused.code == "host_connected")
                {
                    claimAt = now + 1; // The relay hasn't noticed that the host went: asked again, while the match waits
                    return;
                }
                ended.Add(new End { serial = acted, match = true, reason = PurrDisconnect.Failed,
                                    message = $"The relay didn't hand over the match's room ({relay.roomName}): {(why != null ? why.Message : "the request was cancelled")}" });
                return;
            }
            try
            {
                Listen(heard, port); // The room is this machine's: PurrTransport takes it over as it starts
                if (net.listenerState == ConnectionState.Connected) up = true;
            }
            catch (Exception e)
            {
                Debug.LogException(e, this);
                ended.Add(new End { serial = acted, match = true, reason = PurrDisconnect.Failed,
                                    message = $"The transport ({heard.GetType().Name}) threw as it started: {e.Message}" });
            }
        }

        // The relay is asked for the room of a match this machine takes over, as the player it is in the match.
        // Never run against a relay: no test reaches one without the owner's word (notes/unity-transports.md).
        void Claim(PurrTransport relay, PurrRunner from)
        {
            claimAt = 0;
            claim = relay.ClaimHostMigrationAsync(new PlayerID((ulong)from.Status.player, false));
        }

        // ---- A transport's own ways: a transport that needs more than these overrides them ----

        // The port a match opens on: the game's, where its code names one (Session.Open(9000)); else the
        // transport's own, where it has one (UDP Transport's Server Port).
        protected virtual ushort Port(GenericTransport t, uint asked)
        {
            if (asked != OpenPort && asked > 0 && asked <= ushort.MaxValue) return (ushort)asked;
            if (t is UDPTransport udp) return udp.serverPort;
            return (ushort)(asked > 0 && asked <= ushort.MaxValue ? asked : OpenPort);
        }

        // Starts taking players, on `port` where the transport has ports.
        protected virtual void Listen(GenericTransport t, ushort port)
        {
            if (t is PurrTransport relay && string.IsNullOrEmpty(relay.roomName)) relay.roomName = Guid.NewGuid().ToString("N");
            t.transport.Listen(port);
        }

        // Reaches the host at `text`, which is what the game's code gave Session.Join: for UDP Transport an address
        // with or without a port ("192.168.1.5:5000", "host.example", "[::1]:5000"), the transport's own port where
        // none is said; for Purr Transport its room's name.
        protected virtual void Connect(GenericTransport t, string text)
        {
            if (t is PurrTransport relay)
            {
                relay.roomName = text;
                t.transport.Connect(null, 0);
                return;
            }
            Split(text, t is UDPTransport udp ? udp.serverPort : (ushort)OpenPort, out var host, out var to);
            t.transport.Connect(host, to);
        }

        // What others give Session.Join to join the match this machine opened, which Session.room says.
        protected virtual string Address(GenericTransport t, ushort port)
        {
            if (t is PurrTransport relay) return relay.roomName;
            return LocalAddress() + ":" + port.ToString(CultureInfo.InvariantCulture);
        }

        // "host", "host:port", "[v6]:port" and a bare IPv6 address, which has more colons than one
        protected static void Split(string text, ushort fallback, out string host, out ushort port)
        {
            host = (text ?? "").Trim();
            port = fallback;
            if (host.Length == 0) return;
            if (host[0] == '[')
            {
                var close = host.IndexOf(']');
                if (close < 0) return;
                var rest = host.Substring(close + 1);
                host = host.Substring(1, close - 1);
                if (rest.Length > 1 && rest[0] == ':' && ushort.TryParse(rest.Substring(1), NumberStyles.None, CultureInfo.InvariantCulture, out var six)) port = six;
                return;
            }
            var colon = host.IndexOf(':');
            if (colon < 0 || colon != host.LastIndexOf(':')) return;
            if (ushort.TryParse(host.Substring(colon + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var said)) port = said;
            host = host.Substring(0, colon);
        }

        // This machine's address on its local network, as others there reach it: the first IPv4 address of an
        // interface that is up and has a gateway, else of any that is up. The address it has on the internet is
        // nothing a machine knows of itself: a host behind a router gives that out by hand, with the port forwarded.
        protected static string LocalAddress()
        {
            try
            {
                string any = null;
                foreach (var nic in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up
                        || nic.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Loopback) continue;
                    var properties = nic.GetIPProperties();
                    foreach (var unicast in properties.UnicastAddresses)
                    {
                        var address = unicast.Address;
                        if (address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork || System.Net.IPAddress.IsLoopback(address)) continue;
                        if (properties.GatewayAddresses.Count > 0) return address.ToString();
                        any ??= address.ToString();
                    }
                }
                if (any != null) return any;
            }
            catch (Exception)
            {
                // A platform that doesn't say (a phone without the permission): the address is given out by hand
            }
            return "127.0.0.1";
        }

        // ---- What the transport says ----

        void OnData(Connection from, ByteData data, bool asServer)
        {
            if (doing == PurrNetworkAsk.Idle || asServer != (doing == PurrNetworkAsk.Host)) return;
            var length = data.length;
            if (length <= 0 || length > Longest)
            {
                Dropped++; // No session's: as a network drops one
                return;
            }
            var padded = (length + 3) & ~3;
            var need = incomingSize + 8 + padded;
            if (need > incoming.Length)
            {
                if (need > Most)
                {
                    Dropped++;
                    return;
                }
                Array.Resize(ref incoming, Math.Max(need, incoming.Length * 2));
            }
            var peer = asServer ? (uint)from.connectionId : 0u;
            var at = incomingSize;
            incoming[at] = (byte)peer;
            incoming[at + 1] = (byte)(peer >> 8);
            incoming[at + 2] = (byte)(peer >> 16);
            incoming[at + 3] = (byte)(peer >> 24);
            incoming[at + 4] = (byte)length;
            incoming[at + 5] = (byte)(length >> 8);
            incoming[at + 6] = 0;
            incoming[at + 7] = 0;
            Buffer.BlockCopy(data.data, data.offset, incoming, at + 8, length);
            for (var i = length; i < padded; i++) incoming[at + 8 + i] = 0;
            incomingSize = need;
            Received++;
            ReceivedBytes += length;
        }

        void OnConnected(Connection who, bool asServer)
        {
            if (!asServer && doing == PurrNetworkAsk.Join) up = true;
        }

        void OnState(ConnectionState state, bool asServer)
        {
            if (doing == PurrNetworkAsk.Idle || asServer != (doing == PurrNetworkAsk.Host)) return;
            if (state == ConnectionState.Connected) up = true;
            else if (state == ConnectionState.Disconnected) down = true;
        }

        void OnDisconnected(Connection who, DisconnectReason reason, bool asServer)
        {
            if (doing == PurrNetworkAsk.Idle || asServer != (doing == PurrNetworkAsk.Host)) return;
            if (asServer)
            {
                if (named && (uint)who.connectionId == successor) named = false; // Another is named after this frame
                ended.Add(new End { serial = acted, peer = (uint)who.connectionId });
                return;
            }
            down = false; // The reason is this one
            if ((reason == DisconnectReason.Timeout || reason == DisconnectReason.ConnectionFailed) && Waits()) return;
            ended.Add(Lost(reason));
        }

        // A match that changed hands reached for its new host and nothing was there yet: it reaches again half a
        // second on (Move), and that is no end of the match. False for any other connection.
        bool Waits()
        {
            if (!moved || doing != PurrNetworkAsk.Join || up) return false;
            if (again == 0) again = Time.realtimeSinceStartup + 0.5f;
            return true;
        }

        // The connection to the host ended, or was never made: the session's reason for it, in words that say what
        // to do where something can be done
        End Lost(DisconnectReason reason)
        {
            var end = new End { serial = acted, match = true };
            switch (reason)
            {
            case DisconnectReason.Timeout:
                end.reason = PurrDisconnect.TimedOut;
                end.message = up ? $"The host at {joined} stopped answering."
                                 : $"Nothing answered at {joined} in time: check the address and the port, and that the host has opened its match.";
                break;
            case DisconnectReason.ServerRequest:
                end.reason = up ? PurrDisconnect.ServerLeft : PurrDisconnect.Refused;
                end.message = up ? $"The host at {joined} closed the connection."
                                 : $"The host at {joined} turned the connection away: it has all the connections its transport allows, or what listens there is no host of this game's transport.";
                break;
            case DisconnectReason.ConnectionFailed:
                end.reason = PurrDisconnect.Failed;
                end.message = $"Nothing answers at {joined}: check the address and the port, that the host has opened its match (Session.Open), and that its firewall and router let the port in.";
                break;
            default:
                end.reason = PurrDisconnect.Failed;
                end.message = $"The transport closed the connection to {joined}.";
                break;
            }
            return end;
        }

        // The transport stopped and gave no reason: a listen that failed, or a transport stopped under the match
        End Stopped()
        {
            var end = new End { serial = acted, match = true, reason = PurrDisconnect.Failed };
            var name = heard != null ? heard.GetType().Name : "The transport";
            if (doing == PurrNetworkAsk.Host)
            {
                end.message = up ? $"{name} stopped listening under the match (was its component disabled?)."
                    : heard is PurrTransport ? $"{name} couldn't open a room for the match: the Console says what its relay answered."
                    : $"{name} couldn't listen on port {port.ToString(CultureInfo.InvariantCulture)}: another program on this machine has it, or the system refuses it. Close what has it, or open the match on another port (Session.Open(port), or the transport's Server Port).";
            }
            else
            {
                end.message = up ? $"{name} lost the connection to {joined}." : $"{name} couldn't reach {joined}: the Console says what it tried.";
            }
            return end;
        }
    }

    // A runner that is given no network finds one here as the game starts: a Match Transport in the open scenes, else
    // a PurrNet transport, which gets one beside it.
    static class PurrMatchTransports
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Hook()
        {
            PurrRunner.FindNetwork = Find;
        }

        // Every loaded and active one of a kind, in no order. Unity 6000.6 has the search with no sort mode and says
        // the one with it is obsolete; the editors before have that one alone
        static T[] Loaded<T>() where T : UnityEngine.Object
        {
#if UNITY_6000_6_OR_NEWER
            return UnityEngine.Object.FindObjectsByType<T>();
#else
            return UnityEngine.Object.FindObjectsByType<T>(FindObjectsSortMode.None);
#endif
        }

        static IPurrNetwork Find(PurrRunner runner)
        {
            // One the project placed, wherever it is
            // (A component of a scene that is loading is enabled before its OnEnable ran, and isActiveAndEnabled says
            // no until then: the runner starts before every other component)
            PurrMatchTransport first = null;
            var placed = 0;
            foreach (var one in Loaded<PurrMatchTransport>())
            {
                if (!one.enabled) continue;
                first ??= one;
                placed++;
            }
            if (first != null)
            {
                if (placed > 1)
                {
                    Debug.LogWarning($"Purr: the open scenes have {placed} Match Transports, and a game's matches go on one: " +
                                     $"'{first.name}' has them. Remove the others, or disable them.", first);
                }
                Keep(runner, first);
                return first;
            }
            // A transport beside the runner is the match's, whatever else the scene has
            if (runner.TryGetComponent(out GenericTransport beside) && beside.enabled) return Add(runner, beside);
            // PurrNet's own manager runs its transport itself, and the match goes on its connection
            var manager = NetworkManager.main != null ? NetworkManager.main : UnityEngine.Object.FindAnyObjectByType<NetworkManager>();
            if (manager != null) return new PurrManagerNetwork(manager);
            GenericTransport only = null;
            var count = 0;
            foreach (var t in Loaded<GenericTransport>())
            {
                if (!t.enabled) continue;
                only = t;
                count++;
            }
            if (count == 1) return Add(runner, only);
            if (count > 1)
            {
                Debug.LogWarning($"Purr: the open scenes have {count} PurrNet transports and nothing says which the game's matches go on, so they go on " +
                                 "Purr's own network. Add a Match Transport (PurrNet Simulation > Match Transport) and name one in its Transport field.", only);
            }
            return null;
        }

        static IPurrNetwork Add(PurrRunner runner, GenericTransport transport)
        {
            var made = transport.gameObject.AddComponent<PurrMatchTransport>();
            Keep(runner, made);
            return made;
        }

        // The match decides which scenes are loaded, and its network has to outlast the ones it unloads, as the
        // runner does: a transport on a GameObject of its own at a scene's root is kept as the runner is.
        static void Keep(PurrRunner runner, PurrMatchTransport carrier)
        {
            if (!Application.isPlaying) return;
            Stay(carrier.gameObject, runner);
            var transport = carrier.Transport;
            if (transport != null) Stay(transport.gameObject, runner);
        }

        static void Stay(GameObject one, PurrRunner runner)
        {
            if (one == runner.gameObject || one.transform.parent != null || one.scene.name == "DontDestroyOnLoad") return;
            UnityEngine.Object.DontDestroyOnLoad(one);
        }
    }
}
