// A simulated class's [View] and [On<T>, Local] methods in Unity (notes/csharp/views.md): plain C# on its object, which
// the lowering writes no Purr for. The post-processor writes a static call of each into the class, which hands the
// method what it takes (the event, the entity's components and the match's singletons as this frame has them,
// another class on its object, the entity), and says each here as the assembly loads
// (Editor/CodeGen/IdentityWeaver.Views.cs). The runtime calls them (Runtime/CSharp/PurrViews.cs): a [View] at the end
// of every frame for each object of its class that shows an entity and is on, an [On<T>, Local] as this machine hears
// its event, for the object of the entity it was sent to, or for every object of its class where it was sent to none.
// A static [View] is plain C# too, called once a frame after those, handed the match's singletons and this machine's.

using System;
using System.Collections.Generic;
using System.ComponentModel;

namespace PurrNet.Simulation
{
    /// <summary>
    /// A [View] of a simulated class, called for one object: written into the class by the package's post-processor.
    /// Not for a game's code.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public delegate void IdentityView(SimulatedIdentity one);

    /// <summary>
    /// An [On<T>, Local] of a simulated class, called for one object with the event it heard: written into the class by
    /// the package's post-processor. Not for a game's code.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public delegate void IdentityHeard<T>(SimulatedIdentity one, T heard);

    /// <summary>
    /// An [OnChanged(nameof(field)), Local] of a simulated class, called for one object with the Changed event's
    /// old/value bytes: written into the class by the package's post-processor. Not for a game's code.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public delegate void IdentityChanged(SimulatedIdentity one, ref ShownValues values);

    /// <summary>
    /// A static [View], called once a frame with the singletons it takes: written into its class by the package's
    /// post-processor. Not for a game's code.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public delegate void IdentityStaticView();

    /// <summary>
    /// A static [View] that runs for each entity that has what it names, called once a frame with the entities to go
    /// through: written into its class by the package's post-processor. Not for a game's code.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public delegate void IdentityStaticEach(IdentityEntities each);

    /// <summary>
    /// The entities a static [View] goes through this frame: a component's rows, or the objects of a simulated class
    /// that show one. Not for a game's code.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public abstract class IdentityEntities
    {
        /// <summary>The next entity, and the object of the class gone through that shows it (null for a component's rows).</summary>
        public abstract bool Next(out SimulatedIdentity one, out Entity entity);

        // From the first again, this frame's
        internal abstract void Begin();
    }

    // A component's rows this frame (Match.FindAll<T>)
    internal sealed class IdentityFound<T> : IdentityEntities
    {
        Found<T> found;
        int at;

        internal override void Begin()
        {
            found = FoundRows.ViewRows<T>();
            at = 0;
        }

        public override bool Next(out SimulatedIdentity one, out Entity entity)
        {
            one = null;
            if (at >= found.Count)
            {
                entity = default;
                return false;
            }
            entity = found.Entity(at++);
            return true;
        }
    }

    // A component's rows of the world the server confirmed this frame: a static [View] whose components are all
    // [Verified] goes through the confirmed world's entities
    internal sealed class IdentityFoundVerified<T> : IdentityEntities where T : struct
    {
        readonly List<Entity> rows = new List<Entity>();
        int at;

        internal override void Begin()
        {
            rows.Clear();
            at = 0;
            var host = IdentityHost.Current;
            var type = host != null ? host.TypeOf(typeof(T)) : -1;
            if (type >= 0) host.VerifiedRows(type, rows);
        }

        public override bool Next(out SimulatedIdentity one, out Entity entity)
        {
            one = null;
            if (at >= rows.Count)
            {
                entity = default;
                return false;
            }
            entity = rows[at++];
            return true;
        }
    }

    // The objects of a simulated class and the classes under it that show an entity and are on, as a class's [View]
    // runs for: the classes the runtime found (Runtime/CSharp/PurrViews.cs)
    internal sealed class IdentityObjects : IdentityEntities
    {
        internal IdentityClass[] Classes = Array.Empty<IdentityClass>();
        int c, i;

        internal override void Begin() => c = i = 0;

        public override bool Next(out SimulatedIdentity one, out Entity entity)
        {
            // A view's own code may let objects go as it runs: the class's list is read again each time
            for (; c < Classes.Length; c++, i = 0)
            {
                var of = Classes[c];
                while (i < of.Count)
                {
                    var shown = of.Shown[i++];
                    if (ReferenceEquals(shown, null) || shown.lost || !shown.isActiveAndEnabled) continue;
                    one = shown;
                    entity = shown.entity;
                    return true;
                }
            }
            one = null;
            entity = default;
            return false;
        }
    }

    // One [View]: the class it is declared in (its objects and those of the classes under it run it) and the call
    internal sealed class IdentityViewing
    {
        internal Type Class;
        internal string Method;
        internal IdentityView Call;
        internal int Pass;                              // Its plain pass (IdentityWeave.Ordered)
        internal string[] After = Array.Empty<string>(); // ...the plain views it comes after, "Class.Method" by full name
    }

    // One static [View]: the class it is declared in, and the call: once a frame (`Call`), or with the entities it goes
    // through (`Each`, over the component or the simulated class `Over`)
    internal sealed class IdentityStaticViewing
    {
        internal Type Class;
        internal string Method;
        internal IdentityStaticView Call;
        internal IdentityStaticEach Each;
        internal Type Over;
        internal IdentityEntities Entities;
        internal int Pass;                              // As a class's [View]'s (IdentityWeave.Ordered)
        internal string[] After = Array.Empty<string>();

        internal void Run()
        {
            if (Call != null)
            {
                Call();
                return;
            }
            Entities.Begin();
            Each(Entities);
        }
    }

    // One [On<T>, Local]: its class, the event, whether it waits for the server to confirm the tick, and the call. What
    // was heard is read from its bytes once (IdentityHost.Heard), and handed to each object that hears it.
    internal abstract class IdentityHearing
    {
        internal Type Class;
        internal string Method;
        internal bool Verified;
        internal abstract Type Event { get; }

        // The running game's type of the event, and its bytes: -1 for one it hasn't
        internal abstract int Find(IdentityHost host, out uint size);

        // What was heard, from its bytes in the frame's packet, for the calls that follow
        internal abstract void Read(IdentityHost host, IntPtr bytes, uint size);

        internal abstract void Call(SimulatedIdentity one);

        // Lets go of what was read, once its calls are made
        internal abstract void Forget();
    }

    internal sealed class IdentityHearing<T> : IdentityHearing
    {
        internal IdentityHeard<T> Calls;
        T heard;

        internal override Type Event => typeof(T);
        internal override int Find(IdentityHost host, out uint size) => host.EventOf<T>(out size);
        internal override void Read(IdentityHost host, IntPtr bytes, uint size) => heard = host.Heard<T>(bytes, size);
        internal override void Call(SimulatedIdentity one) => Calls(one, heard);
        internal override void Forget() => heard = default;
    }

    internal sealed class IdentityHearingChanged : IdentityHearing
    {
        internal string EventName;
        internal IdentityChanged Calls;
        int[] at;
        ShownValues current;

        internal override Type Event => typeof(ShownValues);
        internal override int Find(IdentityHost host, out uint size) => host.ChangedEventOf(EventName, out size, out at);
        internal override void Read(IdentityHost host, IntPtr bytes, uint size) => current = new ShownValues(bytes, at);
        internal override void Call(SimulatedIdentity one) => Calls(one, ref current);
        internal override void Forget() => current = default;
    }

    public static partial class IdentityWeave
    {
        internal static readonly List<IdentityViewing> Views = new List<IdentityViewing>();
        internal static readonly List<IdentityHearing> Hearings = new List<IdentityHearing>();
        internal static readonly List<IdentityStaticViewing> StaticViews = new List<IdentityStaticViewing>();

        /// <summary>A static [View] of the class `type`, which the runtime calls once a frame, after the objects' views.</summary>
        public static void StaticView(Type type, string method, IdentityStaticView view)
        {
            for (var i = 0; i < StaticViews.Count; i++)
            {
                if (StaticViews[i].Class == type && StaticViews[i].Call.Method == view.Method) return; // Said again, as View
            }
            StaticViews.Add(new IdentityStaticViewing { Class = type, Method = method, Call = view });
            Version++;
        }

        /// <summary>A static [View] of the class `type` that runs for each entity with the component `T` its filters keep.</summary>
        public static void StaticViewOver<T>(Type type, string method, IdentityStaticEach each) =>
            StaticEach(type, method, each, typeof(T), new IdentityFound<T>());

        /// <summary>...for each entity the server confirmed with the component `T`, its components all [Verified].</summary>
        public static void StaticViewOverVerified<T>(Type type, string method, IdentityStaticEach each) where T : struct =>
            StaticEach(type, method, each, typeof(T), new IdentityFoundVerified<T>());

        /// <summary>...for each object of the simulated class `T` that shows an entity its filters keep.</summary>
        public static void StaticViewOn<T>(Type type, string method, IdentityStaticEach each) where T : SimulatedIdentity =>
            StaticEach(type, method, each, typeof(T), new IdentityObjects());

        static void StaticEach(Type type, string method, IdentityStaticEach each, Type over, IdentityEntities entities)
        {
            for (var i = 0; i < StaticViews.Count; i++)
            {
                if (StaticViews[i].Class == type && StaticViews[i].Each != null && StaticViews[i].Each.Method == each.Method) return;
            }
            StaticViews.Add(new IdentityStaticViewing { Class = type, Method = method, Each = each, Over = over, Entities = entities });
            Version++;
        }

        // How many native passes the running game's assemblies said they have past the frame's own: the most of them
        internal static int NativePasses;

        /// <summary>
        /// Where the [View] `method` of `type` (a class's or a static one) runs among the frame's plain views: its plain
        /// pass (0, after the frame's own native views; n, after the native pass n), and the plain views it comes after,
        /// "Class.Method" by the class's full name, a space between each (notes/csharp/views.md, Passes).
        /// </summary>
        public static void Ordered(Type type, string method, int pass, string after)
        {
            var follows = string.IsNullOrEmpty(after) ? Array.Empty<string>() : after.Split(' ');
            for (var i = 0; i < Views.Count; i++)
            {
                if (Views[i].Class != type || Views[i].Method != method) continue;
                Views[i].Pass = pass;
                Views[i].After = follows;
            }
            for (var i = 0; i < StaticViews.Count; i++)
            {
                if (StaticViews[i].Class != type || StaticViews[i].Method != method) continue;
                StaticViews[i].Pass = pass;
                StaticViews[i].After = follows;
            }
            Version++;
        }

        /// <summary>That the assembly's game has `count` native passes past the frame's own ([View, Native] after a plain [View]).</summary>
        public static void Passes(int count)
        {
            if (count > NativePasses) NativePasses = count;
        }

        /// <summary>What a static [View] threw for one entity, said, and the next one goes on.</summary>
        public static void Threw(Exception thrown) => global::UnityEngine.Debug.LogException(thrown);

        /// <summary>Whether this machine owns `entity` this frame, for a static [View]'s [WithOwnership].</summary>
        public static bool Owns(Entity entity)
        {
            var host = IdentityHost.Current;
            if (host == null || entity == default) return false;
            var local = host.LocalPlace();
            return local != 0 && host.OwnerPlace(entity) == local;
        }

        /// <summary>
        /// The PurrRigidbody, PurrRigidbody2D or PurrAnimator of the GameObject that shows `entity`, for a static
        /// [View] handed one: null where no object shows it or it has none.
        /// </summary>
        public static T OwnAt<T>(SimulatedIdentity one, Entity entity) where T : global::UnityEngine.Component
        {
            if (ReferenceEquals(one, null))
            {
                var host = IdentityHost.Current;
                if (host == null) return null;
                var view = host.ViewObject(entity, out var beside);
                if (beside != null)
                    for (var i = 0; i < beside.Length; i++)
                        if (!ReferenceEquals(beside[i], null) && !beside[i].lost) return Own<T>(beside[i]);
                return ReferenceEquals(view, null) ? null : view.GetComponent<T>();
            }
            return Own<T>(one);
        }

        /// <summary>A singleton a static [View] took `ref`, written back as plain C#'s runner.Set writes it.</summary>
        public static void SetSingle<T>(T value) where T : struct => IdentityHost.Current?.SetSingle(value);

        /// <summary>A [View] of the simulated class `type`, which the runtime calls each frame for its objects.</summary>
        public static void View(Type type, string method, IdentityView view)
        {
            for (var i = 0; i < Views.Count; i++)
            {
                if (Views[i].Class == type && Views[i].Call.Method == view.Method) return; // Said again, where Play starts with the last one's statics kept
            }
            Views.Add(new IdentityViewing { Class = type, Method = method, Call = view });
            Version++;
        }

        /// <summary>
        /// An [On<T>, Local] of the simulated class `type`, which the runtime calls as this machine hears `T`: as it is
        /// first heard, or, `verified`, once the server confirmed its tick.
        /// </summary>
        public static void Heard<T>(Type type, string method, bool verified, IdentityHeard<T> heard)
        {
            for (var i = 0; i < Hearings.Count; i++)
            {
                if (Hearings[i].Class == type && Hearings[i] is IdentityHearing<T> said && said.Calls.Method == heard.Method) return;
            }
            Hearings.Add(new IdentityHearing<T> { Class = type, Method = method, Verified = verified, Calls = heard });
            Version++;
        }

        /// <summary>
        /// An [OnChanged(nameof(field)), Local] of the simulated class `type`, which the runtime calls as this machine
        /// hears `Changed&lt;Owner.field&gt;`: as it is first heard, or, `verified`, once the server confirmed its tick.
        /// </summary>
        public static void Changed(Type type, string method, string eventName, bool verified, IdentityChanged heard)
        {
            for (var i = 0; i < Hearings.Count; i++)
            {
                if (Hearings[i].Class == type && Hearings[i] is IdentityHearingChanged said && said.Calls.Method == heard.Method) return;
            }
            Hearings.Add(new IdentityHearingChanged { Class = type, Method = method, EventName = eventName, Verified = verified, Calls = heard });
            Version++;
        }

        /// <summary>
        /// The match's singleton `T` as this frame has it, for a [View] or an [On<T>, Local] that takes one: zero with no
        /// game running.
        /// </summary>
        public static T Single<T>() where T : struct
        {
            var host = IdentityHost.Current;
            return host == null ? default : host.Single<T>();
        }

        /// <summary>
        /// The match's singleton `T` as the server confirmed it, for a plain [View] that takes it [Verified]: zero with
        /// no game running or before a tick is confirmed.
        /// </summary>
        public static T SingleVerified<T>() where T : struct
        {
            var host = IdentityHost.Current;
            return host == null ? default : host.SingleVerified<T>();
        }

        /// <summary>
        /// `entity`'s component `T` as the server confirmed it, for a plain [View] that takes it [Verified]: false where
        /// the confirmed world hasn't the entity or the component (its spawn not confirmed yet), and the view isn't called.
        /// </summary>
        public static bool TryReadVerified<T>(Entity entity, out T found) where T : struct
        {
            found = default;
            var host = IdentityHost.Current;
            return host != null && entity != default && host.FindVerified(entity, ref found);
        }
    }
}
