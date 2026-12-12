# Procedural geometry (`Geometry.Mesh` and `PurrMeshCollider`)

Build deterministic 3D meshes inside simulated code with `Geometry.Mesh` and assign them directly to static physics colliders with `PurrMeshCollider`.

```csharp
using PurrNet.Simulation;
using UnityEngine;

public class ProceduralIsland : SimulatedIdentity
{
    public bool built;
    public int triangles;

    [Simulate]
    void BuildOnce()
    {
        if (built) return;
        built = true;

        var mesh = new Geometry.Mesh();
        mesh.AddBox(Vector3.zero, new Vector3(12f, 1f, 12f));
        mesh.AddCylinder(new Vector3(0f, 1.5f, 0f), 1.5f, 2f, 8);
        mesh.Weld(0.001f);
        mesh.RecalculateNormals();

        var bounds = mesh.GetBounds();
        triangles = mesh.TriangleCount();

        var col = GetComponent<PurrMeshCollider>();
        col.Set(mesh);
    }
}
```

## Mesh builder methods

- `AddBox(center, size)`, `AddSphere(center, radius, stacks, slices)`, `AddCylinder(center, radius, height, sides)`, `AddGrid(center, size, cells, heights)`
- `Append(otherMesh)`, `Transform(position, rotation, scale)`, `Weld(tolerance)`, `FlipWinding()`, `RecalculateNormals()`, `RecalculateTangents()`
- `TriangleCount()`, `GetBounds()` (`bounds.Center()`, `bounds.Extents()`), `Valid()`

## Collider requirements

- `PurrMeshCollider` attaches a deterministic Box3D triangle mesh collider to a **static** body (`Static` collider with no dynamic `PurrRigidbody`). Dynamic or kinematic bodies ignore `MeshCollider` shapes in Box3D.
- Call `col.Set(mesh)` (or `col.Set(vertices, indices)`) to update the collider at runtime; call `col.Clear()` to clear it.
- To walk AI over procedural geometry, pass the same `Geometry.Mesh` to `Navigation.NavMesh.FromMesh(mesh)` (see [Navigation](navigation.md)).
