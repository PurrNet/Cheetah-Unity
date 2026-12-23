using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;
using PurrNet.Cheetah.Unity;

namespace PurrNet.Cheetah.Editor
{
    // A player build of the project brings the game with it, with nothing done by hand (File > Build, a build
    // profile, BuildPipeline.BuildPlayer in a batch run). As the build starts, purr builds the game as a player has
    // it (purr unity --once --release, without DEBUG) into a folder of the project's Library that is kept from one
    // build to the next, so a build with nothing changed compiles nothing; then
    //
    // - a desktop player gets the embed, the game's library ("game"), its pack, the map and the schema in its
    //   StreamingAssets/Purr, where PurrLibrary looks (Unity copies them: nothing is written into Assets);
    // - a WebGL player gets Purr's program in its page (purr unity --web: purr-game.js, before Unity's own);
    // - an Android player gets the game's one library among the app's (Editor/Android: PurrAndroidBuild, an assembly
    //   of its own, compiled while Android is the build target);
    // - an iOS player gets the game as sources in its Xcode project (Editor/iOS: PurrIosBuild, likewise);
    // - and the first scene of every player gets a PurrBuilt: the Unity prefab of each prefab the game spawns, which
    //   Unity then builds in, and the map of which GameObject shows which entity.
    //
    // A project with the package and no game (no simulated class, no .purr file) builds as if the package weren't
    // there. notes/unity.md, A player.
#pragma warning disable CS0618 // Unity 6000.0 has no other
    public sealed class PurrPlayerBuild : BuildPlayerProcessor, IProcessSceneWithReport, IPostprocessBuildWithReport
#pragma warning restore CS0618
    {
        public override int callbackOrder => 0;

        // What the player is for, which is what purr is asked to build
        internal enum Kind { Desktop, Web, Android, Ios }

        // A release build of a project's game compiles the engine's C once, optimized: the long one. After this
        // long purr is ended and the player's build fails, saying the command to run by hand.
        const int LimitSeconds = 1800;

        // The build going on, from PrepareForBuild to the build's end
        sealed class Going
        {
            public Kind kind;
            public string folder;     // Where purr built the player's game
            public string firstScene; // The build's first scene, or null where the build didn't say its scenes
            public string[] scenes;
            public string placedFor;  // The build (its report's GUID) whose first scene has its PurrBuilt
#if PURR_PURRNET
            public bool hostedConsensus;
#endif
        }

        static Going going;

        /// <summary>How long purr took in the last player build, in seconds.</summary>
        public static double LastPurrSeconds { get; private set; }
        public static double LastSeconds { get; private set; }

        /// <summary>Whether the project has simulated code to build.</summary>
        public static bool HasGame
        {
            get
            {
                if (PurrCSharp.HasProjectCode || PurrBuild.HasSavedGame()) return true;
                // A game written as Purr alone: looked for only where no C# was lowered, once a player build
                return Directory.EnumerateFiles(Application.dataPath, "*.purr", SearchOption.AllDirectories).Any();
            }
        }

        /// <summary>The folder in Library for the game of a <paramref name="target"/> player.</summary>
        public static string FolderOf(BuildTarget target)
        {
            return Path.Combine(PurrSettings.ProjectFolder, "Library", "PurrPlayer", SystemOf(target));
        }

        // A build target's system, as PurrTargets names it, or Unity's own name for one purr builds nothing for
        static string SystemOf(BuildTarget target) =>
            target == BuildTarget.StandaloneWindows64 ? "windows" : target == BuildTarget.StandaloneLinux64 ? "linux"
            : target == BuildTarget.StandaloneOSX ? "macos" : target == BuildTarget.WebGL ? "web"
            : target == BuildTarget.Android ? "android" : target == BuildTarget.iOS ? "ios" : target.ToString();

        // What purr names the host in a desktop player for `target`, which may be another system's than the editor's
        // (PurrLibrary.LibraryName is this machine's), and the suffix of the game's library
        internal static string LibraryOf(BuildTarget target) =>
            target == BuildTarget.StandaloneOSX ? "libpurr_embed.dylib" : target == BuildTarget.StandaloneLinux64 ? "libpurr_embed.so" : "purr_embed.dll";

        // This machine's own desktop: purr builds a game's library for it, and for Linux from every system
        static BuildTarget Native =>
            Application.platform == RuntimePlatform.WindowsEditor ? BuildTarget.StandaloneWindows64
            : Application.platform == RuntimePlatform.OSXEditor ? BuildTarget.StandaloneOSX
            : BuildTarget.StandaloneLinux64;

        internal static Kind KindOf(BuildTarget target)
        {
            return target == BuildTarget.WebGL ? Kind.Web : target == BuildTarget.Android ? Kind.Android : target == BuildTarget.iOS ? Kind.Ios : Kind.Desktop;
        }

        // The CPUs purr builds Android games for, as Unity and Android name them. x86-64 by its number: Unity 6000.6
        // builds no player for it any more and marks its name obsolete, and the Unity versions before it still do.
        internal static readonly (AndroidArchitecture architecture, string abi)[] AndroidCpus =
        {
            (AndroidArchitecture.ARM64, "arm64-v8a"), ((AndroidArchitecture)(1 << 3), "x86_64"),
        };

        public override void PrepareForBuild(BuildPlayerContext context)
        {
            going = null;
            LastSeconds = LastPurrSeconds = 0;
            if (!HasGame) return;
            var watch = Stopwatch.StartNew();
            var options = context.BuildPlayerOptions;
            var kind = KindOf(options.target);
            Refuse(options.target, kind);
            PurrToolchain.Wait(); // The package's own purr, where it is still being fetched: the build waits for it
            var purr = PurrSettings.Find(out var where);
            if (purr == null) throw new BuildFailedException("Purr: " + where);
            var folder = FolderOf(options.target);
            Directory.CreateDirectory(folder);
            // The C# of the game's types that goes into the player, as the project has it now
            var bound = GameHash(Path.Combine(PurrSettings.ProjectFolder, "Packages", "dev.purrnet.cheetah.generated", "PurrGame.cs"), "Hash = \"");
            var purrWatch = Stopwatch.StartNew();
            // The meshes of the game's MeshColliders the editor's last build named, exported for the player's build to
            // read: a player's build of one that isn't fails, saying so (PurrMeshes)
            PurrMeshes.Export();
            // A player has the scenes as they are saved, which Unity builds it from: purr reads no copy of the editor's
            // (PurrUnsaved), and the editor's next build writes them again
            if (PurrUnsaved.Clear()) PurrBuild.Changed();
            Run(purr, where, folder, options.target, (options.options & BuildOptions.Development) != 0);
            LastPurrSeconds = purrWatch.Elapsed.TotalSeconds;
            // The game's C# in the project is compiled into the player, and reads the match's values by the layout it
            // was written for. One written for another build of the game (purr in the editor hasn't built the last
            // change yet, or the C# in source control is older than the game) would read nothing in the player.
            var game = GameHash(Path.Combine(folder, "game-hash"), "");
            if (game != null && bound != null && game != bound)
            {
                throw new BuildFailedException(
                    "Purr: the C# in Packages/dev.purrnet.cheetah.generated was made for another build of the game. " +
                    "Press Build now in Project Settings > PurrNet Cheetah, let Unity compile, then build the player again. " +
                    "On a build server, first run the editor once with -executeMethod PurrNet.Cheetah.Editor.PurrBuild.Batch.");
            }
            var scenes = (options.scenes ?? Array.Empty<string>()).Where(s => !string.IsNullOrEmpty(s)).ToArray();
            WarnOfScenesLeftOut(folder, scenes);
            PlaceAgain(folder);
            if (kind == Kind.Desktop) context.AddAdditionalPathToStreamingAssets(Stage(folder, options.target), "Purr");
            going = new Going { kind = kind, folder = folder, firstScene = scenes.Length > 0 ? scenes[0].Replace('\\', '/') : null,
                scenes = scenes.Length > 0 ? scenes : EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray() };
            LastSeconds = watch.Elapsed.TotalSeconds;
        }

        // What can't be built here, said before anything is (notes/supported-systems.md): a player without the game's
        // library for its system and CPU starts, and has no match
        static void Refuse(BuildTarget target, Kind kind)
        {
            var here = SystemOf(Native);
            if (kind == Kind.Desktop && !PurrTargets.Builds(SystemOf(target), here))
            {
                var elsewhere = target == BuildTarget.StandaloneOSX
                    ? "Build the macOS player on a Mac with Apple silicon and Xcode's command line tools."
                    : target == BuildTarget.StandaloneWindows64 ? "Build the Windows player on Windows."
                    : "Choose one of those in Build Profiles (or Build Settings).";
                var can = new[] { BuildTarget.StandaloneWindows64, BuildTarget.StandaloneLinux64, BuildTarget.StandaloneOSX, BuildTarget.WebGL, BuildTarget.Android, BuildTarget.iOS }
                    .Where(t => PurrTargets.Builds(SystemOf(t), here));
                throw new BuildFailedException($"Purr: this machine can't build {target} players, only {string.Join(", ", can)}. {elsewhere}");
            }
            if (kind == Kind.Desktop)
            {
                // The CPU the player is for, where this Unity asks for one: purr's desktop games are for one each
                var cpu = Architecture(target);
                var asks = cpu == null ? null : cpu.Equals("x64", StringComparison.OrdinalIgnoreCase) ? "x86_64" : cpu.ToLowerInvariant();
                if (asks != null && !PurrTargets.Cpus(SystemOf(target)).Contains(asks))
                {
                    throw new BuildFailedException(target == BuildTarget.StandaloneOSX
                        ? $"Purr: macOS players for Intel aren't supported, only Apple silicon. In Build Profiles > macOS (or Build Settings), set Architecture to Apple silicon. From a script, set UnityEditor.OSXStandalone.UserBuildSettings.architecture = OSArchitecture.ARM64."
                        : $"Purr: the {(target == BuildTarget.StandaloneLinux64 ? "Linux" : "Windows")} player is set to {cpu}, which isn't supported. In Build Profiles (or Build Settings), set Architecture to Intel 64-bit.");
                }
            }
            if (kind == Kind.Android)
            {
                // Each CPU the player is for needs the game's library for it, or the app starts with no game there
                var asked = PlayerSettings.Android.targetArchitectures;
                var ours = AndroidArchitecture.None;
                foreach (var (architecture, _) in AndroidCpus) ours |= architecture;
                if ((asked & ~ours) != 0)
                {
                    throw new BuildFailedException($"Purr: {asked & ~ours} isn't supported. In Player Settings > Other Settings > Target Architectures, select only ARM64 (and x86-64 if listed), with the IL2CPP scripting backend.");
                }
            }
        }

        // The CPU a desktop player is asked for, as Unity names it (x64, ARM64, x64ARM64 for a Mac's of both):
        // UserBuildSettings.architecture of the platform's module, which not every Unity has and an editor without
        // the module neither, so it is asked by name. Null where it doesn't say.
        static string Architecture(BuildTarget target)
        {
            var name = target == BuildTarget.StandaloneOSX ? "OSXStandalone" : target == BuildTarget.StandaloneLinux64 ? "LinuxStandalone" : "WindowsStandalone";
#if UNITY_6000_6_OR_NEWER
            foreach (var assembly in UnityEngine.Assemblies.CurrentAssemblies.GetLoadedAssemblies())
#else
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
#endif
            {
                try
                {
                    var property = assembly.GetType($"UnityEditor.{name}.UserBuildSettings")
                        ?.GetProperty("architecture", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public);
                    if (property != null) return property.GetValue(null)?.ToString();
                }
                catch (Exception)
                {
                    // An assembly that can't be read isn't Unity's module
                }
            }
            return null;
        }

        // purr's progress, which is the bar's; the rest of what it says (errors, warnings, notes) is kept
        static readonly Regex progressLine = new Regex(@"^purr: (compiled \[(\d+)/(\d+)\].*|compiling .*|linking.*|linked .*|optimizing .*|resolving .*|built .*|Purr code and assets .*|nothing changed.*|.* up to date.*)$");

        // Builds the player's game with purr, from the project's folder, into `folder`. Throws what purr said where
        // it doesn't build.
        static void Run(string purr, string where, string folder, BuildTarget target, bool development,
            string replay = null, bool wasm = false)
        {
            // Unity's Development Build has what is [Dev], and any other player nothing of it (notes/csharp/dev.md): the
            // C# Unity compiles for it goes by the same tick (DEVELOPMENT_BUILD, PurrPostProcessor)
            var dev = development ? " --dev" : "";
            var project = PurrSettings.ProjectFolder;
            var into = Relative(project, folder);
            var flag = wasm ? "--web" : PurrTargets.Flag(SystemOf(target));
            if (flag.Length > 0) flag = " " + flag;
            // A batch build holds the project to the files of the Inspector's listeners it has (--batch): one out of
            // date is an error, where the editor's build writes it again (notes/unity.md, The Inspector's listeners)
            var batch = Application.isBatchMode ? " --batch" : "";
            var mode = replay == null ? "--release" : "--distribution";
            var arguments = $"unity Assets -o \"{into}\" --assets Assets --once {mode}{dev}{flag}{batch}";
            var start = new ProcessStartInfo
            {
                FileName = purr,
                // From the project's folder, so what purr says names the project's files as Unity does (Assets/...)
                Arguments = arguments,
                WorkingDirectory = project,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            start.EnvironmentVariables["PURR_NO_UPDATE_CHECK"] = "1"; // The project's purr is the one it names
            start.EnvironmentVariables.Remove(PurrConsensusRegistration.PublisherVariable);
            start.EnvironmentVariables.Remove("PURR_CONSENSUS_PLAYER");
            start.EnvironmentVariables.Remove("PURR_CONSENSUS_WASM");
            if (wasm) start.EnvironmentVariables["PURR_CONSENSUS_WASM"] = "1";
            if (replay != null) start.EnvironmentVariables["PURR_CONSENSUS_PLAYER"] = replay;
            var said = new StringBuilder();
            var step = "Building the game";
            var done = 0f;
            void Heard(string line)
            {
                if (line == null) return;
                lock (said)
                {
                    var progress = progressLine.Match(line);
                    if (!progress.Success)
                    {
                        said.AppendLine(line);
                        return;
                    }
                    step = line.Substring(6);
                    if (progress.Groups[2].Success && float.TryParse(progress.Groups[3].Value, out var of) && of > 0)
                    {
                        done = float.Parse(progress.Groups[2].Value) / of;
                    }
                }
            }
            Process process;
            try
            {
                process = new Process { StartInfo = start };
                process.OutputDataReceived += (_, e) => Heard(e.Data);
                process.ErrorDataReceived += (_, e) => Heard(e.Data);
                process.Start();
            }
            catch (Exception e)
            {
                throw new BuildFailedException($"Purr: can't start {purr} ({where}) to build the game for the player: {e.Message}");
            }
            using (process)
            {
                process.StandardInput.Close();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                var watch = Stopwatch.StartNew();
                var ended = true;
                try
                {
                    // The editor waits for it: it shows what purr is at meanwhile, where there's someone to see it
                    while (!process.WaitForExit(100))
                    {
                        if (watch.Elapsed.TotalSeconds > LimitSeconds)
                        {
                            ended = false;
                            try
                            {
                                process.Kill();
                            }
                            catch (Exception)
                            {
                                // It ended meanwhile
                            }
                            break;
                        }
                        if (Application.isBatchMode) continue;
                        string at;
                        float fraction;
                        lock (said)
                        {
                            at = step;
                            fraction = done;
                        }
                        EditorUtility.DisplayProgressBar("PurrNet Cheetah: building the game for the player", at, fraction);
                    }
                    if (ended) process.WaitForExit(); // ...and for the last of what it said
                }
                finally
                {
                    if (!Application.isBatchMode) EditorUtility.ClearProgressBar();
                }
                string all;
                lock (said) all = said.ToString().Trim();
                if (!ended)
                {
                    throw new BuildFailedException($"Purr: building the game for the player was stopped after {LimitSeconds} seconds. Run `purr {arguments}` in the project folder to see where it hangs." + (all.Length > 0 ? "\n" + all : ""));
                }
                if (process.ExitCode != 0)
                {
                    throw new BuildFailedException("Purr: the game didn't build, so the player wasn't built:\n" + (all.Length > 0 ? all : $"(no output, exit code {process.ExitCode})"));
                }
                if (all.Contains(": warning")) Debug.LogWarning("purr: " + all);
            }
        }

        static string Relative(string from, string path)
        {
            var root = Path.GetFullPath(from).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            var full = Path.GetFullPath(path);
            return full.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? full.Substring(root.Length).Replace('\\', '/') : full;
        }

        // A player loads only the scenes it was built with, and the match may load any of the project's that hold
        // entities
        //
        // And the match starts with one scene by itself: the first the project's own Scene List has on, which purr
        // reads from ProjectSettings/EditorBuildSettings.asset as it builds the game (UnityEngine.Begin in
        // Library/Purr/Unity.purr). One built with another list than the project's opens its own first scene and
        // loads the match's beside it. Each is said at the scene it is about, before the player is made. A list whose
        // first scene is a menu is fine: the match starts with the level it loads (PurrRunner.LaterScene).
        static void WarnOfScenesLeftOut(string folder, string[] scenes)
        {
            var listed = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            var built = scenes.Length > 0 ? scenes.Select(s => s.Replace('\\', '/')).ToArray() : listed;
            var inBuild = new HashSet<string>(built);
            var game = SimulatedScenes(folder);
            // (A script that builds a list of its own is said below)
            if (built.SequenceEqual(listed) && ProfileScenes(game) is string wrong) throw new BuildFailedException(wrong);
            foreach (var path in game)
            {
                if (inBuild.Contains(path)) continue;
                Debug.LogWarning($"Purr: {path} has simulated objects but isn't in this build, so the player can't load it. Add it to File > Build Profiles > Scene List.", AssetDatabase.LoadMainAssetAtPath(path));
            }
            if (game.Length == 0) return;
            var start = EditorBuildSettings.globalScenes.FirstOrDefault(s => s.enabled)?.path; // The list purr reads
            var first = built.Length > 0 ? built[0] : null;
            if (start != null && first != start && Array.IndexOf(game, start) >= 0)
            {
                Debug.LogWarning($"Purr: this build opens {first}, but its match starts with {start}, the first scene in File > Build Profiles > Scene List. Build with that list, or put {first} first in it.",
                    AssetDatabase.LoadMainAssetAtPath(start));
            }
        }

        // The scenes with simulated objects, by the build in `folder`. (A scene's first node is the bake's own: one with
        // no other, a menu, has nothing simulated)
        static string[] SimulatedScenes(string folder) =>
            PurrUnityMap.Load(folder).assets.Where(asset => asset.scene && asset.nodes.Length > 1).Select(asset => asset.path).ToArray();

        // An active Build Profile may have a Scene List of its own, and purr builds the match from the project's
        // (ProjectSettings/EditorBuildSettings.asset): the scene it starts with, each one's buildIndex, and what
        // SceneManager.LoadScene finds. A profile's list the project's begins with is the same match with fewer levels
        // (a demo). Any other is an error, with what to set. Null for none, and where neither has a scene of `game`'s.
        internal static string ProfileScenes(string[] game)
        {
            var profile = UnityEditor.Build.Profile.BuildProfile.GetActiveBuildProfile();
            if (profile == null || !profile.overrideGlobalScenes) return null;
            var own = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            var project = EditorBuildSettings.globalScenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            if (own.SequenceEqual(project.Take(own.Length)) || !own.Concat(project).Any(game.Contains)) return null;
            string List(string[] scenes) => scenes.Length > 0 ? string.Join(", ", scenes) : "no scene";
            return $"Purr: the active Build Profile ({profile.name}) has a Scene List of its own, and the match is built from the project's. " +
                "In File > Build Profiles, set the same scenes in the same order in Scene List (above the profiles), or turn off the profile's own list." +
                $"\nThe profile has {List(own)}.\nThe project has {List(project)}.";
        }

        // ...said as Play begins: the match has the scenes open, and the next level or a player build would be wrong
        internal static void SayProfileScenes()
        {
            var profile = UnityEditor.Build.Profile.BuildProfile.GetActiveBuildProfile();
            if (profile == null || !profile.overrideGlobalScenes || !File.Exists(Path.Combine(PurrLibrary.BuildFolder, "unity.json"))) return;
            if (ProfileScenes(SimulatedScenes(PurrLibrary.BuildFolder)) is string wrong) Debug.LogError(wrong, profile);
        }

        // What a desktop player loads the game from, gathered in a folder of the build's that Unity copies into the
        // player's StreamingAssets as "Purr": the embed, the newest library as "game", its pack, the map, the schema (which one for another system has not),
        // which purr made them, and the libraries the game's own C links. A file is written only where it differs
        // from what the last build left there, and one the build no longer has goes.
        internal static string Stage(string folder, BuildTarget target)
        {
            var staged = Path.Combine(folder, "staged");
            Directory.CreateDirectory(staged);
            var library = LibraryOf(target);
            var suffix = Path.GetExtension(library);
            var wanted = new Dictionary<string, string>(); // The player's name for each file, and where it comes from
            var embed = Path.Combine(folder, library);
            if (!File.Exists(embed)) throw new BuildFailedException($"Purr: {library} is missing from {folder}. The purr set in Project Settings > PurrNet Cheetah can't build Unity players. Update it.");
            wanted[library] = embed;
            var game = Newest(folder, "game-", suffix);
            if (game < 0) throw new BuildFailedException($"Purr: the game library is missing from {folder}. Build the player again.");
            wanted["game" + suffix] = Path.Combine(folder, $"game-{game}{suffix}");
            var pack = Newest(folder, "pack-", "");
            if (pack >= 0) wanted["pack"] = Path.Combine(folder, $"pack-{pack}");
            foreach (var name in new[] { "unity.json", "schema.json", PurrLibrary.MadeByFile })
            {
                var from = Path.Combine(folder, name);
                if (File.Exists(from)) wanted[name] = from;
            }
            // Libraries the game's own C links, which purr put beside its builds
            foreach (var file in Directory.GetFiles(folder, "*" + suffix))
            {
                var name = Path.GetFileName(file);
                if (name.StartsWith("game-", StringComparison.Ordinal) || name == library) continue;
                wanted[name] = file;
            }
            foreach (var had in Directory.GetFiles(staged))
            {
                if (!wanted.ContainsKey(Path.GetFileName(had))) File.Delete(had);
            }
            foreach (var pair in wanted)
            {
                var to = Path.Combine(staged, pair.Key);
                var from = new FileInfo(pair.Value);
                var there = new FileInfo(to);
                if (there.Exists && there.Length == from.Length && there.LastWriteTimeUtc == from.LastWriteTimeUtc) continue;
                File.Copy(pair.Value, to, true);
                File.SetLastWriteTimeUtc(to, from.LastWriteTimeUtc);
            }
            return staged;
        }

        // What PurrBuilt has in the player besides the scenes' own: the map, and the project's settings for its rooms
        static string BuiltOf(string folder)
        {
            var map = Path.Combine(folder, "unity.json");
            var settings = PurrProjectSettings.instance;
            return Hash128.Compute(string.Join("\n", (int)settings.Hosting, PurrProjectKey.ResolveForBuild(settings.projectKey) ?? "", settings.region ?? "", PurrRunner.TestRoom,
                File.Exists(map) ? File.ReadAllText(map) : "")).ToString();
        }

        // Unity keeps the last build's scenes when none of their files changed, and calls no OnProcessScene. A project
        // linked since, another Hosting Mode or another map would then not be in the player, so where one changed Unity
        // forgets what the kept scenes were built of, and builds them again.
        static void PlaceAgain(string folder)
        {
            var stamp = Path.Combine(folder, "built");
            if (File.Exists(stamp) && File.ReadAllText(stamp) == BuiltOf(folder)) return;
            var cache = Path.Combine(PurrSettings.ProjectFolder, "Library", "PlayerDataCache");
            if (!Directory.Exists(cache)) return;
            foreach (var file in Directory.GetFiles(cache, "DataBuildDirtyInfo.json", SearchOption.AllDirectories)) File.Delete(file);
        }

        // Each scene of a player build as Unity builds it: the build's first gets what a player can't ask the
        // project for (PurrBuilt). Play in the editor comes here too, with no report, and reads the project itself.
        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (report == null || !BuildPipeline.isBuildingPlayer) return;
            var build = going;
            if (build == null)
            {
                // The scripts were loaded again since the build began (Unity switched the platform for it): what the
                // build is of is on disk
                if (!HasGame) return;
                var target = report.summary.platform;
                build = going = new Going { kind = KindOf(target), folder = FolderOf(target) };
            }
            var id = report.summary.guid.ToString();
#if PURR_PURRNET
            bool hosted = scene.GetRootGameObjects().Any(PurrConsensusRegistration.Hosted);
            PurrConsensusBuild.RecordScene(build.folder, scene.path, hosted);
            build.hostedConsensus |= hosted;
#endif
            PurrConsensusBuild.RecordRunners(build.folder, scene);
            if (build.placedFor == id) return;
            if (build.firstScene != null && scene.path.Replace('\\', '/') != build.firstScene) return;
            build.placedFor = id;
            var watch = Stopwatch.StartNew();
            var path = Path.Combine(build.folder, "unity.json");
            var text = File.Exists(path) ? File.ReadAllText(path) : "";
            var held = new GameObject("PurrNet Cheetah (build)");
            SceneManager.MoveGameObjectToScene(held, scene);
            var built = held.AddComponent<PurrBuilt>();
            built.map = text;
            if ((report.summary.options & BuildOptions.Development) != 0)
            {
                built.consolePanel = PurrBuilt.ConsolePanel;
                built.consoleStyle = PurrBuilt.ConsoleStyle;
            }
            built.projectKey = PurrProjectKey.ResolveForBuild(PurrProjectSettings.instance.projectKey) ?? "";
            built.hostingMode = PurrProjectSettings.instance.Hosting;
            built.region = PurrProjectSettings.instance.region ?? "";
            built.testRoom = PurrRunner.TestRoom;
            var map = PurrUnityMap.Parse(text.Length > 0 ? text : "{}");
            foreach (var asset in map.assets)
            {
                if (asset.scene) continue;
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(asset.guid));
                if (prefab != null) built.prefabs.Add(new PurrPrefabLink { guid = asset.guid, prefab = prefab });
            }
            // Each ScriptableObject asset the game's data rows were baked from, which the player then has: plain C# is
            // handed it for its row (PurrIdentities)
            foreach (var data in map.data)
            {
                if (data?.rows == null) continue;
                foreach (var row in data.rows)
                {
                    var asset = row == null ? null : PurrBuilt.AssetOf(row.guid, row.file);
                    if (asset != null) built.assets.Add(new PurrAssetLink { guid = row.guid, file = row.file, asset = asset });
                }
            }
            File.WriteAllText(Path.Combine(build.folder, "built"), BuiltOf(build.folder));
            LastSeconds += watch.Elapsed.TotalSeconds;
        }

        public void OnPostprocessBuild(BuildReport report)
        {
            var build = going;
            going = null;
            if (build == null) return;
            var watch = Stopwatch.StartNew();
            if (build.kind == Kind.Web) PlaceWeb(build.folder, report.summary.outputPath);
#if PURR_PURRNET
            // Unity still reports Unknown during successful postprocessing.
            if (build.hostedConsensus || PurrConsensusBuild.ReusedScene(build.folder, build.scenes))
                RegisterConsensus(build.folder, report.summary.platform, (report.summary.options & BuildOptions.Development) != 0);
#endif
            RegisterRunners(build.folder, build.scenes, report.summary.platform, (report.summary.options & BuildOptions.Development) != 0);
            LastSeconds += watch.Elapsed.TotalSeconds;
            // In the editor's log, not the Console, which is for what needs fixing
            Console.WriteLine($"[PurrNet Cheetah] the player's game: {LastSeconds:0.00} s of this build ({LastPurrSeconds:0.00} s of them purr's own)");
        }

        // The build's own Consensus rooms, with no PurrNet network (PurrRunner.hostingMode): a linked project's rooms take
        // it once it's registered. A warning, not a failed build: the game may open no room at all.
        static void RegisterRunners(string folder, string[] scenes, BuildTarget target, bool development)
        {
            var projects = PurrConsensusBuild.RunnerProjects(folder, scenes, out var unlinked);
            foreach (var project in projects)
            {
                string why = null;
                try
                {
                    RegisterConsensus(project, folder, target, development);
                }
                catch (BuildFailedException failed)
                {
                    why = failed.Message;
                }
                if (why == null) continue;
                Debug.LogWarning("Purr: this build isn't registered for Consensus, so Session.Open() will be refused in it. " +
                                 (why.StartsWith("Purr: ", StringComparison.Ordinal) ? why.Substring(6) : why) +
                                 " If the game doesn't use Consensus, set Hosting Mode to Player Hosted in Project Settings > PurrNet Cheetah.");
            }
            if (unlinked) NoProject(target);
        }

        // A build whose hosting mode is Consensus, with no PurrNet project linked: it plays, and joins by address, but
        // its Session.Open() is refused. Said in the Console each build, and once an editor session in a window that
        // leads to the setting, since the Console's line is easy to miss in a build's own. A web build has rooms in a
        // temporary link, which is the way to try it with others: no window stops that.
        const string NoProjectSaid = "PurrNet.Cheetah.NoProjectSaid";

        static void NoProject(BuildTarget target)
        {
            if (target == BuildTarget.WebGL)
            {
                Debug.LogWarning("Purr: this web build has no PurrNet project, so it can open and join rooms only while it is published to a temporary link: node publish-game.mjs \"<build folder>\" " +
                                 "(https://purrnet.dev/publish-game.mjs), no account needed. For any other site, link a free project in Project Settings > PurrNet Cheetah and build again.");
                return;
            }
            const string what = "This build's hosting mode is Consensus, but no PurrNet project is linked, so it can't open or join rooms online: Session.Open() and Session.Join() will be refused in it. " +
                                "Rooms without a project work only in the editor and in a web build published to a temporary link. Playing alone and joining by address still work.";
            Debug.LogWarning("Purr: " + what + " Link a project in Project Settings > PurrNet Cheetah and build again, or set Hosting Mode to Player Hosted there.");
            if (Application.isBatchMode || SessionState.GetBool(NoProjectSaid, false)) return;
            SessionState.SetBool(NoProjectSaid, true);
            // After the build, not inside it
            EditorApplication.delayCall += () =>
            {
                if (EditorUtility.DisplayDialog("Link a PurrNet project to play online", what + " Linking a project is free and takes a moment. Then build again.", "Open Project Settings", "Not Now"))
                    SettingsService.OpenProjectSettings("Project/PurrNet Cheetah");
            };
        }

#if PURR_PURRNET
        static void RegisterConsensus(string folder, BuildTarget target, bool development)
        {
            var project = PurrConsensusRegistration.BuildProject;
            if (string.IsNullOrEmpty(project) && (!Application.isBatchMode ||
                Environment.GetEnvironmentVariable(PurrConsensusRegistration.PublisherVariable) == null))
            {
                // A game may still supply a key at runtime for an existing registration.
                Debug.LogWarning("Link the Player Builds project in Tools > PurrNet > PurrServices to register hosted consensus automatically. " +
                    "A runtime PurrTransport.projectKey requires this build to be registered for that project.");
                return;
            }
            RegisterConsensus(project, folder, target, development);
        }
#endif

        static void RegisterConsensus(string project, string folder, BuildTarget target, bool development)
        {
            var (build, capacity) = PurrConsensusBuild.Read(folder);
            var editor = PurrConsensusRegistration.CapturePlayer(project, out var setup);
            if (editor == null) throw new BuildFailedException("Purr: " + setup);
            // A second player build in this Editor session can reuse a
            // successful registration. The balancer still checks every grant.
            var platform = SystemOf(target);
            var registered = $"PurrNet.Cheetah.Registered/{editor.Scope}/{build}/{capacity}/{platform}";
            if (SessionState.GetBool(registered, false)) return;
            const string label = "Registering the hosted consensus build";
            try
            {
                if (!Application.isBatchMode) EditorUtility.DisplayProgressBar("PurrNet Cheetah", label, 0.9f);
                var error = PurrConsensusRegistration.RegisterPlayer(editor, build, capacity, platform).GetAwaiter().GetResult();
                if (error != null) throw new BuildFailedException("Purr: " + error);
                var wasm = editor.WasmOffer;
                // A publisher or project can be enabled in the same Editor
                // session. Only cache a Windows upload after it succeeds.
                if (target == BuildTarget.StandaloneWindows64 && editor.CanUpload && !editor.HasOffer) return;
                // WebGL and mobile register only metadata, even on a service
                // returning an unsolicited private replay upload offer.
                if (target == BuildTarget.StandaloneWindows64 && editor.HasOffer &&
                    !TrySendPlayer(editor, folder, target, build, capacity, development))
                {
                    Debug.LogWarning("Purr: the player is registered. Independent replay is waiting for a private build. " +
                        "Check the project's replay status and connection, then rebuild. Replay supports " +
                        (wasm ? "Windows simulations with WebAssembly-compatible dependencies." :
                        "Windows simulations without external assets or native extensions."));
                    return; // A later player build can request a new offer.
                }
                SessionState.SetBool(registered, true);
            }
            finally
            {
                if (!Application.isBatchMode) EditorUtility.ClearProgressBar();
            }
        }

        static bool TrySendPlayer(PurrConsensusRegistration editor, string folder, BuildTarget target, string build,
            int capacity, bool development)
        {
            // Never enumerate the player's staged files. This is a separate
            // compile in an empty folder, outside the player's output.
            var scratch = Path.Combine(PurrSettings.ProjectFolder, "Library", "PurrReplay-" + Guid.NewGuid().ToString("N"));
            try
            {
                var purr = PurrSettings.Find(out var where);
                if (purr == null) return false;
                Directory.CreateDirectory(scratch);
                Run(purr, where, scratch, target, development, build, editor.WasmOffer);
                if (PurrConsensusBuild.Read(scratch) != (build, capacity) ||
                    File.ReadAllText(Path.Combine(scratch, PurrLibrary.MadeByFile)) !=
                    File.ReadAllText(Path.Combine(folder, PurrLibrary.MadeByFile))) return false;
                var file = editor.WasmOffer ? PackageReplay(scratch, editor.UploadLimit) : Path.Combine(scratch, "replay.dll");
                return editor.SendPlayer(file).GetAwaiter().GetResult();
            }
            catch (Exception) { return false; }
            finally
            {
                try { if (Directory.Exists(scratch)) Directory.Delete(scratch, true); }
                catch (Exception) { Debug.LogWarning("Purr: remove the temporary replay build in " + scratch + "."); }
            }
        }

        // Only the two private compiler outputs. Never enumerate Assets, the
        // player, the generated C or the contents of the scratch directory.
        static string PackageReplay(string scratch, long uploadLimit)
        {
            var path = Path.Combine(scratch, "replay.prw");
            var assets = Path.Combine(scratch, "replay.pack");
            using var code = File.OpenRead(Path.Combine(scratch, "replay.wasm"));
            using var pack = File.Exists(assets) ? File.OpenRead(assets) : null;
            var length = pack?.Length ?? 0;
            // PRW1 has two uint32 lengths. The hosting site supplies the total budget with the offer.
            if (code.Length < 8 || code.Length > uint.MaxValue || length > uint.MaxValue ||
                12 + code.Length + length > uploadLimit)
                throw new InvalidDataException();
            using var output = File.Open(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            using var writer = new BinaryWriter(output);
            writer.Write(0x31575250u); // PRW1, little endian
            writer.Write((uint)code.Length);
            writer.Write((uint)length);
            code.CopyTo(output);
            pack?.CopyTo(output);
            return path;
        }

        // A WebGL player's page gets Purr's program (purr-game.js: purr.js, the game's WebAssembly and its pack),
        // loaded before Unity's. Its threads need the page cross-origin isolated, as any Purr page's do: served with
        // Cross-Origin-Opener-Policy: same-origin and Cross-Origin-Embedder-Policy: require-corp.
        internal const string WebScript = "purr-game.js";

        static void PlaceWeb(string folder, string output)
        {
            var script = Path.Combine(folder, WebScript);
            if (!File.Exists(script)) throw new BuildFailedException($"Purr: {WebScript} is missing from {folder}. Build the player again.");
            File.Copy(script, Path.Combine(output, WebScript), true);
            var page = Path.Combine(output, "index.html");
            if (!File.Exists(page)) throw new BuildFailedException($"Purr: the WebGL build in {output} has no index.html. Use a WebGL template with one, or load {WebScript} before Unity's loader.");
            var html = File.ReadAllText(page);
            var tag = $"<script src=\"{WebScript}\"></script>";
            if (html.Contains(tag)) return;
            var head = html.IndexOf("</head>", StringComparison.OrdinalIgnoreCase);
            if (head < 0) throw new BuildFailedException($"Purr: the WebGL build's index.html has no </head>. Add {tag} to the template's head.");
            File.WriteAllText(page, html.Insert(head, tag + "\n"));
        }

        // The 16 hex digits after `before` in the file at `path` (a game's hash), in capitals, or null without them.
        internal static string GameHash(string path, string before)
        {
            if (!File.Exists(path)) return null;
            var text = File.ReadAllText(path);
            // The last of them: where the game's C# is written for two games, the editor's and a player's, the
            // player's comes second
            var at = before.Length > 0 ? text.LastIndexOf(before, StringComparison.Ordinal) : 0;
            if (at < 0 || at + before.Length + 16 > text.Length) return null;
            var hash = text.Substring(at + before.Length, 16).ToUpperInvariant();
            foreach (var c in hash)
            {
                if (!Uri.IsHexDigit(c)) return null;
            }
            return hash;
        }

        // The highest n of `<prefix><n><suffix>` in `folder`, or -1.
        internal static int Newest(string folder, string prefix, string suffix)
        {
            var most = -1;
            foreach (var file in Directory.GetFiles(folder, prefix + "*" + suffix))
            {
                var name = Path.GetFileName(file);
                var number = name.Substring(prefix.Length, name.Length - prefix.Length - suffix.Length);
                if (int.TryParse(number, out var n) && n > most) most = n;
            }
            return most;
        }
    }
}
