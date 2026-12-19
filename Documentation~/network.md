<!-- Written by the framework's docs tool from its shared page network.md: edit that page and write it again, not this file. -->

# Where a match is played

## A player-hosted game with NetworkManager

Keep your PurrNet lobby and transport. Cheetah uses the connection of the scene's `NetworkManager`.
If your menu starts and stops the connection, each button calls the corresponding method below.
For a new project, follow the [two-player setup](getting-started.md#3-set-up-the-scene).

```csharp
networkManager.StartHost();    // Host button on the first machine
networkManager.StartClient();  // Join button on the second machine
networkManager.StopClient();   // Leave button on the client
```

- **The match waits for the connection.** The server starts the match, and each client joins once PurrNet
  assigns its player ID. With the standard editor start flags, pressing Play starts the host automatically.
- **Leave with `StopClient()`.** Calling `Session.Leave()` while PurrNet is connected makes the client join again.
- **Players keep their PurrNet IDs.** You can compare a simulated object's `owner` directly with
  `networkManager.localPlayer` in a view. Your `NetworkIdentity` objects, RPCs and SyncVars share the connection.

## Consensus on PurrTransport

With **Hosting Mode → Consensus**, `NetworkManager.StartHost()` creates the room and joins as a client.
Everyone plays as a client, and the creator can leave. [Run the two-player race](consensus.md)
to try the setup, join and reconnect. Hosted Consensus requires a linked project.

## Standalone with Session

With no manager or transport in the scene, Cheetah handles the connection. For a
[native dedicated server](#dedicated-servers), connect directly with `Session.Connect`.

Pressing Play starts a match on this machine, with this machine as its host. `Session` opens that match to others,
joins theirs and leaves. These are plain calls, made from a menu's buttons:

```csharp
using PurrNet.Cheetah;
using PurrNet.Cheetah.Unity;
using UnityEngine;
using UnityEngine.UI;

public class Lobby : MonoBehaviour
{
    public Text room;

    public void Host() => Session.Open();                  // others can join the match this machine plays
    public void JoinRoom(string code) => Session.Join(code);       // join the match with that code
    public void Direct(string address) => Session.Connect(address); // join a machine at that address, like "192.168.1.20"
    public void Leave() => Session.Leave();                // leave it
    public void Alone() => Session.Start();                // a match of this machine's own again, as Play starts one

    void Update()
    {
        if (PurrRunner.Current != null) room.text = PurrRunner.Current.Room;   // what others join with
    }
}
```

The room is empty until the match is open: show it every frame, not on the line after the call.

`PurrRunner.Current.Room` is the room in plain C#. A `[View]` method or an `[On<T>, Local]` handler reads it as
`Session.room`. The package's **Host and Join** sample (Package Manager > PurrNet Cheetah > Samples) is a menu of
these calls.

The host also decides who stays:

| C# | GDScript | TypeScript | What it does |
|---|---|---|---|
| `Session.Kick(player, message)` | `Session.kick(player, message)` | `Session.kick(player, message)` | Removes a player. They hear `Kicked` and your message |
| `Session.KickAll(message)` | `Session.kick_all(message)` | `Session.kickAll(message)` | Removes every player on another machine |
| `Session.Ban(player, message)` | `Session.ban(player, message)` | `Session.ban(player, message)` | Removes a player and keeps them out for the rest of the match |
| `Session.Unban(player)` | `Session.unban(player)` | `Session.unban(player)` | Lets a banned player join again |
| `Session.Close()` | `Session.close()` | `Session.close()` | Nobody new joins. Players already in it stay |
| `Session.End()` | `Session.end()` | `Session.end()` | Ends the match for everyone |

A machine that leaves a match, is removed from one or can't join one hears why: see
[Show why a join failed](who-joins.md#show-why-a-join-failed).

## How many can play

`[assembly: Settings(maxPlayers = 8)]`, once in any script. 16 unless you set it.

Every machine in a match needs a build with the same number. The game's other settings are in
[A game's settings](settings.md).

## Rooms on PurrNet's relay

Call `Session.Open()` with the default transport to open a room on PurrNet's relay.

A player anywhere can join with the room code. Nobody needs to forward a port.

Until you link your PurrNet project, rooms are on PurrNet's shared test relay, which is not for a released game.

Link it in **Project Settings > PurrNet Cheetah**.

`Session.Open()` also listens on port 7777 (except on the web): a machine on the same network, or a player on this one,
joins it directly with `Session.Connect("192.168.1.20")` (`"127.0.0.1"`), with no relay between them.

## Your own network, no relay

With no transport in the scene, call `Session.Open(9000)` on the host and
`Session.Connect("192.168.1.20", 9000)` on the client, using the host's address. This works with Cheetah alone.

If you have PurrNet installed, you can also use its **UDP Transport** without a `NetworkManager`.

1. Add the **UDP Transport** component to a GameObject of the scene.
2. The same calls: `Session.Open()` listens on the transport's **Server Port** (5000 as PurrNet ships it;
   `Session.Open(9000)` on another), and the room is this machine's address on its network, `192.168.1.20:5000`.
3. Another machine joins with that address: `Session.Join("192.168.1.20:5000")`, or a name (`host.example`), or an
   address with no port for the transport's own.

Nothing else is wired: as the game starts, the runner finds the transport and carries the match on it. Until the
game opens or joins a match nothing listens, and the game plays alone as it does with no transport.

- **On one machine**, a built player joins the editor (or another player) at `127.0.0.1` and the host's port. With
  no transport in the scene, `Session.Open(port)` listens on that port by itself and `Session.Connect("127.0.0.1",
  port)` joins it: a test can host in the editor and start a player with `-batchmode -nographics` that joins
  ([Two machines, headless](testing.md#two-machines-headless)). An editor script that adds the UDP Transport names its type
  `PurrNet.Transports.UDPTransport`.
- **What went wrong** (a port another program has, nothing answering at the address, a host that is full) is
  `PurrRunner.Current.Message`, in words that say what to do, and a menu hears it as `Session.Disconnected`.

On the internet, a host behind a router forwards the port (UDP) and gives its public address out by hand: a machine
doesn't know its own.

## The same build on both sides

A match is joined only by a build of the same scripts and scenes: after a change, build the game again. A join that is
refused says why ([When a join is refused](refused-join.md)).

## Joining late

Someone who joins in the middle gets the match as it is at once. Events that happened before they came don't run again
on their machine, so draw what lasts (an open door) from a field, not from an event.

## Returning players and level changes

Keep inventory and the current level in simulated state. A local scene change affects only that machine.

For example, `SceneManager.LoadScene` in a plain Unity menu loads a local scene. The same call in a simulated
command changes the match's scene on every machine at the end of the tick. See [changing levels](scene-loads.md).

A player who comes back is a new claim on what they had. Have the host check who they are before it gives it back: a
name or a seat number the client sends could be anyone's. An authenticator does that, and makes one account one player
of the match ([Who may join a match](who-joins.md)).

## When the host leaves

The match ends for everyone, and each player hears `ServerLeft`, unless host migration is on. Then another player's
machine becomes the host and the match goes on, with everyone's state and player number kept.

`[assembly: Settings(hostMigration = true)]`. It works in relay rooms, on a `NetworkManager` or a UDP Transport whose
players can reach each other (one network, or the port forwarded), and not for a machine joined with
`Session.Connect`. On a `NetworkManager`, the new host's manager starts as a host by itself and the others' reconnect
to it: your game calls nothing.

No player holds the whole world in a game that hides state from players, so host migration doesn't go with
[Visibility](visibility.md) or [chunks](chunks.md).

## Dedicated servers

A dedicated server runs the match with no engine and no player in it, where players reach it.

The server runs without Unity or PurrNet. Clients connect directly with `Session.Connect` even if their
project has a `NetworkManager` waiting to start.

Build it with **Tools > PurrNet Cheetah > Build Dedicated Server...**. Choose whether **Built players (release)** or
**The editor's Play (debug)** join it: the other is refused. "Runs on" Linux builds a Linux server on any system. Or
in batch mode:

```powershell
Unity.exe -batchmode -nographics -quit -projectPath <path> `
  -executeMethod PurrNet.Cheetah.Editor.PurrServerBuild.Batch `
  -purr-server-out <path/to/server> [-purr-server-debug] [-purr-server-linux]
```

A Linux server can be built on any system. It runs on Ubuntu 20.04, Debian 11 and newer with nothing to install.
After copying it there from Windows, run `chmod +x` on it once.

Start it with `--port <n>`, `--anonymous` (anyone may make and join matches; a game with an
[authenticator](who-joins.md) asks that instead, and needs no `--anonymous`) and `--udp-only` (direct UDP, without a
room on the relay). `--help` lists the rest.

The first player asks the server for a match with `/0`, and the others join that match by the room it names:

```csharp
using PurrNet.Cheetah;
using UnityEngine;

public class ServerLobby : MonoBehaviour
{
    public void First() => Session.Connect("203.0.113.5/0", 7777);   // /0 makes a match. PurrRunner.Current.Room then names it
    public void Others(string room) => Session.Connect(room, 7777);  // the others, with that name
}
```

A join without `/<match>` gets no match.

`--connect 203.0.113.5:7777/0` on `PurrRunner.arguments` does the same as the first call.
