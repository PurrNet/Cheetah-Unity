# Long work on another thread (`[Worker]`)

Building a chunk's mesh or a large level can take longer than a frame. Put that work in a `[Worker]` method and it
runs on another thread, so the game doesn't stutter. It's for what this machine shows, not for the match itself.

```csharp
using System.Collections.Generic;
using UnityEngine;
using PurrNet.Cheetah;

public struct ChunkInput
{
    public int seed;
    public int size;
}

public struct ChunkMesh
{
    public List<Vector3> vertices;
    public List<int> triangles;
}

public class Chunk : SimulatedIdentity
{
    public int seed = 1;
    public MeshFilter filter;
    [Local] public int built;
    [Local] public bool building;

    // Another thread. It only has what you pass it
    [Worker]
    static ChunkMesh BuildMesh(ChunkInput input)
    {
        var mesh = new ChunkMesh { vertices = new List<Vector3>(), triangles = new List<int>() };
        for (int z = 0; z <= input.size; z++)
            for (int x = 0; x <= input.size; x++)
                mesh.vertices.Add(new Vector3(x, Mathf.PerlinNoise(input.seed + x * 0.1f, z * 0.1f) * 4, z));
        for (int z = 0; z < input.size; z++)
            for (int x = 0; x < input.size; x++)
            {
                int i = z * (input.size + 1) + x;
                mesh.triangles.AddRange(new[] { i, i + input.size + 1, i + 1, i + 1, i + input.size + 1, i + input.size + 2 });
            }
        return mesh;
    }

    // This machine's code, which can wait
    [Local]
    async PurrTask Rebuild()
    {
        building = true;
        int from = seed;
        var made = await PurrTask.Run(BuildMesh, new ChunkInput { seed = from, size = 32 });

        // Back on Unity's thread, so Unity's objects work again
        var mesh = new Mesh();
        mesh.SetVertices(made.vertices);
        mesh.SetTriangles(made.triangles, 0);
        mesh.RecalculateNormals();
        filter.mesh = mesh;
        built = from;
        building = false;
    }

    [View] void Show() { if (built != seed && !building) _ = Rebuild(); } // _: not waited for here
}
```

## What to know

- **The worker gets copies.** Changing a list after you pass it doesn't affect the worker. Large lists take time to
  copy, so pass only what it needs.
- **A worker can't use Unity's objects, the match, `Time`, `Random` or static fields that change.** Read what you need
  first and pass it in. `Mathf`, vectors and `Debug.Log` are fine. The error names the line.
- **A worker takes and returns values**: numbers, text, structs, arrays, lists, dictionaries and sets. It takes up to
  four; put more in a struct.
- **If the object is destroyed or starts showing another entity, the result is dropped** and the method doesn't go on.
- **An exception in a worker is thrown at the `await`.**
- **On the web there are no threads**, so the work runs at once, on that frame.

## Where you can start one

Start a worker in a `[Local] async PurrTask` method, and call that from a `[View]`, an `[On<T>, Local]` method or plain
Unity code. Simulated code can't start one, because each machine would finish at a different time. For a level that
must be the same for everyone, build it in simulated code from the match's seed
([Procedural geometry](geometry.md)).
