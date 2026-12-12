// Unity's side of a simulated identity: what the members plain C# may call (Update and Unity's other messages) answer
// from, and what the code the package's post-processor writes into a game's assembly calls (Editor/CodeGen:
// IdentityWeave, public for that code alone). The package's runtime shows an entity through a GameObject and tells
// each identity on it which entity that is (PurrNet.Simulation.Runtime.CSharp's PurrIdentities, which sees this
// assembly's internals); nothing here references the runtime, and the lowering reads none of it: an identity's own
// fields alone are its component's.
// notes/unity.md, Simulated identities in Unity, The post-processor, and What plain C# reads.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace PurrNet.Simulation
{
    public abstract partial class SimulatedIdentity
    {
        // The entity this object shows, none (both words zero) while it shows none: before the match has it, after it
        // is gone, on a prefab's asset and outside Play. Set by the runtime as the entity comes and goes.
        [NonSerialized] internal Entity shown;

        // What the runtime keeps of this object's entity (its PurrEntity), which answers HasComponent: null while it
        // shows none. An object here because this assembly doesn't know the runtime's types.
        [NonSerialized] internal object view;

        // The simulated classes on this object, itself among them, while it shows an entity: what GetComponent<T>()
        // of one answers from (IdentityWeave.Get). One array for the object's classes, made anew when one is added.
        [NonSerialized] internal SimulatedIdentity[] beside;

        // The package's components on this object a [View] or [On<T>, Local] of this class is handed (its PurrRigidbody,
        // PurrRigidbody2D or PurrAnimator: IdentityWeave.Own), each found once and kept: the object keeps them while
        // the runner shows one entity through it after another
        [NonSerialized] internal global::UnityEngine.Component[] owns;

        // Its entity has lost this component: the class stays on the object, disabled, until the entity has it again
        [NonSerialized] internal bool lost;

        // Where it is among its class's instances that show entities (IdentityClass.Shown), for a class the runtime
        // goes through each frame; `listed` is null for any other
        [NonSerialized] internal IdentityClass listed;
        [NonSerialized] internal int slot;

        // ...and among the instances of each class above its own (a Harvester's among the Units: IdentityClass.Above,
        // nearest first), whose fill stores the fields that class declares: -1 where it is in none of that class's.
        // Null for an object whose class is under none the assemblies said.
        [NonSerialized] internal int[] above;

        // The [Local] fields plain C# wrote since they were last sent to the simulation: a bit for each, by its
        // number among its class's local fields (IdentityWeave.Wrote). Zero for an object nothing wrote.
        [NonSerialized] internal ulong wrote;

        // A class with shown lines (PurrNet.Simulation.Shown.cs), as the runtime found it when it told the object
        // its entity: what its generated part implements, asked once so no frame casts, and where its lines kept
        // true are for this entity (0: it shows none; 1: told, and they run once its fields are first stored; 2: run)
        [NonSerialized] internal IShownOnce once;
        [NonSerialized] internal IShownKept kept;
        [NonSerialized] internal byte shownState;

        // A class the runtime adds to an object that is awake (its entity gained the component) is told its entity
        // here, as Unity makes it: its Awake and OnEnable run inside Unity's AddComponent, before anything can be set
        // on it from outside. The runtime says which class it is adding, on Unity's thread alone.
        protected SimulatedIdentity()
        {
            if (IdentityHost.AddingType == null || IdentityHost.AddingType != GetType()) return;
            IdentityHost.AddingType = null;
            shown = IdentityHost.AddingEntity;
            view = IdentityHost.AddingView;
        }
    }

    // What the running game answers an identity's questions with: one while a game runs, set and taken away by the
    // runtime. Its questions are by the schema's type number, which IdentityType<T> keeps for each type asked, so a
    // call makes nothing and looks nothing up by name.
    internal abstract class IdentityHost
    {
        internal static IdentityHost Current;

        // The class the runtime is adding to an awake object, and what it shows (SimulatedIdentity's constructor)
        [ThreadStatic] internal static Type AddingType;
        [ThreadStatic] internal static Entity AddingEntity;
        [ThreadStatic] internal static object AddingView;

        // Moves when the running game's types are numbered anew (another build of the game, another game)
        internal int Generation;

        // The schema's type of the component a C# type is (a simulated class, or a struct that is a component), -1
        // for none of the running game's
        internal abstract int TypeOf(Type type);

        // Whether the entity `view` shows has the component of the schema's type `type` this frame
        internal abstract bool Has(object view, int type);

        // ...and whether `entity` has it, shown through a GameObject or not: false for one the frame hasn't
        internal abstract bool Has(Entity entity, int type);

        // The simulated classes on the GameObject that shows `entity` this frame: null where none shows it
        internal abstract SimulatedIdentity[] Beside(Entity entity);

        // A static view can select a body on a GameObject without a SimulatedIdentity.
        internal virtual global::UnityEngine.Component ViewObject(Entity entity, out SimulatedIdentity[] beside)
        {
            beside = Beside(entity);
            return null;
        }

        // The player PurrNet has at a place of the match (PurrNet's server for none), and a PurrNet player's place in
        // the match (0 for none): what plain C# reads of a simulated PlayerID, and what it hands the match
        internal abstract PlayerID Player(uint place);
        internal abstract uint Place(PlayerID player);

        // `entity`'s component `T` this frame, a struct of the game's: false, `value` as it was, where it has none
        internal abstract bool Find<T>(Entity entity, ref T value) where T : struct;

        // The match's singleton `T` this frame, for a [View] or an [On<T>, Local] that takes one (Identity.Views)
        internal abstract T Single<T>() where T : struct;

        // ...as the server confirmed them, for a plain [View]'s [Verified] values (the frame's confirmed packet): the
        // entity's component `T` (false where the confirmed world hasn't it), the singleton `T`, and the entities of
        // the confirmed world with the component of type `type`, put in `into`
        internal abstract bool FindVerified<T>(Entity entity, ref T value) where T : struct;
        internal abstract T SingleVerified<T>() where T : struct;
        internal abstract void VerifiedRows(int type, List<Entity> into);

        // The running game's type of the event `T`, and its bytes: -1 for one it hasn't. And what was heard of it,
        // from a hearing's bytes in the frame's packet.
        internal abstract int EventOf<T>(out uint size);
        internal abstract T Heard<T>(IntPtr bytes, uint size);
        internal abstract int ChangedEventOf(string eventName, out uint size, out int[] at);
        internal abstract T ReadValue<T>(IntPtr bytes, int offset) where T : struct;

        // The schema's type named `name` (a component's, a command's), -1 for none; its size in bytes and what it is
        // ("component", "command"...)
        internal abstract int TypeNamed(string name, out int size, out string kind);

        // The type of a component's local fields ([Local]) and its bytes: -1 for a component with none
        internal abstract int LocalOf(int type, out int size);

        // Where the schema's type `type` has its field `field`: its offset, its size and its kind ("int", "float",
        // "bool", "enum", "text", "entity", "plain", "struct", "list"); a struct's own type (`of`, -1 for none), a
        // list's element's bytes (`element`), and its type as Purr writes it (`purr`: List<int>). False for no such
        // field.
        internal abstract bool Field(int type, string field, out int offset, out int size, out string kind, out int of, out int element, out string purr);

        // The frame's text of the packet's handle `handle`: `had` itself where that is what it says, so a text that
        // doesn't change makes no string
        internal abstract string Text(int handle, string had);

        // The frame's list of the packet's handle `handle`, its elements `size` bytes each: where they are, and how
        // many. Zero and none for an empty one.
        internal abstract IntPtr List(int handle, int size, out int count);

        // The frame's list of the packet's handle `handle` taken into `list` (a List<T> of plain values, `size`
        // bytes each in C# and in the packet) whole: left as it is where it holds those elements already, written
        // over in one move where it doesn't. False, with `list` untouched, where the host can't: it has no room
        // for them (the fill adds them, and the list grows as a List<T> does), or the host doesn't know the
        // runtime's own List<T>.
        internal virtual bool Store(object list, int handle, int size) => false;

        // A command's value begun: `size` bytes, zero, that stay where they are until it is sent. Zero for none.
        internal abstract IntPtr Begin(int size);

        // A text of the command begun: what its field holds
        internal abstract int Hold(string text);

        // Sends the command begun, of the schema's type `type`, to `target` (none: the match). False where the game
        // didn't take it.
        internal abstract bool Send(int type, Entity target, int size);

        // A text of the local fields being written (IdentityClass.Put): what its field holds
        internal abstract int LocalHold(string text);

        // Says what went wrong in the Console, about `about` (a UnityEngine.Object, or null)
        internal abstract void Say(string message, object about);

        // The match's body of the object `of` (a PurrRigidbody) is on, where that object shows an entity the
        // simulation's physics moves (the Box3D package's Body, as the frame has it): what plain C# reads of the
        // PurrRigidbody. False for any other.
        internal virtual bool Body(global::UnityEngine.Component of, out IdentityBody body)
        {
            body = default;
            return false;
        }

        // ...and the match's 3D joint of the component `joint` (a PurrHingeJoint...), held by `settings` (the package's
        // component of its kind, "Box3D.RevoluteJoint"; null for a PurrConfigurableJoint, whose kind its settings choose):
        // the Box3D package's Joint, its Measured and its two bodies, as the frame has them. False where the match has no
        // such joint (one broken, destroyed, or never joined)
        internal virtual bool Joint3D(global::UnityEngine.Component joint, string settings, out IdentityJoint3D held)
        {
            held = default;
            return false;
        }

#if PURR_UNITY_ANIMATION
        // The match's animator of the object `of` (a PurrAnimator) is on, where that object shows an entity the
        // Animator package plays: `into` filled with its Animated as the frame has it, once a frame. False for any other.
        internal virtual bool Animated(global::UnityEngine.Component of, IdentityAnimated into) => false;
#endif

        // ...and the match's 2D body (the Box2D package's Body) of the object `of` (a PurrRigidbody2D) is on: what plain
        // C# reads of the PurrRigidbody2D. False for any other.
        internal virtual bool Body2D(global::UnityEngine.Component of, out IdentityBody2D body)
        {
            body = default;
            return false;
        }

        // ...and the match's 2D joint of the component `joint` (a PurrHingeJoint2D...), held by `settings` (the
        // package's component of its kind, "Box2D.RevoluteJoint"; of a distance joint, `sprung` 1 for a spring's, 0
        // for a DistanceJoint2D's, -1 for any other kind): the Box2D package's Joint and its two bodies, as the frame
        // has them. False where the match has no such joint (one broken, destroyed, or never joined)
        internal virtual bool Joint2D(global::UnityEngine.Component joint, string settings, int sprung, out IdentityJoint2D held)
        {
            held = default;
            return false;
        }

        // Whether the object `of` is on shows an entity of the running game this frame: what a write from plain C# to
        // one of the package's physics components (PurrRigidbody2D, a PurrHingeJoint) is left undone for (PurrKept)
        internal virtual bool Shows(global::UnityEngine.Component of) => false;

        // Moves as the build's data rows may be other assets (another map of the build's): what IdentityRows<T> keeps
        // of a class is asked again
        internal int Baked;

        // The assets of the game's ScriptableObject class `type` the build baked as the rows of its data type, by the
        // rows' numbers: the first, 0, is none (null), and an asset the running program can't load is null. Null
        // where the build has no row of the class. Asked once a class for each `Baked`.
        internal virtual global::UnityEngine.Object[] Assets(Type type) => null;

        // The match player place (1 and up, 0 when unowned) of the entity `view` shows, and this machine's local
        // player place in the match (0 when none).
        internal virtual uint OwnerPlace(object view) => 0;
        internal virtual uint LocalPlace() => 0;

        // ...the place of `entity`'s owner, shown through a GameObject or not (0 for none, or an entity the frame hasn't)
        internal virtual uint OwnerPlace(Entity entity) => 0;

        // A singleton written as plain C#'s runner.Set writes it: this machine's whole, a match singleton's [Local] fields
        internal virtual void SetSingle<T>(T value) where T : struct { }

        internal static PlayerID OwnerOf(SimulatedIdentity identity)
        {
            var host = Current;
            if (host == null || identity.view == null) return default;
            var place = host.OwnerPlace(identity.view);
            return place == 0 ? default : host.Player(place);
        }

        internal static bool IsOwnerOf(SimulatedIdentity identity)
        {
            var host = Current;
            if (host == null || identity.view == null) return false;
            var local = host.LocalPlace();
            return local != 0 && host.OwnerPlace(identity.view) == local;
        }

        internal static bool Has<T>(SimulatedIdentity identity)
        {
            var host = Current;
            if (host == null || identity.view == null) return false;
            var type = Numbered<T>(host);
            if (type >= 0) return host.Has(identity.view, type);
            // An interface of the game's simulated classes: whether the entity has a class that implements it
            var implementers = IdentityType<T>.Implementers;
            for (var i = 0; implementers != null && i < implementers.Length; i++)
            {
                if (host.Has(identity.view, implementers[i])) return true;
            }
            return false;
        }

        // ...of an entity by its handle, whether a GameObject shows it or not
        internal static bool Has<T>(IdentityHost host, Entity entity)
        {
            var type = Numbered<T>(host);
            if (type >= 0) return host.Has(entity, type);
            var implementers = IdentityType<T>.Implementers;
            for (var i = 0; implementers != null && i < implementers.Length; i++)
            {
                if (host.Has(entity, implementers[i])) return true;
            }
            return false;
        }

        // The schema's type of `T` in the running game, asked once for each numbering of it and each time the
        // assemblies said more. For an interface, -1, and IdentityType<T>.Implementers has the types of the classes
        // the assemblies said that implement it.
        internal static int Numbered<T>(IdentityHost host)
        {
            if (IdentityType<T>.Host != host || IdentityType<T>.Generation != host.Generation || IdentityType<T>.Version != IdentityWeave.Version)
            {
                IdentityType<T>.Host = host;
                IdentityType<T>.Generation = host.Generation;
                IdentityType<T>.Version = IdentityWeave.Version;
                IdentityType<T>.Index = typeof(T).IsInterface ? -1 : host.TypeOf(typeof(T));
                IdentityType<T>.Implementers = typeof(T).IsInterface ? Implementing(host, typeof(T)) : null;
            }
            return IdentityType<T>.Index;
        }

        // The schema's types of the classes that implement `face`, the topmost alone: a class under one has that
        // one's component too
        static int[] Implementing(IdentityHost host, Type face)
        {
            var found = new List<int>();
            foreach (var c in IdentityWeave.All)
            {
                if (!face.IsAssignableFrom(c.Type) || (c.Type.BaseType != null && face.IsAssignableFrom(c.Type.BaseType) && IdentityWeave.Classes.ContainsKey(c.Type.BaseType))) continue;
                var type = host.TypeOf(c.Type);
                if (type >= 0) found.Add(type);
            }
            return found.ToArray();
        }
    }

    // What the match has of a simulated object's body, as plain C# reads it through its PurrRigidbody (IdentityHost.Body):
    // the Box3D package's Body as the frame has it, in Unity's types
    internal struct IdentityBody
    {
        internal global::UnityEngine.Vector3 Velocity, AngularVelocity, Position, CenterOfMass;
        internal global::UnityEngine.Quaternion Rotation;
        internal bool Kinematic, Gravity, Asleep, AutomaticCenterOfMass, Rewind;
        internal float LinearDamping, AngularDamping, Mass;
    }

    // ...and of one of its joints (IdentityHost.Joint3D): the package's Joint, `B` the object's own body and `A` the
    // connected one's (or the joint's own static body, of one to the world), as purr unity bakes it; and its Measured
    // (what it held over the last step, Unity's currentForce and currentTorque) where it has one
    internal struct IdentityJoint3D
    {
        internal IdentityBody A, B;
        internal global::UnityEngine.Vector3 AnchorA, AnchorB, Force, Torque, MeasuredForce, MeasuredTorque;
        internal global::UnityEngine.Quaternion RotationA, RotationB;
        internal bool Enabled, Measured;
    }

    // What the match has of a simulated object's 2D body, as plain C# reads it through its PurrRigidbody2D
    // (IdentityHost.Body2D): the Box2D package's Body as the frame has it. Angles in radians, as the package's
    internal struct IdentityBody2D
    {
        internal global::UnityEngine.Vector2 Position, Velocity;
        internal float Angle, Spin, GravityScale, LinearDamping, AngularDamping;
        internal int Type; // Box2D.BodyType: Static, Kinematic, Dynamic
        internal bool Asleep, Paused, Rewind;
    }

    // ...and of one of its 2D joints (IdentityHost.Joint2D): the package's Joint, and the bodies it holds, `A` the
    // object's own and `B` the connected one's (or the joint's own static body, of one to the world)
    internal struct IdentityJoint2D
    {
        internal IdentityBody2D A, B;
        internal global::UnityEngine.Vector2 AnchorA, AnchorB, Force;
        internal float AngleA, AngleB, Torque;
        internal bool Enabled;
    }

    // The assets of a ScriptableObject class of the game's that are rows of its data type, as the host last gave them:
    // an asset by its row's number, and a row's number by its asset. Made once a class for each build's map, so a
    // frame looks nothing up by name.
    internal static class IdentityRows<T> where T : global::UnityEngine.Object
    {
        static IdentityHost host;
        static int baked;
        static T[] assets = Array.Empty<T>();
        static readonly Dictionary<T, int> numbers = new Dictionary<T, int>();
        internal static bool SaidUnknown; // An asset of no row was handed to the simulation, and that was said

        internal static T[] Of(IdentityHost current)
        {
            if (host != current || baked != current.Baked) Load(current);
            return assets;
        }

        internal static bool Number(IdentityHost current, T asset, out int number)
        {
            if (host != current || baked != current.Baked) Load(current);
            return numbers.TryGetValue(asset, out number);
        }

        static void Load(IdentityHost current)
        {
            host = current;
            baked = current.Baked;
            SaidUnknown = false;
            numbers.Clear();
            var found = current.Assets(typeof(T));
            assets = found == null ? Array.Empty<T>() : new T[found.Length];
            for (var i = 1; i < assets.Length; i++)
            {
                assets[i] = found[i] as T;
                if (!ReferenceEquals(assets[i], null)) numbers[assets[i]] = i;
            }
        }
    }

    // The schema's type number of `T`, as the host last gave it, and an interface's implementers'
    internal static class IdentityType<T>
    {
        internal static IdentityHost Host;
        internal static int Generation, Version = -1;
        internal static int Index = -1;
        internal static int[] Implementers;
    }

    // What the post-processor found of one simulated class, said once as its assembly loads (IdentityWeave.Class), and
    // where the running game has it. The runtime goes each frame through the classes that are `Watched`: their
    // instances showing entities are in `Shown`, and `Rows` has where each one's values are in the frame's packet.
    internal abstract class IdentityClass
    {
        internal Type Type;
        internal int Index;        // Where it is in IdentityWeave.All, for what the runtime keeps beside it
        internal string Component; // The component's name in the schema
        // The values plain C# can be shown, by their names in the schema (a struct's fields each by its own:
        // `stats.speed`): the first `Read` are the ones the class's own assembly reads in plain code, which `exact`
        // stores; `any` stores those of all of them `At` has
        internal string[] Fields;
        internal int[] Sizes;      // Each one's bytes in C# (a list's: each element's)
        internal int[] Kinds;      // IdentityWeave.AsBytes, AsWhole, AsText, AsReference or AsRow, with AsList and InLocal
        internal int Read;
        internal bool Plain;       // The class has plain code of its own (Update...), which runs while its entity has it

        // The values of its [Local] fields plain C# can send to the simulation (IdentityWeave.Locals): null for a
        // class with none. Which of them a call sends is the class's own code's to know (`wrote`'s bits).
        internal string[] Sent;
        internal int[] SentSizes, SentKinds;

        // Of the running game
        internal int Schema = -1;  // The component's type, -1 where the game has none of that name
        internal int Size;         // ...and its bytes
        internal int Local = -1;   // The type of its local fields, -1 for a component with none
        internal int LocalSize;
        internal int[] At;         // Where each value is in its row (an enum: with its width above; a list: with its element's bytes above); -1 for one not stored
        internal int[] SentAt;     // Where each sent value goes among the local fields; -1 for one the game has otherwise
        internal int Filling;      // 0: no field is stored; 1: `exact` runs; 2: `any` does
        internal bool FillsLocal;  // A stored value is a local field's: the runtime finds LocalRows each frame
        internal bool FillsHeld;   // A stored value is a text or a list: what the packet holds of those is read to store it
        internal bool FillsOthers; // A stored value is a reference to another entity's class: answered from which object shows that entity
        internal bool Asked;       // Plain code asks for the class, a class above it or an interface it implements (GetComponent<T>(), TryGetComponent, a reference read)
        internal bool Written;     // Plain code writes a [Local] field of it, and the running game takes it

        // The classes the assemblies said that its class is under, nearest first (a Harvester's Unit), and whether
        // one of them is gone through each frame: its instances are then in that one's list too, and the fill of
        // each class stores the fields it declares, while this one follows whether the entity has the instance's
        // own class (Relate). An instance shows the entity as its own class: where raw .purr code removes that and
        // keeps one above (`e.Remove(Harvester)`), the object is off, as for any class lost.
        internal IdentityClass[] Above = Array.Empty<IdentityClass>();
        internal bool Below;

        // The class's instances that show entities, where the runtime goes through them: Watched. `Rows` is where
        // each one's component is in the frame's packet, and `LocalRows` where its local fields are, for a class
        // one of whose is stored: zero for an instance whose entity has none this frame.
        internal IntPtr[] Rows = new IntPtr[8];
        internal IntPtr[] LocalRows = new IntPtr[8];
        internal int Count;

        internal bool Watched => Schema >= 0 && (Filling != 0 || Plain || Asked || Below);

        // ...as the class itself asks it, with nothing of the classes above
        bool WatchedItself => Schema >= 0 && (Filling != 0 || Plain || Asked);

        // Each class's Above and Below, once every class is resolved: as a game starts, as another build of it comes
        // in, and as an assembly said more
        internal static void Relate(List<IdentityClass> all, Dictionary<Type, IdentityClass> byType)
        {
            var above = new List<IdentityClass>();
            foreach (var c in all)
            {
                above.Clear();
                var depth = 0;
                for (var t = c.Type.BaseType; t != null && depth < 64; t = t.BaseType, depth++)
                {
                    if (byType.TryGetValue(t, out var found)) above.Add(found);
                }
                c.Above = above.Count == 0 ? Array.Empty<IdentityClass>() : above.ToArray();
            }
            foreach (var c in all)
            {
                c.Below = false;
                foreach (var a in c.Above) c.Below |= a.WatchedItself;
            }
        }

        // The component is asked of the match: a class the frame goes through, and one whose local fields plain C#
        // writes, which are written over what the frame has of them
        internal bool Wanted => Watched || (Schema >= 0 && Written);

        internal abstract SimulatedIdentity[] Shown { get; }
        internal abstract void Room(int count);
        internal abstract void Fill();

        // ...and the same for the `count` instances at `slots` alone, from their Rows: for a class with no local
        // field stored (a frame's pass by the rows that changed)
        internal abstract void Fill(int[] slots, int count);

        // The [Local] fields of `one` that `wrote` names, written into `bytes`, the entity's local fields as the
        // frame has them
        internal abstract void Put(SimulatedIdentity one, IntPtr bytes, ulong wrote);

        // Finds the class in the running game: its component, each value some plain code reads, and each local field
        // plain code writes. A value the game has otherwise than C# (another size, another kind: a build of the game
        // older than the scripts) is stored nowhere and said once, with the rest of the class's: a row is never read
        // or written past its end.
        internal void Resolve(IdentityHost host, HashSet<(Type, string)> readElsewhere, HashSet<Type> asked, HashSet<Type> written = null)
        {
            Schema = Local = -1;
            Filling = 0;
            FillsLocal = FillsHeld = FillsOthers = Written = Below = false;
            // Asked as itself, as a class above it (GetComponent<Unit>() is answered by a Harvester), or as an
            // interface it implements
            Asked = false;
            foreach (var t in asked) Asked |= t.IsAssignableFrom(Type);
            At ??= new int[Fields.Length];
            for (var i = 0; i < At.Length; i++) At[i] = -1;
            if (Sent != null) SentAt ??= new int[Sent.Length];
            for (var i = 0; SentAt != null && i < SentAt.Length; i++) SentAt[i] = -1;
            var writes = Sent != null && written != null && written.Contains(Type);
            var type = host.TypeNamed(Component, out Size, out var what);
            if (type < 0 || what != "component")
            {
                if (Read > 0 || Plain || Asked || writes)
                    host.Say($"Purr: the running game has no component `{Component}`, which {Type.FullName} is: the game was built before the class was written, so build it again (the editor does as the scripts compile; see the Console for why it didn't)", null);
                return;
            }
            Schema = type;
            Local = host.LocalOf(type, out LocalSize);
            Stored(host, readElsewhere);
            if (!writes) return;
            for (var i = 0; i < Sent.Length; i++)
            {
                var why = Place(host, Sent[i], SentSizes[i], SentKinds[i] | IdentityWeave.InLocal, out SentAt[i]);
                if (why == null) continue;
                for (var k = 0; k < SentAt.Length; k++) SentAt[k] = -1;
                host.Say($"Purr: {Type.FullName}.{Sent[i]} {why}, so what plain C# writes in {Type.Name}'s [Local] fields doesn't reach the simulation in this run: build the game again (it is built from the scripts as they compile; see the Console for why it wasn't)", null);
                return;
            }
            Written = true;
        }

        void Stored(IdentityHost host, HashSet<(Type, string)> readElsewhere)
        {
            var more = false;
            var local = false;
            var held = false;
            var others = false;
            for (var i = 0; i < Fields.Length; i++)
            {
                var elsewhere = i >= Read && (readElsewhere.Contains((Type, Top(Fields[i]))) || Through(readElsewhere, Top(Fields[i])));
                if (i >= Read && !elsewhere) continue;
                var why = Place(host, Fields[i], Sizes[i], Kinds[i], out At[i]);
                if (why != null)
                {
                    for (var k = 0; k < At.Length; k++) At[k] = -1;
                    host.Say($"Purr: {Type.FullName}.{Fields[i]} {why}, so {Type.Name}'s fields are not shown in plain C# in this run: build the game again (it is built from the scripts as they compile; see the Console for why it wasn't)", null);
                    return;
                }
                more |= elsewhere;
                local |= (Kinds[i] & IdentityWeave.InLocal) != 0;
                held |= (Kinds[i] & IdentityWeave.AsList) != 0 || (Kinds[i] & IdentityWeave.Value) == IdentityWeave.AsText;
                others |= (Kinds[i] & IdentityWeave.Value) == IdentityWeave.AsReference;
            }
            Filling = more ? 2 : Read > 0 ? 1 : 0;
            FillsLocal = local && Filling != 0;
            FillsHeld = held && Filling != 0;
            FillsOthers = others && Filling != 0;
        }

        // Whether plain code reads `field` through an interface the class implements (`target.Health` of an
        // IDamageable), which the post-processor says of the interface: each class's own `Health` is then stored
        bool Through(HashSet<(Type, string)> readElsewhere, string field)
        {
            foreach (var (of, name) in readElsewhere)
            {
                if (of.IsInterface && name == field && of.IsAssignableFrom(Type)) return true;
            }
            return false;
        }

        // The class's own field a value is of: `stats` for `stats.speed`
        static string Top(string value)
        {
            var dot = value.IndexOf('.');
            return dot < 0 ? value : value.Substring(0, dot);
        }

        // Where the running game has the value `name` (a field, or a struct's field by its path) of `bytes` bytes and
        // kind `kinds` in C#: `at`, and null; or why it can't be read or written there
        internal string Place(IdentityHost host, string name, int bytes, int kinds, out int at)
        {
            at = -1;
            var local = (kinds & IdentityWeave.InLocal) != 0;
            var type = local ? Local : Schema;
            var whole = local ? LocalSize : Size;
            if (type < 0) return $"is [Local] in C#, and the running game's `{Component}` has no local fields";
            int from = 0, start = 0, offset, size, element;
            string kind, purr;
            while (true)
            {
                var dot = name.IndexOf('.', start);
                var part = dot < 0 ? (start == 0 ? name : name.Substring(start)) : name.Substring(start, dot - start);
                if (!host.Field(type, part, out offset, out size, out kind, out var of, out element, out purr))
                    return start == 0 ? $"is no field of the running game's `{Component}`" : $"has no `{part}` in the running game";
                if (offset < 0 || size <= 0 || from + offset + size > whole || from + offset >= 1 << 24) return $"is at {from + offset} for {size} bytes in the running game's `{Component}`, which has {whole}";
                from += offset;
                if (dot < 0) break;
                if (kind != "struct" || of < 0) return $"is a struct in C#, and the running game has its `{part}` as {Told(kind, size)}";
                type = of;
                start = dot + 1;
            }
            var value = kinds & IdentityWeave.Value;
            if ((kinds & IdentityWeave.AsList) != 0)
            {
                // A list is eight bytes of the game's, the packet's handle of it in the first four; what each
                // element is, the schema says by its bytes alone
                if (kind != "list" || size != 8) return $"is a list in C#, and the running game has it as {Told(kind, size)}";
                var fits = value == IdentityWeave.AsWhole || value == IdentityWeave.AsRow ? element == 1 || element == 2 || element == 4 || element == 8
                    : value == IdentityWeave.AsPlayer ? element == 4
                    : value == IdentityWeave.AsReference ? element == 16
                    : element == bytes && element > 0 && element < 128;
                if (!fits) return $"is a list of {(value == IdentityWeave.AsWhole ? "an enum" : value == IdentityWeave.AsRow ? "assets" : value == IdentityWeave.AsPlayer ? "players" : value == IdentityWeave.AsReference ? "references" : bytes + " bytes each")} in C#, and the running game has it as {purr ?? "a list"} of {element} bytes each";
                at = from | element << 24;
                return null;
            }
            switch (value)
            {
            case IdentityWeave.AsText:
                // A text is eight bytes of the game's (a purr_text), the packet's handle of it in the first four (PurrText)
                if (kind != "text" || size != 8) return $"is text in C#, and the running game has it as {Told(kind, size)}";
                at = from;
                return null;
            case IdentityWeave.AsWhole:
                if ((kind != "enum" && kind != "int") || (size != 1 && size != 2 && size != 4 && size != 8)) return $"is an enum in C#, and the running game has it as {Told(kind, size)}";
                at = from | size << 24;
                return null;
            case IdentityWeave.AsRow:
                // A data type's value is its row's number, as wide as the type's rows need (an enum's, in the schema)
                if (kind != "enum" || (size != 1 && size != 2 && size != 4)) return $"is an asset of a ScriptableObject of the game's in C#, and the running game has it as {Told(kind, size)}";
                at = from | size << 24;
                return null;
            case IdentityWeave.AsPlayer:
                // A player is its place in the match, four bytes, which plain C# reads as a whole number
                if (purr != "PlayerID" || size != 4) return $"is a PlayerID in C#, and the running game has it as {Told(kind, size)}";
                at = from | size << 24;
                return null;
            case IdentityWeave.AsReference:
                if (kind != "entity" || size != 16) return $"is a reference to another entity in C#, and the running game has it as {Told(kind, size)}";
                at = from;
                return null;
            default:
                if (kind == "text" || kind == "list" || kind == "map" || kind == "grid" || kind == "struct" || size != bytes) return $"is {bytes} bytes in C#, and the running game has it as {Told(kind, size)}";
                at = from;
                return null;
            }
        }

        static string Told(string kind, int size) => $"{kind} of {size} bytes";
    }

    internal sealed class IdentityClass<C> : IdentityClass where C : SimulatedIdentity
    {
        C[] shown = new C[8];
        internal IdentityFill<C> Exact, Any;
        internal IdentityPut<C> Sends;

        internal override SimulatedIdentity[] Shown => shown;

        internal override void Room(int count)
        {
            if (shown.Length >= count) return;
            var room = System.Math.Max(count, shown.Length * 2);
            Array.Resize(ref shown, room);
            Array.Resize(ref Rows, room);
            Array.Resize(ref LocalRows, room);
        }

        internal override void Fill()
        {
            if (Filling == 1) Exact(shown, Rows, LocalRows, Count, At);
            else if (Filling == 2) Any(shown, Rows, LocalRows, Count, At);
        }

        // The fill takes each instance by itself, so those to store are put side by side for it: arrays of the
        // class's own, kept and grown as the lists are
        C[] some = Array.Empty<C>();
        IntPtr[] someRows = Array.Empty<IntPtr>(), someLocal = Array.Empty<IntPtr>();

        internal override void Fill(int[] slots, int count)
        {
            if (Filling == 0) return;
            if (some.Length < count)
            {
                var room = System.Math.Max(System.Math.Max(count, 16), some.Length * 2);
                some = new C[room];
                someRows = new IntPtr[room];
                someLocal = new IntPtr[room]; // Zeros: no local field is stored this way
            }
            for (var i = 0; i < count; i++)
            {
                some[i] = shown[slots[i]];
                someRows[i] = Rows[slots[i]];
            }
            if (Filling == 1) Exact(some, someRows, someLocal, count, At);
            else Any(some, someRows, someLocal, count, At);
            Array.Clear(some, 0, count);
        }

        internal override void Put(SimulatedIdentity one, IntPtr bytes, ulong wrote)
        {
            if (Sends != null && SentAt != null) Sends((C)one, bytes, SentAt, wrote);
        }
    }

    /// <summary>
    /// A simulated class's fields stored from the frame's packet, for each of its instances that shows an entity:
    /// written into the class by the package's post-processor. Not for a game's code.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public delegate void IdentityFill<C>(C[] shown, IntPtr[] rows, IntPtr[] local, int count, int[] at) where C : SimulatedIdentity;

    /// <summary>
    /// A simulated class's [Local] fields that plain C# wrote, written into the entity's local fields: written into
    /// the class by the package's post-processor. Not for a game's code.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public delegate void IdentityPut<C>(C one, IntPtr bytes, int[] at, ulong wrote) where C : SimulatedIdentity;

    /// <summary>
    /// On the field the post-processor gives a simulated class for one typed by an interface (<c>IHittable mark</c>),
    /// which Unity doesn't save: the field Unity saves the object in, which the bake reads the entity from, shown in
    /// the Inspector under the interface field's name, taking only an object whose simulated class implements the
    /// interface. Not for a game's code.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class IdentityThroughAttribute : UnityEngine.PropertyAttribute
    {
        /// <summary>The interface the field is typed by.</summary>
        public readonly Type Interface;

        public IdentityThroughAttribute(Type face)
        {
            Interface = face;
        }
    }

    /// <summary>
    /// A [Command] method's command, as the post-processor's code keeps it: one for each method, made the first time
    /// it is called. Not for a game's code.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public sealed class IdentityCommand
    {
        /// <summary>Where the call being made writes its value.</summary>
        public IntPtr Bytes;
        /// <summary>Each payload value's place in it.</summary>
        public readonly int[] At;

        internal readonly string Name;   // The command's name in the schema
        internal readonly string Method; // ...and as C# says it (Launcher.Fire), for what is said of it
        internal readonly string[] Fields;
        internal readonly int[] Sizes, Kinds;
        internal IdentityHost Host;
        internal int Generation;
        internal int Type = -1, Size;
        // What kept a call from being sent, each said once: with no game running, and of a running game on an object
        // that shows no entity, and that the game didn't take it
        internal bool SaidNoGame, SaidNoEntity, SaidNotTaken;

        public IdentityCommand(string name, string method, string[] fields, int[] sizes, int[] kinds)
        {
            Name = name;
            Method = method;
            Fields = fields;
            Sizes = sizes;
            Kinds = kinds;
            At = new int[fields.Length];
        }
    }

    /// <summary>
    /// What the code the package's post-processor writes into a game's assembly calls: each simulated class said as
    /// the assembly loads, a class's fields read from the frame's packet, a [Local] field's write marked for the
    /// simulation, a [Command] method's call sent to the match, and GetComponent of a simulated class answered for
    /// the entity. Public for that code alone: a game calls none of it.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static partial class IdentityWeave
    {
        // How a field's value is laid out in the packet, against C#'s
        public const int AsBytes = 0;     // The same bytes: a number, a bool, a vector, an Entity
        public const int AsWhole = 1;     // A whole number of the schema's own width: an enum
        public const int AsText = 2;      // The packet's handle of a text: a string
        public const int AsNone = 3;      // What plain C# isn't shown and a call can't pass
        public const int AsReference = 4; // An entity: the simulated class of that type on the GameObject showing it
        public const int AsRow = 5;       // A row of a data type, of the schema's own width: the ScriptableObject asset the build baked it from
        public const int AsPlayer = 6;    // A player's place in the match: the PlayerID PurrNet has for it
        public const int Value = 15;      // ...those, in a kind
        public const int AsList = 16;     // With one of them: a List<T> of such values
        public const int InLocal = 32;    // The field is [Local]: among the component's local fields

        internal static readonly Dictionary<Type, IdentityClass> Classes = new Dictionary<Type, IdentityClass>();
        internal static readonly List<IdentityClass> All = new List<IdentityClass>();
        internal static readonly HashSet<(Type, string)> ReadElsewhere = new HashSet<(Type, string)>();
        internal static readonly HashSet<Type> Asked = new HashSet<Type>();
        internal static readonly HashSet<Type> WrittenTypes = new HashSet<Type>();
        internal static int Version; // Moves as something more is said, for the runtime to find the classes again

        // The objects whose [Local] fields plain C# wrote since the runtime last sent them (PurrIdentities.Send)
        internal static readonly List<SimulatedIdentity> Pending = new List<SimulatedIdentity>();

        /// <summary>A simulated class of the assembly: its component, and the values plain C# can be shown.</summary>
        public static void Class<C>(string component, string[] fields, int[] sizes, int[] kinds, int read, IdentityFill<C> exact, IdentityFill<C> any, bool plain) where C : SimulatedIdentity
        {
            if (Classes.ContainsKey(typeof(C))) return; // Said again, where Play starts with the last one's statics kept
            var said = new IdentityClass<C>
            {
                Type = typeof(C), Component = component, Fields = fields, Sizes = sizes, Kinds = kinds, Read = read, Plain = plain, Exact = exact, Any = any,
            };
            said.Index = All.Count;
            Classes[typeof(C)] = said;
            All.Add(said);
            Version++;
        }

        /// <summary>...and the values of its [Local] fields plain C# can send to the simulation, after its Class.</summary>
        public static void Locals<C>(string[] fields, int[] sizes, int[] kinds, IdentityPut<C> put) where C : SimulatedIdentity
        {
            if (!Classes.TryGetValue(typeof(C), out var found) || found.Sent != null) return;
            var said = (IdentityClass<C>)found;
            said.Sent = fields;
            said.SentSizes = sizes;
            said.SentKinds = kinds;
            said.Sends = put;
            Version++;
        }

        /// <summary>Plain C# of the assembly reads a field of a simulated class another assembly declares.</summary>
        public static void Reads(Type identity, string field)
        {
            if (ReadElsewhere.Add((identity, field))) Version++;
        }

        /// <summary>Plain C# of the assembly asks for a simulated class (GetComponent, TryGetComponent).</summary>
        public static void Asks(Type identity)
        {
            if (Asked.Add(identity)) Version++;
        }

        /// <summary>Plain C# of the assembly writes a [Local] field of a simulated class.</summary>
        public static void Writes(Type identity)
        {
            if (WrittenTypes.Add(identity)) Version++;
        }

        /// <summary>A whole number of the packet's own width, at `at` (its offset, its width above) in a row.</summary>
        public static long Integer(IntPtr row, int at)
        {
            var offset = at & 0xFFFFFF;
            switch (at >> 24)
            {
            case 1: return Marshal.ReadByte(row, offset);
            case 2: return (ushort)Marshal.ReadInt16(row, offset);
            case 4: return Marshal.ReadInt32(row, offset);
            default: return Marshal.ReadInt64(row, offset);
            }
        }

        /// <summary>A text field's value this frame: `had` itself where it says the same.</summary>
        public static string Text(IntPtr row, int at, string had)
        {
            var host = IdentityHost.Current;
            return host == null ? had : host.Text(Marshal.ReadInt32(row, at), had);
        }

        /// <summary>
        /// A reference to another entity by its class: the `T` on the GameObject that shows the entity at `at` this
        /// frame, and null where it names none, where no GameObject shows it, and where it hasn't the component.
        /// `had` itself where it is that one still, which looks nothing up.
        /// </summary>
        public static T Refer<T>(IntPtr row, int at, T had) where T : SimulatedIdentity
        {
            var birth = (ulong)Marshal.ReadInt64(row, at);
            var lineage = (ulong)Marshal.ReadInt64(row, at + 8);
            if ((birth | lineage) == 0) return null;
            if (!ReferenceEquals(had, null) && had.shown.birth == birth && had.shown.lineage == lineage) return had.lost ? null : had;
            var beside = IdentityHost.Current?.Beside(new Entity(birth, lineage));
            return beside == null ? null : Beside<T>(beside);
        }

        /// <summary>
        /// ...by an interface of the game's simulated classes (an IDamageable): the class on that GameObject that
        /// implements it, as Refer finds one of a class.
        /// </summary>
        public static T ReferThrough<T>(IntPtr row, int at, T had) where T : class
        {
            var birth = (ulong)Marshal.ReadInt64(row, at);
            var lineage = (ulong)Marshal.ReadInt64(row, at + 8);
            if ((birth | lineage) == 0) return null;
            if (had is SimulatedIdentity was && was.shown.birth == birth && was.shown.lineage == lineage) return was.lost ? null : had;
            var beside = IdentityHost.Current?.Beside(new Entity(birth, lineage));
            return beside == null ? null : Implementer<T>(beside);
        }

        /// <summary>
        /// An asset of a ScriptableObject class of the game's, by the number of its data type's row at `at` (its
        /// offset, its width above) in a row: the asset the build baked that row from. Null for none, for an asset the
        /// running program can't load, and with no game running. An array's element: nothing is looked up by name.
        /// </summary>
        public static T Row<T>(IntPtr row, int at) where T : global::UnityEngine.ScriptableObject
        {
            var host = IdentityHost.Current;
            if (host == null) return null;
            var assets = IdentityRows<T>.Of(host);
            var number = (ulong)Integer(row, at);
            return number < (ulong)assets.Length ? assets[number] : null;
        }

        /// <summary>
        /// A player, by its place in the match at `at` (its offset, its width above) in a row: the player PurrNet has
        /// there, as the match's world has it this frame. PurrNet's default, its server, for none.
        /// </summary>
        public static PlayerID Player(IntPtr row, int at)
        {
            var host = IdentityHost.Current;
            return host == null ? default : host.Player((uint)Integer(row, at));
        }

        /// <summary>
        /// The place in the match of a player PurrNet has, for a command or the [Local] fields being written: 0,
        /// none, for PurrNet's server and for a player the match hasn't.
        /// </summary>
        public static long PlaceOf(PlayerID player)
        {
            var host = IdentityHost.Current;
            return host == null ? 0 : host.Place(player);
        }

        /// <summary>
        /// The number of the data type's row the build baked `asset` as, for a command or the [Local] fields being
        /// written: 0, none, for null, and for an asset the build has no row of (one made while the game runs, or one
        /// outside the project's Assets folder), which is said once.
        /// </summary>
        public static long RowOf<T>(T asset) where T : global::UnityEngine.ScriptableObject
        {
            if (asset == null) return 0;
            var host = IdentityHost.Current;
            if (host == null) return 0;
            if (IdentityRows<T>.Number(host, asset, out var number)) return number;
            if (!IdentityRows<T>.SaidUnknown)
                host.Say($"Purr: {asset.name} is no {typeof(T).Name} asset the game was built with (one made while the game runs, or one outside the project's Assets folder), so the simulation was handed none in its place: hand it one of the project's {typeof(T).Name} assets, each of which the build bakes as a row", asset);
            IdentityRows<T>.SaidUnknown = true;
            return 0;
        }

        /// <summary>
        /// A list field's elements this frame, at `at` (its offset, each element's bytes above) in a row: where they
        /// are, how many, and how far apart.
        /// </summary>
        public static IntPtr Elements(IntPtr row, int at, out int count, out int stride)
        {
            stride = at >> 24;
            count = 0;
            var host = IdentityHost.Current;
            return host == null ? IntPtr.Zero : host.List(Marshal.ReadInt32(row, at & 0xFFFFFF), stride, out count);
        }

        /// <summary>
        /// A list field of plain values (numbers, bools, vectors, an Entity, an enum as wide as the game has it)
        /// taken from the frame's packet whole, `size` being an element's bytes in C#: left as it is where it holds
        /// the frame's elements already, and written over in one move where it doesn't. False, with the list
        /// untouched, where it can't be: the game has the elements in another width, the list has no room for
        /// them, or no game runs. The fill then stores each element, as it does a list of references.
        /// </summary>
        public static bool Stored(object list, IntPtr row, int at, int size)
        {
            var host = IdentityHost.Current;
            return host != null && at >> 24 == size && host.Store(list, Marshal.ReadInt32(row, at & 0xFFFFFF), size);
        }

        /// <summary>
        /// GetComponent of a simulated class: the object's own, where its entity has the component this frame, and
        /// null where it has not (one it lost stays on the object, disabled).
        /// </summary>
        public static T Get<T>(global::UnityEngine.Component from) where T : SimulatedIdentity
        {
            if (from is SimulatedIdentity self && self.beside != null) return Beside<T>(self.beside);
            return Present(from.GetComponent<T>());
        }

        public static T Get<T>(global::UnityEngine.GameObject from) where T : SimulatedIdentity => Present(from.GetComponent<T>());

        /// <summary>
        /// The object's own PurrRigidbody, PurrRigidbody2D or PurrAnimator, handed to a [View] or an [On<T>, Local] of a
        /// class on it: found once and kept on the class, null where the object has none (the call is then skipped).
        /// </summary>
        public static T Own<T>(SimulatedIdentity one) where T : global::UnityEngine.Component
        {
            var owns = one.owns;
            if (owns != null)
                for (var i = 0; i < owns.Length; i++)
                    if (owns[i] is T kept && kept != null)
                        return kept;
            var found = one.GetComponent<T>();
            if (found == null) return null;
            var grown = new global::UnityEngine.Component[owns == null ? 1 : owns.Length + 1];
            if (owns != null) Array.Copy(owns, grown, owns.Length);
            grown[grown.Length - 1] = found;
            one.owns = grown;
            return found;
        }

        public static bool TryGet<T>(global::UnityEngine.Component from, out T found) where T : SimulatedIdentity
        {
            found = Get<T>(from);
            return !ReferenceEquals(found, null);
        }

        public static bool TryGet<T>(global::UnityEngine.GameObject from, out T found) where T : SimulatedIdentity
        {
            found = Get<T>(from);
            return !ReferenceEquals(found, null);
        }

        /// <summary>
        /// GetComponent of an interface of the game's simulated classes: the class on the object that implements it,
        /// where its entity has the class this frame, and null where it has not.
        /// </summary>
        public static T GetThrough<T>(global::UnityEngine.Component from) where T : class
        {
            if (from is SimulatedIdentity self && self.beside != null) return Implementer<T>(self.beside);
            return Implementing(from.GetComponent<T>());
        }

        public static T GetThrough<T>(global::UnityEngine.GameObject from) where T : class => Implementing(from.GetComponent<T>());

        public static bool TryGetThrough<T>(global::UnityEngine.Component from, out T found) where T : class
        {
            found = GetThrough<T>(from);
            return !ReferenceEquals(found, null);
        }

        public static bool TryGetThrough<T>(global::UnityEngine.GameObject from, out T found) where T : class
        {
            found = GetThrough<T>(from);
            return !ReferenceEquals(found, null);
        }

        /// <summary>
        /// An Entity's GetComponent of a simulated class, in plain C#: the `T` on the GameObject that shows the
        /// entity this frame. Null with no game running, for no entity, for one no GameObject shows, and for one
        /// that hasn't the component.
        /// </summary>
        public static T Get<T>(Entity from) where T : SimulatedIdentity
        {
            var host = IdentityHost.Current;
            if (host == null || from == default) return null;
            var beside = host.Beside(from);
            return beside == null ? null : Beside<T>(beside);
        }

        public static bool TryGet<T>(Entity from, out T found) where T : SimulatedIdentity
        {
            found = Get<T>(from);
            return !ReferenceEquals(found, null);
        }

        /// <summary>
        /// ...of a component that is a struct: its value this frame, and the default where the entity has none.
        /// </summary>
        public static T Read<T>(Entity from) where T : struct
        {
            var value = default(T);
            IdentityHost.Current?.Find(from, ref value);
            return value;
        }

        public static bool TryRead<T>(Entity from, out T found) where T : struct
        {
            found = default;
            var host = IdentityHost.Current;
            return host != null && host.Find(from, ref found);
        }

        /// <summary>An Entity's HasComponent, in plain C#: whether it has the component this frame.</summary>
        public static bool Has<T>(Entity from)
        {
            var host = IdentityHost.Current;
            if (host == null || from == default) return false;
            return IdentityHost.Has<T>(host, from);
        }

        static T Beside<T>(SimulatedIdentity[] all) where T : SimulatedIdentity
        {
            for (var i = 0; i < all.Length; i++)
            {
                if (all[i] is T found) return Present(found);
            }
            return null;
        }

        // ...of an interface: the first class that implements it, as the bake lets an object have one
        static T Implementer<T>(SimulatedIdentity[] all) where T : class
        {
            for (var i = 0; i < all.Length; i++)
            {
                if (all[i] is T found) return ReferenceEquals(Present(all[i]), null) ? null : found;
            }
            return null;
        }

        // Unity's own null for one that is destroyed, and none for one its entity lost
        static T Present<T>(T found) where T : SimulatedIdentity => found != null && !found.lost ? found : null;

        // ...of what Unity's GetComponent of an interface found: a simulated class is as Present has it
        static T Implementing<T>(T found) where T : class => found is SimulatedIdentity one && ReferenceEquals(Present(one), null) ? null : found;

        /// <summary>
        /// Plain C# wrote the [Local] field numbered `field` of `one`: the runtime writes it into the simulation's
        /// local fields before the next frame's views run, or once the object shows an entity.
        /// </summary>
        public static void Wrote(SimulatedIdentity one, int field)
        {
            if (one.wrote == 0)
            {
                // With no game to send them to and nothing taking them (a script that runs in the editor outside
                // Play), the list is started over rather than kept growing
                if (Pending.Count >= 4096 && IdentityHost.Current == null) Forget();
                Pending.Add(one);
            }
            one.wrote |= 1ul << field;
        }

        // Nothing written is waiting to be sent: as Play starts, and as a game stops
        internal static void Forget()
        {
            for (var i = 0; i < Pending.Count; i++) Pending[i].wrote = 0;
            Pending.Clear();
        }

        /// <summary>An enum's value into the local fields being written, in the schema's own width.</summary>
        public static void Whole(IntPtr bytes, int at, long number)
        {
            var offset = at & 0xFFFFFF;
            switch (at >> 24)
            {
            case 1: Marshal.WriteByte(bytes, offset, (byte)number); break;
            case 2: Marshal.WriteInt16(bytes, offset, (short)number); break;
            case 4: Marshal.WriteInt32(bytes, offset, (int)number); break;
            default: Marshal.WriteInt64(bytes, offset, number); break;
            }
        }

        /// <summary>A text into the local fields being written.</summary>
        public static void Hold(IntPtr bytes, int at, string text)
        {
            var host = IdentityHost.Current;
            if (host != null) Marshal.WriteInt32(bytes, at, host.LocalHold(text));
        }

        /// <summary>A reference into the local fields being written: the entity its object shows, none for null.</summary>
        public static void Name(IntPtr bytes, int at, SimulatedIdentity named)
        {
            var entity = ReferenceEquals(named, null) ? default : named.shown;
            Marshal.WriteInt64(bytes, at, (long)entity.birth);
            Marshal.WriteInt64(bytes, at + 8, (long)entity.lineage);
        }

        /// <summary>
        /// Begins a [Command] method's call on an identity: true where it can be sent, with `Bytes` where its value
        /// goes. False, saying why once, with no game running, for a command the running game hasn't, or on an object
        /// that shows no entity.
        /// </summary>
        public static bool Begin(IdentityCommand command, SimulatedIdentity to)
        {
            if (!Begin(command)) return false;
            if (to.shown != default) return true;
            if (!command.SaidNoEntity) command.Host.Say($"Purr: {command.Method} was called on {to.name}, which shows no entity of the match now (before the match has it, after its entity is gone, or on a prefab's asset), so nothing was sent", to);
            command.SaidNoEntity = true;
            return false;
        }

        /// <summary>...and a static one's, sent to the match or to the entity its Send names.</summary>
        public static bool Begin(IdentityCommand command)
        {
            var host = IdentityHost.Current;
            if (host == null)
            {
                if (!command.SaidNoGame) global::UnityEngine.Debug.LogError($"Purr: {command.Method} was called with no game running, so nothing was sent: a command is the match's, in Play");
                command.SaidNoGame = true;
                return false;
            }
            command.SaidNoGame = false;
            if (command.Host != host || command.Generation != host.Generation) Find(command, host);
            if (command.Type < 0) return false;
            command.Bytes = host.Begin(command.Size);
            return command.Bytes != IntPtr.Zero;
        }

        // The command in the running game: its type, and where each value the method takes is in it. One the game has
        // otherwise than C# is sent never, and said once.
        static void Find(IdentityCommand command, IdentityHost host)
        {
            command.Host = host;
            command.Generation = host.Generation;
            command.SaidNoEntity = command.SaidNotTaken = false;
            command.Type = -1;
            var type = host.TypeNamed(command.Name, out command.Size, out var what);
            string why = null;
            if (type < 0 || what != "command") why = $"the running game has no command `{command.Name}`";
            for (var i = 0; why == null && i < command.Fields.Length; i++)
            {
                if (!host.Field(type, command.Fields[i], out var offset, out var size, out var kind, out _, out _, out var purr)) why = $"the running game's `{command.Name}` takes no `{command.Fields[i]}`";
                else if (offset < 0 || size <= 0 || offset + size > command.Size) why = $"`{command.Fields[i]}` is past the command's value in the running game";
                else if (command.Kinds[i] == AsNone) why = $"`{command.Fields[i]}` is a value a call from plain C# can't pass yet (numbers, bools, enums, text, vectors, Entity and the game's ScriptableObject assets are passed)";
                else if (command.Kinds[i] == AsText ? kind != "text" || size != 8
                         : command.Kinds[i] == AsWhole ? (kind != "enum" && kind != "int") || (size != 1 && size != 2 && size != 4 && size != 8)
                         : command.Kinds[i] == AsRow ? kind != "enum" || (size != 1 && size != 2 && size != 4)
                         : command.Kinds[i] == AsPlayer ? purr != "PlayerID" || size != 4
                         : kind == "text" || kind == "list" || kind == "struct" || size != command.Sizes[i])
                    why = $"`{command.Fields[i]}` is {kind} of {size} bytes in the running game, which isn't what C# passes";
                else command.At[i] = command.Kinds[i] == AsWhole || command.Kinds[i] == AsRow || command.Kinds[i] == AsPlayer ? offset | size << 24 : offset;
            }
            if (why == null)
            {
                command.Type = type;
                return;
            }
            host.Say($"Purr: {command.Method} can't be sent: {why}. Build the game again (it is built from the scripts as they compile; see the Console for why it wasn't)", null);
        }

        /// <summary>An enum's value into the command begun, in the schema's own width.</summary>
        public static void Put(IdentityCommand command, int value, long number) => Whole(command.Bytes, command.At[value], number);

        /// <summary>A text into the command begun.</summary>
        public static void Put(IdentityCommand command, int value, string text)
        {
            Marshal.WriteInt32(command.Bytes, command.At[value], command.Host.Hold(text));
        }

        /// <summary>Sends the command begun to the entity `to` shows.</summary>
        public static void Send(IdentityCommand command, SimulatedIdentity to) => Send(command, to.shown);

        /// <summary>...or to an entity, none being the match.</summary>
        public static void Send(IdentityCommand command, Entity to)
        {
            if (command.Host.Send(command.Type, to, command.Size) || command.SaidNotTaken) return;
            command.SaidNotTaken = true;
            command.Host.Say($"Purr: the game didn't take {command.Method}: a command is sent in a match, once this machine is in it, and only so many wait to be sent at a time (32 of a channel, of which a tick takes 16)", null);
        }
    }
}
