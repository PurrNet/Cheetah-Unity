// Purr as C#: what game code compiles against. The lowering reads these declarations; nothing runs their bodies.

using System;
using UnityEngine;

namespace PurrNet.Simulation
{
    // What a struct is to Purr.
    public interface IComponent { }
    public interface ISingleton { }
    public interface IEvent { }
    public interface IInput { }
    public interface IScene { }

    // What a static method is to Purr.

    /// <summary>
    /// The simulation runs this method every tick: once, or once for each entity that has what it asks for.
    /// <para>
    /// The order between two methods matters only where one changes what the other reads or changes; any others may
    /// run at the same time. Those two run in the order they are written: the scripts by their path from the
    /// project's folder, name by name (<c>Assets/Scripts/Aim.cs</c>, then <c>Assets/Scripts/Enemies/Orc.cs</c>, then
    /// <c>Assets/Scripts/Move.cs</c>: a folder is among the files beside it, by its name), then a script's methods
    /// from its top to its bottom. Upper and lower case are one in a path, so the order is the same on Windows,
    /// macOS and Linux. Moving or renaming a script can therefore change the order: where it matters, say it with
    /// <see cref="BeforeAttribute"/>, <see cref="AfterAttribute"/>, <see cref="BeforeAttribute{T}"/>,
    /// <see cref="AfterAttribute{T}"/> or <see cref="StageAttribute"/>, which hold wherever the script is. Unity's
    /// Script Execution Order takes no part.
    /// </para>
    /// <para>
    /// Inside a simulated class, <c>Match.deltaTime</c> is the tick's length, whatever the frame rate. Name the method
    /// anything other than Unity's own messages (<c>[Simulate] void Move()</c>, <c>[Simulate] void OnTick()</c>):
    /// <c>[Simulate] void Update()</c> is an error that says so (PCS0584). To run before or after every normal tick,
    /// write <c>[Simulate, Before(Stages.Tick)]</c> or <c>[Simulate, After(Stages.Tick)]</c>; after the physics step,
    /// <c>[Simulate, After(Stages.Physics)]</c>; after another class's tick, <c>[Simulate, After&lt;Player&gt;]</c>.
    /// </para>
    /// </summary>
    [AttributeUsage(AttributeTargets.Method), JetBrains.Annotations.MeansImplicitUse] public sealed class SimulateAttribute : Attribute { }

    // Simulate, View, On<T> and Command hand their method to the simulation, which calls it: JetBrains' mark (in Unity's
    // UnityEngine.CoreModule) tells Rider so, so it isn't shown unused; the analyzer's UnusedSuppressor tells Visual Studio's
    // and VS Code's IDE0051 the same.
    /// <summary>
    /// This machine's code, run every frame as plain C# on Unity's main thread, after the frame's match is stored: a
    /// simulated class's <c>[View] void Show()</c> for each of its objects, a static <c>[View] static void Hud(in Score
    /// score)</c> once, after those. It reads the match (the class's fields, the match's singletons it takes), writes
    /// <c>[Local]</c> fields and reaches Unity's objects. With <see cref="NativeAttribute"/> it is compiled with the
    /// simulation instead.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method), JetBrains.Annotations.MeansImplicitUse] public sealed class ViewAttribute : Attribute { }

    /// <summary>
    /// With <c>[View]</c>: the view is compiled with the simulation and runs in its native frame, before any plain
    /// <c>[View]</c> of the frame: a class's for its objects across threads, a static one once, with what the
    /// simulation's views take (its queries, this machine's singletons by <c>ref</c>). It reads the match and writes
    /// <c>[Local]</c> fields, which plain C# reads; it can't reach Unity's objects (a plain <c>[View]</c> can).
    /// </summary>
    [AttributeUsage(AttributeTargets.Method)] public sealed class NativeAttribute : Attribute { }

    /// <summary>Built-in simulation events, handled with <c>[On&lt;Events.Spawned&gt;]</c>.</summary>
    public static partial class Events
    {
        /// <summary>
        /// The object, or this script of it, turned on: as it is spawned on, and each time <c>SetActive(true)</c> turns it
        /// on or <c>enabled = true</c> the script, as Unity's <c>OnEnable</c> runs (<c>[On&lt;Events.Enabled&gt;] void OnEnabled()</c>).
        /// It holds nothing. The simulation keeps no event of this name: the build writes the handler as it writes
        /// <c>OnEnable</c>'s.
        /// </summary>
        public struct Enabled : IEvent { }

        /// <summary>
        /// The object, or this script of it, turned off: each time <c>SetActive(false)</c> turns it off or
        /// <c>enabled = false</c> the script, and as it is destroyed while on, as Unity's <c>OnDisable</c> runs
        /// (<c>[On&lt;Events.Disabled&gt;] void OnDisabled()</c>). It holds nothing, and is written as <c>OnDisable</c>'s handler is.
        /// </summary>
        public struct Disabled : IEvent { }
    }

    // Entity filters of a system, handler or view, of a query's row struct, or of one query parameter
    // (`[With(typeof(Fighter))] Query<Placed> rivals`), added to its row's own.
    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Struct | AttributeTargets.Parameter, AllowMultiple = true)]
    public sealed class WithAttribute : Attribute
    {
        public WithAttribute(Type component) { }

        // A local component's filter: `[With(typeof(Sun), Local = true)]` is `with local Sun`
        public bool Local;
    }

    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Struct | AttributeTargets.Parameter, AllowMultiple = true)]
    public sealed class WithoutAttribute : Attribute
    {
        public WithoutAttribute(Type component) { }

        public bool Local;
    }

    // A field's default: the value it has wherever a value is made without setting it.
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class DefaultAttribute : Attribute
    {
        public DefaultAttribute(float value) { }
        public DefaultAttribute(int value) { }
        public DefaultAttribute(bool value) { }
        public DefaultAttribute(params float[] components) { }
        public DefaultAttribute(string value) { }
        // An enum's member: `[Default(Phase.Playing)]`
        public DefaultAttribute(object member) { }
        // A list's elements: `[Default(new[] { 0, 1, 2 })]`
        public DefaultAttribute(int[] items) { }
        public DefaultAttribute(string[] items) { }
    }

    [AttributeUsage(AttributeTargets.Field)] public sealed class PositionAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Struct | AttributeTargets.Field | AttributeTargets.Method | AttributeTargets.Parameter)] public sealed class LocalAttribute : Attribute { }

    // An entity: laid out as the game's C# and Unity's package have it (two words, the runtime's PurrEntityId), so an
    // entity field of a component reads as it is in Unity. Both zero is none.
    // [Serializable] with nothing Unity saves (it never saves a readonly field): an entity is one of a match that is
    // running, so there is nothing to author or keep in a scene, and what the Inspector sets is a GameObject, a
    // Transform or a script field, which the bake makes the entity. The attribute is what stops Unity 7000's UAC1001
    // ("type 'Entity' is skipped by serialization") at every such field; a field of it adds no line to a prefab's or
    // a scene's file.
    [Serializable]
    public struct Entity : IEquatable<Entity>
    {
        public readonly ulong birth;
        public readonly ulong lineage;

        public Entity(ulong birth, ulong lineage)
        {
            this.birth = birth;
            this.lineage = lineage;
        }

        public void Destroy() { }
        public void Send<T>(T value) where T : struct, IEvent { }

        public static bool operator ==(Entity a, Entity b) => a.birth == b.birth && a.lineage == b.lineage;
        public static bool operator !=(Entity a, Entity b) => !(a == b);
        public bool Equals(Entity other) => this == other;
        public override bool Equals(object other) => other is Entity e && this == e;
        public override int GetHashCode() => unchecked(birth.GetHashCode() * 397 ^ lineage.GetHashCode());
    }

    // An entity of this machine's local world, laid out as Entity is: the local world's handles are a namespace of their
    // own, so one is never an Entity. A script finds the GameObject showing one (a view rule's) by
    // PurrRunner.GameObjectOf. Both zero is none. [Serializable] as Entity is, and for the same reason.
    [Serializable]
    public partial struct LocalEntity : IEquatable<LocalEntity>
    {
        public readonly ulong birth;
        public readonly ulong lineage;

        public LocalEntity(ulong birth, ulong lineage)
        {
            this.birth = birth;
            this.lineage = lineage;
        }

        public static bool operator ==(LocalEntity a, LocalEntity b) => a.birth == b.birth && a.lineage == b.lineage;
        public static bool operator !=(LocalEntity a, LocalEntity b) => !(a == b);
        public bool Equals(LocalEntity other) => this == other;
        public override bool Equals(object other) => other is LocalEntity e && this == e;
        public override int GetHashCode() => unchecked(birth.GetHashCode() * 397 ^ lineage.GetHashCode());
    }

    // A player of a match is PurrNet's own PlayerID (`using PurrNet;`): there is no type for one here. Simulated
    // code holds, compares and keys by one; what it reads of one in plain C# is the player PurrNet has
    // (notes/csharp/players.md).

    // What match code does to the world: `using static PurrNet.Simulation.Match;`. A component is a struct that implements
    // IComponent, or a simulated identity (a class, whose `new` here is the component's value).
    public static class Match
    {
        public static Entity Spawn<T1>(T1 a) where T1 : IComponent => default;
        public static Entity Spawn<T1, T2>(T1 a, T2 b) where T1 : IComponent where T2 : IComponent => default;
        public static Entity Spawn<T1, T2, T3>(T1 a, T2 b, T3 c)
            where T1 : IComponent where T2 : IComponent where T3 : IComponent => default;
        public static Entity Spawn<T1, T2, T3, T4>(T1 a, T2 b, T3 c, T4 d)
            where T1 : IComponent where T2 : IComponent where T3 : IComponent where T4 : IComponent => default;
        public static Entity Spawn<T1, T2, T3, T4, T5>(T1 a, T2 b, T3 c, T4 d, T5 e)
            where T1 : IComponent where T2 : IComponent where T3 : IComponent where T4 : IComponent where T5 : IComponent => default;
        public static Entity Spawn<T1, T2, T3, T4, T5, T6>(T1 a, T2 b, T3 c, T4 d, T5 e, T6 f)
            where T1 : IComponent where T2 : IComponent where T3 : IComponent where T4 : IComponent where T5 : IComponent where T6 : IComponent => default;
        public static Entity Spawn<T1, T2, T3, T4, T5, T6, T7>(T1 a, T2 b, T3 c, T4 d, T5 e, T6 f, T7 g)
            where T1 : IComponent where T2 : IComponent where T3 : IComponent where T4 : IComponent where T5 : IComponent where T6 : IComponent where T7 : IComponent => default;
        public static Entity Spawn<T1, T2, T3, T4, T5, T6, T7, T8>(T1 a, T2 b, T3 c, T4 d, T5 e, T6 f, T7 g, T8 h)
            where T1 : IComponent where T2 : IComponent where T3 : IComponent where T4 : IComponent where T5 : IComponent where T6 : IComponent where T7 : IComponent where T8 : IComponent => default;
        public static Entity Spawn<T1>(T1 a, Chunk inChunk) where T1 : IComponent => default;
        public static Entity Spawn<T1, T2>(T1 a, T2 b, Chunk inChunk) where T1 : IComponent where T2 : IComponent => default;
        public static Entity Spawn<T1, T2, T3>(T1 a, T2 b, T3 c, Chunk inChunk)
            where T1 : IComponent where T2 : IComponent where T3 : IComponent => default;
        public static Entity Spawn<T1, T2, T3, T4>(T1 a, T2 b, T3 c, T4 d, Chunk inChunk)
            where T1 : IComponent where T2 : IComponent where T3 : IComponent where T4 : IComponent => default;
        public static void Send<T>(T value) where T : struct, IEvent { }

        // Every entity that has the identity, in a foreach: a query over it, each row a typed handle. In plain C#, the
        // rows of a component struct this frame shows (Found).
        public static Found<T> FindAll<T>() => FoundRows.Of<T>();

        /// <summary>The tick's length in seconds, scaled by <c>Match.timeScale</c> (and the fixed step's whole length in <c>FixedUpdate</c>).</summary>
        public static float deltaTime => throw PlainCSharp.Simulated("Match.deltaTime");

        /// <summary>The length of a tick (and fixed step) in seconds, whatever <c>Match.timeScale</c> is.</summary>
        public static float fixedDeltaTime => throw PlainCSharp.Simulated("Match.fixedDeltaTime");

        /// <summary>The match's time in seconds since it started, scaled by <c>Match.timeScale</c>.</summary>
        public static float time => throw PlainCSharp.Simulated("Match.time");

        /// <summary>The match's time at the last fixed step in seconds.</summary>
        public static float fixedTime => throw PlainCSharp.Simulated("Match.fixedTime");

        /// <summary>The tick's unscaled length in seconds, in a match that sets <c>Match.timeScale</c>.</summary>
        public static float unscaledDeltaTime => throw PlainCSharp.Simulated("Match.unscaledDeltaTime");

        /// <summary>The match's unscaled time in seconds since it started, in a match that sets <c>Match.timeScale</c>.</summary>
        public static float unscaledTime => throw PlainCSharp.Simulated("Match.unscaledTime");

        /// <summary>The match's own time scale: 0 pauses the match, 1 is its own speed, and a number between slows it.</summary>
        public static float timeScale { get => throw PlainCSharp.Simulated("Match.timeScale"); set => throw PlainCSharp.Simulated("Match.timeScale"); }

        /// <summary>The tick the match is at, counting from 0: Purr's <c>Time.tick</c>.</summary>
        public static int tick => throw PlainCSharp.Simulated("Match.tick");

        /// <summary>The length of a tick in seconds: Purr's <c>Time.dt</c>.</summary>
        public static float dt => throw PlainCSharp.Simulated("Match.dt");

        /// <summary>The seconds since the match started: Purr's <c>Time.t</c>.</summary>
        public static float t => throw PlainCSharp.Simulated("Match.t");
    }
}
