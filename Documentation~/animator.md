# Deterministic animation (`PurrAnimator`)

`PurrAnimator` runs an `AnimatorController` state machine inside the deterministic simulation, rolled back and replayed with the match, paused/scaled by `Match.timeScale`, and synced automatically to your GameObject's bone hierarchy.

## Scene and asset setup

1. Add a `PurrAnimator` component (in place of Unity's `Animator`, or right-click > **Make Simulated**) on a GameObject backed by a model asset (`.fbx`/`.dae`) with a Generic or Humanoid `Avatar` set on `PurrAnimator.avatar`.
2. Assign your `RuntimeAnimatorController` (`.controller`) to `PurrAnimator.runtimeAnimatorController`.
3. `PurrBuild` automatically exports the controller's state machine, parameters, transitions, clip events, and sampled bone poses (`PURRCLIP`) during the build.

## Driving parameters and reading state in simulated code

Take `PurrAnimator` as a parameter of `[Simulate]` / `[On<T>]` or fetch it via `GetComponent<PurrAnimator>()` (or cache it in a field in `Awake()`):

```csharp
public struct SwingHit : IEvent { }

public class Automaton : SimulatedIdentity
{
    public float moveSpeed;
    public int swingHits;

    [Simulate]
    void Drive(PurrAnimator anim)
    {
        anim.SetFloat("speed", moveSpeed);
        var state = anim.GetCurrentAnimatorStateInfo(0);
        if (state.IsName("Idle")) { /* ... */ }
    }

    [Command]
    public void Swing([Sender] PlayerID sender = default)
    {
        GetComponent<PurrAnimator>().SetTrigger("swing");
    }

    // Fired by an AnimationEvent with functionName == "SwingHit" on the Swing clip
    [On<SwingHit>]
    void OnSwingHit(SwingHit e)
    {
        swingHits += 1;
    }
}
```

- **Clip events**: add an `AnimationEvent` on a clip whose `functionName` matches a `public struct MyEvent : IEvent` type name. When the simulation crosses that clip timestamp, `PurrAnimator` dispatches the event deterministically to `[On<MyEvent>]` handlers on that entity.
- **Bone poses**: child bone `Transform`s matching the exported `Avatar` hierarchy are updated automatically from the simulation's sampled bone pose every frame.
- **Time scale**: `PurrAnimator` advances by `Match.deltaTime`, so `Match.timeScale = 0` freezes animations and clip events cleanly on every machine.
