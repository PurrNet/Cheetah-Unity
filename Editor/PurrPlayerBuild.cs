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
using PurrNet.Simulation.Unity;

namespace PurrNet.Simulation.Editor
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
    public sealed class PurrPlayerBuild : BuildPlayerProcessor, IProcessSceneWithReport, IPostprocessBuildWithReport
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
            public string placedFor;  // The build (its report's GUID) whose first scene has its PurrBuilt
        }

        static Going going;

        /// <summary>What the last player build's game cost, in seconds: purr's run, and the rest of what this adds.</summary>
        public static double LastPurrSeconds { get; private set; }
        public static double LastSeconds { get; private set; }

        /// <summary>Whether the project has a game for a player to bring: a simulated class, or a .purr file.</summary>
        public static bool HasGame
        {
            get
            {
                var lowered = Path.Combine(PurrSettings.ProjectFolder, PurrCSharp.Folder);
                if (Directory.Exists(lowered) && Directory.EnumerateFiles(lowered, "*.purr").Any()) return true;
                // A game written as Purr alone: looked for only where no C# was lowered, once a player build
                return Directory.EnumerateFiles(Application.dataPath, "*.purr", SearchOption.AllDirectories).Any();
            }
        }

        /// <summary>Where purr builds the game of a player for `target`, in the project's Library.</summary>
        public static string FolderOf(BuildTarget target) => FolderOf(KindOf(target));

        internal static string FolderOf(Kind kind)
        {
            var name = kind == Kind.Web ? "web" : kind == Kind.Android ? "android" : kind == Kind.Ios ? "ios"
                : Application.platform == RuntimePlatform.WindowsEditor ? "windows"
                : Application.platform == RuntimePlatform.OSXEditor ? "macos" : "linux";
            return Path.Combine(PurrSettings.ProjectFolder, "Library", "PurrPlayer", name);
        }

        // This machine's own desktop: the one purr builds a game's library for here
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
            var folder = FolderOf(kind);
            Directory.CreateDirectory(folder);
            // The C# of the game's types that goes into the player, as the project has it now
            var bound = GameHash(Path.Combine(PurrSettings.ProjectFolder, "Packages", "dev.purrnet.simulation.generated", "PurrGame.cs"), "Hash = \"");
            var purrWatch = Stopwatch.StartNew();
            // The meshes of the game's MeshColliders the editor's last build named, exported for the player's build to
            // read: a player's build of one that isn't fails, saying so (PurrMeshes)
            PurrMeshes.Export();
            // A player has the scenes as they are saved, which Unity builds it from: purr reads no copy of the editor's
            // (PurrUnsaved), and the editor's next build writes them again
            if (PurrUnsaved.Clear()) PurrBuild.Changed();
            Run(purr, where, folder, kind);
            LastPurrSeconds = purrWatch.Elapsed.TotalSeconds;
            // The game's C# in the project is compiled into the player, and reads the match's values by the layout it
            // was written for. One written for another build of the game (purr in the editor hasn't built the last
            // change yet, or the C# in source control is older than the game) would read nothing in the player.
            var game = GameHash(Path.Combine(folder, "game-hash"), "");
            if (game != null && bound != null && game != bound)
            {
                throw new BuildFailedException(
                    "Purr: the game's C# in Packages/dev.purrnet.simulation.generated was written for another build of the game than this player's, " +
                    "so the player's scripts couldn't read the match. purr writes it as it builds the game in the editor: wait for " +
                    "the PurrNet Simulation task in the status bar (or press Build now in Project Settings > PurrNet Simulation), let Unity " +
                    "compile, and build the player again. On a build server, run the editor once with -executeMethod " +
                    "PurrNet.Simulation.Editor.PurrBuild.Batch before the run that builds the player, or commit the package as the editor last wrote it.");
            }
            var scenes = (options.scenes ?? Array.Empty<string>()).Where(s => !string.IsNullOrEmpty(s)).ToArray();
            WarnOfScenesLeftOut(folder, scenes);
            if (kind == Kind.Desktop) context.AddAdditionalPathToStreamingAssets(Stage(folder), "Purr");
            going = new Going { kind = kind, folder = folder, firstScene = scenes.Length > 0 ? scenes[0].Replace('\\', '/') : null };
            LastSeconds = watch.Elapsed.TotalSeconds;
        }

        // What can't be built here, said before anything is: purr builds a game's library on this machine, for it
        static void Refuse(BuildTarget target, Kind kind)
        {
            if (kind == Kind.Desktop && target != Native)
            {
                throw new BuildFailedException($"Purr: on this machine a player is built for {Native}, WebGL, Android and iOS: the game's library is built by this machine's purr, which builds none for {target}. Build the {target} player on a machine of that system.");
            }
            if (kind == Kind.Desktop && target == BuildTarget.StandaloneWindows64 && WindowsArm())
            {
                throw new BuildFailedException("Purr: the Windows player is for ARM64, and purr builds the game's library for x64: in Build Settings (or the build profile), set Architecture to Intel 64-bit.");
            }
            if (kind == Kind.Android)
            {
                // Each CPU the player is for needs the game's library for it, or the app starts with no game there
                var asked = PlayerSettings.Android.targetArchitectures;
                var ours = AndroidArchitecture.None;
                foreach (var (architecture, _) in AndroidCpus) ours |= architecture;
                if ((asked & ~ours) != 0)
                {
                    throw new BuildFailedException($"Purr: the player is for {asked & ~ours}, which purr doesn't build games for: in Player Settings > Other Settings > Target Architectures, keep ARM64 alone (and x86-64, where this Unity still has it), with the IL2CPP scripting backend.");
                }
            }
        }

        // Whether the Windows player asked for is ARM64's (UnityEditor.WindowsStandalone.UserBuildSettings.architecture,
        // which not every Unity has: asked by name)
        static bool WindowsArm()
        {
            try
            {
                var settings = Type.GetType("UnityEditor.WindowsStandalone.UserBuildSettings, UnityEditor.WindowsStandalone.Extensions")
                               ?? Type.GetType("UnityEditor.WindowsStandalone.UserBuildSettings, UnityEditor");
                var architecture = settings?.GetProperty("architecture", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public)?.GetValue(null);
                return architecture != null && architecture.ToString().IndexOf("ARM", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            catch (Exception)
            {
                return false;
            }
        }

        // purr's progress, which is the bar's; the rest of what it says (errors, warnings, notes) is kept
        static readonly Regex progressLine = new Regex(@"^purr: (compiled \[(\d+)/(\d+)\].*|compiling .*|linking.*|linked .*|optimizing .*|resolving .*|built .*|Purr code and assets .*|nothing changed.*|.* up to date.*)$");

        // Builds the player's game with purr, from the project's folder, into `folder`. Throws what purr said where
        // it doesn't build.
        static void Run(string purr, string where, string folder, Kind kind)
        {
            var project = PurrSettings.ProjectFolder;
            var into = Relative(project, folder);
            var flag = kind == Kind.Web ? " --web" : kind == Kind.Android ? " --android" : kind == Kind.Ios ? " --ios" : "";
            // A batch build holds the project to the files of the Inspector's listeners it has (--batch): one out of
            // date is an error, where the editor's build writes it again (notes/unity.md, The Inspector's listeners)
            var batch = Application.isBatchMode ? " --batch" : "";
            var arguments = $"unity Assets -o \"{into}\" --assets Assets --once --release{flag}{batch}";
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
                throw new BuildFailedException($"Purr: can't start {purr} ({where}), so the game isn't built for the player: {e.Message}");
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
                        EditorUtility.DisplayProgressBar("PurrNet Simulation: building the game for the player", at, fraction);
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
                    throw new BuildFailedException($"Purr: purr took longer than {LimitSeconds} seconds to build the game for the player and was ended. Run `purr {arguments}` in the project's folder to see what it waits for." + (all.Length > 0 ? "\n" + all : ""));
                }
                if (process.ExitCode != 0)
                {
                    throw new BuildFailedException("Purr: the game didn't build for the player, so no player was built. What purr said:\n" + (all.Length > 0 ? all : $"(nothing: it ended with {process.ExitCode})"));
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
        // Library/Purr/Unity.purr). A player whose list has none of the game's first starts a match of nothing, and
        // one built with another list than the project's opens its own first scene and loads the match's beside it:
        // each is said at the scene it is about, before the player is made.
        static void WarnOfScenesLeftOut(string folder, string[] scenes)
        {
            var listed = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            var built = scenes.Length > 0 ? scenes.Select(s => s.Replace('\\', '/')).ToArray() : listed;
            var inBuild = new HashSet<string>(built);
            var game = PurrUnityMap.Load(folder).assets.Where(asset => asset.scene).Select(asset => asset.path).ToArray();
            foreach (var path in game)
            {
                if (inBuild.Contains(path)) continue;
                Debug.LogWarning($"Purr: {path} holds entities of the game, and isn't among the scenes of this build: a player whose match loads it can't. Add it to the build's scene list (File > Build Profiles > Scene List).", AssetDatabase.LoadMainAssetAtPath(path));
            }
            if (game.Length == 0) return;
            var start = listed.Length > 0 ? listed[0] : null;
            var first = built.Length > 0 ? built[0] : null;
            if (start == null || Array.IndexOf(game, start) < 0)
            {
                var has = start == null ? "the Scene List has no scene on" : $"the Scene List's first scene, {start}, holds no simulated object";
                Debug.LogWarning($"Purr: this player's match starts with no scene: {has}. A match starts with the first scene of File > Build Profiles > Scene List where that scene is the game's: put one of the game's first there ({string.Join(", ", game)}), or load one from the game's own code.",
                    AssetDatabase.LoadMainAssetAtPath(start ?? game[0]));
            }
            else if (first != start)
            {
                Debug.LogWarning($"Purr: this build's first scene is {first}, and its match starts with {start}, the first of the project's own Scene List (File > Build Profiles > Scene List), which is what purr reads: the player opens {first} and the match loads {start} beside it. Build with the project's list, or put {first} first in it.",
                    AssetDatabase.LoadMainAssetAtPath(start));
            }
        }

        // What a desktop player loads the game from, gathered in a folder of the build's that Unity copies into the
        // player's StreamingAssets as "Purr": the embed, the newest library as "game", its pack, the map, the schema,
        // which purr made them, and the libraries the game's own C links. A file is written only where it differs
        // from what the last build left there, and one the build no longer has goes.
        internal static string Stage(string folder)
        {
            var staged = Path.Combine(folder, "staged");
            Directory.CreateDirectory(staged);
            var suffix = PurrLibrary.LibrarySuffix;
            var wanted = new Dictionary<string, string>(); // The player's name for each file, and where it comes from
            var embed = Path.Combine(folder, PurrLibrary.LibraryName);
            if (!File.Exists(embed)) throw new BuildFailedException($"Purr: purr built no {PurrLibrary.LibraryName} in {folder}: the purr command in use builds none for a Unity player (Project Settings > PurrNet Simulation says which it is).");
            wanted[PurrLibrary.LibraryName] = embed;
            var game = Newest(folder, "game-", suffix);
            if (game < 0) throw new BuildFailedException($"Purr: purr built no game library in {folder}.");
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
                if (name.StartsWith("game-", StringComparison.Ordinal) || name == PurrLibrary.LibraryName) continue;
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
                var kind = KindOf(report.summary.platform);
                build = going = new Going { kind = kind, folder = FolderOf(kind) };
            }
            var id = report.summary.guid.ToString();
            if (build.placedFor == id) return;
            if (build.firstScene != null && scene.path.Replace('\\', '/') != build.firstScene) return;
            build.placedFor = id;
            var watch = Stopwatch.StartNew();
            var path = Path.Combine(build.folder, "unity.json");
            var text = File.Exists(path) ? File.ReadAllText(path) : "";
            var held = new GameObject("PurrNet Simulation (build)");
            SceneManager.MoveGameObjectToScene(held, scene);
            var built = held.AddComponent<PurrBuilt>();
            built.map = text;
            built.projectKey = PurrProjectKey.ResolveForBuild(PurrProjectSettings.instance.projectKey) ?? "";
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
            LastSeconds += watch.Elapsed.TotalSeconds;
        }

        public void OnPostprocessBuild(BuildReport report)
        {
            var build = going;
            going = null;
            if (build == null) return;
            var watch = Stopwatch.StartNew();
            if (build.kind == Kind.Web) PlaceWeb(build.folder, report.summary.outputPath);
            LastSeconds += watch.Elapsed.TotalSeconds;
            // In the editor's log, not the Console, which is for what needs fixing
            Console.WriteLine($"[PurrNet Simulation] the player's game: {LastSeconds:0.00} s of this build ({LastPurrSeconds:0.00} s of them purr's own)");
        }

        // A WebGL player's page gets Purr's program (purr-game.js: purr.js, the game's WebAssembly and its pack),
        // loaded before Unity's. Its threads need the page cross-origin isolated, as any Purr page's do: served with
        // Cross-Origin-Opener-Policy: same-origin and Cross-Origin-Embedder-Policy: require-corp.
        internal const string WebScript = "purr-game.js";

        static void PlaceWeb(string folder, string output)
        {
            var script = Path.Combine(folder, WebScript);
            if (!File.Exists(script)) throw new BuildFailedException($"Purr: purr built no {WebScript} in {folder}.");
            File.Copy(script, Path.Combine(output, WebScript), true);
            var page = Path.Combine(output, "index.html");
            if (!File.Exists(page)) throw new BuildFailedException($"Purr: the WebGL build has no index.html in {output} to put Purr's program in: a WebGL template without one loads {WebScript} itself, before Unity's loader.");
            var html = File.ReadAllText(page);
            var tag = $"<script src=\"{WebScript}\"></script>";
            if (html.Contains(tag)) return;
            var head = html.IndexOf("</head>", StringComparison.OrdinalIgnoreCase);
            if (head < 0) throw new BuildFailedException($"Purr: the WebGL build's index.html has no </head> to put Purr's program before: add {tag} to the template's head.");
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
