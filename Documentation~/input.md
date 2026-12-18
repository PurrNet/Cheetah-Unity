<!-- Written by the framework's docs tool from its shared page input.md: edit that page and write it again, not this file. -->

# Input in a simulated game

Your simulated code reads the players' input, and you write no networking for it. Each tick every player's input is
sent, and every machine runs your code with the same input, rolled back and replayed with the match.

## Whose input it is

A method that runs for an object reads the input of **the player who owns the object**, on every machine. An object
nobody owns reads **the host's**.

```csharp
public class Turret : SimulatedIdentity
{
    public float speed = 90f;

    [Simulate, With(typeof(Owner))]
    void OnTick()                                    // reads the owner's keys, mouse and camera
    {
        transform.Rotate(0f, Input.GetAxisRaw("Horizontal") * speed * Match.deltaTime, 0f);
    }
}
```

In a game of one player that is the player's. In a game of several, give each player's object its owner where you
make it:

```csharp
public class Spawner : SimulatedIdentity
{
    public Turret turretPrefab;

    [On<Events.PlayerJoined>]
    void AddPlayer(Events.PlayerJoined joined)
    {
        var turret = Instantiate(turretPrefab);
        turret.GiveOwnership(joined.player);         // their input turns it
    }
}
```

A `[View]` method reads **this machine's** input, this frame's: it only shows.

Give the method `[With(typeof(Owner))]` so it runs for owned objects. The compiler gives a hint (PCS0935) where a
method reads input and nothing says whose.

A menu button that changes the match sends a command instead: [Commands](commands.md).

## Keys, buttons and axes

Your simulated code reads input as a Unity script does: `Input.GetKey`, `Input.GetAxisRaw("Horizontal")`,
`Keyboard.current`, `Camera.main.ScreenPointToRay(Input.mousePosition)`. You write no input struct. When purr builds
the game it sends, for each player, what your code reads and nothing else.

| You write | The simulation reads |
|---|---|
| `Input.GetKey(KeyCode.W)`, `GetKeyDown`, `GetKeyUp` | that key held, going down this tick, going up this tick |
| `Input.GetMouseButton(0)` to `(4)` | the mouse's buttons |
| `Input.GetAxisRaw("Horizontal")`, `Input.GetButton("Jump")`, `GetButtonDown`, `GetButtonUp` | the name's bindings in your project's Input Manager (Project Settings > Input Manager): its keys, buttons, mouse and joystick axes, dead zone, sensitivity and invert |
| `Input.GetAxis("Mouse X")`, `"Mouse Y"`, `"Mouse ScrollWheel"` | what the mouse moved since the last tick, at the name's sensitivity |
| `Keyboard.current.spaceKey.isPressed`, `Mouse.current.leftButton`, `Gamepad.current.leftStick.ReadValue()` | the same, by the Input System's names |

`GetAxis` is read as `GetAxisRaw` (a hint says so, with the one line that eases it).

A name you added in Project Settings > Input Manager (`"Sprint"`, `"Strafe"`) is read by its bindings, and a
default whose keys you changed by the keys you gave it. Change a binding and the next build has it. A name your
Input Manager doesn't have is a build error that lists the names it has.

**Refused, with what to write instead:**

- **An axis read as a button** (`Input.GetButton("Horizontal")`, or any name with a negative button): read it
  with `Input.GetAxisRaw` and test the number (`> 0`).
- **An entry of joystick 2 or above**: each player has one pad, on their own machine. Set its Joy Num to "Get
  Motion from all Joysticks".
- **A button or an axis the simulation's devices don't have** (a key named `"hyper"`, a joystick's 8th axis): the
  error lists the ones there are.

With `using UnityEngine.InputSystem;` beside `using PurrNet.Cheetah;`, `Keyboard`, `Mouse`, `Gamepad`, `Pointer`
and `Touchscreen` are the Input System's, as in any Unity script: no alias needed.

## A pad without the Input System package

With the Input System package, the simulation reads the pad itself. Without it (Project Settings > Player > Active
Input Handling set to Input Manager), Unity gives a stick, a trigger or the d-pad only under a name of your Input
Manager, so the simulation reads them there by eight entries of its own, "Purr Joystick X Axis" and on. You do
nothing for them: the editor adds the ones your Input Manager lacks as it loads, as Play starts and before a player
build, and leaves your own entries as they are. They are saved in `ProjectSettings/InputManager.asset`, so commit
them with your project; a player build carries them. A game that reads `Input.GetAxisRaw("Horizontal")` moves with
the pad's left stick as with the keys.

If the file can't be written (read-only, not checked out in your version control), the Console says so once, and a
stick reads 0 until it can be.

## A key, a button's name or a tag set in the Inspector

```csharp
public class Door : SimulatedIdentity
{
    public KeyCode useKey = KeyCode.E;     // each door's own, set in the Inspector
    public string letIn = "Player";        // the tag it lets in
    public Door visitor;
    public int opened, passing;

    [Simulate, With(typeof(Owner))]
    void OnTick()
    {
        if (Input.GetKeyDown(useKey)) opened++;
        if (visitor.CompareTag(letIn)) passing++;
        if (opened == 2) useKey = KeyCode.F;
    }
}
```

A `KeyCode` field read as a key can be the keys it is given **by name**:
- the one it is declared with;
- those your code gives it (`useKey = KeyCode.F;`, or `new Door { useKey = KeyCode.G }` where you make one);
- those the Inspector gives your prefabs' and scenes' objects.

purr's build finds them all, and each player's input sends those keys and no others. A prefab you add later is found
by the next build. A `string` field you read as a tag (`CompareTag(letIn)`, `other.tag == letIn`, `tag = alarm`) is
the same, for the tags your code names: the match keeps which of them it holds, a number, not its text. You can
search by it too:

```csharp
public string enemyTag = "Enemy";                   // "Boss" on the turrets that aim at bosses

[Simulate]
void OnTick()
{
    foreach (GameObject enemy in GameObject.FindGameObjectsWithTag(enemyTag)) { ... }
    GameObject first = GameObject.FindWithTag(enemyTag);
}
```

A search goes through each tag your code names and takes the one the field holds, so a turret set to `"Boss"` in the
Inspector finds what your code calls a boss. The objects come in the simulation's order, the same on every machine,
not Unity's. Plain C# (a HUD) reading `enemyTag` reads the object's own value, what the Inspector gave it, not what
the match changed it to; the Console says so where it reads it. So is a `string` field you read as one of the Input
Manager's names (`public string fireButton = "Fire1";` read as `Input.GetButtonDown(fireButton)`), for the names your
Input Manager has.

**Refused, with what to write instead:**

- **A key chosen while the game runs** (`useKey = key;` in a `[Command]`, a local, `useKey++`): it could be any
  key, which would send the whole keyboard every tick. A key the player rebinds is their machine's: keep it in a
  MonoBehaviour, read it there and call a `[Command]`.
- **A key the simulation's devices don't have** (`KeyCode.F13`), in your code or in the Inspector. The error lists
  the keys there are: the keyboard by place, the mouse's five buttons, the gamepad's.
- **A name chosen while the game runs** given to a field read as a button's name (`fireButton = picked;`): give it
  a name by name. A field set in the Inspector to a name your Input Manager doesn't have is a build error.
- **A tag field set in the Inspector to a tag your code names nowhere.** Name it where you ask for it
  (`CompareTag("Respawn")`), or give the field that tag in code.
- **A tag chosen while the game runs** given to a tag field (`enemyTag = picked.ToString();`): pick by the text among
  the tags your code names, `enemyTag = picked.ToString() == "Boss" ? "Boss" : "Enemy";`. The error writes that line.
- **A search by a local or a parameter** (`GameObject.FindWithTag(name)`): search by each tag's name, or keep the tag in
  a field.

## The camera and the screen

```csharp
public class Turret : SimulatedIdentity
{
    public Vector3 target;
    public Quaternion facing;

    [Simulate, With(typeof(Owner))]
    void OnTick()
    {
        Ray ray = Camera.main.ScreenPointToRay(Input.mousePosition);
        facing = Quaternion.LookRotation(ray.direction);
        if (Physics.Raycast(ray, out RaycastHit hit)) target = hit.point;
    }
}
```

**In simulated code, `Camera.main` is the camera of the player who owns the object**, on that player's machine.
What your code asks of it there (a ray through the pointer, a place in the world under it, a fraction of the screen)
is worked out by Unity on that player's machine every frame, and sent as that player's input. Every other machine
uses what the owner's machine sent, so the turret turns the same way everywhere. The query after it is the
simulation's own, on the simulation's bodies.

This works for an expression made of `Camera.main`, the pointer (`Input.mousePosition`,
`Mouse.current.position`, `Pointer.current.position`), the screen's size (`Screen.width`, `Screen.height`), what a
camera works out (`ScreenPointToRay`, `ScreenToWorldPoint`, `ScreenToViewportPoint`, `WorldToScreenPoint`, and the
viewport's), numbers and Unity's vector math. Keep the answer in a local and use it as you like. You add nothing to
your scene for it, and it works the same in a player build. The same expression written twice is sent once.

Tag the camera that shows the player's view **MainCamera** (Unity's new scenes do). In a scene with none the values
are zero, and the Console says so once.

**Refused, with what to write instead:**

- **A pixel place kept in a field** (`at = Input.mousePosition;`): another player's screen is another size. Keep
  what it means: a place in the world, a ray, or a fraction of the screen (`Input.mousePosition.x / Screen.width`).
  A pixel place read in a tick and kept in a local is fine.
- **A camera held in a field** (`public Camera eye;`) that is any camera but `Camera.main`: ask `Camera.main`. A
  field your code gives nothing but `Camera.main` (`cam = Camera.main;` in `Start`, or `if (cam == null) cam =
  Camera.main;`) is that camera, and compiles; one the Inspector shows needs `cam = Camera.main;` in an
  `[On<Events.EarlySpawned>]` or `[On<Events.Spawned>]` method, as a statement of its own, which replaces the
  Inspector's camera. A camera of each object's own belongs to plain C# (a MonoBehaviour), which can call a
  `[Command]` with what it found.
- **In a `[Command]`**: it runs for what a player sent. Ask the camera where you call the command, and send the
  answer as its parameter.
- **In a coroutine, or a method run later by `Invoke`**: input is a tick's. Keep what it needs in a field a
  `[Simulate]` method sets.
- **What of the camera is Unity's object** (`Camera.main.transform`): read the place you need from what the camera
  works out instead.

## Touch

```csharp
public class Swiper : SimulatedIdentity
{
    public Vector2 dragged;
    public int taps;
    public Vector3 aim;

    [Simulate, With(typeof(Owner))]
    void OnTick()
    {
        if (Input.touchCount > 0)
        {
            Touch touch = Input.GetTouch(0);
            if (touch.phase == TouchPhase.Moved) dragged += touch.deltaPosition;
        }
        foreach (Touch each in Input.touches)
            if (each.phase == TouchPhase.Began) taps++;
        Ray ray = Camera.main.ScreenPointToRay(Input.GetTouch(0).position);
        aim = ray.direction;
    }
}
```

| You write | The simulation reads |
|---|---|
| `Input.touchCount`, `Input.touches.Length` | the fingers on the owner's screen this tick, one lifting among them |
| `Input.GetTouch(n)`, `Input.touches[n]`, `foreach (Touch t in Input.touches)` | the nth finger, the first to touch first |
| a touch's `phase`, `deltaPosition`, `fingerId` | Began, Moved, Stationary or Ended this tick; what it moved since the last tick, in pixels; its slot, 0 to 9, the same while it touches |
| `Input.touchSupported` | whether the owner's machine has a touch screen |
| `Touchscreen.current.primaryTouch.press.wasPressedThisFrame`, `.delta.ReadValue()`, `.touchId`, `.phase`, `touches[i]` | the same, by the Input System's names |

**A finger's place** is on the owner's screen, like the mouse's: asked of `Camera.main` (a ray, a place in the
world) it is worked out on the owner's machine and sent, for a finger by a number you write
(`Input.GetTouch(0)`, or a local given it) or the primary touch. A `[View]` method reads it as it is.

**Refused, with what to write instead:**

- **A finger's `tapCount`, `pressure`, `radius`, `type`, `deltaTime`**: not sent. Count taps in a field of your
  own (`if (touch.phase == TouchPhase.Began) taps++;`).
- **A finger's place by a number worked out** (`Input.GetTouch(i).position` in a loop) or a slot's
  (`Touchscreen.current.touches[i].position`): ask it of a finger by a number you write, or of the primary touch.
- **A finger as a value** (handed to a method, kept in a field): read what you need of it where you use it, or
  name it with a local (`Touch touch = Input.GetTouch(0);`).

## Your own input

Input of your own (where the mouse points, a stick and a button read together) is a type the player's machine fills
from its `Devices` once a tick. The match sends it and hands it to a tick method of the objects that player owns.
Each button has `pressed` (held at any time since the last tick), `down` (going down this tick) and `up` (going up
this tick).

```csharp
public struct Aim : IInput
{
    public Vector2 at;
    public bool kick;

    void Sample(in Devices devices)
    {
        at = devices.mouse.position;
        kick = devices.keyboard.space.down || devices.mouse.left.down;
    }
}

public class Kicker : SimulatedIdentity
{
    public int kicks;
    public Vector2 aimedAt;

    [Simulate, With(typeof(Owner))]
    void Kick(in Aim aim)                                   // the owner's Aim, that tick
    {
        aimedAt = aim.at;
        if (aim.kick) kicks++;
    }
}
```

`Devices` has the `keyboard` (each key by its place: `w`, `space`, `leftShift`, `upArrow`, `digit1`...), the `mouse`
(`left`, `right`, `middle`, `position`, `delta`, `scroll`), the first `gamepad`, the `touchscreen` and the `pointer`.
While a player's input is late and guessed, a field marked `[Absolute]` (a point in the world) keeps its last value,
and the others go back to their defaults, so a held button doesn't stay held.

## Where the simulation differs

- **A tick, not a frame.** A key going down is true for one tick. A key tapped between two ticks is not lost.
- **Whose input.** In your engine, input is this machine's. In simulated code it is the owner's, on every machine.

- **No easing on `GetAxis`.**
- **A joystick's axes use Unity's Windows Xbox pad numbering** on every machine when reading through the legacy Input
  Manager: X and Y for the left stick, the 3rd for both triggers, the 4th and 5th for the right stick, the 6th and 7th
  for the d-pad, and the 9th and 10th for each trigger. Off Windows, Unity numbers some axes differently per driver
  (for example, on macOS the right stick is typically the 3rd and 4th; on Linux the triggers are the 3rd and 6th).
  Use the Input System package for cross-platform gamepad support.
- **The camera's answers are a tick's**: what the owner's machine worked out in the frame its input was taken.
- **A finger lifts as a key does**: seen going up the tick after it lifted. In that tick it comes after the fingers
  still on the screen, so where the first finger lifts while a second holds, `GetTouch(0)` is the second.
  Canceled reads as Ended. A tap within one tick is Began, then Ended the tick after.
- **A key field is the keys it was given by name.** One set on an object purr's build never saw (from an asset
  bundle) is never held.
