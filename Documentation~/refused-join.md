# When a Join is refused

Two machines play one match only when their builds of the game are one simulation. When they aren't, the host turns
the joiner away, and the joiner reads one sentence that names what differs and what to do: `PurrRunner`'s `Message`
(the demo's panel shows it), and the game's `Disconnected` with the reason `WrongBuild`. The host's Console says, once for
each machine it turned away, as a warning (the joiner's build is no fault of the host's, and its match goes on):

```
purr: a join was refused: the joiner's build of the game is not this one
```

A match also turns a joiner away for reasons that are no fault of the build, each with a `message` to show:

| `gone.reason` | What happened |
|---|---|
| `DisconnectReason.WrongBuild` | The builds differ: the rest of this page |
| `DisconnectReason.Full` | No player's place is left |
| `DisconnectReason.Closed` | The host closed the match (`Session.Close`) |
| `DisconnectReason.Denied` | The host didn't accept who this player is: [Who may join a match](who-joins.md) |

```csharp
[On<Events.Disconnected>, Local]
static void Gone(Events.Disconnected gone)
{
    if (gone.reason == DisconnectReason.WrongBuild) Debug.LogWarning(gone.message);
}
```

## What the joiner reads

The first of these that is true:

| It says | What happened | What to do |
|---|---|---|
| `Different simulation: the host runs purr 0.4.1 and this machine 0.4.0. Build both with the same purr.` | Each was built by another purr (Project Settings > PurrNet Cheetah names the editor's) | Build the game and the player with the same purr |
| `Different simulation: the host's purr and this machine's are different builds of 0.4.0-dev. Build both with the same purr.` | One version, built twice from other sources | The same |
| `Different simulation: the host's game (its simulated code, scenes or settings) is not this machine's. Build both from the same sources.` | A simulated script, a scene or a setting changed after one of the two was built: you edited a script and pressed Play, and the player is the one built before. A scene changed and not saved counts: the editor's Play has the scenes as it shows them, a player as they are saved | Save the scenes and build the player again, or play both in editors of the same project |
| `Different simulation: an asset the host's simulation reads (a file of the game's, or a mesh or terrain its colliders have) is not this machine's. Build both from the same sources.` | The code is the same, and what an asset holds isn't: a model or a terrain changed after one of the two was built (the editor exports a `MeshCollider`'s mesh and a `TerrainCollider`'s terrain as it builds), or a file of the game's | Build the player again; on two machines, the same project and the same Unity version, so each imports the models the same |
| `Different simulation: the C files of package box3d differ from the host's. Build both from the same sources.` | A package's C (Unity's physics is the `box3d` package's) | The same purr and packages for both |
| `Different simulation: the game's own C files differ from the host's. Build both from the same sources.` | The game's own `.c` files | The same files for both |
| `Different simulation: the game's code reads DEBUG, which the host's build defines and this machine's doesn't (a debug build there and a --release one here). Build both the same way, or keep DEBUG out of simulated code.` | Simulated code reads `DEBUG` (`#if DEBUG`), and one machine plays the editor's or a debug build and the other a release player | Build both the same way, or keep `#if DEBUG` out of simulated scripts |
| `Different simulation: the host runs a development build and this machine a release build, and the game has code only a development build has. Build both the same way (Unity's editor always plays a development build).` | The game has simulated `[Dev]` code ([Cheats and developer tools](dev.md)), which a normal player doesn't have | Tick **Development Build** for the player, or build both without it |
| `Different simulation: the game's code reads STEAM, which has a different value in each build. Build both with the same --define symbols.` | A symbol your simulated code reads is defined in one build and not the other | The same symbols for both |
| `Different simulation: the builds were given different --define symbols (here: STEAM). Build both with the same --define symbols.` | A symbol given to one build's C and not the other's | The same symbols for both |
| `Different simulation: the host's build of the game is not this machine's. Build both from the same sources with the same purr.` | Nothing more could be told (a game whose table says no parts) | Build both from the same sources with one purr |

A debug build (the editor's Play) and a `--release` one (a player) are one simulation: the mode is no part of what a
match checks, unless simulated code reads `DEBUG` (the row above). A difference in what the simulation computes that no build can tell, if one ever came, is found by the
check of the world every tick.
