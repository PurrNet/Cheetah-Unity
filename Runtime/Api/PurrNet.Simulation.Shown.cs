// Shown lines: what Unity's side runs of a simulated class's lines that only reach Unity's objects, raise a C# event
// or call plain C# (notes/csharp-front-end.md, Shown lines). The lowering takes such a line out of the simulation;
// the package's source generator writes it back as plain C#, in a part of the class that implements these
// interfaces. Unity's runner calls them, and nothing else does:
//
//  - a line shown once is a made event in the simulation (`PurrShown_<assembly>_<types>`, sent to the world, with the
//    entity as `self`, the line as `line` and the values it reads as `a0`, `a1`, ...). A machine that hears one hands
//    it to the object showing `self`: IShownOnce.PurrPlay, with the event's bytes read through ShownValues.
//  - a line kept true reads the class's own fields and nothing else. IShownKept.PurrShow runs the ones whose fields
//    changed, after the frame's fields are filled, and all of them the first time the object shows its entity.
//    IShownKept.PurrChanged finds the instances of a class that have something to run, in one call.
//  - a listener the Inspector wires to a UnityEvent of the class that the build compiled into the simulation is the
//    match's to call: IShownWired.PurrQuiet switches Unity's own call of it off as the object is first told its
//    entity, so a raise's shown line calls only what stays Unity's (ShownWired.Quiet).
//
// Public for the generated code and the runner alone: a game calls none of it.

using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Unity.Mathematics;

namespace PurrNet.Simulation
{
    /// <summary>
    /// A simulated class with lines shown once: written by Purr's generator, called by Unity's runner. Not for a game's code.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public interface IShownOnce
    {
        /// <summary>
        /// Runs the line a made event names, with the values the event carries. False where the class has no such
        /// line: the event is another class's of the same object, or the game was built from other scripts.
        /// </summary>
        bool PurrPlay(int line, ref ShownValues values);
    }

    /// <summary>
    /// A simulated class with lines kept true: written by Purr's generator, called by Unity's runner. Not for a game's code.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public interface IShownKept
    {
        /// <summary>
        /// Runs the kept lines whose fields changed since the last call, and every one when `first`: the first call
        /// since the object began to show its entity. Called with the frame's fields already filled.
        /// </summary>
        void PurrShow(bool first);

        /// <summary>
        /// The first of the class's instances from `from` on, among the `count` in `shown`, that has a row and a
        /// followed field other than the copy its part keeps: the next one PurrShow(false) has something to run
        /// for. `count` where there is none. `shown` is the class's own array and `rows` where each instance's
        /// component is in the frame (zero: its entity has none, and it is passed over). One call goes through a
        /// class's instances with no call for each: a frame that changed nothing costs the comparisons.
        /// </summary>
        int PurrChanged(SimulatedIdentity[] shown, IntPtr[] rows, int from, int count);
    }

    /// <summary>
    /// A simulated class whose UnityEvents the Inspector wires to methods the simulation calls: written by Purr's
    /// generator, called by Unity's runner once as an object begins to show its entity. Not for a game's code.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public interface IShownWired
    {
        /// <summary>
        /// Switches off Unity's own call of each listener the Inspector wires to the object's UnityEvents that the
        /// build compiled into the simulation: the match calls it, once, as the event is raised.
        /// </summary>
        void PurrQuiet();
    }

    /// <summary>What IShownWired.PurrQuiet calls. Not for a game's code.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static class ShownWired
    {
        /// <summary>
        /// Switches off each of `e`'s persistent calls of `method` on an object of `target`'s class exactly: a
        /// listener the match calls as the event is raised, which Unity would call again on every machine as the
        /// raise's shown line plays. Any other call (one of Unity's own objects, of a plain script) stays Unity's.
        /// Allocates nothing; the calls are switched off for the object's life, as Unity's Off is.
        /// </summary>
        public static void Quiet(global::UnityEngine.Events.UnityEventBase e, Type target, string method)
        {
            if (ReferenceEquals(e, null))
                return;
            for (int i = 0, count = e.GetPersistentEventCount(); i < count; i++)
            {
                var o = e.GetPersistentTarget(i);
                if (ReferenceEquals(o, null) || o.GetType() != target || e.GetPersistentMethodName(i) != method)
                    continue;
                if (e.GetPersistentListenerState(i) != global::UnityEngine.Events.UnityEventCallState.Off)
                    e.SetPersistentListenerState(i, global::UnityEngine.Events.UnityEventCallState.Off);
            }
        }
    }

    /// <summary>
    /// The values a made event carries, read by the generated code: value `n` is the event's field `a<n>`. Made by
    /// the runner from the event's bytes and where each `a<n>` is in them (its offset; for an enum, with its width in
    /// bytes in the top byte, as IdentityWeave.AsWhole). Not for a game's code.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public struct ShownValues
    {
        readonly IntPtr bytes;
        readonly int[] at;

        public ShownValues(IntPtr bytes, int[] at)
        {
            this.bytes = bytes;
            this.at = at;
        }

        [StructLayout(LayoutKind.Explicit)]
        struct Bits
        {
            [FieldOffset(0)] public int Whole;
            [FieldOffset(0)] public float Real;
        }

        static float Real(IntPtr bytes, int offset)
        {
            Bits bits = default;
            bits.Whole = Marshal.ReadInt32(bytes, offset);
            return bits.Real;
        }

        // Unity's vectors are filled field by field: the same in Unity as in the stand-ins the lowering's tests run
        // against (compiler/csharp/UnityStubs), whose constructors keep nothing.

        public bool Bool(int value) => Marshal.ReadByte(bytes, at[value]) != 0;
        public byte Byte(int value) => Marshal.ReadByte(bytes, at[value]);
        public sbyte SByte(int value) => unchecked((sbyte)Marshal.ReadByte(bytes, at[value]));
        public short Short(int value) => Marshal.ReadInt16(bytes, at[value]);
        public ushort UShort(int value) => unchecked((ushort)Marshal.ReadInt16(bytes, at[value]));
        public int Int(int value) => Marshal.ReadInt32(bytes, at[value]);
        public uint UInt(int value) => unchecked((uint)Marshal.ReadInt32(bytes, at[value]));
        public long Long(int value) => Marshal.ReadInt64(bytes, at[value]);
        public ulong ULong(int value) => unchecked((ulong)Marshal.ReadInt64(bytes, at[value]));
        public float Float(int value) => Real(bytes, at[value]);
        public double Double(int value) => BitConverter.Int64BitsToDouble(Marshal.ReadInt64(bytes, at[value]));

        /// <summary>An enum's value, of the width the game stores it in.</summary>
        public long Whole(int value) => IdentityWeave.Integer(bytes, at[value]);

        /// <summary>A simulated object reference carried as an Entity.</summary>
        public T Identity<T>(int value) where T : SimulatedIdentity
        {
            var e = Entity(value);
            if (e == default) return null;
            var beside = IdentityHost.Current?.Beside(e);
            if (beside == null) return null;
            for (var i = 0; i < beside.Length; i++)
                if (beside[i] is T found && !found.lost) return found;
            return null;
        }

        /// <summary>A custom value struct carried in the event's bytes.</summary>
        public T Value<T>(int value) where T : struct
        {
            var host = IdentityHost.Current;
            return host == null ? default : host.ReadValue<T>(bytes, at[value]);
        }

        /// <summary>
        /// An asset of a ScriptableObject class of the game's, carried as its data row's number (of the width the
        /// game stores it in): the asset the build baked the row from, null for none.
        /// </summary>
        public T Row<T>(int value) where T : global::UnityEngine.ScriptableObject => IdentityWeave.Row<T>(bytes, at[value]);

        public global::UnityEngine.Vector2 Vector2(int value)
        {
            int offset = at[value];
            var made = default(global::UnityEngine.Vector2);
            made.x = Real(bytes, offset);
            made.y = Real(bytes, offset + 4);
            return made;
        }

        public global::UnityEngine.Vector3 Vector3(int value)
        {
            int offset = at[value];
            var made = default(global::UnityEngine.Vector3);
            made.x = Real(bytes, offset);
            made.y = Real(bytes, offset + 4);
            made.z = Real(bytes, offset + 8);
            return made;
        }

        public global::UnityEngine.Vector4 Vector4(int value)
        {
            int offset = at[value];
            var made = default(global::UnityEngine.Vector4);
            made.x = Real(bytes, offset);
            made.y = Real(bytes, offset + 4);
            made.z = Real(bytes, offset + 8);
            made.w = Real(bytes, offset + 12);
            return made;
        }

        public global::UnityEngine.Vector2Int Vector2Int(int value)
        {
            int offset = at[value];
            return new global::UnityEngine.Vector2Int(Marshal.ReadInt32(bytes, offset), Marshal.ReadInt32(bytes, offset + 4));
        }

        public global::UnityEngine.Vector3Int Vector3Int(int value)
        {
            int offset = at[value];
            return new global::UnityEngine.Vector3Int(Marshal.ReadInt32(bytes, offset), Marshal.ReadInt32(bytes, offset + 4), Marshal.ReadInt32(bytes, offset + 8));
        }

        public global::UnityEngine.Quaternion Quaternion(int value)
        {
            int offset = at[value];
            var made = default(global::UnityEngine.Quaternion);
            made.x = Real(bytes, offset);
            made.y = Real(bytes, offset + 4);
            made.z = Real(bytes, offset + 8);
            made.w = Real(bytes, offset + 12);
            return made;
        }

        public global::UnityEngine.Color Color(int value)
        {
            int offset = at[value];
            var made = default(global::UnityEngine.Color);
            made.r = Real(bytes, offset);
            made.g = Real(bytes, offset + 4);
            made.b = Real(bytes, offset + 8);
            made.a = Real(bytes, offset + 12);
            return made;
        }

        // Unity.Mathematics' own, for a game written with them
        public float2 Float2(int value)
        {
            int offset = at[value];
            return new float2(Real(bytes, offset), Real(bytes, offset + 4));
        }

        public float3 Float3(int value)
        {
            int offset = at[value];
            return new float3(Real(bytes, offset), Real(bytes, offset + 4), Real(bytes, offset + 8));
        }

        public float4 Float4(int value)
        {
            int offset = at[value];
            return new float4(Real(bytes, offset), Real(bytes, offset + 4), Real(bytes, offset + 8), Real(bytes, offset + 12));
        }

        public int2 Int2(int value)
        {
            int offset = at[value];
            return new int2(Marshal.ReadInt32(bytes, offset), Marshal.ReadInt32(bytes, offset + 4));
        }

        public int3 Int3(int value)
        {
            int offset = at[value];
            return new int3(Marshal.ReadInt32(bytes, offset), Marshal.ReadInt32(bytes, offset + 4), Marshal.ReadInt32(bytes, offset + 8));
        }

        public quaternion Rotation(int value)
        {
            int offset = at[value];
            return new quaternion(Real(bytes, offset), Real(bytes, offset + 4), Real(bytes, offset + 8), Real(bytes, offset + 12));
        }

        public Entity Entity(int value)
        {
            int offset = at[value];
            return new Entity((ulong)Marshal.ReadInt64(bytes, offset), (ulong)Marshal.ReadInt64(bytes, offset + 8));
        }

        /// <summary>
        /// A player, carried as its place in the match: the player PurrNet has there as the world this frame shows
        /// has it, PurrNet's default (its server) for none.
        /// </summary>
        public PlayerID Player(int value)
        {
            var host = IdentityHost.Current;
            return host == null ? default : host.Player((uint)Marshal.ReadInt32(bytes, at[value]));
        }
    }
}
