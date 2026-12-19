<!-- Written by the framework's docs tool from its shared page testing.md: edit that page and write it again, not this file. -->

# Testing your game

A test plays the match as a player would: it starts the match, presses keys, lets ticks run and reads what the match
did. The match runs the same way in a test as in Play, so what a test reads is what a player gets.
The web examples use the starter's `Runner`. The other examples play [the arena shooter](shooter.md).

A PlayMode test (Unity Test Framework) loads your scene, starts the match, presses keys and reads what happened.

A project made from one of Unity's templates has the Test Framework. A minimal one adds it: Window > Package Manager,
**+** > **Install package by name...**, `com.unity.test-framework` (or `"com.unity.test-framework": "1.4.6"` in
`Packages/manifest.json`, the version Unity 6000.0 offers).

## The assemblies

A test assembly can't name the classes of `Assembly-CSharp`, so the game's scripts go in an assembly of their own:
a folder with the scripts and an `.asmdef`.

`Assets/Game/Game.asmdef`:

```json
{
  "name": "Game",
  "references": ["PurrNet.Runtime", "PurrNet.Cheetah.Api", "PurrNet.Cheetah.Runtime", "UnityEngine.UI"]
}
```

`Assets/Tests/Tests.asmdef`:

```json
{
  "name": "Tests",
  "references": ["Game", "PurrNet.Runtime", "PurrNet.Cheetah.Api", "PurrNet.Cheetah.Runtime", "UnityEngine.UI"],
  "optionalUnityReferences": ["TestAssemblies"]
}
```

`[On<T>]` needs C#'s preview language in Unity's compiler: a folder with an `.asmdef` has a `csc.rsp` beside it that
says `-langversion:preview`. The package writes it the first time Unity compiles the assembly: that compile's log
says `CS8652: The feature 'generic attributes' is currently in Preview`, and Unity compiles again at once with the
file, in the same run. A `csc.rsp` of yours that names another `-langversion:` is left as you wrote it.

`PurrNet.Cheetah.Api` is what simulated scripts use; `PurrNet.Cheetah.Runtime` has the `PurrRunner`, which a
test starts the match with, and which a plain script of the game reads too (`PurrRunner.Current.Room`, a menu's room
code). Standalone projects get `PlayerID` from `PurrNet.Cheetah.Runtime`. In a standalone game you can omit
`PurrNet.Runtime` from both lists. Include it when PurrNet supplies `PlayerID`. Omit `UnityEngine.UI` if neither
assembly uses it. The scenes a test loads are in the
build's scene list (File > Build Profiles).

## The tests

```csharp
using System.Collections;
using NUnit.Framework;
using PurrNet.Cheetah.Unity;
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
- **The mouse** goes the same way, in the same callback: `input.mouseX` and `input.mouseY` are the pointer, in the
  screen's logical pixels from its **top** left (y goes down, unlike `Input.mousePosition`), and `input.mouseButtons` the
  held buttons, a bit each: left `1`, right `2`, middle `4` (`input.mouseButtons |= 1;` holds the left button).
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

## Find what doesn't agree: the desync check

Two machines that disagree are corrected by the server, which a player sees as a jump. The desync check runs every
tick twice and names the field that came out otherwise. A game whose simulated code is right has none. It costs time,
so turn it on to look for something, or in a test: code that isn't the same on every machine shows up there
before it shows up between two.

```csharp
runner.SetDesyncCheck(true); // re-simulates each tick and logs any divergence
```

## Save and restore the match

A checkpoint is the whole match as bytes. Loading it goes back to it, on this machine.

```csharp
byte[] checkpoint = runner.SaveCheckpoint(out string said); // `said` is a status message even on success; check `checkpoint != null`
// ... advance the match and mutate state ...
bool restored = runner.LoadCheckpoint(checkpoint, out string loadSaid);
```

A checkpoint loads after the game's code has changed too: fields are matched by name.

- `SaveCheckpoint(out string said)` returns a complete deterministic binary snapshot (`byte[]`, non-null on success) and populates `said` with a status/error sentence; `LoadCheckpoint(bytes, out string said)` returns `true` when restored.
- `LoadCheckpoint` starts the Time Travel recording (below) over: what was kept is of the match that ended there, so
  `Recording()` after it begins at the checkpoint's tick.
- Note: if your test or editor script imports both `System.IO` and `PurrNet.Cheetah`, qualify `System.IO.Path` and `System.IO.Directory` explicitly (or add `using Path = System.IO.Path; using Directory = System.IO.Directory;`).

## Recording, replaying and going back in time

On the machine that runs the match, the runner can record every tick, show an earlier one again, and replay a
recording while it checks that each tick comes out the same: the world after each replayed tick has the hash it had
when it was played.

Compare hashes across machines only for the same verified tick of the same full world. With visibility filtering,
the server holds private state and each player can have a different world. Compare the public fields that should
agree and check separately that private data stays hidden. A zero live hash is insufficient evidence of agreement.
Pause and select a tick kept by both machines before reading the hash.

The editor's window for it is **Tools > PurrNet Cheetah > Time Travel**; a test does the same through `PurrRunner`:

```csharp
using System.Collections;
using NUnit.Framework;
using PurrNet.Cheetah.Unity;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public class ReplayTests
{
    PurrRunner runner;

    [UnitySetUp]
    public IEnumerator Open()
    {
        yield return SceneManager.LoadSceneAsync("Arena");
        runner = Object.FindAnyObjectByType<PurrRunner>();
        if (runner == null) runner = new GameObject("Purr").AddComponent<PurrRunner>();
    }

    [UnityTearDown]
    public IEnumerator Close()
    {
        Object.Destroy(runner.gameObject);
        yield return null;
    }

    [UnityTest]
    public IEnumerator TheMatchReplaysTheSame()
    {
        yield return new WaitForSeconds(2);                  // play something

        Assert.IsTrue(runner.Pause(), runner.Travel.Why);
        byte[] recording = runner.Recording();               // the match from its start, null with nothing recorded
        uint last = runner.Travel.last;
        Assert.IsTrue(runner.ShowTick(last));
        ulong played = runner.Travel.hash;                   // the world after the last tick

        Assert.IsTrue(runner.Replay(recording), runner.Travel.Refused);
        yield return null;
        Assert.IsTrue(runner.ShowTick(last), $"Replay stopped at {runner.Travel.checkedTo}, unreadable {runner.Travel.unreadable}");
        yield return null;
        Assert.AreEqual(0u, runner.Travel.differs, "the first tick that came out otherwise");
        Assert.AreEqual(0u, runner.Travel.unreadable, "the first tick this build couldn't replay");
        Assert.AreEqual(runner.Travel.last, runner.Travel.checkedTo);
        Assert.AreEqual(played, runner.Travel.hash);

        runner.EndReplay();                                  // back to the match, paused where it was
        runner.Resume();
    }
}
```

What is kept is set on the runner:

- **`timeTravel`**: `PurrTimeTravel.Editor` (what a new runner has), `EditorAndPlayers` (built players too, so a
  tester's recording comes with a bug report) or `Off`.
- **`keepSeconds`** (10): how many seconds of the latest ticks show at once. Earlier ones are made again from the
  recording's start, which takes longer.
- **`KeepTicks()`** applies the two after you change them while the match runs. A match that wasn't recorded is
  recorded from then on.

| Call | What it does |
|---|---|
| `Pause()`, `Resume()` | stops the match at its latest tick, and lets it go on. While a recording shows: stops and plays it |
| `Step()` | one tick on |
| `ShowTick(tick)` | shows the world after `tick` ticks, from `Travel.first` to `Travel.last` |
| `ContinueFromHere()` | the match goes on from the tick shown, and the ticks after it are gone |
| `Recording()`, `SaveRecording(path)` | the match's recording as bytes, or written to a `.purrrec` file |
| `Replay(bytes)`, `ReplayFile(path)` | shows a recording from its first tick, paused; the match waits |
| `EndReplay()` | back to the match, paused where it was |

Each but `Recording()` and `EndReplay()` returns `false` when it can't be done. `Travel.Why` says why the match can't
pause, and `Travel.Refused` why the last recording wasn't taken.

`runner.Travel` (a `PurrTravel`) says where it is, as of the last call or frame:

| Field | What it is |
|---|---|
| `state` | `Off` (nothing is kept), `None` (no match it can pause), `Live`, `Paused` or `Replay` |
| `first`, `last`, `shown` | the first and last tick that show, and the one shown |
| `kept` | the first tick that shows at once |
| `hash` | the hash of the selected snapshot |
| `checkedTo` | replaying: how many ticks were made again and checked |
| `differs` | ...the first tick whose world wasn't the recording's, 0 for none. `expected` and `got` are its two hashes |
| `unreadable` | ...the first tick this build couldn't replay, 0 for none |
| `otherBuild` | the recording is from a build with other simulation code (1) or other data (2, whose ticks aren't checked) |

With players of other machines in the match, pausing stops only what this machine shows: the match goes on behind it,
and resuming shows its latest tick.

While it does, `background` is 1.

## Running them

In the editor: Window > General > Test Runner, PlayMode. From a command line, after the editor has built the game
(saving a script does; `-executeMethod PurrNet.Cheetah.Editor.PurrBuild.Batch` builds it in batch mode):

```
Unity -batchmode -nographics -projectPath . -runTests -testPlatform PlayMode -testResults results.xml
```

`-runTests` builds the game first where it is out of date, as Play does. What that build writes of the game's C#
(a simulated field or class added) is compiled only when Unity next opens, so after changing simulated scripts run
`Unity -batchmode -nographics -quit -projectPath . -executeMethod PurrNet.Cheetah.Editor.PurrBuild.Batch` first, then
the tests. `PurrBuild.Batch` ends with 1 where the game has errors, and prints them.

## Two machines, headless

The editor's test hosts, and a built player of the same project, started from the test with `-batchmode -nographics`,
joins it on this machine. Put this plain script in the game's first scene. Read the command line once per player
launch. A restart creates a fresh scene whose `Start` runs again. Calling `Session.Connect` there would leave the
current match and join again, which can load another copy of the scene and repeat the join.

```csharp
using System;
using PurrNet.Cheetah;
using UnityEngine;

// A player started with `-join <port>` joins the match this machine hosts on that port
public class CommandLineJoin : MonoBehaviour
{
    // Joining can reload this scene. Connect once per player process.
    static bool attempted;

    void Start()
    {
        if (attempted) return;
        attempted = true;
        var args = Environment.GetCommandLineArgs();
        var at = Array.IndexOf(args, "-join");
        if (at >= 0 && at + 1 < args.Length) Session.Connect("127.0.0.1", int.Parse(args[at + 1]));
    }
}
```

The test hosts, starts the player and waits until it has a second `Player`:

```csharp
using System.Collections;
using System.Diagnostics;
using NUnit.Framework;
using PurrNet.Cheetah;
using PurrNet.Cheetah.Unity;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public class TwoMachineTests
{
    const int Port = 47613;
    PurrRunner runner;
    Process player;

    [UnitySetUp]
    public IEnumerator Open()
    {
        yield return SceneManager.LoadSceneAsync("Arena");
        runner = Object.FindAnyObjectByType<PurrRunner>();
        if (runner == null) runner = new GameObject("Purr").AddComponent<PurrRunner>();
        Assert.IsTrue(runner.Running, $"the match runs: {runner.Message}");
    }

    [UnityTearDown]
    public IEnumerator Close()
    {
        if (player != null)
        {
            if (!player.HasExited) player.Kill();
            player.Dispose();
            player = null;
        }
        Object.Destroy(runner.gameObject);
        yield return null;
    }

    [UnityTest]
    public IEnumerator ABuiltPlayerJoins()
    {
        Session.Open(Port); // listens on the port: no transport to add
        var exe = System.IO.Path.GetFullPath("Builds/Arena/Arena.exe");
        Assert.IsTrue(System.IO.File.Exists(exe), $"build the player into {exe} first");
        player = Process.Start(new ProcessStartInfo(exe, $"-batchmode -nographics -join {Port} -logFile player.log")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        });

        var until = Time.realtimeSinceStartup + 60;
        while (Object.FindObjectsByType<Player>(FindObjectsSortMode.None).Length < 2)
        {
            Assert.IsFalse(player.HasExited, "the player ended: see player.log");
            Assert.Less(Time.realtimeSinceStartup, until, $"a second player joined: {runner.Message}");
            yield return null;
        }
    }
}
```

- **The player is built from the same scripts and scenes** as the editor plays, or its join is refused with a sentence
  that says so ([When a join is refused](refused-join.md)): build it again after a change (File > Build Profiles, or
  `BuildPipeline.BuildPlayer` in an editor script), with the scene that has `CommandLineJoin` in its list.
- **`Session.Open(port)` needs no transport**: with nothing else in the scene it listens on that port, and
  `Session.Connect("127.0.0.1", port)` joins it with no relay. A scene with PurrNet's UDP Transport listens on that
  transport's port instead ([Where a match is played](network.md)); an editor script that adds one names its type
  `PurrNet.Transports.UDPTransport`.
- **What the other machine did** is read on the host as any match is: its player's object and fields. Its own log
  (`-logFile`) has what it said. Use a fresh path for each run. On Windows, open it with
  `FileAccess.Read` and `FileShare.ReadWrite | FileShare.Delete` in case a writer still holds the file.
- For a stronger check, have each peer wait with a deadline until `runner.Status.verifiedTick` reaches
  an agreed tick. With time travel enabled on both, call `runner.Pause()`, yield a frame and call
  `runner.ShowTick(agreed)`. Require both calls to succeed and `runner.Travel.shown == agreed` before
  comparing `runner.Travel.hash` for full worlds. After `runner.Step()`, yield a frame before reading views.
- In teardown, clean up any persistent objects the test created outside the runner. A surviving object
  can still hold the previous match's values.
