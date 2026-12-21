// A simulated identity: a component of the simulation and the code that runs for the entities that have it, written
// as a Unity developer writes a MonoBehaviour. It is only a spelling: each method the simulation calls ([Simulate],
// [On<T>], [View], [Command]) lowers to the Purr system, handler, view or command a static method would have been, and
// nothing here runs as C# in lowered code. What Unity's own Component gives (GetComponent<T>(), TryGetComponent,
// transform, gameObject, Destroy) is read by the lowering the same way: notes/csharp-front-end.md, Simulated identities.

using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace PurrNet.Cheetah
{
    public abstract partial class SimulatedIdentity : MonoBehaviour, IComponent
    {
        // What a call here says outside lowered code, until Unity's side of an identity is built: plain C# (Update and
        // Unity's other messages) reads an identity's fields, and asks the simulation for changes through a [Command]
        internal static InvalidOperationException Simulated(string what) =>
            new InvalidOperationException($"{what} only works in [Simulate], [On<T>], [View] and [Command] methods");

        /// <summary>The entity this object shows, or none if it shows none.</summary>
        public Entity entity => shown;

        /// <summary>The player who owns this entity, or <c>default</c> if nobody does.</summary>
        public PlayerID owner => IdentityHost.OwnerOf(this);

        /// <summary>
        /// Whether this machine's player owns this entity. Can't be used in simulated code, because it differs between
        /// machines.
        /// </summary>
        public bool isOwner => IdentityHost.IsOwnerOf(this);

        /// <summary>
        /// Makes <paramref name="player"/> the owner of this entity at the end of the tick, or at once if you just
        /// spawned it.
        /// </summary>
        public void GiveOwnership(PlayerID player) => throw Simulated("GiveOwnership");

        /// <summary>Removes this entity's owner at the end of the tick.</summary>
        public void RemoveOwnership() => throw Simulated("RemoveOwnership");

        /// <summary>
        /// Whether the entity has the component. Start a simulated method with <c>if (!HasComponent&lt;T&gt;())
        /// return;</c> to run it only for entities that have it.
        /// </summary>
        public bool HasComponent<T>() => IdentityHost.Has<T>(this);

        /// <summary>
        /// Adds the component with default values at the end of the tick. If the entity already has it, its values are
        /// reset.
        /// </summary>
        public T AddComponent<T>() => throw Simulated("AddComponent");

        /// <summary>Adds the component with these values at the end of the tick.</summary>
        public void AddComponent<T>(T component) where T : IComponent => throw Simulated("AddComponent");

        /// <summary>Removes the component at the end of the tick. Does nothing if the entity doesn't have it.</summary>
        public void RemoveComponent<T>() => throw Simulated("RemoveComponent");

        /// <summary>
        /// Destroys an entity at the end of the tick. <c>Destroy(this)</c> removes only this component, as in Unity.
        /// </summary>
        public static void Destroy(Entity entity) => throw Simulated("Destroy");

        /// <summary>
        /// Sends an event to this entity, handled at the end of the tick. To send it to the whole match, use
        /// <c>Match.Send(value)</c>.
        /// </summary>
        public void Send<T>(T value) where T : struct, IEvent => throw Simulated("Send");

        /// <summary>
        /// Runs plain C# once on each machine from simulated code, like <c>View(() => hitSound.Play());</c>. It can use
        /// Unity's objects but can't change the match. It runs as predicted and isn't undone if the prediction was
        /// wrong.
        /// </summary>
        protected void View(Action view) => view?.Invoke();

        /// <summary>
        /// Same as <c>View(() => ...)</c>, but with <c>verified: true</c> it waits until the server confirms the tick.
        /// </summary>
        protected void View(bool verified, Action view) => view?.Invoke();

        /// <summary>
        /// Every entity with <typeparamref name="T"/>, for a <c>foreach</c>: <c>foreach (var enemy in
        /// FindAll&lt;Enemy&gt;())</c>. Add <c>.Parallel()</c> to run the loop on several threads. In plain C# it finds
        /// this frame's component structs, read-only.
        /// </summary>
        protected static Found<T> FindAll<T>() => Match.FindAll<T>();

        /// <summary>
        /// Spawns an entity with these components at the end of the tick: <c>Spawn(new Body { radius = 2 }, new
        /// Ball())</c>.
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
        protected static Entity Spawn<T1>(T1 a, Chunk inChunk) where T1 : IComponent => Match.Spawn(a, inChunk);
        protected static Entity Spawn<T1, T2>(T1 a, T2 b, Chunk inChunk) where T1 : IComponent where T2 : IComponent => Match.Spawn(a, b, inChunk);
        protected static Entity Spawn<T1, T2, T3>(T1 a, T2 b, T3 c, Chunk inChunk)
            where T1 : IComponent where T2 : IComponent where T3 : IComponent => Match.Spawn(a, b, c, inChunk);
        protected static Entity Spawn<T1, T2, T3, T4>(T1 a, T2 b, T3 c, T4 d, Chunk inChunk)
            where T1 : IComponent where T2 : IComponent where T3 : IComponent where T4 : IComponent => Match.Spawn(a, b, c, d, inChunk);
        protected static Entity Spawn(GameObject prefab, Vector3 position, Chunk inChunk) => default;
        protected static Entity Spawn(GameObject prefab, Vector3 position, Quaternion rotation, Chunk inChunk) => default;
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

        public delegate void ReadAction(ReadOnlySpan<T> rows);

        /// <summary>Visit this frame's rows once. Finish reading them before returning, including any jobs.</summary>
        public void Read(ReadAction visit)
        {
            if (visit == null) throw new ArgumentNullException(nameof(visit));
            if (reader == null) visit(ReadOnlySpan<T>.Empty);
            else reader.Read(frame, count, visit);
        }

        /// <summary>Copy into the first Count elements. Pass a slice to start at an offset.</summary>
        public int CopyTo(Span<T> destination)
        {
            CheckLength(destination.Length);
            reader?.Copy(frame, count, destination);
            return count;
        }

        public int CopyTo<U>(U[] destination, Func<T, U> select) => CopyTo(destination.AsSpan(), select);

        /// <summary>Project into caller-owned storage in row order. Returns the number of elements written.</summary>
        public int CopyTo<U>(Span<U> destination, Func<T, U> select)
        {
            if (select == null) throw new ArgumentNullException(nameof(select));
            CheckLength(destination.Length);
            reader?.Project(frame, count, destination, select);
            return count;
        }

        void CheckLength(int length)
        {
            if (length < count) throw new ArgumentException($"FindAll<{typeof(T).Name}>().CopyTo needs room for {count} rows. Pass a larger destination.", "destination");
        }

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

    // The weaver records the exact delegate for a simple field load at its construction.
    // In particular a conditional choice of selectors must still honor the one actually passed.
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public static class FoundFields
    {
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Delegate, string> Fields = new System.Runtime.CompilerServices.ConditionalWeakTable<Delegate, string>();
        public static void Register(Delegate selector, string field) => Fields.Add(selector, field);
        internal static string Field(Delegate selector) => Fields.TryGetValue(selector, out var field) ? field : null;
    }

    // What reads a Found's rows in plain C#: the package's runtime's (PurrNet.Cheetah.Unity.PurrFound), made once a
    // type. This assembly doesn't know the runtime, which sets Rows as a program starts.
    internal abstract class FoundReader<T>
    {
        internal abstract T Row(int i, int frame);
        internal abstract Entity EntityAt(int i, int frame);
        internal abstract void Read(int frame, int count, Found<T>.ReadAction visit);
        internal abstract void Copy(int frame, int count, Span<T> destination);
        internal abstract void Project<U>(int frame, int count, Span<U> destination, Func<T, U> select);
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
                    $"FindAll<{typeof(T).Name}>() only works in simulated code ([Simulate], [On<T>], a static [View, Native]). " +
                    $"In plain C#, use FindObjectsByType<{typeof(T).Name}>(FindObjectsSortMode.None).");
            }
            if (!typeof(T).IsValueType || !typeof(IComponent).IsAssignableFrom(typeof(T)))
            {
                throw new InvalidOperationException(
                    $"FindAll<{typeof(T).Name}>() needs a component. {typeof(T).Name} must be a struct that implements IComponent.");
            }
            return ViewRows<T>();
        }

        // A woven static view can also iterate the entities of a body or animator. It reads
        // only the handles, never a row as a Unity object. Public FindAll still requires a struct.
        internal static Found<T> ViewRows<T>()
        {
            var rows = Rows;
            if (rows == null) return default;
            var reader = rows.Find<T>(out var count, out var frame);
            return new Found<T>(reader, count, frame);
        }
    }

    // A reference to another entity, by one of its identities (a field `public Health target;`, a local, a row of
    // FindAll), and an `Entity` as what a GameObject is to Unity: the lowering reads these as it reads Unity's own
    // GetComponent<T>() on a reference.
    public static partial class Identities
    {
        /// <summary>
        /// This reference as it was at the start of the tick. Reading it doesn't wait for other methods of the tick.
        /// </summary>
        public static T Previous<T>(this T identity) where T : SimulatedIdentity => throw SimulatedIdentity.Simulated("Previous");

        /// <summary>
        /// A reference to the entity's component: <c>hit.attacker.GetComponent&lt;Health&gt;().value -= 1</c>.
        /// </summary>
        public static T GetComponent<T>(this Entity entity) where T : IComponent => throw SimulatedIdentity.Simulated("GetComponent");

        /// <summary>
        /// Whether the entity has the component, with a reference to it in <paramref name="component"/>.
        /// </summary>
        public static bool TryGetComponent<T>(this Entity entity, out T component) where T : IComponent => throw SimulatedIdentity.Simulated("TryGetComponent");

        /// <summary>Whether the entity has the component.</summary>
        public static bool HasComponent<T>(this Entity entity) where T : IComponent => throw SimulatedIdentity.Simulated("HasComponent");
    }
}
