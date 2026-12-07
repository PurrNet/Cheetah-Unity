using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using UnityEditor;
using UnityEngine;

namespace PurrNet.Simulation.Editor
{
    // The package's own purr. A released package names, for each system an editor runs on, the archive of the purr
    // that was released with it (Release~/purr.json: its name, size and SHA-256), and fetches it the first time it
    // is needed on a machine, without asking: into a folder of the machine's user, by its version, so two projects
    // on two versions each have theirs and one version is fetched once. Nothing is asked of the user and nothing is
    // signed in to. The project's own choice comes first (PURR_COMMAND, Project Settings), and a package that names no
    // archive (this repository's checkout) fetches nothing: PurrSettings.Find.
    //
    // It is fetched on a thread of its own, which Unity's script reload ends: what was fetched stays in a file and
    // the next load goes on from there. Play and "Build now" wait for it (Wait), so that a press of Play either
    // plays or says why not. notes/unity/purr-fetch.md.
    [InitializeOnLoad]
    public static class PurrToolchain
    {
        /// <summary>
        /// Names where the archives are, in place of the package's own source: an address with `{version}` and
        /// `{name}` in it, or one that `/v<version>/<name>` is added to.
        /// </summary>
        public const string SourceVariable = "PURR_RELEASES";

        /// <summary>Names the folder fetched purrs are kept in, in place of the user's own.</summary>
        public const string FolderVariable = "PURR_TOOLCHAINS";

        [Serializable]
        sealed class Release
        {
            public string source;       // Where an archive is, with {version} and {name} in it: the file, or what sends to it
            public Archive[] archives;  // None in a checkout of the repository, which builds its own purr
        }

        [Serializable]
        sealed class Archive
        {
            public string host;    // windows-x64, macos-arm64, macos-x64, linux-x64
            public string name;    // The file's name in the release: a zip with the installation's folders at its root
            public long bytes;
            public string sha256;  // Of the file, in hexadecimal
        }

        // A fetch that can't go on, with what to do about it
        sealed class Failure : Exception
        {
            public readonly bool again; // Asking again may answer otherwise (the network, the server)

            public Failure(string message, bool again = false) : base(message)
            {
                this.again = again;
            }
        }

        enum Phase { Idle, Fetching, Ready, Failed }

        const string TaskName = "PurrNet Simulation: fetching purr";
        const int Megabyte = 1024 * 1024;

        // What is fetched, read on the main thread and only read by the fetch's
        static string version;   // The package's, which is its purr's
        static string host;      // This editor's system
        static Archive archive;  // The release's archive for it, or null
        static string url;       // Where it is
        static string folder;    // Where the purr is once fetched: <root>/<version>-<the hash's start>
        static string part;      // The archive as far as it is fetched, this project's own
        static string unpacked;  // The archive being unpacked, this project's own
        static string missing;   // Why no archive is fetched though the release has some

        static readonly object gate = new object();
        static Thread thread;
        static volatile bool stop;
        static volatile HttpWebRequest asking;
        static volatile int phase = (int)Phase.Idle;
        static volatile bool unpacking;
        static long got, total;
        static volatile string failure;
        static volatile bool stoppedWaiting; // Play's wait for it was cancelled by the user
        static Phase shown = Phase.Idle;
        static int task = -1;

        // A test's: how long a request may say nothing, how often a fetch that gains nothing is asked again and the
        // first wait between two
        internal static int TimeoutMs = 30000;
        internal static int Attempts = 6;
        internal static int RetryDelayMs = 1000;

        static PurrToolchain()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return;
            foreach (var item in Progress.EnumerateItems())
            {
                if (item.name == TaskName) Progress.Remove(item.id); // One a script reload left
            }
            AssemblyReloadEvents.beforeAssemblyReload += Stop;
            EditorApplication.quitting += Stop;
            EditorApplication.update += Pump;
            Read();
            // The settings are read once the editor has loaded them
            EditorApplication.delayCall += () =>
            {
                if (Wanted) Begin();
            };
        }

        /// <summary>The purr this package was released with, or null where it names none (a checkout of the repository).</summary>
        public static string Version => archive != null || missing != null ? version : null;

        /// <summary>Whether the project builds with the package's own purr: it names one, and the project no other.</summary>
        public static bool Wanted => (archive != null || missing != null) && !PurrSettings.NamesOne;

        /// <summary>Whether the package's own purr is being fetched now.</summary>
        public static bool Fetching => phase == (int)Phase.Fetching;

        /// <summary>Whether the package's own purr is on this machine.</summary>
        public static bool Installed => archive != null && File.Exists(Command);

        /// <summary>
        /// Whether the package's own purr builds the game and is on its way: not on this machine yet, with no fetch
        /// of it failed. The fetch is begun where none is going on, so whoever asks waits for it and has no error
        /// to say: what is owed is built when it is here (Pump).
        /// </summary>
        public static bool Coming()
        {
            if (!Wanted || archive == null || Installed || phase == (int)Phase.Failed) return false;
            if (!Fetching) Begin();
            return Fetching;
        }

        static string ExecutableName => Application.platform == RuntimePlatform.WindowsEditor ? "purr.exe" : "purr";

        // A test's: where the purr is once fetched, and the archive as far as this project has fetched it
        internal static string Folder => folder;
        internal static string PartFile => part;

        static string Command => Path.Combine(folder, "bin", ExecutableName);

        /// <summary>
        /// The package's own purr command, or null with `where` saying why it isn't here and what to do. Null with
        /// a null `where` means the package names none, and the purr is looked for elsewhere.
        /// </summary>
        public static string Find(out string where)
        {
            where = null;
            if (archive == null)
            {
                where = missing;
                return null;
            }
            if (File.Exists(Command))
            {
                where = $"the package's own, purr {version}";
                return Command;
            }
            switch ((Phase)phase)
            {
                case Phase.Fetching:
                    where = $"purr {version}, which builds the game, is still being fetched ({Progressed()})" +
                            (stoppedWaiting ? ", and you stopped Play's wait for it: press Play again, which waits for the rest" : ": the game is built once it is here");
                    break;
                case Phase.Failed:
                    where = failure;
                    break;
                default:
                    where = $"purr {version}, which builds the game, isn't on this machine yet ({folder}): the editor fetches it by itself, and Play and Build now (Project Settings > PurrNet Simulation) wait for it";
                    break;
            }
            return null;
        }

        /// <summary>
        /// Waits for the package's own purr to be on this machine, fetching it where it isn't (again, where a fetch
        /// failed), with a bar that says how far it is. True where the project has a purr to build with afterwards:
        /// false says why in <see cref="Find"/>'s `where`.
        /// </summary>
        public static bool Wait()
        {
            if (!Wanted) return true;
            return Await();
        }

        // The same, whatever the project's own choice of purr is (a test's)
        internal static bool Await()
        {
            if (archive == null) return false;
            if (Installed)
            {
                Pump();
                return true;
            }
            Begin();
            stoppedWaiting = false;
            var bar = !Application.isBatchMode;
            while (Fetching)
            {
                if (bar && EditorUtility.DisplayCancelableProgressBar("PurrNet Simulation", $"Fetching purr {version}, which builds the game: {Progressed()}", Fraction()))
                {
                    stoppedWaiting = true;
                    break;
                }
                Thread.Sleep(50);
            }
            if (bar) EditorUtility.ClearProgressBar();
            Pump();
            return Installed;
        }

        // Starts the fetch where none is going on and the purr isn't here: after a failure too
        internal static void Begin()
        {
            if (archive == null || Installed) return;
            lock (gate)
            {
                if (thread != null && thread.IsAlive)
                {
                    if (!stop) return;
                    thread.Join(); // One that was told to end, which it does within a request's time
                }
                stop = false;
                failure = null;
                unpacking = false;
                Interlocked.Exchange(ref got, 0);
                Interlocked.Exchange(ref total, archive.bytes);
                phase = (int)Phase.Fetching;
                thread = new Thread(Run) { IsBackground = true, Name = "PurrNet Simulation: fetching purr" };
                thread.Start();
            }
            // Nothing is said in the Console: Background Tasks has its line (Pump), and Play's wait its bar
        }

        // Ends the fetch as far as it is: Unity loads the scripts again, or closes. What was fetched stays.
        static void Stop()
        {
            Thread ending;
            lock (gate)
            {
                ending = thread;
                stop = true;
            }
            try
            {
                asking?.Abort();
            }
            catch (Exception)
            {
                // A request that ended as it was asked to
            }
            if (ending != null && ending.IsAlive) ending.Join(5000);
            if (task >= 0 && Progress.Exists(task)) Progress.Remove(task);
            task = -1;
        }

        // On the main thread, between frames: the Background Tasks' line, and what a fetch that ended means
        static void Pump()
        {
            var now = (Phase)phase;
            if (now == Phase.Fetching && !Application.isBatchMode)
            {
                if (task < 0 || !Progress.Exists(task)) task = Progress.Start(TaskName, $"purr {version}, which builds the game");
                Progress.Report(task, Fraction(), Progressed());
            }
            if (now == shown) return;
            shown = now;
            if (now == Phase.Fetching) return;
            if (task >= 0 && Progress.Exists(task)) Progress.Remove(task);
            task = -1;
            // The game can be built now; or it can't, and the build that is owed says why in the Console, as it says
            // any reason the game isn't built (PurrBuild.Start)
            if (now == Phase.Ready || now == Phase.Failed) PurrBuild.Changed(false);
        }

        static float Fraction()
        {
            var of = Interlocked.Read(ref total);
            return of > 0 ? Mathf.Clamp01((float)Interlocked.Read(ref got) / of) : 0;
        }

        static string Progressed()
        {
            if (unpacking) return "unpacking";
            return $"{Megabytes(Interlocked.Read(ref got))} of {Megabytes(Interlocked.Read(ref total))} MB";
        }

        static long Megabytes(long bytes)
        {
            return (bytes + Megabyte / 2) / Megabyte;
        }

        // What the package names, for this editor's system
        static void Read()
        {
            var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(PurrToolchain).Assembly);
            if (package == null)
            {
                Configure(null, null);
                return;
            }
            var file = Path.Combine(package.resolvedPath, "Release~", "purr.json");
            Configure(File.Exists(file) ? File.ReadAllText(file) : null, package.version);
        }

        // `release`: the text of Release~/purr.json. A test names its own, and Read() puts the package's back.
        internal static void Configure(string release, string packageVersion)
        {
            Stop();
            phase = (int)Phase.Idle;
            shown = Phase.Idle;
            failure = null;
            stoppedWaiting = false;
            archive = null;
            missing = null;
            version = packageVersion;
            host = Host();
            Release read = null;
            if (!string.IsNullOrEmpty(release))
            {
                try
                {
                    read = JsonUtility.FromJson<Release>(release);
                }
                catch (ArgumentException e)
                {
                    missing = $"The package's Release~/purr.json, which names the purr it is built with, can't be read ({e.Message}): install the package again, or name a purr in Project Settings > PurrNet Simulation";
                    return;
                }
            }
            if (read == null || read.archives == null || read.archives.Length == 0) return;
            foreach (var one in read.archives)
            {
                if (one.host == host) archive = one;
            }
            // An x64 purr runs on Windows on Arm
            if (archive == null && host == "windows-arm64")
            {
                foreach (var one in read.archives)
                {
                    if (one.host == "windows-x64") archive = one;
                }
            }
            if (archive == null)
            {
                missing = $"purr {version} wasn't released for this system ({host}), so the game isn't built: build purr from its repository and name it in Project Settings > PurrNet Simulation, or in the environment variable {PurrSettings.CommandVariable}";
                return;
            }
            var hash = (archive.sha256 ?? "").Trim().ToLowerInvariant();
            if (hash.Length != 64 || archive.bytes <= 0 || string.IsNullOrEmpty(archive.name) || archive.name.IndexOfAny(new[] { '/', '\\' }) >= 0)
            {
                missing = $"The package's Release~/purr.json names an archive for {host} with no size, no SHA-256 or no plain file name: install the package again, or name a purr in Project Settings > PurrNet Simulation";
                archive = null;
                return;
            }
            archive.sha256 = hash;
            var source = Environment.GetEnvironmentVariable(SourceVariable);
            if (string.IsNullOrEmpty(source)) source = read.source ?? "";
            url = source.Contains("{name}")
                ? source.Replace("{version}", version).Replace("{name}", archive.name)
                : $"{source.TrimEnd('/')}/v{version}/{archive.name}";
            var root = Environment.GetEnvironmentVariable(FolderVariable);
            if (string.IsNullOrEmpty(root))
            {
                var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (string.IsNullOrEmpty(local)) local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
                root = Path.Combine(local, "PurrNet", "Simulation", "purr");
            }
            root = Path.GetFullPath(root);
            folder = Path.Combine(root, $"{version}-{hash.Substring(0, 12)}");
            // One editor has a project open, so what is half fetched is a project's own: two editors fetching one
            // version write two files, and the first to finish makes the folder
            var mine = Hash128.Compute(PurrSettings.ProjectFolder).ToString().Substring(0, 8);
            part = folder + "." + mine + ".part";
            unpacked = folder + "." + mine + ".unpacking";
            if (File.Exists(Command)) phase = (int)Phase.Ready;
            shown = (Phase)phase;
        }

        // Puts the package's own back after a test's
        internal static void Restore()
        {
            Read();
        }

        static string Host()
        {
            var cpu = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "arm64" : "x64";
            switch (Application.platform)
            {
                case RuntimePlatform.WindowsEditor: return "windows-" + cpu;
                case RuntimePlatform.OSXEditor: return "macos-" + cpu;
                default: return "linux-" + cpu;
            }
        }

        // What to do where the fetch can't be made to work: said after every failure
        static string Otherwise => $"It is tried again when you press Play or Build now (Project Settings > PurrNet Simulation). To do without it: download {url}, unpack it as the folder {folder}, or name another purr in Project Settings > PurrNet Simulation";

        // The fetch, on its own thread: nothing of Unity's is touched here
        static void Run()
        {
            try
            {
                Fetch();
                phase = (int)(stop ? Phase.Idle : Phase.Ready);
            }
            catch (Failure e)
            {
                failure = $"purr {version}, which builds the game, wasn't fetched: {e.Message}. {Otherwise}";
                phase = (int)(stop ? Phase.Idle : Phase.Failed);
            }
            catch (Exception e)
            {
                // Its files (a full disk, a folder it may not write) and anything unforeseen
                failure = $"purr {version}, which builds the game, wasn't fetched into {folder}: {e.GetType().Name}: {e.Message}. {Otherwise}";
                phase = (int)(stop ? Phase.Idle : Phase.Failed);
            }
        }

        sealed class Stopped : Exception
        {
        }

        static void Fetch()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(folder));
                // An archive that isn't the one named is fetched once more from its start: what was kept of an
                // earlier fetch may be of another file
                for (var whole = 0; ; whole++)
                {
                    Download();
                    var hash = Sha256(part);
                    if (hash == archive.sha256) break;
                    File.Delete(part);
                    if (whole == 1)
                    {
                        throw new Failure($"{url} isn't the archive this version of the package names: its SHA-256 is {hash}, and the package names {archive.sha256}");
                    }
                    Interlocked.Exchange(ref got, 0);
                }
                unpacking = true;
                Unpack();
                if (!File.Exists(Path.Combine(unpacked, "bin", ExecutableName)))
                {
                    Directory.Delete(unpacked, true);
                    throw new Failure($"{url} has no bin/{ExecutableName} in it, so it isn't purr for this system");
                }
                Place();
                File.Delete(part);
            }
            catch (Stopped)
            {
                // The scripts are loaded again, or the editor closes: the next load goes on
            }
        }

        // The archive into `part`, from where it ends
        static void Download()
        {
            var failed = 0;
            while (true)
            {
                if (stop) throw new Stopped();
                var have = File.Exists(part) ? new FileInfo(part).Length : 0;
                if (have > archive.bytes)
                {
                    File.Delete(part);
                    have = 0;
                }
                Interlocked.Exchange(ref got, have);
                if (have == archive.bytes) return;
                try
                {
                    More(have);
                    failed = 0;
                }
                catch (Failure e) when (e.again)
                {
                    if (stop) throw new Stopped();
                    var now = File.Exists(part) ? new FileInfo(part).Length : 0;
                    if (now > have) failed = 0; // It gained something: the count is of fetches that gain nothing
                    else if (++failed >= Attempts) throw new Failure($"{e.Message} (asked {Attempts} times)");
                    var wait = Math.Min(RetryDelayMs << Math.Min(failed, 3), 8 * RetryDelayMs);
                    for (var waited = 0; waited < wait && !stop; waited += 50) Thread.Sleep(50);
                }
            }
        }

        // One request for the archive from `have` on, written to `part` as it comes
        static void More(long have)
        {
            HttpWebResponse response;
            try
            {
                response = Ask(have);
            }
            catch (WebException e)
            {
                if (stop) throw new Stopped();
                throw new Failure($"{url} couldn't be reached: {e.Message}", true);
            }
            catch (IOException e)
            {
                if (stop) throw new Stopped();
                throw new Failure($"{url} couldn't be reached: {e.Message}", true);
            }
            using (response)
            {
                var code = (int)response.StatusCode;
                if (code == 416)
                {
                    File.Delete(part); // What is kept isn't a start of the file there
                    throw new Failure($"{url} has no byte {have}", true);
                }
                if (code == 404) throw new Failure($"{url} isn't there (404): this version of the package names a purr that wasn't released, or its release was removed");
                if (code == 401 || code == 403) throw new Failure($"{url} was refused ({code})");
                if (code == 408 || code == 429 || code >= 500) throw new Failure($"{url} answered {code}", true);
                if (code != 200 && code != 206) throw new Failure($"{url} answered {code}");
                // A server that sends the whole file again, whatever was asked, is taken from the start
                var append = code == 206 && have > 0 && Starts(response.Headers["Content-Range"], have);
                if (code == 206 && !append && have > 0) throw new Failure($"{url} answered with another part of the file than asked", true);
                if (!append) Interlocked.Exchange(ref got, 0);
                try
                {
                    using (var from = response.GetResponseStream())
                    using (var to = new FileStream(part, append ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.Read))
                    {
                        var buffer = new byte[64 * 1024];
                        var written = append ? have : 0;
                        while (true)
                        {
                            if (stop) throw new Stopped();
                            var read = from.Read(buffer, 0, buffer.Length);
                            if (read <= 0) break;
                            if (written + read > archive.bytes) throw new Failure($"{url} is longer than the {archive.bytes} bytes this version of the package names");
                            to.Write(buffer, 0, read);
                            written += read;
                            Interlocked.Exchange(ref got, written);
                        }
                        if (written < archive.bytes) throw new Failure($"{url} ended after {written} of {archive.bytes} bytes", true);
                    }
                }
                catch (WebException e)
                {
                    if (stop) throw new Stopped();
                    throw new Failure($"{url} stopped answering: {e.Message}", true);
                }
                catch (IOException e) when (!(e is FileNotFoundException) && !(e is DirectoryNotFoundException) && e.GetType() != typeof(PathTooLongException))
                {
                    if (stop) throw new Stopped();
                    // The connection's, or the disk's: the next ask says which, as a disk's stays
                    throw new Failure($"{url} stopped answering, or {part} couldn't be written: {e.Message}", true);
                }
            }
        }

        // "bytes 1000-1999/2000" starts at 1000
        static bool Starts(string range, long at)
        {
            if (string.IsNullOrEmpty(range)) return false;
            var space = range.IndexOf(' ');
            var dash = range.IndexOf('-');
            return space >= 0 && dash > space && long.TryParse(range.Substring(space + 1, dash - space - 1), out var from) && from == at;
        }

        // Asks for the archive from `have` on, following where it is sent: the source may answer with the file or
        // with where it is for now (a link that ends), so each ask starts at the source again
        static HttpWebResponse Ask(long have)
        {
            var at = new Uri(url);
            var secure = at.Scheme == Uri.UriSchemeHttps;
            for (var hop = 0; hop < 8; hop++)
            {
                if (at.Scheme != Uri.UriSchemeHttps && (secure || at.Scheme != Uri.UriSchemeHttp))
                {
                    throw new Failure($"{url} sends to {at.GetLeftPart(UriPartial.Authority)}, which isn't https");
                }
                var request = (HttpWebRequest)WebRequest.Create(at);
                request.AllowAutoRedirect = false;
                request.UserAgent = "PurrNet-Simulation";
                request.Timeout = TimeoutMs;
                request.ReadWriteTimeout = TimeoutMs;
                request.AutomaticDecompression = DecompressionMethods.None;
                if (have > 0) request.AddRange(have);
                asking = request;
                if (stop) throw new Stopped();
                HttpWebResponse response;
                try
                {
                    response = (HttpWebResponse)request.GetResponse();
                }
                catch (WebException e) when (e.Response is HttpWebResponse refused)
                {
                    response = refused; // An answer that says no: its code is read
                }
                var code = (int)response.StatusCode;
                if (code < 300 || code >= 400 || code == 304) return response;
                var to = response.Headers["Location"];
                response.Close();
                if (string.IsNullOrEmpty(to)) throw new Failure($"{url} sends elsewhere ({code}) without saying where");
                at = new Uri(at, to);
            }
            throw new Failure($"{url} sends from place to place without end");
        }

        static string Sha256(string file)
        {
            using (var sha = SHA256.Create())
            using (var stream = File.OpenRead(file))
            {
                var text = new StringBuilder(64);
                foreach (var b in sha.ComputeHash(stream)) text.Append(b.ToString("x2"));
                return text.ToString();
            }
        }

        [DllImport("libc", SetLastError = true)]
        static extern int chmod(string path, uint mode);

        // The archive into `unpacked`, a folder nothing else reads
        static void Unpack()
        {
            if (Directory.Exists(unpacked)) Directory.Delete(unpacked, true);
            Directory.CreateDirectory(unpacked);
            var root = Path.GetFullPath(unpacked) + Path.DirectorySeparatorChar;
            var unix = Path.DirectorySeparatorChar == '/';
            using (var zip = ZipFile.OpenRead(part))
            {
                foreach (var entry in zip.Entries)
                {
                    if (stop) throw new Stopped();
                    var to = Path.GetFullPath(Path.Combine(unpacked, entry.FullName));
                    if (!to.StartsWith(root, StringComparison.Ordinal))
                    {
                        throw new Failure($"{url} has a file that goes outside its folder ({entry.FullName})");
                    }
                    if (entry.FullName.EndsWith("/", StringComparison.Ordinal) || entry.FullName.EndsWith("\\", StringComparison.Ordinal))
                    {
                        Directory.CreateDirectory(to);
                        continue;
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(to));
                    entry.ExtractToFile(to, true);
                    if (!unix) continue;
                    // A program stays one: the mode the archive has for it, and everything in bin whatever it has
                    var mode = (entry.ExternalAttributes >> 16) & 0x1FF;
                    var inBin = entry.FullName.StartsWith("bin/", StringComparison.Ordinal);
                    if ((mode & 0x49) != 0 || inBin) chmod(to, 0x1ED); // 0755
                }
            }
        }

        // The unpacked folder becomes the purr's, in one step: a folder of that name is whole. Another editor may have
        // made it meanwhile, and a virus scanner may hold a file of this one for a moment.
        static void Place()
        {
            for (var tries = 0; ; tries++)
            {
                if (File.Exists(Command))
                {
                    Directory.Delete(unpacked, true);
                    return;
                }
                try
                {
                    // What is there without its purr is no folder this made whole: one made by hand and left half
                    if (Directory.Exists(folder)) Directory.Delete(folder, true);
                    Directory.Move(unpacked, folder);
                    return;
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    if (tries >= 40) throw new Failure($"it was fetched and unpacked, and {unpacked} couldn't be made {folder}: {e.Message}");
                    Thread.Sleep(250);
                }
            }
        }
    }
}
