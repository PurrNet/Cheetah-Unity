// The installer's assembly is on every platform and referenced by Assembly-CSharp, so the generator beside it runs in
// the compile of the project's own scripts (Generator~/PurrInstallManifest.cs); what it holds is the editor's alone
#if UNITY_EDITOR
using System.Linq;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;
using UnityEngine;

namespace PurrNet.Cheetah.Install
{
    /// <summary>
    /// Adds PurrNet to a project that added PurrNet Cheetah and has none: a package can't name another by a git
    /// address, so Unity doesn't. The rest of the package compiles once PurrNet is there, and this only until then
    /// (both by their .asmdef's define, PURR_PURRNET). A project whose own scripts already use PurrNet doesn't
    /// compile until PurrNet is there, so Unity runs none of this: the generator in every compile
    /// (Installer/PurrNet.Cheetah.Install.Generator.dll, Generator~/PurrInstallManifest.cs) adds `Url` to the manifest inside
    /// that compile. notes/unity/install-purrnet.md.
    /// </summary>
    [InitializeOnLoad]
    static class PurrInstall
    {
        const string Name = "dev.purrnet.purrnet";
        // The stable 1.26 branch predates Consensus. Only new installations use this tested transport. The generator
        // has this line as Generator~/build.mjs copies it (PurrInstallUrl.g.cs), so it is the one address both add: a change
        // here is built into the generator again, which `build.mjs --check` holds to
        const string Url = "https://github.com/PurrNet/PurrNet.git?path=/Assets/PurrNet#v1.27.0-beta.13";
        const string Asked = "PurrNet.Cheetah.Install.Asked"; // Once an editor session: a failure is said once
        const string ByHand = "Add it in Window > Package Manager, with + > Install package from git URL: " + Url;

        static AddRequest adding;
        static int progress;

        static PurrInstall()
        {
            if (SessionState.GetBool(Asked, false)) return;
            SessionState.SetBool(Asked, true);
            EditorApplication.delayCall += Begin;
        }

        static void Begin()
        {
            var has = UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages().FirstOrDefault(package => package.name == Name);
            if (has != null)
            {
                Debug.LogError($"PurrNet Cheetah needs PurrNet 1.26 or newer, and this project has {has.version}. Update it in Window > Package Manager.");
                return;
            }
            // PurrNet's files in Assets: a second PurrNet beside them wouldn't compile
            var files = CompilationPipeline.GetAssemblyDefinitionFilePathFromAssemblyName("PurrNet.Runtime");
            if (!string.IsNullOrEmpty(files))
            {
                Debug.LogError($"PurrNet Cheetah needs PurrNet as a package, and this project has its files at {files}. Remove that folder. {ByHand}");
                return;
            }
            adding = Client.Add(Url);
            progress = Progress.Start("Adding PurrNet", "PurrNet Cheetah needs it", Progress.Options.Indefinite);
            EditorApplication.update += Wait;
        }

        static void Wait()
        {
            if (!adding.IsCompleted) return;
            EditorApplication.update -= Wait;
            bool added = adding.Status == StatusCode.Success;
            Progress.Finish(progress, added ? Progress.Status.Succeeded : Progress.Status.Failed);
            if (!added) Debug.LogError($"PurrNet Cheetah needs PurrNet, and adding it failed: {adding.Error?.message} {ByHand}");
        }
    }
}
#endif
