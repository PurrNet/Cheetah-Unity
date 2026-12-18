<!-- Written by the framework's docs tool from its shared page time-scale.md: edit that page and write it again, not this file. -->

# The match clock, pausing and slow motion

Simulated code reads the **match's own clock** on `Match`: every machine sees the same tick, the same tick length,
and the same match time. Setting the match's time scale to `0` pauses the match on every machine, `1` resumes it,
and a value between `0` and `1` slows it down. Like any simulated field, the match's scale is rolled back and
replayed with the match, kept in snapshots, and checked every tick.

**Unity's own `Time.timeScale` is a separate value.** In plain scripts and `[View]` methods it stays this machine's
alone; the match never reads or writes it. Using `UnityEngine.Time.*` in simulated code is refused (`PCS0588`), with
a quick fix that rewrites it to `Match.*`.

## Pausing, slow motion and reading the clock

A pause or slow-motion button sends a command so every machine changes the scale on the same tick. Once any simulated
code in the game writes the scale, the match tracks scaled time, scaled delta, fixed-step time and unscaled clocks; a
game that never writes the scale pays nothing for it.

```csharp
using PurrNet;

public class MatchClock : SimulatedIdentity
{
    public float step, fixedStep, now, fixedNow, unscaledStep, unscaledNow, rawDt, rawT;
    public float scale = 1f;
    public int ticks;

    [Command]
    public void Pause([Sender] PlayerID sender = default) => Match.timeScale = 0f;

    [Command]
    public void Slow([Sender] PlayerID sender = default) => Match.timeScale = 0.5f;

    [Command]
    public void Resume([Sender] PlayerID sender = default) => Match.timeScale = 1f;

    [Simulate]
    void Sample()
    {
        step = Match.deltaTime;
        fixedStep = Match.fixedDeltaTime;
        now = Match.time;
        fixedNow = Match.fixedTime;
        unscaledStep = Match.unscaledDeltaTime;
        unscaledNow = Match.unscaledTime;
        scale = Match.timeScale;
        ticks = Match.tick;
        rawDt = Match.dt;
        rawT = Match.t;
    }
}
```

## Clock members

Every engine has the same ten members on `Match`, in its own casing.

`Match.timeSinceLevelLoad`, the match's time since its scene last changed, is in [Scene loads](scene-loads.md).

| Member | Type | Meaning |
|---|---|---|
| `Match.deltaTime` | `float` / `f32` | Tick length times `Match.timeScale` (0 while paused; whole step length in physics touch handlers and Unity's `FixedUpdate`) |
| `Match.fixedDeltaTime` | `float` / `f32` | Length of a tick (and fixed step) in seconds, whatever `Match.timeScale` is |
| `Match.time` | `float` / `f32` | Match time in seconds, scaled by `Match.timeScale` (`fixedTime` on the fixed side) |
| `Match.fixedTime` | `float` / `f32` | Match time at the last fixed step in seconds |
| `Match.unscaledDeltaTime` | `float` / `f32` | Unscaled tick length in seconds (only in a match that sets `Match.timeScale`) |
| `Match.unscaledTime` | `float` / `f32` | Unscaled match time in seconds (only in a match that sets `Match.timeScale`) |
| `Match.timeScale` | `float` / `f32` | The match's time scale (get/set; `0` pauses, `1` is full speed, `0..1` slows; `1` when never set) |
| `Match.tick` | `int` / `i32` | Current tick number, counting from `0` |
| `Match.dt` | `float` / `f32` | Raw length of a tick in seconds (unscaled) |
| `Match.t` | `float` / `f32` | Raw seconds since the match started (unscaled) |

## Finishing a match

When the game reaches its win condition, store the outcome in simulated fields and call
`Match.Finish()`. This marks the current tick as the last one.

```csharp
using PurrNet;

public class Race : SimulatedIdentity
{
    public PlayerID lastPlayer, winner;
    public int remaining, score;

    [Simulate]
    void OnTick()
    {
        if (remaining != 1) return;
        winner = lastPlayer;
        Match.Finish();
        score++;
    }
}
```

The score still increases and later systems still run. Calling `Finish()` again in that tick
has no further effect. Your game decides ties and can still change the winner during the tick.

A correction can undo a predicted finish. Keep the finish rule in the simulation, show the
result from [view code](views.md) and validate a competitive result before granting rewards.
Games split across shards cannot use `Match.Finish()`.

## Rules and limits

- **Zero cost when unused**: a game whose simulated code never sets the time scale allocates no clock state and runs no
  fixed-step check. Reading the unscaled clocks in such a game is refused with an error telling you to use the regular
  `deltaTime`/`time` (`delta_time`/`time`, `DeltaTime`/`Time`), since there is nothing they would differ from.
- **Range `0` to `1`**: negative values, `NaN`, and values above `1` written as constants are refused at build time;
  runtime values below `0`, `NaN`, or above `100` keep the previous scale, and values above `1` are clamped to `1` for
  now (faster than `1` would run more than one fixed physics step per tick).
- **Physics and waits**: while paused (`0`), per-tick methods still run with a `0` scaled delta, commands and events
  still arrive (so a command can resume the match), the physics step is held, and timed waits pause until resumed.
- **Real seconds while slowed**: to time something in seconds the scale doesn't stretch (slow motion that lasts three
  seconds), add up the unscaled delta (`unscaledDeltaTime`, `unscaled_delta_time`, `UnscaledDeltaTime`) or compare the
  unscaled time.

- **`WaitForSecondsRealtime`** is accepted only in a game that sets `Match.timeScale`; otherwise write
  `WaitForSeconds` (see [Coroutines](coroutines.md)).
- **Two assemblies**: put code that sets `Match.timeScale` and simulated code that reads the scaled clock in the same
  assembly.
- **Unity's own scale**: animations, particles, audio and plain `Update` scripts follow Unity's `Time.timeScale`, not
  the match's. Copy `Match.timeScale` in a `[View, Native]` into a `[Local]` field if you want plain Unity code to
  mirror it.
