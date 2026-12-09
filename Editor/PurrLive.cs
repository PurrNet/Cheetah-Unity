using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace PurrNet.Simulation.Editor
{
    // Simulated C# changed while a match plays (notes/unity.md, Simulated C# changed while it plays). Unity, set as
    // most have it, compiles a changed script when Play ends; until then the simulation would run the code it was
    // built from. This runs Unity's own compiler for the script's assembly as Unity's compile last ran it (the node of
    // Unity's build graph, Library/Bee/<name>.dag.json, with the same response file but for where the DLL goes:
    // Library/Purr/live, which nothing loads), so the package's analyzer lowers the assembly's simulated code into
    // Library/Purr/csharp as it does in Unity's compile, and the editor's build (PurrBuild) takes it from there into
    // the match that plays. Nothing Unity loaded is touched: its assemblies, the methods its post-processor renamed
    // and the C# purr wrote of the game's types are Unity's last compile's until Play ends, where Unity compiles the
    // same sources itself and loads them.
    //
    // So only what those don't know of may go in: the code of the simulated methods there were. What the lowering
    // says of the assembly but its code (its simulated classes' fields, methods and commands, and every type it
    // declares) has to be what it was when the scripts last loaded; a change to any of it waits for Play's end, with
    // a line saying what and why, and the lowered files are put back so the rest of the game still builds.
    //
    // What a compile here lowered goes with the Play it was for. Unity's build graph compiles an assembly again where
    // its scripts are other than at its last compile, and knows nothing of the lowered files, which its compiler
    // writes on the side: left as a compile here wrote them, they would be the lowering of bytes Unity never
    // compiled, and stay so where the scripts are put back as Unity last compiled them (nothing then compiles). So
    // when Play ends the files are again what Unity's last compile wrote, and Unity's compile of what changed, which
    // starts then, lowers it itself. An editor that ended while it played couldn't: a mark in Library/Purr/live says
    // so to the next one, which has Unity compile every script again from nothing.
    public static class PurrLive
    {
        // What Unity's last compile lowered of an assembly, as the scripts that are loaded were made with
        sealed class Lowered
        {
            public byte[] purr, facts, map, hints;
            public string shape;     // The Purr but for its code (Shape)
            public string told;      // The facts but for their lines (Told)
        }

        const int ConsoleIdentifier = 0x7075726c; // Its C# errors in the Console, apart from the build's
        const string TaskName = "PurrNet Simulation: C#";
        const int LimitSeconds = 120;

        static readonly Dictionary<string, Lowered> loaded = new Dictionary<string, Lowered>(); // By assembly, as Play found them
        static readonly HashSet<string> pending = new HashSet<string>();   // Assemblies with a script that changed
        static readonly Dictionary<string, string> waits = new Dictionary<string, string>(); // Assemblies whose change waits for Play's end, and why
        static readonly Dictionary<string, string> structural = new Dictionary<string, string>(); // ...a script added, moved or removed
        static readonly Dictionary<string, HashSet<string>> scripts = new Dictionary<string, HashSet<string>>(); // The scripts that changed, by assembly
        static readonly HashSet<string> lowered = new HashSet<string>();   // Assemblies whose lowered files a compile here wrote, this Play
        static double pendingAt;
        static Process process;
        static readonly ConcurrentQueue<string> heard = new ConcurrentQueue<string>();
        static string compiling;
        static Lowered before;
        static double startedAt;
        static int task = -1;

        /// <summary>Whether a script's assembly is being compiled for the match that plays.</summary>
        public static bool Compiling => process != null;

        /// <summary>How many times an assembly was compiled here for a match that plays, since the scripts loaded.</summary>
        public static int Compiles { get; private set; }

        /// <summary>How long the last such compile took, in seconds.</summary>
        public static double LastSeconds { get; private set; }

        /// <summary>Whether the last such compile had C# errors: the match plays on as it was.</summary>
        public static bool HasErrors { get; private set; }

        static readonly List<PurrMessage> errors = new List<PurrMessage>();

        /// <summary>The errors of the last such compile, each where a double click on its Console entry goes.</summary>
        public static IReadOnlyList<PurrMessage> Errors => errors;

        /// <summary>The assemblies whose change waits for Play's end, each with what changed.</summary>
        public static IReadOnlyDictionary<string, string> Waiting => waits;

        static string Project => PurrSettings.ProjectFolder;
        static string LoweredFolder => Path.Combine(Project, PurrCSharp.Folder);

        // There while Library/Purr/csharp has what a compile here lowered, and not Unity's own
        static string Mark => Path.Combine(Project, "Library", "Purr", "live", "lowered");

        // As the scripts load, outside Play: an editor that ended while it played left what a compile here lowered
        // (it is put back when Play ends), which may be of scripts that are no longer so. Unity compiles them all
        // again, which lowers them all.
        internal static void Recover()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || !File.Exists(Mark)) return;
            File.Delete(Mark);
            Debug.LogFormat(LogType.Warning, LogOption.NoStacktrace, null, "{0}",
                "purr: the editor ended while a match played with C# that was lowered for it outside Unity's own compile (Project Settings > PurrNet Simulation > Simulated C# while playing), " +
                "so Unity compiles every script again now, from nothing: the game is then built from the scripts as they are, whatever became of them since");
            CompilationPipeline.RequestScriptCompilation(RequestScriptCompilationOptions.CleanBuildCache);
        }

        // Unity imported, moved or deleted scripts while the game plays
        internal static void Scripts(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            if (!PurrSettings.instance.lowerWhilePlaying) return;
            foreach (var path in imported) Script(path, null);
            foreach (var path in deleted) Script(path, "was removed");
            foreach (var path in moved) Script(path, "was moved");
            foreach (var path in movedFrom) Script(path, "was moved");
        }

        static void Script(string path, string structure)
        {
            if (!path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)) return;
            var dll = CompilationPipeline.GetAssemblyNameFromScriptPath(path);
            if (string.IsNullOrEmpty(dll)) return;
            var assembly = Path.GetFileNameWithoutExtension(dll);
            // An assembly with no simulated code is Unity's alone, as it was: its scripts load when Unity loads them
            if (Array.IndexOf(PurrCSharp.PackageAssemblies, assembly) >= 0 || !File.Exists(Path.Combine(LoweredFolder, assembly + ".purr"))) return;
            Keep(assembly);
            if (structure != null) structural[assembly] = $"{path} {structure}";
            else
            {
                if (!scripts.TryGetValue(assembly, out var changed)) scripts[assembly] = changed = new HashSet<string>();
                changed.Add(path);
            }
            pending.Add(assembly);
            pendingAt = EditorApplication.timeSinceStartup;
        }

        static byte[] ReadOrNone(string path)
        {
            try
            {
                return File.Exists(path) ? File.ReadAllBytes(path) : null;
            }
            catch (IOException)
            {
                return null;
            }
        }

        static Lowered Read(string assembly)
        {
            var at = Path.Combine(LoweredFolder, assembly);
            var read = new Lowered
            {
                purr = ReadOrNone(at + ".purr"), facts = ReadOrNone(at + ".identities.json"),
                map = ReadOrNone(at + ".purr.map"), hints = ReadOrNone(at + ".purr.hints"),
            };
            read.shape = read.purr == null ? null : Shape(Encoding.UTF8.GetString(read.purr));
            read.told = read.facts == null ? "" : Told(Encoding.UTF8.GetString(read.facts));
            return read;
        }

        // The first time one of an assembly's scripts changes in a Play, before anything compiles it: what is there
        // is what Unity's last compile lowered, which the loaded scripts were made with
        static void Keep(string assembly)
        {
            if (!loaded.ContainsKey(assembly)) loaded[assembly] = Read(assembly);
        }

        static void Write(string path, byte[] bytes)
        {
            var there = ReadOrNone(path);
            if (bytes == null)
            {
                if (there != null) File.Delete(path);
            }
            else if (there == null || !System.Linq.Enumerable.SequenceEqual(there, bytes)) File.WriteAllBytes(path, bytes);
        }

        static void PutBack(string assembly, Lowered what)
        {
            var at = Path.Combine(LoweredFolder, assembly);
            Write(at + ".purr", what.purr);
            Write(at + ".identities.json", what.facts);
            Write(at + ".purr.map", what.map);
            Write(at + ".purr.hints", what.hints);
        }

        static readonly Regex lines = new Regex("\"line\":\\s*\\d+");

        // What the lowering says of an assembly's simulated classes (<assembly>.identities.json) but for where each is
        // written: code above a method moves its line and changes nothing of it
        internal static string Told(string facts)
        {
            return lines.Replace(facts, "\"line\": 0");
        }

        // Where a string that starts at `at` ends (after its closing quote), or -1. `holes`: an interpolated one, whose
        // { } hold code, which may hold strings of its own.
        static int SkipString(string text, int at, bool holes)
        {
            for (var i = at + 1; i < text.Length; i++)
            {
                var c = text[i];
                if (c == '\\') i++;
                else if (c == '"') return i + 1;
                else if (holes && c == '{')
                {
                    if (i + 1 < text.Length && text[i + 1] == '{') i++;
                    else
                    {
                        i = SkipCode(text, i + 1, '}');
                        if (i < 0) return -1;
                        i--;
                    }
                }
            }
            return -1;
        }

        // Where code that starts at `at` meets the `close` that ends it (after it), strings, comments and nested
        // brackets passed over, or -1 where it never does
        static int SkipCode(string text, int at, char close)
        {
            for (var i = at; i < text.Length; i++)
            {
                var c = text[i];
                if (c == close) return i + 1;
                if (c == '"') i = SkipString(text, i, i > 0 && text[i - 1] == '$') - 1;
                else if (c == '\'')
                {
                    // A character: 'x' or an escape
                    var end = text.IndexOf('\'', i + (i + 1 < text.Length && text[i + 1] == '\\' ? 3 : 2));
                    if (end < 0 || end - i > 12) continue; // No character after all
                    i = end;
                }
                else if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
                {
                    i = text.IndexOf('\n', i);
                    if (i < 0) return -1;
                }
                else if (c == '/' && i + 1 < text.Length && text[i + 1] == '*')
                {
                    i = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                    if (i < 0) return -1;
                    i++;
                }
                else if (c == '{') i = SkipCode(text, i + 1, '}') - 1;
                else if (c == '(') i = SkipCode(text, i + 1, ')') - 1;
                else if (c == '[') i = SkipCode(text, i + 1, ']') - 1;
                if (i < 0) return -1;
            }
            return -1;
        }

        static readonly Regex commandHead = new Regex(@"^(?<attributes>(\[[^\]]*\]\s*)*)command\b");

        // Lowered Purr but for its code: every declaration of a type whole (a component, a singleton, a struct, an
        // enum, an event, an input, a scene, the settings), a command's attributes, payload and name, and nothing of
        // a system, a handler, a view or a function, whose parameters are what its code reaches and so change with
        // it. Null where the text can't be read so (it is then taken as changed).
        internal static string Shape(string text)
        {
            var shape = new StringBuilder();
            var start = 0; // Where the declaration being read began
            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
                {
                    // A comment between declarations is none of them
                    var end = text.IndexOf('\n', i);
                    if (end < 0) end = text.Length;
                    text = text.Remove(i, end - i);
                    i--;
                    continue;
                }
                if (c == '"')
                {
                    i = SkipString(text, i, false) - 1;
                    if (i < 0) return null;
                    continue;
                }
                if (c == '(' || c == '[')
                {
                    i = SkipCode(text, i + 1, c == '(' ? ')' : ']') - 1;
                    if (i < 0) return null;
                    continue;
                }
                if (c == ';' || c == '}')
                {
                    // A declaration with no block, or the end of a namespace
                    shape.Append(text, start, i + 1 - start).Append('\n');
                    start = i + 1;
                    continue;
                }
                if (c != '{') continue;
                var head = text.Substring(start, i - start).Trim();
                if (head.StartsWith("namespace", StringComparison.Ordinal))
                {
                    shape.Append(head).Append(" {\n");
                    start = i + 1;
                    continue;
                }
                var after = SkipCode(text, i + 1, '}');
                if (after < 0) return null;
                if (!head.EndsWith(")", StringComparison.Ordinal))
                {
                    shape.Append(head).Append(' ').Append(text, i, after - i).Append('\n');
                }
                else if (commandHead.IsMatch(head))
                {
                    // command(payload) Name(what its code reaches)
                    var payload = head.IndexOf('(', commandHead.Match(head).Length);
                    var named = payload < 0 ? -1 : SkipCode(head, payload + 1, ')');
                    var reaches = named < 0 ? -1 : head.IndexOf('(', named);
                    if (reaches < 0) return null;
                    shape.Append(head, 0, reaches).Append('\n');
                }
                start = after;
                i = after - 1;
            }
            return text.Substring(start).Trim().Length == 0 ? shape.ToString() : null;
        }

        static readonly Regex identity = new Regex("\\{\\s*\"name\":\\s*\"(?<name>[^\"]+)\",\\s*\"class\"");

        // What of an assembly's lowering is other than the loaded scripts were made with, in words, or null
        static string Differs(Lowered now, Lowered then)
        {
            if (now.purr == null) return "it has no simulated code any more";
            if (now.told != then.told)
            {
                // Which simulated classes: each one's part of the facts, by its name
                var was = Parts(then.told);
                var named = new List<string>();
                foreach (var part in Parts(now.told))
                {
                    if (!was.TryGetValue(part.Key, out var old)) named.Add(part.Key + " (new)");
                    else if (old != part.Value) named.Add(part.Key);
                    was.Remove(part.Key);
                }
                foreach (var gone in was.Keys) named.Add(gone + " (gone)");
                return named.Count > 0
                    ? "the fields, simulated methods or commands of " + string.Join(", ", named)
                    : "a type its simulated classes hold";
            }
            if (now.shape == null || now.shape != then.shape) return "a component, singleton, struct, enum, event, input or command it declares";
            return null;
        }

        static Dictionary<string, string> Parts(string told)
        {
            var parts = new Dictionary<string, string>();
            var matches = identity.Matches(told);
            var end = told.IndexOf("\"shapes\"", StringComparison.Ordinal);
            if (end < 0) end = told.Length;
            for (var i = 0; i < matches.Count; i++)
            {
                var from = matches[i].Index;
                var to = i + 1 < matches.Count ? matches[i + 1].Index : end;
                if (to > from) parts[matches[i].Groups["name"].Value] = told.Substring(from, to - from);
            }
            return parts;
        }

        const string WaitsAs = "The match plays on as it was built. Changes to .purr files, prefabs and scenes still go in as they are saved";

        static void Waits(string assembly, string what, bool putBack)
        {
            if (waits.TryGetValue(assembly, out var said) && said == what) return;
            waits[assembly] = what;
            Debug.LogFormat(LogType.Warning, LogOption.NoStacktrace, null, "{0}",
                $"purr: {assembly}'s C# changed in more than the code of its simulated methods ({what}), which waits for Play's end: " +
                "the scripts Unity has loaded were made for the simulated classes as they were, and Unity loads the new ones when Play ends. " +
                (putBack ? $"{WaitsAs}, and {assembly}'s code does again once that change is undone or Play has ended."
                         : "The match plays on as it was built, and the game isn't built again until Play ends."));
            PurrBuild.Notify($"{assembly}'s change waits for Play's end (the Console says why)");
        }

        /// <summary>
        /// Whether the game may be built for the match that plays: false where the C# Unity itself compiled while
        /// playing changed more than the code of its simulated methods, which the loaded scripts weren't made for.
        /// </summary>
        internal static bool Fits()
        {
            var fits = true;
            foreach (var kept in loaded)
            {
                var what = Differs(Read(kept.Key), kept.Value);
                if (what == null) continue;
                Waits(kept.Key, what, false);
                fits = false;
            }
            return fits;
        }

        // Once an editor's frame while the game plays. True while a compile goes on, which the game's build waits for.
        internal static bool Update()
        {
            if (process != null)
            {
                if (process.HasExited || EditorApplication.timeSinceStartup - startedAt > LimitSeconds) Finish();
                return process != null;
            }
            if (pending.Count == 0) return false;
            // Unity compiles the scripts itself while playing where it is set to, and its compile lowers them
            if (PurrBuild.ScriptsWhilePlaying != 1)
            {
                pending.Clear();
                return false;
            }
            // The game's build waits for a script that changed to be lowered: a .purr file saved with it goes in the
            // same build, not one before. Unity's AssetPostprocessor already batches imported files; 50 ms catches
            // back-to-back saves without adding noticeable latency.
            if (EditorApplication.timeSinceStartup - pendingAt < 0.05) return true;
            string next = null;
            foreach (var assembly in pending)
            {
                if (next == null || string.CompareOrdinal(assembly, next) < 0) next = assembly;
            }
            pending.Remove(next);
            Start(next);
            return process != null;
        }

        [Serializable]
        sealed class Graph
        {
            public Node[] Nodes;
        }

        [Serializable]
        sealed class Node
        {
            public string Annotation;
            public string Action;
            public Variable[] Env;
        }

        [Serializable]
        sealed class Variable
        {
            public string Key;
            public string Value;
        }

        static string graphPath;
        static long graphWritten;
        static readonly List<Node> compiles = new List<Node>();

        // What Unity's build graph runs to compile `assembly` for the editor: the newest graph that has it
        static Node Compile(string assembly)
        {
            var bee = Path.Combine(Project, "Library", "Bee");
            if (!Directory.Exists(bee)) return null;
            var graphs = Directory.GetFiles(bee, "*.dag.json");
            Array.Sort(graphs, (a, b) => File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a)));
            var ending = "/" + assembly + ".dll";
            foreach (var graph in graphs)
            {
                var written = File.GetLastWriteTimeUtc(graph).Ticks;
                if (graph != graphPath || written != graphWritten)
                {
                    compiles.Clear();
                    graphPath = graph;
                    graphWritten = written;
                    var read = JsonUtility.FromJson<Graph>(File.ReadAllText(graph));
                    foreach (var node in read?.Nodes ?? Array.Empty<Node>())
                    {
                        if (node.Annotation != null && node.Annotation.StartsWith("Csc ", StringComparison.Ordinal)) compiles.Add(node);
                    }
                }
                foreach (var node in compiles)
                {
                    var output = node.Annotation.Substring(4).Split(' ')[0];
                    if (!output.EndsWith(ending, StringComparison.Ordinal) || string.IsNullOrEmpty(node.Action)) continue;
                    var response = responseFile.Match(node.Action);
                    if (!response.Success) continue;
                    var text = File.Exists(Path.Combine(Project, response.Groups["path"].Value)) ? File.ReadAllText(Path.Combine(Project, response.Groups["path"].Value)) : "";
                    if (text.Contains("-define:UNITY_EDITOR")) return node; // The editor's compile, not a player's
                }
            }
            return null;
        }

        static readonly Regex responseFile = new Regex("\"@(?<path>[^\"]+\\.rsp)\"");

        static void Start(string assembly)
        {
            HasErrors = false;
            if (structural.TryGetValue(assembly, out var moved))
            {
                Waits(assembly, moved + ": Unity's own compile lists an assembly's scripts", true);
                return;
            }
            Node node;
            try
            {
                node = Compile(assembly);
            }
            catch (Exception e)
            {
                Debug.LogFormat(LogType.Warning, LogOption.NoStacktrace, null, "{0}",
                    $"purr: {assembly}'s C# isn't lowered while the game plays, as Unity's build graph (Library/Bee) couldn't be read ({e.Message}): its change goes in when Play ends");
                return;
            }
            if (node == null)
            {
                Debug.LogFormat(LogType.Warning, LogOption.NoStacktrace, null, "{0}",
                    $"purr: {assembly}'s C# isn't lowered while the game plays, as Unity's build graph (Library/Bee) has no compile of it: its change goes in when Play ends");
                return;
            }
            var action = node.Action.Trim();
            var response = responseFile.Match(action);
            var from = Path.Combine(Project, response.Groups["path"].Value);
            var live = Path.Combine(Project, "Library", "Purr", "live");
            Directory.CreateDirectory(live);
            // The same compile, its DLL written where nothing loads it, with no PDB emitted
            var text = new StringBuilder();
            var listed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var line in File.ReadAllLines(from))
            {
                if (line.StartsWith("-refout:", StringComparison.Ordinal)
                    || line.StartsWith("-pdb:", StringComparison.Ordinal)
                    || line.StartsWith("-debug:", StringComparison.Ordinal)
                    || line == "-debug" || line == "-debug+") continue;
                if (line.StartsWith("-out:", StringComparison.Ordinal)) text.Append($"-out:\"Library/Purr/live/{assembly}.dll\"\n");
                else text.Append(line).Append('\n');
                if (line.Length > 2 && line[0] == '"') listed.Add(line.Trim('"').Replace('\\', '/'));
            }
            text.Append("-debug-\n");
            // A script Unity's compile hasn't listed yet is in none of this: it waits for Unity's own
            if (scripts.TryGetValue(assembly, out var changed))
            {
                foreach (var script in changed)
                {
                    if (listed.Contains(script)) continue;
                    structural[assembly] = $"{script} is new";
                    Waits(assembly, structural[assembly] + ": Unity's own compile lists an assembly's scripts", true);
                    return;
                }
            }
            File.WriteAllText(Path.Combine(live, assembly + ".rsp"), text.ToString());
            // Keep Roslyn's compiler server (VBCSCompiler) warm across edits so a 1-script edit takes ~80 ms instead
            // of cold-starting .NET + JITing Roslyn and the analyzer (~1 s). Keyed to this editor version so two Unity
            // versions never collide on one pipe.
            var sharedFlag = action.IndexOf("-shared", StringComparison.OrdinalIgnoreCase) >= 0 || action.IndexOf("/shared", StringComparison.OrdinalIgnoreCase) >= 0
                ? ""
                : $"-shared:purr-live-{Hash128.Compute(Application.unityVersion + "|" + action.Substring(0, response.Index)).ToString().Substring(0, 12)} ";
            action = action.Remove(response.Index, response.Length).Insert(response.Index, $"{sharedFlag}\"@Library/Purr/live/{assembly}.rsp\"");
            // "program" its arguments
            string program, arguments;
            if (action.StartsWith("\"", StringComparison.Ordinal))
            {
                var end = action.IndexOf('"', 1);
                program = action.Substring(1, end - 1);
                arguments = action.Substring(end + 1).TrimStart();
            }
            else
            {
                var end = action.IndexOf(' ');
                program = end < 0 ? action : action.Substring(0, end);
                arguments = end < 0 ? "" : action.Substring(end + 1);
            }
            var start = new ProcessStartInfo
            {
                FileName = program,
                Arguments = arguments,
                WorkingDirectory = Project,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            foreach (var variable in node.Env ?? Array.Empty<Variable>())
            {
                if (!string.IsNullOrEmpty(variable.Key)) start.EnvironmentVariables[variable.Key] = variable.Value ?? "";
            }
            while (heard.TryDequeue(out _))
            {
            }
            before = Read(assembly);
            try
            {
                var started = new Process { StartInfo = start };
                var into = heard;
                started.OutputDataReceived += (_, e) => { if (e.Data != null) into.Enqueue(e.Data); };
                started.ErrorDataReceived += (_, e) => { if (e.Data != null) into.Enqueue(e.Data); };
                started.Start();
                started.BeginOutputReadLine();
                started.BeginErrorReadLine();
                process = started;
            }
            catch (Exception e)
            {
                Debug.LogFormat(LogType.Warning, LogOption.NoStacktrace, null, "{0}",
                    $"purr: {assembly}'s C# isn't lowered while the game plays, as Unity's compiler couldn't be started ({program}: {e.Message}): its change goes in when Play ends");
                return;
            }
            compiling = assembly;
            startedAt = EditorApplication.timeSinceStartup;
            task = Progress.Start(TaskName, $"Lowering {assembly} for the match that plays", Progress.Options.Indefinite);
        }

        static readonly Regex said = new Regex(@"^(?<file>.+?)\((?<line>\d+),(?<column>\d+)\): (?<kind>error|warning) (?<text>.*)$");

        static void Finish()
        {
            var assembly = compiling;
            var texts = new List<string>();
            int code;
            try
            {
                if (process.HasExited)
                {
                    process.WaitForExit(); // ...and for the last of what it said
                    code = process.ExitCode;
                }
                else
                {
                    process.Kill();
                    code = 1;
                    texts.Add($"error: Unity's compiler took longer than {LimitSeconds} seconds for {assembly} and was ended");
                }
            }
            catch (Exception e)
            {
                code = 1;
                texts.Add("error: Unity's compiler ended unexpectedly: " + e.Message);
            }
            process.Dispose();
            process = null;
            compiling = null;
            Compiles++;
            LastSeconds = EditorApplication.timeSinceStartup - startedAt;
            while (heard.TryDequeue(out var line)) texts.Add(line);
            if (task >= 0 && Progress.Exists(task))
            {
                Progress.Finish(task);
                Progress.Remove(task);
            }
            task = -1;
            PurrBuild.RemoveLocated(ConsoleIdentifier);
            errors.Clear();
            var now = Read(assembly);
            if (code != 0)
            {
                // The C#'s own errors, or the lowering's: each at its file and line, as Unity's compile says them
                // when Play ends. The lowering writes nothing of an assembly with errors, so the game is as it was.
                HasErrors = true;
                var any = false;
                foreach (var text in texts)
                {
                    var match = said.Match(text);
                    if (match.Success && match.Groups["kind"].Value != "error") continue;
                    if (!match.Success && !text.Contains("error")) continue;
                    any = true;
                    var message = "purr: " + (match.Success ? match.Groups["text"].Value : text);
                    var file = match.Success ? match.Groups["file"].Value.Replace('\\', '/') : "";
                    int.TryParse(match.Groups["line"].Value, out var atLine);
                    int.TryParse(match.Groups["column"].Value, out var atColumn);
                    errors.Add(new PurrMessage { text = message, error = true, file = file, line = atLine, column = atColumn });
                    if (!PurrBuild.LogLocated(message, file, atLine, atColumn, true, ConsoleIdentifier))
                    {
                        Debug.LogFormat(LogType.Error, LogOption.NoStacktrace, AssetDatabase.LoadMainAssetAtPath(file), "{0}",
                            match.Success ? $"{file}({atLine},{atColumn}): {message}" : message);
                    }
                }
                if (!any)
                {
                    Debug.LogFormat(LogType.Error, LogOption.NoStacktrace, null, "{0}",
                        $"purr: Unity's compiler ended with {code} for {assembly}" + (texts.Count > 0 ? ", having said:\n" + string.Join("\n", texts) : " and said nothing"));
                }
                PutBack(assembly, before); // Whatever it wrote before it failed
                Debug.LogFormat(LogType.Warning, LogOption.NoStacktrace, null, "{0}",
                    $"purr: {assembly}'s C# has errors, so the match plays on as it was built: fix what is said above and save, and the change goes in");
                PurrBuild.Notify($"{assembly} has errors: the match plays on as it was (see the Console)");
                return;
            }
            var what = Differs(now, loaded[assembly]);
            if (what != null)
            {
                PutBack(assembly, before);
                Waits(assembly, what, true);
                return;
            }
            // Its simulated classes are as the loaded scripts were made for again: its code goes in as it changes
            waits.Remove(assembly);
            // The code of its simulated methods alone: the editor's build takes it from here
            if (lowered.Add(assembly) && lowered.Count == 1)
            {
                File.WriteAllText(Mark, "Library/Purr/csharp has C# lowered while a match played, outside Unity's own compile: put back when Play ends (PurrLive.cs)");
            }
            PurrBuild.ChangedNow();
        }

        // Play ends: what waits is Unity's to compile and load now
        internal static void End()
        {
            if (process != null)
            {
                try
                {
                    if (!process.HasExited) process.Kill();
                }
                catch (Exception)
                {
                    // It ended meanwhile
                }
                process.Dispose();
                process = null;
                if (before != null && compiling != null) PutBack(compiling, before);
            }
            if (task >= 0 && Progress.Exists(task)) Progress.Remove(task);
            task = -1;
            compiling = null;
            before = null;
            HasErrors = false;
            // What was lowered here goes with the Play it was for: the files are Unity's last compile's again, and
            // Unity's compile of what changed, which starts now, lowers it itself
            if (lowered.Count > 0)
            {
                foreach (var assembly in lowered)
                {
                    if (loaded.TryGetValue(assembly, out var was)) PutBack(assembly, was);
                }
                lowered.Clear();
                File.Delete(Mark);
            }
            pending.Clear();
            waits.Clear();
            structural.Clear();
            scripts.Clear();
            errors.Clear();
            loaded.Clear();
            PurrBuild.RemoveLocated(ConsoleIdentifier);
        }
    }
}
