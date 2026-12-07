// A simulated class's [View] and [On, Local] methods in Unity (notes/csharp/views.md): plain C# on its object, which
// the lowering writes no Purr for. The post-processor writes a static call of each into the class, which hands the
// method what it takes (the event, the entity's components and the match's singletons as this frame has them,
// another class on its object, the entity), and says each here as the assembly loads
// (Editor/CodeGen/IdentityWeaver.Views.cs). The runtime calls them (Runtime/CSharp/PurrViews.cs): a [View] at the end
// of every frame for each object of its class that shows an entity and is on, an [On, Local] as this machine hears
// its event, for the object of the entity it was sent to, or for every object of its class where it was sent to none.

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
    /// An [On, Local] of a simulated class, called for one object with the event it heard: written into the class by
    /// the package's post-processor. Not for a game's code.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public delegate void IdentityHeard<T>(SimulatedIdentity one, T heard);

    // One [View]: the class it is declared in (its objects and those of the classes under it run it) and the call
    internal sealed class IdentityViewing
    {
        internal Type Class;
        internal string Method;
        internal IdentityView Call;
    }

    // One [On, Local]: its class, the event, whether it waits for the server to confirm the tick, and the call. What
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

    public static partial class IdentityWeave
    {
        internal static readonly List<IdentityViewing> Views = new List<IdentityViewing>();
        internal static readonly List<IdentityHearing> Hearings = new List<IdentityHearing>();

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
        /// An [On, Local] of the simulated class `type`, which the runtime calls as this machine hears `T`: as it is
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
        /// The match's singleton `T` as this frame has it, for a [View] or an [On, Local] that takes one: zero with no
        /// game running.
        /// </summary>
        public static T Single<T>() where T : struct
        {
            var host = IdentityHost.Current;
            return host == null ? default : host.Single<T>();
        }
    }
}
