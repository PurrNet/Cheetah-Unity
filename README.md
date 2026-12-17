# PurrNet Cheetah

Your game's C# runs as a deterministic match inside Unity. Every machine runs the same match, with prediction
and rollback, and the world checked every tick. You write Unity's C# as you know it. A script is
part of the match when its class derives from `SimulatedIdentity` instead of `MonoBehaviour`.

**Documentation**: this page gets a first game running. [Documentation~/index.md](Documentation~/index.md) lists a
page per feature, among them [a whole small game](Documentation~/shooter.md) (players, shots, hits, a score, a
HUD and effects) and [testing it](Documentation~/testing.md). They are in the package's `Documentation~`
folder, beside this file.

**[Consensus Sprint](Documentation~/consensus.md)** lets two players race through the relay without a player server.
Try it in a fresh project because the sample sets the game's tick rate to 60 Hz and player limit to two.

**A sample game**: in Window > Package Manager, select **PurrNet Cheetah**, open **Samples** and import **Arena**, a
small shooter for up to four players. Open its `Arena.unity` and press Play.

## Getting started

You need Unity 6000.0 or newer, and [git](https://git-scm.com/downloads), which Unity installs packages with.

### 1. Install

In Window > Package Manager, press **+** > **Install package from git URL...** and paste:

```
https://github.com/PurrNet/Cheetah-Unity.git
```

If the project has no [PurrNet](https://github.com/PurrNet/PurrNet), Cheetah adds **1.27.0-beta.12** for Consensus.
Existing projects keep their installed version. Player Hosted works with 1.26 or newer.
For Consensus in an existing project, follow the [upgrade instructions](Documentation~/consensus.md).

To pin a release, add its tag: `https://github.com/PurrNet/Cheetah-Unity.git#vX.Y.Z` (a release's tag, such as `v0.8.0`).

The `purr` command, which builds your game, comes with the package. The editor downloads the right version the first
time it needs it, and Play waits until it is there.

The package also writes `Assets/csc.rsp` with `-langversion:preview`, for the generic attributes (`[On<T>]`)
your scripts use, which Unity's C# compiler takes only so, and a folder with an `.asmdef` of your own gets one beside
it too. It is written inside the project's first compile: that compile logs `CS8652: The feature 'generic attributes'
is currently in Preview`, and Unity compiles again at once with the file. There is nothing to write by hand.

### 2. Write a simulated script

A player who moves with WASD or the arrow keys:

```csharp
using PurrNet.Cheetah;
using UnityEngine;

public class Mover : SimulatedIdentity
{
    public float speed = 5;

    // Once a tick, on every machine, with the input of the player who owns this object
    [Simulate, With(typeof(Owner))]
    void Move()
    {
        var input = new Vector3(Input.GetAxisRaw("Horizontal"), 0, Input.GetAxisRaw("Vertical"));
        transform.position += input.normalized * speed * Match.deltaTime;
    }
}
```

Something has to make a player for each person who joins:

```csharp
using PurrNet.Cheetah;
using UnityEngine;

public class Spawner : SimulatedIdentity
{
    public Mover playerPrefab;
    public int joined;

    [On<Events.PlayerJoined>]
    void Join(Events.PlayerJoined e)
    {
        var body = Instantiate(playerPrefab, new Vector3(joined * 2, 0, 0), Quaternion.identity);
        body.GiveOwnership(e.player); // Their input steers it
        joined++;
    }
}
```

Fields are the match's state. They are the same on every machine, rolled back with the match and checked each tick.
`Match.deltaTime` in a simulated method is the tick's length.

### 3. Set up the scene

1. Make a cube, add `Mover`, and drag it into the Project window to make a prefab. Delete it from the scene.
2. Make an empty GameObject, add `Spawner`, and set its **Player Prefab** to the cube's prefab.
3. Save the scene.

The scene doesn't need anything else. Play starts a match for any scene that has a simulated script.

### 4. Press Play

Your cube is in the middle, and the arrow keys move it. You are playing a match on your own, as host.

The editor builds the game each time you save a script, a prefab or a scene. A build error shows in the Console, at
the line that caused it. Until a prefab has a simulated script on it, a field that names one (`playerPrefab`) is an
error that says so: make the prefab, and the next build has it.

### 5. Play with someone

The Host and Join sample uses Unity UI. In a minimal Unity 6 project, install **Unity UI** (`com.unity.ugui` 2.0.0) by package name before importing the sample. In the Package Manager, select **PurrNet Cheetah**, open **Samples** and
import **Host and Join**. Drag its `HostAndJoin` scene into the Hierarchy next to your own.

1. Build a player: **File > Build Profiles**, add your scene to the scene list, then **Build**.
2. Press Play in the editor and press **Host**. The menu shows the code others join with: a room on PurrNet's relay.
3. Start the player, type that code and press **Join**. A second cube joins.

Until you link a PurrNet project (Project Settings > PurrNet Cheetah), rooms are on PurrNet's shared test relay,
which is not for a released game. In code, `Session.Open()` opens the match to others, `Session.Join(code)` joins a
room, and `Session.Connect("192.168.1.5")` joins a machine on your network directly. [Where a match is played](Documentation~/network.md) has the rest,
your own network without the relay among it.

The editor and the player have to be built from the same scripts and scenes. After you change a script or a scene,
build the player again, or its Join is refused with a sentence that says so.

## What to know before you write more

- **Simulated code changes only the match.** A `[Simulate]` method, an `[On<T>]` handler and a `[Command]` read
  input and change fields, transforms and other simulated objects. What only this machine shows (an `Animator`, a
  sound, particles, UI) goes in `View(() => ...)` inside a simulated method, an `[On<T>, Local]` handler, or a
  `[View]` method that runs every frame ([What only this machine shows](Documentation~/views.md)). A class with
  a `View(...)` is `partial`.
- **Plain scripts read the match.** A `MonoBehaviour` (a HUD, a camera) reads a simulated object's public fields and
  `isOwner` as this frame shows them, and changes nothing of the match. A `float` field is read blended between the
  last tick and this one, as a transform is shown gliding: a timer that goes from 0.1 back to 60 reads values in
  between for a frame. What a HUD must show exactly goes in an `int` (seconds left), which isn't blended.
- **A new object's values go on the lines right after `Instantiate`.** `var shot = Instantiate(prefab, ...);
  shot.direction = facing;` sets them as it is made; a line of something else between them is an error that says so.
- **Built-in events are in `Events`**: `[On<Events.PlayerJoined>]`, `Events.PlayerLeft`, `Events.Spawned`,
  `Events.Touched` (a collision or a trigger). Your own are structs that implement `IEvent`, sent with
  `entity.Send(new Hit { damage = 1 })` or `Match.Send(...)` and heard with `[On<Hit>]` at the end of the tick it
  was sent in.
- **Which scenes the match plays**: the build's first in a player, the ones you have open in the editor. See
  [Which scenes a match plays](Documentation~/scenes.md) before a game with a menu scene or several levels.
- **`PurrNet.Cheetah` has names `System.IO` and Unity have too** (`Path`, `File`, `Directory`,
  `Button`, `Scene`). A plain script that uses both writes the one it means in full, or takes it by name
  (`using Path = System.IO.Path;`, `using Scene = UnityEngine.SceneManagement.Scene;`).
- **Errors say what to write.** A line simulated code can't run is refused in the Console with the fix, often with
  your IDE's quick fix too.

## Next steps

- **Existing scripts**: select them in the Project window, then right-click > **PurrNet Cheetah > Make
  Simulated...**. It shows every change before it writes anything, and lists what it left for you
  ([Making your scripts simulated](Documentation~/porting.md)).
- **What only this machine shows**: animations, sounds, particles and UI belong outside the match. Put them in a
  `[View]` method, which runs every frame on this machine, or in `View(() => animator.SetTrigger("Hit"));` inside a
  simulated method ([What only this machine shows](Documentation~/views.md)).
- **Inspector**. Look for an **S** on [component headers](Documentation~/hints.md).
  In Play its fields are the match's: change one there and the match goes on with it.
- **Physics**: your colliders are the match's as you made them. A body the match moves is a `PurrRigidbody` (Add
  Component > PurrNet Cheetah > Purr Rigidbody; in 2D, `PurrRigidbody2D`), with the fields and members of Unity's
  `Rigidbody`; an object with Unity's own `Rigidbody` stays Unity's, outside the match. Right-click a `Rigidbody`
  to make it the match's ([Physics](Documentation~/physics.md), [2D physics](Documentation~/physics2d.md)).

See [Documentation~/index.md](Documentation~/index.md) for the full list of guides.
