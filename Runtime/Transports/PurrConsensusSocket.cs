#if UNITY_EDITOR || UNITY_STANDALONE || UNITY_ANDROID || UNITY_IOS
#define PURR_NATIVE_CONSENSUS
#endif
using System;
using System.Globalization;
using System.Text;
using System.Threading.Tasks;
using System.Net;
#if PURR_NATIVE_CONSENSUS
using System.Net.Http;
using System.Net.WebSockets;
using System.Threading;
#endif

namespace PurrNet.Cheetah.Unity
{
    // Native I/O runs on the thread pool. Browser players pump PurrWebClient
    // when the runner checks for incoming records.
    internal sealed partial class PurrConsensusSocket : IDisposable
    {
        // Published with the first welcome through the incoming queue lock.
        // A rejoin always negotiates afresh, even when it reuses a seat proof.
        internal bool Batches { get; private set; }
        internal bool OffersReady { get; }
        internal bool OffersMargin { get; }
        internal bool OffersWorlds { get; }
        internal bool OffersOmit { get; }
        internal bool OffersTrip { get; }

        // Each native record has an address and length, then a padded payload.
        // Only combine complete consecutive inputs and reports from this flush.
        // A lone packet goes straight out in its original format.
        internal const int LongestInput = 255, BatchWindow = 8 * (8 + 5 + LongestInput);
        internal static int PackBatch(ReadOnlySpan<byte> records, Span<byte> packet, out int size)
        {
            int read = 0, count = 0;
            size = 2;
            if (packet.Length > 1200) packet = packet.Slice(0, 1200); // A message goes whole in one packet
            while (count < 8 && records.Length - read >= 8)
            {
                var next = records.Slice(read);
                uint length = BitConverter.ToUInt32(next.Slice(4));
                if (length < 6 || length > 5 + LongestInput) break;
                int stride = 8 + (((int)length + 3) & ~3);
                if (next.Length < stride || packet.Length - size < length - 1 || next[12] != 0 ||
                    !next.Slice(0, 4).SequenceEqual(records.Slice(0, 4))) break;
                if (next[8] != 0x10 && !(next[8] == 0x13 && length == 13)) break;
                // All supported match ticks fit in 24 bits. Zero marks a hash,
                // otherwise the tag is the input length. Never truncate a tick.
                packet[size] = next[8] == 0x13 ? (byte)0 : (byte)(length - 5);
                next.Slice(9, 3).CopyTo(packet.Slice(size + 1));
                next.Slice(13, (int)length - 5).CopyTo(packet.Slice(size + 4));
                size += (int)length - 1;
                read += stride;
                count++;
            }
            if (count < 2) { size = 0; return 0; }
            packet[0] = 0x17;
            packet[1] = (byte)count;
            return read;
        }

        // The manager can stop and start again before the first admission
        // reply arrives. Workers hand off this one credential in close order.
        // Neither the Unity thread nor the native packet stream reads it.
        internal sealed class Reservation
        {
            internal Uri balancer;
            internal string project;
#if PURR_NATIVE_CONSENSUS || UNITY_WEBGL
            internal Uri relay;
            internal string lastTicket;
            internal Task closed = Task.CompletedTask;
            internal byte[] token;
            internal int issued;
            internal uint validForMs;
            internal bool Expired => closed.IsCompleted &&
                (token == null || unchecked((uint)(Environment.TickCount - issued)) >= validForMs);
#else
            internal bool Expired => true;
#endif
        }

#if PURR_NATIVE_CONSENSUS || UNITY_WEBGL
        const int Mtu = 1200;

        // A room this player just left on purpose closes when the relay hears
        // the farewell, and the balancer frees its name about a second later.
        // Creating that room again meanwhile waits for the name. Any other
        // name in use is refused at once.
        const int DepartureMs = 5000, DepartureRetryMs = 250;
        static readonly System.Collections.Generic.Dictionary<string, int> departures = new();
        static string DepartureKey(Reservation from, string room) => from.balancer + " " + from.project + " " + room;

        internal static void Departed(Reservation from, string room)
        {
            if (from?.balancer == null) return;
            int now = Environment.TickCount;
            string key = DepartureKey(from, room);
            lock (departures) departures[key] = now;
#if UNITY_EDITOR
            UnityEditor.SessionState.SetString(DepartureState, now.ToString(CultureInfo.InvariantCulture) + " " + key);
#endif
        }

#if UNITY_EDITOR
        // Stop and then Play reloads the scripts in between, which empties the
        // table. The Editor keeps the last departure where a reload leaves it.
        const string DepartureState = "PurrNet.Cheetah.Consensus.Departure";

        static void RecallDeparture()
        {
            string saved = UnityEditor.SessionState.GetString(DepartureState, "");
            int space = saved.IndexOf(' ');
            if (space < 1 || !int.TryParse(saved.Substring(0, space), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out int at)) return;
            lock (departures) departures.TryAdd(saved.Substring(space + 1), at);
        }
#endif

        static bool JustLeft(Reservation from, string room)
        {
            string key = DepartureKey(from, room);
            lock (departures)
            {
                if (!departures.TryGetValue(key, out int at)) return false;
                if (unchecked((uint)(Environment.TickCount - at)) < DepartureMs) return true;
                departures.Remove(key);
                return false;
            }
        }

        // A little over two seconds of closed ticks. Losing a tick would invalidate the whole match.
        sealed class Packets
        {
            const int Capacity = 128;
            readonly byte[] bytes = new byte[Capacity * Mtu];
            readonly int[] sizes = new int[Capacity];
            int head, count;

            internal bool Push(byte[] source, int offset, int size)
            {
                if (count == Capacity) return false;
                var index = (head + count) % Capacity;
                Buffer.BlockCopy(source, offset, bytes, index * Mtu, size);
                sizes[index] = size;
                count++;
                return true;
            }

            internal int Count => count;

            internal ArraySegment<byte> First => count == 0 ? default : new ArraySegment<byte>(bytes, head * Mtu, sizes[head]);

            internal void Remove()
            {
                head = (head + 1) % Capacity;
                count--;
            }
        }

        readonly Packets incoming;
        readonly Reservation reservation;
        bool admitted, closing;
        long helloed; // When the relay was said hello
        string error;
#if PURR_NATIVE_CONSENSUS
        readonly object gate = new object();
        readonly Packets outgoing;
        readonly SemaphoreSlim ready, space;
        readonly CancellationTokenSource lifetime;
        bool finished, waitingForSpace;
        // Coming back to a room whose players changed the code, `build` is what its match runs and this the build it was
        // opened with, which a relay from before 2026-12-24 still knows it by
        readonly string openedWith;
        volatile bool changing; // Its players just changed the code: they take nobody in until there's a world of the new one
#if UNITY_EDITOR
        PurrConsensusRegistration editor;
#endif
        internal string Error { get { lock (gate) return error; } }
        internal PurrConsensusSocket(int port, string room, bool create, byte[] simulation,
            Reservation reservation, uint capacity = 0, uint snapshotBytes = 0, string[] regions = null,
            bool offerReady = false, bool offerMargin = false, uint rate = 0, bool offerWorlds = false,
            bool offerOmit = false, bool offerTrip = false, byte[] opened = null)
        {
            if (port < 1 || port > 65535 || simulation == null || simulation.Length != 32 || !ValidRoom(room))
            {
                error = "Consensus needs a valid port, a simulation build and a room of 1–64 letters, digits, '-' or '_'.";
                return;
            }
            this.reservation = reservation;
            OffersReady = capacity != 0 && offerReady;
            OffersMargin = capacity != 0 && offerMargin;
            OffersWorlds = capacity != 0 && offerWorlds;
            OffersOmit = capacity != 0 && rate != 0 && offerOmit;
            OffersTrip = capacity != 0 && offerTrip;
#if UNITY_EDITOR
            if (create && reservation.balancer != null)
            {
                editor = PurrConsensusRegistration.Capture(reservation.project, reservation.balancer.Scheme == "http");
                RecallDeparture();
            }
#endif
            var previous = reservation.closed;
            var build = Hex(simulation);
            openedWith = opened == null || create ? build : Hex(opened);
            incoming = new Packets();
            outgoing = new Packets();
            ready = new SemaphoreSlim(0);
            space = new SemaphoreSlim(0, 1);
            lifetime = new CancellationTokenSource(reservation.balancer?.Scheme == "https" ? 30000 : 5000);
            reservation.closed = Task.Run(() => Run(port, room, create, build, capacity, rate, snapshotBytes, previous, regions));
        }

#endif

        static string Hex(byte[] bytes) => BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();

        // How long a seat lasts from its admission: the match, and two minutes more
        static uint SeatMs(byte[] welcome, int at)
        {
            uint ticks = BitConverter.ToUInt32(welcome, at + 8), rate = BitConverter.ToUInt32(welcome, at + 12);
            return ticks == 0 || rate == 0 ? 0 : 120000u + (uint)Math.Min(ticks * 1000ul / rate + 1000ul, 1000000000ul);
        }

        byte[] Hello(string room, string build, bool create, uint capacity, uint rate, uint snapshotBytes,
            bool offerBatch, string ticket, byte[] claim)
        {
            return Encoding.UTF8.GetBytes("{\"protocol\":2,\"room\":\"" + room + "\",\"build\":\"" + build
                + "\",\"create\":" + (create ? "true" : "false")
                + (capacity == 0 ? "" : ",\"recovery\":3,\"capacity\":" + capacity.ToString(CultureInfo.InvariantCulture))
                + (capacity == 0 || rate == 0 ? "" : ",\"inline\":" + LongestInput.ToString(CultureInfo.InvariantCulture)
                    + ",\"rate\":" + rate.ToString(CultureInfo.InvariantCulture))
                + (capacity == 0 || snapshotBytes == 0 ? "" : ",\"snapshotBytes\":" + snapshotBytes.ToString(CultureInfo.InvariantCulture))
                + (OffersReady ? ",\"ready\":1" : "")
                + (OffersMargin ? ",\"margin\":1" : "")
                + (OffersWorlds ? ",\"worlds\":1" : "")
                + (OffersOmit ? ",\"omit\":1" : "")
#if UNITY_EDITOR
                + (capacity != 0 ? ",\"tools\":1" : "") // Carries edits between the editors of a room (0x1b, 0x90, 0x91)
#endif
                + (offerBatch ? ",\"batch\":1" : "")
                + ticket + (claim == null ? "" : ",\"resume\":\"" + Hex(claim) + "\"") + "}");
        }

        static bool ValidRoom(string room)
        {
            if (string.IsNullOrEmpty(room) || room.Length > 64) return false;
            foreach (var c in room)
                if (!(c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' || c == '-' || c == '_'))
                    return false;
            return true;
        }

#if PURR_NATIVE_CONSENSUS
        internal bool Send(byte[] data, int offset, int size)
        {
            lock (gate)
            {
                if (closing || error != null) return false;
                if (data == null || size < 1 || size > Mtu || offset < 0 || offset > data.Length - size)
                    error = "The consensus relay needs a binary packet of 1–1200 bytes.";
                else if (!outgoing.Push(data, offset, size))
                    error = "The consensus send queue filled. Check the relay and rejoin.";
                if (error != null) return false;
                ready.Release();
                return true;
            }
        }

#if UNITY_EDITOR
        // An editor's packet to another, which is sent again where it's lost: the match's own go first on a slow line
        internal void SendEdits(byte[] data, int size)
        {
            lock (gate)
                if (closing || error != null || outgoing.Count >= 24) return;
            Send(data, 0, size);
        }
#endif

        // The queue goes out after the hello
        internal bool SendFirst(byte[] data, int size) => Send(data, 0, size);

        internal bool TryRead(byte[] destination, int offset, out int size)
        {
            lock (gate)
            {
                size = 0;
                if (closing || incoming == null) return false;
                var packet = incoming.First;
                if (packet.Count == 0) return false;
                if (destination == null || offset < 0 || offset > destination.Length - packet.Count)
                {
                    error ??= "Allow 1200 bytes for a consensus packet.";
                    return false;
                }
                Buffer.BlockCopy(packet.Array, packet.Offset, destination, offset, packet.Count);
                size = packet.Count;
                incoming.Remove();
                SignalSpace();
                return true;
            }
        }

        // Called with gate held. Only a full queue wakes a waiting reader.
        void SignalSpace()
        {
            if (!waitingForSpace) return;
            waitingForSpace = false;
            space.Release();
        }

        // Queue the close behind the last hash reports. Bound shutdown even if the relay stopped reading.
        public void Dispose()
        {
            lock (gate)
            {
                if (closing || lifetime == null) return;
                closing = true;
                if (finished) return;
                lifetime.CancelAfter(2000);
                ready.Release();
                SignalSpace();
            }
        }

        void Fail(string reason)
        {
            lock (gate)
                if (!closing) error ??= "Consensus failed. " + reason;
        }

#endif

        [Serializable]
        sealed class Grant
        {
            public string webRtcUrl = null;
            public int protocol = 0, webSocketsPort = 0;
            public int udpPortV2 = 0;
            public string udpTlsSha256 = null;
            public string build = null, host = null, roomName = null, ticket = null;
        }

        static bool ValidTicket(string ticket)
        {
            if (ticket == null || ticket.Length != 64) return false;
            foreach (char c in ticket)
                if (!(c >= '0' && c <= '9' || c >= 'a' && c <= 'f')) return false;
            return true;
        }

        const string Changing = "The players in this room just changed the game's code, and couldn't take this player in yet. Join again in a few seconds.";
        const int ChangingRetryMs = 1000;

        static string Declined(HttpStatusCode code, bool create, string room, Uri balancer, bool unlinked) => (int)code switch
        {
            401 when unlinked => "This Master Server takes Consensus rooms of a linked project only. Link a free one in Tools/PurrNet/PurrServices.",
            404 when unlinked && !create => "No room named '" + room + "' is running among games with no project linked. Check Room Name, that the machine that " +
                "created it has no project linked either, and create the room first with StartHost(). A room closes when its last player leaves.",
            429 when unlinked => "The region is full, or this network has too many rooms open with no project linked. Close one, or link a free project in Tools/PurrNet/PurrServices.",
            401 => "Check the linked project in Tools/PurrNet/PurrServices or update PurrTransport.projectKey with its public key.",
            403 => "Check that the project has relay access and has not exceeded its usage limits.",
            404 => create ? "The Master Server " + balancer?.GetLeftPart(UriPartial.Authority) + " has no hosted Consensus. " +
                            "Set Master Server under Advanced back to https://purrtransport.purrservers.com/."
                : "No room named '" + room + "' is running in this project. Check Room Name and the linked project on both machines, " +
                  "and create the room first with StartHost(). A room closes when its last player leaves.",
            409 => create
                ? "A room named '" + room + "' is already running in this project. Join it with StartClient() or set another Room Name. " +
                  "A room closes when its last player leaves, or two minutes after the last connection is lost."
                : "The room '" + room + "' runs a different simulation build. Run the same build as its creator: rebuild both after a simulation or scene change.",
            425 => Changing,
            410 => "The room '" + room + "' has closed: its match ended or everyone left. Create a new room with StartHost().",
            428 => "This simulation build is not registered. Use a matching build or register it from a signed-in Unity Editor.",
            503 => create ? "No room could be opened: hosted Consensus is unavailable in the region asked for, or in every one with Region on Auto. " +
                            "Set another Region on PurrTransport, or try again later."
                : "The room's relay is unavailable right now. Try again in a moment.",
            429 => "The region is full or admission is rate limited. Wait a moment before trying again.",
            _ => "The Master Server " + balancer?.GetLeftPart(UriPartial.Authority) + " answered HTTP " + (int)code +
                 ". Check Master Server under Advanced, and that Consensus is offered in this region."
        };

        // The balancer is the only recipient of a public project key. Grant
        // hosts must be bare names or addresses, never URLs or authorities.
        static Uri Destination(Uri balancer, string host, int port)
        {
            if (port < 1 || port > 65535 || string.IsNullOrEmpty(host)) return null;
#if UNITY_EDITOR || PURR_CONSENSUS_PLAYER_TRIAL
            if (balancer.Scheme == "http" && balancer.Host == "127.0.0.1" && host == "127.0.0.1")
                return new UriBuilder("ws", host, port).Uri;
#endif
            if (balancer.Scheme != "https" || host.Length > 253 ||
                Uri.CheckHostName(host) is not (UriHostNameType.Dns or UriHostNameType.IPv4)) return null;
            var address = new UriBuilder("wss", host, port).Uri;
            return address.IsLoopback || !string.Equals(address.Host, host, StringComparison.OrdinalIgnoreCase) ? null : address;
        }

#if PURR_NATIVE_CONSENSUS
        // Request a fresh grant even when reclaiming an existing seat.
        async Task<(Uri address, string ticket, string build)> Route(string room, bool create, string build, string[] regions, uint capacity, CancellationToken token)
        {
            bool register = false;
            int at = 0; // The region asked
#if UNITY_EDITOR
            var registration = editor;
            editor = null;
            register = create;
#endif
            bool waited = false;
            try
            {
                while (true)
                {
                    var answer = await GrantRequest(room, create, build, regions, at, capacity, token, register);
                    if (answer.again == 0) return (answer.address, answer.ticket, build);
                    // Neither answer requested a ticket or charged for the attempt.
                    if (answer.again == 503)
                    {
                        at++;
                        continue;
                    }
                    if (answer.again == 425)
                    {
                        changing = true;
                        await Task.Delay(ChangingRetryMs, token);
                        continue;
                    }
                    if (answer.again == 409 && !create)
                    {
                        build = openedWith;
                        continue;
                    }
                    if (answer.again == 409)
                    {
                        // The room this player just left is still closing.
                        waited = true;
                        await Task.Delay(DepartureRetryMs, token);
                        continue;
                    }
#if UNITY_EDITOR
                    // A missing registration is added once, from the Editor.
                    string reason = await PurrConsensusRegistration.Register(registration, build, (int)capacity, token);
                    if (reason != null)
                    {
                        Fail(reason);
                        return default;
                    }
                    token.ThrowIfCancellationRequested();
#endif
                    register = false;
                }
            }
            catch (OperationCanceledException) when (waited)
            {
                // The connection's own time ran out before the name came free.
                Fail(Declined(HttpStatusCode.Conflict, true, room, reservation.balancer, reservation.project.Length == 0));
                throw;
            }
        }

        // `again` is 0 for a final answer, 428 for a build to register first,
        // 409 for a name that this player's own departure is freeing and 503
        // for a region with no Consensus to give, where another is left to ask.
        // Joining, 409 is for the build the room was opened with to be asked
        // with, and 425 for a room whose players just changed the code.
        async Task<(Uri address, string ticket, int again)> GrantRequest(string room, bool create, string build,
            string[] regions, int at, uint capacity, CancellationToken token, bool allowRegistration)
        {
            var balancer = reservation.balancer;
            if (balancer.Scheme != "https"
#if UNITY_EDITOR || PURR_CONSENSUS_PLAYER_TRIAL
                && !(balancer.Scheme == "http" && balancer.Host == "127.0.0.1" && balancer.AbsolutePath == "/consensus/")
#endif
            ) return default;
            using var client = new HttpClient(new HttpClientHandler
            {
                AllowAutoRedirect = false, UseProxy = false, UseCookies = false, MaxResponseHeadersLength = 8
            }) { MaxResponseContentBufferSize = 4096 };
            var url = new Uri(balancer, create ? "/consensus/allocate" : "/consensus/join");
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            if (reservation.project.Length != 0) request.Headers.Add("project_key", reservation.project);
            else request.Headers.Add("unlinked_players", Math.Min(capacity, 64u).ToString(System.Globalization.CultureInfo.InvariantCulture));
            request.Headers.Add("protocol", "3");
            request.Headers.Add("build", build);
            request.Headers.Add("name", room);
            if (create) request.Headers.Add("region", regions?[at]);
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseContentRead, token);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                if (allowRegistration && (int)response.StatusCode == 428) return (null, null, 428);
                if (create && (int)response.StatusCode == 409 && JustLeft(reservation, room)) return (null, null, 409);
                if (!create && (int)response.StatusCode == 409 && build != openedWith) return (null, null, 409);
                if (!create && (int)response.StatusCode == 425) return (null, null, 425);
                if (create && (int)response.StatusCode == 503 && at + 1 < regions?.Length) return (null, null, 503);
                Fail(Declined(response.StatusCode, create, room, reservation.balancer, reservation.project.Length == 0));
                return default;
            }
            var bytes = await response.Content.ReadAsByteArrayAsync();
            var grant = UnityEngine.JsonUtility.FromJson<Grant>(new UTF8Encoding(false, true).GetString(bytes));
            if (grant == null || grant.protocol != 3 || grant.build != build || grant.roomName != room ||
                !ValidTicket(grant.ticket) || grant.ticket == reservation.lastTicket) return default;
            var address = Destination(balancer, grant.host, grant.webSocketsPort);
            if (address == null) return default;
            // A rejoin sent to another relay is another room of this name (the one left has closed, and rejoins stay
            // on the relay a room is on): the seat saved for the old one is no use there, so this joins as new
            if (!create && reservation.token != null && address != reservation.relay) reservation.token = null;
#if PURR_PURRNET || PURR_TEST_UDP
            // Only a paired port and certificate pin in this authenticated
            // answer enable UDP. Older websites always use WebSockets.
            if (grant.udpPortV2 != 0 || !string.IsNullOrEmpty(grant.udpTlsSha256))
            {
                if (grant.udpPortV2 < 1 || grant.udpPortV2 > 65535 ||
                    !ValidTicket(grant.udpTlsSha256) || grant.udpTlsSha256 == new string('0', 64)) return default;
                udpPort = grant.udpPortV2;
                udpPin = grant.udpTlsSha256;
            }
#endif
            return (address, grant.ticket, 0);
        }

        int protocol;
        internal int Protocol => Volatile.Read(ref protocol);
#if PURR_PURRNET || PURR_TEST_UDP
        int udpPort;
        string udpPin;
#endif

        async Task<WebSocket> Connect(Uri address, CancellationToken token)
        {
#if PURR_PURRNET || PURR_TEST_UDP
            if (udpPort != 0)
            {
                // Try the advertised, pinned TLS link before sending the
                // single-use grant. Once sent, never replay it on another path.
                using var attempt = CancellationTokenSource.CreateLinkedTokenSource(token);
                attempt.CancelAfter(3000);
                try
                {
                    var udp = await PurrConsensusUdp.ConnectAsync(address.Host, udpPort, udpPin, attempt.Token);
                    Volatile.Write(ref protocol, 1);
                    return udp;
                }
                catch (Exception ex) when (!token.IsCancellationRequested &&
                    (ex is OperationCanceledException || ex is System.IO.IOException || ex is System.Net.Sockets.SocketException ||
                     ex is System.Security.Authentication.AuthenticationException || ex is TimeoutException ||
                     ex is PlatformNotSupportedException)) { }
            }
#endif
            token.ThrowIfCancellationRequested();
            var socket = new ClientWebSocket();
            try
            {
                socket.Options.Proxy = null;
                socket.Options.KeepAliveInterval = TimeSpan.Zero;
                await socket.ConnectAsync(address, token);
                Volatile.Write(ref protocol, 2);
                return socket;
            }
            catch { socket.Dispose(); throw; }
        }

        async Task Run(int port, string room, bool create, string build, uint capacity, uint rate, uint snapshotBytes, Task previous, string[] regions)
        {
            try
            {
                // Even a cancelled retry must not let a third attempt overtake
                // the previous socket's bounded shutdown or its final reply.
                await previous;
                lock (gate)
                    if (closing) return;
                lifetime.Token.ThrowIfCancellationRequested();
                string ticket = "";
                Uri address;
                if (reservation.balancer != null)
                {
                    string grant;
                    try { (address, grant, build) = await Route(room, create, build, regions, capacity, lifetime.Token); }
                    catch (OperationCanceledException) { throw; }
                    catch (HttpRequestException e)
                    {
                        // Nothing answered (no network, a name that doesn't resolve, a firewall): not a grant that doesn't fit
                        Fail($"Couldn't reach the Master Server {reservation.balancer.GetLeftPart(UriPartial.Authority)} ({e.InnerException?.Message ?? e.Message}). Check the network, or Master Server under Advanced.");
                        return;
                    }
                    catch (Exception) { address = null; grant = null; }
                    if (address == null)
                    {
                        Fail("No valid protocol 3 grant. Check Master Server under Advanced, the region, room and simulation build.");
                        return;
                    }
                    lock (gate)
                        if (closing) return;
                    lifetime.Token.ThrowIfCancellationRequested();
                    reservation.lastTicket = grant;
                    changing = false;
                    ticket = ",\"ticket\":\"" + grant + "\"";
                }
                else address = new UriBuilder("ws", "127.0.0.1", port).Uri;
                // After the route, which drops a seat saved for a room on another relay
                var claim = create ? null : reservation.token;
                bool offerBatch = reservation.project != null && address.Scheme == "wss" && capacity != 0;
                var hello = Hello(room, build, create, capacity, rate, snapshotBytes, offerBatch, ticket, claim);
                using var socket = await Connect(address, lifetime.Token);
                // Mono's SslStream may keep reading its underlying stream
                // after cancellation. Abort wakes it even on a silent link.
                using var interrupt = lifetime.Token.Register(socket.Abort);
                helloed = System.Diagnostics.Stopwatch.GetTimestamp();
                await socket.SendAsync(new ArraySegment<byte>(hello), WebSocketMessageType.Binary, true, lifetime.Token);
                await Task.WhenAll(Read(socket, claim, address, offerBatch), Write(socket));
            }
            catch (OperationCanceledException) { Fail(changing ? Changing : "Timed out connecting to PurrLay. Check the service and network connection."); }
            catch (Exception) { Fail("Could not connect to PurrLay. Check the relay address and network connection."); }
            finally
            {
                lock (gate)
                {
                    finished = true;
                    waitingForSpace = false;
                    space.Dispose();
                    ready.Dispose();
                    lifetime.Dispose();
                }
            }
        }

        async Task Write(WebSocket socket)
        {
            try
            {
                while (true)
                {
                    await ready.WaitAsync(lifetime.Token);
                    ArraySegment<byte> packet;
                    lock (gate) packet = outgoing.First;
                    if (packet.Count == 0) break; // Dispose signalled after every queued packet.
                    await socket.SendAsync(packet, WebSocketMessageType.Binary, true, lifetime.Token);
                    lock (gate) outgoing.Remove();
                }
                await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", lifetime.Token);
            }
            catch (Exception)
            {
                Fail("Could not send to PurrLay.");
                lifetime.Cancel();
            }
        }

#endif

        bool Admit(byte[] packet, int size, byte[] claim, Uri address, bool offerBatch)
        {
            bool batch = offerBatch && size == 34 && packet[33] == 1;
            if ((size != 33 && !batch) || packet[0] != 0x84)
            {
                Fail("Expected a private seat token. Use a PurrLay build with named rejoin support.");
                return false;
            }
            if (claim != null)
            {
                int difference = 0;
                for (int i = 0; i < claim.Length; ++i) difference |= claim[i] ^ packet[i + 1];
                if (difference != 0)
                {
                    Fail("The service returned a different seat token. Check the original room and build.");
                    return false;
                }
            }
            else
            {
                reservation.relay = address;
                reservation.token = new byte[32];
                Buffer.BlockCopy(packet, 1, reservation.token, 0, 32);
                reservation.issued = Environment.TickCount;
                // The socket might close between the token and the welcome.
                // Keep the proof for an hour, until the welcome says how long the match is.
                reservation.validForMs = 3720000u;
            }
            Batches = batch;
            admitted = true;
            if (OffersTrip)
            {
                // The relay answers the hello at once, whatever the player waits for after it, so this is the link's
                // round trip. The session hears it before the welcome (PURR_CONSENSUS_TRIP in purr/session.h).
                long ms = (System.Diagnostics.Stopwatch.GetTimestamp() - helloed) * 1000 / System.Diagnostics.Stopwatch.Frequency;
                var trip = new byte[5];
                trip[0] = 0x8e;
                BitConverter.TryWriteBytes(new Span<byte>(trip, 1, 4), (uint)Math.Min(Math.Max(ms, 0), 10000));
#if PURR_NATIVE_CONSENSUS
                lock (gate)
#endif
                    incoming.Push(trip, 0, trip.Length); // The queue's first
            }
            if (reservation.project == null) Connected();
            return true;
        }

#if PURR_NATIVE_CONSENSUS
        void Connected()
        {
            lock (gate)
                if (!closing) lifetime.CancelAfter(Timeout.Infinite);
        }

        async Task Read(WebSocket socket, byte[] claim, Uri address, bool offerBatch)
        {
            var packet = new byte[Mtu + 1];
            bool requireV3 = reservation.project != null;
            const string rejected = "The saved seat was not accepted. Check that the original room is running and this player is disconnected.";
            // The relay closed at the hello: the seat saved isn't one of its room's. A rejoin stays on the relay its
            // room is on, so the room left has closed and the name is a new room (or this player is in it elsewhere):
            // the seat is forgotten, and the next Join takes a new one
            const string refused = "The seat saved for this room wasn't accepted: the room you left has closed and its name " +
                                   "is a new room now, or this player is still in it elsewhere. Join again to take a new seat.";
            try
            {
                while (true)
                {
                    int size = 0;
                    WebSocketReceiveResult part;
                    do
                    {
                        part = await socket.ReceiveAsync(new ArraySegment<byte>(packet, size, packet.Length - size), lifetime.Token);
                        if (part.MessageType == WebSocketMessageType.Close)
                        {
                            if (!admitted && claim != null)
                            {
                                reservation.token = null;
                                Fail(refused);
                            }
                            else Fail("The relay closed the connection.");
                            return;
                        }
                        size += part.Count;
                        if (part.MessageType != WebSocketMessageType.Binary || size > Mtu)
                        {
                            Fail("Expected a binary packet of at most 1200 bytes.");
                            return;
                        }
                    } while (!part.EndOfMessage);
                    if (size == 0) { Fail("Received an empty packet."); return; }
                    if (!admitted)
                    {
                        if (!Admit(packet, size, claim, address, offerBatch)) return;
                        continue;
                    }
                    // What the others' editors say (0x90, 0x91) can come before the welcome
                    if (requireV3 && packet[0] != 0x90 && packet[0] != 0x91)
                    {
                        if (size < 56 || packet[0] != 0x80 || packet[1] != 3)
                        {
                            Fail("Hosted consensus requires a protocol 3 relay.");
                            return;
                        }
                        requireV3 = false;
                        Connected();
                    }
                    if (packet[0] == 0x84) { Fail("Received a duplicate seat token."); return; }
                    if (packet[0] == 0x80 && size >= 20)
                    {
                        // Legacy services stop after two minutes. Extended ones
                        // add the negotiated play time. Never renew on a retry.
                        if (packet[1] == 2) reservation.validForMs = 120000u;
                        if (packet[1] == 3 && SeatMs(packet, 0) is var ms && ms != 0) reservation.validForMs = ms;
                    }
                    // History can be several times larger than the queue. Pause
                    // WebSocket reads, leaving the Unity thread free to drain it.
                    while (true)
                    {
                        lock (gate)
                        {
                            if (closing || incoming.Push(packet, 0, size)) break;
                            waitingForSpace = true;
                        }
                        await space.WaitAsync(lifetime.Token);
                    }
                }
            }
            catch (OperationCanceledException) { Fail("Timed out waiting for PurrLay."); }
            catch (Exception) { Fail(!admitted && claim != null ? rejected : "Lost the relay connection."); }
            finally { lifetime.Cancel(); }
        }
#endif
#else
        internal PurrConsensusSocket(int port, string room, bool create, byte[] simulation,
            Reservation reservation, uint capacity = 0, uint snapshotBytes = 0, string[] regions = null,
            bool offerReady = false, bool offerMargin = false, uint rate = 0, bool offerWorlds = false,
            bool offerOmit = false, bool offerTrip = false, byte[] opened = null) { }
        internal int Protocol => 0;
        internal static void Departed(Reservation from, string room) { }
        internal string Error => "Use the Unity Editor, a desktop, Android, iOS or WebGL player for Consensus.";
        internal bool Send(byte[] data, int offset, int size) => false;
        internal bool TryRead(byte[] destination, int offset, out int size) { size = 0; return false; }
        public void Dispose() { }
#endif
    }
}
