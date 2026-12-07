// The thread hints of a game's C# held to the game's schedule: one implementation, compiled three times.
//
// A hint that says code is kept on one thread is a claim about the schedule, which is purrc's, worked out from the
// whole game; the lowering said it from one method's C#. So whoever has the schedule holds the hint to it, by the
// rule below, and all three who have one hold it with this file: `purr-cs --purrc` (compiler/csharp/Cli), the
// analyzer in an IDE (compiler/csharp/Analyzer, handed the last build's schedule) and the editor after each build
// (PurrHints.cs, beside this file). The editor's assembly can reference no analyzer, and an analyzer no editor's,
// so the file itself is what they share: it is the package's, where Unity compiles it, and the lowering's project
// and the analyzer's compile it from here (their .csproj; build.mjs counts it among the DLL's sources). That is
// why it is C# 9 with nothing of Unity's and nothing of Roslyn's in it, and why nothing here is public.
//
// The rule (notes/csharp-front-end.md, Hints held to the schedule):
//   - a hint names the methods it is about as the schedule names them (`Mover_Wrap`; a function's are every method
//     the simulation runs that reaches it);
//   - a hint the C# alone decides ("says") holds wherever the schedule doesn't name its methods; where it names one
//     it holds if the schedule keeps one of them on one thread, and is the lowering's mistake otherwise
//     (Contradicted: every method it is about runs across threads, or once);
//   - a hint only the whole game decides ("asks") holds where the schedule's line for one of its methods has
//     `on one thread: ` and then the hint's own words (the first words of purrc's reason where the hint is true),
//     and nowhere else: not with no schedule, not for a method the schedule doesn't name, not for a method on one
//     thread for something else it does.
// Nothing is held by a line number: a method is found by its name and its line by its words, so a schedule older
// than the code says nothing of a method renamed since and never moves a hint.

using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace PurrNet.Simulation.Hints
{
    // What a schedule's text says of each system's threads, by the system's name
    internal sealed class ScheduleThreads
    {
        internal struct Said
        {
            public string kind;   // `(per entity)`, `(once)`, `(per entity, 2 parallel loops)`: as the stage line has it
            public string said;   // `on one thread: <why>` or `across threads: <how>`, without where in a .purr file it is; null where the schedule says neither
            public int line;      // The stage line, from 0, among the text's lines
            public int saidLine;  // ...and the line that says it, or -1

            // `(per entity): on one thread: <why>`: a per-entity system the schedule says nothing more of has its
            // entities across threads, and one that runs once a tick has no more to say
            public string Text => kind + (said != null ? ": " + said : kind.EndsWith("(per entity)", StringComparison.Ordinal) ? ": across threads" : "");
        }

        public const string OneThread = "on one thread: ";

        static readonly Regex stage = new Regex(@"^stage\s+\d+\s+(\S+)\s+(\(.*\))\s*$");
        static readonly Regex place = new Regex(@"\s*\([^()\s]*\.purr:\d+(:\d+)?\)");

        readonly Dictionary<string, Said> systems = new Dictionary<string, Said>(StringComparer.Ordinal);

        public int Count => systems.Count;

        public bool TryGet(string name, out Said system) => systems.TryGetValue(name, out system);

        // The text of `purrc --schedule` (or of Library/Purr/schedule.txt), read. Null for no text.
        public static ScheduleThreads Read(string schedule)
        {
            if (schedule == null) return null;
            var read = new ScheduleThreads();
            string name = null;
            var lines = schedule.Replace("\r\n", "\n").Split('\n');
            for (var i = 0; i < lines.Length; i++)
            {
                var raw = lines[i];
                // (most of a schedule's text is its `alongside` lines, as long as the game is big: nothing is
                // matched against a line but its first words)
                if (raw.StartsWith("stage", StringComparison.Ordinal))
                {
                    var found = stage.Match(raw);
                    if (found.Success)
                    {
                        name = found.Groups[1].Value;
                        read.systems[name] = new Said { kind = found.Groups[2].Value, line = i, saidLine = -1 };
                        continue;
                    }
                }
                var at = 0;
                while (at < raw.Length && char.IsWhiteSpace(raw[at])) at++;
                // A system's own lines are indented under it: anything else ends it
                if (at == raw.Length || raw[0] != ' ') name = null;
                else if (name != null && (Starts(raw, at, "on one thread") || Starts(raw, at, "across threads")))
                {
                    var system = read.systems[name];
                    // Where in the lowered text the reason is, isn't kept: it moves with every line written above it
                    system.said = place.Replace(raw.Trim(), "");
                    system.saidLine = i;
                    read.systems[name] = system;
                }
            }
            return read;
        }

        static bool Starts(string line, int at, string words) => string.CompareOrdinal(line, at, words, 0, words.Length) == 0;

        // A system a line, by name: `Tower_Fire (per entity): across threads: ...`, `Count (once)`
        public string Lines()
        {
            var lines = new List<string>();
            foreach (var system in systems) lines.Add(system.Key + " " + system.Value.Text);
            lines.Sort(StringComparer.Ordinal);
            return string.Join("\n", lines) + "\n";
        }
    }

    internal enum Hold
    {
        Held,         // It is said
        Unheld,       // An asking hint the schedule doesn't confirm, or has nothing to say of: not said, and no mistake
        Contradicted, // A saying hint every one of whose methods the schedule runs across threads, or once: the lowering's mistake
    }

    // One line of <assembly>.purr.hints, which the analyzer writes in Unity's compile (LoweringResult.ThreadHints)
    internal struct ThreadHint
    {
        public bool asks;        // Only the whole game decides it; the C# alone otherwise ("says")
        public string id;        // PCS0900
        public string file;      // The C# file, as the lowering's map names it
        public int line, column; // From 1
        public string[] methods; // The methods it is about, by their names in the schedule
        public string reason;    // An asking hint's: the words purrc's reason begins with where the hint is true
        public string message;

        // The file's lines, read: a line that isn't one of its eight fields is passed over
        public static List<ThreadHint> Read(string text)
        {
            var hints = new List<ThreadHint>();
            if (text == null) return hints;
            foreach (var raw in text.Replace("\r\n", "\n").Split('\n'))
            {
                var parts = raw.Split('\t');
                if (parts.Length != 8 || (parts[0] != "asks" && parts[0] != "says")) continue;
                if (!int.TryParse(parts[3], out var line) || !int.TryParse(parts[4], out var column)) continue;
                hints.Add(new ThreadHint
                {
                    asks = parts[0] == "asks", id = parts[1], file = parts[2], line = line, column = column,
                    methods = parts[5].Length == 0 ? new string[0] : parts[5].Split(','), reason = parts[6], message = parts[7],
                });
            }
            return hints;
        }
    }

    internal static class HeldHints
    {
        // Whether a hint is said. `methods`: the methods it is about (null for a hint that is no claim about threads,
        // which is always said); `asks`: the words an asking hint's reason begins with, null for a saying one;
        // `schedule`: null where there is none to ask. Where given, `known` takes the methods the schedule names,
        // in the hint's order, and `kept` those of them it keeps on one thread for the hint's reason: the ones the
        // hint is true of.
        public static Hold Of(IReadOnlyList<string> methods, string asks, ScheduleThreads schedule, List<string> known = null, List<string> kept = null)
        {
            if (methods == null) return Hold.Held;
            if (schedule == null) return asks != null ? Hold.Unheld : Hold.Held;
            int named = 0, keeping = 0;
            var reason = ScheduleThreads.OneThread + (asks ?? "");
            foreach (var method in methods)
            {
                if (!schedule.TryGet(method, out var system)) continue;
                named++;
                if (known != null) known.Add(method);
                if (!system.Text.Contains(reason)) continue;
                keeping++;
                if (kept != null) kept.Add(method);
            }
            if (named == 0) return asks != null ? Hold.Unheld : Hold.Held;
            if (keeping > 0) return Hold.Held;
            return asks != null ? Hold.Unheld : Hold.Contradicted;
        }
    }
}
