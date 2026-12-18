<!-- Written by the framework's docs tool from its shared page scriptable-objects.md: edit that page and write it again, not this file. -->

# Read-only data assets (ScriptableObject)

Reference a `ScriptableObject` asset on any `SimulatedIdentity` in the Inspector and read its fields directly inside
`[Simulate]`, `[On<T>]`, or `[Command]` methods. When purr builds the game, each referenced asset is baked into
read-only data the match holds, the same on every machine.

```csharp
[CreateAssetMenu(menuName = "Game/Machine Spec")]
public class MachineSpec : ScriptableObject
{
    public float baseSpeed = 6f;
    public int maxCharge = 12;
    public string label = "Kiln-Mk4";
    public float[] tierMultipliers = { 1f, 1.5f, 2.25f, 3f };
}
```

A simulated class holds one in a field, set in the Inspector:

```csharp
public class Forge : SimulatedIdentity
{
    public MachineSpec spec;
    public int tier;
    public float effectiveSpeed;

    [Simulate]
    void Step()
    {
        if (spec == null) return;
        int idx = Mathf.Clamp(tier, 0, spec.tierMultipliers.Length - 1);
        effectiveSpeed = spec.baseSpeed * spec.tierMultipliers[idx];
    }
}
```

- **Field types**: numbers and `bool`, `string`, Unity's vectors, quaternions and colors, enums, nested
  `[Serializable]` structs, arrays (`float[]`, `int[]`), and references to other `ScriptableObject` assets.
- **Read-only in the match**: simulated code reads an asset's fields. Changing a `ScriptableObject` inside a simulated
  method is refused.
- **Null checks**: you can check whether the asset reference itself is set (`if (spec == null) return;`). An array
  field of a baked asset is never null: read `spec.tierMultipliers.Length` directly instead of checking
  `spec.tierMultipliers != null`.
