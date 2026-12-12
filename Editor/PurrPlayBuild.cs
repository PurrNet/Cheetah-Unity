using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using PurrNet.Simulation.Unity;
using UnityEngine;

namespace PurrNet.Simulation.Editor
{
    // One isolated watch directory per Play. Only a committed library ever gets a numbered name in it.
    // The host builds normally. The follower's compiler sees a private overlay, never imported by Unity.
    internal sealed class PurrPlayBuild : IDisposable
    {
        internal const int Limit = 8 * 1024 * 1024;
        static string Local => PurrLibrary.BuildFolder;
        readonly string root = Path.Combine(Local, "play-" + Guid.NewGuid().ToString("N"));
        internal string Watch => Path.Combine(root, "watch");
        string Staging => Path.Combine(root, "build");
        string Inputs => Path.Combine(Staging, "inputs");
        string Pending => Path.Combine(Watch, "pending");
        readonly Dictionary<string, string> originals = new Dictionary<string, string>();
        readonly string layout, pack;
        string active, expected;
        int number = 1;
        Process process;

        static string Newest(string folder, string prefix, string suffix)
        {
            var newest = 0;
            string file = null;
            foreach (var path in Directory.EnumerateFiles(folder, prefix + "*" + suffix))
            {
                var name = Path.GetFileName(path);
                if (int.TryParse(name.Substring(prefix.Length, name.Length - prefix.Length - suffix.Length), out var n) && n > newest)
                {
                    newest = n;
                    file = path;
                }
            }
            return file;
        }

        static string Game(string folder) => Newest(folder, "game-", PurrLibrary.LibrarySuffix);
        static string Pack(string folder) => Newest(folder, "pack-", "");
        static string Hash(string file)
        {
            if (file == null) return "";
            using var sha = SHA256.Create();
            using var stream = File.OpenRead(file);
            return Convert.ToBase64String(sha.ComputeHash(stream));
        }

        static string Layout(string folder) =>
            JsonUtility.FromJson<PurrSchema>(File.ReadAllText(Path.Combine(folder, "schema.json"))).hash;

        static string Identity(string folder)
        {
            const string prefix = "#define PURR_SIMULATION_ID \"";
            foreach (var line in File.ReadLines(Path.Combine(folder, "gen", "game_identity.c")))
                if (line.StartsWith(prefix, StringComparison.Ordinal) && line.Length == prefix.Length + 65)
                    return line.Substring(prefix.Length, 64);
            throw new InvalidDataException("Rebuild the simulation with the same purr in both editors.");
        }

        internal PurrPlayBuild()
        {
            layout = Layout(Local);
            active = Identity(Local);
            Directory.CreateDirectory(Watch);
            File.Copy(Game(Local), Numbered(1));
            var assets = Pack(Local);
            pack = Hash(assets);
            if (assets != null) File.Copy(assets, Path.Combine(Watch, "pack-1"));
            // Only project files Unity imported and analyzer outputs that already existed when Play began.
            foreach (var path in UnityEditor.AssetDatabase.GetAllAssetPaths())
                if (path.StartsWith("Assets/", StringComparison.Ordinal) && path.EndsWith(".purr", StringComparison.Ordinal)
                    && File.Exists(path)) originals[path] = Hash(path);
            const string lowered = "Library/Purr/csharp";
            if (Directory.Exists(lowered))
                foreach (var path in Directory.EnumerateFiles(lowered, "*.purr")) originals[path.Replace('\\', '/')] = Hash(path);
        }

        void Stage(string folder)
        {
            if (Layout(folder) != layout || Hash(Pack(folder)) != pack)
                throw new InvalidDataException("The layout or asset pack changed. Sync the project and start Play again.");
            File.Copy(Game(folder), Pending, true);
        }

        // Every revision is relative to the initial checkout, so reverting a method and superseding an edit work
        // without applying a chain of patches. The receiver resolves each name against its own original set.
        internal byte[] Prepare()
        {
            // An external save and Unity's later import can both finish a build for the same edit. A second
            // publication would replay that edit even while the developer is already undoing it.
            expected = Identity(Local);
            if (expected == active) return null;
            Stage(Local);
            using var stream = new MemoryStream();
            using (var zip = new DeflateStream(stream, System.IO.Compression.CompressionLevel.Fastest, true))
            using (var writer = new BinaryWriter(zip))
            {
                writer.Write(Encoding.ASCII.GetBytes(expected));
                int total = 0;
                foreach (var item in originals)
                {
                    if (Hash(item.Key) == item.Value) continue;
                    var size = new FileInfo(item.Key).Length;
                    if (size > Limit - total) throw new InvalidDataException("Changes exceed 8 MiB. Sync the project and restart Play.");
                    var bytes = File.ReadAllBytes(item.Key);
                    total += bytes.Length;
                    var name = Encoding.UTF8.GetBytes(item.Key);
                    if (name.Length > ushort.MaxValue) throw new InvalidDataException("Shorten the source path and restart Play.");
                    writer.Write((ushort)name.Length);
                    writer.Write(name);
                    writer.Write(bytes.Length);
                    writer.Write(bytes);
                }
                writer.Write((ushort)0);
            }
            if (stream.Length > Limit) throw new InvalidDataException("Changes exceed 8 MiB. Sync the project and restart Play.");
            return stream.ToArray();
        }

        internal void Start(MemoryStream stream)
        {
            if (Directory.Exists(Inputs)) Directory.Delete(Inputs, true);
            Directory.CreateDirectory(Inputs);
            stream.Position = 0;
            using var zip = new DeflateStream(stream, CompressionMode.Decompress, true);
            using var reader = new BinaryReader(zip, Encoding.UTF8);
            expected = Encoding.ASCII.GetString(reader.ReadBytes(64));
            var left = Limit;
            var seen = new HashSet<string>();
            for (var length = reader.ReadUInt16(); length != 0; length = reader.ReadUInt16())
            {
                var name = Encoding.UTF8.GetString(reader.ReadBytes(length));
                if (!originals.ContainsKey(name) || !seen.Add(name))
                    throw new InvalidDataException("The projects have different sources. Sync and restart Play.");
                var count = reader.ReadInt32();
                if (count < 0 || count > left) throw new InvalidDataException("Invalid simulation edit size.");
                left -= count;
                var text = reader.ReadBytes(count);
                if (text.Length != count) throw new EndOfStreamException();
                var path = Path.Combine(Inputs, name);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, text);
            }
            var purr = PurrSettings.Find(out var why);
            if (purr == null) throw new InvalidOperationException(why);
            var info = new ProcessStartInfo
            {
                FileName = purr,
                Arguments = "unity Assets -o \"" + Staging + "\" --assets Assets --once",
                WorkingDirectory = PurrSettings.ProjectFolder,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            info.EnvironmentVariables["PURR_PLAY_INPUTS"] = "1";
            info.EnvironmentVariables["PURR_NO_UPDATE_CHECK"] = "1";
            info.EnvironmentVariables["PURR_BUILD_LOG"] = Path.Combine(root, "compile.log");
            process = Process.Start(info);
        }

        internal bool Built()
        {
            if (process == null || !process.HasExited) return false;
            var code = process.ExitCode;
            Stop();
            if (code != 0) throw new InvalidOperationException($"The host's edit failed to build. Check {Path.Combine(root, "compile.log")}.");
            if (Identity(Staging) != expected)
                throw new InvalidDataException("The simulation differs from the host's. Sync sources and toolchains and restart Play.");
            Stage(Staging);
            return true;
        }

        string Numbered(int n) => Path.Combine(Watch, "game-" + n + PurrLibrary.LibrarySuffix);

        internal void Commit()
        {
            File.Move(Pending, Numbered(number + 1));
            active = expected;
            number++;
            PurrRunner.CheckBuild();
            // Housekeeping cannot cancel a commit the embed can already see.
            try { if (number > 2) File.Delete(Numbered(number - 2)); }
            catch (IOException) { }
        }

        internal void Stop()
        {
            if (process == null) return;
            try { if (!process.HasExited) process.Kill(); }
            catch (InvalidOperationException) { } // Exited between checking and stopping.
            finally { process.Dispose(); process = null; }
        }

        public void Dispose()
        {
            Stop();
            try { Directory.Delete(root, true); }
            catch (IOException) { } // A process ending with Play can still hold its scratch files.
        }
    }
}
