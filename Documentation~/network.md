# Where a match is played: rooms, or your own network

Your game opens and joins matches with five calls of plain C# (a menu's buttons, say):

```csharp
Session.Open();                 // others can join the match this machine plays
Session.Join(code);             // join the match with that code
Session.Connect("192.168.1.20"); // join a machine at that address directly
Session.Leave();                // leave it
Session.Start();                // a match of this machine's own again, as Play starts one
```

`PurrRunner.Current.Room` is what others join with: show it on the host's screen (a `[View]` or an
`[On<T>, Local]` handler reads it as `Session.room`). The package's **Host and Join** sample (Package Manager > PurrNet Cheetah > Samples) is a menu of these calls.

A scene with PurrNet's `NetworkManager` uses that instead, and none of these calls: see the next section.

## Consensus on PurrTransport

With **Hosting Mode → Consensus**, `NetworkManager.StartHost()` creates the room and joins as a client.
Everyone plays as a client, and the creator can leave. [Run the two-player race](consensus.md)
to try the setup, join and reconnect. Hosted Consensus requires a linked project.

## A Player Hosted game with `NetworkManager`

With a `NetworkManager` in the scene, start and stop it as any PurrNet game does. The match follows:

```csharp
networkManager.StartHost();    // the game starts, and its match takes players
networkManager.StartClient();  // once PurrNet lets this player in, the game starts in the server's match
networkManager.StopClient();   // leaves: the match ends here, and the server's sees the player go
```

- **Nothing simulated runs before that.** Until the manager is a server or a client, the scene's simulated objects show
  nothing. With the manager's own start flags (PurrNet's default in the editor), pressing Play is enough.
- **Leave with `StopClient()`**, not `Session.Leave()`: while PurrNet is connected, a match that was left is joined again.
- **Players are PurrNet's**: the match's `PlayerID` is the one PurrNet gave. Your `NetworkIdentity` objects, RPCs and
  SyncVars go on beside the match on the same connection.
- **The transport is the manager's own**, with nothing more to set up for the match.

## Rooms on PurrNet's relay: nothing to set up

With nothing else in the scene, `Session.Open()` opens a room on PurrNet's relay, and the room is its code. A
player anywhere joins with `Session.Join(code)`. Until you link your PurrNet project (Project Settings > PurrNet
Cheetah), rooms are on PurrNet's shared test relay, which is not for a released game.

It also listens on port 7777 (except on the web): a machine on the same network, or a player on this one, joins
it directly with `Session.Connect("192.168.1.20")` (`"127.0.0.1"`), with no relay between them.

## Your own network, no relay: PurrNet's UDP Transport

1. Add PurrNet's **UDP Transport** component to a GameObject of the scene. No `NetworkManager`.
2. The same calls: `Session.Open()` listens on the transport's **Server Port** (5000 as PurrNet ships it; `Session.Open(9000)` on another,
   `Session.Open(7777)` on 7777),
   and the room is this machine's address on its network, `192.168.1.20:5000`.
3. Another machine joins with that address: `Session.Join("192.168.1.20:5000")`, or a name (`host.example`), or an
   address with no port for the transport's own.

Nothing else is wired: as the game starts, the runner finds the transport and carries the match on it. Until the
game opens or joins a match nothing listens, and the game plays alone as it does with no transport.

- **On the internet**, a host behind a router forwards the port (UDP) and gives its public address out by hand: a
  machine doesn't know it.
- **On one machine**, a built player joins the editor (or another player) at `127.0.0.1` and the host's port.
- **What went wrong** (a port another program has, nothing answering at the address, a host that is full) is
  `PurrRunner.Current.Message`, in words that say what to do, and a menu hears it: `Session.Disconnected`
  ([Who May Join a Match](who-joins.md)).

## The same build on both sides

A match is joined only by a build of the same scripts and scenes: after a change, build the player again. A Join
that is refused says why ([When a Join is refused](refused-join.md)).

## Dedicated servers

Build a standalone headless server executable via **Tools > PurrNet Cheetah > Build Server** or in batch mode:

```powershell
Unity.exe -batchmode -nographics -quit -projectPath <path> `
  -executeMethod PurrNet.Cheetah.Editor.PurrServerBuild.Batch `
  -purr-server-out <path/to/server> [-purr-server-linux]
```

"Runs on" in the window, or `-purr-server-linux`, builds a Linux server from an editor on any system. It runs on Ubuntu 20.04, Debian 11 and newer with nothing to install. After copying it there from Windows, run `chmod +x server` once.

Run the server with `--port <n>`, `--anonymous` (anyone may make and join matches; a server whose game has an [authenticator](who-joins.md) asks that instead, and needs no `--anonymous`), `--udp-only` (direct UDP without a PurrLay room), and `--frames <n>` (required when `PURR_HIDDEN=1` is set). Pass `--help` to list all server options.

Connect clients to a dedicated server with `--connect 127.0.0.1:<port>/0` (appending `/0` allocates a new match and publishes `<address>/<matchId>` in `runner.Status.room`) or `--connect 127.0.0.1:<port>/<matchId>` to join an existing match. Omitting `/<matchId>` will not complete admission.

## Host migration and state hiding (`Visibility`)

- **Host migration**: enable `[assembly: Settings(hostMigration = true)]` and when the host leaves or its connection drops, another player's machine becomes the host and the match goes on, with everyone's state and player number kept. It works in relay rooms, on a `NetworkManager` or a UDP Transport whose players can reach each other (one network, or the port forwarded), and not for a machine joined with `Session.Connect`. On a `NetworkManager`, the new host's manager starts as a host by itself and the others' reconnect to it: your game calls nothing.
- **State hiding (`Visibility` / `Audience`)**: attach the built-in `Visibility` component (`vis.Set<MySecret>(Audience.Only(owner))`, `Visibility.CreateGroup()`, `Events.Shown`, `Events.Hidden`) to keep per-player secrets or chunked entities off non-seeing clients' wire streams. See [State hiding (`Visibility`)](visibility.md). Note that a listen-server host (single-player / editor Play) runs the authoritative server world and sees all entities locally; test wire-level hiding with remote clients or a dedicated server. Because no client holds the whole world in a match that hides state, `Visibility` is mutually exclusive with `hostMigration = true`.
- **Commands in a visibility match**: `[Command]` runs on the server alone when state hiding is enabled; any local/`[Verified]` events or `View(...)` lambdas emitted on visible or global targets are server-journaled to permitted clients automatically.

## Breakable 3D joints, `[OnChanged]`, checkpoints & live hot reload

- Set `breakForce` / `breakTorque` on `PurrFixedJoint` or `PurrHingeJoint` and listen to `[On<Events.JointBroke>]` in simulated code.
- **Reactive field handlers (`[OnChanged]`)**: mark a method `[OnChanged(nameof(heat))]` (match-side) or `[OnChanged(nameof(heat)), Local]` / `[OnChanged(nameof(heat)), Local, Verified]` (this machine) with `()`, `(T newValue)`, or `(T oldValue, T newValue)`. The C# analyzer validates the field name and exact signature at compile time. A static field is watched by a static method: [below](#watching-a-static-field).
- **Checkpoints (`SaveCheckpoint` / `LoadCheckpoint`)**: `PurrRunner.Current.SaveCheckpoint()` captures a deterministic snapshot byte array; `LoadCheckpoint(bytes)` schedules restoration to take effect on the next simulation tick (note: pooled/reused visual GameObjects reset their view state cleanly once that next tick renders).
- **Live hot reload**: while Play Mode is running, rebuilding the simulation hot-reloads in place (`PurrRunner.BuildsTaken`, `BuildsStartedOver`, `LastBuildSaid`). Note that in Unity, changing C# source files triggers a domain reload; pure `.purr` or native library rebuilds preserve live match state across logic edits and compatible field additions.

### Watching a static field

A static field of a simulated class is one value for the whole match. A static `[OnChanged]` method watches it, with the same three signatures:

```csharp
public class Convoy : SimulatedIdentity
{
    public static int scrap;          // the match's: every machine has the same
    [Local] public static int shown;  // this machine's own

    [OnChanged(nameof(scrap))]
    static void ScrapMatch(int now)
    {
        if (now >= 10) scrap = 0;
    }

    [OnChanged(nameof(scrap)), Local]
    static void ScrapHere(int now) => shown = now;
}
```

- The method is static exactly where the field is: a mix is an error that says which to change (PCS0555).
- **An instance `[OnChanged, Local]` method is this machine's C#**, on the object that shows the entity: it plays its `AudioSource`, sets its `Animator`, calls any script.
- **A static `[OnChanged, Local]` method has no object**, so it is compiled with the simulation's code and reaches no Unity object (PCS0510). It changes `[Local]` static fields, as above. For a sound, a HUD or a log, read the static field in a `[View]` method.
