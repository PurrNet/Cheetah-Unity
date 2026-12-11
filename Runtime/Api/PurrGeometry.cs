// Procedural geometry in simulated code: lowers to packages/geometry (`Geometry.Mesh`, `Geometry.Bounds`).
// Deterministic on every machine so procedural meshes built from the match's seed match bit-for-bit.
// notes/geometry.md, notes/csharp-surface.md (ag).

using System.Collections.Generic;
using UnityEngine;

namespace PurrNet.Simulation
{
    public static class Geometry
    {
        public struct Bounds
        {
            public Vector3 min;
            public Vector3 max;
            public bool empty;

            public Vector3 Center() => throw PlainCSharp.Simulated("Geometry.Bounds.Center");
            public Vector3 Extents() => throw PlainCSharp.Simulated("Geometry.Bounds.Extents");
        }

        public struct Mesh
        {
            public List<Vector3> vertices;
            public List<Vector3> normals;
            public List<Vector4> tangents;
            public List<Vector2> uvs;
            public List<int> indices;

            public int TriangleCount() => throw PlainCSharp.Simulated("Geometry.Mesh.TriangleCount");
            public void Clear() => throw PlainCSharp.Simulated("Geometry.Mesh.Clear");
            public Bounds GetBounds() => throw PlainCSharp.Simulated("Geometry.Mesh.GetBounds");
            public bool Valid() => throw PlainCSharp.Simulated("Geometry.Mesh.Valid");
            public bool AddBox(Vector3 center, Vector3 size) => throw PlainCSharp.Simulated("Geometry.Mesh.AddBox");
            public bool AddGrid(Vector3 center, Vector2 size, Vector2Int cells, List<float> heights = null) => throw PlainCSharp.Simulated("Geometry.Mesh.AddGrid");
            public bool AddSphere(Vector3 center, float radius, int segments, int rings) => throw PlainCSharp.Simulated("Geometry.Mesh.AddSphere");
            public bool AddCylinder(Vector3 center, float radius, float height, int segments) => throw PlainCSharp.Simulated("Geometry.Mesh.AddCylinder");
            public void Append(Mesh other) => throw PlainCSharp.Simulated("Geometry.Mesh.Append");
            public int Weld(float tolerance = 0f) => throw PlainCSharp.Simulated("Geometry.Mesh.Weld");
            public void RecalculateNormals() => throw PlainCSharp.Simulated("Geometry.Mesh.RecalculateNormals");
            public bool RecalculateTangents() => throw PlainCSharp.Simulated("Geometry.Mesh.RecalculateTangents");
            public void Transform(Vector3 offset, Quaternion rotation, Vector3 scale) => throw PlainCSharp.Simulated("Geometry.Mesh.Transform");
            public void FlipWinding() => throw PlainCSharp.Simulated("Geometry.Mesh.FlipWinding");
        }
    }
}
