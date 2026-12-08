// A simulated class's statics in Unity. A static the simulation's code uses is the match's: one value in a singleton
// the lowering declares for the class (`CoinStatics`; notes/csharp-front-end.md, Statics, registries and Instance).
// Plain C# goes on reading the C# static itself (`Coin.Collected` in a HUD's Update), so the package stores the
// match's value into it: the post-processor writes one fill into the class and says it here as the assembly loads
// (Editor/CodeGen/IdentityWeaver.Statics.cs), and the runtime calls it in a frame where the singleton's value is
// another than the one last stored (Runtime/CSharp/PurrIdentities.Statics.cs). Nothing is asked of the match, and
// nothing runs, for a class none of whose statics plain code reads.
// notes/unity.md, A simulated class's statics in plain C#.

using System;
using System.Collections.Generic;
using System.ComponentModel;

namespace PurrNet.Simulation
{
    /// <summary>
    /// A simulated class's statics stored from the frame's packet, the match's from `value` and this machine's
    /// ([Local]) from `local`, neither where that is zero, each from at[its index] where that isn't negative:
    /// written into the class by the package's post-processor. Not for a game's code.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public delegate void IdentityFillStatics(IntPtr value, IntPtr local, int[] at);

    // What the post-processor found of one class's kept statics, and where the running game has them: the values by
    // their names in the singleton (IdentityClass.Fields, a struct's each by its path), the first `Read` the ones the
    // class's own assembly reads in plain code. A class with one row and no instances: it is in none of
    // IdentityWeave's lists, and the frame's pass over the classes never sees it.
    internal sealed class IdentityStatics : IdentityClass
    {
        internal IdentityFillStatics Stores;

        internal override SimulatedIdentity[] Shown => Array.Empty<SimulatedIdentity>();

        internal override void Room(int count)
        {
        }

        internal override void Fill()
        {
        }

        internal override void Fill(int[] slots, int count)
        {
        }

        internal override void Put(SimulatedIdentity one, IntPtr bytes, ulong wrote)
        {
        }

        // The statics stored from the singleton's value, and from its local fields where it has some this frame
        internal void Fill(IntPtr value, IntPtr local)
        {
            Stores(value, local, At);
        }

        // Finds the singleton in the running game, and each static some plain code reads: `Filling` is 1 where one
        // is stored. A game that has the singleton otherwise than C# (a build older than the scripts) stores none
        // and says so once, as a class's fields are (IdentityClass.Resolve): nothing is read past the value's end.
        // Where no plain code reads a static of the class, nothing is looked for and nothing is said.
        internal void Find(IdentityHost host, HashSet<(Type, string)> readElsewhere)
        {
            Schema = Local = -1;
            Filling = 0;
            FillsLocal = FillsHeld = FillsOthers = false;
            At ??= new int[Fields.Length];
            for (var i = 0; i < At.Length; i++) At[i] = -1;
            var any = Read > 0;
            for (var i = Read; !any && i < Fields.Length; i++) any = readElsewhere.Contains((Type, Top(Fields[i])));
            if (!any) return;
            var type = host.TypeNamed(Component, out Size, out var what);
            if (type < 0 || what != "singleton")
            {
                host.Say($"Purr: the running game has no singleton `{Component}`, which keeps {Type.FullName}'s statics for the match, so plain C# reads them as they were declared in this run: the game was built before the statics were used by the simulation's code, so build it again (the editor does as the scripts compile; see the Console for why it didn't)", null);
                return;
            }
            Schema = type;
            Local = host.LocalOf(type, out LocalSize);
            bool local = false, held = false, others = false;
            for (var i = 0; i < Fields.Length; i++)
            {
                if (i >= Read && !readElsewhere.Contains((Type, Top(Fields[i])))) continue;
                var why = Place(host, Fields[i], Sizes[i], Kinds[i], out At[i]);
                if (why != null)
                {
                    for (var k = 0; k < At.Length; k++) At[k] = -1;
                    host.Say($"Purr: {Type.FullName}.{Fields[i]}, a static, {why}, so {Type.Name}'s statics are not shown in plain C# in this run: build the game again (it is built from the scripts as they compile; see the Console for why it wasn't)", null);
                    return;
                }
                local |= (Kinds[i] & IdentityWeave.InLocal) != 0;
                held |= (Kinds[i] & IdentityWeave.AsList) != 0 || (Kinds[i] & IdentityWeave.Value) == IdentityWeave.AsText;
                others |= (Kinds[i] & IdentityWeave.Value) == IdentityWeave.AsReference;
            }
            Filling = 1;
            FillsLocal = local;
            FillsHeld = held;
            FillsOthers = others;
        }

        // The static a value is of: `stats` for `stats.speed`
        static string Top(string value)
        {
            var dot = value.IndexOf('.');
            return dot < 0 ? value : value.Substring(0, dot);
        }
    }

    /// <summary>
    /// What the code the package's post-processor writes into a game's assembly says of its simulated classes'
    /// statics as the assembly loads. Public for that code alone: a game calls none of it.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static class IdentityStatic
    {
        internal static readonly Dictionary<Type, IdentityStatics> Of = new Dictionary<Type, IdentityStatics>();
        internal static readonly List<IdentityStatics> All = new List<IdentityStatics>();
        internal static readonly HashSet<(Type, string)> ReadElsewhere = new HashSet<(Type, string)>();

        /// <summary>
        /// A simulated class's statics the simulation keeps: the singleton that has them, the values plain C# can
        /// be shown (the first `read` are the ones the assembly's own plain code reads), and the fill.
        /// </summary>
        public static void Class(Type owner, string singleton, string[] fields, int[] sizes, int[] kinds, int read, IdentityFillStatics fill)
        {
            if (Of.ContainsKey(owner)) return; // Said again, where Play starts with the last one's statics kept
            var said = new IdentityStatics { Type = owner, Component = singleton, Fields = fields, Sizes = sizes, Kinds = kinds, Read = read, Stores = fill };
            said.Index = All.Count;
            Of[owner] = said;
            All.Add(said);
            IdentityWeave.Version++;
        }

        /// <summary>Plain C# of the assembly reads a static of a simulated class another assembly declares.</summary>
        public static void Reads(Type owner, string field)
        {
            if (ReadElsewhere.Add((owner, field))) IdentityWeave.Version++;
        }
    }
}
