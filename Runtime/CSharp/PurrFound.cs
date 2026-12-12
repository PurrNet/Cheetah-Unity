// FindAll<T>() of a component struct in plain C# (notes/unity/find-all-plain.md): this frame's rows of T, read in place
// from the frame's packet, read-only, with nothing made for the GC. The API's Found<T> holds how many and the frame;
// each read comes here, which checks the frame (a Found kept past it would read a packet that is gone) and follows
// the packet where it was written again in the same frame.

using System;
using UnityEngine;

namespace PurrNet.Simulation.Unity
{
    sealed class PurrFound : global::PurrNet.Simulation.FoundRows
    {
        static int mainThread;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Hook()
        {
            mainThread = global::System.Threading.Thread.CurrentThread.ManagedThreadId;
            Rows = new PurrFound();
        }

        internal override global::PurrNet.Simulation.FoundReader<T> Find<T>(out int count, out int frame)
        {
            count = 0;
            frame = 0;
            if (global::System.Threading.Thread.CurrentThread.ManagedThreadId != mainThread)
            {
                throw new InvalidOperationException(
                    $"FindAll<{typeof(T).Name}>() was called on a thread that isn't Unity's main thread. A frame's rows are read on the main thread, " +
                    "where the game's frame runs: call it from a MonoBehaviour's Update or LateUpdate, and hand what it read to your job or thread.");
            }
            var runner = PurrRunner.Current;
            if (runner == null || !runner.Running || runner.Schema == null) return null;
            var reader = ReaderOf<T>.Reader;
            count = reader.Take(runner);
            frame = runner.Frames;
            return reader;
        }

        static class ReaderOf<T>
        {
            internal static readonly PurrFoundOf<T> Reader = new PurrFoundOf<T>();
        }
    }

    sealed unsafe class PurrFoundOf<T> : global::PurrNet.Simulation.FoundReader<T>
    {
        static readonly bool StructRows = typeof(T).IsValueType;
        PurrSchema viewSchema;
        PurrRunner runner;
        int serial = -1; // The packet the pointers are into (PurrRunner.PacketSerial)
        int type = -1, local = -1;
        int count;
        uint stride, size, localSize;
        uint* entities;
        byte* values;
        // A T holding text, lists, maps or sets: each row's last value, whose containers a read fills where they are,
        // so a frame's reads make nothing new (as PurrEntity.TryGet keeps one)
        T[] kept = Array.Empty<T>();

        // This frame's rows, asked for from the match from here on: how many
        internal int Take(PurrRunner with)
        {
            runner = with;
            var schema = with.Schema;
            // A static view with just a Unity wrapper iterates the matching component's
            // entity handles. The weaver gets each wrapper from its shown object (OwnAt).
            if (StructRows)
                type = PurrValue<T>.Index(schema);
            else if (schema != viewSchema)
            {
                viewSchema = schema;
                type = ViewType(schema);
            }
            if (type < 0)
            {
                serial = -1;
                count = 0;
                return 0;
            }
            size = schema.types[type].size;
            local = StructRows ? PurrValue<T>.LocalIndex(schema) : -1;
            localSize = local >= 0 ? schema.types[local].size : 0;
            Point(with);
            return count;
        }

        static int ViewType(PurrSchema schema)
        {
            switch (typeof(T).Name)
            {
                case "PurrRigidbody": return schema.TypeIndex("Box3D.Body");
                case "PurrRigidbody2D": return schema.TypeIndex("Box2D.Body");
                case "PurrAnimator": return schema.TypeIndex("Animator.Animated");
                default: return -1;
            }
        }

        void Point(PurrRunner with)
        {
            count = with.FoundRows(type, PurrValue<T>.Local, out stride, out entities, out values);
            serial = with.PacketSerial;
        }

        // The runner the rows are of, still on the frame they were found in
        PurrRunner Now(int frame)
        {
            var r = runner;
            if (r == null || r != PurrRunner.Current || !r.Running || r.Frames != frame || type < 0)
            {
                throw new InvalidOperationException(
                    $"FindAll<{typeof(T).Name}>()'s rows were found in an earlier frame and read in this one: they are one frame's, as what the " +
                    $"frame shows moves every frame. Call FindAll<{typeof(T).Name}>() again in the frame that reads them, where you read them.");
            }
            // The packet was written again this frame (something asked for a type it hadn't): the same rows, elsewhere
            if (r.PacketSerial != serial) Point(r);
            return r;
        }

        internal override T Row(int i, int frame)
        {
            var r = Now(frame);
            if ((uint)i >= (uint)count) throw new ArgumentOutOfRangeException(nameof(i), $"FindAll<{typeof(T).Name}>() found {count} this frame, and row {i} was read");
            T had = default;
            var holds = PurrValue<T>.Holds;
            if (holds)
            {
                if (kept.Length < count) Array.Resize(ref kept, global::System.Math.Max(count, kept.Length * 2));
                had = kept[i];
            }
            var value = PurrValue<T>.Read(r.Schema, values + (ulong)i * stride, size, r.Packet, r, had);
            if (local >= 0)
            {
                // Its [Local] fields, from its local part's row; none where it has none
                var row = r.RowOf(local, (int)entities[i]);
                value = PurrValue<T>.ReadLocal(row >= 0 ? r.Packet.Row((uint)local, row, out _, true) : null, localSize, r.Packet, r, value);
            }
            if (holds) kept[i] = value;
            return value;
        }

        internal override global::PurrNet.Simulation.Entity EntityAt(int i, int frame)
        {
            var r = Now(frame);
            if ((uint)i >= (uint)count) throw new ArgumentOutOfRangeException(nameof(i), $"FindAll<{typeof(T).Name}>() found {count} this frame, and row {i} was read");
            var e = r.Packet.Entity((int)entities[i]);
            return new global::PurrNet.Simulation.Entity(e.Birth, e.Lineage);
        }
    }
}
