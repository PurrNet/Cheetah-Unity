using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using PurrNet.Simulation.Unity;

namespace PurrNet.Simulation.Editor
{
    // Where a name of the schedule is written: its file by its path in the project (Assets/... for the game's own,
    // Library/Purr/... for what the build wrote of the prefabs and scenes), and its line and column there, 0 for none
    public struct PurrPlace
    {
        public string file;
        public int line, column;

        public bool Known => !string.IsNullOrEmpty(file);

        public override string ToString()
        {
            return line > 0 ? $"{file}:{line}" : file ?? "";
        }
    }

    // A piece of one line of the schedule: its text, and for a name written somewhere, where a click on it goes.
    // `tip`: what the piece says when pointed at, where that is more than its place (a hint's own words).
    public struct PurrSpan
    {
        public string text;
        public PurrPlace place;
        public string tip;
    }

    // Where the lines of an assembly's lowered Purr came from, as the lowering wrote it beside the Purr
    // (<assembly>.purr.map, a line each: the Purr line, the C# file, its line and its column), read once
    sealed class PurrLineMap
    {
        int[] at, line, column;
        string[] path;

        // The map in `file`, or null where there is none
        public static PurrLineMap Read(string file)
        {
            if (!File.Exists(file)) return null;
            var entries = new List<(int at, string path, int line, int column)>();
            foreach (var entry in File.ReadAllLines(file))
            {
                var parts = entry.Split('\t');
                if (parts.Length != 4 || !int.TryParse(parts[0], out var purrLine)) continue;
                int.TryParse(parts[2], out var fromLine);
                int.TryParse(parts[3], out var fromColumn);
                entries.Add((purrLine, parts[1], fromLine, fromColumn));
            }
            // By Purr line, and those of one line in the file's order (OrderBy keeps it)
            var sorted = entries.OrderBy(e => e.at).ToArray();
            return new PurrLineMap
            {
                at = sorted.Select(e => e.at).ToArray(),
                path = sorted.Select(e => e.path).ToArray(),
                line = sorted.Select(e => e.line).ToArray(),
                column = sorted.Select(e => e.column).ToArray(),
            };
        }

        // The C# a line of the Purr came from: its own entry (the last, of several), or the nearest before it. None
        // where that entry has no file, the map's mark of where the game's own code ends: what follows, the
        // declarations the lowering writes itself (a helper of Unity's, `UnityFindNamedFar`), no C# wrote, and the
        // entry before it is another declaration's
        public bool Find(int purrLine, out string from, out int fromLine, out int fromColumn)
        {
            from = null;
            fromLine = fromColumn = 0;
            int low = 0, high = at.Length; // The first entry past the line
            while (low < high)
            {
                var middle = (low + high) / 2;
                if (at[middle] <= purrLine) low = middle + 1;
                else high = middle;
            }
            if (low == 0 || path[low - 1].Length == 0) return false;
            from = path[low - 1];
            fromLine = line[low - 1];
            fromColumn = column[low - 1];
            return true;
        }
    }

    // The game's schedule as purr says it (`purr schedule`): the systems a tick runs, each one's stage, what it reads
    // and writes, which it waits for and why, which it runs alongside, and each event's handlers. The text is purr's
    // own, with one change: what was lowered from C# is named as the C# has it (Class.Method, a class by its own
    // name), by what the lowering wrote of each assembly (Library/Purr/csharp/<assembly>.identities.json). A name
    // written in the project has its place: the C# line of a method or a class, a .purr file's own line, by the
    // outline the last build wrote (Library/Purr/outline.json) and the lowering's line maps. A place purr itself
    // says, "(game.purr:28)", has it too, and one in lowered Purr is said as the C# line that wrote it. A method
    // other code calls or starts (a coroutine) is named so too, found by its class's name; and a loop purr lists by
    // its code and a line with no file ("Name, line 28: ... (line 28)": in C#, a loop over what FindObjectsByType
    // finds) has those lines said as places in that code's file. The rest is purr's words. The text is
    // read from the file the last build left of it (Library/Purr/schedule.txt), and nothing is started. Where there
    // is none (the game didn't build) purr is asked while the editor goes on (Start, then Poll), which is how a
    // window shows it, or waited for (Now): it checks the game, says what is wrong and writes nothing.
    // notes/unity.md, The schedule in a window.
    public static class PurrSchedule
    {
        // From the project's folder, as the build runs purr: what it says names the project's files as Unity does
        const string Arguments = "schedule Assets --assets Assets";

        // purr checks the game here and builds nothing: one that takes longer hangs, and is ended
        const int LimitSeconds = 120;

        static Process process;
        static ConcurrentQueue<string> said, complained; // What the run going on has printed, and its errors
        static double startedAt;
        static string shown = ""; // What the lines are of (Stamp)
        static PurrSpan[][] lines = Array.Empty<PurrSpan[]>();

        /// <summary>Whether purr is being asked for the schedule now.</summary>
        public static bool Running => process != null;

        /// <summary>Whether purr failed to give a schedule. The lines then hold its error.</summary>
        public static bool Failed { get; private set; }

        /// <summary>When the schedule was loaded, or that there is none.</summary>
        public static string State { get; private set; } = "not asked for yet";

        /// <summary>The schedule's text, with C# names.</summary>
        public static string Text { get; private set; } = "";

        /// <summary>The schedule's lines, split into plain text and names that link to code.</summary>
        public static IReadOnlyList<PurrSpan[]> Lines => lines;

        /// <summary>
        /// The view lines of simulated classes, which are not part of any tick. Empty if there are none.
        /// </summary>
        public static IReadOnlyList<PurrSpan[]> ShownLines => shownLines;

        /// <summary>Everything the window shows: the schedule, then the view lines.</summary>
        public static IReadOnlyList<PurrSpan[]> All => all;

        /// <summary>The text that the window's Copy button copies.</summary>
        public static string AllText => shownLines.Length == 0 ? Text
            : Text + "\n\n" + string.Join("\n", shownLines.Select(line => string.Concat(line.Select(span => span.text))));

        static PurrSpan[][] shownLines = Array.Empty<PurrSpan[]>(), all = Array.Empty<PurrSpan[]>();

        /// <summary>Whether the game was built after the schedule was loaded, and nothing is running now.</summary>
        public static bool Outdated => process == null && !PurrBuild.Building && shown != Stamp();

        // What a schedule is of: the build it follows, by the editor's count of them and by when the outline was
        // written (a build made by hand, with purr in a terminal, writes it too)
        static string Stamp()
        {
            var outline = Path.Combine(PurrLibrary.BuildFolder, "outline.json");
            return PurrBuild.Builds + "|" + (File.Exists(outline) ? File.GetLastWriteTimeUtc(outline).Ticks : 0);
        }

        /// <summary>Whether the schedule was read from the last build.</summary>
        public static bool FromBuild { get; private set; }

        // The schedule's text as the last build left it (purr unity writes schedule.txt beside its outline: what
        // `purr schedule` prints of the game it built). A build that failed leaves none, nor does a purr from before
        // it wrote one.
        static bool Read()
        {
            string[] text;
            try
            {
                var written = Path.Combine(PurrLibrary.BuildFolder, "schedule.txt");
                if (!File.Exists(written)) return false;
                text = File.ReadAllLines(written);
            }
            catch (Exception)
            {
                return false; // Being written, or gone since: purr is asked
            }
            Took(0, new List<string>(text), new List<string>());
            FromBuild = true;
            State += ", from the last build";
            return true;
        }

        /// <summary>
        /// Loads the last build's schedule, or asks purr for it in the background (see <see cref="Poll"/>). Returns
        /// false if it can't, with the reason in the lines.
        /// </summary>
        public static bool Start()
        {
            if (process != null) return true;
            shown = Stamp();
            if (Read()) return true;
            FromBuild = false;
            var purr = PurrSettings.Find(out var where);
            if (purr == null)
            {
                Took(1, new List<string>(), new List<string> { where });
                return false;
            }
            var start = new ProcessStartInfo
            {
                FileName = purr,
                Arguments = Arguments,
                WorkingDirectory = PurrSettings.ProjectFolder,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            start.EnvironmentVariables["PURR_NO_UPDATE_CHECK"] = "1"; // The project's purr is the one it names
            // This run's own, so a line an ended run still had to say is none of this one's
            var text = said = new ConcurrentQueue<string>();
            var errors = complained = new ConcurrentQueue<string>();
            try
            {
                var started = new Process { StartInfo = start };
                started.OutputDataReceived += (_, e) => { if (e.Data != null) text.Enqueue(e.Data); };
                started.ErrorDataReceived += (_, e) => { if (e.Data != null) errors.Enqueue(e.Data); };
                started.Start();
                started.StandardInput.Close();
                started.BeginOutputReadLine();
                started.BeginErrorReadLine();
                process = started;
            }
            catch (Exception e)
            {
                Took(1, new List<string>(), new List<string> { $"can't start {purr} ({where}): {e.Message}" });
                return false;
            }
            startedAt = EditorApplication.timeSinceStartup;
            return true;
        }

        /// <summary>Returns true once the schedule asked for with <see cref="Start"/> has arrived.</summary>
        public static bool Poll()
        {
            if (process == null) return false;
            if (!process.HasExited && EditorApplication.timeSinceStartup - startedAt < LimitSeconds) return false;
            End(!process.HasExited);
            return true;
        }

        /// <summary>Loads the schedule and waits for it. Returns false if there is none.</summary>
        public static bool Now()
        {
            if (!Start()) return false;
            if (process == null) return !Failed; // The build's own text, read already
            var left = LimitSeconds - (EditorApplication.timeSinceStartup - startedAt);
            bool ended;
            try
            {
                ended = process.WaitForExit((int)(Math.Max(1, left) * 1000));
            }
            catch (Exception)
            {
                ended = false;
            }
            End(!ended);
            return !Failed;
        }

        // The run going on has ended, or (`late`) is ended here
        static void End(bool late)
        {
            var code = 1;
            var errors = new List<string>();
            try
            {
                if (late)
                {
                    process.Kill();
                    errors.Add($"purr was stopped after {LimitSeconds} seconds. Run `purr {Arguments}` in the project folder to see where it hangs");
                }
                else
                {
                    process.WaitForExit(); // ...for the last of what it said
                    code = process.ExitCode;
                }
            }
            catch (Exception e)
            {
                code = 1;
                errors.Add("purr ended unexpectedly: " + e.Message);
            }
            process.Dispose();
            process = null;
            var text = new List<string>();
            while (said.TryDequeue(out var line)) text.Add(line);
            while (complained.TryDequeue(out var line)) errors.Add(line);
            Took(code, text, errors);
        }

        // purr ended with `code`, having printed `text` and said `errors`
        static void Took(int code, List<string> text, List<string> errors)
        {
            Failed = code != 0;
            if (Failed)
            {
                // What it said instead: a game's errors are in the Console too, at their lines
                errors.AddRange(text);
                lines = errors.Select(line => new[] { new PurrSpan { text = line } }).ToArray();
                shownLines = Array.Empty<PurrSpan[]>();
                all = lines;
                Text = string.Join("\n", errors);
                State = "no schedule, see the errors";
                return;
            }
            var known = new Known();
            var made = text.Select(line => known.Spans(line)).ToArray();
            Text = string.Join("\n", made.Select(line => string.Concat(line.Select(span => span.text))));
            // The window's own, after purr's text and no part of it: a mark on each method this schedule keeps on
            // one thread for a line of the game's C# that a hint is about, linked to that line (PurrHints)
            PurrHints.Mark(made, text);
            lines = made;
            // ...and under them the lines of the game's classes that only show, which no tick runs
            shownLines = known.Shown();
            all = shownLines.Length == 0 ? lines : lines.Concat(new[] { Array.Empty<PurrSpan>() }).Concat(shownLines).ToArray();
            State = $"as of {DateTime.Now:HH:mm:ss}";
        }

        // Lines as purr says them, in pieces: names as the C# has them, each with its place
        internal static PurrSpan[][] Made(IEnumerable<string> text)
        {
            var known = new Known();
            return text.Select(line => known.Spans(line)).ToArray();
        }

#pragma warning disable 0649 // Read from files, by JsonUtility
        [Serializable]
        sealed class Outline
        {
            public Declared[] declarations;
        }

        // A declaration of the game: a system, a command, a handler, a component, an event, a function ("kind")
        [Serializable]
        sealed class Declared
        {
            public string kind, name, file;
            public int line, column;
        }

        [Serializable]
        sealed class Facts
        {
            public Identity[] identities, classes; // ...and the classes that are none, with code the simulation runs
        }

        // A simulated class: its component's name in Purr, its own in C#, and where it is written
        [Serializable]
        sealed class Identity
        {
            public string name, @class, file;
            public int line;
            public Method[] methods, commands;
            public ShownLine[] shown;
        }

        // A run of lines of a simulated class that only shows (notes/csharp-front-end.md, Shown lines): the method
        // it is written in, its first line and how many they are, whether it is shown once or kept true, and what
        // it is handed, reads from the object, or follows
        [Serializable]
        sealed class ShownLine
        {
            public string timing, method;
            public int line, lines;
            public Handed[] values;
            public string[] reads, follows;
        }

        [Serializable]
        sealed class Handed
        {
            public string name, type;
        }

        // A method of a simulated class that is a system, a handler or a command: its name in Purr and in C#
        [Serializable]
        sealed class Method
        {
            public string purr, method;
            public string file; // Where it isn't the class's
            public int line; // Where the lowering says so; where it doesn't, a command's is found by the line map, then by its name
        }
#pragma warning restore 0649

        static T Read<T>(string file) where T : class
        {
            try
            {
                return JsonUtility.FromJson<T>(File.ReadAllText(file));
            }
            catch (Exception)
            {
                return null; // Being written, or not what this package's purr writes: its names go without places
            }
        }

        // What purr's text names, read once for a schedule: the names the C# writes otherwise, where each name of
        // the game is written, and the game's files by the names purr says places with
        sealed class Known
        {
            readonly Dictionary<string, string> names = new Dictionary<string, string>();      // By purr's name
            readonly Dictionary<string, PurrPlace> places = new Dictionary<string, PurrPlace>(); // By purr's name
            readonly Dictionary<string, string> files = new Dictionary<string, string>();       // By file name: null for two of one name
            readonly Dictionary<string, PurrLineMap> maps = new Dictionary<string, PurrLineMap>();
            readonly List<(Identity of, ShownLine line)> shownOnes = new List<(Identity, ShownLine)>();
            readonly string project = PurrSettings.ProjectFolder.Replace('\\', '/').TrimEnd('/') + "/";
            // By purr's name: the file a declaration is written in, as the outline says it (lowered Purr for what
            // came from C#). A loop purr lists is said by its code's name and a line of that file (Spans)
            readonly Dictionary<string, string> writtenIn = new Dictionary<string, string>();

            public Known()
            {
                // The outline of the last build: every declaration of the game with its file and line
                var outline = Path.Combine(PurrLibrary.BuildFolder, "outline.json");
                var declarations = File.Exists(outline) ? Read<Outline>(outline)?.declarations : null;
                var functions = new List<string>();
                foreach (var declared in declarations ?? Array.Empty<Declared>())
                {
                    if (string.IsNullOrEmpty(declared.name) || string.IsNullOrEmpty(declared.file)) continue;
                    Has(declared.file);
                    if (writtenIn.ContainsKey(declared.name)) continue;
                    writtenIn[declared.name] = declared.file;
                    // One the lowering wrote itself is in no file of the game's: its name is text
                    var place = Place(declared.file, declared.line, declared.column);
                    if (place.Known) places[declared.name] = place;
                    if (declared.kind == "function") functions.Add(declared.name);
                }
                // What the lowering wrote of each assembly's simulated classes, as Unity compiled it
                var folder = Path.Combine(PurrSettings.ProjectFolder, PurrCSharp.Folder);
                if (!Directory.Exists(folder)) return;
                var written = Directory.GetFiles(folder);
                Array.Sort(written, StringComparer.Ordinal);
                var classes = new List<Identity>();
                var methods = new List<string>(); // By purr's names: the classes' methods that are named as the C# has them
                foreach (var file in written)
                {
                    if (file.EndsWith(".purr", StringComparison.Ordinal)) Has(file);
                    if (!file.EndsWith(".identities.json", StringComparison.Ordinal)) continue;
                    var facts = Read<Facts>(file);
                    foreach (var identity in (facts?.identities ?? Array.Empty<Identity>()).Concat(facts?.classes ?? Array.Empty<Identity>()))
                    {
                        if (string.IsNullOrEmpty(identity.name) || string.IsNullOrEmpty(identity.@class)) continue;
                        identity.@class = identity.@class.Replace('+', '.'); // A class in another, as C# writes it
                        classes.Add(identity);
                        if (identity.name != identity.@class) names[identity.name] = identity.@class;
                        var located = !string.IsNullOrEmpty(identity.file);
                        if (located && !places.ContainsKey(identity.name)) places[identity.name] = Place(identity.file, identity.line, 0);
                        foreach (var line in identity.shown ?? Array.Empty<ShownLine>())
                        {
                            if (!string.IsNullOrEmpty(line.method) && (line.timing == "once" || line.timing == "kept")) shownOnes.Add((identity, line));
                        }
                        foreach (var method in (identity.methods ?? Array.Empty<Method>()).Concat(identity.commands ?? Array.Empty<Method>()))
                        {
                            if (string.IsNullOrEmpty(method.purr) || string.IsNullOrEmpty(method.method)) continue;
                            names[method.purr] = identity.@class + "." + method.method;
                            methods.Add(method.purr);
                            // The method's own line, where the lowering says it (a command's too, since it says
                            // one), at its name's column where that line has the name. Where it says none the
                            // place is the outline's, which the map takes to the method's first attribute
                            // ([Command], a line or more above it): the method is looked for from there
                            if (located && method.line > 0) places[method.purr] = Written(Place(string.IsNullOrEmpty(method.file) ? identity.file : method.file, method.line, 0), method.method, 1);
                            else if (places.TryGetValue(method.purr, out var mapped)) places[method.purr] = Written(mapped, method.method);
                        }
                    }
                }
                // A method of a simulated class that other code calls or starts (a coroutine, a method a [Simulate]
                // method calls) is a function in Purr, <its class's name there>_<its own>, and the lowering's facts
                // list only the methods the simulation runs. It is its class's method where the C# at its place
                // writes that name: of two classes whose names both begin it, the longer is asked first.
                classes.Sort((a, b) => b.name.Length.CompareTo(a.name.Length));
                foreach (var function in functions)
                {
                    if (names.ContainsKey(function)) continue;
                    foreach (var identity in classes)
                    {
                        var length = identity.name.Length;
                        if (function.Length < length + 2 || function[length] != '_' || !function.StartsWith(identity.name, StringComparison.Ordinal)) continue;
                        var method = function.Substring(length + 1);
                        if (!Find(places[function], method, MethodWithin, out var at)) continue;
                        names[function] = identity.@class + "." + method;
                        places[function] = at;
                        methods.Add(function);
                        break;
                    }
                }
                // purr says a method by its own name alone where it says who hands a loop its rows ("'Timer_OnTick'
                // does"): the same method, where the game has one of that name and declares nothing else by it
                var alone = new Dictionary<string, string>();
                foreach (var purr in methods)
                {
                    var dot = purr.LastIndexOf('.');
                    if (dot < 0) continue;
                    var last = purr.Substring(dot + 1);
                    alone[last] = alone.TryGetValue(last, out var other) && other != purr ? null : purr;
                }
                foreach (var pair in alone)
                {
                    if (pair.Value == null || names.ContainsKey(pair.Key) || places.ContainsKey(pair.Key)) continue;
                    names[pair.Key] = names[pair.Value];
                    if (places.TryGetValue(pair.Value, out var place)) places[pair.Key] = place;
                }
            }

            // The shown lines, as the window lists them under the schedule: what the two timings mean, then each
            // method that has some, by its class, and each run of lines in the order written, as a link to its line
            public PurrSpan[][] Shown()
            {
                var listed = new List<PurrSpan[]>();
                if (shownOnes.Count == 0) return listed.ToArray();
                PurrSpan[] Plain(string text) => new[] { new PurrSpan { text = text } };
                listed.Add(Plain("Views and raises: plain C# that runs on each machine showing the object, outside the simulation."));
                listed.Add(Plain("  shown once: plays in the frame after its tick, even if that tick was a wrong prediction"));
                listed.Add(Plain("  kept true:  runs when the object first shows, and each frame a field it reads has changed"));
                string method = null;
                foreach (var (of, line) in shownOnes.OrderBy(one => one.of.@class, StringComparer.Ordinal).ThenBy(one => one.line.method, StringComparer.Ordinal)
                    .ThenBy(one => one.line.line))
                {
                    var named = of.@class + "." + line.method;
                    if (named != method)
                    {
                        method = named;
                        listed.Add(Plain("  " + named));
                    }
                    string says;
                    if (line.timing == "kept")
                    {
                        says = "kept true, follows " + string.Join(", ", line.follows ?? Array.Empty<string>());
                    }
                    else
                    {
                        var handed = (line.values ?? Array.Empty<Handed>()).Select(value => value.name).ToArray();
                        says = "shown once" + (line.lines > 1 ? $", {line.lines} lines" : "") + (handed.Length > 0 ? ", takes " + string.Join(", ", handed) : "");
                        if (line.reads != null && line.reads.Length > 0) says += ", reads " + string.Join(", ", line.reads) + " from the object";
                    }
                    var located = !string.IsNullOrEmpty(of.file) && line.line > 0;
                    var place = located ? Place(of.file, line.line, 0) : default;
                    var where = located ? $"{Path.GetFileName(place.file)}:{place.line}" : "line " + line.line;
                    listed.Add(new[]
                    {
                        new PurrSpan { text = "    " },
                        new PurrSpan { text = where, place = place },
                        new PurrSpan { text = "  " + says },
                    });
                }
                return listed.ToArray();
            }

            // Where a method is written, from a place at or above it in its C# file (an attribute of its own): the
            // first of the next `within` lines that says its name before its parameters (1: that line alone, for
            // its column). The place itself where none does.
            PurrPlace Written(PurrPlace from, string method, int within = MethodWithin)
            {
                return Find(from, method, within, out var at) ? at : from;
            }

            // ...and whether one does: `at` is then that line, at the name's column
            bool Find(PurrPlace from, string method, int within, out PurrPlace at)
            {
                at = from;
                if (from.line <= 0 || from.file == null || !from.file.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)) return false;
                if (!sources.TryGetValue(from.file, out var lines))
                {
                    try
                    {
                        lines = File.ReadAllLines(Full(from.file));
                    }
                    catch (Exception)
                    {
                        lines = null; // Gone or being written: the attribute's line it is
                    }
                    sources[from.file] = lines;
                }
                if (lines == null) return false;
                var name = new Regex(@"(?<![A-Za-z0-9_])" + Regex.Escape(method) + @"\s*[(<]");
                for (var i = from.line - 1; i < lines.Length && i < from.line - 1 + within; i++)
                {
                    var found = name.Match(lines[i]);
                    if (!found.Success) continue;
                    at = new PurrPlace { file = from.file, line = i + 1, column = found.Index + 1 };
                    return true;
                }
                return false;
            }

            // How many lines below its first attribute a method is looked for: its other attributes and a comment
            const int MethodWithin = 24;
            readonly Dictionary<string, string[]> sources = new Dictionary<string, string[]>(); // A C# file's lines, read once

            // The game has this file: kept for the places purr says by a file's name alone
            void Has(string file)
            {
                var path = file.Replace('\\', '/');
                var named = path.Substring(path.LastIndexOf('/') + 1);
                if (!files.TryGetValue(named, out var known)) files[named] = path;
                else if (known != null && !string.Equals(Full(known), Full(path), StringComparison.OrdinalIgnoreCase)) files[named] = null;
            }

            string Full(string path)
            {
                return Path.IsPathRooted(path) ? path : project + path;
            }

            // A place by the project's path. One in lowered Purr (Library/Purr/csharp/<assembly>.purr) is the C#
            // that wrote it, by the lowering's map; one in a declaration the lowering wrote itself (a helper of
            // Unity's), past the map's mark of where the game's code ends, is none, and is said as purr says it.
            PurrPlace Place(string file, int line, int column)
            {
                var path = file.Replace('\\', '/');
                var full = Full(path);
                if (Lowered(path))
                {
                    if (!maps.TryGetValue(full, out var map)) maps[full] = map = PurrLineMap.Read(full + ".map");
                    if (map != null)
                    {
                        if (!map.Find(line, out var from, out var fromLine, out var fromColumn)) return default;
                        full = Full(from.Replace('\\', '/'));
                        line = fromLine;
                        column = fromColumn;
                    }
                }
                if (full.StartsWith(project, StringComparison.OrdinalIgnoreCase)) full = full.Substring(project.Length);
                return new PurrPlace { file = full, line = line, column = column };
            }

            static bool Lowered(string path)
            {
                return path.Contains(PurrCSharp.Folder + "/") && path.EndsWith(".purr", StringComparison.Ordinal);
            }

            // What purr's text has that the window makes something of: a place, as purr says one, "(game.purr:28)";
            // a line with no file, as purr says where a loop it lists is, "Name, line 28: ... (line 28)"; and a
            // name, identifiers with dots between
            static readonly Regex piece = new Regex(
                @"\((?<file>[^\s()/\\:]+\.purr):(?<line>\d+)\)|(?<=, )line (?<at>\d+)(?=: )|\(line (?<in>\d+)\)|[A-Za-z_][A-Za-z0-9_]*(\.[A-Za-z_][A-Za-z0-9_]*)*");

            // A line of purr's in pieces. Each name the game declares is a piece of its own with its place, named as
            // the C# has it. Each place purr says is a piece with that place: one in lowered Purr is said, and is,
            // the C# line that wrote it. A line that begins with a name the game declares is of that code (a loop
            // purr lists: a parallel one, an indexed one, a plain one over a query's rows), and the lines it says
            // with no file are of the file that code is written in: each is said as its place, "Timer.cs:41".
            public PurrSpan[] Spans(string line)
            {
                var spans = new List<PurrSpan>();
                var plain = new StringBuilder();
                var from = 0;
                string of = null; // The file of the code the line begins with
                var begun = false;
                foreach (Match match in piece.Matches(line))
                {
                    string shown;
                    PurrPlace place;
                    var placed = true;
                    if (match.Groups["file"].Success)
                    {
                        // A file's name alone: nothing is made of one the game has two of, or none
                        if (!files.TryGetValue(match.Groups["file"].Value, out var file) || file == null) continue;
                        place = Place(file, int.Parse(match.Groups["line"].Value), 0);
                        placed = place.Known;
                        shown = placed && Lowered(file) && !Lowered(place.file) ? $"({Path.GetFileName(place.file)}:{place.line})" : match.Value;
                    }
                    else if (match.Groups["at"].Success || match.Groups["in"].Success)
                    {
                        if (of == null) continue;
                        var bare = match.Groups["at"].Success;
                        place = Place(of, int.Parse((bare ? match.Groups["at"] : match.Groups["in"]).Value), 0);
                        placed = place.Known;
                        var said = $"{Path.GetFileName(place.file)}:{place.line}";
                        shown = !placed ? match.Value : bare ? said : "(" + said + ")";
                    }
                    else
                    {
                        if (!begun && string.IsNullOrWhiteSpace(line.Substring(0, match.Index))) writtenIn.TryGetValue(match.Value, out of);
                        begun = true;
                        placed = places.TryGetValue(match.Value, out place);
                        if (!names.TryGetValue(match.Value, out shown))
                        {
                            if (!placed) continue;
                            shown = match.Value;
                        }
                    }
                    plain.Append(line, from, match.Index - from);
                    from = match.Index + match.Length;
                    if (!placed)
                    {
                        plain.Append(shown);
                        continue;
                    }
                    if (plain.Length > 0) spans.Add(new PurrSpan { text = plain.ToString() });
                    plain.Clear();
                    spans.Add(new PurrSpan { text = shown, place = place });
                }
                plain.Append(line, from, line.Length - from);
                if (plain.Length > 0) spans.Add(new PurrSpan { text = plain.ToString() });
                return spans.ToArray();
            }
        }

        /// <summary>The full path of a place's file.</summary>
        public static string FullPath(PurrPlace place)
        {
            return Path.IsPathRooted(place.file) ? place.file : Path.Combine(PurrSettings.ProjectFolder, place.file);
        }

        /// <summary>
        /// Opens a place in the code editor, or selects it in the Project window. Returns false if its file is gone.
        /// </summary>
        public static bool Open(PurrPlace place)
        {
            if (!place.Known) return false;
            var full = FullPath(place);
            if (!File.Exists(full)) return false;
            var asset = Path.IsPathRooted(place.file) ? null : AssetDatabase.LoadMainAssetAtPath(place.file);
            if (asset is MonoScript) return AssetDatabase.OpenAsset(asset, Math.Max(place.line, 1), Math.Max(place.column, 0));
            if (full.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || full.EndsWith(".purr", StringComparison.OrdinalIgnoreCase))
            {
                return UnityEditorInternal.InternalEditorUtility.OpenFileAtLineExternal(full, Math.Max(place.line, 1), Math.Max(place.column, 0));
            }
            if (asset == null) return false;
            Selection.activeObject = asset;
            EditorGUIUtility.PingObject(asset);
            return true;
        }
    }
}
