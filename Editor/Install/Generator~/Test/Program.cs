// The installer's generator (../PurrInstallManifest.cs) run as Unity's compile runs it: the compile of a project's own
// scripts (Assembly-CSharp, or an assembly of its own .asmdef), with Unity's additional file naming the project, on a
// project made for each case. Ends
// with 0 when every case holds.
//
//   dotnet run --project unity/dev.purrnet.cheetah/Editor/Install/Generator~/Test

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using PurrNet.Cheetah.Install;

static class Program
{
    // Editor/Install, the first folder above this program's that has PurrInstall.cs
    static readonly string Here = Above(AppContext.BaseDirectory);

    static string Above(string folder)
    {
        for (var at = Path.GetFullPath(folder); at != null; at = Path.GetDirectoryName(at))
            if (File.Exists(Path.Combine(at, "PurrInstall.cs"))) return at;
        throw new InvalidOperationException("no PurrInstall.cs above " + folder);
    }
    static int failed;

    sealed class Additional : AdditionalText
    {
        readonly string text;
        public Additional(string path, string text) { Path = path; this.text = text; }
        public override string Path { get; }
        public override SourceText GetText(CancellationToken cancellationToken = default) => SourceText.From(text);
    }

    // The generator's diagnostics in the compile of the project's scripts under Assets, plus `extra` (what another
    // assembly the compile references would declare); not Unity's compile where `unity` is false. Assembly-CSharp's,
    // beside the installer's assembly; where `asmdef` is true, an assembly of the project's own .asmdef, which
    // references none of the package's (and PurrNet's PurrNet.Runtime where `purrnet` is true)
    static ImmutableArray<Diagnostic> Compile(string project, string extra = null, bool unity = true, bool asmdef = false, bool purrnet = false)
    {
        var trees = Directory.EnumerateFiles(Path.Combine(project, "Assets"), "*.cs", SearchOption.AllDirectories)
            .Select(path => CSharpSyntaxTree.ParseText(File.ReadAllText(path), path: path)).ToList();
        if (extra != null) trees.Add(CSharpSyntaxTree.ParseText(extra));
        var corlib = MetadataReference.CreateFromFile(typeof(object).Assembly.Location);
        var library = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary);
        // The installer's assembly, which Assembly-CSharp references as Unity compiles it: its namespace,
        // PurrNet.Cheetah.Install, puts PurrNet and PurrNet.Cheetah in the compile with nothing of PurrNet's in them
        var installer = CSharpCompilation.Create("PurrNet.Cheetah.Install",
            new[] { CSharpSyntaxTree.ParseText("namespace PurrNet.Cheetah.Install { static class PurrInstall { } }") }, new[] { corlib }, library);
        var references = new List<MetadataReference> { corlib };
        if (!asmdef) references.Add(installer.ToMetadataReference());
        if (purrnet)
            references.Add(CSharpCompilation.Create("PurrNet.Runtime", new[] { CSharpSyntaxTree.ParseText("namespace PurrNet { public struct PlayerID { } }") }, new[] { corlib }, library).ToMetadataReference());
        var name = asmdef ? "Game" : "Assembly-CSharp";
        var compilation = CSharpCompilation.Create(name, trees, references, library);
        var files = unity
            ? new AdditionalText[] { new Additional(Path.Combine(project, "Library", "Bee", name + ".UnityAdditionalFile.txt"), project + "\n") }
            : new AdditionalText[0];
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new[] { new PurrInstallManifest().AsSourceGenerator() }, files);
        driver = driver.RunGenerators(compilation);
        return driver.GetRunResult().Diagnostics;
    }

    [Generator(LanguageNames.CSharp)]
    sealed class Nothing : IIncrementalGenerator
    {
        public void Initialize(IncrementalGeneratorInitializationContext context) =>
            context.RegisterSourceOutput(context.CompilationProvider, static (output, compilation) => { });
    }

    static void Measure()
    {
        var corlib = MetadataReference.CreateFromFile(typeof(object).Assembly.Location);
        var library = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary);
        var trees = Enumerable.Range(0, 2000).Select(i => CSharpSyntaxTree.ParseText($"using System;\nusing System.Collections.Generic;\nnamespace Tool\n{{\n    using System.Linq;\n    public class Part{i} {{ public int Value; }}\n}}\n")).ToList();
        var purrnet = CSharpCompilation.Create("PurrNet.Runtime", new[] { CSharpSyntaxTree.ParseText("namespace PurrNet { public struct PlayerID { } }") }, new[] { corlib }, library).ToMetadataReference();
        var plain = CSharpCompilation.Create("Tool", trees, new[] { corlib }, library);
        var game = CSharpCompilation.Create("Game", trees, new MetadataReference[] { corlib, purrnet }, library);
        var files = new AdditionalText[] { new Additional("Tool.UnityAdditionalFile.txt", Path.GetTempPath() + "\n") };
        string Time(Compilation compilation, IIncrementalGenerator generator)
        {
            var times = new List<double>();
            for (var i = 0; i < 25; i++)
            {
                // A new driver each time, as each compile of Unity's is a run of its own
                var started = System.Diagnostics.Stopwatch.StartNew();
                CSharpGeneratorDriver.Create(new ISourceGenerator[] { generator.AsSourceGenerator() }, files).RunGenerators(compilation);
                times.Add(started.Elapsed.TotalMilliseconds);
            }
            times.Sort();
            return $"{times[0]:0.000} to {times[times.Count - 1]:0.000} ms, middle {times[times.Count / 2]:0.000}";
        }
        Console.WriteLine($"[measured] the generator in a compile of 2,000 files, 25 times each: with no using of PurrNet {Time(plain, new PurrInstallManifest())}; " +
                          $"referencing PurrNet {Time(game, new PurrInstallManifest())}; a generator that does nothing {Time(plain, new Nothing())}");
    }

    static string Project(string name, string manifest, Dictionary<string, string> files = null)
    {
        var folder = Path.Combine(Path.GetTempPath(), "purr-install-generator", name);
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
        Directory.CreateDirectory(Path.Combine(folder, "Packages"));
        Directory.CreateDirectory(Path.Combine(folder, "Assets"));
        File.WriteAllText(Path.Combine(folder, "Packages", "manifest.json"), manifest);
        foreach (var file in files ?? new Dictionary<string, string>())
        {
            var path = Path.Combine(folder, file.Key);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, file.Value);
        }
        return folder;
    }

    static void Check(string what, bool held, string said = null)
    {
        if (held) return;
        failed++;
        Console.Error.WriteLine($"FAILED: {what}" + (said != null ? "\n" + said : ""));
    }

    static string Manifest(string project) => File.ReadAllText(Path.Combine(project, "Packages", "manifest.json"));

    static string Said(ImmutableArray<Diagnostic> said) => string.Join("\n", said);

    static int Main()
    {
        // The address PurrInstall adds, which the generator holds as build.mjs copied it
        var url = File.ReadAllText(Path.Combine(Here, "PurrInstall.cs")).Split('\n').First(l => l.Contains("const string Url = ")).Split('"')[1];
        const string Plain = "{\r\n  \"dependencies\": {\r\n    \"dev.purrnet.cheetah\": \"https://github.com/PurrNet/Cheetah-Unity.git\",\r\n    \"com.unity.modules.physics\": \"1.0.0\"\r\n  }\r\n}\r\n";
        var scripts = new Dictionary<string, string> { ["Assets/Game/Mover.cs"] = "using UnityEngine;\nusing PurrNet.Cheetah;\npublic class Mover : SimulatedIdentity { }\n" };

        // A project whose scripts use the package before PurrNet is there: PurrNet first in its dependencies, the file's
        // own line endings and indentation kept, and the error at the using that says why its scripts don't compile yet
        var existing = Project("existing", Plain, scripts);
        var said = Compile(existing);
        var written = Manifest(existing);
        Check("PurrNet is added first, in the file's indentation and line endings",
            written == Plain.Replace("\"dependencies\": {\r\n", $"\"dependencies\": {{\r\n    \"dev.purrnet.purrnet\": \"{url}\",\r\n"), written);
        Check("the project whose scripts use PurrNet is told it was added, once",
            said.Length == 1 && said[0].Id == "PCS1200" && said[0].GetMessage().Contains("added PurrNet"), Said(said));
        Check("what the scripts' errors need is an error at the using", said.All(d => d.Severity == DiagnosticSeverity.Error &&
            d.Location.GetLineSpan().Path.EndsWith("Mover.cs") && d.Location.GetLineSpan().StartLinePosition.Line == 1), Said(said));

        // Compiled again before Unity has resolved it: the manifest is left alone, and the scripts' errors explained
        said = Compile(existing);
        Check("a manifest that lists PurrNet is left as it is", Manifest(existing) == written);
        Check("a listed PurrNet not there yet is said, with where to look", said.Length == 1 && said[0].GetMessage().Contains("Package Manager"), Said(said));

        // A compile that has PurrNet (another assembly declares what the scripts use): nothing
        var resolved = Project("resolved", Plain, scripts);
        said = Compile(resolved, "namespace PurrNet.Cheetah { public class SimulatedIdentity { } }");
        Check("a compile that has PurrNet changes nothing", Manifest(resolved) == Plain && said.IsEmpty, Said(said));

        // An empty project, and scripts that name PurrNet only in a string or a comment: nothing (PurrInstall's
        // [InitializeOnLoad] adds it, its Background Tasks line showing it coming)
        var empty = Project("empty", Plain);
        said = Compile(empty);
        Check("an empty project is left to the installer", Manifest(empty) == Plain && said.IsEmpty, Said(said));
        var named = Project("named", Plain, new Dictionary<string, string> {
            ["Assets/Editor/Installed.cs"] = "using UnityEditor;\n// Waits for PurrNet\npublic static class Installed { static string t = \"PurrNet.Cheetah.SimulatedIdentity, PurrNet.Cheetah.Api\"; }\n" });
        said = Compile(named);
        Check("a script that only names PurrNet is left to the installer", Manifest(named) == Plain && said.IsEmpty, Said(said));

        // A using static, an alias, a global using and one inside a namespace are uses
        foreach (var (name, source) in new[] {
            ("static", "using static PurrNet.Cheetah.Match;\n"), ("alias", "using Id = PurrNet.PlayerID;\n"),
            ("global", "global using global::PurrNet.Cheetah;\n"), ("inner", "namespace Game\n{\n    using PurrNet;\n}\n") })
        {
            var project = Project(name, Plain, new Dictionary<string, string> { ["Assets/Hud.cs"] = source });
            said = Compile(project);
            Check($"a {name} using of PurrNet is a use", said.Length == 1 && Manifest(project).Contains(url), Said(said));
        }

        // Empty dependencies, LF line endings
        var bare = Project("bare", "{\n  \"dependencies\": {}\n}\n", scripts);
        Compile(bare);
        Check("empty dependencies get PurrNet", Manifest(bare) == $"{{\n  \"dependencies\": {{\n    \"dev.purrnet.purrnet\": \"{url}\"\n  }}\n}}\n", Manifest(bare));

        // PurrNet's files in Assets: nothing added beside them, and what to do said
        var files = Project("files", Plain, new Dictionary<string, string>(scripts) { ["Assets/PurrNet/Runtime/PurrNet.Runtime.asmdef"] = "{ \"name\": \"PurrNet.Runtime\" }" });
        said = Compile(files);
        Check("PurrNet's files in Assets aren't joined by a package", Manifest(files) == Plain);
        Check("PurrNet's files in Assets are named", said.Length == 1 && said[0].GetMessage().Contains("Assets/PurrNet/Runtime") && said[0].GetMessage().Contains(url), Said(said));

        // PurrNet embedded in Packages: PurrInstall says what to do of it
        var embedded = Project("embedded", Plain, new Dictionary<string, string>(scripts) { ["Packages/PurrNet/package.json"] = "{ \"name\": \"dev.purrnet.purrnet\", \"version\": \"1.25.0\" }" });
        Compile(embedded);
        Check("an embedded PurrNet isn't joined by a git one", Manifest(embedded) == Plain);

        // Scripts that all live in an assembly of the project's own .asmdef, which references none of the package's
        // while PurrNet is missing (the generator is in every compile, from a folder of the package in no assembly):
        // PurrNet added, and said at its using, as for Assembly-CSharp's
        var own = Project("asmdef", Plain, new Dictionary<string, string>(scripts) {
            ["Assets/Game/Game.asmdef"] = "{ \"name\": \"Game\", \"references\": [\"PurrNet.Runtime\", \"PurrNet.Cheetah.Api\"] }" });
        said = Compile(own, asmdef: true);
        Check("an assembly of the project's own gets PurrNet added", Manifest(own).Contains(url), Manifest(own));
        Check("...and is told so, once, at its using", said.Length == 1 && said[0].Id == "PCS1200" && said[0].GetMessage().Contains("added PurrNet")
            && said[0].Location.GetLineSpan().Path.EndsWith("Mover.cs"), Said(said));
        // Compiled again before Unity has resolved it: said, with where to look, and the manifest left alone
        written = Manifest(own);
        said = Compile(own, asmdef: true);
        Check("...and again before Unity resolves it, the listed PurrNet is said", Manifest(own) == written && said.Length == 1 && said[0].GetMessage().Contains("Package Manager"), Said(said));
        // Once Unity has added PurrNet (packages-lock.json lists it), an assembly of its own that still can't see it
        // doesn't reference it: nothing is said beside its CS0246, and the manifest is left alone
        File.WriteAllText(Path.Combine(own, "Packages", "packages-lock.json"), "{\n  \"dependencies\": {\n    \"dev.purrnet.purrnet\": {\n      \"version\": \"" + url + "\"\n    }\n  }\n}\n");
        said = Compile(own, asmdef: true);
        Check("an assembly of the project's own in a project that has PurrNet is told nothing", said.IsEmpty && Manifest(own) == written, Said(said));
        // ...while Assembly-CSharp beside the installer's assembly (PurrNet too old for the package) still says it
        said = Compile(own);
        Check("...while beside the installer's assembly a PurrNet that can't be used is said", said.Length == 1 && said[0].GetMessage().Contains("Package Manager"), Said(said));
        // An assembly that references PurrNet is looked at no further, whatever its usings
        var referenced = Project("referenced", Plain, new Dictionary<string, string> { ["Assets/Game/Hud.cs"] = "using PurrNet.Cheetah;\npublic class Hud { }\n" });
        said = Compile(referenced, asmdef: true, purrnet: true);
        Check("an assembly that references PurrNet changes nothing", Manifest(referenced) == Plain && said.IsEmpty, Said(said));
        // An assembly with no using of PurrNet (a package's own): nothing
        var other = Project("other", Plain, new Dictionary<string, string> { ["Assets/Tool.cs"] = "using System;\npublic class Tool { }\n" });
        said = Compile(other, asmdef: true);
        Check("an assembly with no using of PurrNet changes nothing", Manifest(other) == Plain && said.IsEmpty, Said(said));

        // A compile that isn't Unity's (an IDE's): nothing
        var ide = Project("ide", Plain, scripts);
        said = Compile(ide, unity: false);
        Check("an IDE's compile changes nothing", Manifest(ide) == Plain && said.IsEmpty, Said(said));

        // What it costs a compile it's in that has nothing to do: in every compile of a project, from its folder in no
        // assembly. An assembly of 2,000 files with no using of PurrNet (a package's), and one that references
        // PurrNet; the driver alone (a generator that does nothing) beside it
        Measure();

        Console.WriteLine(failed == 0 ? "the installer's generator: every case holds" : $"the installer's generator: {failed} failed");
        return failed == 0 ? 0 : 1;
    }
}
