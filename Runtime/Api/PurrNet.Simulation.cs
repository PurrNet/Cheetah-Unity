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
    /// <see cref="BeforeAttribute"/>, <see cref="AfterAttribute"/> or <see cref="StageAttribute"/>, which hold
    /// wherever the script is. Unity's Script Execution Order takes no part.
    /// </para>
    /// <para>
    /// A simulated class's own tick is <see cref="IOnTick"/>'s: <c>public void OnTick(float delta)</c>, with
    /// <c>IOnTick</c> on the class. A method under one of Unity's names, <c>Update</c>, <c>FixedUpdate</c> or
    /// <c>LateUpdate</c>, is the simulation's too once it has this mark, and Unity does not call it; an <c>Update</c>
    /// that <c>OnTick</c> would run as is an error that says so (PCS0584). Unlike Unity's, each runs once a tick,
    /// whatever the frame rate, and <c>Time.deltaTime</c> in them is the tick's length. <c>LateUpdate</c> runs after
    /// every <c>Update</c> and <c>FixedUpdate</c> of the tick, as Unity runs it after every object's <c>Update</c> of
    /// the frame.
    /// </para>
    /// </summary>
    [AttributeUsage(AttributeTargets.Method)] public sealed class SimulateAttribute : Attribute { }

    /// <summary>
    /// The simulation runs this method when the event of its first parameter happens.
    /// <para>
    /// Several methods that hear one event run in the order they are written: the scripts by their path from the
    /// project's folder, then a script's methods from its top to its bottom (see <see cref="SimulateAttribute"/>).
    /// </para>
    /// <para>
    /// A simulated class hears its entity's own life so, as Unity's messages of the same moments run:
    /// <c>[On] void OnEarlySpawned(EarlySpawned e)</c> as the entity is spawned (Unity's <c>Awake</c>),
    /// <c>[On] void OnEnabled(Enabled e)</c> as it is spawned on and each time it or the script is turned on
    /// (<c>OnEnable</c>), <c>[On] void OnSpawned(Spawned e)</c> once every <c>EarlySpawned</c> handler of the entities
    /// spawned with it has run and before its first tick (<c>Start</c>), <c>[On] void OnDisabled(Disabled e)</c> each
    /// time it or the script is turned off and as it is destroyed while on (<c>OnDisable</c>), and
    /// <c>[On] void OnDestroyed(Destroyed e)</c> as it is destroyed (<c>OnDestroy</c>). An object made off hears
    /// <c>EarlySpawned</c> and <c>Spawned</c> as it is first turned on, and one never on no <c>Destroyed</c>, as
    /// Unity's do. Unlike Unity's messages, they are the entity's and not the component's: a component added to an
    /// entity later, or taken off it, runs none of them. A method under one of Unity's names with this mark needs no
    /// event, and Unity does not call it; one whose handler would run as it does is an error that says so (PCS0584).
    /// A handler may wait: as a coroutine (<c>[On] IEnumerator OnSpawned(Spawned e)</c>, each <c>yield</c> a wait in
    /// the match's time: <c>new WaitForSeconds(1)</c> is whole ticks, the same on every machine) or as
    /// <c>async PurrTask</c>.
    /// </para>
    /// </summary>
    [AttributeUsage(AttributeTargets.Method)] public sealed class OnAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Method)] public sealed class ViewAttribute : Attribute { }

    /// <summary>
    /// A simulated class that has it hears <typeparamref name="T"/> in its <c>On(T e)</c>, as it would in
    /// <c>[On] void AnyName(T e)</c>: the same handler, under the name <c>On</c>. Each event has its own of these,
    /// <c>IOnSpawned</c> for <c>IOn&lt;Spawned&gt;</c>, so that typing <c>IOn</c> lists the events. Nothing calls
    /// <c>On</c> through the interface: the simulation reads it as the build lowers the class.
    /// </summary>
    public interface IOn<T> where T : struct, IEvent
    {
        [On] void On(T e);
    }

    /// <summary>
    /// The object, or this script of it, turned on: as it is spawned on, and each time <c>SetActive(true)</c> turns it
    /// on or <c>enabled = true</c> the script, as Unity's <c>OnEnable</c> runs (<c>[On] void OnEnabled(Enabled e)</c>).
    /// It holds nothing. The simulation keeps no event of this name: the build writes the handler as it writes
    /// <c>OnEnable</c>'s.
    /// </summary>
    public struct Enabled : IEvent { }

    /// <summary>
    /// The object, or this script of it, turned off: each time <c>SetActive(false)</c> turns it off or
    /// <c>enabled = false</c> the script, and as it is destroyed while on, as Unity's <c>OnDisable</c> runs
    /// (<c>[On] void OnDisabled(Disabled e)</c>). It holds nothing, and is written as <c>OnDisable</c>'s handler is.
    /// </summary>
    public struct Disabled : IEvent { }

    public interface IOnEnabled : IOn<Enabled> { }
    public interface IOnDisabled : IOn<Disabled> { }

    /// <summary>
    /// A simulated class that has it runs its <c>OnTick</c> every tick, as it would a <c>[Simulate]</c> method:
    /// <c>delta</c> is the tick's length, what <c>Time.deltaTime</c> is there.
    /// </summary>
    public interface IOnTick
    {
        [Simulate] void OnTick(float delta);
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

    // [Serializable] as Entity is: a player of a match that is running, with nothing Unity saves
    [Serializable]
    public struct PlayerID : IEquatable<PlayerID>
    {
        readonly uint value;

        PlayerID(uint value) => this.value = value;

        // The player's number in its match, 0 for no player: what Session.Kick asks by where plain C# calls it
        // (PurrNet.Simulation.PlainCSharp.cs)
        internal int Number => unchecked((int)value);

        public static bool operator ==(PlayerID a, PlayerID b) => a.value == b.value;
        public static bool operator !=(PlayerID a, PlayerID b) => a.value != b.value;
        public bool Equals(PlayerID other) => value == other.value;
        public override bool Equals(object other) => other is PlayerID p && p.value == value;
        public override int GetHashCode() => (int)value;
    }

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
        public static void Send<T>(T value) where T : struct, IEvent { }

        // Every entity that has the identity, in a foreach: a query over it, each row a typed handle.
        public static Found<T> FindAll<T>() where T : SimulatedIdentity => default;
    }
}
