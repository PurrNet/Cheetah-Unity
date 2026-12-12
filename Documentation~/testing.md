# Testing your game

A PlayMode test (Unity Test Framework) loads your scene, starts the match, presses keys and reads what happened.
The tests below play [the arena shooter](shooter.md).

## The assemblies

A test assembly can't name the classes of `Assembly-CSharp`, so the game's scripts go in an assembly of their own:
a folder with the scripts and an `.asmdef`.

`Assets/Game/Game.asmdef`:

```json
{
  "name": "Game",
  "references": ["PurrNet.Runtime", "PurrNet.Simulation.Api", "UnityEngine.UI"]
}
```

`Assets/Tests/Tests.asmdef`:

```json
{
  "name": "Tests",
  "references": ["Game", "PurrNet.Runtime", "PurrNet.Simulation.Api", "PurrNet.Simulation.Runtime", "UnityEngine.UI"],
  "optionalUnityReferences": ["TestAssemblies"]
}
```

`[On<T>]` needs C#'s preview language in Unity's compiler: a folder with an `.asmdef` has a `csc.rsp` beside it that
says `-langversion:preview`. The package writes it the first time Unity compiles the assembly: that compile's log
says `CS8652: The feature 'generic attributes' is currently in Preview`, and Unity compiles again at once with the
file, in the same run. A `csc.rsp` of yours that names another `-langversion:` is left as you wrote it.

`PurrNet.Simulation.Api` is what simulated scripts use; `PurrNet.Simulation.Runtime` has the `PurrRunner`, which a
test starts the match with. `PurrNet.Runtime` is PurrNet's, for `PlayerID`. The scenes a test loads are in the
build's scene list (File > Build Profiles).

## The tests

```csharp
using System.Collections;
using NUnit.Framework;
using PurrNet.Simulation.Unity;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public class ArenaTests
{
    PurrRunner runner;
    string held;

    // The keys the test holds, given to the match as this machine's input each frame
    void Press(ref PurrEmbedInput input)
    {
        if (held != null) input.Hold(held);
    }

    [UnitySetUp]
    public IEnumerator Open()
    {
        yield return SceneManager.LoadSceneAsync("Arena");
        // Play makes the runner for you; a test makes its own
        runner = Object.FindAnyObjectByType<PurrRunner>();
        if (runner == null) runner = new GameObject("Purr").AddComponent<PurrRunner>();
        runner.EditInput += Press;
        Assert.IsTrue(runner.Running, $"the match runs: {runner.Message}");
    }

    [UnityTearDown]
    public IEnumerator Close()
    {
        runner.EditInput -= Press;
        Object.Destroy(runner.gameObject);
        yield return null;
    }

    [UnityTest]
    public IEnumerator TheHostsPlayerWalksRight()
    {
        // The match makes the host's player as it starts: wait for it
        Player me = null;
        var until = Time.realtimeSinceStartup + 10;
        while (me == null)
        {
            Assert.Less(Time.realtimeSinceStartup, until, "a player was made for the host");
            yield return null;
            foreach (var p in Object.FindObjectsByType<Player>(FindObjectsSortMode.None))
                if (p.isOwner) me = p;
        }

        var from = me.transform.position.x;
        held = "d";
        yield return new WaitForSeconds(1);
        held = null;
        Assert.Greater(me.transform.position.x, from + 2, "D moved the player right");
    }

    [UnityTest]
    public IEnumerator SpaceFiresAShotThatGoesAfterTwoSeconds()
    {
        yield return new WaitForSeconds(0.5f);
        held = "space";
        yield return new WaitForSeconds(0.2f);
        held = null;
        Assert.AreEqual(1, Object.FindObjectsByType<Projectile>(FindObjectsSortMode.None).Length, "one shot, however long Space is held");
        yield return new WaitForSeconds(2.5f);
        Assert.AreEqual(0, Object.FindObjectsByType<Projectile>(FindObjectsSortMode.None).Length, "the shot is gone after 2 seconds");
    }
}
```

- **The runner** (`PurrRunner`) is what plays the match on this machine. Play adds one for any scene with a simulated
  script; a test's scene is loaded by the test, so it adds one itself. `runner.Running` is true once the match has started, and
  `runner.Message` says why not where it hasn't.
- **Keys** go to the match through `runner.EditInput`, each frame, by the name the Input System gives the key: `"a"`,
  `"d"`, `"space"`, `"leftArrow"`, `"enter"`. Call `input.Hold(...)` more than once in the same callback to hold
  multiple keys together (for example, holding `"w"` and `"space"` to dash forward). Unity's own key presses don't reach a test.
  In headless `-batchmode -nographics` runs, frames run unthrottled (1000+ FPS), so hold a key across real time (for example
  `yield return new WaitForSeconds(0.1f)` or checking `Time.realtimeSinceStartup`, at least `0.08s`) rather than a small fixed
  number of `yield return null` frames so the simulation tick is guaranteed to sample it.
- **What the match did** is read as a HUD reads it: the simulated objects' fields and transforms, as this frame
  shows them. Wait for it by frames or seconds (`yield return null`, `WaitForSeconds`); the match runs its ticks
  between them. Integer/bool fields update immediately; `float` and `Vector3` fields interpolate across frames between
  ticks, so in high-FPS headless `-batchmode -nographics` tests a newly set float (such as a cooldown jumping from `0`
  to `3.0`) may read a tiny blended value on its first frame unless marked `[Snap]` (e.g. `[Snap] public float stunTimer;`).
  Transforms glide between ticks the same way unless snapped (`entity.Snap()` in an `[On<T>]` handler).
- **A target to shoot at**: a scene of its own, with a `Player` placed in it that nobody owns. It stands still,
  since `With(typeof(Owner))` runs only for an owned one. Put the scene in the build's scene list too. The match
  plays the scenes open as the runner starts, and the build's first scene isn't loaded unless it's one of them, a
  match the test starts again included.

## Checkpoints and runtime desync checks

On `PurrRunner`, you can verify determinism at runtime and save/restore full simulation snapshots:

```csharp
runner.SetDesyncCheck(true); // re-simulates each tick and logs any divergence

byte[] checkpoint = runner.SaveCheckpoint(out string said); // `said` is a status message even on success; check `checkpoint != null`
// ... advance the match and mutate state ...
bool restored = runner.LoadCheckpoint(checkpoint, out string loadSaid);
```

- `SetDesyncCheck(true)` verifies that every simulated tick produces bit-identical state on re-execution (0 desyncs expected).
- `SaveCheckpoint(out string said)` returns a complete deterministic binary snapshot (`byte[]`, non-null on success) and populates `said` with a status/error sentence; `LoadCheckpoint(bytes, out string said)` returns `true` when restored.
- Note: if your test or editor script imports both `System.IO` and `PurrNet.Simulation`, qualify `System.IO.Path` and `System.IO.Directory` explicitly (or add `using Path = System.IO.Path; using Directory = System.IO.Directory;`).

## Running them

In the editor: Window > General > Test Runner, PlayMode. From a command line, after the editor has built the game
(saving a script does; `-executeMethod PurrNet.Simulation.Editor.PurrBuild.Batch` builds it in batch mode):

```
Unity -batchmode -nographics -projectPath . -runTests -testPlatform PlayMode -testResults results.xml
```
