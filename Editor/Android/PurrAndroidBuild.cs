using System.IO;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using PurrNet.Simulation.Unity;

namespace PurrNet.Simulation.Editor
{
    // An Android player's game, into the Gradle project Unity makes for it: the library purr built for each of the
    // player's CPUs (purr unity --android: the game with purr's host in it, and its pack), with the libraries the
    // game's own C links, among the app's native libraries, where the system finds it by its name; and the
    // permission a match needs to reach other machines. An assembly of its own, compiled only while Android is the
    // build target: Unity's Android editor code is there only with its Android module.
    public sealed class PurrAndroidBuild : IPostGenerateGradleAndroidProject
    {
        public int callbackOrder => 0;

        public void OnPostGenerateGradleAndroidProject(string path)
        {
            if (!PurrPlayerBuild.HasGame) return;
            var built = Path.Combine(PurrPlayerBuild.FolderOf(BuildTarget.Android), "android");
            var placed = 0;
            foreach (var (architecture, abi) in PurrPlayerBuild.AndroidCpus)
            {
                if ((PlayerSettings.Android.targetArchitectures & architecture) == 0) continue;
                var from = Path.Combine(built, abi);
                if (!File.Exists(Path.Combine(from, PurrLibrary.AndroidLibrary)))
                {
                    throw new BuildFailedException($"Purr: purr built no {PurrLibrary.AndroidLibrary} for {abi} in {from}, so the player would start with no game: the Console says what purr said as this build began.");
                }
                var into = Path.Combine(path, "src", "main", "jniLibs", abi);
                Directory.CreateDirectory(into);
                foreach (var file in Directory.GetFiles(from, "*.so")) File.Copy(file, Path.Combine(into, Path.GetFileName(file)), true);
                placed++;
            }
            if (placed == 0)
            {
                throw new BuildFailedException("Purr: the player is for none of the CPUs purr builds Android games for (ARM64, x86-64): in Player Settings > Other Settings > Target Architectures, turn ARM64 on, with the IL2CPP scripting backend.");
            }
            Internet(Path.Combine(path, "src", "main", "AndroidManifest.xml"));
        }

        // A match reaches its server, its room's relay and the other players over the network, which an Android app
        // may only with this permission. Unity adds it where it sees C# that uses the network, and purr's is native.
        static void Internet(string manifest)
        {
            if (!File.Exists(manifest)) return;
            var text = File.ReadAllText(manifest);
            if (text.Contains("android.permission.INTERNET")) return;
            var at = text.IndexOf("<application", System.StringComparison.Ordinal);
            if (at < 0) return;
            File.WriteAllText(manifest, text.Insert(at, "<uses-permission android:name=\"android.permission.INTERNET\" />\n  "));
        }
    }
}
