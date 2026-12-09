using System;
using System.IO;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;

namespace PurrNet.Simulation.Editor
{
    // The C# purr writes of the game's types (Packages/dev.purrnet.simulation.generated) that stops compiling while the
    // editor is open: after dev.purrnet.simulation or purr changed under it (an upgrade), or a file there was edited.
    // Unity loads no script while one fails, so what runs here is the package's editor as it was before. It has purr
    // write the folder again, once for each purr: a purr changed since writes it as that purr does. Where that leaves it
    // failing, it says what to do, and has purr write it again as soon as another purr is there. While the folder
    // compiles it does nothing but look at the name of each assembly Unity compiled. notes/unity/generated-upgrade.md.
    [InitializeOnLoad]
    static class PurrGenerated
    {
        const string AssemblyName = "PurrNet.Simulation.Game";
        const string Folder = "Packages/dev.purrnet.simulation.generated";
        // The first line of each C# file purr writes there (compiler/cli/unity_code.h, UNITY_CODE_WORDS)
        const string Words = "// Packages/dev.purrnet.simulation.generated is purr's";
        const string FailsKey = "PurrNet.Simulation.GeneratedFails"; // The first error, while the folder doesn't compile
        const string FileKey = "PurrNet.Simulation.GeneratedFile";   // ...its file, from the project's folder
        const string AskedKey = "PurrNet.Simulation.GeneratedAsked"; // The purr asked to write the folder again
        const string SaidKey = "PurrNet.Simulation.GeneratedSaid";   // What was said of it, once

        static bool failing;
        static int askedAt = -1; // PurrBuild.Builds when purr was asked: a build ended since is its answer
        static double lookedAt;

        static PurrGenerated()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return;
            failing = SessionState.GetString(FailsKey, "").Length > 0;
            // The scripts load after a compile that succeeded, which needn't have compiled the folder again: one written
            // back as it was when it last compiled is Unity's compiled already, and says nothing of itself
            if (failing && !EditorUtility.scriptCompilationFailed) Compiles();
            CompilationPipeline.assemblyCompilationFinished += Compiled;
            EditorApplication.update += Update;
        }

        /// <summary>Whether the C# purr wrote of the game's types failed to compile the last time Unity compiled it.</summary>
        public static bool Fails => failing;

        static void Compiled(string path, CompilerMessage[] messages)
        {
            if (!string.Equals(Path.GetFileNameWithoutExtension(path), AssemblyName, StringComparison.Ordinal)) return;
            foreach (var message in messages)
            {
                if (message.type != CompilerMessageType.Error) continue;
                failing = true;
                SessionState.SetString(FailsKey, $"{message.file}({message.line},{message.column}): {message.message}");
                SessionState.SetString(FileKey, (message.file ?? "").Replace('\\', '/'));
                return;
            }
            Compiles();
        }

        static void Compiles()
        {
            failing = false;
            askedAt = -1;
            foreach (var key in new[] { FailsKey, FileKey, AskedKey, SaidKey }) SessionState.EraseString(key);
        }

        // Once a second while the folder fails, between Unity's compiles and purr's builds
        static void Update()
        {
            if (!failing || EditorApplication.timeSinceStartup - lookedAt < 1) return;
            lookedAt = EditorApplication.timeSinceStartup;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || PurrBuild.Building || PurrBuild.GeneratedWaits) return;
            // Unity's last compile failed nowhere, so the folder compiles: written back as it last compiled it was
            // taken from Unity's build cache, which no assemblyCompilationFinished says, and the scripts' load that
            // would say it (the constructor) is still to come where Play or another tool holds it
            if (!EditorUtility.scriptCompilationFailed)
            {
                Compiles();
                return;
            }
            var file = SessionState.GetString(FileKey, "");
            if (!Purrs(file))
            {
                Say($"purr: {file} doesn't compile, and it is in {Folder}, which purr writes of the game's types, but purr didn't write it: " +
                    $"move it into Assets, or delete it. Unity loads no script of the project until it compiles. ({SessionState.GetString(FailsKey, "")})");
                return;
            }
            if (!PurrSettings.instance.buildWhileEditing)
            {
                Say($"purr: {Folder} doesn't compile ({SessionState.GetString(FailsKey, "")}). It is the C# purr writes of the game's types, " +
                    "here as an earlier purr or package had it: turn on Build while editing in Project Settings > PurrNet Simulation, or run " +
                    "`purr unity Assets -o Library/Purr --assets Assets --once` in the project's folder, and purr writes it again. " +
                    "Unity loads no script of the project until it compiles.");
                return;
            }
            var purr = Stamp(out var command, out var where);
            if (command == null)
            {
                Say($"purr: {Folder} doesn't compile ({SessionState.GetString(FailsKey, "")}). It is the C# purr writes of the game's types, " +
                    $"which purr writes again as soon as it is found. {where} Unity loads no script of the project until it compiles.");
                return;
            }
            if (SessionState.GetString(AskedKey, "") != purr)
            {
                // A build of its own, which purr's record of the last one can't call unchanged where the folder's files were
                SessionState.SetString(AskedKey, purr);
                askedAt = PurrBuild.Builds;
                PurrBuild.Changed();
                return;
            }
            if (askedAt < 0 || PurrBuild.Builds == askedAt) return; // Its build hasn't ended yet
            var madeBy = Path.Combine(PurrSettings.ProjectFolder, "Library", "Purr", "made-by");
            var by = File.Exists(madeBy) ? File.ReadAllText(madeBy).Trim() : "an unknown purr";
            var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(PurrGenerated).Assembly);
            Say($"purr: {Folder} doesn't compile with dev.purrnet.simulation {package?.version ?? ""} ({SessionState.GetString(FailsKey, "")}), " +
                $"and purr ({command}, built by {by}) wrote it again as it was. It is the C# purr writes of the game's types, so " +
                "this purr and the package don't fit, as after an upgrade of one of them: name a purr built from this package's sources in " +
                $"{where}, and purr writes the folder again as soon as it is there. " +
                "Unity loads no script of the project until it compiles.");
        }

        // Whether purr wrote the file: each C# file of its own there starts with its words
        static bool Purrs(string file)
        {
            if (!file.StartsWith(Folder + "/", StringComparison.Ordinal)) return true; // Not the folder's: the error is purr's to answer
            try
            {
                using var reader = new StreamReader(Path.Combine(PurrSettings.ProjectFolder, file));
                return (reader.ReadLine() ?? "").StartsWith(Words, StringComparison.Ordinal);
            }
            catch (IOException)
            {
                return true; // Gone meanwhile: purr's sweep
            }
        }

        // The purr command the editor runs, by its file, as PurrBuild stamps it
        static string Stamp(out string command, out string where)
        {
            command = PurrSettings.Find(out where);
            if (command == null) return "";
            var info = new FileInfo(command);
            return $"{command}|{info.Length}|{info.LastWriteTimeUtc.Ticks}";
        }

        static void Say(string text)
        {
            if (SessionState.GetString(SaidKey, "") == text) return;
            SessionState.SetString(SaidKey, text);
            Debug.LogFormat(LogType.Error, LogOption.NoStacktrace, null, "{0}", text);
        }
    }
}
