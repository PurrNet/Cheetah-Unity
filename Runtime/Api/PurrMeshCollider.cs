// Runtime procedural triangle-mesh collider for simulated code: lowers to Box3D.MeshCollider.
// Attach to a GameObject or spawn in simulated code, then call Set(mesh) or Set(vertices, indices).
// notes/geometry.md, notes/csharp-surface.md (ag).

using System.Collections.Generic;
using UnityEngine;

namespace PurrNet.Simulation
{
    [DisallowMultipleComponent]
    [AddComponentMenu("PurrNet Simulation/Purr Mesh Collider")]
    public sealed class PurrMeshCollider : MonoBehaviour, IComponent
    {
        public void Set(Geometry.Mesh mesh) => throw PlainCSharp.Simulated("PurrMeshCollider.Set");
        public void Set(List<Vector3> vertices, List<int> indices) => throw PlainCSharp.Simulated("PurrMeshCollider.Set");
        public void Clear() => throw PlainCSharp.Simulated("PurrMeshCollider.Clear");
    }
}
