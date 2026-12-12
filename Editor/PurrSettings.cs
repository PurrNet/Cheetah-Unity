using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace PurrNet.Simulation.Editor
{
    // Where the `purr` command is on this machine (Project Settings > PurrNet Simulation), kept in
    // UserSettings/PurrSimulation.asset: a machine's own, which doesn't go in source control. The command is the one
    // named by the environment (PURR_COMMAND, which a test run or a build server sets), or the one named here, or
    // the one the package was released with and fetches itself (PurrToolchain), or, where the package names none
    // (a checkout of the repository), the `purr` on PATH.
    [FilePath("UserSettings/PurrSimulation.asset", FilePathAttribute.Location.ProjectFolder)]
    public sealed class PurrSettings : ScriptableSingleton<PurrSettings>
    {
        // The environment variable that names the command, before the setting: a run that sets it means that purr
        public const string CommandVariable = "PURR_COMMAND";
        public const string FallbackCommandVariable = "PURR";

        static string EnvCommand(out string varName)
        {
            var named = Environment.GetEnvironmentVariable(CommandVariable);
            if (!string.IsNullOrEmpty(named))
            {
                varName = CommandVariable;
                return named;
            }
            named = Environment.GetEnvironmentVariable(FallbackCommandVariable);
            if (!string.IsNullOrEmpty(named))
            {
                varName = FallbackCommandVariable;
                return named;
            }
            varName = CommandVariable;
            return null;
        }

        [Tooltip("The purr command that builds the game: its path, or empty for the package's own.")]
        public string command = "";

        [Tooltip("Build the game after its scripts compile and its prefabs, scenes and .purr files change.")]
        public bool buildWhileEditing = true;

        [Tooltip("Build the game as it changes while it plays too: the match that plays takes the build in and goes on.")]
        public bool buildWhilePlaying = true;

        [Tooltip("While a match plays, Unity loads changed scripts when Play ends and not before: loading them while playing ends the match.")]
        public bool holdScriptsWhilePlaying = true;

        [Tooltip("While a match plays, the code of a simulated method that changes goes in without Unity loading scripts: Unity's compiler is run for its assembly outside Unity's own compile. Anything more than code waits for Play's end.")]
        public bool lowerWhilePlaying = true;

        [Tooltip("Play stopped and entered again goes on with the match where it was stopped, where the game allows it.")]
        public bool resumePlay;

        [Tooltip("A line under a GameObject's header in the Inspector says what the simulation takes of it (PurrObjectHintsGUI).")]
        public bool hintInInspector = true;

        [Tooltip("A mark in the Hierarchy at each object that becomes an entity of the match, amber where something on it is not taken.")]
        public bool hintInHierarchy = true;

        [Tooltip("Re-run every tick twice in Play and report exact differing entity fields on nondeterminism (purr_embed_desync_check).")]
        public bool desyncCheck;

        [InitializeOnLoadMethod]
        static void HookDesync()
        {
            PurrNet.Simulation.Unity.PurrRunner.FindDesyncCheck = () => instance.desyncCheck;
        }

        const string DesyncMenu = "Tools/PurrNet Simulation/Desync Check";

        [MenuItem(DesyncMenu, false, 60)]
        static void ToggleDesyncMenu()
        {
            instance.desyncCheck = !instance.desyncCheck;
            instance.Save();
            Menu.SetChecked(DesyncMenu, instance.desyncCheck);
            PurrNet.Simulation.Unity.PurrRunner.Current?.SetDesyncCheck(instance.desyncCheck);
        }

        [MenuItem(DesyncMenu, true)]
        static bool ValidateDesyncMenu()
        {
            Menu.SetChecked(DesyncMenu, instance.desyncCheck);
            return true;
        }

        public void Save()
        {
            Save(true);
        }

        public static string ProjectFolder => Path.GetDirectoryName(Application.dataPath) ?? ".";

        static string ExecutableName => Application.platform == RuntimePlatform.WindowsEditor ? "purr.exe" : "purr";

        /// <summary>Whether the environment or the project's settings name a purr: the package's own isn't used then.</summary>
        public static bool NamesOne => !string.IsNullOrEmpty(EnvCommand(out _)) || !string.IsNullOrEmpty(instance.command);

        // The purr command to run, or null with `where` saying what to do about it. `where` says which of the four
        // named it otherwise.
        public static string Find(out string where)
        {
            var named = EnvCommand(out var envVar);
            if (!string.IsNullOrEmpty(named))
            {
                where = $"the environment variable {envVar}";
                if (File.Exists(named)) return Fits(Path.GetFullPath(named), ref where, $"unset {envVar}");
                where = $"The environment variable {envVar} names {named}, which isn't a file: set it to the purr command's path, or unset it to use Project Settings > PurrNet Simulation";
                return null;
            }
            named = instance.command;
            if (!string.IsNullOrEmpty(named))
            {
                where = "Project Settings > PurrNet Simulation";
                // A path from the project's folder is the project's own purr (a tools folder beside Assets)
                var path = Path.IsPathRooted(named) ? named : Path.Combine(ProjectFolder, named);
                if (File.Exists(path)) return Fits(Path.GetFullPath(path), ref where, "empty the setting");
                where = $"Project Settings > PurrNet Simulation names {named} as the purr command, which isn't a file: set it to the command's path, or empty it to use the package's own";
                return null;
            }
            // The purr this package was released with, fetched by the package: before any purr that happens to be on
            // PATH, which is some other version's. A package that names none (a checkout) says nothing here.
            var own = PurrToolchain.Find(out var said);
            if (own != null || said != null)
            {
                where = said;
                return own;
            }
            foreach (var folder in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
            {
                if (folder.Length == 0) continue;
                string path;
                try
                {
                    path = Path.Combine(folder.Trim('"'), ExecutableName);
                }
                catch (ArgumentException)
                {
                    continue; // A folder name no path has
                }
                if (!File.Exists(path)) continue;
                where = "PATH";
                return path;
            }
            where = $"The purr command isn't found, so the game isn't built: set its path in Project Settings > PurrNet Simulation, or in the environment variable {CommandVariable}, or put purr on PATH";
            return null;
        }

        // A released package is built with the purr of its own version, which it fetches: a purr the project names in
        // its place is held to that version, since the package's C# and the purr's are two halves of one release. A
        // development build of the same numbers (0.3.0-dev) is one of them. A checkout's package names no purr, and
        // is built with the checkout's. `purr` where it fits, or null with `where` saying both versions and what to do.
        static string Fits(string purr, ref string where, string toUseItsOwn)
        {
            var wanted = PurrToolchain.Version;
            if (wanted == null) return purr;
            var has = VersionOf(purr);
            if (has == null || has == wanted) return purr; // One that doesn't say is the build's to fail on
            var dash = wanted.IndexOf('-');
            if (has == (dash < 0 ? wanted : wanted.Substring(0, dash)) + "-dev") return purr;
            where = $"{char.ToUpperInvariant(where[0])}{where.Substring(1)} names {purr}, which is purr {has}, and this project's PurrNet Simulation package is {wanted}, which is built with purr {wanted}: name a purr {wanted}, or {toUseItsOwn} to use the package's own, which it fetches itself";
            return null;
        }

        static readonly Dictionary<string, string> versions = new Dictionary<string, string>();

        // What a purr command says its version is (`purr --version`: "purr 0.3.0"), or null where it doesn't say.
        // Asked once of a file as it is, by its size and time.
        internal static string VersionOf(string purr)
        {
            string stamp;
            try
            {
                var info = new FileInfo(purr);
                stamp = $"{purr}|{info.Length}|{info.LastWriteTimeUtc.Ticks}";
            }
            catch (IOException)
            {
                return null;
            }
            if (versions.TryGetValue(stamp, out var known)) return known;
            const string key = "PurrNet.Simulation.PurrVersion.";
            // Through a script reload. "none" is a purr that was asked and didn't say; nothing kept reads as ""
            var kept = SessionState.GetString(key + stamp, "");
            if (kept.Length > 0) return versions[stamp] = kept == "none" ? null : kept;
            string said = null;
            try
            {
                var start = new ProcessStartInfo
                {
                    FileName = purr,
                    Arguments = "--version",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                };
                start.EnvironmentVariables["PURR_NO_UPDATE_CHECK"] = "1";
                using (var process = Process.Start(start))
                {
                    process.ErrorDataReceived += (_, e) => { };
                    process.BeginErrorReadLine();
                    var first = process.StandardOutput.ReadLine() ?? "";
                    if (!process.WaitForExit(10000)) process.Kill();
                    // "purr 0.3.0", or "purr 0.3.0 (a channel)"
                    var words = first.Split(' ');
                    if (words.Length >= 2 && words[0] == "purr" && words[1].Length > 0 && char.IsDigit(words[1][0])) said = words[1];
                }
            }
            catch (Exception)
            {
                // No program, or one that can't start: the build says so when it runs it
            }
            SessionState.SetString(key + stamp, said ?? "none");
            return versions[stamp] = said;
        }
    }

    // Project-wide simulation settings kept in ProjectSettings/PurrSimulationProject.asset (checked into source
    // control). Not written to disk unless changed and saved in Project Settings > PurrNet Simulation.
    [FilePath("ProjectSettings/PurrSimulationProject.asset", FilePathAttribute.Location.ProjectFolder)]
    public sealed class PurrProjectSettings : ScriptableSingleton<PurrProjectSettings>
    {
        [Tooltip("The PurrNet project public key for standalone PurrRunner rooms on PurrLay (when no PurrNet transport carries the match); empty to use PurrServices' linked project key or PurrLay's shared test relay.")]
        public string projectKey = "";

        public void Save()
        {
            Save(true);
        }

        [InitializeOnLoadMethod]
        static void Hook()
        {
            PurrNet.Simulation.Unity.PurrRunner.FindProjectKey = () => instance.projectKey;
        }
    }

    sealed class PurrSettingsProvider : SettingsProvider
    {
        PurrSettingsProvider() : base("Project/PurrNet Simulation", SettingsScope.Project)
        {
        }

        [SettingsProvider]
        static SettingsProvider Create()
        {
            return new PurrSettingsProvider { keywords = new[] { "Purr", "PurrNet", "simulation", "purr command", "netcode" } };
        }

        public override void OnGUI(string searchContext)
        {
            var settings = PurrSettings.instance;
            EditorGUI.BeginChangeCheck();
            settings.command = EditorGUILayout.DelayedTextField(new GUIContent("purr command", "The purr command that builds the game: its path, or empty for the purr the package was released with, which it fetches itself. This machine's: kept in UserSettings."), settings.command);
            settings.buildWhileEditing = EditorGUILayout.Toggle(new GUIContent("Build while editing", "Build the game after its scripts compile and its prefabs, scenes and .purr files change. Off, it is built before Play and by Build now."), settings.buildWhileEditing);
            settings.buildWhilePlaying = EditorGUILayout.Toggle(new GUIContent("Build while playing", "Build the game as its .purr files, prefabs and simulated C# change while it plays: the match that plays takes the build in and goes on with its state. A build that fails leaves the match as it was, with its errors in the Console. Off, a change made while playing is built when Play ends."), settings.buildWhilePlaying);
            settings.holdScriptsWhilePlaying = EditorGUILayout.Toggle(new GUIContent("Hold script reloads while playing", "While a match plays, Unity loads changed scripts when Play ends and not before, whatever Preferences > General > Script Changes While Playing says: loading them while playing ends the match. The simulation's side of a change is taken in as it plays. Off, Unity does as its preference says."), settings.holdScriptsWhilePlaying);
            settings.lowerWhilePlaying = EditorGUILayout.Toggle(new GUIContent("Simulated C# while playing", "While a match plays, the code of a simulated method that changes goes into the match without Unity loading scripts: Unity's compiler is run for the script's assembly outside Unity's own compile, and the game built from what it lowers. A change to more than code (a field, a simulated method or command added or removed, a declared type) waits for Play's end, and the Console says so. Off, simulated C# changes when Unity compiles it."), settings.lowerWhilePlaying);
            settings.resumePlay = EditorGUILayout.Toggle(new GUIContent("Resume the match in the next Play", "Play stopped and entered again goes on with the match where it was stopped: the match is saved as Play ends (Library/Purr/resume) and the next Play's game starts from it, carried over to the game's data as it is then. For a match this machine plays alone, with the same scenes open and the project's prefabs and scenes as they were; anything else starts the game from its start, and the Console says why. Tools > PurrNet Simulation > Start the Next Play Afresh forgets the saved match."), settings.resumePlay);
            if (EditorGUI.EndChangeCheck())
            {
                settings.Save();
                PurrBuild.Changed();
            }
            EditorGUI.BeginChangeCheck(); // What the simulation takes of an object, which builds nothing (PurrObjectHintsGUI)
            settings.hintInInspector = EditorGUILayout.Toggle(new GUIContent("Hint in the Inspector", "A line under a GameObject's header in the Inspector says what the simulation takes of it: which components are simulated and what each becomes, which stay Unity's, and which are not taken, with why and what to do. It opens to a line a component, and says whether the object becomes an entity of the match and why. Shown where the simulation has something to say of the object."), settings.hintInInspector);
            settings.hintInHierarchy = EditorGUILayout.Toggle(new GUIContent("Mark in the Hierarchy", "A small mark at the right of an object's row in the Hierarchy where it becomes an entity of the match, amber where something on it is not taken; its tooltip says what."), settings.hintInHierarchy);
            if (EditorGUI.EndChangeCheck())
            {
                settings.Save();
                PurrObjectHintsGUI.Changed();
            }
            EditorGUI.BeginChangeCheck();
            settings.desyncCheck = EditorGUILayout.Toggle(new GUIContent("Desync check", "Re-run every tick twice in Play and report exact differing entity fields on nondeterminism (Tools > PurrNet Simulation > Desync Check)."), settings.desyncCheck);
            if (EditorGUI.EndChangeCheck())
            {
                settings.Save();
                PurrNet.Simulation.Unity.PurrRunner.Current?.SetDesyncCheck(settings.desyncCheck);
            }
            var project = PurrProjectSettings.instance;
            EditorGUI.BeginChangeCheck();
            project.projectKey = EditorGUILayout.DelayedTextField(new GUIContent("PurrLay project key", "The PurrNet project public key for standalone PurrRunner rooms on PurrLay (when no PurrNet transport carries the match); kept in ProjectSettings and carried into player builds. Empty: uses PurrServices' linked project key when present, else PurrLay's shared test relay."), project.projectKey);
            if (EditorGUI.EndChangeCheck())
            {
                project.Save();
            }
            if (string.IsNullOrWhiteSpace(project.projectKey))
            {
                var linked = PurrNet.Simulation.Unity.PurrProjectKey.FromPurrServices(false);
                if (!string.IsNullOrEmpty(linked))
                {
                    EditorGUILayout.HelpBox("PurrLay rooms will use the project key linked in PurrServices.", MessageType.Info);
                }
            }
            var purr = PurrSettings.Find(out var where);
            EditorGUILayout.HelpBox(purr != null ? $"purr: {purr} ({where})" : where, purr != null ? MessageType.Info : MessageType.Warning);
            EditorGUILayout.LabelField("Build", PurrBuild.Describe());
            if (GUILayout.Button("Build now")) PurrBuild.Now();
        }
    }
}
