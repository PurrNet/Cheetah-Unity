#if UNITY_WEBGL && !UNITY_EDITOR
using System;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using PurrNet.Transports;

namespace PurrNet.Cheetah.Unity
{
    internal sealed partial class PurrConsensusSocket
    {
        // Fetch has to reject redirects before the browser follows one with the
        // project header. Poll from the player loop, never block the browser.
        [DllImport("__Internal")] static extern int PurrConsensusGrant(string url, string project, string build,
            string room, string region);
        [DllImport("__Internal")] static extern unsafe int PurrConsensusPoll(int id, byte* bytes, out int size);
        [DllImport("__Internal")] static extern void PurrConsensusCancel(int id);

        readonly string room, openedWith;
        string build;
        readonly string[] regions;
        int regionAt; // The region asked for a new room
        readonly bool create;
        readonly uint capacity, rate, snapshotBytes;
        byte[] claim;
        // Said right after each hello: the world this player had before a lost connection (0x1a), or what the room it
        // creates opens with (0x11)
        readonly System.Collections.Generic.List<byte[]> first = new();
        bool opened;
        readonly byte[] scratch = new byte[Mtu];
        PurrWebClient client;
        Uri address;
        int request, frame = -1;
        double deadline, retryAt;
        bool offerBatch, welcome, changing;

        internal string Error => error;
        internal int Protocol { get; private set; }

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
            this.room = room;
            this.create = create;
            this.capacity = capacity;
            this.rate = rate;
            this.snapshotBytes = snapshotBytes;
            this.regions = regions;
            build = Hex(simulation);
            openedWith = opened == null || create ? build : Hex(opened);
            claim = create ? null : reservation.token;
            OffersReady = capacity != 0 && offerReady;
            OffersMargin = capacity != 0 && offerMargin;
            OffersWorlds = capacity != 0 && offerWorlds;
            OffersOmit = capacity != 0 && rate != 0 && offerOmit;
            OffersTrip = capacity != 0 && offerTrip;
            incoming = new Packets();
            var balancer = reservation.balancer;
            deadline = UnityEngine.Time.realtimeSinceStartupAsDouble + (balancer == null ? 5 : 30);
            if (balancer == null)
            {
                Connect(new UriBuilder("ws", "127.0.0.1", port).Uri, null, null);
                return;
            }
            Ask();
        }

        void Ask()
        {
            var balancer = reservation.balancer;
            if (balancer.Scheme == "https")
                request = PurrConsensusGrant(new Uri(balancer, create ? "/consensus/allocate" : "/consensus/join").AbsoluteUri,
                    reservation.project, build, room, create ? regions?[regionAt] ?? "" : "");
            if (request <= 0) Fail("Check the HTTPS balancer address and browser network permissions.");
        }

        // Only a relay's process-specific signaling endpoint on the issuing
        // balancer may receive a browser offer. It receives no ticket or proof.
        static bool ValidOffer(Uri balancer, string url)
        {
            if (string.IsNullOrEmpty(url)) return true;
            var prefix = balancer.GetLeftPart(UriPartial.Authority) + "/relay/";
            const string tail = "/webrtc/offer";
            if (url.Length != prefix.Length + 32 + tail.Length ||
                !url.StartsWith(prefix, StringComparison.Ordinal) || !url.EndsWith(tail, StringComparison.Ordinal))
                return false;
            for (int i = prefix.Length; i < prefix.Length + 32; ++i)
                if (!(url[i] >= '0' && url[i] <= '9' || url[i] >= 'a' && url[i] <= 'f')) return false;
            return true;
        }

        unsafe void Poll()
        {
            byte* bytes = stackalloc byte[4096];
            int status = PurrConsensusPoll(request, bytes, out int size);
            if (status == 0) return;
            request = 0;
            if (status != 200)
            {
                // The room this player just left is still closing. Ask again.
                if (create && status == 409 && JustLeft(reservation, room))
                    retryAt = UnityEngine.Time.realtimeSinceStartupAsDouble + DepartureRetryMs / 1000.0;
                // The room's players just changed the game's code.
                else if (!create && status == 425)
                {
                    changing = true;
                    retryAt = UnityEngine.Time.realtimeSinceStartupAsDouble + ChangingRetryMs / 1000.0;
                }
                // A relay from before 2026-12-24 knows it by the build it was opened with.
                else if (!create && status == 409 && build != openedWith)
                {
                    build = openedWith;
                    Ask();
                }
                // This region has no Consensus to give: ask the next.
                else if (create && status == 503 && regionAt + 1 < regions?.Length)
                {
                    regionAt++;
                    Ask();
                }
                else Fail(Declined((HttpStatusCode)status, create, room, reservation.balancer, reservation.project.Length == 0));
                return;
            }
            Grant grant = null;
            if (size > 0 && size <= 4096)
            {
                try { grant = UnityEngine.JsonUtility.FromJson<Grant>(new UTF8Encoding(false, true).GetString(bytes, size)); }
                catch (ArgumentException) { }
            }
            var balancer = reservation.balancer;
            if (grant != null && grant.protocol == 3 && grant.build == build && grant.roomName == room &&
                ValidTicket(grant.ticket) && grant.ticket != reservation.lastTicket && ValidOffer(balancer, grant.webRtcUrl))
            {
                var endpoint = Destination(balancer, grant.host, grant.webSocketsPort);
                if (endpoint != null)
                {
                    // A rejoin sent to another relay is another room of this name (the one left has closed, and
                    // rejoins stay on the relay a room is on): the seat saved for the old one is dropped, and this
                    // joins as new
                    if (claim != null && endpoint != reservation.relay)
                    {
                        claim = null;
                        reservation.token = null;
                    }
                    Connect(endpoint, grant.ticket, grant.webRtcUrl);
                    return;
                }
            }
            Fail("No valid protocol 3 grant. Check Master Server under Advanced, the region, room and simulation build.");
        }

        void Connect(Uri endpoint, string ticket, string offer)
        {
            address = endpoint;
            reservation.lastTicket = ticket;
            changing = false;
            offerBatch = ticket != null && capacity != 0;
            client = PurrWebClient.Create(Mtu, 128, default);
            client.onConnect += Open;
            client.onData += Receive;
            client.onDisconnect += Lost;
            client.onError += _ => Lost();
            // The browser falls back only before Open. Once a hello is sent,
            // a new attempt must get a fresh single-use ticket.
            client.Connect(endpoint, offer);
        }

        void Open()
        {
            if (closing || error != null) return;
            Protocol = client.isWebRtc ? 3 : 2;
            var ticket = reservation.lastTicket;
            var hello = Hello(room, build, create, capacity, rate, snapshotBytes, offerBatch,
                ticket == null ? "" : ",\"ticket\":\"" + ticket + "\"", claim);
            helloed = System.Diagnostics.Stopwatch.GetTimestamp();
            client.Send(new ArraySegment<byte>(hello), 2);
            opened = true;
            foreach (var one in first) client.Send(new ArraySegment<byte>(one), 2);
        }

        internal bool SendFirst(byte[] data, int size)
        {
            if (closing || error != null) return false;
            var one = new byte[size];
            Buffer.BlockCopy(data, 0, one, 0, size);
            first.Add(one);
            if (opened && client.isConnected) client.Send(new ArraySegment<byte>(one), 2);
            return true;
        }

        void Lost() => Fail(!admitted && claim != null
            ? "The saved seat was not accepted. Check that the original room is running and this player is disconnected."
            : "Lost the browser connection. Check the relay and rejoin.");

        void Fail(string reason)
        {
            if (!closing) error ??= "Consensus failed. " + reason;
        }

        void Connected() => deadline = double.PositiveInfinity;

        void Receive(ArraySegment<byte> message)
        {
            if (closing || error != null) return;
            int size = message.Count;
            if (client.receivedDeliveryMethod != 2 || size < 1 || size > Mtu)
            {
                Fail("Expected a reliable ordered packet of 1–1200 bytes.");
                return;
            }
            if (!admitted)
            {
                Buffer.BlockCopy(message.Array, message.Offset, scratch, 0, size);
                Admit(scratch, size, claim, address, offerBatch);
                return;
            }
            if (!welcome && reservation.project != null)
            {
                if (size < 56 || message[0] != 0x80 || message[1] != 3)
                {
                    Fail("Hosted consensus requires a protocol 3 relay.");
                    return;
                }
                Connected();
            }
            welcome = true;
            if (message[0] == 0x84) { Fail("Received a duplicate seat token."); return; }
            if (message[0] == 0x80 && size >= 20)
            {
                if (message[1] == 2) reservation.validForMs = 120000u;
                if (message[1] == 3 && SeatMs(message.Array, message.Offset) is var ms && ms != 0) reservation.validForMs = ms;
            }
            if (!incoming.Push(message.Array, message.Offset, size))
                Fail("The consensus input queue is full. Rejoin the room.");
        }

        internal bool Send(byte[] data, int offset, int size)
        {
            if (closing || error != null || !admitted || !client.isConnected) return false;
            if (data == null || size < 1 || size > Mtu || offset < 0 || offset > data.Length - size)
            {
                Fail("The consensus relay needs a binary packet of 1–1200 bytes.");
                return false;
            }
            client.Send(new ArraySegment<byte>(data, offset, size), 2);
            return client.isConnected;
        }

        internal bool TryRead(byte[] destination, int offset, out int size)
        {
            size = 0;
            if (closing || incoming == null) return false;
            // PurrWebClient owns its buffers until onData returns. Pump at
            // most one complete ring per frame, even on a large late join.
            if (incoming.First.Count == 0 && error == null && frame != UnityEngine.Time.frameCount)
            {
                frame = UnityEngine.Time.frameCount;
                if (UnityEngine.Time.realtimeSinceStartupAsDouble >= deadline) Fail(changing ? Changing : "Timed out waiting for PurrLay.");
                else if (request != 0) Poll();
                else if (retryAt != 0)
                {
                    if (UnityEngine.Time.realtimeSinceStartupAsDouble >= retryAt)
                    {
                        retryAt = 0;
                        Ask();
                    }
                }
                else client?.ProcessMessageQueue();
            }
            var packet = incoming.First;
            if (packet.Count == 0) return false;
            if (destination == null || offset < 0 || offset > destination.Length - packet.Count)
            {
                Fail("Allow 1200 bytes for a consensus packet.");
                return false;
            }
            Buffer.BlockCopy(packet.Array, packet.Offset, destination, offset, packet.Count);
            size = packet.Count;
            incoming.Remove();
            return true;
        }

        public void Dispose()
        {
            if (closing) return;
            closing = true;
            if (request > 0) PurrConsensusCancel(request);
            request = 0;
            client?.Disconnect();
            client = null;
        }
    }
}
#endif
