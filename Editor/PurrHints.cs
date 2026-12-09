using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;
using PurrNet.Simulation.Hints;
using PurrNet.Simulation.Unity;

namespace PurrNet.Simulation.Editor
{
    // A hint of the game's C# that the game's schedule holds: what a line costs (it keeps a method on one thread)
    // and what to write instead, at the C# line, in C#'s words.
    public struct PurrHint
    {
        public string id;          // PCS0900
        public string file;        // The C# file by its path in the project
        public int line, column;   // From 1
        public string[] methods;   // The methods the schedule keeps on one thread for it, as the schedule's text names them
        public int[] scheduleLines; // ...and the line of that text that names each (its `stage` line), from 0
        public string message;

        public override string ToString()
        {
            return $"{file}({line},{column}): hint {id}: {message}";
        }
    }

    // The thread hints of the game's C#, held to the schedule of the game the editor built.
    //
    // The lowering says of a line "this keeps the method on one thread", and for some lines only the whole game
    // decides whether that is so (`transform.position` written by an entity that can be under a parent): the
    // analyzer reports none of those in Unity's compile, and writes them all beside the Purr
    // (Library/Purr/csharp/<assembly>.purr.hints). After each build this holds each of them to the schedule the
    // build wrote (Library/Purr/schedule.txt), by the rule every holder of a schedule goes by (PurrThreadHints.cs),
    // and what holds is shown: in the Console at the C# file, line and column, and as a mark on the method in the
    // Schedule window (PurrSchedule). What the schedule frees is said nowhere.
    //
    // In the Console a hint is a warning of Unity's compiler kind, the one entry that carries a file, a line and a
    // column, opens them on a double click and can be taken away again; it is no error, stops nothing, and is not
    // counted among what a build says needs fixing (PurrBuild.Messages). Each is an entry of its own: put there by
    // the build that first finds it held, left alone by every build that finds it still held at the same place
    // (so a build says nothing new of it, and one the developer cleared stays cleared), and taken away by the build
    // that finds it fixed, freed or moved. A Console set to clear itself as Unity compiles loses them all at each
    // compile, held or not: those are said again after it (CompileBegan). notes/unity/thread-hints.md.
    public static class PurrHints
    {
        const string SaidKey = "PurrNet.Simulation.Hints";            // The hints the Console has entries of, each by its key
        const string MistakesKey = "PurrNet.Simulation.HintMistakes"; // The lowering's mistakes said since the editor opened
        const string ClearedKey = "PurrNet.Simulation.HintsCleared";  // Unity cleared the Console as a compile began, since they were said
        const char Separator = '\u001e';

        static List<PurrHint> held;
        static List<string> contradicted = new List<string>();

        /// <summary>
        /// The hints the schedule of the last build holds, in the hints files' order. Before a build has ended since
        /// the scripts loaded: what the last build's schedule holds of the hints as the last compile wrote them.
        /// </summary>
        public static IReadOnlyList<PurrHint> Held
        {
            get
            {
                if (held == null) held = Against(BuildsSchedule(), Written(), contradicted = new List<string>());
                return held;
            }
        }

        /// <summary>
        /// What the lowering said keeps a method on one thread while the schedule runs it across threads: its
        /// mistakes, each as the Console was told once.
        /// </summary>
        public static IReadOnlyList<string> Contradicted
        {
            get
            {
                _ = Held;
                return contradicted;
            }
        }

        // The schedule's text as the last build left it, or null where it left none (it failed, or was a purr's
        // from before it wrote one)
        static string BuildsSchedule()
        {
            try
            {
                var written = Path.Combine(PurrLibrary.BuildFolder, "schedule.txt");
                return File.Exists(written) ? File.ReadAllText(written) : null;
            }
            catch (Exception)
            {
                return null; // Being written: the build that writes it says its hints as it ends
            }
        }

        // Every hint the last compile wrote, of every assembly, each C# file by its path in the project
        internal static List<ThreadHint> Written()
        {
            var hints = new List<ThreadHint>();
            var folder = Path.Combine(PurrSettings.ProjectFolder, PurrCSharp.Folder);
            if (!Directory.Exists(folder)) return hints;
            var files = Directory.GetFiles(folder, "*.purr.hints");
            Array.Sort(files, StringComparer.Ordinal);
            var project = PurrSettings.ProjectFolder.Replace('\\', '/').TrimEnd('/') + "/";
            foreach (var file in files)
            {
                string text;
                try
                {
                    text = File.ReadAllText(file);
                }
                catch (Exception)
                {
                    continue; // Being written by a compile, whose build reads it again
                }
                foreach (var hint in ThreadHint.Read(text))
                {
                    var read = hint;
                    read.file = read.file.Replace('\\', '/');
                    if (read.file.StartsWith(project, StringComparison.OrdinalIgnoreCase)) read.file = read.file.Substring(project.Length);
                    hints.Add(read);
                }
            }
            return hints;
        }

        // The hints a schedule's text holds, and (into `mistakes`) what the lowering said that it contradicts.
        // With no schedule nothing is held: what the C# alone decides was said by the compile already.
        internal static List<PurrHint> Against(string schedule, List<ThreadHint> hints, List<string> mistakes)
        {
            var holds = new List<PurrHint>();
            var threads = ScheduleThreads.Read(schedule);
            if (threads == null) return holds;
            foreach (var hint in hints)
            {
                List<string> known = new List<string>(), kept = new List<string>();
                var hold = HeldHints.Of(hint.methods, hint.asks ? hint.reason : null, threads, known, kept);
                if (hold == Hold.Contradicted && threads.TryGet(known[0], out var first))
                {
                    mistakes.Add($"{hint.file}({hint.line},{hint.column}): {hint.id} says `{string.Join("`, `", known)}` is kept on one thread, and the schedule says `{known[0]} {first.Text}`");
                }
                // What the C# alone decides the compile reported, and the IDE shows: only what was asked of the
                // schedule is the editor's to say
                if (hold != Hold.Held || !hint.asks) continue;
                holds.Add(new PurrHint
                {
                    id = hint.id, file = hint.file, line = hint.line, column = hint.column, message = hint.message,
                    methods = kept.ToArray(),
                    scheduleLines = kept.Select(method => threads.TryGet(method, out var system) ? system.line : -1).ToArray(),
                });
            }
            return holds;
        }

        // What an entry of the Console is of: the hint and its place, so one that moved is another
        static string Key(PurrHint hint)
        {
            return $"{hint.id}|{hint.file}|{hint.line}|{hint.column}|{string.Join(",", hint.methods)}|{hint.message}";
        }

        static string Key(ThreadHint hint)
        {
            return $"{hint.id}|{hint.file}|{hint.line}|{hint.column}|";
        }

        // An entry's own identifier, by which it alone is taken away: of the key's text, the same in every session,
        // and never one the build's own messages go by (PurrBuild.ConsoleIdentifier, WarningsIdentifier)
        internal static int Identifier(string key)
        {
            unchecked
            {
                var hash = 2166136261u;
                foreach (var letter in key) hash = (hash ^ letter) * 16777619u;
                return (int)(0x50000000u | (hash & 0x0fffffffu));
            }
        }

        static string[] Kept(string key)
        {
            var text = SessionState.GetString(key, "");
            return text.Length == 0 ? Array.Empty<string>() : text.Split(Separator);
        }

        /// <summary>The Console's entries of the hints, each as it was said: for what follows them, and the tests.</summary>
        public static IReadOnlyList<string> Said => Kept(SaidKey).Select(entry => entry.Substring(entry.IndexOf('\n') + 1)).ToArray();

        // The scripts loaded, so a compile may have written the hints again: an entry whose hint is no longer at
        // its place goes now, and not only with the build that follows the compile (a project that builds only
        // before Play would keep it at a line that moved). Nothing is read where nothing was said.
        [InitializeOnLoadMethod]
        static void Loaded()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return;
            CompilationPipeline.compilationStarted += CompileBegan;
            CompilationPipeline.compilationFinished += CompileEnded;
            if (SessionState.GetString(SaidKey, "").Length == 0) return;
            EditorApplication.delayCall += () => Built(false);
        }

        // Unity clears the Console as each compile of its own begins where the Console is set to (its Clear menu's
        // Clear on Recompile, each user's own setting): the entries go with all else there, though their hints hold,
        // and a hint said once would be gone for good at the first compile. The compile's start says so here, after
        // the clear (EditorCompilation.CompileScriptsWithSettings makes both), and what still holds is said again
        // once the compile has ended or the scripts have loaded (Built). Where the Console keeps its entries through
        // a compile nothing is marked, and one the developer cleared stays cleared. (A player's build compiles too,
        // and Unity clears nothing for it.) What the build itself said goes the same way (PurrBuild.CompileBegan).
        internal static void CompileBegan(object compile)
        {
            if (SessionState.GetString(SaidKey, "").Length == 0 || BuildPipeline.isBuildingPlayer || !PurrBuild.ClearsOnRecompile) return;
            SessionState.SetBool(ClearedKey, true);
        }

        // (after Unity's own messages of the compile; where the scripts load first, their load says them: Loaded)
        static void CompileEnded(object compile)
        {
            if (!SessionState.GetBool(ClearedKey, false)) return;
            EditorApplication.delayCall += () =>
            {
                if (SessionState.GetBool(ClearedKey, false)) Built(false);
            };
        }

        // A build ended: with `built`, the game is the one the hints files and the schedule are of, and the hints
        // are held to it again. One that failed left no schedule, and decides nothing: an entry stays while the
        // compile's files still have its hint at its place, so none is left at a line that moved.
        internal static void Built(bool built)
        {
            var written = Written();
            var schedule = built ? BuildsSchedule() : null;
            var entries = new List<string>(); // Each `key \n text`
            if (schedule != null)
            {
                held = Against(schedule, written, contradicted = new List<string>());
                // (an entry's text is made once, when it is first said: making it reads the names the window shows)
                var said = Kept(SaidKey);
                foreach (var hint in held)
                {
                    var key = Key(hint) + "\n";
                    entries.Add(Array.Find(said, entry => entry.StartsWith(key, StringComparison.Ordinal)) ?? key + Text(hint));
                }
                // The IDEs' analysis is handed the same schedule, and holds the same hints to it (PurrIde)
                PurrIde.Built(schedule);
            }
            else
            {
                // (the methods and the message are the key's too, and they are the entry's own as it was said)
                var still = new HashSet<string>(written.Select(hint => Key(hint)));
                foreach (var entry in Kept(SaidKey))
                {
                    var key = entry.Substring(0, entry.IndexOf('\n'));
                    if (still.Any(prefix => key.StartsWith(prefix, StringComparison.Ordinal))) entries.Add(entry);
                }
                held = held?.Where(hint => entries.Any(entry => entry.StartsWith(Key(hint) + "\n", StringComparison.Ordinal))).ToList();
            }
            var before = new HashSet<string>(Kept(SaidKey));
            var now = new HashSet<string>(entries);
            // Unity cleared the Console since they were said (CompileBegan): each that still holds is said again,
            // once (taken away first, should the Console have kept it after all)
            var cleared = SessionState.GetBool(ClearedKey, false);
            SessionState.EraseBool(ClearedKey);
            foreach (var entry in before)
            {
                if (cleared || !now.Contains(entry)) PurrBuild.RemoveLocated(Identifier(entry.Substring(0, entry.IndexOf('\n'))));
            }
            foreach (var entry in entries)
            {
                if (!cleared && before.Contains(entry)) continue;
                // (the place is the key's: after a load of the scripts no hint is at hand, only what was said)
                var key = entry.Substring(0, entry.IndexOf('\n'));
                var text = entry.Substring(key.Length + 1);
                var place = key.Split(new[] { '|' }, 5); // id|file|line|column|...
                var file = place.Length > 1 ? place[1] : "";
                int line = 0, column = 0;
                if (place.Length > 3)
                {
                    int.TryParse(place[2], out line);
                    int.TryParse(place[3], out column);
                }
                if (PurrBuild.LogLocated(text, file, line, column, false, Identifier(key))) continue;
                // This Unity has no entry with a place that can be taken away: said once, a warning as the entry is
                Debug.LogFormat(LogType.Warning,LogOption.NoStacktrace, AssetDatabase.LoadMainAssetAtPath(file), "{0}", text);
            }
            SessionState.SetString(SaidKey, string.Join(Separator.ToString(), entries));
            Mistakes();
        }

        // The Console's text of a hint: where it is, what it costs and what to write, and where the schedule says why
        static string Text(PurrHint hint)
        {
            var named = hint.methods.Length == 0 ? "" : string.Concat(PurrSchedule.Made(new[] { hint.methods[0] })[0].Select(span => span.text));
            return hint + (named.Length == 0 ? "" : $"\n(Window > PurrNet Simulation > Schedule says why, at `{named}`)");
        }

        // The lowering's mistakes are said once each since the editor opened, as warnings that ask for a report:
        // nothing in the game's code is wrong, and nobody but the developer who meets one can tell us
        static void Mistakes()
        {
            if (contradicted.Count == 0) return;
            var told = new HashSet<string>(Kept(MistakesKey));
            foreach (var mistake in contradicted)
            {
                if (!told.Add(mistake)) continue;
                var file = mistake.Substring(0, Math.Max(0, mistake.IndexOf('(')));
                Debug.LogFormat(LogType.Warning, LogOption.NoStacktrace, AssetDatabase.LoadMainAssetAtPath(file), "{0}",
                    "purr: " + mistake + ".\nThe hint is wrong here, not your code: the schedule is what the game runs by. " +
                    "This is a mistake of PurrNet Simulation's own: please report it, with this message and the method it names.");
            }
            SessionState.SetString(MistakesKey, string.Join(Separator.ToString(), told));
        }

        // The Schedule window's marks: after the line that names a method the schedule keeps on one thread for a
        // hint, a link to the C# line the hint is at, with the hint's own words as its tip. `text` is the
        // schedule's text the lines were made of, a line each, and the hints are held to it here, so a mark is
        // never of another text than the one shown.
        internal static void Mark(PurrSpan[][] lines, IList<string> text)
        {
            if (lines.Length == 0 || lines.Length != text.Count) return;
            var marks = new SortedDictionary<int, List<PurrSpan>>();
            foreach (var hint in Against(string.Join("\n", text), Written(), new List<string>()))
            {
                foreach (var line in hint.scheduleLines)
                {
                    if (line < 0 || line >= lines.Length) continue;
                    if (!marks.TryGetValue(line, out var spans)) marks[line] = spans = new List<PurrSpan>();
                    spans.Add(new PurrSpan { text = spans.Count == 0 ? "   <- hint: " : ", " });
                    spans.Add(new PurrSpan
                    {
                        text = $"{Path.GetFileName(hint.file)}:{hint.line}",
                        place = new PurrPlace { file = hint.file, line = hint.line, column = hint.column },
                        tip = $"{hint.id}: {hint.message}",
                    });
                }
            }
            foreach (var mark in marks) lines[mark.Key] = lines[mark.Key].Concat(mark.Value).ToArray();
        }
    }
}
