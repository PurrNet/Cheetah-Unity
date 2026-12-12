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
using UnityEngine;
using SimRandom = PurrNet.Simulation.Builtins.Random;

public class LootChest : SimulatedIdentity
{
    public SimRandom rng;   // no `= new SimRandom(1)` here: see below
    public int coins;
    public float bonus;

    [On<Events.EarlySpawned>]
    void Seed()
    {
        rng = new SimRandom(Random.Range(1, int.MaxValue)); // a seed of its own, the same on every machine
    }

    [Command, WithOwnership]
    public void Open()
    {
        coins += rng.NextInt(1, 7);          // 1 to 6
        bonus = rng.NextFloat(0.5f, 1.5f);
    }
}
```

**Seed it in `[On<Events.EarlySpawned>]`, never in the field's initializer.** Unity runs a field's initializer as plain C# while it makes the component, outside the match, where a generator can't be made: `public SimRandom rng = new SimRandom(1);` throws an `InvalidOperationException`. `[On<Events.EarlySpawned>]` runs in the match, once, before the object's first tick. Generators with the same seed roll the same numbers: seed each from the match's own `Random.Range`, as above, or with a number you chose where the rolls should be the same every match.

What it rolls:

| Call | Gives |
|---|---|
| `rng.NextInt(min, max)` | a whole number from `min` up to, not including, `max` |
| `rng.NextInt(max)` | ...from 0 |
| `rng.NextInt()` | any `int` |
| `rng.NextFloat(min, max)` | a number from `min` to `max` |
| `rng.NextFloat(max)`, `rng.NextFloat()` | ...from 0 to `max`, or to 1 |
| `rng.NextBool()` | `true` or `false` |
| `rng.NextFloat2Direction()`, `rng.NextFloat3Direction()` | a direction, of length 1 |
| `rng.NextQuaternionRotation()` | a rotation |

Each call moves the generator on, so call it on the field (`rng.NextInt(6)`). A copy (`var r = rng;`) rolls the same numbers again, and the field stays where it was.

- Never call `System.Random` in simulated code (its seed and state are outside the match).
- Calls to `UnityEngine.Random` inside `[View]`, `[On<T>, Local]`, or `View(() => ...)` stay on this machine only (visual randomness such as particle jitter).
