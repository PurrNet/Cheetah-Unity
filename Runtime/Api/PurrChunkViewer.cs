// Chunk streaming viewer on a player's entity: lowers to Chunks.Viewer.
// notes/chunks.md, notes/csharp-surface.md (ah).

using UnityEngine;

namespace PurrNet.Simulation
{
    [DisallowMultipleComponent]
    [AddComponentMenu("PurrNet Simulation/Purr Chunk Viewer")]
    public sealed class PurrChunkViewer : MonoBehaviour, IComponent
    {
        public PlayerID player;
        public int dimension;
        public Vector3Int radius = new Vector3Int(2, 1, 2);
    }
}
