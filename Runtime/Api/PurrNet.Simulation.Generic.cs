// Generic attributes (C# 11 / `-langversion:preview` in csc.rsp): event handlers (`[On<Events.Spawned>]`,
// `[On<Damage>]`), tick ordering (`[Before<Player>]`, `[After<Player>]`), and entity filters (`[With<Ball>]`,
// `[Without<Dead>]`).

using System;

namespace PurrNet.Simulation
{
    /// <summary>
    /// The simulation runs this method when <typeparamref name="T"/> happens.
    /// <para>
    /// Built-in events live in <see cref="Events"/> (type <c>[On&lt;Events.</c> for the list):
    /// <c>[On&lt;Events.EarlySpawned&gt;]</c> as the entity is spawned (Unity's <c>Awake</c>),
    /// <c>[On&lt;Events.Enabled&gt;]</c> as it is spawned on and each time it or the script turns on (<c>OnEnable</c>),
    /// <c>[On&lt;Events.Spawned&gt;]</c> once every <c>EarlySpawned</c> of the entities spawned with it has run (<c>Start</c>),
    /// <c>[On&lt;Events.Disabled&gt;]</c> each time it or the script turns off and as it is destroyed while on (<c>OnDisable</c>),
    /// and <c>[On&lt;Events.Destroyed&gt;]</c> as it is destroyed (<c>OnDestroy</c>).
    /// Custom events are structs implementing <see cref="IEvent"/>: <c>[On&lt;Damage&gt;] void Hurt(Damage d)</c>.
    /// The event parameter is optional when the method does not read any fields of <typeparamref name="T"/>.
    /// </para>
    /// <para>
    /// Several methods that hear one event run in the order they are written: the scripts by their path from the
    /// project's folder, then a script's methods from its top to its bottom (see <see cref="SimulateAttribute"/>).
    /// A handler may wait: as a coroutine (<c>IEnumerator</c>) or as <c>async PurrTask</c>.
    /// </para>
    /// </summary>
    [AttributeUsage(AttributeTargets.Method), JetBrains.Annotations.MeansImplicitUse]
    public sealed class OnAttribute<T> : Attribute where T : struct, IEvent { }

    /// <summary>
    /// This method runs before the <c>[Simulate]</c> methods of <typeparamref name="T"/>, whatever script each is written in.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
    public sealed class BeforeAttribute<T> : Attribute where T : SimulatedIdentity { }

    /// <summary>
    /// This method runs after the <c>[Simulate]</c> methods of <typeparamref name="T"/>, whatever script each is written in.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
    public sealed class AfterAttribute<T> : Attribute where T : SimulatedIdentity { }

    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Struct | AttributeTargets.Parameter, AllowMultiple = true)]
    public sealed class WithAttribute<T> : Attribute
    {
        public bool Local;
    }

    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Struct | AttributeTargets.Parameter, AllowMultiple = true)]
    public sealed class WithoutAttribute<T> : Attribute
    {
        public bool Local;
    }
}
