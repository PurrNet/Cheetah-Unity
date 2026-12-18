# PurrNet Cheetah

Your game's C# runs as a deterministic match inside Unity. Every machine runs the same match, with prediction
and rollback, and the world checked every tick. You write Unity's C# as you know it. A script is
part of the match when its class derives from `SimulatedIdentity` instead of `MonoBehaviour`.

**Documentation**: [your first game](Documentation~/getting-started.md) gets a match running in about ten minutes.
[Documentation~/index.md](Documentation~/index.md) lists a page per feature, among them [a whole small
game](Documentation~/shooter.md) (players, shots, hits, a score, a HUD and effects) and [testing
it](Documentation~/testing.md). They are in the package's `Documentation~` folder, beside this file.

**[Consensus Sprint](Documentation~/consensus.md)** lets two players race through the relay without a player server.
Try it in a fresh project because the sample sets the game's tick rate to 60 Hz and player limit to two.

**A sample game**: in Window > Package Manager, select **PurrNet Cheetah**, open **Samples** and import **Arena**, a
small shooter for up to four players. Open its `Arena.unity` and press Play. Its HUD uses Unity UI: in a minimal Unity 6
project, install **Unity UI** (`com.unity.ugui` 2.0.0) by package name first.

## Install

You need Unity 6000.0 or newer, and [git](https://git-scm.com/downloads), which Unity installs packages with.

In Window > Package Manager, press **+** > **Install package from git URL...** and paste:

```
https://github.com/PurrNet/Cheetah-Unity.git
```

If the project has no [PurrNet](https://github.com/PurrNet/PurrNet), Cheetah adds **1.27.0-beta.13** for Consensus.
Existing projects keep their installed version. Player Hosted works with 1.26 or newer.
PurrNet has to be the package: a copy from the Asset Store (its files in `Assets/`) keeps Cheetah from compiling.
Delete that folder first, and Cheetah adds the package.
For Consensus in an existing project, follow the [upgrade instructions](Documentation~/consensus.md).

**A project that already has scripts using Cheetah** (written before you added the package, or cloned) doesn't compile
until PurrNet is there, so the first compile shows `CS0246: The type or namespace name 'PurrNet' could not be found`
for them, with one line that explains it: `error PCS1200: PurrNet Cheetah needs PurrNet, and this project had none: it
added PurrNet (...) to Packages/manifest.json`. The editor downloads PurrNet at once and compiles again, and the errors
go. A batch run (`-batchmode`) downloads it when the project next opens: run it again. If they stay, open Window >
Package Manager to see why PurrNet didn't come (git must be installed and GitHub reachable). The same holds for scripts
in assemblies of your own `.asmdef` files. If PurrNet still doesn't come, add it by hand with **+** > **Install package
from git URL...**:
`https://github.com/PurrNet/PurrNet.git?path=/Assets/PurrNet#v1.27.0-beta.13`.

To pin a release, add its tag: `https://github.com/PurrNet/Cheetah-Unity.git#vX.Y.Z` (a release's tag, such as `v0.8.0`).

The `purr` command, which builds your game, comes with the package. The editor downloads the right version the first
time it needs it, and Play waits until it is there.

The package also writes `Assets/csc.rsp` with `-langversion:preview`, for the generic attributes (`[On<T>]`)
your scripts use, which Unity's C# compiler takes only so, and a folder with an `.asmdef` of your own gets one beside
it too. It is written in the first compile of scripts that use them: where it wasn't there yet, that compile may log
`CS8652: The feature 'generic attributes' is currently in Preview`, and Unity compiles again at once with the file.
Where the package wrote it before your scripts came, you see none. There is nothing to write by hand.

## Next

[Your first game](Documentation~/getting-started.md): two scripts, a scene, Play, and a second player. Then
[Documentation~/index.md](Documentation~/index.md) for a page per feature.
