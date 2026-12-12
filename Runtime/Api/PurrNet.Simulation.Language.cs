// Purr's language as C#, beside PurrNet.Simulation.cs: queries, the World, results, tasks, parallel loops, commands and the
// attributes that say what code is. The lowering reads these declarations; nothing runs their bodies as game code.

using System;
using System.Collections;
using System.Collections.Generic;

namespace PurrNet.Simulation
{
    // ---- What a method is ----

    [AttributeUsage(AttributeTargets.Method), JetBrains.Annotations.MeansImplicitUse] public sealed class CommandAttribute : Attribute { }

    // The player a command came from: `[Sender] PlayerID sender`.
    [AttributeUsage(AttributeTargets.Parameter)] public sealed class SenderAttribute : Attribute { }

    // A handler's event as the server confirmed it, or a query row's binding from the confirmed world.
    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Parameter | AttributeTargets.Field)] public sealed class VerifiedAttribute : Attribute { }

    // Runs when the named simulated field changes value: takes (), (T newValue), or (T oldValue, T newValue).
    // Combine with [Local] (and optionally [Verified]) to run on this machine instead of in the match.
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class OnChangedAttribute : Attribute
    {
        public string Field { get; }
        public OnChangedAttribute(string field) => Field = field;
    }

    // A query row's binding as the tick started.
    [AttributeUsage(AttributeTargets.Field)] public sealed class PreviousAttribute : Attribute { }

    // Entities a view or handler runs for, by whether this machine's player owns them.
    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Struct)] public sealed class WithOwnershipAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Struct)] public sealed class WithoutOwnershipAttribute : Attribute { }

    // ---- How a component is kept ----

    // A component kept in its entity's row beside a mark that says whether the entity has it: adding and removing it
    // moves no entity, and it makes no combination of its own with the other components an entity can have. Any other
    // component moves its entity to the rows of those that have the same ones, which code that asks for it then goes
    // straight to. For a component many entities gain and lose often, and for one of several that code gives to any
    // entity it is handed (each such doubles the combinations the game is compiled for).
    [AttributeUsage(AttributeTargets.Struct)] public sealed class SparseAttribute : Attribute { }

    // ---- Order ----
    // With none of these, two methods that touch the same things run in the order they are written: the scripts by
    // their path from the project's folder, then a script's methods from top to bottom (SimulateAttribute says how).

    /// <summary>
    /// Landmarks in the tick for <see cref="BeforeAttribute"/> and <see cref="AfterAttribute"/>:
    /// <c>[Simulate, Before(Stages.Tick)]</c> runs before every normal <c>[Simulate]</c> method,
    /// <c>[Simulate, After(Stages.Tick)]</c> runs after every normal <c>[Simulate]</c> method (replaces <c>LateUpdate</c>),
    /// and <c>[Simulate, After(Stages.Physics)]</c> runs after the physics step.
    /// </summary>
    public enum Stages
    {
        /// <summary>Every normal <c>[Simulate]</c> method of the tick.</summary>
        Tick,
        /// <summary>The tick's physics step (3D and/or 2D).</summary>
        Physics,
    }

    /// <summary>
    /// The part of the tick this method runs in, whatever script it is written in and wherever that script is.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class StageAttribute : Attribute
    {
        public StageAttribute(object phase, int offset = 0) { }
    }

    // A declaration by `nameof(...)`, or a phase by its enum member.

    /// <summary>
    /// This method runs before the one named (<c>[Before(nameof(Move))]</c>), whatever script each is written in:
    /// without it, two methods that touch the same things run in the order of their scripts' paths, then as written.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
    public sealed class BeforeAttribute : Attribute
    {
        public BeforeAttribute(object what) { }
    }

    /// <summary>
    /// This method runs after the one named (<c>[After(nameof(Move))]</c>), whatever script each is written in:
    /// without it, two methods that touch the same things run in the order of their scripts' paths, then as written.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
    public sealed class AfterAttribute : Attribute
    {
        public AfterAttribute(object what) { }
    }

    // ---- Fields and declarations ----

    // An input's field in absolute terms, and a field views don't blend.
    [AttributeUsage(AttributeTargets.Field)] public sealed class AbsoluteAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Field)] public sealed class SnapAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Parameter)]
    public sealed class ClampAttribute : Attribute
    {
        public ClampAttribute(float min, float max) { }
    }

    // UnityEngine has a MinAttribute too: Purr's is `using PurrNet.Simulation.Builtins;`'s, with the other names both have
    namespace Builtins
    {
        [AttributeUsage(AttributeTargets.Field | AttributeTargets.Parameter)]
        public sealed class MinAttribute : Attribute
        {
            public MinAttribute(float min) { }
        }
    }

    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Parameter)]
    public sealed class MaxAttribute : Attribute
    {
        public MaxAttribute(float max) { }
    }

    [AttributeUsage(AttributeTargets.Field)] public sealed class RotationAttribute : Attribute { }

    // A fixed-size array field: `[Length(8)] public int[] lanes` is Purr's `int[8] lanes`.
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class LengthAttribute : Attribute
    {
        public LengthAttribute(int length) { }
    }

    // A command's ordering: its own channel, or none.
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class ChannelAttribute : Attribute
    {
        public ChannelAttribute(object channel) { }
    }

    [AttributeUsage(AttributeTargets.Method)] public sealed class UnorderedAttribute : Attribute { }

    // An extern function's C name, when it differs: or DllImport's EntryPoint.
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class NativeNameAttribute : Attribute
    {
        public NativeNameAttribute(string name) { }
    }

    // A model contract's field by its exact source name (`[Name("Right Hand")] public Bone hand;`), or an Animation
    // asset's clip in a file of several (`[Name("Root|Run")]`).
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class NameAttribute : Attribute
    {
        public NameAttribute(string name) { }
    }

    // `asset Grid2<Color> hero = "art/hero.png";` is `[Asset("art/hero.png")] public static readonly Grid2<Color> hero;`.
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class AssetAttribute : Attribute
    {
        public AssetAttribute(string path) { }
    }

    // ---- Queries ----

    // A query's row: its fields are the bindings, `entity` the row's handle; filters go on the struct.
    public interface IRow { }

    public struct Query<TRow> : IEnumerable<TRow> where TRow : struct, IRow
    {
        // `indexed foreach`: the loop promises to be indexed.
        public Query<TRow> Indexed() => this;

        // A row by ref, `foreach (ref var f in fighters)`: in local code, what the loop writes of a row's local
        // fields is written (Purr's `mut` binding)
        public Enumerator GetEnumerator() => default;
        IEnumerator<TRow> IEnumerable<TRow>.GetEnumerator() => throw new InvalidOperationException("Queries run as Purr");
        IEnumerator IEnumerable.GetEnumerator() => throw new InvalidOperationException("Queries run as Purr");

        public struct Enumerator
        {
            readonly TRow[] row;

            Enumerator(TRow[] row) => this.row = row;

            public ref TRow Current => ref row[0];
            public bool MoveNext() => throw new InvalidOperationException("Queries run as Purr");
        }
    }

    // Something that jumps, for views: `entity.Snap()`, `board.Snap()` (a singleton), `f.since.Snap()` (one field).
    // Not named Snapping, which UnityEngine has: a script with both usings would find two
    public static class SnapOperations
    {
        public static void Snap(this Entity entity) { }
        public static void Snap<T>(this ref T value) where T : struct { }
    }

    // An input's bool against the previous tick, in match code: `input.jump.Down()` is Purr's `input.jump.down`.
    public static class InputEdges
    {
        public static bool Down(this bool held) => false;
        public static bool Up(this bool held) => false;
    }

    public static class EntityOperations
    {
        public static void Add<T>(this Entity entity, T component) where T : IComponent { }
        public static void Remove<T>(this Entity entity) where T : IComponent { }
        public static void Add<T>(this LocalEntity entity, T component) where T : IComponent { }
        public static void Remove<T>(this LocalEntity entity) where T : IComponent { }
    }

    // `local Spawn(...)`: this machine's own entities.
    public static class Local
    {
        public static LocalEntity Spawn<T1>(T1 a) where T1 : IComponent => default;
        public static LocalEntity Spawn<T1, T2>(T1 a, T2 b) where T1 : IComponent where T2 : IComponent => default;
        public static LocalEntity Spawn<T1, T2, T3>(T1 a, T2 b, T3 c)
            where T1 : IComponent where T2 : IComponent where T3 : IComponent => default;
        public static LocalEntity Spawn<T1, T2, T3, T4>(T1 a, T2 b, T3 c, T4 d)
            where T1 : IComponent where T2 : IComponent where T3 : IComponent where T4 : IComponent => default;
        public static LocalEntity Spawn<T1, T2, T3, T4, T5>(T1 a, T2 b, T3 c, T4 d, T5 e)
            where T1 : IComponent where T2 : IComponent where T3 : IComponent where T4 : IComponent where T5 : IComponent => default;
        public static LocalEntity Spawn<T1, T2, T3, T4, T5, T6>(T1 a, T2 b, T3 c, T4 d, T5 e, T6 f)
            where T1 : IComponent where T2 : IComponent where T3 : IComponent where T4 : IComponent where T5 : IComponent where T6 : IComponent => default;
        public static LocalEntity Spawn<T1, T2, T3, T4, T5, T6, T7>(T1 a, T2 b, T3 c, T4 d, T5 e, T6 f, T7 g)
            where T1 : IComponent where T2 : IComponent where T3 : IComponent where T4 : IComponent where T5 : IComponent where T6 : IComponent where T7 : IComponent => default;
        public static LocalEntity Spawn<T1, T2, T3, T4, T5, T6, T7, T8>(T1 a, T2 b, T3 c, T4 d, T5 e, T6 f, T7 g, T8 h)
            where T1 : IComponent where T2 : IComponent where T3 : IComponent where T4 : IComponent where T5 : IComponent where T6 : IComponent where T7 : IComponent where T8 : IComponent => default;
    }

    // ---- Parallel loops ----

    // A parallel loop step that mutates a row by ref (e.g. [Local] fields in a [View, Native] query)
    public delegate void RefAction<T>(ref T value);

    public static class Parallel
    {
        // `parallel (var f in fighters) { ... }`
        public static void ForEach<TRow>(Query<TRow> rows, Action<TRow> step) where TRow : struct, IRow { }
        public static void ForEach<TRow>(Query<TRow> rows, RefAction<TRow> step) where TRow : struct, IRow { }

        // `parallel (var i in items by 2 offset o) { ... }`: an element's index
        public static void For<T>(List<T> items, Action<int> step, int by = 1, int offset = 0) { }

        // `parallel (var at in cells by int2(1, 2) offset int2(0, 1)) { ... }`: a cell's place
        public static void For<T>(Grid2<T> cells, Action<Unity.Mathematics.int2> step, Unity.Mathematics.int2 by = default, Unity.Mathematics.int2 offset = default) where T : struct { }
        public static void For<T>(Grid3<T> cells, Action<Unity.Mathematics.int3> step, Unity.Mathematics.int3 by = default, Unity.Mathematics.int3 offset = default) where T : struct { }
    }

    // Parallel loops as a foreach, whose body can change `ref` parameters as a lambda's can't
    public static class ParallelLoops
    {
        // `foreach (var f in fighters.Parallel())` or `foreach (ref var f in fighters.Parallel())` is `parallel (var f in fighters)`
        public static Query<TRow> Parallel<TRow>(this Query<TRow> rows) where TRow : struct, IRow => throw PlainCSharp.Simulated("Query<TRow>.Parallel");
        // `foreach (var i in items.Parallel(by: 2, offset: o))`: an element's index
        public static IEnumerable<int> Parallel<T>(this List<T> items, int by = 1, int offset = 0) => throw PlainCSharp.Simulated("List<T>.Parallel");
        // `foreach (var at in cells.Parallel(by: new int2(1, 2)))`: a cell's place
        public static IEnumerable<Unity.Mathematics.int2> Parallel<T>(this Grid2<T> cells, Unity.Mathematics.int2 by = default, Unity.Mathematics.int2 offset = default) where T : struct => throw PlainCSharp.Simulated("Grid2<T>.Parallel");
        public static IEnumerable<Unity.Mathematics.int3> Parallel<T>(this Grid3<T> cells, Unity.Mathematics.int3 by = default, Unity.Mathematics.int3 offset = default) where T : struct => throw PlainCSharp.Simulated("Grid3<T>.Parallel");
        // `indexed foreach` over a list
        public static List<T> Indexed<T>(this List<T> items) => items;
    }

    // ---- Meshes ----

    public partial struct Mesh<V>
    {
        // A mesh asset's vertices and triangles, to read on the CPU
        public List<V> vertices => throw PlainCSharp.Simulated("Mesh<V>.vertices");
        public List<int> indices => throw PlainCSharp.Simulated("Mesh<V>.indices");
    }

    // ---- Commands: what the generated PurrCommands hands out ----

    // Where a command called from plain C# goes. Lowered code never runs this: Purr calls the command itself.
    // The Unity integration sets `Sink` to submit to the running match.
    public static class Commands
    {
        public static Action<string, Entity?, object[]> Sink;

        public static void Submit(string command, Entity? entity, object[] values)
        {
            if (Sink == null)
                throw new InvalidOperationException($"No match to submit `{command}` to");
            Sink(command, entity, values);
        }
    }

    // Purr's Color(float3 rgb, float a), which UnityEngine's Color has no constructor for: `Colors.Of(rgb, 1)`
    public static class Colors
    {
        public static UnityEngine.Color Of(Unity.Mathematics.float3 rgb, float a) => new UnityEngine.Color(rgb.x, rgb.y, rgb.z, a);
    }

    // ---- Results: `fails`, `try`, `??`, `is`, `!` ----

    public readonly struct Failure<E>
    {
        public readonly E error;
        public Failure(E error) => this.error = error;
    }

    public static class Results
    {
        // `fail e;` is `return Fail(e);`
        public static Failure<E> Fail<E>(E error) => new Failure<E>(error);
    }

    public readonly struct Result<T, E>
    {
        public static implicit operator Result<T, E>(T value) => default;
        public static implicit operator Result<T, E>(Failure<E> failure) => default;

        public T Try() => throw new InvalidOperationException("Results run as Purr");          // try F()
        public T Or(T fallback) => fallback;                                                   // F() ?? fallback
        public T OrDefault() => default;                                                       // F()!
        public bool TryGet(out T value) { value = default; return false; }                     // F() is T value
        public bool Failed(out E error) { error = default; return false; }                     // F() is E error
        public bool Is(E error) => false;                                                      // F() is E.Member
    }

    public readonly struct Result<E>
    {
        public static implicit operator Result<E>(Failure<E> failure) => default;

        public static Result<E> Ok => default;                                                 // return; in a function that fails

        public void Try() => throw new InvalidOperationException("Results run as Purr");       // try F();
        public void OrDefault() { }                                                            // F()!;
        public bool Succeeded() => false;
        public bool Failed(out E error) { error = default; return false; }
        public bool Is(E error) => false;
    }

    // ---- Tasks: `async` and `await` ----

    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(PurrTaskBuilder))]
    public struct PurrTask
    {
        public PurrTaskAwaiter GetAwaiter() => default;
    }

    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(PurrTaskBuilder<>))]
    public struct PurrTask<T>
    {
        public PurrTaskAwaiter<T> GetAwaiter() => default;
    }

    public struct PurrTaskAwaiter : System.Runtime.CompilerServices.INotifyCompletion
    {
        public bool IsCompleted => true;
        public void GetResult() { }
        public void OnCompleted(Action continuation) { }
    }

    public struct PurrTaskAwaiter<T> : System.Runtime.CompilerServices.INotifyCompletion
    {
        public bool IsCompleted => true;
        public T GetResult() => default;
        public void OnCompleted(Action continuation) { }
    }

    // What the C# compiler needs to accept `async PurrTask`; Purr runs the task, never this.
    public struct PurrTaskBuilder
    {
        public static PurrTaskBuilder Create() => default;
        public PurrTask Task => default;
        public void Start<TStateMachine>(ref TStateMachine stateMachine) where TStateMachine : System.Runtime.CompilerServices.IAsyncStateMachine { }
        public void SetStateMachine(System.Runtime.CompilerServices.IAsyncStateMachine stateMachine) { }
        public void SetResult() { }
        public void SetException(Exception exception) { }
        public void AwaitOnCompleted<TAwaiter, TStateMachine>(ref TAwaiter awaiter, ref TStateMachine stateMachine)
            where TAwaiter : System.Runtime.CompilerServices.INotifyCompletion where TStateMachine : System.Runtime.CompilerServices.IAsyncStateMachine { }
        public void AwaitUnsafeOnCompleted<TAwaiter, TStateMachine>(ref TAwaiter awaiter, ref TStateMachine stateMachine)
            where TAwaiter : System.Runtime.CompilerServices.ICriticalNotifyCompletion where TStateMachine : System.Runtime.CompilerServices.IAsyncStateMachine { }
    }

    public struct PurrTaskBuilder<T>
    {
        public static PurrTaskBuilder<T> Create() => default;
        public PurrTask<T> Task => default;
        public void Start<TStateMachine>(ref TStateMachine stateMachine) where TStateMachine : System.Runtime.CompilerServices.IAsyncStateMachine { }
        public void SetStateMachine(System.Runtime.CompilerServices.IAsyncStateMachine stateMachine) { }
        public void SetResult(T result) { }
        public void SetException(Exception exception) { }
        public void AwaitOnCompleted<TAwaiter, TStateMachine>(ref TAwaiter awaiter, ref TStateMachine stateMachine)
            where TAwaiter : System.Runtime.CompilerServices.INotifyCompletion where TStateMachine : System.Runtime.CompilerServices.IAsyncStateMachine { }
        public void AwaitUnsafeOnCompleted<TAwaiter, TStateMachine>(ref TAwaiter awaiter, ref TStateMachine stateMachine)
            where TAwaiter : System.Runtime.CompilerServices.ICriticalNotifyCompletion where TStateMachine : System.Runtime.CompilerServices.IAsyncStateMachine { }
    }
}
