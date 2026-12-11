# Simulated class inheritance

A simulated class can derive from another simulated class (including `abstract` base classes):

```csharp
using PurrNet.Simulation;
using UnityEngine;

public abstract partial class Pickup : SimulatedIdentity
{
    public abstract void ApplyEffect(PlatformPlayer player);

    void OnTriggerEnter2D(Collider2D other)
    {
        if (other.TryGetComponent(out PlatformPlayer player))
        {
            ApplyEffect(player);
            Destroy(gameObject);
        }
    }
}

public partial class Coin : Pickup
{
    public int bonusPoints = 5;

    public override void ApplyEffect(PlatformPlayer player)
    {
        player.AddScore(bonusPoints);
    }
}

public partial class JumpBoost : Pickup
{
    public float duration = 5f;

    public override void ApplyEffect(PlatformPlayer player)
    {
        player.ApplyJumpBoost(duration);
    }
}
```

## How inheritance works in the match

- **Components**: Each class in the hierarchy becomes a component holding the fields it declares. An entity of a subclass
  (`Coin`) holds both `Pickup` and `Coin`.
- **Queries (`FindAll<Base>()`)**: `Match.FindAll<Pickup>()` (in simulated code and plain C#) finds all active `Coin` and
  `JumpBoost` entities. You can test subclasses with `if (pickup is Coin coin)`.
- **Overrides**: `virtual` and `abstract` methods dispatch to the entity's concrete subclass body, both when called on
  `this` (inside a base class method like `Pickup.OnTriggerEnter2D`) and when called through a base-type reference.
- **No hiding (`new`)**: Hiding a base member without `override` is refused (`PCS0501`) — mark the base `virtual` and use
  `override`, or give the member its own name.
