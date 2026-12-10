using System;

namespace PurrNet.Simulation.Unity
{
    // What the editor's inspector reads and changes (notes/unity/inspect.md): the whole state the last frame showed, as a
    // packet of its own beside the frame's view packet, and a field of it changed, the match's through the machine that
    // runs it, this machine's own at once.
    public sealed unsafe partial class PurrRunner
    {
        PurrPacket inspected;
        int inspectedFrame = -1;

        // Every entity, component and singleton of the match and of this machine's local state, as the last frame showed
        // them: the tick itself (not blended toward the next), or the tick time travel shows. Read once a frame however
        // often it's asked; null outside a running game, or for a packet of another build.
        public PurrPacket Inspect()
        {
            if (embed == IntPtr.Zero || Schema == null) return null;
            var frame = UnityEngine.Time.frameCount;
            if (frame == inspectedFrame) return inspected;
            inspectedFrame = frame;
            inspected ??= new PurrPacket();
            uint size = 0;
            var bytes = library.Inspect(embed, &size);
            if (bytes == null || !inspected.Read(bytes, size) || inspected.SchemaHash != Schema.Hash) return inspected = null;
            return inspected;
        }

        // The packet read again at the next call, as after a change
        public void InspectAgain()
        {
            inspectedFrame = -1;
        }

        // Changes the field at `offset` of the match's component `type` of `entity` (none for the singleton `type`): `value`
        // laid out as the inspected packet has it, its text and containers after it (PurrInspectWriter). The tick shown
        // while paused, else the latest, is written and the match goes on from it as ContinueFromHere goes on; a paused
        // match stays paused. False on a machine that doesn't run the match, while a recording shows, or for bytes that
        // aren't the field's.
        public bool SetMatchField(int type, uint offset, PurrEntityId entity, byte[] value)
        {
            if (embed == IntPtr.Zero || value == null || value.Length == 0) return false;
            bool done;
            fixed (byte* p = value) done = library.MatchField(embed, (uint)type, offset, entity.birth, entity.lineage, p, (uint)value.Length) != 0;
            fixed (PurrTravel* t = &travel) library.Travel(embed, t);
            InspectAgain();
            return done;
        }

        // ...and a field of this machine's local state, written at once: `type` the local fields' own type (a match
        // component's or singleton's local part, of `birth`/`lineage` or none), a local singleton's, or a component of
        // the local entity `birth`/`lineage`
        public bool SetLocalField(int type, uint offset, ulong birth, ulong lineage, byte[] value)
        {
            if (embed == IntPtr.Zero || value == null || value.Length == 0) return false;
            bool done;
            fixed (byte* p = value) done = library.LocalField(embed, (uint)type, offset, birth, lineage, p, (uint)value.Length) != 0;
            InspectAgain();
            return done;
        }
    }
}
