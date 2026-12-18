<!-- Written by the framework's docs tool from its shared page dev.md: edit that page and write it again, not this file. -->

# Cheats and developer tools

Mark a cheat, a debug view or a whole test script `[Dev]`, and only the editor and Development Builds have it. A normal
build has none of its code, so players can't find it or send it to your server.

```csharp
public class Gun : SimulatedIdentity
{
    public int ammo = 6;

    // The server of a normal build doesn't know this command. In a development one, only the gun's owner may send it
    [Dev, Command, WithOwnership]
    public void GiveAmmo(int amount) => ammo += amount;

    [Dev, View]
    void DrawAmmo() => Debug.DrawRay(transform.position, Vector3.up * ammo, Color.yellow);
}

// A whole script: your own debug menu
[Dev]
public class CheatMenu : MonoBehaviour
{
    public Gun gun;

    void OnGUI()
    {
        if (GUILayout.Button("Give ammo")) gun.GiveAmmo(30);
    }
}
```

`[Dev]` goes on a method, a class, a struct or an enum. Fields can't have it: put a development-only field in a `[Dev]`
script on the same object.

## Which builds have it

| Where | Has `[Dev]` code |
|---|---|
| Play in the editor | Yes |
| A player with **Development Build** ticked | Yes |
| A player without it | No |
| A dedicated server built for **Editor Play and Development Builds** | Yes |
| A dedicated server built for **Built players (release)** | No |

**Once your game has simulated `[Dev]` code, the editor can't join a normal build**, because they no longer run the same
game. The player that can't join is told so. To test against the editor, tick **Development Build**. A game with no
simulated `[Dev]` code isn't affected.

## Using it from other code

Code that every build has can't use `[Dev]` code. You get an error in the editor (`PCS0599`), not a broken build later:

```
`GiveAmmo` is [Dev], so `OnGUI` can't use it: a release build doesn't have it. Mark `OnGUI` [Dev] too, or put the line in `#if UNITY_EDITOR || DEVELOPMENT_BUILD`.
```

Mark the code that uses it `[Dev]` too. In plain C# you can also use Unity's own check:

```csharp
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        gun.GiveAmmo(30);
#endif
```

Don't connect a UnityEvent that simulated code raises to a `[Dev]` method: it's the same error.

## What stays in a normal build

- An object with a `[Dev]` script on it stays in the scene, with its other components. The script does nothing.
- The **names** of `[Dev]` classes and methods stay in your C# files, and so do their fields and the values you gave
  them. Their code and the text inside it are gone. Don't put a secret in a `[Dev]` field.
