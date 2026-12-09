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
    /// What a server tells its match's players of the PurrNet identities on an entity's GameObject: the ids PurrNet's
    /// own numbering reserved for them there, the first of `count` in a row, in which of PurrNet's scenes; or that
    /// they are gone. An identity's id stays what PurrNet made it, and which entity it is on is said here, once.
    /// `owner`, where `owned`: the PurrNet player its entity's owner is as this was sent, so a client's spawn
    /// callbacks see it; a change after that is PurrNet's own to tell.
    /// </summary>
    public struct PurrMatchIdentities : IPackedAuto
    {
        public ulong birth;
        public ulong lineage;
        public SceneID scene;
        public NetworkID first;
        public ushort count;
        public bool gone;
        public bool owned;
        public PlayerID owner;
    }

    /// <summary>
    /// What a client tells its server once it has an entity's identities under the ids the server said: from here it
    /// observes them, and is sent what PurrNet sends an observer.
    /// </summary>
    public struct PurrMatchObserve : IPackedAuto
    {
        public ulong birth;
        public ulong lineage;
        public NetworkID first;
    }

    // PurrNet's NetworkIdentity components on a simulated object: a voice chat's, a NetworkBehaviour with RPCs of
    // the game's own. PurrNet spawns none of them itself (skipSceneAutoSpawning); they are spawned by hand as the
    // object starts showing its entity and despawned as it stops, as PurrDiction's PredictedIdentitySpawner does
    // for a predicted object's. notes/unity/purrnet-identities.md.
    public unsafe partial class PurrManagerNetwork : IPurrNetworkViews
    {
        // An entity's GameObject and the identities it holds, in the order both machines find them in
        sealed class Held
        {
            public PurrEntityId key;
            public PurrEntity view;
            public NetworkIdentity[] identities;
            public HierarchyV2 hierarchy; // PurrNet's objects of the scene they are numbered in, of the role below
            public SceneID scene;
            public NetworkID first;
            public bool server;           // Spawned as PurrNet's server, or as its client
            public bool spawned, waits, let;
            public int since;             // A client's: the frame they were spawned in, and finished after
            public bool finished;
            public bool owned;            // The server's: its entity's owner is a player PurrNet has, and which
            public PlayerID owner;
        }

        // Identities spawned now, on this machine: for a test or a bug report
        public int Identities { get; private set; }

        readonly Dictionary<PurrEntityId, Held> held = new Dictionary<PurrEntityId, Held>();
        // A client's: what its server said of each entity's identities, heard before or after the entity is shown
        readonly Dictionary<PurrEntityId, PurrMatchIdentities> mapped = new Dictionary<PurrEntityId, PurrMatchIdentities>();
        readonly List<Held> waiting = new List<Held>();   // To be spawned as their GameObject is awake
        readonly List<Held> finishing = new List<Held>(); // A client's, spawned and not told so yet
        readonly HashSet<GameObject> bare = new HashSet<GameObject>(); // Prefabs with no identity in them
        readonly HashSet<string> refusals = new HashSet<string>();     // Said once each
        static readonly List<NetworkIdentity> found = new List<NetworkIdentity>();
        static readonly List<NetworkIdentity> mine = new List<NetworkIdentity>();
        static readonly List<GameObject> roots = new List<GameObject>();
        static readonly List<Held> sweep = new List<Held>();

        // ---- Which identities are the match's ----

        // PurrNet is about to gather a scene's identities, to spawn them as the scene's own: one on a simulated
        // object, or under one, is left out, on a server and on a client alike
        static void BeforeSceneIdentities(Scene scene)
        {
            if (PurrRunner.SimulatedOver == null || !Rides()) return;
            scene.GetRootGameObjects(roots);
            foreach (var root in roots)
            {
                root.GetComponentsInChildren(true, found);
                foreach (var identity in found)
                {
                    if (identity != null && PurrRunner.SimulatedOver(identity) != null) identity.skipSceneAutoSpawning = true;
                }
            }
            found.Clear();
            roots.Clear();
        }

        // Whether the project's matches go on its NetworkManager: not where the project placed a Match Transport,
        // whose simulated objects PurrNet's manager never saw as the match's
        static bool Rides()
        {
            var runner = PurrRunner.Current;
            if (runner != null && runner.Network != null) return runner.Network is PurrManagerNetwork;
            return UnityEngine.Object.FindAnyObjectByType<PurrMatchTransport>() == null;
        }

        // The object that holds an identity: the nearest, its own or above it, that has a simulated class or is the
        // top of an instance the runner made for an entity. Both are the same on every machine, whatever is shown first.
        static GameObject Holder(NetworkIdentity identity)
        {
            var over = PurrRunner.SimulatedOver != null ? PurrRunner.SimulatedOver(identity) : null;
            for (var at = identity.transform; at != null; at = at.parent)
            {
                if (over != null && at.gameObject == over) return over;
                if (at.TryGetComponent(out PurrEntity made) && !made.Authored && made.MadeFrom != null) return at.gameObject;
            }
            return null;
        }

        NetworkIdentity[] HeldBy(PurrEntity view)
        {
            var made = !view.Authored ? view.MadeFrom : null;
            if (made != null && bare.Contains(made)) return null;
            view.GetComponentsInChildren(true, found);
            if (found.Count == 0)
            {
                if (made != null) bare.Add(made);
                return null;
            }
            mine.Clear();
            foreach (var identity in found)
            {
                if (identity == null) continue;
                var holder = Holder(identity);
                if (holder == null) continue; // PurrNet's own, as in any PurrNet project
                identity.skipSceneAutoSpawning = true;
                if (holder == view.gameObject) mine.Add(identity);
            }
            found.Clear();
            if (mine.Count == 0) return null;
            var all = mine.ToArray();
            mine.Clear();
            return all;
        }

        // The match owns where its objects are, on every machine: a component that would write that too is left
        // unspawned, and the Console says what to do
        bool Refused(NetworkIdentity identity)
        {
            if (!(identity is NetworkTransform)) return false;
            if (refusals.Add(identity.name))
            {
                Debug.LogError($"Purr: '{identity.name}' has a NetworkTransform and is an object of the match, which places it on every machine each frame: the two would move it against each other, so the NetworkTransform isn't spawned. Remove it; the object is already where the match has it for every player.", identity);
            }
            return true;
        }

        // ---- What the runner says ----

        public void Bound(PurrRunner from, PurrEntity view)
        {
            if (manager == null) return;
            var identities = HeldBy(view);
            if (identities == null) return;
            var key = view.Entity.Key;
            if (held.TryGetValue(key, out var last)) Let(last, true);
            var group = new Held { key = key, view = view, identities = identities };
            held[key] = group;
            if (serving) AskOwners(from);
            // Spawned once the object is awake, which one made this frame is as the frame's objects are placed: a
            // NetworkBehaviour's OnSpawned comes after its Awake, as in any PurrNet project
            if (serving || mapped.ContainsKey(key)) Wait(group);
        }

        public void Unbound(PurrRunner from, PurrEntity view)
        {
            if (held.Count == 0 || view == null) return;
            if (held.TryGetValue(view.Entity.Key, out var group) && group.view == view) Let(group, true);
        }

        void Wait(Held group)
        {
            if (group.waits || group.let) return;
            group.waits = true;
            waiting.Add(group);
        }

        // Each frame, while something waits
        void IdentitiesFrame()
        {
            for (var i = 0; i < finishing.Count; i++)
            {
                var group = finishing[i];
                if (!group.let && group.spawned && Time.frameCount <= group.since) continue; // The frame after
                finishing.RemoveAt(i--);
                if (group.let || !group.spawned || group.finished) continue;
                group.finished = true;
                foreach (var identity in group.identities)
                {
                    if (identity != null && identity.IsSpawned(false)) Try(() => group.hierarchy.ManualFinalizeSpawn(identity), identity);
                }
            }
            for (var i = 0; i < waiting.Count; i++)
            {
                var group = waiting[i];
                var done = group.let || group.spawned || group.view == null;
                if (!done && group.view.gameObject.activeInHierarchy)
                {
                    if (serving) done = Time.frameCount > ownersAsked + 1 && Serve(group);
                    else if (joining && mapped.TryGetValue(group.key, out var said)) done = Mirror(group, said);
                    else done = true; // Nothing says its ids: it waits again as the server does
                }
                if (!done) continue;
                group.waits = false;
                waiting.RemoveAt(i--);
            }
        }

        // ---- The server's ----

        // False: not yet, and it is tried again next frame
        bool Serve(Held group)
        {
            if (scenes == null || !manager.TryGetModule<HierarchyFactory>(true, out var factory)) return false;
            // A scene's own object is numbered in its scene; one the runner made is in no scene of PurrNet's for
            // good (it is placed under what its entity is under), so in the manager's, which every player has
            var view = group.view;
            var scene = view.Authored ? view.gameObject.scene : manager.gameObject.scene;
            if (!scenes.TryGetSceneID(scene, out var id) || !factory.TryGetHierarchy(id, out var hierarchy))
            {
                if (view.Authored && refusals.Add("scene " + scene.path))
                {
                    Debug.LogWarning($"Purr: '{view.name}' has PurrNet components, and its scene ({scene.path}) isn't one of PurrNet's: they aren't spawned. Load the scene with PurrNet's scene module (networkManager.sceneModule.LoadSceneAsync) and it is the match's and PurrNet's both.", view);
                }
                return true;
            }
            var identities = group.identities;
            group.hierarchy = hierarchy;
            group.scene = id;
            group.server = true;
            group.first = hierarchy.ReserveNetworkIDs(identities.Length);
            group.spawned = true;
            for (var i = 0; i < identities.Length; i++)
            {
                var identity = identities[i];
                if (identity == null || Refused(identity) || identity.isSpawned) continue;
                var at = new NetworkID(group.first, (ulong)i);
                if (Try(() => hierarchy.ManualEarlySpawn(identity, at), identity)) Identities++;
            }
            // Its entity's owner is theirs from the start, so their spawn callbacks see it
            group.owned = OwnerNow(group, out group.owner);
            if (group.owned) Own(group, true);
            // A host's own player sees them as its server does; another player once it says it has them
            if (manager.isClient && manager.isLocalPlayerReady) Observe(group, manager.localPlayer);
            foreach (var identity in identities)
            {
                if (identity != null && identity.IsSpawned(true)) Try(() => hierarchy.ManualFinalizeSpawn(identity), identity);
            }
            var said = Said(group, false);
            foreach (var peer in players) Try(() => manager.Send(new PlayerID(peer, false), said), manager);
            return true;
        }

        static PurrMatchIdentities Said(Held group, bool gone)
        {
            return new PurrMatchIdentities
            {
                birth = group.key.birth, lineage = group.key.lineage, scene = group.scene, first = group.first,
                count = (ushort)group.identities.Length, gone = gone, owned = group.owned, owner = group.owner,
            };
        }

        void Observe(Held group, PlayerID player)
        {
            foreach (var identity in group.identities)
            {
                if (identity != null && identity.IsSpawned(true)) Try(() => group.hierarchy.ManualAddObserver(identity, player), identity);
            }
        }

        // A player that came, or one whose own runner started later, is told every entity's identities
        void SayIdentities(PlayerID player)
        {
            foreach (var group in held.Values)
            {
                if (!group.spawned || !group.server) continue;
                var said = Said(group, false);
                Try(() => manager.Send(player, said), manager);
            }
        }

        // The host's own player came after its server's match began
        void ObserveAll(PlayerID player)
        {
            foreach (var group in held.Values)
            {
                if (group.spawned && group.server) Observe(group, player);
            }
        }

        void Unobserve(PlayerID player)
        {
            foreach (var group in held.Values)
            {
                if (!group.spawned || !group.server) continue;
                foreach (var identity in group.identities)
                {
                    if (identity != null && identity.IsSpawned(true)) Try(() => group.hierarchy.ManualRemoveObserver(identity, player), identity);
                }
            }
        }

        void Observing(PlayerID player, PurrMatchObserve ask, bool asServer)
        {
            if (!asServer || !players.Contains((uint)player.id.value)) return;
            var key = new PurrEntityId { birth = ask.birth, lineage = ask.lineage };
            // (One let go and spawned again meanwhile has other ids, and the client asks again with those)
            if (held.TryGetValue(key, out var group) && group.spawned && group.server && group.first == ask.first) Observe(group, player);
        }

        // ---- Whose they are ----

        // An identity is its entity's owner's (Owner.player): the PurrNet player that player of the match is
        // (PlayerOf). The server gives and takes it, as the owner changes in the match, and PurrNet tells the players.
        PurrSchema ownersSchema;
        int ownerType = -1, ownerPlayer = -1;
        int ownersAsked = int.MaxValue - 1; // The frame the Owner component was first asked of the match

        // The Owner component is read from the match from here: its rows are in the packet a frame later
        void AskOwners(PurrRunner from)
        {
            if (from.Schema == null || ReferenceEquals(ownersSchema, from.Schema)) return;
            ownersSchema = from.Schema;
            ownerType = ownersSchema.TypeIndex("Owner");
            var player = ownerType >= 0 ? ownersSchema.Type(ownerType).Field("player") : null;
            ownerPlayer = player != null ? (int)player.offset : -1;
            if (ownerPlayer < 0) ownerType = -1;
            if (ownerType >= 0) from.RowOf(ownerType, -1);
            ownersAsked = Time.frameCount;
        }

        // The PurrNet player that owns the entity `group` is on, as the last frame's match has it
        bool OwnerNow(Held group, out PlayerID owner)
        {
            owner = default;
            var view = group.view;
            if (runner == null || ownerType < 0 || view == null || view.Row < 0 || !ReferenceEquals(ownersSchema, runner.Schema)) return false;
            var row = runner.RowOf(ownerType, view.Row);
            if (row < 0) return false;
            var value = runner.Packet.Row((uint)ownerType, row, out _);
            if (value == null) return false;
            var slot = *(uint*)(value + ownerPlayer);
            return PlayerOf(slot, out owner);
        }

        /// <summary>
        /// The PurrNet player that is the match's player <paramref name="player"/> (the number a PlayerID of the
        /// match holds, 1 and up: Session.player, Owner.player), on the server and on every client alike. The match
        /// numbers a player by its place and PurrNet by its own id; the server says each player's PurrNet id to the
        /// match as it joins, and the match keeps it in its world, so a machine has it with the tick it shows. It
        /// stays after the player left, until the next player of that place joins. False for a place nobody had,
        /// outside a match, and for a server's own place where it has no client: PurrNet has no player there.
        /// </summary>
        public bool PlayerOf(uint player, out PlayerID who)
        {
            who = default;
            if (runner == null || !runner.PlayerNumber(player, out var number) || number == 0) return false;
            who = new PlayerID(number, false);
            return true;
        }

        void Own(Held group, bool spawning)
        {
            if (!manager.TryGetModule<GlobalOwnershipModule>(true, out var ownership)) return;
            foreach (var identity in group.identities)
            {
                if (identity == null || !identity.IsSpawned(true)) continue;
                if (group.owned) Try(() => ownership.GiveOwnership(identity, group.owner, false, true, true, spawning), identity);
                else Try(() => ownership.RemoveOwnership(identity, false, true), identity);
            }
        }

        // Each frame on the server, over the objects that have identities: an owner that changed in the match
        void Owners()
        {
            foreach (var group in held.Values)
            {
                if (!group.spawned || !group.server) continue;
                var owned = OwnerNow(group, out var owner);
                if (owned == group.owned && (!owned || owner == group.owner)) continue;
                group.owned = owned;
                group.owner = owner;
                Own(group, false);
            }
        }

        // ---- A client's ----

        void IdentitiesSaid(PlayerID from, PurrMatchIdentities said, bool asServer)
        {
            if (asServer || serving) return;
            var key = new PurrEntityId { birth = said.birth, lineage = said.lineage };
            var known = mapped.TryGetValue(key, out var had);
            if (said.gone)
            {
                if (!known || had.first != said.first) return;
                mapped.Remove(key);
                if (held.TryGetValue(key, out var shown)) Despawn(shown);
                return;
            }
            if (known && had.first == said.first && had.scene == said.scene) return; // Said twice, as a client asks again
            mapped[key] = said;
            if (!held.TryGetValue(key, out var group)) return; // Its entity isn't shown here yet
            Despawn(group);
            Wait(group);
        }

        // False: PurrNet hasn't that scene here yet, and it is tried again next frame
        bool Mirror(Held group, PurrMatchIdentities said)
        {
            if (!manager.TryGetModule<HierarchyFactory>(false, out var factory) || !factory.TryGetHierarchy(said.scene, out var hierarchy)) return false;
            var identities = group.identities;
            if (said.count != identities.Length)
            {
                if (refusals.Add("count " + group.view.name))
                {
                    Debug.LogError($"Purr: '{group.view.name}' has {identities.Length} PurrNet components here and {said.count} on the server, so they aren't spawned: the two machines run different builds of the project. Build both from the same project.", group.view);
                }
                return true;
            }
            group.hierarchy = hierarchy;
            group.scene = said.scene;
            group.first = said.first;
            group.server = false;
            group.spawned = true;
            group.finished = false;
            group.since = Time.frameCount;
            for (var i = 0; i < identities.Length; i++)
            {
                var identity = identities[i];
                var at = new NetworkID(said.first, (ulong)i);
                if (identity == null || Refused(identity) || identity.IsSpawned(false) || hierarchy.TryGetIdentity(at, out _)) continue;
                if (!Try(() => hierarchy.ManualEarlySpawn(identity, at), identity)) continue;
                Identities++;
                if (said.owned) Try(() => hierarchy.ManualSetOwner(identity, said.owner), identity);
            }
            finishing.Add(group);
            var ask = new PurrMatchObserve { birth = group.key.birth, lineage = group.key.lineage, first = said.first };
            Try(() => manager.SendToServer(ask), manager);
            return true;
        }

        // ---- Letting go ----

        // PurrNet destroys the GameObject of what is still spawned as it cleans up after a stop, and these are the
        // match's objects: they are despawned as the connection begins to end, before that
        void ServerState(ConnectionState state)
        {
            if (state == ConnectionState.Connected) return;
            Forget(true);
        }

        void ClientState(ConnectionState state)
        {
            if (state == ConnectionState.Connected) return;
            Forget(false);
            mapped.Clear();
        }

        void Forget(bool asServer)
        {
            foreach (var group in held.Values)
            {
                if (group.server == asServer) Despawn(group);
            }
        }

        // The scene's objects went with it, and nothing said so one by one
        void SceneWent(Scene scene)
        {
            foreach (var group in held.Values)
            {
                if (group.view == null) sweep.Add(group);
            }
            foreach (var group in sweep) Let(group, true);
            sweep.Clear();
        }

        void Despawn(Held group)
        {
            if (!group.spawned) return;
            group.spawned = false;
            foreach (var identity in group.identities)
            {
                if (identity == null || !identity.IsSpawned(group.server)) continue;
                var id = identity.GetNetworkID(group.server);
                if (!id.HasValue || !group.hierarchy.TryGetIdentity(id.Value, out var registered) || registered != identity) continue;
                Try(() => group.hierarchy.ManualDespawn(identity), identity);
                if (Identities > 0) Identities--;
            }
        }

        void Let(Held group, bool tell)
        {
            if (group.let) return;
            var was = group.spawned && group.server;
            Despawn(group);
            group.let = true;
            if (held.TryGetValue(group.key, out var there) && there == group) held.Remove(group.key);
            if (!was || !tell || manager == null || !serving) return;
            var said = Said(group, true);
            foreach (var peer in players) Try(() => manager.Send(new PlayerID(peer, false), said), manager);
        }

        // A machine that took a match over (host migration) is PurrNet's server now: the identities on the
        // GameObjects already showing entities wait to be spawned as the server's, and told to its players
        void RebindIdentities()
        {
            if (held.Count == 0) return;
            if (runner != null) AskOwners(runner);
            foreach (var group in held.Values)
            {
                if (!group.let && !group.spawned) Wait(group);
            }
        }

        // The game ends: nothing of it is PurrNet's any more
        void ForgetIdentities()
        {
            foreach (var group in held.Values) sweep.Add(group);
            foreach (var group in sweep) Let(group, manager != null);
            sweep.Clear();
            held.Clear();
            mapped.Clear();
            waiting.Clear();
            finishing.Clear();
            ownersSchema = null;
            ownerType = ownerPlayer = -1;
            ownersAsked = int.MaxValue - 1;
            Identities = 0;
        }

        // PurrNet's own code, run for one object: what it throws is said and the others go on
        static bool Try(Action act, UnityEngine.Object about)
        {
            try
            {
                act();
                return true;
            }
            catch (Exception e)
            {
                Debug.LogException(e, about);
                return false;
            }
        }
    }
}
