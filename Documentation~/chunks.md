# Endless worlds (`Chunks`)

`Chunks` streams an endless world cut into grid cells (`Chunks.Size` metres wide), with separate `Dimension` layers (such as an overworld and an underworld). Each player only receives the chunks and entities near their viewer.

```csharp
using PurrNet.Simulation;
using UnityEngine;

public class WorldStreamer : SimulatedIdentity
{
    public Island islandPrefab;

    [On<Events.EarlySpawned>]
    void Configure()
    {
        Chunks.Size = 16f;
        Chunks.Linger = 10; // ticks an unoccupied chunk stays loaded before unloading
    }

    [On<Events.PlayerJoined>]
    void Join(Events.PlayerJoined e)
    {
        var viewer = GetComponent<PurrChunkViewer>();
        viewer.player = e.player; // required: an unset PlayerID does not keep chunks loaded
        viewer.radius = new Vector3Int(1, 0, 1);
        viewer.dimension = 0;
    }

    [On<Chunks.Loading>]
    static void OnChunkLoading(Chunks.Chunk chunk, WorldStreamer world)
    {
        if (chunk.at.y != 0) return;
        // Spawn a chunk-scoped entity (sets Visibility { group = chunk.group })
        var island = Spawn(world.islandPrefab, chunk.center, Quaternion.identity, chunk);
        island.chunkAt = chunk.at;
        island.dimension = chunk.dimension;
    }

    [On<Chunks.Unloading>]
    static void OnChunkUnloading(Chunks.Chunk chunk)
    {
        // Destroy chunk entities explicitly: chunk visibility does not auto-despawn them
        foreach (var island in FindAll<Island>())
            if (island.chunkAt == chunk.at && island.dimension == chunk.dimension)
                Destroy(island.gameObject);
    }
}
```

## Rules and notes

- **Assign `viewer.player`**: attach `PurrChunkViewer` to a player entity (works on `Transform` entities as well as `PurrRigidbody` / `CharacterController` bodies) and set `viewer.player = e.player` when the player joins. Viewers with `player == default` are ignored.
- **Dimensions**: change `viewer.dimension` to move a player between isolated dimensions; old-dimension chunks unload after `Chunks.Linger` ticks and new-dimension chunks fire `[On<Chunks.Loading>]`.
- **Visibility vs. destruction**: passing `chunk` to `Spawn(..., chunk)` or calling `Chunks.Attach(entity, chunk)` attaches `Visibility { group = chunk.group }` so only players near the chunk receive it over the wire. When the chunk unloads, destroy its entities explicitly in `[On<Chunks.Unloading>]` if you want them removed from the authoritative world.
- **State hiding & commands**: `Chunks` hides state from players via `Visibility`. Commands run on the server alone in state-hiding matches, and any local/verified events or `View(...)` lambdas they emit are journaled per permitted recipient; `Chunks` is mutually exclusive with `[assembly: Settings(..., hostMigration = true)]`.
