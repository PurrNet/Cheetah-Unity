// PurrNet added to a project's manifest from inside Unity's compile, where PurrInstall's [InitializeOnLoad] can't
// reach: Unity loads no script assembly until every one compiles, so a project whose own scripts already use PurrNet or
// PurrNet.Cheetah (scripts written before the package was added, a clone, an agent's files) stops at CS0246 with no
// editor code run, and nothing ever adds PurrNet. This generator sits in a folder of the package that is in no
// assembly (Installer/), so Unity runs it in every compile of the project: Assembly-CSharp's, and an assembly of the
// project's own .asmdef files, whose scripts reference no assembly of the package's while PurrNet is missing (every one
// of them but the installer's, PurrNet.Cheetah.Install, has the define constraint PURR_PURRNET). It acts only where
// PurrNet is missing: beside the installer's assembly (which exists only then), or in a compile that references no
// PurrNet in a project whose packages-lock.json doesn't list it; elsewhere it costs a look at the compile's references.
// It acts in the compile whose own scripts have a `using` of PurrNet that doesn't resolve, the one that fails, which
// Unity's shared compile cache never serves from another project; a compile that succeeds, as the installer's own does,
// can be served so, and a generator there doesn't run in the second project. It adds PurrNet's address to
// Packages/manifest.json, which Unity resolves as it next refreshes (an editor's at once, a batch run's as the project
// next opens), and says so at the using, beside the CS0246. notes/unity/install-purrnet.md.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace PurrNet.Cheetah.Install
{
    [Generator(LanguageNames.CSharp)]
    public sealed class PurrInstallManifest : IIncrementalGenerator
    {
        const string Name = "dev.purrnet.purrnet";

        static readonly DiagnosticDescriptor Added = new DiagnosticDescriptor("PCS1200", "PurrNet added",
            "PurrNet Cheetah needs PurrNet, and this project had none: it added PurrNet ({0}) to Packages/manifest.json. " +
            "Until Unity has downloaded it, the scripts that use PurrNet or PurrNet.Cheetah don't compile (CS0246, CS8652). " +
            "The editor downloads it at once; a batch run downloads it when the project next opens, so run it again.",
            "PurrNet Cheetah", DiagnosticSeverity.Error, true);

        static readonly DiagnosticDescriptor Unresolved = new DiagnosticDescriptor("PCS1200", "PurrNet not added yet",
            "Packages/manifest.json lists PurrNet ({0}), but Unity hasn't added a PurrNet that PurrNet Cheetah can use (1.26 or newer), " +
            "so the scripts that use PurrNet or PurrNet.Cheetah don't compile (CS0246). Open Window > Package Manager to see why: " +
            "git must be installed and GitHub reachable, and an older PurrNet must be updated.",
            "PurrNet Cheetah", DiagnosticSeverity.Error, true);

        static readonly DiagnosticDescriptor InAssets = new DiagnosticDescriptor("PCS1200", "PurrNet's files in Assets",
            "PurrNet Cheetah needs PurrNet as a package, and this project has PurrNet's files at {0}. Remove that folder, then add " +
            "PurrNet in Window > Package Manager, with + > Install package from git URL ({1}).",
            "PurrNet Cheetah", DiagnosticSeverity.Error, true);

        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            var compiles = context.CompilationProvider.Combine(context.AdditionalTextsProvider.Collect());
            context.RegisterSourceOutput(compiles, static (output, compile) =>
            {
                var (compilation, files) = compile;
                // A compile beside the installer's assembly is Assembly-CSharp's (or -Editor's, -firstpass'), which
                // has it only while the project has no PurrNet it can use. Any other (an assembly of the project's own
                // .asmdef, a package's) is one this generator is in wherever it is: one that references PurrNet has it
                var beside = compilation.ReferencedAssemblyNames.Any(a => a.Name == InstallAssembly);
                if (!beside && compilation.ReferencedAssemblyNames.Any(a => a.Name == "PurrNet.Runtime")) return;
                var at = UnresolvedUsing(compilation);
                if (at == null) return;
                var project = ProjectFolder(files);
                if (project == null) return; // Not Unity's compile: an IDE's
                try
                {
                    // ...and one that doesn't, in a project whose PurrNet Unity has added, is an assembly that doesn't
                    // reference it (its CS0246 says which using), or one compiled while PurrNet is too old for the
                    // installer's assembly to be left out, which Assembly-CSharp's compile and PurrInstall then say
                    if (!beside && Resolved(project)) return;
                    Ensure(output, project, PurrInstallUrl.Url, at.GetLocation());
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
            });
        }

        // The first `using` of PurrNet or of a namespace or type in it, in the compile's own scripts, that doesn't
        // resolve: `using PurrNet.Cheetah;`, `using static PurrNet.Cheetah.Match;`, `using Id = PurrNet.PlayerID;`.
        // Null where there is none: a compile that has PurrNet, or scripts that name it only in a string or a comment
        internal static UsingDirectiveSyntax UnresolvedUsing(Compilation compilation)
        {
            foreach (var tree in compilation.SyntaxTrees)
            {
                if (!(tree.GetRoot() is CompilationUnitSyntax unit)) continue;
                foreach (var directive in Usings(unit.Usings, unit.Members))
                {
                    // Most usings are of something else: told by their first name, with nothing made
                    if (!(First(directive.Name) is SimpleNameSyntax first) || first.Identifier.ValueText != "PurrNet") continue;
                    var name = directive.Name.ToString().Replace(" ", "");
                    if (name.StartsWith("global::", StringComparison.Ordinal)) name = name.Substring("global::".Length);
                    if (name != "PurrNet" && !name.StartsWith("PurrNet.", StringComparison.Ordinal)) continue;
                    if (!Resolves(compilation.GlobalNamespace, name.Split('.'))) return directive;
                }
            }
            return null;
        }

        // The first name of a dotted one: `PurrNet` of `PurrNet.Cheetah.Match`, and of `global::PurrNet.Cheetah`
        static NameSyntax First(NameSyntax name)
        {
            while (true)
            {
                switch (name)
                {
                case QualifiedNameSyntax dotted: name = dotted.Left; break;
                case AliasQualifiedNameSyntax global: return global.Name;
                default: return name;
                }
            }
        }

        static IEnumerable<UsingDirectiveSyntax> Usings(SyntaxList<UsingDirectiveSyntax> usings, SyntaxList<MemberDeclarationSyntax> members)
        {
            foreach (var directive in usings) yield return directive;
            foreach (var member in members)
                if (member is BaseNamespaceDeclarationSyntax space)
                    foreach (var directive in Usings(space.Usings, space.Members)) yield return directive;
        }

        // Whether a dotted name is a namespace or a type the compile has (a generic type's arguments aside). A namespace
        // the installer's assembly alone declares (PurrNet.Cheetah.Install, and PurrNet.Cheetah and PurrNet around it)
        // isn't one: the compile references that assembly, and has nothing of PurrNet's from it
        static bool Resolves(INamespaceOrTypeSymbol at, string[] parts)
        {
            foreach (var whole in parts)
            {
                at = at.GetMembers(whole.Split('<')[0]).OfType<INamespaceOrTypeSymbol>().FirstOrDefault();
                if (at == null) return false;
            }
            return !(at is INamespaceSymbol space) || HasTypes(space);
        }

        const string InstallAssembly = "PurrNet.Cheetah.Install";

        static bool HasTypes(INamespaceSymbol space)
        {
            foreach (var member in space.GetMembers())
            {
                if (member is INamespaceSymbol inner ? HasTypes(inner) : member.ContainingAssembly?.Name != InstallAssembly) return true;
            }
            return false;
        }

        static void Ensure(SourceProductionContext output, string project, string url, Location at)
        {
            var manifest = Path.Combine(project, "Packages", "manifest.json");
            if (!File.Exists(manifest)) return;
            var assets = Path.Combine(project, "Assets");
            var text = File.ReadAllText(manifest);
            if (Regex.IsMatch(text, "\"" + Regex.Escape(Name) + "\"\\s*:"))
            {
                output.ReportDiagnostic(Diagnostic.Create(Unresolved, at, Listed(text) ?? url));
                return;
            }
            // A PurrNet the project has as files, in Assets or embedded in Packages: a second beside it wouldn't
            // compile. PurrInstall says what to do of an embedded one once the project compiles
            var files = Directory.Exists(assets) ? Directory.EnumerateFiles(assets, "PurrNet.Runtime.asmdef", SearchOption.AllDirectories).FirstOrDefault() : null;
            if (files != null)
            {
                output.ReportDiagnostic(Diagnostic.Create(InAssets, at, Path.GetDirectoryName(files).Substring(project.Length).TrimStart('/', '\\').Replace('\\', '/'), url));
                return;
            }
            if (Embedded(Path.Combine(project, "Packages"))) return;
            var added = WithDependency(text, url);
            if (added == null) return;
            File.WriteAllText(manifest, added, new UTF8Encoding(false));
            output.ReportDiagnostic(Diagnostic.Create(Added, at, url));
        }

        // The manifest with `"dev.purrnet.purrnet": "<url>"` first in its dependencies, in the file's own indentation and
        // line endings; null where it has no dependencies object
        internal static string WithDependency(string text, string url)
        {
            var open = Regex.Match(text, "\"dependencies\"\\s*:\\s*\\{");
            if (!open.Success) return null;
            int at = open.Index + open.Length;
            string newline = text.Contains("\r\n") ? "\r\n" : "\n";
            string entry = "\"" + Name + "\": \"" + url + "\"";
            var next = Regex.Match(text.Substring(at), "^[ \\t]*\\r?\\n([ \\t]*)(\\S)");
            if (next.Success && next.Groups[2].Value != "}")
                return text.Substring(0, at) + newline + next.Groups[1].Value + entry + "," + text.Substring(at);
            // An empty object: `{}`, or `{` and `}` on lines of their own
            var close = text.IndexOf('}', at);
            if (close < 0) return null;
            var lineStart = text.LastIndexOf('\n', open.Index) + 1;
            var indent = Regex.Match(text.Substring(lineStart), "^[ \\t]*").Value;
            return text.Substring(0, at) + newline + indent + "  " + entry + newline + indent + text.Substring(close);
        }

        static string Listed(string text)
        {
            var m = Regex.Match(text, "\"" + Regex.Escape(Name) + "\"\\s*:\\s*\"([^\"]*)\"");
            return m.Success ? m.Groups[1].Value : null;
        }

        // Whether Unity has added PurrNet to the project: Packages/packages-lock.json, which Unity writes as it resolves
        // the manifest, lists it
        static bool Resolved(string project)
        {
            var locked = Path.Combine(project, "Packages", "packages-lock.json");
            return File.Exists(locked) && Regex.IsMatch(File.ReadAllText(locked), "\"" + Regex.Escape(Name) + "\"\\s*:");
        }

        // A package folder in Packages whose package.json is PurrNet's
        static bool Embedded(string packages)
        {
            if (!Directory.Exists(packages)) return false;
            foreach (var folder in Directory.EnumerateDirectories(packages))
            {
                var json = Path.Combine(folder, "package.json");
                if (File.Exists(json) && Regex.IsMatch(File.ReadAllText(json), "\"name\"\\s*:\\s*\"" + Regex.Escape(Name) + "\"")) return true;
            }
            return false;
        }

        // Unity's project folder, which its compile's additional file holds; null in any other compile
        // (compiler/csharp/Analyzer/PurrAnalyzer.cs, ProjectFolder)
        static string ProjectFolder(System.Collections.Immutable.ImmutableArray<AdditionalText> files)
        {
            foreach (var file in files)
            {
                if (!file.Path.EndsWith(".UnityAdditionalFile.txt", StringComparison.OrdinalIgnoreCase)) continue;
                var text = file.GetText()?.ToString();
                var project = text?.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0);
                return string.IsNullOrEmpty(project) || !Directory.Exists(project) ? null : project;
            }
            return null;
        }
    }
}
