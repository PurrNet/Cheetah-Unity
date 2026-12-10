// A simulated identity: a component of the simulation and the code that runs for the entities that have it, written
// as a Unity developer writes a MonoBehaviour. It is only a spelling: each method the simulation calls ([Simulate],
// [On], [View], [Command]) lowers to the Purr system, handler, view or command a static method would have been, and
// nothing here runs as C# in lowered code. What Unity's own Component gives (GetComponent<T>(), TryGetComponent,
// transform, gameObject, Destroy) is read by the lowering the same way: notes/csharp-front-end.md, Simulated identities.

using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace PurrNet.Simulation
{
    public abstract partial class SimulatedIdentity : MonoBehaviour, IComponent
    {
        // What a call here says outside lowered code, until Unity's side of an identity is built: plain C# (Update and
        // Unity's other messages) reads an identity's fields, and asks the simulation for changes through a [Command]
        internal static InvalidOperationException Simulated(string what) =>
            new InvalidOperationException($"{what} is the simulation's: it runs in a [Simulate], [On], [View] or [Command] method, as Purr");

        /// <summary>
        /// The entity this identity is on: Purr's <c>this</c>. In plain C# (Update and Unity's other messages) it is
        /// the entity this object shows, and none while it shows none (PurrNet.Simulation.Identity.Host.cs).
        /// </summary>
        public Entity entity => shown;

        /// <summary>
        /// The player who owns this entity, or <c>default</c> when unowned. In simulated code this reads the entity's
        /// <c>Owner</c> component; in plain C# (<c>[View]</c>, <c>[On&lt;T&gt;, Local]</c>, <c>View(() =&gt; ...)</c>,
        /// <c>Update</c>) it reads the match's <c>Owner</c> for the entity this object shows and maps it to PurrNet's
        /// <c>PlayerID</c>.
        /// </summary>
        public PlayerID owner => IdentityHost.OwnerOf(this);

        /// <summary>
        /// Whether this machine's local player owns this entity. Plain C# only (<c>[View]</c>,
        /// <c>[On&lt;T&gt;, Local]</c>, <c>View(() =&gt; ...)</c>, <c>Update</c>): refused in simulated code because
        /// simulated code runs identically on every machine.
        /// </summary>
        public bool isOwner => IdentityHost.IsOwnerOf(this);

        /// <summary>
        /// Gives ownership of this entity to <paramref name="player"/> (attaches or updates its <c>Owner</c> component).
        /// Right after <c>Instantiate</c> or <c>Spawn</c>, this attaches <c>Owner</c> as part of spawning the entity;
        /// on an existing entity, it applies at the end of the tick.
        /// </summary>
        public void GiveOwnership(PlayerID player) => throw Simulated("GiveOwnership");

        /// <summary>Removes ownership of this entity (removes its <c>Owner</c> component at the end of the tick).</summary>
        public void RemoveOwnership() => throw Simulated("RemoveOwnership");

        /// <summary>
        /// Whether the entity has the component. At the top of a method the simulation calls,
        /// <c>if (!HasComponent&lt;T&gt;()) return;</c> is the method's filter: it runs for the entities that have one.
        /// In plain C# it is asked of the entity this object shows, this frame: false while it shows none.
        /// </summary>
        public bool HasComponent<T>() => IdentityHost.Has<T>(this);

        /// <summary>
        /// Gives the entity the component, with its default values, at the end of the tick. One it has already gets
        /// those values. To give it values, <c>AddComponent(new Poisoned { ticks = 3 })</c>.
        /// </summary>
        public T AddComponent<T>() => throw Simulated("AddComponent");

        /// <summary>Gives the entity the component with these values, at the end of the tick.</summary>
        public void AddComponent<T>(T component) where T : IComponent => throw Simulated("AddComponent");

        /// <summary>Takes the component off the entity, at the end of the tick. Nothing happens where it has none.</summary>
        public void RemoveComponent<T>() => throw Simulated("RemoveComponent");

        /// <summary>
        /// Destroys an entity at the end of the tick. <c>Destroy(gameObject)</c> is this entity's too, and
        /// <c>Destroy(this)</c> takes this component off it, as in Unity.
        /// </summary>
        public static void Destroy(Entity entity) => throw Simulated("Destroy");

        /// <summary>
        /// The clock, as an identity's code names it: in a method the simulation calls, <c>Time.deltaTime</c> (and
        /// <c>Time.fixedDeltaTime</c>, <c>Time.dt</c>) is the tick's length and <c>Time.time</c> (<c>Time.t</c>) the
        /// tick's time, the same on every machine, with no parameter; in a [View], <c>Time.deltaTime</c> is the
        /// frame's. In plain C# (Update and Unity's other messages) these are Unity's own. Declared here so the name
        /// means this inside an identity whatever the file's usings are; Purr's own singleton is <c>PurrNet.Simulation.Builtins.Time</c>.
        /// </summary>
        protected static class Time
        {
            public static float deltaTime => UnityEngine.Time.deltaTime;
            public static float fixedDeltaTime => UnityEngine.Time.fixedDeltaTime;
            public static float time => UnityEngine.Time.time;
            public static float fixedTime => UnityEngine.Time.fixedTime;
            public static float unscaledDeltaTime => UnityEngine.Time.unscaledDeltaTime;
            public static float unscaledTime => UnityEngine.Time.unscaledTime;
            public static float realtimeSinceStartup => UnityEngine.Time.realtimeSinceStartup;
            public static int frameCount => UnityEngine.Time.frameCount;
            public static float timeScale { get => UnityEngine.Time.timeScale; set => UnityEngine.Time.timeScale = value; }

            /// <summary>The length of a tick in seconds: Purr's <c>Time.dt</c>.</summary>
            public static float dt => throw Simulated("Time.dt");
            /// <summary>The tick the match is at: Purr's <c>Time.tick</c>.</summary>
            public static int tick => throw Simulated("Time.tick");
            /// <summary>The seconds since the match started: Purr's <c>Time.t</c>.</summary>
            public static float t => throw Simulated("Time.t");
        }

        /// <summary>
        /// Sends an event to this entity, handled at the end of the tick. For a world-wide broadcast to all listeners
        /// in the match, call <c>Match.Send(value)</c>.
        /// </summary>
        public void Send<T>(T value) where T : struct, IEvent => throw Simulated("Send");

        /// <summary>
        /// This machine's lines inside simulated code: <c>View(() => { animator.SetTrigger("Hit"); hitSound.Play(); });</c>.
        /// The lambda reaches Unity's objects and runs as plain C# on each machine, once, after the tick that passed this
        /// line, as predicted (never taken back where the prediction was wrong). What it reads of the simulation is copied
        /// here, at the line; it changes nothing of the simulation. In plain C# it runs at once.
        /// notes/csharp/views.md.
        /// </summary>
        protected void View(Action view) => view?.Invoke();

        /// <summary>
        /// <c>View(verified: true, () => deathScreen.SetActive(true));</c> runs the lambda only once the server confirmed
        /// the tick that passed this line: later, never twice, and never where the prediction was wrong.
        /// <c>verified: false</c> is <c>View(() => ...)</c>.
        /// </summary>
        protected void View(bool verified, Action view) => view?.Invoke();

        /// <summary>
        /// Every entity that has the identity, in a foreach: <c>foreach (var enemy in FindAll&lt;Enemy&gt;())</c> is a
        /// query over <c>Enemy</c>, each row a typed handle whose fields are read and written where they are.
        /// <c>.Parallel()</c> asks for the loop to run on threads (an error where it can't), and <c>.Indexed()</c>
        /// says it must be indexed. For rows of several components, take a <c>Query&lt;Row&gt;</c> parameter.
        /// In plain C#, <c>FindAll&lt;Bullet&gt;()</c> of a component struct is this frame's rows, read-only.
        /// </summary>
        protected static Found<T> FindAll<T>() => Match.FindAll<T>();

        /// <summary>
        /// Makes an entity with these components, at the end of the tick: <c>Spawn(new Body { radius = 2 }, new Ball())</c>.
        /// </summary>
        protected static Entity Spawn<T1>(T1 a) where T1 : IComponent => Match.Spawn(a);
        protected static Entity Spawn<T1, T2>(T1 a, T2 b) where T1 : IComponent where T2 : IComponent => Match.Spawn(a, b);
        protected static Entity Spawn<T1, T2, T3>(T1 a, T2 b, T3 c)
            where T1 : IComponent where T2 : IComponent where T3 : IComponent => Match.Spawn(a, b, c);
        protected static Entity Spawn<T1, T2, T3, T4>(T1 a, T2 b, T3 c, T4 d)
            where T1 : IComponent where T2 : IComponent where T3 : IComponent where T4 : IComponent => Match.Spawn(a, b, c, d);
        protected static Entity Spawn<T1, T2, T3, T4, T5>(T1 a, T2 b, T3 c, T4 d, T5 e)
            where T1 : IComponent where T2 : IComponent where T3 : IComponent where T4 : IComponent where T5 : IComponent => Match.Spawn(a, b, c, d, e);
        protected static Entity Spawn<T1, T2, T3, T4, T5, T6>(T1 a, T2 b, T3 c, T4 d, T5 e, T6 f)
            where T1 : IComponent where T2 : IComponent where T3 : IComponent where T4 : IComponent where T5 : IComponent where T6 : IComponent => Match.Spawn(a, b, c, d, e, f);
        protected static Entity Spawn<T1, T2, T3, T4, T5, T6, T7>(T1 a, T2 b, T3 c, T4 d, T5 e, T6 f, T7 g)
            where T1 : IComponent where T2 : IComponent where T3 : IComponent where T4 : IComponent where T5 : IComponent where T6 : IComponent where T7 : IComponent => Match.Spawn(a, b, c, d, e, f, g);
        protected static Entity Spawn<T1, T2, T3, T4, T5, T6, T7, T8>(T1 a, T2 b, T3 c, T4 d, T5 e, T6 f, T7 g, T8 h)
            where T1 : IComponent where T2 : IComponent where T3 : IComponent where T4 : IComponent where T5 : IComponent where T6 : IComponent where T7 : IComponent where T8 : IComponent => Match.Spawn(a, b, c, d, e, f, g, h);
    }

    // What FindAll<T>() gives: the entities that have a T. In the simulation's code a query, each row a typed handle.
    // In plain C#, for T a component struct, this frame's rows as the frame shows them (a float blended as a view sees
    // it), read-only: Count, this[i], Entity(i) and a foreach, none of which makes anything for the GC. It is good
    // until the next frame: one kept longer throws when read (notes/unity/find-all-plain.md).
    public readonly struct Found<T> : IEnumerable<T>
    {
        readonly FoundReader<T> reader;
        readonly int count;
        readonly int frame;

        internal Found(FoundReader<T> reader, int count, int frame)
        {
            this.reader = reader;
            this.count = count;
            this.frame = frame;
        }

        // `indexed foreach`: the loop promises to be indexed.
        public Found<T> Indexed() => this;

        // `parallel (var enemy in ...)`: the loop must run on threads, an error where its body can't.
        public IEnumerable<T> Parallel() => throw SimulatedIdentity.Simulated("FindAll(...).Parallel()");

        // How many entities have a T this frame
        public int Count => count;

        // The i-th one's T
        public T this[int i] => reader != null ? reader.Row(i, frame) : throw new ArgumentOutOfRangeException(nameof(i));

        // The i-th one's entity
        public Entity Entity(int i) => reader != null ? reader.EntityAt(i, frame) : throw new ArgumentOutOfRangeException(nameof(i));

        public Enumerator GetEnumerator() => new Enumerator(this);
        IEnumerator<T> IEnumerable<T>.GetEnumerator() => GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        // A foreach over a Found: a struct, which makes nothing
        public struct Enumerator : IEnumerator<T>
        {
            readonly Found<T> found;
            int at;

            internal Enumerator(Found<T> found)
            {
                this.found = found;
                at = -1;
            }

            public bool MoveNext() => ++at < found.count;
            public T Current => found[at];
            object IEnumerator.Current => Current;
            public void Reset() => at = -1;
            public void Dispose() { }
        }
    }

    // What reads a Found's rows in plain C#: the package's runtime's (PurrNet.Simulation.Unity.PurrFound), made once a
    // type. This assembly doesn't know the runtime, which sets Rows as a program starts.
    internal abstract class FoundReader<T>
    {
        internal abstract T Row(int i, int frame);
        internal abstract Entity EntityAt(int i, int frame);
    }

    internal abstract class FoundRows
    {
        // Set by the runtime; null outside Unity's Play
        internal static FoundRows Rows;

        // FindAll<T>() in plain C#: how many rows, the frame they are of, and what reads them (null and 0 for none)
        internal abstract FoundReader<T> Find<T>(out int count, out int frame);

        internal static Found<T> Of<T>()
        {
            if (typeof(SimulatedIdentity).IsAssignableFrom(typeof(T)))
            {
                throw new InvalidOperationException(
                    $"FindAll<{typeof(T).Name}>() goes through the simulation's {typeof(T).Name}s in its own code ([Simulate], [On], a static [View, Native]). " +
                    $"In plain C#, the objects that show them are Unity's: FindObjectsByType<{typeof(T).Name}>(FindObjectsSortMode.None), " +
                    $"or keep them in a list as each one's OnEnable runs. FindAll<T>() in plain C# reads a component struct's rows (struct {typeof(T).Name}Data : IComponent).");
            }
            if (!typeof(T).IsValueType || !typeof(IComponent).IsAssignableFrom(typeof(T)))
            {
                throw new InvalidOperationException(
                    $"FindAll<{typeof(T).Name}>() finds the entities that have a component: {typeof(T).Name} is no component (a struct that implements IComponent).");
            }
            var rows = Rows;
            if (rows == null) return default;
            var reader = rows.Find<T>(out var count, out var frame);
            return new Found<T>(reader, count, frame);
        }
    }

    // A reference to another entity, by one of its identities (a field `public Health target;`, a local, a row of
    // FindAll), and an `Entity` as what a GameObject is to Unity: the lowering reads these as it reads Unity's own
    // GetComponent<T>() on a reference.
    public static class Identities
    {
        /// <summary>
        /// The same reference as the tick started: what it reads is the entity's values before any system of this
        /// tick ran, so no system waits over it. <c>target.Previous() == null</c> asks whether it had one then.
        /// </summary>
        public static T Previous<T>(this T identity) where T : SimulatedIdentity => throw SimulatedIdentity.Simulated("Previous");

        /// <summary>The entity's component, as a reference: <c>hit.attacker.GetComponent&lt;Health&gt;().value -= 1</c>.</summary>
        public static T GetComponent<T>(this Entity entity) where T : IComponent => throw SimulatedIdentity.Simulated("GetComponent");

        /// <summary>Whether the entity has the component, and through <c>out</c>, a reference to it.</summary>
        public static bool TryGetComponent<T>(this Entity entity, out T component) where T : IComponent => throw SimulatedIdentity.Simulated("TryGetComponent");

        /// <summary>Whether the entity has the component.</summary>
        public static bool HasComponent<T>(this Entity entity) where T : IComponent => throw SimulatedIdentity.Simulated("HasComponent");
    }
}
