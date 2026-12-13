using System;
using PurrNet.Simulation.Unity;

namespace PurrNet.Simulation.Editor
{
    // What the editors of a match say to each other about the host's edits, over the match's own connection in
    // reliable ordered messages. Nothing here is a secret or proves who sent it: that is the connection's, and a
    // follower runs nothing before its developer said yes (PurrRemotePlay). The transport says which peer it is from,
    // and a client hears its host alone.
    internal static class PurrPlayPacket
    {
        internal enum Kind : byte { Hello, Welcome, Ask, Accept, Decline, Begin, Data, Ready, Failed, Commit, Cancel, Applied }
        const int Header = 4 + 1 + 4;
        internal const int Chunk = 780; // With the header it fits the smallest match transport (800)

        internal static byte[] Write(Kind kind, int round, byte[] body = null, int at = 0, int length = 0)
        {
            var packet = new byte[Header + length];
            BitConverter.GetBytes(PlayLink.Magic).CopyTo(packet, 0);
            packet[4] = (byte)kind;
            BitConverter.GetBytes(round).CopyTo(packet, 5);
            if (length > 0) Buffer.BlockCopy(body, at, packet, Header, length);
            return packet;
        }

        internal static bool Read(byte[] packet, out Kind kind, out int round, out ArraySegment<byte> body)
        {
            kind = default;
            round = 0;
            body = default;
            if (packet.Length < Header || packet.Length > Header + Chunk || packet[4] > (byte)Kind.Applied) return false;
            kind = (Kind)packet[4];
            round = BitConverter.ToInt32(packet, 5);
            body = new ArraySegment<byte>(packet, Header, packet.Length - Header);
            return true;
        }
    }
}
