// Unity's way into the package's post-processor: Unity runs every ILPostProcessor of an assembly named
// Unity.<something>.CodeGen on each assembly it compiles, in a process of its own, for the editor and for players
// alike. This one hands a game's assembly to IdentityWeaver with what the lowering wrote of its simulated classes as
// the same compile ran (Library/Purr/csharp/<assembly>.identities.json), and gives Unity what was said as warnings
// and errors at their files and lines. All of what is woven, and why, is in IdentityWeaver.cs.
// notes/unity.md, The post-processor.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Unity.CompilationPipeline.Common.Diagnostics;
using Unity.CompilationPipeline.Common.ILPostProcessing;

namespace PurrNet.Cheetah.CodeGen
{
    public sealed class PurrPostProcessor : ILPostProcessor
    {
        // Where the lowering writes, from the project's folder (PurrCSharp.Folder, in the editor's assembly)
        const string Facts = "Library/Purr/csharp";

        // The package's own assemblies and the generated package's, which hold no game code (PurrCSharp.PackageAssemblies)
        static readonly string[] PackageAssemblies =
        {
            "PurrNet.Cheetah.Api", "PurrNet.Cheetah.Game", "PurrNet.Cheetah.Runtime", "PurrNet.Cheetah.Runtime.CSharp",
            "PurrNet.Cheetah.Runtime.URP", "PurrNet.Cheetah.Editor", "PurrNet.Cheetah.Editor.Android", "PurrNet.Cheetah.Editor.iOS", "PurrNet.Cheetah.Components.Editor",
            "Unity.PurrNet.Cheetah.CodeGen",
        };

        public override ILPostProcessor GetInstance() => this;

        // An assembly compiled against the API may have simulated classes, or plain code that reads another's: any
        // other costs this one look at its references
        public override bool WillProcess(ICompiledAssembly compiledAssembly)
        {
            if (Array.IndexOf(PackageAssemblies, compiledAssembly.Name) >= 0) return false;
            foreach (var reference in compiledAssembly.References)
            {
                if (Path.GetFileNameWithoutExtension(reference) == IdentityWeaver.ApiAssembly) return true;
            }
            return false;
        }

        public override ILPostProcessResult Process(ICompiledAssembly compiledAssembly)
        {
            if (!WillProcess(compiledAssembly)) return null;
            var diagnostics = new List<DiagnosticMessage>();
            try
            {
                var said = new List<WeaveMessage>();
                var woven = Weave(compiledAssembly, said);
                foreach (var message in said)
                {
                    diagnostics.Add(new DiagnosticMessage
                    {
                        DiagnosticType = message.Error ? DiagnosticType.Error : DiagnosticType.Warning,
                        // `Assets/Hud.cs(12,9): warning PCS0601: ...`, as the C# compiler's own say theirs
                        MessageData = message.Code + ": " + message.Text,
                        File = message.File,
                        Line = message.Line,
                        Column = message.Column,
                    });
                }
                return woven == null && diagnostics.Count == 0 ? null : new ILPostProcessResult(woven, diagnostics);
            }
            catch (Exception e)
            {
                // The assembly is left as it was compiled, which runs with nothing of its simulated classes shown
                // in plain C#: an error, so it is seen
                diagnostics.Add(new DiagnosticMessage
                {
                    DiagnosticType = DiagnosticType.Error,
                    MessageData = $"{IdentityWeaver.Codes.Failed}: post-processing {compiledAssembly.Name} failed. This is a bug in the package: report it with this text: {e}",
                });
                return new ILPostProcessResult(null, diagnostics);
            }
        }

        static InMemoryAssembly Weave(ICompiledAssembly compiled, List<WeaveMessage> said)
        {
            var pdb = compiled.InMemoryAssembly.PdbData;
            var symbols = pdb != null && pdb.Length > 0;
            using (var resolver = new References(compiled.References))
            using (var assembly = AssemblyDefinition.ReadAssembly(new MemoryStream(compiled.InMemoryAssembly.PeData), new ReaderParameters
                   {
                       AssemblyResolver = resolver,
                       ReadingMode = ReadingMode.Immediate,
                       ReadSymbols = symbols,
                       SymbolStream = symbols ? new MemoryStream(pdb) : null,
                       SymbolReaderProvider = symbols ? new PortablePdbReaderProvider() : null,
                   }))
            {
                IdentityFacts facts = null;
                var folder = FactsFolder(compiled.References);
                try
                {
                    if (folder != null) facts = IdentityFacts.Read(folder, compiled.Name);
                }
                catch (Exception e) when (e is IOException || e is FormatException || e is UnauthorizedAccessException)
                {
                    said.Add(new WeaveMessage { Code = IdentityWeaver.Codes.NoFacts, Text = $"{Facts}/{compiled.Name}.identities.json couldn't be read ({e.Message}), so {compiled.Name}'s simulated classes get no [RequireComponent]. Reimport one of its scripts to compile it again" });
                }
                // An assembly of plain scripts has no file of its own: what the others' say of their [Local] fields
                // is what its writes of them are woven by
                IdentityFacts others = null;
                try
                {
                    if (facts == null && folder != null) others = IdentityFacts.Others(folder, compiled.Name);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                }
                // What this weave goes by of each [Local] field, for the editor to hold to what the next build says
                // the game's `.purr` files do with it. Of the editor's own compile: a player's is woven the same
                // way and is no assembly the editor runs.
                var defines = compiled.Defines ?? Array.Empty<string>();
                var editors = Array.IndexOf(defines, "UNITY_EDITOR") >= 0;
                if (folder != null && editors) Record(folder, compiled.Name, facts ?? others);
                // A player's without Unity's Development Build has nothing of what is [Dev], as purr's build of its game
                var release = !editors && Array.IndexOf(defines, "DEVELOPMENT_BUILD") < 0;
                if (!IdentityWeaver.Weave(assembly.MainModule, facts, said, others, release)) return null;
                var pe = new MemoryStream();
                var written = new MemoryStream();
                assembly.Write(pe, new WriterParameters
                {
                    WriteSymbols = symbols,
                    SymbolStream = symbols ? written : null,
                    SymbolWriterProvider = symbols ? new PortablePdbWriterProvider() : null,
                });
                return new InMemoryAssembly(pe.ToArray(), symbols ? written.ToArray() : null);
            }
        }

        // Library/Purr/woven/<assembly>.uses (IdentityFacts.Record), written where it says something else and taken
        // away where there is nothing to say. A file that can't be written is one the editor reads as it was: at
        // worst the scripts compile once more than they had to.
        static void Record(string folder, string assembly, IdentityFacts facts)
        {
            try
            {
                var path = IdentityFacts.RecordPath(folder, assembly);
                var text = facts == null ? "" : string.Join("\n", facts.Record());
                if (text.Length == 0)
                {
                    if (File.Exists(path)) File.Delete(path);
                    return;
                }
                if (File.Exists(path) && File.ReadAllText(path) == text) return;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, text);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
            }
        }

        // The folder the lowering writes in: under the folder Unity runs this in, which is the project's, or under
        // the project a reference's path names (.../Library/...) where it runs this somewhere else
        static string FactsFolder(string[] references)
        {
            if (Directory.Exists(Facts)) return Facts;
            foreach (var reference in references)
            {
                var path = reference.Replace('\\', '/');
                var at = path.LastIndexOf("/Library/", StringComparison.Ordinal);
                if (at < 0) continue;
                var folder = Path.Combine(path.Substring(0, at), Facts);
                if (Directory.Exists(folder)) return folder;
            }
            return null;
        }

        // The assemblies the compile was given, by their names: what a type of another assembly is found in
        sealed class References : IAssemblyResolver
        {
            readonly string[] paths;
            readonly Dictionary<string, AssemblyDefinition> read = new Dictionary<string, AssemblyDefinition>();

            public References(string[] paths)
            {
                this.paths = paths;
            }

            public AssemblyDefinition Resolve(AssemblyNameReference name) => Resolve(name, new ReaderParameters());

            public AssemblyDefinition Resolve(AssemblyNameReference name, ReaderParameters parameters)
            {
                if (read.TryGetValue(name.Name, out var found)) return found;
                var path = paths.FirstOrDefault(p => Path.GetFileNameWithoutExtension(p) == name.Name);
                if (path != null && File.Exists(path))
                {
                    parameters.AssemblyResolver = this;
                    found = AssemblyDefinition.ReadAssembly(new MemoryStream(File.ReadAllBytes(path)), parameters);
                }
                read[name.Name] = found;
                return found;
            }

            public void Dispose()
            {
                foreach (var assembly in read.Values) assembly?.Dispose();
                read.Clear();
            }
        }
    }
}
