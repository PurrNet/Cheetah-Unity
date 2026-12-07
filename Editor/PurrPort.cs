using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace PurrNet.Simulation.Editor
{
    // "Make Simulated..." (Assets > PurrNet Simulation on scripts and folders, a component's own menu, and Tools >
    // PurrNet Simulation for what is selected): the porter (notes/csharp-front-end.md, The porter) on the scripts
    // chosen, shown in a window (PurrPortWindow) with each file's diff, what was done and why, what changes who runs
    // code, and what is left for the developer; nothing is written before Apply, after which Unity compiles the
    // scripts as for any edit. The scripts keep their files and .meta files, so every prefab's and scene's component
    // keeps its script and the values the Inspector gave it (notes/unity.md, Making scripts simulated).
    //
    // The porter is the package's own program (Editor/Porter~/purr-port.dll, compiler/csharp/PortTool), run on the .NET
    // Unity's own tools run on (NetCoreRuntime, or DotNetSdk where that is all an editor has), which compiles each script as Unity's last compile did (Library/Bee)
    // with the Roslyn that compile ran: nothing of Roslyn's is loaded into the editor, and nothing is installed. It
    // runs when asked, never on an import, a compile or a domain reload. `purr port` runs the same program.
    public static class PurrPort
    {
        internal const string ToolsMenu = "Tools/PurrNet Simulation/Make Selected Scripts Simulated...";
        internal const string AssetsMenu = "Assets/PurrNet Simulation/Make Simulated...";
        internal const string ComponentMenu = "CONTEXT/MonoBehaviour/Make Simulated...";
        const int LimitSeconds = 300;

        static string Project => PurrSettings.ProjectFolder.Replace('\\', '/');

        // Unity's own .NET: NetCoreRuntime's, or DotNetSdk's where an editor has that alone (7000.0); 6000.6 has both
        static readonly string[] DotnetFolders = { "NetCoreRuntime", "DotNetSdk" };

        static string Dotnet
        {
            get
            {
                string exe = Application.platform == RuntimePlatform.WindowsEditor ? "dotnet.exe" : "dotnet";
                foreach (var folder in DotnetFolders)
                {
                    var path = Path.Combine(EditorApplication.applicationContentsPath, folder, exe);
                    if (File.Exists(path))
                        return path;
                }
                return null;
            }
        }

        static string Porter
        {
            get
            {
                var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(PurrPort).Assembly);
                return package != null ? Path.Combine(package.resolvedPath, "Editor", "Porter~", "purr-port.dll") : null;
            }
        }

        /// <summary>
        /// What the porter would do to the scripts named and those in the folders named (each from the project's
        /// folder, as Assets/Scripts/Player.cs): each file's new bytes and diff, what was done and why, and what is
        /// left. Writes nothing. Says why where the porter couldn't run (<see cref="PortShown.failed"/>).
        /// </summary>
        public static PortShown Port(params string[] paths)
        {
            var args = new List<string> { "exec", Porter, "--project", Project, "--json" };
            args.AddRange(paths);
            var ran = Run(args, "Making scripts simulated");
            if (ran.failed != null) return new PortShown { failed = ran.failed, paths = paths };
            PortShown shown = null;
            if (ran.code == 0 || ran.code == 3 || ran.code == 4)
            {
                try
                {
                    shown = JsonUtility.FromJson<PortShown>(ran.output);
                }
                catch (ArgumentException)
                {
                }
            }
            if (shown == null)
                return new PortShown { failed = Said(ran, "the porter"), paths = paths };
            shown.json = ran.output;
            shown.paths = paths;
            return shown;
        }

        /// <summary>
        /// Writes what <paramref name="shown"/> showed, each file only where it is still as it was when the porter
        /// read it (one changed since is not written, and said), and has Unity import what was written, which
        /// compiles the scripts. Says in the Console what was written and what wasn't. Returns the files written.
        /// </summary>
        public static List<string> Apply(PortShown shown)
        {
            var written = new List<string>();
            if (shown == null || shown.Failed || string.IsNullOrEmpty(shown.json)) return written;
            var folder = Path.Combine(Project, "Library", "Purr", "port");
            Directory.CreateDirectory(folder);
            var file = Path.Combine(folder, "shown.json");
            File.WriteAllText(file, shown.json, new UTF8Encoding(false));
            var ran = Run(new List<string> { "exec", Porter, "--apply", file, "--json" }, "Writing the scripts made simulated");
            PortApplied applied = null;
            if (ran.failed == null && (ran.code == 0 || ran.code == 1))
            {
                try
                {
                    applied = JsonUtility.FromJson<PortApplied>(ran.output);
                }
                catch (ArgumentException)
                {
                }
            }
            if (applied == null)
            {
                Debug.LogError("Purr: nothing was written: " + (ran.failed ?? Said(ran, "the porter")));
                return written;
            }
            written.AddRange(applied.written ?? Array.Empty<string>());
            foreach (var path in written)
            {
                if (path.StartsWith("Assets/", StringComparison.Ordinal) || path.StartsWith("Packages/", StringComparison.Ordinal))
                    AssetDatabase.ImportAsset(path);
            }
            if (written.Count > 0)
                Debug.Log($"Purr: made simulated: {string.Join(", ", written)}. Unity compiles them now; each component on a prefab or in a scene keeps its script and its values");
            foreach (var path in applied.notWritten ?? Array.Empty<string>())
                Debug.LogWarning($"Purr: {path} changed on disk after the port was shown, so nothing of the port was written to it: make it simulated again");
            if (written.Count > 0) AssetDatabase.Refresh();
            return written;
        }

        // ---- Running the porter ----

        sealed class Ran
        {
            public int code;
            public string output = "", error = "", failed;
        }

        static string Said(Ran ran, string what)
        {
            var error = ran.error.Trim();
            if (error.StartsWith("purr: ", StringComparison.Ordinal)) error = error.Substring(6);
            return error.Length > 0 ? error : $"{what} ended with {ran.code} and said nothing";
        }

        static string Quote(string arg) => "\"" + arg.Replace("\"", "\\\"") + "\"";

        // The porter on Unity's .NET, waited for with a bar the developer can cancel (none in batch mode)
        static Ran Run(List<string> args, string title)
        {
            var ran = new Ran();
            if (args[1] == null)
            {
                ran.failed = "this package has no porter (Editor/Porter~/purr-port.dll): reinstall dev.purrnet.simulation";
                return ran;
            }
            if (!File.Exists(args[1]))
            {
                ran.failed = $"this package has no porter ({args[1]}): reinstall dev.purrnet.simulation";
                return ran;
            }
            var dotnet = Dotnet;
            if (dotnet == null)
            {
                ran.failed = $"this Unity has no .NET of its own in {string.Join(" or ", DotnetFolders.Select(f => Path.Combine(EditorApplication.applicationContentsPath, f)))}, "
                    + "which the porter runs on: run `purr port` in a terminal instead";
                return ran;
            }
            var start = new ProcessStartInfo
            {
                FileName = dotnet,
                Arguments = string.Join(" ", args.Select(Quote)),
                WorkingDirectory = Project,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = new UTF8Encoding(false),
                StandardErrorEncoding = new UTF8Encoding(false),
            };
            var output = new StringBuilder();
            var error = new StringBuilder();
            using var process = new Process { StartInfo = start };
            process.OutputDataReceived += (_, e) => { if (e.Data != null) lock (output) output.Append(e.Data).Append('\n'); };
            process.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (error) error.Append(e.Data).Append('\n'); };
            try
            {
                process.Start();
            }
            catch (Exception e)
            {
                ran.failed = $"the porter couldn't be started with Unity's .NET ({dotnet}): {e.Message}";
                return ran;
            }
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            var began = DateTime.UtcNow;
            try
            {
                while (!process.WaitForExit(100))
                {
                    var cancelled = !Application.isBatchMode && EditorUtility.DisplayCancelableProgressBar("PurrNet Simulation", title + "...", 0.5f);
                    if (!cancelled && (DateTime.UtcNow - began).TotalSeconds < LimitSeconds) continue;
                    try
                    {
                        process.Kill();
                    }
                    catch (InvalidOperationException)
                    {
                    }
                    ran.failed = cancelled ? "cancelled: nothing was written" : $"the porter took more than {LimitSeconds} s and was ended: nothing was written";
                    return ran;
                }
                process.WaitForExit(); // The output's last lines
            }
            finally
            {
                if (!Application.isBatchMode) EditorUtility.ClearProgressBar();
            }
            ran.code = process.ExitCode;
            lock (output) ran.output = output.ToString();
            lock (error) ran.error = error.ToString();
            return ran;
        }

        // ---- What is chosen ----

        // The scripts and folders selected in the Project window, each from the project's folder
        internal static string[] Selected()
        {
            var paths = new List<string>();
            foreach (var picked in Selection.objects)
            {
                var path = AssetDatabase.GetAssetPath(picked);
                if (string.IsNullOrEmpty(path)) continue;
                if (picked is MonoScript && path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || AssetDatabase.IsValidFolder(path))
                    paths.Add(path);
            }
            return paths.ToArray();
        }

        // A component's script, where it is a MonoBehaviour of a .cs file of the project's that isn't simulated yet
        // (told by its base's name: this assembly doesn't reference the API's, which would have the analyzer lower it)
        static string ScriptOf(UnityEngine.Object context)
        {
            if (!(context is MonoBehaviour behaviour)) return null;
            for (var type = behaviour.GetType(); type != null; type = type.BaseType)
            {
                if (type.FullName == "PurrNet.Simulation.SimulatedIdentity") return null;
            }
            var script = MonoScript.FromMonoBehaviour(behaviour);
            var path = script != null ? AssetDatabase.GetAssetPath(script) : null;
            return path != null && path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) ? path : null;
        }

        [MenuItem(AssetsMenu, false, 2000)]
        static void FromAssets() => PurrPortWindow.Open(Selected());

        [MenuItem(AssetsMenu, true)]
        static bool CanFromAssets() => Selected().Length > 0;

        [MenuItem(ToolsMenu)]
        static void FromTools()
        {
            var selected = Selected();
            if (selected.Length > 0) PurrPortWindow.Open(selected);
            else EditorUtility.DisplayDialog("Make Simulated", "Select the scripts to make simulated, or folders of them, in the Project window first.", "OK");
        }

        [MenuItem(ComponentMenu)]
        static void FromComponent(MenuCommand command)
        {
            var path = ScriptOf(command.context);
            if (path != null) PurrPortWindow.Open(new[] { path });
        }

        [MenuItem(ComponentMenu, true)]
        static bool CanFromComponent(MenuCommand command) => ScriptOf(command.context) != null;
    }

    // What the porter showed (its --json), as JsonUtility reads it
    [Serializable]
    public sealed class PortShown
    {
        public string project;
        public PortShownFile[] files = Array.Empty<PortShownFile>();
        public PortShownLeft[] left = Array.Empty<PortShownLeft>();
        public PortShownOffer[] offered = Array.Empty<PortShownOffer>();
        public PortShownError[] csharpErrors = Array.Empty<PortShownError>();
        public string stopped;
        public int code;
        public string json;       // As the porter wrote it, which Apply hands back to it
        public string[] paths;    // What was chosen, to port again
        public string failed;     // Why the porter couldn't run, or null

        public bool Changed => files != null && files.Any(f => f.changed);
        public bool Failed => !string.IsNullOrEmpty(failed);
    }

    [Serializable]
    public sealed class PortShownFile
    {
        public string path, before, after, leftAlone, broughtIn, diff;
        public bool changed;
        public PortShownChange[] changes = Array.Empty<PortShownChange>();
    }

    [Serializable]
    public sealed class PortShownChange
    {
        public int line;
        public string step, what, why;
        public bool changesWhoRuns;
    }

    [Serializable]
    public sealed class PortShownLeft
    {
        public string path, id, message, cause;
        public int[] lines = Array.Empty<int>();
    }

    [Serializable]
    public sealed class PortShownOffer
    {
        public string path, id, title, why;
        public int line;
    }

    [Serializable]
    public sealed class PortShownError
    {
        public string path, id, message;
        public int line;
    }

    [Serializable]
    sealed class PortApplied
    {
        public int code;
        public string[] written = Array.Empty<string>();
        public string[] notWritten = Array.Empty<string>();
    }
}
