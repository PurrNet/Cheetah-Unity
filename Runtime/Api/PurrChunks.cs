// Endless worlds & chunk streaming in simulated code: lowers to packages/chunks.
// notes/chunks.md, notes/csharp-surface.md (ah).

using UnityEngine;

namespace PurrNet.Simulation
{
    public static class Chunks
    {
        /// <summary>Sent to a chunk on the tick it is created: populate its entities with <c>inChunk: chunk</c>.</summary>
        public struct Loading : IEvent { }

        /// <summary>Sent to a chunk once no viewer has been near it for <see cref="Linger"/> ticks.</summary>
        public struct Unloading : IEvent { }

        /// <summary>Side length of a chunk in metres (default 16).</summary>
        public static float Size
        {
            get => throw PlainCSharp.Simulated("Chunks.Size");
            set => throw PlainCSharp.Simulated("Chunks.Size");
        }

        /// <summary>Ticks an empty chunk stays loaded before unloading (default 60).</summary>
        public static int Linger
        {
            get => throw PlainCSharp.Simulated("Chunks.Linger");
            set => throw PlainCSharp.Simulated("Chunks.Linger");
        }

        /// <summary>The integer chunk coordinate containing <paramref name="position"/>.</summary>
        public static Vector3Int ChunkAt(Vector3 position, float size) => throw PlainCSharp.Simulated("Chunks.ChunkAt");

        /// <summary>Scopes <paramref name="target"/>'s network visibility to <paramref name="chunk"/>'s audience.</summary>
        public static void Attach(Entity target, Chunk chunk) => throw PlainCSharp.Simulated("Chunks.Attach");

        /// <summary>Scopes <paramref name="target"/>'s network visibility to <paramref name="chunk"/>'s audience.</summary>
        public static void Attach(SimulatedIdentity target, Chunk chunk) => throw PlainCSharp.Simulated("Chunks.Attach");
    }

    /// <summary>A loaded streaming chunk (lowers to <c>Chunks.Chunk</c>).</summary>
    public struct Chunk
    {
        public Vector3Int At;
        public int Dimension;
        public VisibilityGroup Group;
        public Audience Audience;
        public int Seen;
        public bool Unloading;

        /// <summary>World-space center of this chunk (<c>(At + 0.5) * Chunks.Size</c>).</summary>
        public Vector3 Center => throw PlainCSharp.Simulated("Chunk.Center");

        /// <summary>Stable storage key for this chunk coordinate and dimension.</summary>
        public string Key => throw PlainCSharp.Simulated("Chunk.Key");
    }
}
