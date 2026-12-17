# A simulated game in Unity

With the package `dev.purrnet.cheetah` in your project, your game's C# runs as a deterministic match: the same on
every machine, with prediction and rollback, and checked every tick. You write Unity's C# as you
know it; a script is part of the match when its class derives from `SimulatedIdentity` instead of `MonoBehaviour`.

New to it? [Getting started](../README.md): install, a first simulated script, Play, and a
second machine joining.

- [Consensus Sprint](consensus.md) is a two-player race through the relay with no player server.
- The **Arena** sample (Package Manager > PurrNet Cheetah > Samples): a shooter for up to four players to open and
  play, with walls, a host and join menu, and each script commented.
- [A whole small game](shooter.md): an arena shooter in four scripts, with players who move and shoot, hits,
  a score, a HUD and particles, each part saying which rule of simulated code it shows.
- [Testing your game](testing.md): a PlayMode test that loads a scene, starts the match, presses keys and reads
  what happened.
- [Where a match is played](network.md): `Session.Open`, `Join` and `Connect`; rooms on PurrNet's relay, or
  your own network with PurrNet's UDP Transport.
- [Which scenes a match plays](scenes.md): the build's first, the editor's open ones, a machine that joins,
  scenes of your own, and starting a round over without loading a scene.

[Installing and upgrading the package](upgrade.md): the package and purr as a pair, and what to do where the C#
purr writes of your game's types doesn't compile after an upgrade.

Start with your own scripts:

- [Making your scripts simulated](porting.md): **Make Simulated** (or `purr port`) changes a `MonoBehaviour` into
  a simulated class, shows each change before it writes anything, and lists what is left for you.
- [What the simulation takes of an object](hints.md). Look for an **S** on each simulated component's header
  in the Inspector and a dot beside the object in the Hierarchy.

What your simulated code can use, page by page:

- [What only this machine shows](views.md): `View(() => animator.SetTrigger("Hit"));`, `[On<T>, Local]` and
  `[View]`, where an animation, a sound or a UI panel goes, apart from the match.
- [Commands and ownership](commands.md): `[Command]`, `[WithOwnership]` and `[Sender] PlayerID sender`, called from UI and tests.
- [Who may join a match](who-joins.md): `MatchAuthenticator`, a Steam account, a login or a password checked by your own
  code, on the machine that hosts or beside a dedicated server.
- [Simulated class inheritance](inheritance.md): `abstract` / `virtual` `SimulatedIdentity` hierarchies, `override`, and `FindAll<Base>()`.
- [Turning objects off](active.md): `gameObject.SetActive(false)` and `enabled = false` in the match, hierarchies,
  pools and physics.
- [Input](input.md): `Input`, the Input System's devices and the camera's rays, each player's own.
- [Physics](physics.md) and [2D physics](physics2d.md): your rigidbodies and colliders as you made them.
- [Deterministic random](random.md): `UnityEngine.Random` in simulated code, and per-entity streams.
- [Coroutines](coroutines.md): `StartCoroutine` / `yield return` and `async PurrTask` / `Wait.Seconds` in the match's time.
- [Long work on another thread](workers.md): a `[Worker]` method builds a chunk's mesh away from Unity's thread, and
  `await PurrTask.Run(BuildMesh, source)` brings it back.
- [Cheats and developer tools](dev.md): `[Dev]` code is in the editor and Development Builds, and not in a normal build.
- [Behavior trees](behavior-trees.md): deterministic `BehaviorTree<T>` AI (`Selector`, `Sequence`, `Wait`, `Cooldown`, and `Running` vs `Success` semantics).
- [Deterministic animation](animator.md): `PurrAnimator` state machines, clip events (`AnimationEvent` to `IEvent`), and live bone pose sync.
- [Pausing and slow motion](time-scale.md): `Match.timeScale = 0;` pauses the match on every machine, and Unity's
  own scale stays this machine's.
- [C# events between scripts](events.md): `enemy.Died += OnEnemyDied;` and `Died?.Invoke(this);`, inside the
  match, and `SendMessage("Heal", 5)`, `BroadcastMessage` and `SendMessageUpwards` by a name.
- [Effects](effects.md): `View(() => Instantiate(explosionPrefab, transform.position, Quaternion.identity));`
  of particles and sounds, made on each machine once the tick has run.
- [Collections](collections.md) and [LINQ](linq.md): `List<T>`, `Dictionary<K, V>` and the rest, and
  LINQ on them.
- [Read-only data assets (`ScriptableObject`)](scriptable-objects.md): baking `ScriptableObject` assets for deterministic reads in simulated code.
- [Navigation (`Navigation.NavMesh`)](navigation.md): deterministic A* + funnel pathfinding, surface raycasts, and nearest walkable points.
- [Endless worlds (`Chunks`)](chunks.md): player-scoped chunk streaming, dimensions, `Chunks.Loading`/`Unloading`, and `PurrChunkViewer`.
- [Procedural geometry (`Geometry.Mesh`)](geometry.md): meshes built in code and live procedural `PurrMeshCollider`s.
- [State hiding (`Visibility`)](visibility.md): per-player and group-scoped `Audience`, `VisibilityGroup`, `Events.Shown`, and `Events.Hidden`.
- [Text and numbers](text.md): `ToString("F2")`, `N0`, `00.000` and the rest, written as Unity writes them, the
  same on every machine.
- [What this machine saved](saved.md): `PlayerPrefs.GetInt("HighScore", 0)` into a `[Local]` field, this
  machine's and out of the match.

When two machines don't play together: [When a Join is refused](refused-join.md), the sentence the joiner reads
and what each one means you do.
