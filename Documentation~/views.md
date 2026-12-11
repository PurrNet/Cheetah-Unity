<!-- Written by the framework's docs tool from its shared page views.md: edit that page and write it again, not this file. -->

# What only this machine shows

Your simulated code is the match: it runs the same on every machine, rolled back and checked. What a machine shows
(an animation, a sound, a UI panel, particles) is that machine's, and you write it apart from the match. A
class that derives from `SimulatedIdentity` holds both: the match's fields and code, and beside them what this machine shows of it.

```csharp
public struct Damage : IEvent
{
    public int amount;
}

public partial class Knight : SimulatedIdentity
{
    public int hp = 10;
    public Animator animator;
    public AudioSource hitSound;
    public GameObject gameOverPanel;
    public DeathScreen deathScreen;                              // a plain script of yours

    [On<Damage>] void Hurt(Damage d)                             // the match
    {
        hp -= d.amount;
        View(() => animator.SetTrigger("Hit"));                  // this machine, once the tick has run there
        if (hp <= 0) View(verified: true, () => deathScreen.Open());   // ...once the server confirmed the tick
    }

    [On<Damage>, Local] void ShowHurt(Damage d) => hitSound.Play();    // this machine, when it hears the event

    [View] void Show() => gameOverPanel.SetActive(hp <= 0);      // this machine, every frame
}
```

- **`View(() => ...)`**, where the cause is: each machine runs the lambda once, after the tick has run there, as it
  predicts it; with `verified: true`, once the server has confirmed the tick. What the lambda reads of the match is
  copied at the line it stands on, and it changes nothing of the match. It runs once, so what a machine that joins
  later must see goes in a `[View]` method.
- **A method marked `[On<T>, Local]`** hears an event of the match on this machine, as this machine predicted the tick: a rollback
  may take it back, so let it start an effect, not count. A method marked `[On<T>, Local, Verified]` hears it once the server confirmed
  the tick, never taken back.
- **A `[View]` method** runs on this machine every frame, reading the match's fields as this frame has them: a health
  bar, a panel shown while something is true, a model's wobble.
- **A `[Local]` field** is this machine's: never sent, rolled back or checked. Only this machine's code reads and
  writes it.
- A class with a `View(...)` is `partial`: each lambda becomes a method of a part of the class made for you. Your IDE
  offers to add the word.

## A line left in the match

In the match's code, a line that reaches Unity's objects or plain C# (an `Animator`, an `AudioSource`, a UI panel, a plain script) is refused at its line.

The error (PCS0548) says where it goes, with the wrap first among its fixes:

```csharp
[On<Damage>] void Hurt(Damage d)
{
    hp -= d.amount;
    animator.SetTrigger("Hit");   // error: wrap it where it is, View(() => animator.SetTrigger("Hit"));
}                                 // or write it in an [On<Damage>, Local] method that hears Damage, or in a [View]
```

Your IDE's fix wraps it where it stands, and **Make Simulated** wraps such lines when it ports a script (see
[Making your scripts simulated](porting.md)). An effect, an `Instantiate` of particles or a sound, is written the
same way (see [Effects](effects.md)).

## What a View is handed

What the lambda reads of the match is handed to it: numbers, bools, enums, vectors, rotations and colors, and an
entity. A line inside the lambda that changes the match is an error; one that calls the match's code says to work its
value out on the line before.

Your `ScriptableObject` assets are handed too. Text isn't yet: hand the View what the text is made from (a number, an
enum) and make the text inside it, or show it from a `[View]`, which reads the fields itself.

## What a view doesn't do

A view shows; it doesn't move, switch off or make what the match holds.

This machine's code that moves a simulated object, turns one off or makes one is an error: move or turn a child that
only shows (a model with nothing simulated on it), or do it in the match's code.

That is moving a simulated object, turning one off, switching a simulated script off or instantiating a simulated
prefab in a `[View]`, an `[On<T>, Local]` or a `View(...)`. A child that only shows has no simulated script,
`PurrRigidbody` or collider.

## Still taken out for you

Until they are decided, two kinds of line stay where you wrote them and are taken out of the match for you: a raise of
a C# event, a delegate or a `UnityEvent` (`OnChanged?.Invoke(hp)`), whose plain C# listeners hear it on each machine
once the tick has run (see [C# events between scripts](events.md)); and an `Instantiate` whose field the
Inspector decides (see [Effects](effects.md)).
