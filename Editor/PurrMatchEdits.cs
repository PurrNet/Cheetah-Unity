using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using PurrNet.Cheetah.Unity;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace PurrNet.Cheetah.Editor
{
    // Edits in every editor of a match whose messages go over its own connection (purr/share.h, notes/unity/shared-play.md):
    // a Consensus room, where every player's go in, and a match of the runner's own that one of its players hosts, where the
    // host's do. Who can take one, and when it goes in, is the match's to say. This builds, asks and puts builds in.
    // A match over PurrNet's network that a player hosts is PurrRemotePlay's.
    [InitializeOnLoad]
    internal sealed class PurrMatchEdits
    {
        enum Told : uint { Nothing, Hold, Release, Ask, Build, Swap, Drop, Note, Warn, Runs }
        enum Word : uint { Accept = 1, Decline, Offer, Ready, Failed, Applied }
        const int IdentitySize = 64, KeptMost = 8;
        const string Only = "Only code inside methods can change while others are in the match";

        static PurrMatchEdits current;
        // The match takes the builds it is told to, and no longer the project's as they come
        internal static bool Active => current != null && current.held;
        // The project isn't built while another player's edit is, or one of its own joined with theirs
        internal static bool HoldBuild => Active && current.process != null;
        internal static bool Asking => current != null && current.asking;
        internal static bool Room => current != null && current.room;
        // Its prefabs and scenes are the match's again
        internal static bool RunsTheProject => Active && current.newest != null && current.newest.identity == current.running;

        static PurrMatchEdits()
        {
            PurrRunner.Stopped += runner => { if (current?.runner == runner) Close(); };
            AssemblyReloadEvents.beforeAssemblyReload += Close;
            EditorApplication.playModeStateChanged += change =>
            {
                if (change != PlayModeStateChange.ExitingEditMode || PurrLibrary.IsVirtualPlayer) return;
                try { if (Directory.Exists(Kept)) Directory.Delete(Kept, true); }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { } // Each is found by what it is
            };
            EditorApplication.update += Tick;
        }

        static void Tick()
        {
            var runner = EditorApplication.isPlaying ? PurrRunner.current : null;
            if (runner == null || !runner.running || runner.network is IPlayLink)
            {
                Close();
                return;
            }
            if (current != null && current.runner != runner) Close();
            try
            {
                current ??= new PurrMatchEdits(runner);
                current.Update();
            }
            catch (Exception e)
            {
                // Nothing here may stop the match: this edit isn't taken in, and the next save tries again
                Debug.LogWarning($"Purr: can't share edits just now: {e.Message}");
                current?.Fail(e.Message);
            }
        }

        static void Close()
        {
            if (current == null) return;
            var ended = current;
            current = null;
            PurrEditsPrompt.Dismiss();
            ended.StopProcess();
            if (ended.runner == null) return;
            ended.runner.ShareEdits(null, false);
            if (ended.held) ended.runner.ReloadFrom(null);
        }

        // The project was built while its game plays. False where the match takes it by itself.
        internal static bool Built()
        {
            if (current == null) return false;
            current.look = true;
            return current.held;
        }

        internal static void Answer(bool yes, bool always)
        {
            if (!Asking) return;
            if (yes && always)
            {
                PurrSettings.instance.takeHostEdits = true;
                PurrSettings.instance.Save();
            }
            current.asking = false;
            current.declined = !yes;
            current.Say(yes ? Word.Accept : Word.Decline);
        }

        // A build of the game: what it was made of, and its library, kept where this machine's other editors of the
        // project (virtual players) find it too
        sealed class Code
        {
            public string identity, layout, pack;
            public Dictionary<string, byte[]> files;
        }

        static string Kept => Path.Combine(PurrSettings.ProjectFolder, "Library", "Purr", "edits");
        static string KeptAt(string identity) => Path.Combine(Kept, identity);
        static string KeptLibrary(string identity) => Path.Combine(KeptAt(identity), "game" + PurrLibrary.LibrarySuffix);

        readonly PurrRunner runner;
        readonly string root = Path.Combine(PurrLibrary.OwnFolder, "Library", "Purr", "play-" + Guid.NewGuid().ToString("N"));
        string Watch => Path.Combine(root, "watch");
        string Staging => Path.Combine(root, "build");

        readonly Dictionary<string, Code> codes = new Dictionary<string, Code>();
        readonly List<string> order = new List<string>(); // The one used longest ago first
        Code newest;                     // The project's last build
        Dictionary<string, byte[]> last; // The project's files as they last were in the match
        bool look = true, held, room, asking, declined, swapping, sent, displaces;
        string running, swaps, looked;
        string coming; // Another's edit under way: `sent` with its files, or for this project to have by itself
        int number, pack, taken;

        // This editor's own edit that isn't in yet, and the project's files each of them was made of
        string offered;
        readonly Dictionary<string, Dictionary<string, byte[]>> offers = new Dictionary<string, Dictionary<string, byte[]>>();

        // What is being built apart from the project: another's edit, or this one's joined with what the match has
        Process process;
        string makes;     // Another's: what it has to come to. null for one joined here
        Code makesOver, makesOf;
        Dictionary<string, byte[]> makesFiles;
        readonly List<string> overwritten = new List<string>();
        (string identity, byte[] files)? wanted; // Another's, once nothing else is being built

        PurrMatchEdits(PurrRunner runner)
        {
            this.runner = runner;
            runner.ShareEdits(Machine, PurrSettings.instance.takeHostEdits);
        }

        // The same for every editor of this project on this machine, which take each other's builds with nobody asked
        static string Machine
        {
            get
            {
                using var sha = SHA256.Create();
                return Hex(sha.ComputeHash(Encoding.UTF8.GetBytes(SystemInfo.deviceUniqueIdentifier + "\n" + PurrSettings.ProjectFolder)));
            }
        }

        static string Hex(byte[] bytes) => BitConverter.ToString(bytes, 0, 16).Replace("-", "").ToLowerInvariant();

        bool Say(Word word, byte[] bytes = null) => runner.SayOfEdits((uint)word, bytes);
        void Fail(string why) => Say(Word.Failed, Encoding.UTF8.GetBytes(why));

        void Update()
        {
            // Alone nothing is shared, and nothing is read
            var alone = runner.status.server != 0 && runner.status.open == 0 && runner.status.consensus == 0;
            if (look && (held || !alone) && !PurrBuild.Building && !PurrOptimizedPlay.Building)
            {
                look = false;
                // A build that failed leaves the last one's files, which are read as it ends
                if (!PurrBuild.HasErrors) newest = Project();
            }
            uint told;
            while ((told = runner.ToldOfEdits(out var bytes)) != 0) Hear((Told)told, bytes);
            if (!held) return;
            if (swapping && !room && runner.buildsTaken > taken)
            {
                swapping = false;
                running = swaps;
                Say(Word.Applied);
                Went();
            }
            if (declined && PurrSettings.instance.takeHostEdits) // Yes after all, in Project Settings
            {
                declined = false;
                Say(Word.Accept);
            }
            if (process != null && process.HasExited) Made();
            if (process == null && wanted != null && !PurrBuild.Building && !PurrOptimizedPlay.Building)
            {
                var (identity, files) = wanted.Value;
                wanted = null;
                Follow(identity, files);
            }
            Offer();
        }

        void Hear(Told told, byte[] bytes)
        {
            switch (told)
            {
                case Told.Hold:
                    held = true;
                    room = bytes.Length > IdentitySize;
                    running = Encoding.ASCII.GetString(bytes, 0, IdentitySize);
                    Forget();
                    offers.Clear();
                    number = 0;
                    pack = PurrPlayBuild.PackNumber(PurrLibrary.PlayFolder);
                    if (Directory.Exists(Watch)) Directory.Delete(Watch, true);
                    Directory.CreateDirectory(Watch);
                    runner.ReloadFrom(Watch);
                    last = Find(running)?.files;
                    break;
                case Told.Release:
                    held = room = asking = declined = false;
                    Forget();
                    StopProcess();
                    PurrEditsPrompt.Dismiss();
                    runner.ReloadFrom(null); // The project's newest build, and whoever is met next is asked about anew
                    runner.ShareEdits(Machine, PurrSettings.instance.takeHostEdits);
                    break;
                case Told.Ask:
                    if (PurrSettings.instance.takeHostEdits)
                    {
                        Say(Word.Accept);
                        break;
                    }
                    asking = true;
                    PurrEditsPrompt.Open();
                    break;
                case Told.Build:
                    var identity = Encoding.ASCII.GetString(bytes, 0, IdentitySize);
                    StopProcess();
                    sent = bytes.Length > IdentitySize;
                    if (sent) looked = null; // Theirs goes in first, and then this one's as a change of that
                    offered = null;
                    coming = identity;
                    if (File.Exists(KeptLibrary(identity)) && Find(identity) != null) Say(Word.Ready, Encoding.ASCII.GetBytes(identity));
                    else if (sent) wanted = (identity, bytes.AsSpan(IdentitySize).ToArray());
                    // More than code inside methods: it goes in as this project has the same, which its build says (Offer)
                    else if (!room) Fail("the editor that built the edit isn't this one's: stop Play, press it again and join");
                    break;
                case Told.Swap:
                    Swap(Encoding.ASCII.GetString(bytes));
                    break;
                case Told.Drop:
                    if (displaces) // Another's, which this one's took the place of
                    {
                        displaces = false;
                        break;
                    }
                    if (offered == null) looked = null; // One of this editor's isn't tried again before a save
                    StopProcess();
                    offered = null;
                    wanted = null;
                    coming = null;
                    swapping = false;
                    break;
                case Told.Runs:
                    running = Encoding.ASCII.GetString(bytes);
                    Went();
                    break;
                case Told.Note:
                    PurrBuild.Notify(Sentence(bytes));
                    break;
                case Told.Warn:
                    PurrBuild.Notify("An edit isn't in the match. See the Console");
                    Debug.LogWarning("Purr: " + Encoding.UTF8.GetString(bytes));
                    break;
            }
        }

        static string Sentence(byte[] bytes)
        {
            var text = Encoding.UTF8.GetString(bytes);
            return text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text.Substring(1);
        }

        void Forget()
        {
            offered = looked = coming = null;
            wanted = null;
            swapping = displaces = false;
        }

        // Another build runs: this project's changes that aren't in it are offered again, as changes of that
        void Went()
        {
            if (offers.TryGetValue(running, out var files)) last = files;
            StopProcess();
            Forget();
        }

        // ---- This editor's own edits ----

        void Offer()
        {
            // In a room one saved while the last waits for the players to agree may take its place, which is the match's to say
            if (newest == null || swapping && !room || process != null || wanted != null || coming != null && sent || !room && runner.status.server == 0) return;
            var question = running + newest.identity;
            if (looked == question) return;
            looked = question;
            if (newest.identity == running)
            {
                last = newest.files;
                if (offered != null) Offer(newest, null, newest); // Undone before every machine had it
                offered = null;
                return;
            }
            var then = Find(running);
            if (then == null)
            {
                Waits("this editor didn't build what the match runs. Stop Play and press it again");
                return;
            }
            var unlike = Unlike(newest, then);
            if (unlike != null)
            {
                // It isn't sent. In a room it goes in once everyone has it by themselves.
                if (room) Offer(newest, null, newest);
                else Waits(unlike);
                return;
            }
            if (!room || last == null) last = then.files;
            var files = new Dictionary<string, byte[]>(then.files);
            var kept = new Dictionary<string, byte[]>(last);
            overwritten.Clear();
            foreach (var one in newest.files)
            {
                var theirs = then.files[one.Key];
                var had = last.TryGetValue(one.Key, out var was) ? was : theirs;
                if (Same(one.Value, theirs)) kept[one.Key] = one.Value;
                else if (Same(one.Value, had)) continue;
                else if (Same(theirs, had)) files[one.Key] = one.Value;
                else
                {
                    files[one.Key] = runner.MergeEdits(had, one.Value, theirs, out var clean);
                    if (!clean) overwritten.Add(Path.GetFileNameWithoutExtension(one.Key));
                }
            }
            last = kept;
            var changed = Changed(files, then.files);
            if (changed.Count == 0)
            {
                if (offered != null) Offer(then, null, newest);
                offered = null;
                return;
            }
            if (Changed(files, newest.files).Count == 0) Offer(newest, changed, newest);
            else Start(null, then, newest, files);
        }

        static bool Same(byte[] a, byte[] b) => ReferenceEquals(a, b) || a.AsSpan().SequenceEqual(b);

        static Dictionary<string, byte[]> Changed(Dictionary<string, byte[]> now, Dictionary<string, byte[]> then)
        {
            var changed = new Dictionary<string, byte[]>();
            foreach (var one in now)
                if (!Same(one.Value, then[one.Key])) changed[one.Key] = one.Value;
            return changed;
        }

        // `changed`: null for one the others can't be sent
        void Offer(Code code, Dictionary<string, byte[]> changed, Code of)
        {
            var bytes = new List<byte>(Encoding.ASCII.GetBytes(code.identity + running));
            if (changed != null) bytes.AddRange(Packed(changed));
            if (bytes.Count > PurrPlayBuild.Limit)
            {
                Waits("it is over 8 MB");
                return;
            }
            if (!Say(Word.Offer, bytes.ToArray())) return; // The match runs another by now, and says so next
            displaces = coming != null && coming != code.identity && !swapping;
            if (displaces) coming = null;
            offered = code.identity;
            offers[code.identity] = of.files;
            if (overwritten.Count == 0) return;
            Debug.LogWarning($"Purr: you and another player changed the same lines of {string.Join(" and ", overwritten)}, and the match takes yours. " +
                             "To have both, get their change (pull it) and save again.");
            overwritten.Clear();
        }

        void Waits(string why)
        {
            PurrBuild.Notify("Your edit waits. See the Console");
            Debug.LogWarning($"Purr: your edit waits and the match plays on without it: {why}. It goes in once you are alone in the match, or in the next one.");
        }

        // ---- Builds ----

        // What the project's last build was made of
        Code Project()
        {
            var folder = PurrLibrary.PlayFolder;
            var code = new Code { identity = PurrPlayBuild.Identity(folder), layout = PurrPlayBuild.Layout(folder), pack = PurrPlayBuild.Hash(PurrPlayBuild.Pack(folder)) };
            if (newest != null && newest.identity == code.identity) return newest;
            code.files = new Dictionary<string, byte[]>();
            foreach (var name in PurrPlayBuild.Sources())
            {
                var bytes = PurrPlayBuild.Read(PurrPlayBuild.Full(name));
                code.files[name] = newest != null && newest.files.TryGetValue(name, out var had) && Same(had, bytes) ? had : bytes; // One copy of each
            }
            Keep(code, PurrPlayBuild.Game(folder));
            return code;
        }

        void Keep(Code code, string library)
        {
            if (!codes.ContainsKey(code.identity)) order.Add(code.identity);
            codes[code.identity] = code;
            while (order.Count > KeptMost)
            {
                var old = order.Find(i => i != running && i != newest?.identity && i != code.identity && i != offered);
                if (old == null) break;
                order.Remove(old);
                codes.Remove(old);
                try { if (!PurrLibrary.IsVirtualPlayer) Directory.Delete(KeptAt(old), true); }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
            }
            if (File.Exists(KeptLibrary(code.identity)) || library == null) return;
            // Whole or not at all, whichever of this machine's editors comes first
            var part = KeptAt(code.identity) + "." + Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(part);
            File.Copy(library, Path.Combine(part, "game" + PurrLibrary.LibrarySuffix));
            var files = new List<byte>(Encoding.ASCII.GetBytes(code.layout + "\n" + code.pack + "\n"));
            files.AddRange(Packed(code.files));
            File.WriteAllBytes(Path.Combine(part, "files"), files.ToArray());
            try { Directory.Move(part, KeptAt(code.identity)); }
            catch (IOException) when (File.Exists(KeptLibrary(code.identity))) { Directory.Delete(part, true); }
        }

        // One this editor made, or another of this machine's editors of the project
        Code Find(string identity)
        {
            if (codes.TryGetValue(identity, out var code)) return code;
            var file = Path.Combine(KeptAt(identity), "files");
            if (!File.Exists(file)) return null;
            var bytes = File.ReadAllBytes(file);
            int first = Array.IndexOf(bytes, (byte)'\n'), second = Array.IndexOf(bytes, (byte)'\n', first + 1);
            code = new Code
            {
                identity = identity,
                layout = Encoding.ASCII.GetString(bytes, 0, first),
                pack = Encoding.ASCII.GetString(bytes, first + 1, second - first - 1),
                files = Unpacked(bytes.AsSpan(second + 1).ToArray()),
            };
            codes[identity] = code;
            order.Add(identity);
            return code;
        }

        static string Unlike(Code now, Code then)
        {
            if (now.layout != then.layout) return "a field, type, scene or prefab changed. " + Only;
            if (now.pack != then.pack) return "a simulation asset changed. " + Only;
            foreach (var name in now.files.Keys)
                if (!then.files.ContainsKey(name)) return $"{name} is new. {Only}";
            foreach (var name in then.files.Keys)
                if (!now.files.ContainsKey(name)) return $"{name} was removed. {Only}";
            return null;
        }

        // Another player's edit, over the files of what the match runs
        void Follow(string identity, byte[] bytes)
        {
            var then = Find(running);
            if (then == null)
            {
                Fail("this editor didn't build what the match runs. Stop Play, press it again and join");
                return;
            }
            var files = new Dictionary<string, byte[]>(then.files);
            foreach (var one in Unpacked(bytes))
            {
                if (!files.ContainsKey(one.Key))
                {
                    Fail("they changed a file this project doesn't have. Sync both projects and start Play again");
                    return;
                }
                files[one.Key] = one.Value;
            }
            Start(identity, then, null, files);
        }

        void Start(string identity, Code over, Code of, Dictionary<string, byte[]> files)
        {
            makes = identity;
            makesOver = over;
            makesOf = of;
            makesFiles = files;
            process = PurrPlayBuild.Run(Staging, Path.Combine(root, "compile.log"), files);
        }

        void Made()
        {
            var code = process.ExitCode;
            StopProcess();
            string why = null;
            Code made = null;
            if (code != 0) why = $"it doesn't build here. See {Path.Combine(root, "compile.log")}";
            else
            {
                made = new Code
                {
                    identity = PurrPlayBuild.Identity(Staging), layout = PurrPlayBuild.Layout(Staging),
                    pack = PurrPlayBuild.Hash(PurrPlayBuild.Pack(Staging)), files = makesFiles,
                };
                if (makes != null && made.identity != makes) why = "it builds a different simulation here. Sync both projects, use the same purr and start Play again";
                else why = Unlike(made, makesOver);
            }
            if (why == null) Keep(made, PurrPlayBuild.Game(Staging));
            if (makes != null)
            {
                if (why == null) Say(Word.Ready, Encoding.ASCII.GetBytes(makes));
                else Fail(why);
            }
            else if (why == null) Offer(made, Changed(made.files, makesOver.files), makesOf);
            else Waits($"with what the other players changed, {why}. Get their changes (pull them) and save again");
        }

        void StopProcess()
        {
            if (process == null) return;
            try { if (!process.HasExited) process.Kill(); }
            catch (InvalidOperationException) { } // Exited between checking and stopping
            finally { process.Dispose(); process = null; }
        }

        // Every machine has it. In a room the players agree on the tick next, and Runs says it went in
        void Swap(string identity)
        {
            try
            {
                if (Find(identity) is Code now && now.pack != Find(running)?.pack) // Only the project's own can have another
                {
                    if (PurrPlayBuild.Identity(PurrLibrary.PlayFolder) != identity) throw new IOException("the project has a newer build");
                    File.Copy(PurrPlayBuild.Pack(PurrLibrary.PlayFolder), Path.Combine(Watch, "pack-" + ++pack), true);
                }
                var pending = Path.Combine(Watch, "pending");
                File.Copy(KeptLibrary(identity), pending, true);
                File.Move(pending, Path.Combine(Watch, "game-" + (number + 1) + PurrLibrary.LibrarySuffix));
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Fail($"the build can't be put in {Watch}: {e.Message}");
                return;
            }
            number++;
            swaps = identity;
            swapping = true;
            taken = runner.buildsTaken;
            PurrRunner.CheckBuild();
            try { if (number > 2) File.Delete(Path.Combine(Watch, "game-" + (number - 2) + PurrLibrary.LibrarySuffix)); }
            catch (IOException) { } // Housekeeping
        }

        // ---- What is sent: files' names and bytes ----

        static byte[] Packed(Dictionary<string, byte[]> files)
        {
            using var stream = new MemoryStream();
            using (var zip = new DeflateStream(stream, System.IO.Compression.CompressionLevel.Fastest, true))
            using (var writer = new BinaryWriter(zip, Encoding.UTF8))
            {
                writer.Write(files.Count);
                foreach (var one in files)
                {
                    writer.Write(one.Key);
                    writer.Write(one.Value.Length);
                    writer.Write(one.Value);
                }
            }
            return stream.ToArray();
        }

        static Dictionary<string, byte[]> Unpacked(byte[] bytes)
        {
            const string malformed = "the edit can't be read. Use the same version of the PurrNet Cheetah package in every editor";
            var files = new Dictionary<string, byte[]>();
            var left = 4 * PurrPlayBuild.Limit;
            using var zip = new DeflateStream(new MemoryStream(bytes), CompressionMode.Decompress);
            using var reader = new BinaryReader(zip, Encoding.UTF8);
            try
            {
                for (var count = reader.ReadInt32(); count > 0; count--)
                {
                    var name = reader.ReadString();
                    var size = reader.ReadInt32();
                    if (size < 0 || size > left) throw new InvalidDataException(malformed);
                    left -= size;
                    files[name] = reader.ReadBytes(size);
                    if (files[name].Length != size) throw new InvalidDataException(malformed);
                }
            }
            catch (Exception e) when (e is EndOfStreamException || e is FormatException) { throw new InvalidDataException(malformed); }
            return files;
        }
    }
}
