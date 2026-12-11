# Installing and upgrading the package

The package `dev.purrnet.simulation` and the `purr` command go together: `purr` builds your game and writes the C# of
your game's types (its components, singletons, events and commands) for the package to use. A released package fetches
its matching `purr` automatically; if you point the editor at a custom `purr`, it must match the package's version.

## Installing

1. In Unity, open **Window > Package Manager**, press **+** > **Install package from git URL...**, and add:

   ```
   https://github.com/PurrNet/PurrFramework-Unity.git
   ```

   To pin a specific release, add its tag: `https://github.com/PurrNet/PurrFramework-Unity.git#vX.Y.Z` (a release's tag, such as `v0.8.0`).
2. Nothing else is needed: the editor fetches the matching `purr` binary automatically the first time it is needed
   (progress appears in Unity's Background Tasks), and pressing Play waits until it finishes. Each version is cached
   in its own folder under your local application data (`PurrNet/Simulation/purr/`), so multiple projects on different
   versions do not interfere.

For a local build of `purr` or a custom cache on a build server, set the path in **Project Settings > PurrNet
Simulation** or via `PURR_COMMAND` (and `PURR_TOOLCHAINS` for the cache folder). From then on, the editor builds the
game each time a script, a `.purr` file, a prefab or a scene is saved, and writes the C# of your game's types into
`Packages/dev.purrnet.simulation.generated`.

## The folder purr writes

`Packages/dev.purrnet.simulation.generated` is purr's: it changes with your game, and an edit there doesn't last. Each
C# file in it starts by saying so:

```csharp
// Packages/dev.purrnet.simulation.generated is purr's: purr unity writes it of the game's types, and an edit here
// doesn't last. Where it doesn't compile after dev.purrnet.simulation or purr changed, run
// `purr unity Assets -o Library/Purr --assets Assets --once` in the project's folder, with a purr built from the
// package's sources: it writes the folder again. Deleting the folder does too, where the project compiles without it.
```

Put your own scripts in `Assets`, never in that folder.

## Upgrading

Update the package version in Package Manager (or its tag in `Packages/manifest.json`). The editor fetches the new
version's `purr`, builds the game with it, and writes `Packages/dev.purrnet.simulation.generated` again as the new
package needs it. (If you set `PURR_COMMAND` or a custom path in Project Settings, update it to the matching version or
clear it so the package uses its own.)

If the editor was open while you upgraded, it does the same by itself: where the folder no longer compiles (it names a
type the new package doesn't have, for example `CS0234: The type or namespace name 'PurrMeshAttribute' does not exist`),
the editor has purr write the folder again, Unity compiles it, and your scripts load. You don't need to do anything.

## When the folder doesn't compile

Unity loads none of your project's scripts while one doesn't compile, and that includes the package's own editor code.
When the editor can't mend the folder by itself, the Console says why, as an error, once:

| It says | What to do |
|---|---|
| `... doesn't compile with dev.purrnet.simulation 0.1.0 (...), and purr (<its path>, built by <its version>) wrote it again as it was ... this purr and the package don't fit` | The purr the editor uses is not the one built with this package. Name the right one in Project Settings > PurrNet Simulation (or `PURR_COMMAND`): the folder is written again as soon as it is there |
| `... doesn't compile (...) ... turn on Build while editing ... or run purr unity ...` | Turn on Build while editing in Project Settings > PurrNet Simulation, or run the command it gives in your project's folder |
| `... doesn't compile (...) ... which purr writes again as soon as it is found. The purr command isn't found ...` | Name purr as the sentence says |
| `<a file> doesn't compile, and it is in Packages/dev.purrnet.simulation.generated ... but purr didn't write it` | A file of yours is in purr's folder: move it into `Assets`, or delete it |

If you open a project whose folder doesn't compile, nothing of the package can run before Unity has compiled it, so
nothing is said in the Console: Unity's own error names a file in the folder, and that file's first lines say what to
run. Run it in the project's folder, with the purr built from the package's sources:

```
purr unity Assets -o Library/Purr --assets Assets --once
```

Or delete `Packages/dev.purrnet.simulation.generated`, where none of your own scripts names your game's types: the
project then compiles without it, and the editor writes it again. Unity's Safe Mode, which the editor offers when a
project doesn't compile, runs no code of your project or its packages, so it can't write the folder either: leave it,
or run the command first.

On a build server, where Unity runs in batch mode, add `-ignoreCompilerErrors` to the game's build: Unity then loads the
package's editor code, which compiles, the build writes the folder again, and the next launch compiles it.

```
Unity -batchmode -nographics -quit -projectPath <project> -ignoreCompilerErrors -executeMethod PurrNet.Simulation.Editor.PurrBuild.Batch
```

Without it, Unity stops at the first compile with `Scripts have compiler errors.` and runs nothing of the package.
