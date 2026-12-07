using System;
using System.Collections.Generic;
using PurrNet.Modules;
using PurrNet.Packing;
using PurrNet.Transports;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PurrNet.Simulation.Unity
{
    /// <summary>
    /// One of a match's datagrams, as a PurrNet broadcast: what a session wrote, untouched, behind its length.
    /// The game's code never makes one; it is public because PurrNet's serializers are made for public types.
    /// </summary>
    public struct PurrMatchDatagram : IPacked
    {
        internal byte[] bytes;
        internal int at, size;

        public void Write(BitPacker packer)
        {
            packer.WriteBits((ulong)size, 11); // No session writes more than 1,200 bytes
            packer.WriteBytes(new ReadOnlySpan<byte>(bytes, at, size));
        }

        public void Read(BitPacker packer)
        {
            size = (int)packer.ReadBits(11);
            bytes = PurrManagerNetwork.Room(size, out at);
            packer.ReadBytes(new Span<byte>(bytes, at, size));
        }
    }

    /// <summary>
    /// What a server tells its players of its match: that there is one to join, or no more. And what a client asks
    /// its server as its own runner starts, which may be after the server said it (a scene loaded later): `ask`.
    /// </summary>
    public struct PurrMatchNews : IPackedAuto
    {
        public bool open;
        public bool ask;
    }

    /// <summary>
    /// The game's matches go on PurrNet's own connection: the one the project's <c>NetworkManager</c> has. The
    /// machine that is PurrNet's server runs the match, and takes players as its server starts; a machine that is a
    /// client joins it once PurrNet has let its player in. Until one or the other, no game runs on the machine: the
    /// runner waits (PurrRunner.Waiting). A match's datagrams are one broadcast type, sent unreliably where the
    /// transport has that, to and from the players PurrNet authenticated.
    /// <para>
    /// The match's scenes are PurrNet's scenes: one the server loads with PurrNet's scene module enters the match
    /// where it has simulated objects, one the match loads is loaded with that module, and a client is shown each
    /// through the instance PurrNet loads for it.
    /// </para>
    /// <para>
    /// Nothing is added to a scene for it: a runner that starts in a project with a <c>NetworkManager</c> has one of
    /// these. notes/unity/on-purrnet.md.
    /// </para>
    /// </summary>
    public unsafe partial class PurrManagerNetwork : IPurrNetwork, IPurrNetworkStart, IPurrNetworkScenes, IPurrNetworkPlayers
    {
        // What others join the match by, where the game asks (Session.room): PurrNet's connection, which has no
        // address of the match's own
        public const string Place = "purrnet";

        // Datagrams sent and received since it was made, with their bytes, and those dropped here (from a player
        // the match doesn't have, or longer than a session takes): for a test, a graph or a bug report
        public long Sent { get; private set; }
        public long Received { get; private set; }
        public long SentBytes { get; private set; }
        public long ReceivedBytes { get; private set; }
        public long Dropped { get; private set; }

        // What the match asked of the network last, and whether PurrNet's connection carries it now
        public PurrNetworkAsk Doing => doing;
        public bool Up => up;
        public NetworkManager Manager => manager;

        const int Longest = 1200;  // PURR_NET_MTU: no session takes a longer datagram
        const int Around = 8;      // What a broadcast puts around one: its type (4 bytes) and the length above
        const float Patience = 1;  // Seconds a request of the session is given before it's made again

        struct End
        {
            public uint serial, peer;
            public bool match;
            public PurrDisconnect reason;
            public string message;
        }

        readonly NetworkManager manager;
        PurrRunner runner;
        PurrNetworkAsk doing;      // What the match asked for, as last acted on...
        uint acted;                // ...and the number it gave that asking
        bool up, said;             // PurrNet's connection carries it, and the match was told
        bool serving, joining;     // PurrNet's server runs here; this machine is a client PurrNet let in
        bool heard;                // A client: its server said there is a match to join
        bool told;                 // A server: its players were told there is one
        bool threw;
        PurrNetworkAsk wanted;     // What was asked of the session, until it is what the match asks
        float wantedAt;
        Channel channel = Channel.Unreliable;
        readonly HashSet<uint> players = new HashSet<uint>(); // A server: the players PurrNet has, but its own
        readonly List<End> ended = new List<End>(4);
        byte[] incoming = new byte[16 * 1024]; // What arrived since the last frame, as purr/embed.h's records
        int incomingSize;
        byte[] outgoing = new byte[16 * 1024]; // The match's batch, where PurrNet can read it
        ScenesModule scenes;       // PurrNet's scenes on this machine, of this start: the server's, or a client's
        bool scenesSaid;           // The runner was told what PurrNet has loaded
        readonly HashSet<Scene> scenesHad = new HashSet<Scene>(new SameScene()); // The scenes the runner was told of
        readonly HashSet<string> scenesRefused = new HashSet<string>(); // Said once each

        // A scene by Unity's own `==` and hash, with nothing boxed. Not by its handle, which newer editors make a
        // SceneHandle whose reading as a whole number is an error (CS0619), where older ones have a whole number
        sealed class SameScene : IEqualityComparer<Scene>
        {
            public bool Equals(Scene a, Scene b) => a == b;
            public int GetHashCode(Scene scene) => scene.GetHashCode();
        }

        // Where a datagram is read to as PurrNet unpacks it, before the one it came from is known
        static byte[] reading = new byte[4 * 1024];

        internal static byte[] Room(int size, out int at)
        {
            at = 0;
            if (size > reading.Length) reading = new byte[size];
            return reading;
        }

        // PurrNet numbers a broadcast's type before the first is sent or heard
        static PurrManagerNetwork()
        {
            PurrNet.Utils.Hasher.PrepareType<PurrMatchDatagram>();
            PurrNet.Utils.Hasher.PrepareType<PurrMatchNews>();
            PurrNet.Utils.Hasher.PrepareType<PurrMatchIdentities>();
            PurrNet.Utils.Hasher.PrepareType<PurrMatchObserve>();
        }

        public PurrManagerNetwork(NetworkManager manager)
        {
            this.manager = manager;
            Listen();
        }

        bool listening;

        // Hears the manager: from when it is made, and again when a runner that stopped it asks how the next game
        // starts (a game ends with the network it started on, and its runner waits for the next)
        void Listen()
        {
            if (listening || manager == null) return;
            listening = true;
            manager.Subscribe<PurrMatchDatagram>(FromPlayer, true);
            manager.Subscribe<PurrMatchDatagram>(FromServer, false);
            manager.Subscribe<PurrMatchNews>(News, false);
            manager.Subscribe<PurrMatchNews>(Asked, true);
            manager.Subscribe<PurrMatchIdentities>(IdentitiesSaid, false);
            manager.Subscribe<PurrMatchObserve>(Observing, true);
            manager.onPlayerJoined += Joined;
            manager.onPlayerLeft += Left;
            manager.onServerConnectionState += ServerState;
            manager.onClientConnectionState += ClientState;
            SceneManager.sceneUnloaded += SceneWent;
        }

        // A project that starts in a scene with no simulated object (a menu) has no runner as Play starts: where a
        // NetworkManager is, the runner makes one as the first scene with simulated objects is loaded
        // (PurrRunner.RunnerForLaterScenes), and that one waits for the manager
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Hook()
        {
            PurrRunner.NetworkStarts = () => NetworkManager.main != null || UnityEngine.Object.FindAnyObjectByType<NetworkManager>() != null;
            SceneObjectsModule.onPreSceneLoad -= BeforeSceneIdentities;
            SceneObjectsModule.onPreSceneLoad += BeforeSceneIdentities;
        }

        // The largest datagram PurrNet's transport carries in one unreliable message, less what a broadcast puts
        // around it: 0 for 1,200 or more
        public int Datagram
        {
            get
            {
                if (manager == null) return 0;
                var t = manager.transport;
                if (t == null) return 0;
                int says;
                // As PurrMatchTransport knows them: LiteNetLib starts every connection at 1,024 bytes with one of
                // its own in front, and the relay keeps 16 more
                if (t is UDPTransport) says = 1023;
                else if (t is PurrTransport) says = 1007;
                else
                {
                    try
                    {
                        says = t.transport.GetMTU(default, Pick(t.transport), true);
                    }
                    catch (Exception)
                    {
                        says = 0;
                    }
                }
                if (says <= 0) return 0;
                says -= Around;
                return says >= Longest ? 0 : says;
            }
        }

        static Channel Pick(ITransport t)
        {
            if (t.SupportsChannel(Channel.Unreliable)) return Channel.Unreliable;
            if (t.SupportsChannel(Channel.ReliableUnordered)) return Channel.ReliableUnordered;
            return Channel.ReliableOrdered;
        }

        // How the game starts, which a runner asks while it waits: hosting its own match as PurrNet's server
        // starts, in the server's match once a client is let in and the server said it has one, and not before
        public string Start
        {
            get
            {
                if (manager == null) return ""; // The manager went: the game plays alone
                Listen();
                Look();
                // (A server that is a client too starts once PurrNet gave its client its id: its own player joins
                // the match under it)
                return serving ? (OwnReady ? "--host" : null) : joining && heard ? "--join " + Place : null;
            }
        }

        // A server with a client of its own has that client's id, or has no client
        bool OwnReady => manager.clientState == ConnectionState.Disconnected || manager.isLocalPlayerReady;

        // ---- Each frame ----

        public void BeforeFrame(PurrRunner from)
        {
            runner = from;
            if (manager == null) return;
            Listen();
            Look();
            // What PurrNet calls this machine's own player, which a match it hosts tells every machine: a client's is
            // told by its server, by the id its datagrams come under
            from.NetworkSelf(serving && manager.isClient && manager.isLocalPlayerReady ? (uint)manager.localPlayer.id.value : 0u);
            if (scenes != null && !scenesSaid) SayScenes(from);
            if (up && !said) Say(from);
            if (waiting.Count > 0 || finishing.Count > 0) IdentitiesFrame();
            if (serving && held.Count > 0) Owners();
            if (incomingSize > 0)
            {
                if (doing != PurrNetworkAsk.Idle) from.NetworkIn(acted, incoming, incomingSize);
                incomingSize = 0;
            }
        }

        public void AfterFrame(PurrRunner from)
        {
            runner = from;
            for (var i = 0; i < ended.Count; i++)
            {
                var end = ended[i];
                if (end.match) from.NetworkFailed(end.serial, end.reason, end.message);
                else from.NetworkPeer(end.serial, end.peer, false);
            }
            ended.Clear();
            Flush(from);
            from.NetworkState(out var state);
            if (state.serial != acted) Follow(ref state);
            Ask(from, ref state);
        }

        public void Stop(PurrRunner from)
        {
            Flush(from);
            ForgetIdentities();
            if (listening) SceneManager.sceneUnloaded -= SceneWent;
            if (manager != null && listening)
            {
                listening = false;
                if (told) Tell(false);
                manager.Unsubscribe<PurrMatchDatagram>(FromPlayer, true);
                manager.Unsubscribe<PurrMatchDatagram>(FromServer, false);
                manager.Unsubscribe<PurrMatchNews>(News, false);
                manager.Unsubscribe<PurrMatchNews>(Asked, true);
                manager.Unsubscribe<PurrMatchIdentities>(IdentitiesSaid, false);
                manager.Unsubscribe<PurrMatchObserve>(Observing, true);
                manager.onPlayerJoined -= Joined;
                manager.onPlayerLeft -= Left;
                manager.onServerConnectionState -= ServerState;
                manager.onClientConnectionState -= ClientState;
            }
            listening = false;
            Scenes(null);
            doing = PurrNetworkAsk.Idle;
            up = said = told = heard = false;
            ended.Clear();
            players.Clear();
            acted = 0;
            runner = null;
        }

        // What PurrNet is on this machine now, and what follows of it for a match that is on its connection
        void Look()
        {
            var serves = manager.isServer && manager.serverState == ConnectionState.Connected;
            var joins = !manager.isServer && manager.isClient && manager.clientState == ConnectionState.Connected && !manager.localPlayer.isServer;
            if (serves != serving)
            {
                serving = serves;
                if (serves) Started(true);
                else
                {
                    Scenes(null);
                    players.Clear();
                    told = false;
                    if (doing == PurrNetworkAsk.Host)
                    {
                        ended.Add(new End { serial = acted, match = true, reason = PurrDisconnect.Failed,
                                            message = "PurrNet's server stopped, and the match was on its connection." });
                    }
                }
            }
            if (joins != joining)
            {
                joining = joins;
                if (joins) Started(false);
                else
                {
                    Scenes(null);
                    heard = false;
                    if (doing == PurrNetworkAsk.Join)
                    {
                        ended.Add(new End { serial = acted, match = true, reason = PurrDisconnect.ServerLeft,
                                            message = "PurrNet's connection to the server ended, and the match was on it." });
                    }
                }
            }
            var now = doing == PurrNetworkAsk.Host ? serving : doing == PurrNetworkAsk.Join && joining;
            if (now && !up) up = true;
            else if (!now && up) up = said = false;
            // A server's players hear of its match as it takes them, and that it takes none as that ends
            var open = serving && doing == PurrNetworkAsk.Host && up;
            if (open != told && serving) Tell(open);
        }

        // PurrNet's modules are made anew at each start: the datagrams are dispatched as they arrive and sent in the
        // frame they are written in, where another broadcast waits for PurrNet's tick
        void Started(bool asServer)
        {
            if (manager.TryGetModule<BroadcastModule>(asServer, out var broadcasts)) broadcasts.RegisterImmediateType<PurrMatchDatagram>();
            var t = manager.rawTransport;
            if (t != null) channel = Pick(t);
            threw = false;
            Scenes(manager.TryGetModule<ScenesModule>(asServer, out var module) ? module : null);
            if (!asServer)
            {
                // The server may have said it has a match before this was listening
                try
                {
                    manager.SendToServer(new PurrMatchNews { ask = true });
                }
                catch (Exception e)
                {
                    Debug.LogException(e, manager);
                }
                return;
            }
            players.Clear();
            var all = manager.players;
            for (var i = 0; i < all.Count; i++) Joined(all[i], false, true);
        }

        void Tell(bool open)
        {
            told = open;
            try
            {
                manager.SendToAll(new PurrMatchNews { open = open });
            }
            catch (Exception e)
            {
                Debug.LogException(e, manager);
            }
        }

        void Say(PurrRunner from)
        {
            said = true;
            if (doing == PurrNetworkAsk.Host) from.NetworkAddress(acted, Place);
            else from.NetworkPeer(acted, 0, true);
        }

        // What the match wrote goes out now
        void Flush(PurrRunner from)
        {
            var records = from.NetworkOut(out var size);
            if (manager == null || records == null || size == 0 || !up) return;
            try
            {
                Send(records, (int)size);
            }
            catch (Exception e)
            {
                if (threw) return;
                threw = true;
                Debug.LogException(e, manager);
                Debug.LogError("Purr: PurrNet threw as the match's datagrams were sent, and those of that frame are lost as a network loses them.", manager);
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
                var data = new PurrMatchDatagram { bytes = outgoing, at = at + 8, size = (int)length };
                if (length > Longest) Dropped++;
                else if (!hosting || players.Contains(peer)) // (Nothing goes to a player that left in this frame)
                {
                    if (hosting) manager.Send(new PlayerID(peer, false), data, channel);
                    else manager.SendToServer(data, channel);
                    Sent++;
                    SentBytes += length;
                }
                at += 8 + (((int)length + 3) & ~3);
            }
        }

        // ---- PurrNet's scenes, which the match's are ----

        // PurrNet's scenes of this start, or none: its modules are made anew each time
        void Scenes(ScenesModule now)
        {
            if (scenes != null) scenes.onSceneLoaded -= SceneLoaded;
            scenes = now;
            scenesSaid = false;
            scenesHad.Clear();
            if (scenes != null) scenes.onSceneLoaded += SceneLoaded;
        }

        // What PurrNet had loaded before the game began: the scene its manager is in, and any its server loaded
        void SayScenes(PurrRunner from)
        {
            if (!from.Running) return;
            scenesSaid = true;
            foreach (var pair in scenes.sceneStates) Came(from, pair.Value.scene);
        }

        void SceneLoaded(SceneID id, bool asServer)
        {
            if (runner == null || scenes == null || !scenesSaid || !scenes.TryGetSceneState(id, out var state)) return;
            Came(runner, state.scene);
        }

        void Came(PurrRunner from, Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded) return;
            scenesHad.Add(scene);
            from.SceneCame(scene);
        }

        public bool Load(PurrRunner from, string path, out bool began)
        {
            began = false;
            if (manager == null || scenes == null) return false; // No connection: the scene is this machine's to load
            if (!serving) return true; // A client's server loads it with PurrNet, which has this machine load it
            var index = SceneUtility.GetBuildIndexByScenePath(path);
            if (index < 0)
            {
                if (scenesRefused.Add(path))
                {
                    Debug.LogError($"Purr: the match loaded {path}, which isn't in Build Settings, and PurrNet loads a scene by its place there: add it to Build Settings (File > Build Profiles > Scene List).", manager);
                }
                return true;
            }
            began = scenes.LoadSceneAsync(index, new PurrSceneSettings { mode = LoadSceneMode.Additive, physicsMode = LocalPhysicsMode.None, isPublic = true }) != null;
            return true;
        }

        public bool Unload(PurrRunner from, Scene scene, out bool began)
        {
            began = false;
            if (manager == null || scenes == null) return false;
            if (scene == manager.gameObject.scene || scene == manager.originalScene) return true; // PurrNet keeps its manager's
            if (!scenes.TryGetSceneID(scene, out _)) return false; // One PurrNet doesn't have is the runner's own
            if (!serving) return true; // The server unloads it with PurrNet, which has this machine unload it
            var loaded = 0;
            for (var i = 0; i < SceneManager.sceneCount; i++) loaded += SceneManager.GetSceneAt(i).isLoaded ? 1 : 0;
            if (loaded <= 1) return true; // Unity unloads no scene that is the only one
            scenesHad.Remove(scene);
            began = scenes.UnloadSceneAsync(scene) != null;
            return true;
        }

        public bool Unloaded(PurrRunner from, Scene scene)
        {
            if (manager == null || scenes == null || !serving) return false;
            if (scenes.TryGetSceneID(scene, out _)) return false; // PurrNet has it still: unloaded by hand
            return scenesHad.Remove(scene);
        }

        // ---- What the match asks, and what is asked of it ----

        void Follow(ref PurrEmbedNetwork state)
        {
            acted = state.serial;
            doing = (PurrNetworkAsk)state.ask;
            up = said = false;
            incomingSize = 0;
            if (doing == PurrNetworkAsk.Host && !serving)
            {
                doing = PurrNetworkAsk.Idle;
                ended.Add(new End { serial = acted, match = true, reason = PurrDisconnect.Failed,
                                    message = "The match is on PurrNet's connection, and this machine isn't PurrNet's server: start the NetworkManager as one (StartHost or StartServer) and the match takes players with it." });
            }
            else if (doing == PurrNetworkAsk.Join && !joining)
            {
                doing = PurrNetworkAsk.Idle;
                ended.Add(new End { serial = acted, match = true, reason = PurrDisconnect.Failed,
                                    message = manager.isServer
                                        ? "The match is on PurrNet's connection, and this machine is PurrNet's server: its own match is the one others join."
                                        : "The match is on PurrNet's connection, and PurrNet has no connection to a server yet: start the NetworkManager as a client (StartClient) and the match is joined with it." });
            }
            if (doing != PurrNetworkAsk.Idle) up = true;
        }

        // A server's match takes players while the server runs; a client is in its server's match once the server
        // says it has one
        void Ask(PurrRunner from, ref PurrEmbedNetwork state)
        {
            var want = serving ? PurrNetworkAsk.Host : joining && heard ? PurrNetworkAsk.Join : PurrNetworkAsk.Idle;
            if (want == PurrNetworkAsk.Idle || (PurrNetworkAsk)state.ask == want)
            {
                wanted = PurrNetworkAsk.Idle;
                return;
            }
            var now = Time.realtimeSinceStartup;
            if (wanted == want && now - wantedAt < Patience) return;
            wanted = want;
            wantedAt = now;
            // A server whose match ended (its server stopped, and started again) runs Main's match anew, and that
            // takes players at the next asking
            if (want == PurrNetworkAsk.Host && from.State == PurrSessionState.Offline)
            {
                from.Request(PurrRequest.Start);
                wantedAt = now - Patience + 0.1f;
            }
            else if (want == PurrNetworkAsk.Host) from.Request(PurrRequest.Open);
            else from.Request(PurrRequest.Join, Place);
        }

        // ---- What PurrNet says ----

        void Joined(PlayerID player, bool again, bool asServer)
        {
            if (!asServer || player.isBot) return;
            if (manager.isClient && manager.localPlayer == player)
            {
                ObserveAll(player); // The server's own player is the match's host, and sees what its server has
                return;
            }
            var peer = (uint)player.id.value;
            players.Add(peer);
            if (told)
            {
                try
                {
                    manager.Send(player, new PurrMatchNews { open = true });
                }
                catch (Exception e)
                {
                    Debug.LogException(e, manager);
                }
                SayIdentities(player);
            }
            if (doing == PurrNetworkAsk.Host && runner != null) runner.NetworkPeer(acted, peer, true);
        }

        void Left(PlayerID player, bool asServer)
        {
            if (!asServer) return;
            var peer = (uint)player.id.value;
            if (!players.Remove(peer)) return;
            Unobserve(player);
            // Said after the frame that reads what arrived before it went, as a transport's connection is
            if (doing == PurrNetworkAsk.Host) ended.Add(new End { serial = acted, peer = peer });
        }

        // A player asks whether there is a match to join
        void Asked(PlayerID player, PurrMatchNews news, bool asServer)
        {
            if (!asServer || !news.ask || !told || !players.Contains((uint)player.id.value)) return;
            try
            {
                manager.Send(player, new PurrMatchNews { open = true });
            }
            catch (Exception e)
            {
                Debug.LogException(e, manager);
            }
            SayIdentities(player);
        }

        void News(PlayerID from, PurrMatchNews news, bool asServer)
        {
            if (asServer || news.ask) return;
            heard = news.open;
            if (!news.open && doing == PurrNetworkAsk.Join)
            {
                ended.Add(new End { serial = acted, match = true, reason = PurrDisconnect.Ended,
                                    message = "The server's match ended." });
            }
        }

        void FromPlayer(PlayerID player, PurrMatchDatagram data, bool asServer)
        {
            if (!asServer) return;
            var peer = (uint)player.id.value;
            if (doing != PurrNetworkAsk.Host || !players.Contains(peer))
            {
                Dropped++;
                return;
            }
            Take(peer, ref data);
        }

        void FromServer(PlayerID player, PurrMatchDatagram data, bool asServer)
        {
            if (asServer) return;
            if (doing != PurrNetworkAsk.Join)
            {
                Dropped++;
                return;
            }
            Take(0, ref data);
        }

        // A record of the frame's batch: [u32 peer][u32 size][the datagram, padded to 4 bytes]
        void Take(uint peer, ref PurrMatchDatagram data)
        {
            if (data.bytes == null || data.size <= 0 || data.size > Longest)
            {
                Dropped++;
                return;
            }
            var padded = (data.size + 3) & ~3;
            if (incomingSize + 8 + padded > incoming.Length)
            {
                var bigger = new byte[Math.Max(incoming.Length * 2, incomingSize + 8 + padded)];
                Buffer.BlockCopy(incoming, 0, bigger, 0, incomingSize);
                incoming = bigger;
            }
            fixed (byte* to = &incoming[incomingSize])
            {
                *(uint*)to = peer;
                *(uint*)(to + 4) = (uint)data.size;
            }
            Buffer.BlockCopy(data.bytes, data.at, incoming, incomingSize + 8, data.size);
            for (var i = data.size; i < padded; i++) incoming[incomingSize + 8 + i] = 0;
            incomingSize += 8 + padded;
            Received++;
            ReceivedBytes += data.size;
        }
    }
}
