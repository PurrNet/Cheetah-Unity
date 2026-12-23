using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PurrNet.Cheetah.Editor
{
    // Library/Purr/csharp held for the match that plays. Unity 7 compiles a changed script while the game plays and
    // loads it after, so its analyzer would write under the match's builds: while the mark is there it writes to
    // Folder instead (PurrAnalyzer.OutputPath, which has the same two paths). An editor that ended while it played
    // leaves the mark to the next one (PurrLive.Recover).
    static class PurrLiveHold
    {
        const string MarkFile = PurrSideCompile.LiveFolder + "/held";
        const string HeldFolder = "Library/Purr/held";

        static string Mark => Path.Combine(PurrSettings.ProjectFolder, MarkFile);

        /// <summary>What Unity's compile lowered since Hold.</summary>
        internal static string Folder => Path.Combine(PurrSettings.ProjectFolder, HeldFolder);

        internal static bool On => File.Exists(Mark);

        internal static void Hold()
        {
            if (Directory.Exists(Folder)) Directory.Delete(Folder, true);
            Directory.CreateDirectory(Path.GetDirectoryName(Mark));
            File.WriteAllText(Mark, "A match plays on Library/Purr/csharp: Unity's compile lowers to Library/Purr/held until Play ends (PurrLiveHold.cs)");
        }

        internal static void Release() => File.Delete(Mark);

        // Whether it is still lowering an assembly, or stopped at an error: the analyzer's file beside what it writes
        internal static bool Unfinished => Directory.Exists(Folder) && Directory.EnumerateFiles(Folder, "*" + UnfinishedEnd).Any();
        internal const string UnfinishedEnd = ".unfinished";

        // The assemblies it lowered, those left with no simulated code too
        internal static IEnumerable<string> Assemblies => !Directory.Exists(Folder) ? Enumerable.Empty<string>()
            : Directory.GetFiles(Folder).Where(file => Path.GetExtension(file) is PurrCSharp.PurrEnd or PurrCSharp.NoneEnd).Select(Path.GetFileNameWithoutExtension);
    }
}
