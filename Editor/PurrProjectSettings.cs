using System;
using System.IO;
using PurrNet.Cheetah.Unity;
using UnityEditor;
using UnityEngine;

namespace PurrNet.Cheetah.Editor
{
    // Project-wide simulation settings kept in ProjectSettings/PurrCheetahProject.asset (checked into source
    // control). In a file of its name: Unity reads a saved object of a class back only where its script has the class's
    // name. Not written to disk unless changed and saved in Project Settings > PurrNet Cheetah.
    [FilePath("ProjectSettings/PurrCheetahProject.asset", FilePathAttribute.Location.ProjectFolder)]
    public sealed class PurrProjectSettings : ScriptableSingleton<PurrProjectSettings>
    {
        [Tooltip("PurrNet project public key for matches on PurrLay that don't use a PurrNet transport. Leave empty to use PurrServices' linked key, or the shared test relay.")]
        public string projectKey = "";

        // What the linked project is called on purrnet.dev (PurrAccount), "" for a key typed in
        [SerializeField] internal string projectName = "";

        // Not decided (ProjectDefault) in a project from before the setting: its matches stay Player Hosted
        [SerializeField] PurrHostingMode hostingMode;
        // ...and a new project, while nobody picked a mode
        [SerializeField] bool consensusOnceLinked;

        [Tooltip("PurrLay region for new Consensus rooms, such as france. Leave empty for the region that answers first.")]
        public string region = "";

        /// <summary>How others join the matches of runners that set no Hosting Mode of their own.</summary>
        public PurrHostingMode Hosting
        {
            get
            {
                if (hostingMode == PurrHostingMode.ProjectDefault && !consensusOnceLinked && !PurrSettings.OnlyReads && IsNew())
                {
                    consensusOnceLinked = true;
                    Save();
                }
                if (hostingMode != PurrHostingMode.ProjectDefault) return hostingMode;
                // Consensus takes only a linked project's public key
                var linked = consensusOnceLinked && (PurrProjectKey.Clean(projectKey) ?? PurrProjectKey.FromPurrServices(false)) is string key
                    && key.StartsWith("pk_pub_", StringComparison.Ordinal);
                return linked ? PurrHostingMode.Consensus : PurrHostingMode.PlayerHosted;
            }
            set => hostingMode = value;
        }

        // A project the package has just come to, with nothing simulated yet: Player Hosted until a project is linked, so
        // its rooms open on the shared test relay, and Consensus from then on. With scripts that don't compile its
        // classes aren't known, and nothing is decided
        static bool IsNew()
        {
            if (File.Exists(GetFilePath()) || EditorUtility.scriptCompilationFailed || EditorApplication.isCompiling) return false;
            foreach (var type in TypeCache.GetTypesDerivedFrom<MonoBehaviour>())
            {
                for (var of = type.BaseType; of != null; of = of.BaseType)
                {
                    if (of.FullName == "PurrNet.Cheetah.SimulatedIdentity" && !type.Assembly.GetName().Name.StartsWith("PurrNet.Cheetah", StringComparison.Ordinal)) return false;
                }
            }
            return Directory.GetFiles(Application.dataPath, "*.purr", SearchOption.AllDirectories).Length == 0;
        }

        public void Save()
        {
            Save(true);
        }

        [InitializeOnLoadMethod]
        static void Hook()
        {
            PurrNet.Cheetah.Unity.PurrRunner.FindProjectKey = () => instance.projectKey;
            PurrNet.Cheetah.Unity.PurrRunner.FindHosting = () => (instance.Hosting, instance.region);
            if (!PurrSettings.OnlyReads) EditorApplication.delayCall += () => _ = instance.Hosting; // Before the project's first class is written
        }
    }
}
