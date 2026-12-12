# Read-only data assets (`ScriptableObject`)

Reference a `ScriptableObject` asset on any `SimulatedIdentity` in the Inspector and read its fields directly inside `[Simulate]`, `[On<T>]`, or `[Command]` methods. During `PurrBuild`, each referenced asset is baked into deterministic read-only simulation data shared identically across every machine.

```csharp
[CreateAssetMenu(menuName = "Game/Machine Spec")]
public class MachineSpec : ScriptableObject
{
    public float baseSpeed = 6f;
    public int maxCharge = 12;
    public string label = "Kiln-Mk4";
    public float[] tierMultipliers = { 1f, 1.5f, 2.25f, 3f };
}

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

- **Supported field types**: numeric primitives (`int`, `float`, `bool`, etc.), `string`, Unity vectors/quaternions/colors, enums, nested `[Serializable]` structs, arrays (`float[]`, `int[]`, etc.), and references to other `ScriptableObject` assets.
- **Read-only in simulation**: simulated code reads asset fields; mutations to a `ScriptableObject` at runtime are not allowed inside simulated methods.
- **Null checks**: you can check whether the asset reference itself is set (`if (spec == null) return;`), while array fields on a baked `ScriptableObject` are never null — read `spec.tierMultipliers.Length` directly instead of checking `spec.tierMultipliers != null`.
