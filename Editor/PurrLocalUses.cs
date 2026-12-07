using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;

namespace PurrNet.Simulation.Editor
{
    // What the game's `.purr` files do with the [Local] fields of its C# classes, held to what the scripts were
    // compiled by. Unity's own C# reads and writes such a field by what the simulation's code does with it: a
    // write is sent where that code reads the field, and a read is given the simulation's value where that code
    // writes it (the package's post-processor, notes/unity.md). The lowering says what the class's own C# does;
    // what the rest of the game does (a `.purr` view, another assembly's lowered C#) only purr's build knows, and
    // it writes that beside the build as Library/Purr/local-uses.json, which the post-processor reads.
    //
    // The post-processor runs in Unity's compile, before the build that follows it. So a build that says another
    // thing of a field than the scripts were compiled by leaves them woven for the game before it. Each assembly's
    // weave leaves what it went by (Library/Purr/woven/<assembly>.uses), and here that is held to the build's file
    // after each build that built, and as the scripts load: where one of them is another now, the scripts are
    // compiled again, once, and the Console says which field and why. A game whose `.purr` files use no field of a
    // C# class never is.
    //
    // Never under a match that plays. A build is taken in while the game plays (PurrBuild, PurrLive), and a compile
    // asked for then would wait for Play's end, or load the scripts under the match, or end Play, by the editor's
    // own preference: the Console says which field and why as ever, and the compile is asked for when Play ends.
    [InitializeOnLoad]
    static class PurrLocalUses
    {
        const string UsesFile = "local-uses.json"; // IdentityFacts.UsesFile, in the post-processor's assembly
        const string AskedKey = "PurrNet.Simulation.LocalUsesCompiledFor";
        const string ToldKey = "PurrNet.Simulation.LocalUsesToldOf";
        const string PlayingKey = "PurrNet.Simulation.LocalUsesToldOfWhilePlaying";

        static string Folder => Path.Combine(PurrSettings.ProjectFolder, "Library", "Purr");

        /// <summary>What is done about scripts compiled by another use of a field than the build says now.</summary>
        internal enum Then
        {
            Compile,      // The scripts are compiled again, now
            WhenPlayEnds, // A match plays: it is said, and they are compiled when Play ends
            NextEditor,   // A batch run that has built: it is said, and the next editor's scripts compile as they load
        }

        /// <summary>Which of them, for an editor that plays or doesn't, in a batch run that has built or not. (A
        /// batch run that has built compiles nothing under its work, playing or not, and says so as it did.)</summary>
        internal static Then What(bool playing, bool batchBuilt) => batchBuilt ? Then.NextEditor : playing ? Then.WhenPlayEnds : Then.Compile;

        static Then Now(bool built) => What(EditorApplication.isPlayingOrWillChangePlaymode, built && Application.isBatchMode);

        static PurrLocalUses()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return;
            // When Play ends, what a build said while the game played is asked for
            EditorApplication.playModeStateChanged += change =>
            {
                if (change == PlayModeStateChange.EnteredEditMode) Ask(Now(true));
            };
            // As the scripts load, so a batch run compiles again before its work, as PurrCSharp does
            Ask(Now(false));
        }

        // A build built: its file may say another thing than the scripts were compiled by. A batch run that has
        // built is doing its work (a player's build, a test run), and compiling under it would end it: it is told,
        // and the scripts of the editor that opens the project next are compiled as they load.
        internal static void Built()
        {
            // The build writes its file only where it says something else, and the records were held to it as it
            // was (as the scripts loaded, or after the build that wrote it): a build that left it alone costs one
            // look at its time
            if (Written() == heldAt) return;
            Ask(Now(true));
        }

        // When the build's file was written, as it was when the records were last held to it
        static long heldAt;

        static long Written() => File.GetLastWriteTimeUtc(Path.Combine(Folder, UsesFile)).Ticks;

        [Serializable]
        sealed class Use
        {
            public string of, field;
            public List<string> reads, writes;
        }

        [Serializable]
        sealed class Uses
        {
            public List<Use> localFields;
        }

        /// <summary>A [Local] field the scripts were compiled by another use of than the build's file says now.</summary>
        internal struct Stale
        {
            public string component, field, assembly; // The field, and the assembly that was compiled by `woven`
            public string woven, now;                 // "none", "read", "write" or "both"
            public string[] files;                    // The files whose code makes it `now`, as purr names them
        }

        // What an assembly's own C# was lowered to, as purr names it (IdentityFacts.LoweredFile)
        static string LoweredFile(string assembly) => "Library/Purr/csharp/" + assembly + ".purr";

        // `said` with a read and a write more (IdentityFacts.Used)
        static string Used(string said, bool read, bool write)
        {
            read |= said == "read" || said == "both";
            write |= said == "write" || said == "both";
            return read ? write ? "both" : "read" : write ? "write" : "none";
        }

        /// <summary>Each field one of the records in <paramref name="folder"/> (Library/Purr) was woven by another use of
        /// than its local-uses.json says now. Empty where nothing was recorded, which is every project whose scripts
        /// have no [Local] field.</summary>
        internal static List<Stale> Check(string folder)
        {
            var stale = new List<Stale>();
            var woven = Path.Combine(folder, "woven");
            if (!Directory.Exists(woven)) return stale;
            var records = Directory.GetFiles(woven, "*.uses");
            if (records.Length == 0) return stale;
            var uses = new Dictionary<string, Use>(StringComparer.Ordinal);
            try
            {
                var path = Path.Combine(folder, UsesFile);
                var read = File.Exists(path) ? JsonUtility.FromJson<Uses>(File.ReadAllText(path)) : null;
                foreach (var use in read?.localFields ?? new List<Use>())
                {
                    if (use?.of != null && use.field != null) uses[use.of + "\n" + use.field] = use;
                }
            }
            catch (Exception e) when (e is IOException || e is ArgumentException || e is UnauthorizedAccessException)
            {
                return stale; // Being written, or no file of this purr's: the next build's is read
            }
            foreach (var record in records)
            {
                string[] lines;
                try
                {
                    lines = File.ReadAllLines(record);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    continue; // Being written by a compile, which the scripts' load follows
                }
                foreach (var line in lines)
                {
                    // component, field, the class's assembly, what the lowering said, what the weave went by
                    var part = line.Split('\t');
                    if (part.Length != 5) continue;
                    uses.TryGetValue(part[0] + "\n" + part[1], out var use);
                    var own = LoweredFile(part[2]);
                    Func<string, bool> other = file => !string.Equals(file.Replace('\\', '/'), own, StringComparison.OrdinalIgnoreCase);
                    var reads = use?.reads?.Where(other).ToArray() ?? Array.Empty<string>();
                    var writes = use?.writes?.Where(other).ToArray() ?? Array.Empty<string>();
                    var now = Used(part[3], reads.Length > 0, writes.Length > 0);
                    if (now == part[4]) continue;
                    stale.Add(new Stale
                    {
                        component = part[0], field = part[1], assembly = Path.GetFileNameWithoutExtension(record), woven = part[4], now = now,
                        files = reads.Concat(writes).Distinct().ToArray(),
                    });
                }
            }
            return stale;
        }

        // What a developer is told of one: what the game's code does with the field now, and what that changes for
        // Unity's own C#
        internal static string Text(Stale stale, bool several = false)
        {
            // (a file of the project's by its path from the project, as the Console names files)
            var project = PurrSettings.ProjectFolder.Replace('\\', '/').TrimEnd('/') + "/";
            var files = stale.files.Select(file => file.Replace('\\', '/')).Select(file => file.StartsWith(project, StringComparison.OrdinalIgnoreCase) ? file.Substring(project.Length) : file);
            var does = stale.now == "none" ? "is used by no code of the simulation's now"
                : $"is {(stale.now == "both" ? "read and written" : stale.now == "read" ? "read" : "written")} by the simulation's code now" +
                  (stale.files.Length > 0 ? $" ({string.Join(", ", files)})" : "");
            bool read = stale.now == "read" || stale.now == "both", write = stale.now == "write" || stale.now == "both";
            bool wasRead = stale.woven == "read" || stale.woven == "both", wasWritten = stale.woven == "write" || stale.woven == "both";
            var so = new List<string>();
            if (read != wasRead) so.Add(read ? "what Unity's own C# writes there is sent to the simulation" : "what Unity's own C# writes there is no longer sent");
            if (write != wasWritten) so.Add(write ? "Unity's own C# reads the simulation's value there" : "the field is Unity's own C#'s value again, which no frame stores over");
            return $"[Local] {stale.component}.{stale.field} {does}, and {stale.assembly} {(several ? "were" : "was")} compiled when it was {Was(stale.woven)}: {string.Join(", and ", so)}";
        }

        static string Was(string use) => use == "none" ? "not used by it" : use == "both" ? "read and written by it" : use == "read" ? "only read by it" : "only written by it";

        /// <summary>Holds the records to the build's file, and where a field is used otherwise now says so and,
        /// with <paramref name="compile"/>, has the scripts compiled again. Whether it asked for that.</summary>
        internal static bool Ask(bool compile) => Ask(compile ? Then.Compile : Then.NextEditor);

        internal static bool Ask(Then then)
        {
            if (EditorApplication.isCompiling || EditorUtility.scriptCompilationFailed) return false;
            List<Stale> stale;
            try
            {
                heldAt = Written(); // (before the read: a file written during it is held again by the build that wrote it)
                stale = Check(Folder);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return false;
            }
            if (stale.Count == 0) return false;
            // Once for each set of them in a session: a compile that could not change what is recorded (a record
            // that can't be written) is not asked for again and again
            var all = string.Join("\n", stale.Select(one => $"{one.assembly}|{one.component}|{one.field}|{one.woven}|{one.now}").OrderBy(text => text, StringComparer.Ordinal));
            var key = then == Then.Compile ? AskedKey : then == Then.WhenPlayEnds ? PlayingKey : ToldKey;
            if (SessionState.GetString(key, "") == all) return false;
            SessionState.SetString(key, all);
            // (a field once, whatever the number of assemblies compiled by it)
            var said = string.Join("\n", stale.GroupBy(one => $"{one.component}|{one.field}|{one.woven}|{one.now}").Select(same =>
            {
                var one = same.First();
                var assemblies = same.Select(each => each.assembly).Distinct().OrderBy(name => name, StringComparer.Ordinal).ToArray();
                one.assembly = assemblies.Length == 1 ? assemblies[0] : string.Join(", ", assemblies.Take(assemblies.Length - 1)) + " and " + assemblies[assemblies.Length - 1];
                return Text(one, assemblies.Length > 1);
            }));
            if (then == Then.WhenPlayEnds)
            {
                Debug.LogFormat(LogType.Warning, LogOption.NoStacktrace, null, "{0}",
                    "purr: " + said + ".\nThe match plays on with the scripts as they were compiled: they are compiled again for it, once, when Play ends.");
                return false;
            }
            if (then == Then.NextEditor)
            {
                Debug.LogWarning("purr: " + said + ".\nThis batch run goes on with the scripts as they were compiled; the next editor that opens the project compiles them again.");
                return false;
            }
            // The scripts are compiled again for it, once: nothing of the user's to fix, so nothing is said
            CompilationPipeline.RequestScriptCompilation(RequestScriptCompilationOptions.CleanBuildCache);
            return true;
        }
    }
}
