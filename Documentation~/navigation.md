# Navigation (`Navigation.NavMesh`)

Deterministic pathfinding over walkable triangle surfaces (`packages/navigation`). Every machine produces bit-identical paths, raycasts, and nearest points with no dependency on `UnityEngine.AI`.

```csharp
using System.Collections.Generic;
using PurrNet.Simulation;
using UnityEngine;

public class ArenaNav : SimulatedIdentity
{
    public Navigation.NavMesh nav;

    [On<Events.EarlySpawned>]
    void BuildNav()
    {
        var mesh = new Geometry.Mesh();
        mesh.AddGrid(Vector3.zero, new Vector2(20f, 20f), new Vector2Int(8, 8));
        nav = Navigation.NavMesh.FromMesh(mesh);
    }

    Navigation.PathStatus Plot(Vector3 from, Vector3 to, List<Vector3> corners)
    {
        return nav.FindPath(from, to, corners);
    }
}
```

## API

- **`Navigation.NavMesh`**: struct holding `vertices` (`List<Vector3>`), `indices` (`List<int>`), `areas` (`List<int>`, 0 to 31), `costs` (`List<float>`, ≥ 1 per area), and `built` (`bool`).
  - `Navigation.NavMesh.FromMesh(Geometry.Mesh mesh)`: builds a ready-to-query `NavMesh` from a procedural mesh.
  - `nav.Build()`: builds triangle adjacency and spatial buckets (`true` on success).
  - `nav.TriangleCount()`: number of triangles in the mesh.
  - `nav.FindPath(from, to, corners)` / `nav.FindPath(from, to, mask, corners)`: runs `Nearest(from, mask)` and `Nearest(to, mask)` before A* + funnel + straightening into `corners`, returning `Navigation.PathStatus` (`Complete`, `Partial`, `Invalid`). Note: if `to` lies directly inside an excluded area, `Nearest(to, mask)` snaps `to` onto the nearest allowed triangle and returns `Complete` to that border; `Partial` is returned when `to` resolves to an allowed triangle that is unreachable across an excluded barrier (e.g. a locked doorway strip separating two Area 0 rooms).
  - `nav.Nearest(point, out Vector3 onSurface)` / `nav.Nearest(point, mask, out Vector3 onSurface)`: returns triangle index (`-1` if none) and closest walkable point.
  - `nav.Raycast(from, to, out Vector3 hit)` / `nav.Raycast(from, to, mask, out Vector3 hit)`: returns `true` when the ray leaves the walkable surface (`hit` = boundary point).
