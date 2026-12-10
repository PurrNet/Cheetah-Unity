# PurrNet Simulation

Your game's C# runs as a deterministic match inside Unity. Every machine runs the same match, with the server in
charge, prediction and rollback, and the world checked every tick. You write Unity's C# as you know it. A script is
part of the match when its class derives from `SimulatedIdentity` instead of `MonoBehaviour`.

## Getting started

You need Unity 6000.0 or newer, and [PurrNet](https://github.com/PurrNet/PurrNet) 1.26 or newer in the project.

### 1. Install

In Window > Package Manager, press **+** > **Install package from git URL...** and add:

```
https://github.com/PurrNet/PurrFramework-Unity.git
```

To pin a release, add its tag: `https://github.com/PurrNet/PurrFramework-Unity.git#v0.2.0`.

The `purr` command, which builds your game, comes with the package. The editor downloads the right version the first
time it needs it, and Play waits until it is there.

### 2. Write a simulated script

A player who moves with WASD or the arrow keys:

```csharp
using PurrNet.Simulation;
using UnityEngine;

public class Mover : SimulatedIdentity
{
    public float speed = 5;

    // Once a tick, on every machine, with the input of the player who owns it
    [Simulate, With(typeof(Owner))]
    void Move()
    {
        var input = new Vector3(Input.GetAxisRaw("Horizontal"), 0, Input.GetAxisRaw("Vertical"));
        transform.position += input.normalized * speed * Time.deltaTime;
    }
}
```

Something has to make a player for each person who joins:

```csharp
using PurrNet.Simulation;
using UnityEngine;

public class Spawner : SimulatedIdentity
{
    public Mover playerPrefab;
    public int joined;

    [On<Events.PlayerJoined>]
    void Join(Events.PlayerJoined e)
    {
        var body = Instantiate(playerPrefab, new Vector3(joined * 2, 0, 0), Quaternion.identity);
        body.GiveOwnership(e.player);
        joined++;
    }
}
```

Fields are the match's state. They are the same on every machine, rolled back with the match and checked each tick.
`Time.deltaTime` in a simulated method is the tick's length.

### 3. Set up the scene

1. Make a cube, add `Mover`, and drag it into the Project window to make a prefab. Delete it from the scene.
2. Make an empty GameObject, add `Spawner`, and set its **Player Prefab** to the cube's prefab.
3. Save the scene.

The scene doesn't need anything else. Play starts a match for any scene that has a simulated script.

### 4. Press Play

Your cube is in the middle, and the arrow keys move it. You are playing a match on your own, as host.

The editor builds the game each time you save a script, a prefab or a scene. A build error shows in the Console, at
the line that caused it.

### 5. Play with someone

The package has a small Host and Join menu. In the Package Manager, select **PurrNet Simulation**, open **Samples** and
import **Host and Join**. Drag its `HostAndJoin` scene into the Hierarchy next to your own.

1. Build a player: **File > Build Profiles**, add your scene to the scene list, then **Build**.
2. Press Play in the editor and press **Host**. The menu shows the address others join with.
3. Start the player, type that address and press **Join**. A second cube joins.

The editor and the player have to be built from the same scripts and scenes. After you change a script or a scene,
build the player again, or its Join is refused with a sentence that says so.

## Next steps

- **Existing scripts**: select them in the Project window, then right-click > **PurrNet Simulation > Make
  Simulated...**. It shows every change before it writes anything, and lists what it left for you
  ([Making your scripts simulated](Documentation~/porting.md)).
- **What only this machine shows**: animations, sounds, particles and UI belong outside the match. Put them in a
  `[View]` method, which runs every frame on this machine, or in `View(() => animator.SetTrigger("Hit"));` inside a
  simulated method ([What only this machine shows](Documentation~/views.md)).
- **What the Inspector says**: a line under each GameObject's header says which of its components are in the match,
  which stay Unity's, and which are not taken ([What the simulation takes of an object](Documentation~/hints.md)).
- **Physics**: your Rigidbodies and colliders, as you made them. Right-click a Rigidbody to make it the match's
  ([Physics](Documentation~/physics.md), [2D physics](Documentation~/physics2d.md)).

See [Documentation~/index.md](Documentation~/index.md) for the full list of guides.
