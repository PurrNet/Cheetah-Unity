# Coroutines in a simulated game

A coroutine in your simulated code is written as in any Unity script: an `IEnumerator` method, started with
`StartCoroutine`, that waits with `yield return`. The simulation runs it in the match's time, the same on every
machine: it is rolled back and replayed with the match, and what it changes is checked every tick. A tick is one
step of the match (`tickRate` in your game's settings, or Unity's Fixed Timestep).

This page says what is taken, what is refused and what to write instead, and where the simulation behaves differently
from Unity. It grows as more is carried.

## `async PurrTask` and `Wait.Seconds`

In addition to Unity's `IEnumerator` coroutines, simulated `[On<T>]` handlers and helper methods can use `async PurrTask` with `PurrNet.Cheetah.Wait`:

```csharp
using PurrNet.Cheetah;

public class TimedMine : SimulatedIdentity
{
    public bool armed;

    [On<Events.Spawned>]
    async PurrTask ArmAndDetonate()
    {
        await Wait.Seconds(0.4f);
        armed = true;
        await Wait.Seconds(0.4f);
        Destroy(gameObject);
    }
}
```

`Wait.Seconds(float seconds)` and `Wait.Ticks(int ticks)` run in the match's deterministic clock (respecting `Match.timeScale` and rollback).

## Starting one

```csharp
public class Gun : SimulatedIdentity
{
    public int ammo, reloads;
    Coroutine reloading;

    [Simulate]
    void OnTick()
    {
        if (ammo == 0 && reloading == null)
            reloading = StartCoroutine(Reload(0.3f));
    }

    IEnumerator Reload(float seconds)
    {
        yield return new WaitForSeconds(seconds);
        ammo = 6;
        reloads += 1;
        reloading = null;
    }
}
```

As in Unity, `StartCoroutine` runs the coroutine until its first `yield` inside the call, so the line after it sees
what it did; the rest runs after the tick's `[Simulate]` methods, as Unity's coroutines run after its
`Update`s. A coroutine ends with its object.

**The waits:** `yield return null` and `new WaitForFixedUpdate()` wait a tick; `new WaitForSeconds(seconds)` waits in
the match's time (whole ticks, and at least one, as Unity waits a frame at least); `new WaitUntil(() => ready)` and
`new WaitWhile(() => busy)` test once a tick; `yield return Other();` runs another coroutine in this one and goes on
when it ends; `yield return routine;` waits for one started before (what `StartCoroutine` returned); `yield break`
ends it. Refused, each with what to write: `WaitForSecondsRealtime` (this machine's clock, which no two machines
agree on) and `WaitForEndOfFrame` (the simulation draws nothing). In a game whose code sets `Match.timeScale`
([Pausing and slow motion](time-scale.md)), `WaitForSeconds` waits the match's scaled time, and
`WaitForSecondsRealtime` is taken: it waits the ticks' own time, through a pause.

**A method that starts one** is an ordinary method, and may return a value:
`void Hurt() { hp -= 1; StartCoroutine(Flash()); }`.

**By its name**, as in Unity: `StartCoroutine(nameof(Flash))`, `StartCoroutine("Flash")`, and
`StartCoroutine(nameof(Blink), 2f)` with one value. The value is handed as Unity hands it, turned into the type the
coroutine takes as C#'s cast turns it: `2` or `2.0` where it takes a `float` is `2f`, and `2.7f` where it takes an
`int` is `2` (toward zero, `-2.7f` is `-2`). A value for a coroutine that takes none is left out, as Unity leaves it
out, and the build says so (hint PCS0919). The name is one written in the code; one worked out while the game runs
(`StartCoroutine(hurt ? "Flash" : "Blink")`) is refused, with the call to write. So are the starts Unity would fail
while the game runs, here when the game is built: a name of no coroutine of the class, and no value for a coroutine
that takes one. A value of another type (a `long` where it takes an `int`, text where it takes a number) is refused
too: hand it the value you mean.

## Stopping one

| What you write | What it stops, here as in Unity |
|---|---|
| `StopCoroutine(routine)`, with what `StartCoroutine` returned | that one |
| `StopCoroutine(nameof(Flash))`, `StopCoroutine("Flash")` | every `Flash` started by its name, `StartCoroutine(nameof(Flash))`, and no other |
| `StopAllCoroutines()` | every coroutine of the object, however it was started, `IEnumerator Start()` among them; none of another script's |
| `other.StopCoroutine(...)`, `other.StopAllCoroutines()` | the same, of `other` |
| `CancelInvoke()`, `CancelInvoke(nameof(Ring))` | the later calls `Invoke` and `InvokeRepeating` asked for, and no coroutine |

A stop by a name doesn't find a `Flash` started by its call, `StartCoroutine(Flash())`, nor one run in another's frame
(`yield return Flash();`): in Unity that stop does nothing, and here too. Where your class starts `Flash` only by its
call, the build says so (hint PCS0919), with what to write: keep what `StartCoroutine` returned and stop that, or
start it by its name. Unity starts `IEnumerator Start()` by its name, so `StopCoroutine("Start")` ends it, here too.

A coroutine stopped while it waits for another in its frame (`yield return Inner();`) ends with that one; one started
with a `StartCoroutine` of its own goes on when the coroutine that started it is stopped; and a coroutine that waits
for one that is stopped waits for ever. All three are Unity's.

**Refused, each with what to write:** a start by a name on another object, `other.StartCoroutine(nameof(Flash))` (keep
what `other.StartCoroutine(other.Flash())` returns, or have the other class start it in a method of its own); a start
or a stop by a name of a coroutine the class above yours declares (start and stop it in a method of that class, and
call that); `StopAllCoroutines()` where a class above yours or under it has coroutines of its own; a stop by a name
that is no statement of its own and stops nothing (`void Halt() => StopCoroutine(nameof(Flash));` of a `Flash`
started only by its call).

## On another object

```csharp
public class Striker : SimulatedIdentity
{
    public Target target;
    Coroutine flashing;

    [Simulate]
    void OnTick()
    {
        target.TakeDamage(3);                                 // a method of Target's that starts a coroutine
        flashing = target.StartCoroutine(target.Flash());     // Target's own coroutine
        if (target.hp < 10) target.StopCoroutine(flashing);
    }
}
```

The coroutine is the other object's, as in Unity: it runs on that object's fields, goes on when the object that
started it is destroyed, and ends with the object it runs on. It works the same on a field, a local, a parameter,
and on each object `foreach (var found in FindAll<Target>())` finds.

Write the start on its own line, or keep what it returns in a field: it changes the other object, and a change of
another object is a statement of its own. **Refused, each with what to write:**

- `StartCoroutine(other.Flash())`, one of your object's coroutines running another object's code, and
  `other.StartCoroutine(Flash())`, the other way round. Start it as the object's whose code it is,
  `other.StartCoroutine(other.Flash())`, or give your class a coroutine handed the other object,
  `IEnumerator FlashOf(Target other) { ... other.hp ... }`, started `StartCoroutine(FlashOf(other))`.
- `yield return other.Flash();` in your coroutine, which would run the other's in yours: keep it in a field and wait
  for that, `flashing = other.StartCoroutine(other.Flash()); yield return flashing;`.
- `Coroutine kept = other.StartCoroutine(...)` in a local, and `hp += other.Bleed();` where `Bleed` starts one: keep it
  in a field, and call the method on its own line.

## What a start or a stop costs

A `[Simulate]` method that starts a coroutine runs for one object after another, on one thread, since coroutines start
in order: right where few objects start one in a tick. Where many do, send the object an event and make the
coroutine the `[On<T>]` method that hears it (`[On<FlashAsked>] IEnumerator Flash(FlashAsked asked)`); the build's hint PCS0915 says
where.

A coroutine that searches (`FindObjectsOfType<Enemy>()`, `GameObject.FindGameObjectsWithTag("Enemy")`) makes the
method that starts it read what it searches, since its first step runs inside `StartCoroutine`: that method then waits
for every method that changes those objects. Where the coroutine's first line is a wait (`yield return null;`,
`yield return new WaitForFixedUpdate();`, `yield return new WaitForSeconds(0.5f);` with a number written there), it
searches only after the wait, and the method that starts it reads nothing for it.

Most stops cost nothing: your own `StopAllCoroutines()`, your own stop by a name of a coroutine you start only by its
name, and `CancelInvoke` are a number the class keeps, and leave the method on every thread. These stops end the
coroutines' tasks and keep the method on one thread, as starts do: another object's `StopCoroutine` and
`StopAllCoroutines`, and your own stop by a name of a coroutine you also start by its call, that waits for another,
or that another waits for. Hint PCS0915 says where, with the count to keep in the class instead where many objects
stop one in a tick. A sharded game can't end another shard's tasks yet, so there those stops are refused, with that
count to write.
