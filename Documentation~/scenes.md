# Which scenes a match plays

A scene with simulated objects in it is one of the match's scenes: every machine has the same ones loaded, and
their objects are the match's. Which those are:

- **A built player** starts the match in the first enabled scene of the build's list (File > Build Profiles).
- **Play in the editor** plays the scenes you have open that hold simulated objects, so you can press Play in any
  of them: the match starts with them, from its first tick, as a player build starts with its first scene. The
  build's first scene isn't loaded unless it's one of them. A match started again while you play
  (`Session.Leave(); Session.Start();`, or a change to the code the running match can't take) starts with them
  too. A level played from the editor while the build starts in a menu hears `Events.PlayerJoined` for the host in
  its own spawner.
- **A match started again keeps its scenes.** When this machine starts a new match (`Session.Leave();
  Session.Start();`, or a start after it left or was kicked) and the new match has a scene the last one had, that
  Unity scene stays loaded. Its plain objects are the ones they were, with their fields and what your C# did to
  them: a camera, a HUD, a menu script don't run `Awake` or `Start` again. Its simulated objects are the same
  GameObjects, now the new match's: hidden as the old match ends, shown again with the new match's values. What the
  old match spawned goes. A plain script that should start over with each match does that itself, in a local
  handler of `Events.Connected`, which runs as this machine is in a match.
- **A machine that joins** gets the match's scenes: the scene its own match had goes, and the host's are loaded.
  The objects of a scene that goes are destroyed and those of the new one made, plain scripts in it too: a menu
  script there starts again, and what it read from the command line (or a field) it reads again.
- **A scene you load yourself** (`SceneManager.LoadScene` from plain C#, a menu's scene) is this machine's alone:
  the match doesn't have it and doesn't load it on other machines. In simulated code `SceneManager` is refused.
- **Every scene the match loads** is in the build's list, or a player can't load it.

## A player's setup and the scene it is in

`Events.PlayerJoined` is heard by the objects in the match as someone joins, once. An object made later (a new
scene's spawner) doesn't hear it for those already there. Keep what spawns and tracks players in a scene the match
keeps, and find players with `FindAll<Player>()` rather than a list filled only as they joined.

## Starting over

A round or a restart puts objects back rather than loading the scene again: an event every object hears, and each
one puts itself back.

```csharp
public struct Restarted : IEvent { }

public class Crate : SimulatedIdentity
{
    public Vector3 home;

    [On<Events.EarlySpawned>] void Setup() => home = transform.position;

    [On<Restarted>] void Again()
    {
        transform.position = home;
        entity.Snap(); // shown there at once
    }
}

// Whoever ends the round:
foreach (var crate in FindAll<Crate>()) crate.entity.Send(new Restarted());
```

For an object with a dynamic `PurrRigidbody`, clear its velocities and move `rb.position` before calling `entity.Snap()`:

```csharp
[On<Restarted>] void Respawn()
{
    rb.linearVelocity = Vector3.zero;
    rb.angularVelocity = Vector3.zero;
    rb.position = home;
    entity.Snap(); // shown there in the next frame, never at the old place first
}
```

In a method that calls `entity.Snap()`, what you write to `rb.position` or `rb.rotation` is the object's `transform`
too, at that line: no `transform.position = home;` beside it. Elsewhere the `transform` follows the body as the
physics next steps, so an object moved without a `Snap` glides there.

## Putting an object under another

`transform.SetParent` works in simulated code as it does in Unity, for an object of the scene, a part of a prefab or
one the match spawned. Unity's hierarchy follows: the GameObject is under the new parent's on every machine, moves
with it, and is off while it is off.

```csharp
public class Hand : SimulatedIdentity
{
    public Crate held;

    [Command, WithOwnership]
    public void Take(Crate crate)
    {
        if (crate == null || held != null) return;
        held = crate;
        crate.transform.SetParent(transform, false);          // under the hand...
        crate.transform.localPosition = new Vector3(0, 1, 1); // ...here
    }

    [Command, WithOwnership]
    public void Drop()
    {
        if (held == null) return;
        held.transform.SetParent(null); // stays where it is in the world
        held = null;
    }
}
```

- **`SetParent(parent)` keeps the object's place in the world**, and **`SetParent(parent, false)` keeps its local
  place**, as in Unity. `transform.parent = parent` is the first.
- **The parent changes as the tick ends.** Code later in the same tick still finds the object under its old parent.
- **To set a local place with the parent, write `SetParent(parent, false)` first.** After `SetParent(parent)` the
  local place is worked out from the world's as the tick ends, which would undo a `localPosition` or `localRotation`
  written after it, so that is an error (PCS0589) at the `SetParent`.
- **Put back under the parent it had in the scene or the prefab**, the object is back where it was in Unity's
  hierarchy, under the same plain GameObjects and among the same siblings. So is one the match lets go of.
- **Destroying a parent destroys what is under it.** Call `SetParent(null)` first for what should stay.
