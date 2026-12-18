<!-- Written by the framework's docs tool from its shared page commands.md: edit that page and write it again, not this file. -->

# Commands and ownership

A button, a menu, a chat box or a test is this machine's code: it can't change the match by itself. It sends a
**command**. The command goes to the match, and every machine runs it on the same tick, with the player who sent it.

Every command says who may send it:

- **Only the owner** of the object it is called on (see [owners](spawning.md)). Use this for what a player does to
  their own things.
- **Any player**, with the sender handed to the command. Check the sender yourself before acting: a cheater can send
  any command with any values.

A command with neither is refused.

```csharp
using PurrNet;

public partial class Racer : SimulatedIdentity
{
    public string displayName = "Player";
    public bool taken;
    public int cheers;
    public PlayerID lastCheer;

    // Only the player who owns this racer may rename it
    [Command, WithOwnership]
    public void Rename(string newName)
    {
        if (newName.Length == 0 || newName.Length > 16) return;
        displayName = newName;
    }

    // Any player may take a racer nobody has taken
    [Command]
    public void Claim([Sender] PlayerID sender = default)
    {
        if (taken) return;
        taken = true;
        GiveOwnership(sender);
    }

    // Any player may cheer, and the racer keeps who did last
    [Command]
    public void Cheer([Sender] PlayerID sender = default)
    {
        cheers++;
        lastCheer = sender;
    }
}
```

## Sending a command from this machine's code

Call the command from plain code, as a method of the object. The call doesn't run the command's code there and then:
it sends the command, and the match runs it on every machine at a tick. A field the command changes has its new value
from that tick on, not right after the call. The sender isn't passed: the match fills it in.

```csharp
public class Hud : MonoBehaviour
{
    public Racer racer;

    public void OnRenameClicked(string text) => racer.Rename(text);
    public void OnClaimClicked() => racer.Claim();
    public void OnCheerClicked() => racer.Cheer();
}
```

A `[View]` method can call a command too, and so can a PlayMode test. On an object that has no entity in the match, or
with no game running, the call sends nothing and the Console says why, once for each command.

`[Sender] PlayerID sender = default` goes last, after the parameters the caller passes: with `= default` plain code
leaves it out, and C# puts a parameter with a default after the others. Whatever a caller passes there isn't sent: the
match puts in the player who sent the command.

## What a command can carry

Numbers, bools, enums, text, vectors, an entity, and your game's `ScriptableObject` assets. A list or a struct of your
own can't be sent from plain C# yet: that is a warning when it compiles, and such a call sends nothing.

Held input (moving, a trigger held down) isn't a command: it is [input](input.md), sent every tick.

A command may also change who sees what: a hand of cards shown to everyone when its player folds, the table's cards
for the players who sat down. [Hiding state from players](visibility.md#audiences-of-several-players) has a
turn-based card table built of commands and audiences.

## Refused

- A `[Command]` with neither `[Sender]` nor `[WithOwnership]` (PCS0036). The quick fix adds
  `[Sender] PlayerID sender = default`.

- Plain C# that writes a match field (PCS0506): make the write a `[Command]` and call it there, or make the field
  `[Local]` if only this machine needs it.
