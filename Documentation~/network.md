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
`[On<T>, Local]` handler reads it as `Session.room`). The package's **Host and Join** sample (Package Manager > PurrNet Simulation > Samples) is a menu of these calls.

## Rooms on PurrNet's relay: nothing to set up

With nothing else in the scene, `Session.Open()` opens a room on PurrNet's relay, and the room is its code. A
player anywhere joins with `Session.Join(code)`. Until you link your PurrNet project (Project Settings > PurrNet
Simulation), rooms are on PurrNet's shared test relay, which is not for a released game.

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
- **With a `NetworkManager`** in the scene, the matches go on its connection, as the rest of your PurrNet game's.
- **What went wrong** (a port another program has, nothing answering at the address, a host that is full) is
  `PurrRunner.Current.Message`, in words that say what to do, and the game hears `Events.Disconnected`.

## The same build on both sides

A match is joined only by a build of the same scripts and scenes: after a change, build the player again. A Join
that is refused says why ([When a Join is refused](refused-join.md)).
