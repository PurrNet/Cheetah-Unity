// What the runner offers a game's [Worker] methods (Runtime/CSharp/PurrIdentities.Workers.cs, which knows the API
// those are written against and this assembly doesn't): long work on the game's worker threads, started by plain C#
// (purr/embed.h, purr_embed_work). A worker's inputs are written as a value of the local state is (PurrLocalWriter),
// and its result is read as a frame's packet is. notes/csharp/workers.md, notes/language/embed-workers.md.

using System;

namespace PurrNet.Cheetah.Unity
{
    public sealed unsafe partial class PurrRunner
    {
        // Each frame, once the frame's entities are placed and their classes' fields stored, before the frame's plain
        // views run: where the work that came back is handed to what awaits it, so a [View] that waited is run again
        // in the frame its result is there. With nothing waiting it returns at once.
        internal static Action<PurrRunner> WorkDone;

        PurrLocalWriter workWriter;
        readonly PurrPacket workPacket = new PurrPacket();

        // A worker's inputs, begun: `size` zeroed bytes of their type, and what writes their text and containers
        internal byte* WorkBegin(int size, out PurrLocalWriter writer)
        {
            writer = workWriter ??= new PurrLocalWriter(this);
            return writer.BeginField(size);
        }

        // Starts the schema's worker `worker` with the inputs begun (none, for one that takes nothing): the work's
        // number, 0 where the game didn't take it
        internal ulong WorkStart(int worker, int priority, bool inputs)
        {
            if (embed == IntPtr.Zero) return 0;
            if (!inputs || workWriter == null) return library.Work(embed, (uint)worker, (uint)priority, null, 0);
            var bytes = workWriter.Bytes(out var size);
            return library.Work(embed, (uint)worker, (uint)priority, bytes, size);
        }

        // The next work that stopped being pending since this was last asked: 0 for none
        internal ulong WorkNext() => embed != IntPtr.Zero ? library.WorkNext(embed) : 0;

        // What became of it (purr_embed_work_state). With a result (2), the packet that holds it and where its value
        // of the schema's type `type` is, until the next result is asked for or the work is ended
        internal int WorkResult(ulong work, int type, out PurrPacket packet, out byte* value, out uint stride)
        {
            packet = null;
            value = null;
            stride = 0;
            if (embed == IntPtr.Zero) return 0;
            byte* bytes = null;
            uint size = 0;
            var state = library.WorkResult(embed, work, &bytes, &size);
            if (state == 2 && type >= 0 && bytes != null && workPacket.Read(bytes, size))
            {
                packet = workPacket;
                value = workPacket.Singleton((uint)type, out stride);
            }
            return state;
        }

        internal void WorkEnd(ulong work)
        {
            if (embed != IntPtr.Zero) library.WorkEnd(embed, work);
        }

        internal void WorkPriority(ulong work, int priority)
        {
            if (embed != IntPtr.Zero) library.WorkPriority(embed, work, (uint)priority);
        }
    }
}
