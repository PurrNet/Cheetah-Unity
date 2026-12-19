<!-- Written by the framework's docs tool from its shared page scene-loads.md: edit that page and write it again, not this file. -->

# Restarting, the next level, and scenes beside each other

Simulated code changes the match's scenes with the engine's own call: the level again, the next level, a scene loaded
beside the others and unloaded. A load is the match's: it happens on every machine at the same tick, at the end of
the tick that asked for it, so every player sees the same scenes. It is rolled back and replayed with the match like
anything else simulated code does.

```csharp
using PurrNet;
using PurrNet.Cheetah;
using UnityEngine.SceneManagement;

public class Arena : SimulatedIdentity
{
    // The level again: everything in it is where the scene has it, and each player gets a body again
    [Command]
    public void Restart([Sender] PlayerID sender = default) => SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);

    // The next level in the build's list
    [Command]
    public void Next([Sender] PlayerID sender = default) => SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex + 1);
}
```

## A scene loaded alone

Loading a scene by itself unloads every scene the match had loaded, and loads that one, a fresh copy, even where it is
the scene that was loaded:

- **Its objects are made again**, as the scene file has them, and hear `EarlySpawned` and `Spawned` as at the start.
- **What the old scene had goes with it**, including the objects spawned in it, such as the players' bodies. Their
  `Destroyed` handlers run.
- **Every player joins again.** The new scene's objects hear `PlayerJoined` once for each player in the match, in
  player order, at the start of the next tick. So the spawner that gave each player a body when they joined gives
  them one in the new scene, and nothing else needs writing. An object that isn't in the new scene, such as one kept
  across loads, isn't told again.
- **The match goes on.** Its players, their connections, its time, its random numbers and the statics of your classes
  stay as they were. A static that should start over is set back by the code that starts the level.
- **The old scene's waits end**: a coroutine or an awaited function its objects started ends with them, as when the
  engine frees an object.

## Keeping an object across loads

`DontDestroyOnLoad` keeps an object of a scene when another scene is loaded alone, as it does in Unity. Its entity
leaves its scene, and its GameObject moves to Unity's DontDestroyOnLoad. The copy the new scene brings destroys
itself:

```csharp
using PurrNet.Cheetah;

public class Score : SimulatedIdentity
{
    public int points;
    public bool kept;

    [On<Events.EarlySpawned>]
    void Setup(Events.EarlySpawned e)
    {
        foreach (var other in FindAll<Score>())
        {
            if (other != this && other.kept)
            {
                Destroy(gameObject); // The new scene's copy: the kept one is there
                return;
            }
        }
        kept = true;
        DontDestroyOnLoad(gameObject);
    }
}
```

Put Score on a root GameObject. You can call `DontDestroyOnLoad(gameObject)` in either `EarlySpawned` or
`Spawned`. The root and its children stay together. `DontDestroyOnLoad`
of an object under another stops the build, naming the object and the one at the top it is under: call it on that
one, or move the object to the top of its scene. Where the build can't know (an object made under another as the
game runs), the Console shows the same words as an error, and the object stays in its scene.

## Scenes beside each other

`LoadSceneMode.Additive` loads a scene beside those loaded, and `SceneManager.UnloadSceneAsync` unloads it. Nobody
joins again for these.

```csharp
using PurrNet;
using PurrNet.Cheetah;
using UnityEngine.SceneManagement;

public class Shop : SimulatedIdentity
{
    [Command]
    public void Open([Sender] PlayerID sender = default) => SceneManager.LoadScene("ShopFloor", LoadSceneMode.Additive);

    [Command]
    public void Close([Sender] PlayerID sender = default) => SceneManager.UnloadSceneAsync("ShopFloor");
}
```

## Waiting for a load

`LoadSceneAsync` loads as `LoadScene` does. `yield return` waits for it: the match has the scene whole at the end of the
tick that asked, so the coroutine goes on in the next tick.

```csharp
using System.Collections;
using PurrNet;
using PurrNet.Cheetah;
using UnityEngine.SceneManagement;

public class Door : SimulatedIdentity
{
    [Command]
    public void Enter([Sender] PlayerID sender = default) => StartCoroutine(Travel());

    IEnumerator Travel()
    {
        var load = SceneManager.LoadSceneAsync("Cellar", LoadSceneMode.Additive);
        yield return load;
        // Cellar's objects are there from here
    }
}
```

## Naming a scene

A scene is named by its name, its path, or its index in the build's list (File > Build Profiles), as Unity names it.
A name or an index written in the code that isn't in the list stops the build, with the scenes the list has. One
worked out as the game runs that names no scene logs an error and loads nothing.

## Reading which scenes are loaded

`SceneManager` and `Scene` are read as in Unity, of the match's scenes, which are the same on every machine and go
back with a rollback. `SceneManager.GetActiveScene()` is the scene the match last loaded alone (at first, the
build's first scene). `Match.timeSinceLevelLoad` is the match's time since then, as `Match.time` is Unity's
`Time.time`.

```csharp
using PurrNet;
using PurrNet.Cheetah;
using UnityEngine.SceneManagement;

public class Waves : SimulatedIdentity
{
    public int wave;
    public string lastLoaded;

    [Simulate]
    void Spawning()
    {
        if (SceneManager.GetActiveScene().name != "Arena") return;      // or .buildIndex, .path, == another Scene
        if (SceneManager.GetSceneByName("Shop").isLoaded) return;       // the shop is open beside the arena
        wave = 1 + (int)(Match.timeSinceLevelLoad / 30);                // a wave each 30 seconds of this level
        lastLoaded = SceneManager.GetSceneAt(SceneManager.sceneCount - 1).name; // in the order the match loaded them
    }
}
```

A `Scene` has its `name`, `path`, `buildIndex`, `isLoaded` and `IsValid()`, and can be kept in a field, compared, and
given to `LoadScene` or `UnloadSceneAsync`. `GetSceneByBuildIndex`, `GetSceneByPath`, `loadedSceneCount` and
`sceneCountInBuildSettings` are there too. What a scene holds is found with `FindAll<T>()`.

## What isn't written in simulated code

Each of these is an error that says what to write instead:

- **A load from a view** (`[View]`, `View(() => ...)`, a local handler): it would change the scenes on one machine
  only. Load in simulated code, or call a `[Command]` that does.
- **`SceneManager.sceneLoaded`, `sceneUnloaded` and `activeSceneChanged`**: a scene's objects hear
  `[On<Events.Spawned>]` as the match loads it, and `[On<Events.Destroyed>]` as it unloads it.
- **`allowSceneActivation`, `completed`, `isDone` and `progress`**: the match has the scene whole at the end of the tick
  that loads it. Write what follows after `yield return load;`.
- **`SetActiveScene`, `MoveGameObjectToScene`, `CreateScene` and `MergeScenes`**, and a scene's `GetRootGameObjects()`
  and `rootCount`: these are Unity's scenes as this machine holds them. Find a scene's objects with `FindAll<T>()`.
- **`Time.timeSinceLevelLoad`**: write `Match.timeSinceLevelLoad`, as for the rest of `Time`.

A menu with no simulated objects that plain C# loads additively stays open when the match changes levels.
This works before or after the runner starts, even if the menu is in Build Settings. If simulated code loads
that same scene, the match owns its own copy. A scene with simulated objects open when the editor starts the
runner joins the match. Loading one by hand during a match gives this machine a separate copy and a warning.

A lobby that calls `Instantiate` in `PlayerJoined` owns the cars it makes, even if the handler only reads
the lobby's fields. Loading the race alone destroys those cars. Let the race's `PlayerJoined` create the new
cars. A spawner kept across loads belongs to no scene, so its cars stay until destroyed.
