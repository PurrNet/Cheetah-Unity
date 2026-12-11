# Deterministic random numbers

Standard `UnityEngine.Random` calls inside `[Simulate]`, `[On<T>]`, and `[Command]` methods are lowered automatically to the match's deterministic PRNG: every machine rolls the exact same sequence, and rollback replays the exact same values.

```csharp
using PurrNet.Simulation;
using UnityEngine;

public class CoinSpawner : SimulatedIdentity
{
    public GameObject coinPrefab;
    public float arenaHalfSize = 8f;

    [Simulate]
    void SpawnCheck()
    {
        float x = Random.Range(-arenaHalfSize, arenaHalfSize);
        float z = Random.Range(-arenaHalfSize, arenaHalfSize);
        int kind = Random.Range(0, 3); // int overload is [min, max), same as Unity
        if (Random.value < 0.05f)
            Instantiate(coinPrefab, new Vector3(x, 0.5f, z), Quaternion.identity);
    }
}
```

## What lowers from `UnityEngine.Random`

- `Random.Range(float min, float max)` and `Random.Range(int min, int max)`
- `Random.value` (`[0, 1]`), `Random.insideUnitCircle`, `Random.insideUnitSphere`, `Random.onUnitSphere`, `Random.rotation`, `Random.rotationUniform`
- There is no name collision with `PurrNet.Simulation` — use `UnityEngine.Random` directly.

## Independent per-entity stream (`PurrNet.Simulation.Builtins.Random`)

When you want an independent deterministic generator stored as a field (for example, procedural loot or AI that shouldn't shift when other entities roll), use `PurrNet.Simulation.Builtins.Random`:

```csharp
using PurrNet.Simulation;
using SimRandom = PurrNet.Simulation.Builtins.Random;

public class LootChest : SimulatedIdentity
{
    public SimRandom rng = SimRandom.CreateFromIndex(1);

    [On<Events.EarlySpawned>]
    void Seed()
    {
        rng = SimRandom.CreateFromIndex((uint)entity.birth);
    }
}
```

- Never call `System.Random` in simulated code (its seed and state are outside the match).
- Calls to `UnityEngine.Random` inside `[View]`, `[On<T>, Local]`, or `View(() => ...)` stay on this machine only (visual randomness such as particle jitter).
