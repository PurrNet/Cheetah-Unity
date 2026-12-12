// Deterministic navigation mesh (`Navigation.NavMesh`, `Navigation.PathStatus`) in simulated code:
// lowers to packages/navigation (`Navigation.NavMesh`, `Navigation.PathStatus`).
// notes/navigation.md.

using System.Collections.Generic;
using UnityEngine;

namespace PurrNet.Simulation
{
    public static class Navigation
    {
        public enum PathStatus
        {
            Complete = 0,
            Partial = 1,
            Invalid = 2,
        }

        public struct NavMesh
        {
            public List<Vector3> vertices;
            public List<int> indices;
            public List<int> areas;
            public List<float> costs;
            public bool built;

            public int TriangleCount() => throw PlainCSharp.Simulated("Navigation.NavMesh.TriangleCount");
            public bool Build() => throw PlainCSharp.Simulated("Navigation.NavMesh.Build");
            public int Nearest(Vector3 p, int mask, out Vector3 point) => throw PlainCSharp.Simulated("Navigation.NavMesh.Nearest");
            public int Nearest(Vector3 p, out Vector3 point) => throw PlainCSharp.Simulated("Navigation.NavMesh.Nearest");
            public PathStatus FindPath(Vector3 from, Vector3 to, int mask, List<Vector3> corners) => throw PlainCSharp.Simulated("Navigation.NavMesh.FindPath");
            public PathStatus FindPath(Vector3 from, Vector3 to, List<Vector3> corners) => throw PlainCSharp.Simulated("Navigation.NavMesh.FindPath");
            public bool Raycast(Vector3 from, Vector3 to, int mask, out Vector3 hit) => throw PlainCSharp.Simulated("Navigation.NavMesh.Raycast");
            public bool Raycast(Vector3 from, Vector3 to, out Vector3 hit) => throw PlainCSharp.Simulated("Navigation.NavMesh.Raycast");
            public static NavMesh FromMesh(Geometry.Mesh mesh) => throw PlainCSharp.Simulated("Navigation.NavMesh.FromMesh");
        }
    }
}
