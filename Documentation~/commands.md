# Commands and ownership

A `[Command]` method is how plain C# (UI buttons, menus, chat, editor/PlayMode tests) asks the simulation to do something.
When plain C# calls a `[Command]` method, it does not run locally: it sends a command over the match's network so every
machine runs it on the same tick.

## Declaring a command

Every command comes from a player, so the compiler requires you to say who is allowed to send it — either with
`[WithOwnership]` (only this object's owner) or by taking `[Sender] PlayerID sender = default` and checking it yourself:

```csharp
using PurrNet;
using PurrNet.Simulation;

public partial class PlatformPlayer : SimulatedIdentity
{
    public string displayName = "Player";

    // Only the player who owns this entity may rename it
    [Command, WithOwnership]
    public void Rename(string newName)
    {
        if (string.IsNullOrWhiteSpace(newName)) return;
        displayName = newName;
    }

    // Or inspect the sender yourself (for example, host-only or team checks)
    [Command]
    public void RequestReset([Sender] PlayerID sender = default)
    {
        if (sender != owner) return;
        // reset state...
    }
}
```

## Calling commands from UI and tests

Call the `[Command]` method directly from any plain `MonoBehaviour`, UI button callback, `[View]` method, or PlayMode test:

```csharp
public class Hud : MonoBehaviour
{
    public void OnRenameClicked(PlatformPlayer me, string text)
    {
        me.Rename(text);
    }

    public void OnSlowMoClicked(MatchManager manager)
    {
        manager.ToggleSlowMo();
    }
}
```

You do not need to pass the `[Sender]` argument at the call site — leave it as `= default`, and the simulation fills in
the player who sent the command.
