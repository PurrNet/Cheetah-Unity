using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using PurrNet.Cheetah.Unity;
using UnityEditor;
using UnityEngine;

namespace PurrNet.Cheetah.Editor
{
    // The builds of one match with others in it. The match takes builds from Watch and no longer from the project's own
    // build folder (PurrRunner.ReloadFrom), and only a build every machine has is put there. The host builds as ever.
    // A follower builds the host's edit from a private overlay, which Unity never imports.
    internal sealed class PurrPlayBuild : IDisposable
    {
        internal const int Limit = 8 * 1024 * 1024;
        const string Began = "PurrNet.Cheetah.PlayBegan", Lowered = "Library/Purr/csharp";
        static string Local => PurrLibrary.PlayFolder;
        // This editor's: a virtual player's build folder is the main editor's, which has matches of its own there
        static string Scratch => Path.Combine(PurrLibrary.OwnFolder, "Library", "Purr");
        readonly string root = Path.Combine(Scratch, "play-" + Guid.NewGuid().ToString("N"));
        internal string Watch => Path.Combine(root, "watch");
        string Staging => Path.Combine(root, "build");
        string Inputs => Path.Combine(Staging, "inputs");
        string Pending => Path.Combine(Watch, "pending");

        // Each of the game's sources written since Play began. Everyone in the match joined with the host's simulation,
        // so a file that isn't one of these is what a follower has too. One put back keeps being sent.
        static readonly HashSet<string> touched = new HashSet<string>();
        readonly List<string> names = new List<string>();
        readonly Task<Dictionary<string, Source>> joined; // A follower's sources as it joined, whatever it saves later
        readonly Task<string> packHash;
        readonly string layout, pack;
        string active, expected;
        int number;
        Process process;
        bool taken; // The edit is the main editor's build, staged with none made here

        // A source by its path from the project's folder, which a virtual player doesn't run in
        internal static string Full(string name) => Path.Combine(PurrSettings.ProjectFolder, name);

        sealed class Source
        {
            public byte[] bytes;
            public DateTime written;
        }

        internal static void PlayBegins()
        {
            touched.Clear();
            SessionState.SetString(Began, DateTime.UtcNow.Ticks.ToString());
        }

        // What matches before this one left: their libraries were open until the match let go of them
        internal static void Sweep()
        {
            if (!Directory.Exists(Scratch)) return;
            foreach (var folder in Directory.GetDirectories(Scratch, "play-*"))
            {
                try { Directory.Delete(folder, true); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { } // How Windows says a library is still open
            }
        }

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

        internal static string Game(string folder) => Newest(folder, "game-", PurrLibrary.LibrarySuffix);
        internal static string Pack(string folder) => Newest(folder, "pack-", "");
        internal static int PackNumber(string folder) => Pack(folder) is string file ? int.Parse(Path.GetFileName(file).Substring("pack-".Length)) : 0;
        internal static string Hash(string file)
        {
            if (file == null) return "";
            using var sha = SHA256.Create();
            using var stream = File.OpenRead(file);
            return Convert.ToBase64String(sha.ComputeHash(stream));
        }

        internal static string Layout(string folder) =>
            JsonUtility.FromJson<PurrSchema>(File.ReadAllText(Path.Combine(folder, "schema.json"))).hash;

        internal static string Identity(string folder)
        {
            const string prefix = "#define PURR_SIMULATION_ID \"";
            foreach (var line in File.ReadLines(Path.Combine(folder, "gen", "game_identity.c")))
                if (line.StartsWith(prefix, StringComparison.Ordinal) && line.Length == prefix.Length + 65)
                    return line.Substring(prefix.Length, 64);
            throw new InvalidDataException("the build has no simulation identity. Rebuild it with the same purr in both editors");
        }

        // A source file's bytes. An IDE saving it, or a virus scanner, has it to itself for a moment: waited for
        internal static byte[] Read(string path)
        {
            for (var wait = Stopwatch.StartNew(); ;)
            {
                try { return File.ReadAllBytes(path); }
                catch (IOException e) when (!(e is FileNotFoundException) && !(e is DirectoryNotFoundException) && wait.ElapsedMilliseconds < 2000)
                {
                    Thread.Sleep(20);
                }
            }
        }

        // Only project files Unity imported and analyzer outputs: what another editor may name
        internal static IEnumerable<string> Sources()
        {
            foreach (var path in AssetDatabase.GetAllAssetPaths())
                if (path.StartsWith("Assets/", StringComparison.Ordinal) && path.EndsWith(".purr", StringComparison.Ordinal)
                    && File.Exists(Full(path))) yield return path;
            if (!Directory.Exists(Full(Lowered))) yield break;
            foreach (var path in Directory.EnumerateFiles(Full(Lowered), "*.purr")) yield return Lowered + "/" + Path.GetFileName(path);
        }

        internal PurrPlayBuild(bool host, PurrSchema running = null)
        {
            layout = running?.hash ?? Layout(Local);
            // Unknown while a build is on its way or the last one failed: what is there then isn't what the match runs
            active = PurrBuild.Building || PurrOptimizedPlay.Building || PurrBuild.HasErrors ? "" : Identity(Local);
            Directory.CreateDirectory(Watch);
            var opening = pack = Pack(Local);
            packHash = Task.Run(() => Hash(opening));
            names.AddRange(Sources());
            if (!host)
            {
                joined = Task.Run(() =>
                {
                    var sources = new Dictionary<string, Source>();
                    foreach (var name in names)
                        sources[name] = new Source { written = File.GetLastWriteTimeUtc(Full(name)), bytes = Read(Full(name)) };
                    return sources;
                });
            }
        }

        void Stage(string folder)
        {
            if (Layout(folder) != layout)
                throw new InvalidDataException("a field, type, scene or prefab changed. Only code inside methods can change while others are in the match");
            var now = Pack(folder);
            if (now != pack && Hash(now) != packHash.Result)
                throw new InvalidDataException("a simulation asset changed. Only code inside methods can change while others are in the match");
            File.Copy(Game(folder), Pending, true);
        }

        // The build that just ended, as the edit to send: null where the match runs it already. Read now and not when
        // it is sent, which can wait for a person: what is saved meanwhile is another build's.
        internal byte[] Prepare()
        {
            // An external save and Unity's later import can both finish a build for the same edit
            expected = Identity(Local);
            if (expected == active) return null;
            Stage(Local);
            long.TryParse(SessionState.GetString(Began, ""), out var began);
            using var stream = new MemoryStream();
            using (var zip = new DeflateStream(stream, System.IO.Compression.CompressionLevel.Fastest, true))
            using (var writer = new BinaryWriter(zip))
            {
                writer.Write(Encoding.ASCII.GetBytes(expected));
                var total = 0L;
                foreach (var path in names)
                {
                    if (File.GetLastWriteTimeUtc(path).Ticks >= began) touched.Add(path);
                    if (!touched.Contains(path)) continue;
                    if (!File.Exists(path)) throw new InvalidDataException($"{path} was removed. Files can't be removed while others are in the match");
                    var bytes = Read(path);
                    total += bytes.Length;
                    if (total > Limit) throw new InvalidDataException("the files changed since Play began are over 8 MB. Start Play again");
                    var name = Encoding.UTF8.GetBytes(path);
                    if (name.Length > ushort.MaxValue) throw new InvalidDataException($"the path {path} is too long. Shorten it and start Play again");
                    writer.Write((ushort)name.Length);
                    writer.Write(name);
                    writer.Write(bytes.Length);
                    writer.Write(bytes);
                }
                writer.Write((ushort)0);
            }
            if (stream.Length > Limit) throw new InvalidDataException("the files changed since Play began are over 8 MB. Start Play again");
            return stream.ToArray();
        }

        // The simulation the edit makes, as it is asked about (PurrRemotePlay, Ask)
        internal byte[] Expected => Encoding.ASCII.GetBytes(expected ?? "");

        // Whether the edit asked about is this virtual player's own main editor's: the same project on the same
        // machine, so nobody has to be asked, and what runs is the build that editor made
        internal static bool IsMains(ArraySegment<byte> identity)
        {
            if (!PurrLibrary.IsVirtualPlayer || identity.Count != 64) return false;
            try { return Identity(Local) == Encoding.ASCII.GetString(identity.Array, identity.Offset, identity.Count); }
            catch (Exception e) when (e is IOException || e is InvalidDataException || e is UnauthorizedAccessException) { return false; }
        }

        // The main editor's last build, where it is the edit: false where it isn't, or a newer one is being written
        bool TakeMains()
        {
            if (!PurrLibrary.IsVirtualPlayer || Identity(Local) != expected) return false;
            Stage(Local);
            return Identity(Local) == expected;
        }

        // A follower builds what the host sent: the host's files over its own as they were when it joined. `mains`: it
        // was accepted as the main editor's own (IsMains), so nothing else is built or run.
        internal void Start(Stream stream, bool mains = false)
        {
            taken = false;
            if (Directory.Exists(Inputs)) Directory.Delete(Inputs, true);
            Directory.CreateDirectory(Inputs);
            var sources = joined.GetAwaiter().GetResult();
            stream.Position = 0;
            using var zip = new DeflateStream(stream, CompressionMode.Decompress, true);
            using var reader = new BinaryReader(zip, Encoding.UTF8);
            expected = Encoding.ASCII.GetString(reader.ReadBytes(64));
            if (TakeMains())
            {
                taken = true;
                return;
            }
            if (mains) throw new InvalidDataException("the main editor has a newer build. Save again to send that one");
            var left = Limit;
            var seen = new HashSet<string>();
            for (var length = reader.ReadUInt16(); length != 0; length = reader.ReadUInt16())
            {
                var name = Encoding.UTF8.GetString(reader.ReadBytes(length));
                if (!sources.ContainsKey(name) || !seen.Add(name))
                    throw new InvalidDataException("the host changed a file this project doesn't have. Sync both projects and start Play again");
                var count = reader.ReadInt32();
                if (count < 0 || count > left) throw new InvalidDataException("the host's edit is malformed");
                left -= count;
                var text = reader.ReadBytes(count);
                if (text.Length != count) throw new EndOfStreamException("the host's edit is malformed");
                Overlay(name, text);
            }
            foreach (var source in sources)
                if (!seen.Contains(source.Key) && File.GetLastWriteTimeUtc(Full(source.Key)) != source.Value.written)
                    Overlay(source.Key, source.Value.bytes);
            process = Run(Staging, Path.Combine(root, "compile.log"));
        }

        // purr's build of the project with `files` in place of its own, in a folder of its own
        internal static Process Run(string staging, string log, Dictionary<string, byte[]> files)
        {
            var inputs = Path.Combine(staging, "inputs");
            if (Directory.Exists(inputs)) Directory.Delete(inputs, true);
            Directory.CreateDirectory(inputs);
            foreach (var one in files) Put(inputs, one.Key, one.Value);
            return Run(staging, log);
        }

        static Process Run(string staging, string log)
        {
            var purr = PurrSettings.Find(out var why);
            if (purr == null) throw new InvalidOperationException(why);
            var info = new ProcessStartInfo
            {
                FileName = purr,
                Arguments = "unity Assets -o \"" + staging + "\" --assets Assets --once --dev" + PurrOptimizedPlay.Flags,
                WorkingDirectory = PurrSettings.ProjectFolder,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            info.EnvironmentVariables["PURR_PLAY_INPUTS"] = "1";
            info.EnvironmentVariables["PURR_NO_UPDATE_CHECK"] = "1";
            info.EnvironmentVariables["PURR_BUILD_LOG"] = log;
            return Process.Start(info);
        }

        void Overlay(string name, byte[] text) => Put(Inputs, name, text);

        static void Put(string inputs, string name, byte[] text)
        {
            var path = Path.Combine(inputs, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, text);
        }

        internal bool Built()
        {
            if (taken)
            {
                taken = false;
                return true;
            }
            if (process == null || !process.HasExited) return false;
            var code = process.ExitCode;
            Stop();
            if (code != 0) throw new InvalidOperationException($"the edit didn't build. See {Path.Combine(root, "compile.log")}");
            if (Identity(Staging) != expected)
                throw new InvalidDataException("the edit builds a different simulation here. Sync both projects, use the same purr and start Play again");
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
            // Housekeeping cannot cancel a commit the match can already see
            try { if (number > 2) File.Delete(Numbered(number - 2)); }
            catch (IOException) { }
        }

        internal void Stop()
        {
            taken = false;
            if (process == null) return;
            try { if (!process.HasExited) process.Kill(); }
            catch (InvalidOperationException) { } // Exited between checking and stopping.
            finally { process.Dispose(); process = null; }
        }

        public void Dispose() => Stop(); // Its folder goes when the match has let go of it (Sweep)
    }
}
