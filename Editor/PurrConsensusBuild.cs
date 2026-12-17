using System;
using System.Globalization;
using System.IO;
using PurrNet.Cheetah.Unity;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace PurrNet.Cheetah.Editor
{
    // Read the release compilation, even when building for another system. The Editor's
    // simulation may differ under #if DEBUG. An older tool can leave a stale file behind.
    internal static class PurrConsensusBuild
    {
        // Unity may reuse a scene without calling OnProcessScene. Store
        // positive matches beside the platform's build, outside staging.
        // The dependency hash also changes when a nested prefab changes.
        static string Stamp(string folder, string scene) =>
            Path.Combine(folder, "hosted", Hash128.Compute(scene.Replace('\\', '/')).ToString());

        internal static void RecordScene(string folder, string scene, bool hosted)
        {
            if (string.IsNullOrEmpty(scene)) return;
            var file = Stamp(folder, scene);
            if (hosted)
            {
                var hash = AssetDatabase.GetAssetDependencyHash(scene);
                if (hash.isValid)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(file));
                    File.WriteAllText(file, hash.ToString());
                    return;
                }
            }
            if (File.Exists(file)) File.Delete(file);
        }

        internal static bool ReusedScene(string folder, string[] scenes)
        {
            if (scenes == null || !Directory.Exists(Path.Combine(folder, "hosted"))) return false;
            foreach (var scene in scenes)
            {
                var file = Stamp(folder, scene);
                if (!File.Exists(file)) continue;
                var hash = AssetDatabase.GetAssetDependencyHash(scene);
                if (hash.isValid && File.ReadAllText(file) == hash.ToString()) return true;
            }
            return false;
        }

        internal static (string build, int maxPlayers) Read(string folder)
        {
            var path = Path.Combine(folder, "player.simulation");
            const string update = "Purr: hosted consensus needs the player's simulation ID and capacity. " +
                                  "Update purr in Project Settings > PurrNet Cheetah and rebuild the player.";
            string[] lines;
            string tool;
            try
            {
                lines = File.ReadAllLines(path);
                tool = File.ReadAllText(Path.Combine(folder, PurrLibrary.MadeByFile));
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                throw new BuildFailedException(update + " " + ex.Message);
            }
            if (lines.Length != 3 || lines[0].Length != 64 || tool.Length == 0 || lines[2] != tool ||
                !int.TryParse(lines[1], NumberStyles.None, CultureInfo.InvariantCulture, out var players))
                throw new BuildFailedException(update);
            bool nonzero = false;
            foreach (char c in lines[0])
            {
                if (!(c >= '0' && c <= '9' || c >= 'a' && c <= 'f')) throw new BuildFailedException(update);
                nonzero |= c != '0';
            }
            if (!nonzero) throw new BuildFailedException(update);
            if (players < 2)
                throw new BuildFailedException("Purr: set maxPlayers to at least 2 for hosted consensus and rebuild the player.");
            return (lines[0], Math.Min(players, 8));
        }
    }
}
