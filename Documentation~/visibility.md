# State hiding (`Visibility`, `Audience`, `VisibilityGroup`)

Keep per-player secrets (cards, spy intel, private inventories) and team-only entities off unauthorized clients' network streams. Hidden data is stripped on the server before snapshots and deltas are serialized.

```csharp
using PurrNet.Simulation;

public struct SecretIntel : IComponent
{
    public int vaultCode;
}

public class SpyAgent : SimulatedIdentity
{
    [On<Events.Spawned>]
    void SetupSecret()
    {
        AddComponent(new SecretIntel { vaultCode = 7331 });
        var vis = new Visibility();
        vis.Set<SecretIntel>(Audience.Only(owner));
        AddComponent(vis);
    }
}
```

## Shared groups (`VisibilityGroup`)

```csharp
var group = Visibility.CreateGroup(Audience.None);
var clue = Spawn(new VaultClue(), new Visibility { group = group });

// Later, grant clearance dynamically:
var aud = Audience.Only(sender);
Visibility.Set(group, aud); // Fires [On<Events.Shown>, Local] on newly seeing clients

// Revoke or destroy (stale group handles remain restricted, never public):
Visibility.Set(group, Audience.None); // Fires [On<Events.Hidden>, Local]
Visibility.DestroyGroup(group);
```

## Key rules

- **Listen-host vs. remote clients**: in single-player or listen-host Play Mode, the host runs the authoritative server world and sees every entity/component locally. Remote clients (connected to a listen host or a dedicated server) receive only entities and components permitted by their `Audience`. Use a dedicated server when no player should hold server authority.
- **Mutually exclusive with `hostMigration = true`**: because no client has the full match world, matches that hide state cannot migrate hosts.
- **Commands run server-only**: inside a match that hides state, `[Command]` runs on the server alone; local/`[Verified]` events and `View(...)` lambdas emitted on visible or global targets are server-journaled to permitted clients automatically (hidden entities' events are never sent to unauthorized players).
- **Struct component updates**: `GetComponent<Visibility>()` on `Entity` returns by value — update an existing `Visibility` component via a `ref Visibility` parameter in `[Simulate]` / `[On<T>]`, or attach a new `Visibility` component with `AddComponent(vis)`.
