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
        const string NamesKey = "PurrNet.Simulation.GameAssemblies";
        const string DirsKey = "PurrNet.Simulation.GameAssemblyDirs";
        const string CachedKey = "PurrNet.Simulation.GameAssembliesCached";

        static PurrCSharp()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return;
            // CompilationPipeline.GetAssemblies() is ~110-250 ms on every domain reload (notes/unity/editor-cost.md):
            // cache the game assembly names and asmdef folders in SessionState until an .asmdef, .asmref or csc.rsp
            // changes (PurrChanges.InvalidateAssemblies).
            GetGameAssemblies(out var names, out var dirs);
            EnsureLanguageVersion(dirs);
            // As the scripts load, so a batch run (a build server's, a test run) compiles again before its work
            Check(names);
            CompilationPipeline.compilationFinished += _ => EditorApplication.delayCall += () => Check(null);
        }

        internal static void Invalidate()
        {
            SessionState.EraseBool(CachedKey);
            SessionState.EraseString(NamesKey);
            SessionState.EraseString(DirsKey);
        }

        // The project's assemblies that reference PurrNet.Simulation.Api, the package's own aside, cached in SessionState
        static void GetGameAssemblies(out string[] names, out string[] dirs)
        {
            if (SessionState.GetBool(CachedKey, false))
            {
                var rawNames = SessionState.GetString(NamesKey, "");
                var rawDirs = SessionState.GetString(DirsKey, "");
                names = rawNames.Length == 0 ? System.Array.Empty<string>() : rawNames.Split('\n');
                dirs = rawDirs.Length == 0 ? System.Array.Empty<string>() : rawDirs.Split('\n');
                return;
            }
            var project = PurrSettings.ProjectFolder;
            var assets = Path.Combine(project, "Assets");
            var game = CompilationPipeline.GetAssemblies()
                .Where(a => !PackageAssemblies.Contains(a.name) && a.assemblyReferences.Any(r => r.name == "PurrNet.Simulation.Api"))
                .ToArray();
            var nameSet = new SortedSet<string>(System.StringComparer.Ordinal);
            var dirSet = new SortedSet<string>(System.StringComparer.OrdinalIgnoreCase);
            if (Directory.Exists(assets)) dirSet.Add(assets);
            foreach (var assembly in game)
            {
                nameSet.Add(assembly.name);
                var asmdef = CompilationPipeline.GetAssemblyDefinitionFilePathFromAssemblyName(assembly.name);
                if (string.IsNullOrEmpty(asmdef)) continue;
                var full = Path.GetFullPath(Path.Combine(project, asmdef));
                if (!full.StartsWith(assets, System.StringComparison.OrdinalIgnoreCase)) continue;
                var dir = Path.GetDirectoryName(full);
                if (!string.IsNullOrEmpty(dir)) dirSet.Add(dir);
            }
            names = nameSet.ToArray();
            dirs = dirSet.ToArray();
            SessionState.SetString(NamesKey, string.Join("\n", names));
            SessionState.SetString(DirsKey, string.Join("\n", dirs));
            SessionState.SetBool(CachedKey, true);
        }

        // Generic attributes (`[On<Events.Spawned>]`, `[Before<Player>]`, `[With<Owner>]`) require C# 11
        // (`-langversion:preview` in Unity 6000.0's compiler). Ensure `Assets/csc.rsp` and any game `.asmdef` folder
        // under Assets referencing PurrNet.Simulation.Api has `-langversion:preview`.
        static void EnsureLanguageVersion(string[] dirs)
        {
            var changed = false;
            foreach (var dir in dirs)
            {
                if (!Directory.Exists(dir)) continue;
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
        internal static string[] Unlowered(string folder = null, string[] names = null)
        {
            folder ??= Path.Combine(PurrSettings.ProjectFolder, Folder);
            if (names == null) GetGameAssemblies(out names, out _);
            var missing = new List<string>();
            foreach (var name in names)
            {
                var lowered = Path.Combine(folder, name);
                if (!File.Exists(lowered + ".purr") && !File.Exists(lowered + ".none")) missing.Add(name);
            }
            return missing.ToArray();
        }

        static void Check(string[] names)
        {
            if (EditorApplication.isCompiling || SessionState.GetBool(AskedKey, false) || Unlowered(null, names).Length == 0) return;
            SessionState.SetBool(AskedKey, true);
            CompilationPipeline.RequestScriptCompilation(RequestScriptCompilationOptions.CleanBuildCache);
        }
    }
}
