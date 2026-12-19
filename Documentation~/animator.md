<!-- Written by the framework's docs tool from its shared page animator.md: edit that page and write it again, not this file. -->

# Animation the match depends on

Most animation is only looks: play it from this machine's code with the engine's own animation, and nothing changes
(see [What only this machine shows](views.md)).

Use `PurrAnimator` when the match depends on the animation: a sword that hits at a certain frame, a hand bone that
holds a hitbox, a step that moves the character. `PurrAnimator` runs the state machine inside the match. It is rolled
back and replayed with the match, it follows the match's time scale, and the bones on screen follow the match's pose.

## Setting it up

1. Add a `PurrAnimator` component in place of Unity's `Animator` (or right-click it > **Make Simulated**), on a
   GameObject of a model (`.fbx`, `.dae`). Set its `avatar` to the model's Generic or Humanoid `Avatar`.
2. Set its `runtimeAnimatorController` to your Animator Controller (`.controller`).
3. The build takes the controller's states, parameters, transitions, clip events and bone poses with it.

The Avatar must live in an asset whose main object is the model, such as an imported FBX or a prefab with an
embedded Avatar. A standalone Avatar asset has no model for the exporter to sample. The build uses the hierarchy
in that asset, so adding a parent in the scene won't change which bones a clip can reach.

For Generic clips, read each Transform path from the imported model root. For example, `Pelvis/Hand` needs a
child named `Pelvis` with a child named `Hand`. If the importer made `Pelvis` the root, the path is now `Hand`.
Every Transform path must exist, even if other bones move correctly. The empty path targets the root.
Rigs can share a clip when each has all the paths the clip animates. If a path is missing, choose the matching
Avatar, preserve the original hierarchy on import, or update the clip paths. Humanoid muscle animation uses
Unity's Avatar mapping.

## Driving it from simulated code

Set its parameters and read its state in the match, as you would with the engine's own animator:

```csharp
using PurrNet;

public struct SwingHit : IEvent { }

public class Automaton : SimulatedIdentity
{
    public float moveSpeed;
    public bool swingQueued;
    public bool idle;
    public int swingHits;

    [Command]
    public void Swing([Sender] PlayerID sender = default) => swingQueued = true;

    [Simulate]
    void Drive(PurrAnimator anim)
    {
        anim.SetFloat("speed", moveSpeed);
        if (swingQueued)
        {
            anim.SetTrigger("swing");
            swingQueued = false;
        }
        idle = anim.GetCurrentAnimatorStateInfo(0).IsName("Idle");
    }

    // An AnimationEvent on the Swing clip whose Function is "SwingHit"
    [On<SwingHit>]
    void OnSwingHit(SwingHit e)
    {
        swingHits += 1;
    }
}
```

Take `PurrAnimator` as a parameter of a `[Simulate]` or `[On<T>]` method, or get it with
`GetComponent<PurrAnimator>()` (or keep it in a field set in `Awake()`). Its members are those of Unity's `Animator`:
`SetFloat`, `SetBool`, `SetInteger`, `SetTrigger`, `ResetTrigger`, `GetCurrentAnimatorStateInfo`,
`GetNextAnimatorStateInfo`, `GetAnimatorTransitionInfo`, `IsInTransition`, `Play`, `CrossFade`, layer weights.

## Clip events

A clip event runs a match event at a moment of an animation, on every machine, when the match's animation crosses it.

Add an `AnimationEvent` to a clip whose **Function** is the name of a `public struct MyEvent : IEvent`. Its
`[On<MyEvent>]` methods on that object run when the match crosses the event's time. The event's float, int and string
go into the struct's one field of each kind.

## Bones and time

- **Bones**: the bones of the model are placed from the match's pose every frame, so what a player sees is what the
  match's hitboxes saw, rollbacks included.
- **Time**: `PurrAnimator` advances by the match's scaled tick length, so pausing the match (a time scale of `0`)
  freezes animations and clip events on every machine (see [The match clock](time-scale.md)).
