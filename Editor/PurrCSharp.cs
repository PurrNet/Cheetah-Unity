using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Compilation;

namespace PurrNet.Simulation.Editor
{
    // The game's C# (notes/csharp-front-end.md, In Unity): the analyzer beside PurrNet.Simulation.Api's asmdef
    // (Runtime/Api/Analyzer) writes each assembly's Purr to Library/Purr/csharp/<assembly>.purr as Unity compiles it,
    // with what the bake reads of its simulated classes (<assembly>.identities.json) and where its lines came from
    // (<assembly>.purr.map), or <assembly>.none for one with no Purr code, and purr unity builds the .purr files with
    // the project's own (PurrBuild). A compile Unity's build cache answers runs no compiler, so Library/Purr made
    // anew (deleted, or a fresh clone whose compiles this machine's cache has) would build a game without the C# of
    // assemblies whose DLLs came from the cache: an assembly referencing PurrNet.Simulation.Api with neither file has
    // the scripts compiled again, once a session.
    [InitializeOnLoad]
    static class PurrCSharp
    {
        internal const string Folder = "Library/Purr/csharp";
        const string AskedKey = "PurrNet.Simulation.CSharpCompiledAgain";

        static PurrCSharp()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return;
            EnsureLanguageVersion();
            // As the scripts load, so a batch run (a build server's, a test run) compiles again before its work
            Check();
            CompilationPipeline.compilationFinished += _ => EditorApplication.delayCall += Check;
        }

        // Generic attributes (`[On<Events.Spawned>]`, `[Before<Player>]`, `[With<Owner>]`) require C# 11
        // (`-langversion:preview` in Unity 6000.0's compiler). Ensure `Assets/csc.rsp` and any game `.asmdef` folder
        // under Assets referencing PurrNet.Simulation.Api has `-langversion:preview`.
        static void EnsureLanguageVersion()
        {
            var project = PurrSettings.ProjectFolder;
            var assets = Path.Combine(project, "Assets");
            if (!Directory.Exists(assets)) return;
            var dirs = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase) { assets };
            foreach (var assembly in CompilationPipeline.GetAssemblies())
            {
                if (PackageAssemblies.Contains(assembly.name) || !assembly.assemblyReferences.Any(r => r.name == "PurrNet.Simulation.Api")) continue;
                var asmdef = CompilationPipeline.GetAssemblyDefinitionFilePathFromAssemblyName(assembly.name);
                if (string.IsNullOrEmpty(asmdef)) continue;
                var full = Path.GetFullPath(Path.Combine(project, asmdef));
                if (!full.StartsWith(assets, System.StringComparison.OrdinalIgnoreCase)) continue;
                var dir = Path.GetDirectoryName(full);
                if (!string.IsNullOrEmpty(dir)) dirs.Add(dir);
            }
            var changed = false;
            foreach (var dir in dirs)
            {
                var rsp = Path.Combine(dir, "csc.rsp");
                try
                {
                    if (!File.Exists(rsp))
                    {
                        File.WriteAllText(rsp, "-langversion:preview\n");
                        changed = true;
                        continue;
                    }
                    var text = File.ReadAllText(rsp);
                    if (text.IndexOf("-langversion:", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    var sep = text.Length == 0 || text.EndsWith("\n") ? "" : "\n";
                    File.WriteAllText(rsp, text + sep + "-langversion:preview\n");
                    changed = true;
                }
                catch (IOException) { }
                catch (System.UnauthorizedAccessException) { }
            }
            if (changed && !EditorApplication.isCompiling)
                EditorApplication.delayCall += () => AssetDatabase.Refresh();
        }

        // The package's assemblies and the generated package's, which hold no game code: the analyzer skips them by
        // these names (PurrAnalyzer.PackageAssemblies), and a game's own assembly may be named
        // PurrNet.Simulation.Anything else
        internal static readonly string[] PackageAssemblies =
        {
            "PurrNet.Simulation.Api", "PurrNet.Simulation.Game", "PurrNet.Simulation.Runtime", "PurrNet.Simulation.Runtime.CSharp",
            "PurrNet.Simulation.Runtime.URP", "PurrNet.Simulation.Editor", "PurrNet.Simulation.Editor.Android", "PurrNet.Simulation.Editor.iOS",
            "Unity.PurrNet.Simulation.CodeGen",
        };

        // The assemblies that reference PurrNet.Simulation.Api whose compile wrote nothing in Library/Purr/csharp (or `folder`)
        internal static string[] Unlowered(string folder = null)
        {
            folder ??= Path.Combine(PurrSettings.ProjectFolder, Folder);
            var missing = new List<string>();
            foreach (var assembly in CompilationPipeline.GetAssemblies())
            {
                if (PackageAssemblies.Contains(assembly.name) || !assembly.assemblyReferences.Any(r => r.name == "PurrNet.Simulation.Api")) continue;
                var lowered = Path.Combine(folder, assembly.name);
                if (!File.Exists(lowered + ".purr") && !File.Exists(lowered + ".none")) missing.Add(assembly.name);
            }
            return missing.ToArray();
        }

        static void Check()
        {
            if (EditorApplication.isCompiling || SessionState.GetBool(AskedKey, false) || Unlowered().Length == 0) return;
            SessionState.SetBool(AskedKey, true);
            CompilationPipeline.RequestScriptCompilation(RequestScriptCompilationOptions.CleanBuildCache);
        }
    }
}
