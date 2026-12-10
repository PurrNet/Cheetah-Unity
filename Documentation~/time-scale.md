# Pausing and slow motion in a simulated game

`Time.timeScale = 0;` in your simulated code pauses the match on every machine, `Time.timeScale = 1;` resumes it, and
`Time.timeScale = 0.3f;` slows it down. This is the **match's own time scale**: like any field of the match, it is
rolled back and replayed with the match, kept in a snapshot, given to a player who joins, and checked every tick. A
tick is one step of the match (`tickRate` in your game's settings, or Unity's Fixed Timestep).

**Unity's own `Time.timeScale` is a separate value.** In your plain scripts it is Unity's, as always, and belongs to
this machine alone. The match never reads it and never writes it, and it keeps ticking whatever Unity's scale is. So
a menu that pauses only what this player sees sets Unity's scale in a plain script; a pause that every player shares
sets the match's, in simulated code.

This page says what each scale does, what is refused and what to write instead, and where the simulation behaves
differently from Unity. It grows as more is carried (see "Not yet").

## Pausing

A pause menu's buttons are commands: a player's click sends the command, and every machine runs it at the same tick.

```csharp
public class PauseMenu : SimulatedIdentity
{
    [Command]
    public void Pause([Sender] PlayerID sender = default) => Time.timeScale = 0;

    [Command]
    public void Resume([Sender] PlayerID sender = default) => Time.timeScale = 1;
}
```

Name `Pause` and `Resume` in each Button's On Click in the Inspector, or call `menu.Pause()` from a plain script: either
way the command is sent to the match. The scale changes at the end of the tick in which the command runs, and the
next tick is the first one paused.

While the match is paused (its scale 0), each tick works as one of Unity's frames at a scale of 0:

- `Update` (and your other `[Simulate]` methods) still runs every tick, and `Time.deltaTime` there is 0;
- `FixedUpdate` doesn't run, and neither does the physics step: every body stays where it is, to the bit, and keeps
  its speed; no `OnCollisionStay` or `OnTriggerStay`;
- `WaitForSeconds`, `Invoke`, `InvokeRepeating` and `Destroy(gameObject, seconds)` wait (see "Waits");
- commands still arrive and run, and so do your `[On<T>]` methods. That is how a button resumes the match.

## Slow motion

```csharp
[Command]
public void Slow(float scale, [Sender] PlayerID sender = default) => Time.timeScale = scale;
```

Between 0 and 1, every tick runs `Update` with `Time.deltaTime` scaled. `FixedUpdate` and the physics step run on the
scale's share of the ticks, each a whole step, as Unity runs them on the scale's share of its frames: every other tick
at 0.5, and at 0.3 every third tick, now and then the fourth. Things that move by `Time.deltaTime` in `Update`, and
bodies the physics moves, all go at the scale's speed. Every machine works out which ticks get the step in the same
way, so they agree to the bit.

## What your code reads

In your simulated code, once your game sets the match's scale anywhere:

| You read | You get |
|---|---|
| `Time.timeScale` | the match's scale, as your code last set it |
| `Time.deltaTime` in `Update` | the tick's length times the scale (0 while paused) |
| `Time.deltaTime` in `FixedUpdate`, `Time.fixedDeltaTime` | the step's whole length, whatever the scale |
| `Time.time` | the match's scaled time: it stands still while paused (in `FixedUpdate`, the step's time, as in Unity) |
| `Time.fixedTime` | the time of the last fixed step |
| `Time.unscaledDeltaTime`, `Time.unscaledTime` | the tick's own length and the ticks' own time, which go on while paused |

A game whose code never sets the scale reads `Time.timeScale` as 1, and pays nothing for any of this (see "What it
costs").

A `[View]` can read the match's scale (to grey out a paused screen, say), and its `Time.deltaTime` is the frame's, as
before.

## Waits

| You write | It waits |
|---|---|
| `yield return null` | a tick, paused or not |
| `new WaitForSeconds(0.5f)`, `Invoke`, `InvokeRepeating`, `Destroy(gameObject, 2f)` | the match's scaled time: a pause holds them, slow motion stretches them |
| `new WaitForFixedUpdate()` | for the next tick that has the fixed step |
| `new WaitForSecondsRealtime(0.5f)` | the ticks' own time: it goes on through a pause |

`WaitForSecondsRealtime` is taken only in a game that sets the match's scale. Even then it counts the match's ticks,
not this machine's clock, which no two machines agree on. In a game that never sets the scale it is refused, with
`WaitForSeconds` to write instead ([Coroutines](coroutines.md)).

## Values Unity refuses, and faster than 1

- **Below 0, NaN or infinite**: refused where it is written as a number (`Time.timeScale = -1;`, PCS0516). Where the
  value is worked out as the game runs, the set is refused as Unity refuses it: the scale stays what it was, and the
  log says so. A command's float that is NaN or infinite arrives as 0, as every command's does, so it pauses.
- **Above 1** would mean more than one fixed step in a tick. The match doesn't do that yet (see "Not yet"):
  `Time.timeScale = 2;` written as a number is refused (PCS0516), and a value worked out as the game runs is held to 1
  (said once, PCS0942). For a fast-forward until then, keep a speed of your own in a field of the match and multiply
  your speeds by it.
- **-0** is 0.

## Where it is refused, and what to write

- **In a `[View]`**: a view shows the match and changes nothing of it. Set the scale in a `[Simulate]` method, an
  `[On<T>]` method or a `[Command]`.
- **Inside an expression** (`speed = Time.timeScale = 0;`, `Time.timeScale++`): set it with `=`, `+=`, `-=`, `*=` or
  `/=`, in a statement of its own.
- **A method that both `FixedUpdate` and another `[Simulate]` method call, which reads `Time.deltaTime`**: it can't be
  both the step's length and the tick's scaled length. Take it as a parameter (`float dt`) and pass `Time.deltaTime`
  from each caller.
- **Two assemblies**, one whose simulated code sets the scale and another whose simulated code reads the clock it
  changes (`Time.deltaTime`, `Time.time`, `FixedUpdate`, a wait or an `Invoke`): Unity compiles each assembly on its
  own, so the second was made as a match with no scale. The build says so, naming both: put the code that sets the
  scale and the code that reads the clock in one assembly.

## Unity's own scale, and what a paused match looks like

Unity's `Time.timeScale` stays this machine's, so what Unity itself plays doesn't follow the match's scale. While the
match is paused, your simulated objects stand still on screen, each where the paused tick has it. Animators, particle
systems, sounds and your plain scripts' `Update` go on at Unity's own scale, which is still 1. A plain script that
sets Unity's scale to 0 pauses all of that on this machine alone, and the match goes on ticking.

If what Unity plays should stop and slow with the match, you can write that today. A `[View]` keeps the match's scale
in a field of this machine's own, and a plain script sets Unity's scale from it:

```csharp
public class PauseMenu : SimulatedIdentity
{
    [Local] public float matchScale = 1;

    [View]
    void Show() => matchScale = Time.timeScale; // The match's scale
}

public class FollowTheMatch : MonoBehaviour
{
    public PauseMenu menu;

    void Update() => Time.timeScale = menu.matchScale; // Unity's, this machine's
}
```

The match still ticks as before, whatever Unity's scale is.

## What it costs

A game whose simulated code never sets `Time.timeScale` pays nothing: there is no scale kept, no count, and no test in
any method or in the physics step beyond one flag a tick. The build knows from your code whether anything sets the
scale, and only then adds the match's clock, the scaled `deltaTime` and the fixed step's test.

## Not yet

- **Faster than 1**, which would run more than one fixed step in a tick: held to 1 for now (above).
- **What Unity plays following the match's scale** on its own (animators, particles, plain scripts'
  `Time.deltaTime`): not decided. It could stay as it is, written by you (above), or be done by the runner, which
  would set Unity's scale to the match's times what your plain scripts last asked for.
- **The name**: the match's scale may get a name of its own in simulated code, so that `Time.timeScale` there never
  looks like Unity's.
- **`Invoke` at a scale** waits as `WaitForSeconds` does. Unity's own `Invoke` at a scale goes on a few frames sooner
  than its `WaitForSeconds` (at 0.3, frame 14 against 17).
