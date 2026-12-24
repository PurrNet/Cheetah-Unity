// The game and the embed linked into the player itself, where a system loads no library of an app's by name: iOS
// (purr unity --ios, whose sources Purr's build processor puts in the Xcode project), and a console's the same way
#if (UNITY_IOS || UNITY_TVOS || PURR_LINKED_GAME) && !UNITY_EDITOR
#define PURR_LINKED
#endif
// Only development players link the console export. Managed debug settings do not control the native library.
#pragma warning disable UAC0009
#if UNITY_EDITOR || DEVELOPMENT_BUILD
#define PURR_HAS_DEV_CONSOLE
#endif
#pragma warning restore UAC0009

using System;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;

namespace PurrNet.Cheetah.Unity
{
    // The embed's functions (purr/embed.h), from the library purr built for
    // this project. In the editor that's Library/Purr/purr_embed, loaded by
    // hand (a copy of it, so purr can write a new one while Unity runs), which
    // then loads the game's libraries purr builds beside it and swaps each new
    // one in. Called through function pointers: nothing is locked by DllImport.
    public sealed unsafe class PurrLibrary : IDisposable
    {
        IntPtr handle;

#if UNITY_EDITOR
        // The editor explains which compiler was selected, including a developer override.
        public static Func<string> AbiMismatchHint;
#endif

        delegate* unmanaged[Cdecl]<PurrEmbedDesc*, IntPtr> createFn;
        delegate* unmanaged[Cdecl]<IntPtr, void> destroyFn;
        delegate* unmanaged[Cdecl]<IntPtr, float, PurrEmbedInput*, float, float, double> frameFn;
        delegate* unmanaged[Cdecl]<IntPtr, PurrEmbedStatus*, void> statusFn;
        delegate* unmanaged[Cdecl]<IntPtr, uint, byte*, uint, byte> requestFn;
        delegate* unmanaged[Cdecl]<IntPtr, byte, void> backgroundFn;
        delegate* unmanaged[Cdecl]<IntPtr, uint*, byte*> viewFn;
        delegate* unmanaged[Cdecl]<IntPtr, uint*, byte*> schemaFn;
#if PURR_HAS_DEV_CONSOLE
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] static extern byte* PurrWebConsole(byte* line, uint mode);
#elif PURR_LINKED
        [DllImport("__Internal")] static extern byte* purr_embed_console(IntPtr embed, byte* line, uint mode);
#else
        delegate* unmanaged[Cdecl]<IntPtr, byte*, uint, byte*> consoleFn;
#endif
        internal string ConsoleLine(IntPtr embed, string line, uint mode)
        {
            fixed (byte* text = System.Text.Encoding.UTF8.GetBytes(line + "\0"))
            {
#if UNITY_WEBGL && !UNITY_EDITOR
                byte* answer = PurrWebConsole(text, mode);
#elif PURR_LINKED
                byte* answer = purr_embed_console(embed, text, mode);
#else
                byte* answer = consoleFn == null ? null : consoleFn(embed, text, mode);
#endif
                if (answer == null) return mode == 0 ? "Build the game with development tools to use the console." : "";
                int n = 0;
                while (answer[n] != 0) n++;
                return System.Text.Encoding.UTF8.GetString(answer, n);
            }
        }
#endif
        delegate* unmanaged[Cdecl]<IntPtr, uint, ulong, ulong, void*, uint, byte> commandFn;
        delegate* unmanaged[Cdecl]<IntPtr, uint, void*, uint, byte> openingFn;
        delegate* unmanaged[Cdecl]<IntPtr, PurrTravel*, void> travelFn;
        delegate* unmanaged[Cdecl]<IntPtr, float, void> travelKeepFn;
        delegate* unmanaged[Cdecl]<IntPtr, byte, byte> pauseFn;
        delegate* unmanaged[Cdecl]<IntPtr, byte> stepFn;
        delegate* unmanaged[Cdecl]<IntPtr, uint, byte> showFn;
        delegate* unmanaged[Cdecl]<IntPtr, byte> continueFn;
        delegate* unmanaged[Cdecl]<IntPtr, uint*, byte*> recordingFn;
        delegate* unmanaged[Cdecl]<IntPtr, byte*, uint, byte> replayFn;
        delegate* unmanaged[Cdecl]<IntPtr, void> replayEndFn;
        delegate* unmanaged[Cdecl]<IntPtr, byte*, byte*, byte*, uint, byte> checkpointSaveFn;
        delegate* unmanaged[Cdecl]<IntPtr, byte*, byte*, byte*, uint, byte> checkpointGoFn;
        delegate* unmanaged[Cdecl]<IntPtr, uint*, byte*, uint, byte*> checkpointSaveBytesFn;
        delegate* unmanaged[Cdecl]<IntPtr, byte*, uint, byte*, uint, byte> checkpointLoadBytesFn;
        delegate* unmanaged[Cdecl]<IntPtr, uint*, byte*> logFn;
        delegate* unmanaged[Cdecl]<IntPtr, ulong*, uint, ulong*, ulong*, uint, void> viewWantFn;
        delegate* unmanaged[Cdecl]<IntPtr, byte> viewAgainFn;
        delegate* unmanaged[Cdecl]<IntPtr, PurrEntityId*, uint, byte, byte> lateViewsFn;
        delegate* unmanaged[Cdecl]<IntPtr, uint, byte> viewPassFn;
        delegate* unmanaged[Cdecl]<IntPtr, uint*, byte*> viewVerifiedFn;
        delegate* unmanaged[Cdecl]<IntPtr, uint, uint, ulong, ulong, uint, byte> localObjectFn;
        delegate* unmanaged[Cdecl]<IntPtr, uint, ulong, ulong, void*, uint, byte> localValueFn;
        delegate* unmanaged[Cdecl]<IntPtr, uint, uint, ulong, ulong, void*, uint, byte> localFieldFn;
        delegate* unmanaged[Cdecl]<IntPtr, uint, uint, ulong, ulong, uint*, byte*> readLocalFieldFn;
        delegate* unmanaged[Cdecl]<IntPtr, uint, uint, void*, uint, ulong> workFn;
        delegate* unmanaged[Cdecl]<IntPtr, ulong, byte**, uint*, int> workResultFn;
        delegate* unmanaged[Cdecl]<IntPtr, ulong> workNextFn;
        delegate* unmanaged[Cdecl]<IntPtr, ulong, void> workEndFn;
        delegate* unmanaged[Cdecl]<IntPtr, ulong, uint, void> workPriorityFn;
        delegate* unmanaged[Cdecl]<IntPtr, uint*, byte*> inspectFn;
        delegate* unmanaged[Cdecl]<IntPtr, uint, uint, ulong, ulong, void*, uint, byte> matchFieldFn;
        delegate* unmanaged[Cdecl]<IntPtr, byte, uint, void> networkSupplyFn;
        delegate* unmanaged[Cdecl]<IntPtr, uint, void> tickRateFn;
        delegate* unmanaged[Cdecl]<IntPtr, PurrEmbedNetwork*, void> networkFn;
        delegate* unmanaged[Cdecl]<IntPtr, uint, byte*, void> networkAddressFn;
        delegate* unmanaged[Cdecl]<IntPtr, uint, uint, byte, byte> networkPeerFn;
        delegate* unmanaged[Cdecl]<IntPtr, uint, uint, byte*, byte> networkFailedFn;
        delegate* unmanaged[Cdecl]<IntPtr, uint, uint, byte*, byte> networkPlaceFn;
        delegate* unmanaged[Cdecl]<IntPtr, uint, void> networkSelfFn;
        delegate* unmanaged[Cdecl]<IntPtr, uint, byte*, uint, uint> networkInFn;
        delegate* unmanaged[Cdecl]<IntPtr, uint*, byte*> networkOutFn;
        delegate* unmanaged[Cdecl]<IntPtr, byte, void> authenticatesFn;
        delegate* unmanaged[Cdecl]<IntPtr, byte> proofWantedFn;
        delegate* unmanaged[Cdecl]<IntPtr, byte*, uint, void> proveFn;
        delegate* unmanaged[Cdecl]<IntPtr, byte*, void> proveFailedFn;
        delegate* unmanaged[Cdecl]<IntPtr, PurrEmbedCheck*, byte> checkNextFn;
        delegate* unmanaged[Cdecl]<IntPtr, ulong, byte*, uint, byte*, byte> checkAnswerFn;
        delegate* unmanaged[Cdecl]<uint> abiFn;
        delegate* unmanaged[Cdecl]<IntPtr> builtByFn;
        delegate* unmanaged[Cdecl]<IntPtr, void> reloadCheckFn;
        delegate* unmanaged[Cdecl]<IntPtr, byte*, void> reloadFromFn;
        delegate* unmanaged[Cdecl]<IntPtr, byte, void> profileFn;
        delegate* unmanaged[Cdecl]<IntPtr, uint*, byte*> profileOfFn;
        delegate* unmanaged[Cdecl]<IntPtr, byte, void> desyncCheckFn;
#if UNITY_EDITOR
        delegate* unmanaged[Cdecl]<IntPtr, byte, void> consensusRegistersFn;
        delegate* unmanaged[Cdecl]<IntPtr, byte*, uint*, byte> consensusUnregisteredFn;
        delegate* unmanaged[Cdecl]<IntPtr, byte*, void> consensusRegisteredFn;
        delegate* unmanaged[Cdecl]<IntPtr, byte*> consensusRefusalFn;

        // The matches a runner opens in PurrLay's Consensus rooms (PurrRunner.Consensus.cs): the editor alone registers
        // the builds a project's rooms take
        internal void ConsensusRegisters(IntPtr embed, byte on) => consensusRegistersFn(embed, on);
        internal byte ConsensusUnregistered(IntPtr embed, byte* simulation, uint* players) => consensusUnregisteredFn(embed, simulation, players);
        internal void ConsensusRegistered(IntPtr embed, byte* why) => consensusRegisteredFn(embed, why);
        internal byte* ConsensusRefusal(IntPtr embed) => consensusRefusalFn(embed);

        delegate* unmanaged[Cdecl]<IntPtr, byte*, uint, void> shareFn;
        delegate* unmanaged[Cdecl]<IntPtr, uint, byte*, uint, byte> shareSayFn;
        delegate* unmanaged[Cdecl]<IntPtr, byte**, uint*, uint> shareNextFn;
        delegate* unmanaged[Cdecl]<byte*, uint, byte*, uint, byte*, uint, uint*, byte*, byte*> shareMergeFn;

        // Edits in every editor of a match (purr/share.h, Editor/PurrMatchEdits.cs)
        internal void Share(IntPtr embed, byte* machine, uint answer) => shareFn(embed, machine, answer);
        internal byte ShareSay(IntPtr embed, uint word, byte* bytes, uint size) => shareSayFn(embed, word, bytes, size);
        internal uint ShareNext(IntPtr embed, byte** bytes, uint* size) => shareNextFn(embed, bytes, size);
        internal byte* ShareMerge(byte* basis, uint basisSize, byte* mine, uint mineSize, byte* theirs, uint theirsSize, uint* size, byte* clean) =>
            shareMergeFn(basis, basisSize, mine, mineSize, theirs, theirsSize, size, clean);
#endif

        // What purr/embed.h's PURR_EMBED_ABI says: a library that says otherwise was built by another purr.
        public const uint Abi = 59;

        public static string LibraryName =>
            Application.platform == RuntimePlatform.Android ? AndroidLibrary
            : Application.platform == RuntimePlatform.WindowsEditor || Application.platform == RuntimePlatform.WindowsPlayer
                ? "purr_embed.dll"
                : Application.platform == RuntimePlatform.OSXEditor || Application.platform == RuntimePlatform.OSXPlayer
                    ? "libpurr_embed.dylib"
                    : "libpurr_embed.so";

        // An Android player's one library: the game with the embed in it (purr unity --android), which Purr's build
        // processor puts among the app's native libraries, so the system finds it by its name
        public const string AndroidLibrary = "libpurr_game.so";

        // The suffix of a library on this machine, as purr names the game's.
        public static string LibrarySuffix => Path.GetExtension(LibraryName);

        // The folder of what purr builds for the project: in the editor Library/Purr, beside Assets, where a new
        // build of the game is swapped in as it comes; in a player, the build's StreamingAssets/Purr, where Purr's
        // build processor put the embed, the game's library ("game") and its pack.
        public static string BuildFolder =>
#if UNITY_EDITOR
            Path.Combine(ProjectFolder, "Library", "Purr");

        // This editor's own folder and the project's, the same but in a virtual player of Multiplayer Play Mode's.
        // Unity opens one in <project>/Library/VP/<id> with the project's Assets by a link and its Library by
        // -library-redirect, read only: it compiles no script and imports nothing, so it has no C# to lower and can't
        // build the game. It plays the main editor's build, which is what makes it the same game
        // (notes/unity/virtual-players.md). What it writes goes in its own folder.
        static string own, project;

        internal static string OwnFolder
        {
            get
            {
                if (own == null) FindProject();
                return own;
            }
        }

        internal static string ProjectFolder
        {
            get
            {
                if (project == null) FindProject();
                return project;
            }
        }

        internal static bool IsVirtualPlayer => ProjectFolder != OwnFolder;

        static void FindProject()
        {
            var folder = Path.GetDirectoryName(Application.dataPath) ?? ".";
            project = ProjectOf(folder, Environment.GetCommandLineArgs());
            own = folder;
        }

        // The project the editor started with `args` in `folder` is of
        internal static string ProjectOf(string folder, string[] args)
        {
            var at = Array.IndexOf(args, "-library-redirect");
            if (at < 0 || at + 1 >= args.Length) return folder;
            // From the virtual player's folder to the project's Library
            var library = Path.GetFullPath(Path.Combine(folder, args[at + 1])).TrimEnd('/', '\\');
            return Path.GetDirectoryName(library) ?? folder;
        }
#else
            Path.Combine(Application.streamingAssetsPath, "Purr");
#endif

        // The folder whose build Play runs: BuildFolder, but for the editor's optimized Play, whose build is beside it
        // (Editor/PurrOptimizedPlay.cs)
#if UNITY_EDITOR
        internal static Func<string> FindPlayFolder;
        internal static string PlayFolder => FindPlayFolder?.Invoke() ?? BuildFolder;
#else
        internal static string PlayFolder => BuildFolder;
#endif

        // Where a missing build is made
        internal const string BuildNow = "press Build now in Project Settings > PurrNet Cheetah and fix the errors in the Console";
#if UNITY_EDITOR
        internal static string BuildHint => IsVirtualPlayer ? "this virtual player plays the main editor's build: in the main editor, " + BuildNow : BuildNow;
#else
        internal static string BuildHint => BuildNow;
#endif

        // A player's game, linked in by hand: purr_host_library of its library, and its pack's bytes (unmanaged,
        // for the process's life, as the library is). Zero in the editor, whose embed loads the game's builds itself.
        public IntPtr Game { get; private set; }
        public IntPtr Pack { get; private set; }
        public int PackSize { get; private set; }

        // Opens the embed purr built in `folder`, or null after saying why in the Console.
        public static PurrLibrary Open(string folder)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return OpenWeb();
#elif PURR_LINKED
            return OpenLinked();
#else
            if (Application.platform == RuntimePlatform.Android) return OpenWhole(AndroidLibrary);
            var built = Path.Combine(folder, LibraryName);
            if (!File.Exists(built))
            {
                Debug.LogError(Application.isEditor
                    ? $"Purr: {built} is missing, so the game isn't built. To build it, {BuildHint}."
                    : $"Purr: {built} isn't in this player, so the game can't run. {Rebuild}");
                return null;
            }
            var load = built;
            if (Application.isEditor)
            {
                // A copy of its own, named for when it was built, so purr can write the next one meanwhile
#if UNITY_EDITOR
                var loaded = Path.Combine(OwnFolder, "Library", "Purr", "loaded");
#else
                var loaded = Path.Combine(folder, "loaded");
#endif
                Directory.CreateDirectory(loaded);
                var stamp = File.GetLastWriteTimeUtc(built).Ticks;
                load = Path.Combine(loaded, Path.GetFileNameWithoutExtension(LibraryName) + "-" + stamp + LibrarySuffix);
                try
                {
                    if (!File.Exists(load)) File.Copy(built, load);
                }
                catch (IOException e)
                {
                    Debug.LogError($"Purr: can't copy {built} to load it: {e.Message}");
                    return null;
                }
            }
            var handle = NativeLoader.Load(load, out var error);
            if (handle == IntPtr.Zero)
            {
                Debug.LogError($"Purr: can't load {load}: {error}");
                return null;
            }
            var library = new PurrLibrary { handle = handle };
            if (!library.Bind() || (!Application.isEditor && !library.LinkGame(folder)))
            {
                library.Dispose();
                return null;
            }
            return library;
#endif
        }

        // A player whose game and embed are one library, found by its name among the app's own (Android): the embed's
        // functions, the game's table and its pack, which is inside the library, are all its.
        static PurrLibrary OpenWhole(string name)
        {
            var handle = NativeLoader.Load(name, out var error);
            if (handle == IntPtr.Zero)
            {
                Debug.LogError($"Purr: can't load {name}: {error}. Build the player again with the PurrNet Cheetah package, for ARM64 or x86-64.");
                return null;
            }
            var library = new PurrLibrary { handle = handle };
            if (!library.Bind())
            {
                library.Dispose();
                return null;
            }
            var entry = (delegate* unmanaged[Cdecl]<IntPtr>)NativeLoader.Find(handle, "purr_host_library");
            var packed = (delegate* unmanaged[Cdecl]<ulong*, IntPtr>)NativeLoader.Find(handle, "purr_host_library_pack");
            library.Game = entry != null ? entry() : IntPtr.Zero;
            if (library.Game == IntPtr.Zero || packed == null)
            {
                Debug.LogError($"Purr: {name} has no purr_host_library, so it isn't a player's game library. Build the player again.");
                library.Dispose();
                return null;
            }
            ulong size = 0;
            library.Pack = packed(&size);
            library.PackSize = (int)Math.Min(size, int.MaxValue);
            return library;
        }

        // What puts a missing file of the game's back in a player: said wherever one is missing
        const string Rebuild = "Build the player again in Unity with the PurrNet Cheetah package, and keep its whole data folder (StreamingAssets/Purr holds the game).";

        // The file in a player's folder that says which purr built what is in it (PurrPlayerBuild writes it from the
        // build's own)
        public const string MadeByFile = "made-by";

        // A player's: the game's library and its pack, from `folder`.
        bool LinkGame(string folder)
        {
            var path = Path.Combine(folder, "game" + LibrarySuffix);
            if (!File.Exists(path))
            {
                Debug.LogError($"Purr: {path} isn't in this player, so the game can't run. {Rebuild}");
                return false;
            }
            var game = NativeLoader.Load(path, out var error);
            if (game == IntPtr.Zero)
            {
                Debug.LogError($"Purr: can't load {path} ({error}), so the game can't run. A library it needs may be missing next to it. {Rebuild}");
                return false;
            }
            var entry = (delegate* unmanaged[Cdecl]<IntPtr>)NativeLoader.Find(game, "purr_host_library");
            Game = entry != null ? entry() : IntPtr.Zero;
            if (Game == IntPtr.Zero)
            {
                Debug.LogError($"Purr: {path} has no purr_host_library, so it isn't a game library. {Rebuild}");
                return false;
            }
            // One build made the embed and the game, and its purr is said beside them. A game's library that says
            // another purr was put there from another build: its tables are another engine's, and nothing of it is
            // run.
            var maker = (delegate* unmanaged[Cdecl]<IntPtr>)NativeLoader.Find(game, "purr_host_library_made_by");
            var games = maker != null ? Marshal.PtrToStringAnsi(maker()) : null;
            var said = Path.Combine(folder, MadeByFile);
            if (File.Exists(said))
            {
                var by = File.ReadAllText(said).Trim();
                if (games != by)
                {
                    Game = IntPtr.Zero;
                    Debug.LogError($"Purr: {path} was built by purr {games ?? "of an unknown version"}, but the rest of this player by purr {by}, so the game can't run. Build the player again and replace all of its files.");
                    return false;
                }
            }
            // ...and the embed says which purr built it (purr_embed_built_by): one that was replaced, with the game
            // and `made-by` left as they were, would read the game's tables as another purr laid them out. The embed
            // takes a table it is handed as its own build's, so it is asked here.
            var hosts = Marshal.PtrToStringAnsi(builtByFn());
            if (hosts != null && games != hosts)
            {
                Game = IntPtr.Zero;
                Debug.LogError($"Purr: {Path.Combine(folder, LibraryName)} was built by purr {hosts}, but the game next to it ({path}) by purr {games ?? "of an unknown version"}, so the game can't run. Build the player again and replace all of its files.");
                return false;
            }
            var pack = Path.Combine(folder, "pack");
            if (File.Exists(pack))
            {
                var bytes = File.ReadAllBytes(pack);
                Pack = Marshal.AllocHGlobal(Math.Max(1, bytes.Length));
                Marshal.Copy(bytes, 0, Pack, bytes.Length);
                PackSize = bytes.Length;
            }
            return true;
        }

        bool Bind()
        {
            abiFn = (delegate* unmanaged[Cdecl]<uint>)Find("purr_embed_abi");
            if (abiFn == null || abiFn() != Abi)
            {
                var hint = "";
#if UNITY_EDITOR
                hint = AbiMismatchHint?.Invoke() ?? "";
#endif
                Debug.LogError($"Purr: {LibraryName} doesn't match this package (its ABI is {(abiFn == null ? 0 : abiFn())}, the package's {Abi}). Update the package and purr to matching versions.{hint}");
                return false;
            }
            createFn = (delegate* unmanaged[Cdecl]<PurrEmbedDesc*, IntPtr>)Find("purr_embed_create");
            destroyFn = (delegate* unmanaged[Cdecl]<IntPtr, void>)Find("purr_embed_destroy");
            frameFn = (delegate* unmanaged[Cdecl]<IntPtr, float, PurrEmbedInput*, float, float, double>)Find("purr_embed_frame");
            statusFn = (delegate* unmanaged[Cdecl]<IntPtr, PurrEmbedStatus*, void>)Find("purr_embed_status_of");
            requestFn = (delegate* unmanaged[Cdecl]<IntPtr, uint, byte*, uint, byte>)Find("purr_embed_request");
            backgroundFn = (delegate* unmanaged[Cdecl]<IntPtr, byte, void>)Find("purr_embed_background");
            viewFn = (delegate* unmanaged[Cdecl]<IntPtr, uint*, byte*>)Find("purr_embed_view");
            schemaFn = (delegate* unmanaged[Cdecl]<IntPtr, uint*, byte*>)Find("purr_embed_schema");
#if PURR_HAS_DEV_CONSOLE && !PURR_LINKED && (!UNITY_WEBGL || UNITY_EDITOR)
            consoleFn = (delegate* unmanaged[Cdecl]<IntPtr, byte*, uint, byte*>)Find("purr_embed_console");
#endif
            commandFn = (delegate* unmanaged[Cdecl]<IntPtr, uint, ulong, ulong, void*, uint, byte>)Find("purr_embed_command");
            openingFn = (delegate* unmanaged[Cdecl]<IntPtr, uint, void*, uint, byte>)Find("purr_embed_opening");
            travelFn = (delegate* unmanaged[Cdecl]<IntPtr, PurrTravel*, void>)Find("purr_embed_travel_of");
            travelKeepFn = (delegate* unmanaged[Cdecl]<IntPtr, float, void>)Find("purr_embed_travel_keep");
            pauseFn = (delegate* unmanaged[Cdecl]<IntPtr, byte, byte>)Find("purr_embed_pause");
            stepFn = (delegate* unmanaged[Cdecl]<IntPtr, byte>)Find("purr_embed_step");
            showFn = (delegate* unmanaged[Cdecl]<IntPtr, uint, byte>)Find("purr_embed_show");
            continueFn = (delegate* unmanaged[Cdecl]<IntPtr, byte>)Find("purr_embed_continue");
            recordingFn = (delegate* unmanaged[Cdecl]<IntPtr, uint*, byte*>)Find("purr_embed_recording");
            replayFn = (delegate* unmanaged[Cdecl]<IntPtr, byte*, uint, byte>)Find("purr_embed_replay");
            replayEndFn = (delegate* unmanaged[Cdecl]<IntPtr, void>)Find("purr_embed_replay_end");
            checkpointSaveFn = (delegate* unmanaged[Cdecl]<IntPtr, byte*, byte*, byte*, uint, byte>)Find("purr_embed_checkpoint_save");
            checkpointGoFn = (delegate* unmanaged[Cdecl]<IntPtr, byte*, byte*, byte*, uint, byte>)Find("purr_embed_checkpoint_go");
            checkpointSaveBytesFn = (delegate* unmanaged[Cdecl]<IntPtr, uint*, byte*, uint, byte*>)Find("purr_embed_checkpoint_save_bytes");
            checkpointLoadBytesFn = (delegate* unmanaged[Cdecl]<IntPtr, byte*, uint, byte*, uint, byte>)Find("purr_embed_checkpoint_load_bytes");
            logFn = (delegate* unmanaged[Cdecl]<IntPtr, uint*, byte*>)Find("purr_embed_log");
            viewWantFn = (delegate* unmanaged[Cdecl]<IntPtr, ulong*, uint, ulong*, ulong*, uint, void>)Find("purr_embed_view_want");
            viewAgainFn = (delegate* unmanaged[Cdecl]<IntPtr, byte>)Find("purr_embed_view_again");
            lateViewsFn = (delegate* unmanaged[Cdecl]<IntPtr, PurrEntityId*, uint, byte, byte>)Find("purr_embed_late_views");
            viewPassFn = (delegate* unmanaged[Cdecl]<IntPtr, uint, byte>)Find("purr_embed_view_pass");
            viewVerifiedFn = (delegate* unmanaged[Cdecl]<IntPtr, uint*, byte*>)Find("purr_embed_view_verified");
            localObjectFn = (delegate* unmanaged[Cdecl]<IntPtr, uint, uint, ulong, ulong, uint, byte>)Find("purr_embed_local_object");
            localValueFn = (delegate* unmanaged[Cdecl]<IntPtr, uint, ulong, ulong, void*, uint, byte>)Find("purr_embed_local_value");
            localFieldFn = (delegate* unmanaged[Cdecl]<IntPtr, uint, uint, ulong, ulong, void*, uint, byte>)Find("purr_embed_local_field");
            readLocalFieldFn = (delegate* unmanaged[Cdecl]<IntPtr, uint, uint, ulong, ulong, uint*, byte*>)Find("purr_embed_read_local_field");
            workFn = (delegate* unmanaged[Cdecl]<IntPtr, uint, uint, void*, uint, ulong>)Find("purr_embed_work");
            workResultFn = (delegate* unmanaged[Cdecl]<IntPtr, ulong, byte**, uint*, int>)Find("purr_embed_work_result");
            workNextFn = (delegate* unmanaged[Cdecl]<IntPtr, ulong>)Find("purr_embed_work_next");
            workEndFn = (delegate* unmanaged[Cdecl]<IntPtr, ulong, void>)Find("purr_embed_work_end");
            workPriorityFn = (delegate* unmanaged[Cdecl]<IntPtr, ulong, uint, void>)Find("purr_embed_work_priority");
            inspectFn = (delegate* unmanaged[Cdecl]<IntPtr, uint*, byte*>)Find("purr_embed_inspect");
            matchFieldFn = (delegate* unmanaged[Cdecl]<IntPtr, uint, uint, ulong, ulong, void*, uint, byte>)Find("purr_embed_match_field");
            networkSupplyFn = (delegate* unmanaged[Cdecl]<IntPtr, byte, uint, void>)Find("purr_embed_network_supply");
            tickRateFn = (delegate* unmanaged[Cdecl]<IntPtr, uint, void>)Find("purr_embed_tick_rate");
            networkFn = (delegate* unmanaged[Cdecl]<IntPtr, PurrEmbedNetwork*, void>)Find("purr_embed_network_of");
            networkAddressFn = (delegate* unmanaged[Cdecl]<IntPtr, uint, byte*, void>)Find("purr_embed_network_address");
            networkPeerFn = (delegate* unmanaged[Cdecl]<IntPtr, uint, uint, byte, byte>)Find("purr_embed_network_peer");
            networkFailedFn = (delegate* unmanaged[Cdecl]<IntPtr, uint, uint, byte*, byte>)Find("purr_embed_network_failed");
            networkPlaceFn = (delegate* unmanaged[Cdecl]<IntPtr, uint, uint, byte*, byte>)Find("purr_embed_network_place");
            networkSelfFn = (delegate* unmanaged[Cdecl]<IntPtr, uint, void>)Find("purr_embed_network_self");
            networkInFn =(delegate* unmanaged[Cdecl]<IntPtr, uint, byte*, uint, uint>)Find("purr_embed_network_in");
            networkOutFn = (delegate* unmanaged[Cdecl]<IntPtr, uint*, byte*>)Find("purr_embed_network_out");
            authenticatesFn = (delegate* unmanaged[Cdecl]<IntPtr, byte, void>)Find("purr_embed_authenticates");
            proofWantedFn = (delegate* unmanaged[Cdecl]<IntPtr, byte>)Find("purr_embed_proof_wanted");
            proveFn = (delegate* unmanaged[Cdecl]<IntPtr, byte*, uint, void>)Find("purr_embed_prove");
            proveFailedFn = (delegate* unmanaged[Cdecl]<IntPtr, byte*, void>)Find("purr_embed_prove_failed");
            checkNextFn = (delegate* unmanaged[Cdecl]<IntPtr, PurrEmbedCheck*, byte>)Find("purr_embed_check_next");
            checkAnswerFn = (delegate* unmanaged[Cdecl]<IntPtr, ulong, byte*, uint, byte*, byte>)Find("purr_embed_check_answer");
            builtByFn = (delegate* unmanaged[Cdecl]<IntPtr>)Find("purr_embed_built_by");
            reloadCheckFn = (delegate* unmanaged[Cdecl]<IntPtr, void>)Find("purr_embed_reload_check");
            reloadFromFn = (delegate* unmanaged[Cdecl]<IntPtr, byte*, void>)Find("purr_embed_reload_from");
            profileFn = (delegate* unmanaged[Cdecl]<IntPtr, byte, void>)Find("purr_embed_profile");
            profileOfFn = (delegate* unmanaged[Cdecl]<IntPtr, uint*, byte*>)Find("purr_embed_profile_of");
            desyncCheckFn = (delegate* unmanaged[Cdecl]<IntPtr, byte, void>)Find("purr_embed_desync_check");
#if UNITY_EDITOR
            consensusRegistersFn = (delegate* unmanaged[Cdecl]<IntPtr, byte, void>)Find("purr_embed_consensus_registers");
            consensusUnregisteredFn = (delegate* unmanaged[Cdecl]<IntPtr, byte*, uint*, byte>)Find("purr_embed_consensus_unregistered");
            consensusRegisteredFn = (delegate* unmanaged[Cdecl]<IntPtr, byte*, void>)Find("purr_embed_consensus_registered");
            consensusRefusalFn = (delegate* unmanaged[Cdecl]<IntPtr, byte*>)Find("purr_embed_consensus_refusal");
            shareFn = (delegate* unmanaged[Cdecl]<IntPtr, byte*, uint, void>)Find("purr_embed_share");
            shareSayFn = (delegate* unmanaged[Cdecl]<IntPtr, uint, byte*, uint, byte>)Find("purr_embed_share_say");
            shareNextFn = (delegate* unmanaged[Cdecl]<IntPtr, byte**, uint*, uint>)Find("purr_embed_share_next");
            shareMergeFn = (delegate* unmanaged[Cdecl]<byte*, uint, byte*, uint, byte*, uint, uint*, byte*, byte*>)Find("purr_embed_share_merge");
#endif
            if (createFn == null || destroyFn == null || frameFn == null || statusFn == null || requestFn == null || backgroundFn == null
                || viewFn == null || schemaFn == null || commandFn == null
                || travelFn == null || travelKeepFn == null || pauseFn == null || stepFn == null || showFn == null
                || continueFn == null || recordingFn == null || replayFn == null || replayEndFn == null || logFn == null || viewWantFn == null || viewAgainFn == null || lateViewsFn == null || viewPassFn == null || viewVerifiedFn == null
                || localObjectFn == null || localValueFn == null || localFieldFn == null || readLocalFieldFn == null
                || workFn == null || workResultFn == null || workNextFn == null || workEndFn == null || workPriorityFn == null || inspectFn == null || matchFieldFn == null || checkpointSaveFn == null || checkpointGoFn == null
                || networkSupplyFn == null || tickRateFn == null || networkFn == null || networkAddressFn == null || networkPeerFn == null
                || networkFailedFn == null || networkPlaceFn == null || networkSelfFn == null || networkInFn == null || networkOutFn == null
                || authenticatesFn == null || proofWantedFn == null || proveFn == null || proveFailedFn == null
                || checkNextFn == null || checkAnswerFn == null
                || builtByFn == null || reloadCheckFn == null || reloadFromFn == null || profileFn == null || profileOfFn == null
#if UNITY_EDITOR
                || consensusRegistersFn == null || consensusUnregisteredFn == null || consensusRegisteredFn == null || consensusRefusalFn == null
                || shareFn == null || shareSayFn == null || shareNextFn == null || shareMergeFn == null
#endif
                )
            {
                Debug.LogError($"Purr: {LibraryName} is missing functions this package needs. Build the game again with a matching purr.");
                return false;
            }
            return true;
        }

        IntPtr Find(string name)
        {
            return NativeLoader.Find(handle, name);
        }

        // Optional and independent. Query only at socket open so older games
        // never advertise a wire format they cannot handle.
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] static extern uint PurrWebConsensusSnapshotBytes();
        [DllImport("__Internal")] static extern int PurrWebConsensusReady();
        [DllImport("__Internal")] static extern int PurrWebConsensusMargin();
        [DllImport("__Internal")] static extern int PurrWebConsensusWorlds();
        [DllImport("__Internal")] static extern int PurrWebConsensusOmit();
        [DllImport("__Internal")] static extern int PurrWebConsensusTrip();
        [DllImport("__Internal")] static extern uint PurrWebConsensusRate();
        internal uint ConsensusSnapshotBytes() => PurrWebConsensusSnapshotBytes();
        internal bool ConsensusReady() => PurrWebConsensusReady() == 1;
        internal bool ConsensusMargin() => PurrWebConsensusMargin() == 1;
        internal bool ConsensusWorlds() => PurrWebConsensusWorlds() == 1;
        internal bool ConsensusOmit() => PurrWebConsensusOmit() == 1;
        internal bool ConsensusTrip() => PurrWebConsensusTrip() == 1;
        internal uint ConsensusRate() => PurrWebConsensusRate();
#else
        internal uint ConsensusSnapshotBytes()
        {
            if (handle == IntPtr.Zero) return 0;
            var limit = (delegate* unmanaged[Cdecl]<uint>)Find("purr_embed_consensus_snapshot_bytes");
            return limit == null ? 0u : limit();
        }

        internal bool ConsensusReady()
        {
            if (handle == IntPtr.Zero) return false;
            var version = (delegate* unmanaged[Cdecl]<uint>)Find("purr_embed_consensus_ready");
            return version != null && version() == 1;
        }

        internal bool ConsensusMargin()
        {
            if (handle == IntPtr.Zero) return false;
            var version = (delegate* unmanaged[Cdecl]<uint>)Find("purr_embed_consensus_margin");
            return version != null && version() == 1;
        }

        // Gives its world as far as the relay says, takes one passed on from another player, and comes back with
        // its own after a lost connection
        internal bool ConsensusWorlds()
        {
            if (handle == IntPtr.Zero) return false;
            var version = (delegate* unmanaged[Cdecl]<uint>)Find("purr_embed_consensus_worlds");
            return version != null && version() == 1;
        }

        // Accepts compact decisions where unchanged inputs are left out (same_mask)
        internal bool ConsensusOmit()
        {
            if (handle == IntPtr.Zero) return false;
            var version = (delegate* unmanaged[Cdecl]<uint>)Find("purr_embed_consensus_omit");
            return version != null && version() == 1;
        }

        // Takes the round trip to the relay before the welcome, for the first inputs to go far enough ahead
        internal bool ConsensusTrip()
        {
            if (handle == IntPtr.Zero) return false;
            var version = (delegate* unmanaged[Cdecl]<uint>)Find("purr_embed_consensus_trip");
            return version != null && version() == 1;
        }

        // 0 for a game from before rooms had a rate and inputs of over 64 bytes
        internal uint ConsensusRate()
        {
            if (handle == IntPtr.Zero) return 0;
            var rate = (delegate* unmanaged[Cdecl]<uint>)Find("purr_embed_consensus_rate");
            return rate == null ? 0u : rate();
        }
#endif

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] static extern int PurrWebWorkersCreate();
        [DllImport("__Internal")] static extern void PurrWebWorkersFrame();
        [DllImport("__Internal")] static extern void PurrWebWorkersDestroy();
        internal IntPtr OpenWorkers() => PurrWebWorkersCreate() == 0 ? IntPtr.Zero : new IntPtr(2);
        internal void PumpWorkers(IntPtr queue) => PurrWebWorkersFrame();
        internal void CloseWorkers(IntPtr queue) => PurrWebWorkersDestroy();
#elif PURR_LINKED
        [DllImport("__Internal")] static extern ulong purr_host_library_shape();
        [DllImport("__Internal")] static extern IntPtr purr_embed_workers_create(IntPtr game, ulong shape);
        [DllImport("__Internal")] static extern void purr_embed_workers_frame(IntPtr queue);
        internal IntPtr OpenWorkers() => purr_embed_workers_create(Game, purr_host_library_shape());
        internal void PumpWorkers(IntPtr queue) => purr_embed_workers_frame(queue);
        internal void CloseWorkers(IntPtr queue) => Destroy(queue);
#else
        delegate* unmanaged[Cdecl]<IntPtr, void> pumpWorkers;
        internal IntPtr OpenWorkers()
        {
            var game = PurrNative.GameLibrary();
            if (game == IntPtr.Zero) return IntPtr.Zero;
            var entry = (delegate* unmanaged[Cdecl]<IntPtr>)NativeLoader.Find(game, "purr_host_library");
            var shape = (delegate* unmanaged[Cdecl]<ulong>)NativeLoader.Find(game, "purr_host_library_shape");
            var open = (delegate* unmanaged[Cdecl]<IntPtr, ulong, IntPtr>)Find("purr_embed_workers_create");
            pumpWorkers = (delegate* unmanaged[Cdecl]<IntPtr, void>)Find("purr_embed_workers_frame");
            return entry == null || shape == null || open == null || pumpWorkers == null ? IntPtr.Zero : open(entry(), shape());
        }
        internal void PumpWorkers(IntPtr queue) => pumpWorkers(queue);
        internal void CloseWorkers(IntPtr queue) => Destroy(queue);
#endif

        // purr/embed.h's calls. On the web they go to Purr's own program beside Unity's (Purr.jslib), which copies
        // input in and the packet, schema and status out.
#if UNITY_WEBGL && !UNITY_EDITOR
        internal IntPtr Create(PurrEmbedDesc* desc) => PurrWebCreate(desc);
        public void Destroy(IntPtr embed) => PurrWebDestroy();
        public void ReloadCheck(IntPtr embed) { }
        public double Frame(IntPtr embed, float seconds, PurrEmbedInput* input, float width, float height) =>
            PurrWebFrame(seconds, input, sizeof(PurrEmbedInput), width, height);
        public void Status(IntPtr embed, PurrEmbedStatus* status) => PurrWebStatus(status, sizeof(PurrEmbedStatus));
        public byte Request(IntPtr embed, uint kind, byte* text, uint port) => (byte)PurrWebRequest(kind, text, port);
        public void Background(IntPtr embed, byte hidden) => PurrWebBackground(hidden);
        // Where the match's time goes is the editor's Profiler window's, which a page has none of
        public void Profile(IntPtr embed, byte on) { }
        public byte* ProfileOf(IntPtr embed, uint* size)
        {
            *size = 0;
            return null;
        }
        public byte* View(IntPtr embed, uint* size) => PurrWebView(size);
        // `bits` holds what's read, then as many words again, the local entities shown (purr_embed_view_want's `local`), then
        // `prefabs` bits, those shown by the prefab they're the root of
        public void ViewWant(IntPtr embed, ulong* bits, uint types, uint prefabs) => PurrWebViewWant(bits, types, prefabs);
        public byte ViewAgain(IntPtr embed) => (byte)PurrWebViewAgain();
        public void DesyncCheck(IntPtr embed, byte on) => PurrWebDesyncCheck(on);
        public byte LateViews(IntPtr embed, PurrEntityId* entities, uint count, byte rebuild) => (byte)PurrWebLateViews(entities, count, rebuild);
        public byte ViewPass(IntPtr embed, uint pass) => (byte)PurrWebViewPass(pass);
        public byte* ViewVerified(IntPtr embed, uint* size) => PurrWebViewVerified(size);
        public byte* Schema(IntPtr embed, uint* size) => PurrWebSchema(embed.ToInt32(), size);
        public byte Command(IntPtr embed, uint type, ulong birth, ulong lineage, void* value, uint size) =>
            (byte)PurrWebCommand(type, (uint)birth, (uint)(birth >> 32), (uint)lineage, (uint)(lineage >> 32), value, size);
        public byte Opening(IntPtr embed, uint type, void* value, uint size) => (byte)PurrWebOpening(type, value, size);
        public void Travel(IntPtr embed, PurrTravel* travel) => PurrWebTravel(travel, sizeof(PurrTravel));
        public void TravelKeep(IntPtr embed, float seconds) => PurrWebTravelKeep(seconds);
        public byte Pause(IntPtr embed, byte paused) => (byte)PurrWebPause(paused);
        public byte Step(IntPtr embed) => (byte)PurrWebStep();
        public byte Show(IntPtr embed, uint tick) => (byte)PurrWebShow(tick);
        public byte Continue(IntPtr embed) => (byte)PurrWebContinue();
        public byte* Recording(IntPtr embed, uint* size) => PurrWebRecording(size);
        public byte Replay(IntPtr embed, byte* data, uint size) => (byte)PurrWebReplay(data, size);
        public void ReplayEnd(IntPtr embed) => PurrWebReplayEnd();
        // A page keeps no files of its own: no match is saved to one or gone on with from one, which is said
        public byte CheckpointSave(IntPtr embed, byte* folder, byte* name, byte* said, uint saidSize) => NoFiles(said, saidSize);
        public byte CheckpointGo(IntPtr embed, byte* folder, byte* name, byte* said, uint saidSize) => NoFiles(said, saidSize);
        public byte* CheckpointSaveBytes(IntPtr embed, uint* size, byte* said, uint saidSize)
        {
            if (said != null && saidSize > 0) said[0] = 0;
            return PurrWebCheckpointSave(size);
        }
        public byte CheckpointLoadBytes(IntPtr embed, byte* bytes, uint size, byte* said, uint saidSize)
        {
            if (said != null && saidSize > 0) said[0] = 0;
            return (byte)PurrWebCheckpointLoad(bytes, size);
        }

        static byte NoFiles(byte* said, uint size)
        {
            const string text = "a page keeps no files of its own";
            var length = 0;
            for (; length < text.Length && length + 1 < size; length++) said[length] = (byte)text[length];
            if (size > 0) said[length] = 0;
            return 0;
        }
        // A page's console has what Purr's program says
        public byte* Log(IntPtr embed, uint* size)
        {
            *size = 0;
            return null;
        }
        public byte LocalObject(IntPtr embed, uint type, uint offset, ulong birth, ulong lineage, uint item) =>
            (byte)PurrWebLocalObject(type, offset, (uint)birth, (uint)(birth >> 32), (uint)lineage, (uint)(lineage >> 32), item);
        public byte LocalValue(IntPtr embed, uint type, ulong birth, ulong lineage, void* value, uint size) =>
            (byte)PurrWebLocalValue(type, (uint)birth, (uint)(birth >> 32), (uint)lineage, (uint)(lineage >> 32), value, size);
        public byte LocalField(IntPtr embed, uint type, uint offset, ulong birth, ulong lineage, void* value, uint size) =>
            (byte)PurrWebLocalField(type, offset, (uint)birth, (uint)(birth >> 32), (uint)lineage, (uint)(lineage >> 32), value, size);
        public byte* ReadLocalField(IntPtr embed, uint type, uint offset, ulong birth, ulong lineage, uint* size) =>
            PurrWebReadLocalField(type, offset, (uint)birth, (uint)(birth >> 32), (uint)lineage, (uint)(lineage >> 32), size);
        // A work's number in two halves, as the page's numbers are 32 bits (Purr.jslib)
        public ulong Work(IntPtr embed, uint worker, uint priority, void* value, uint size)
        {
            uint high = 0;
            var low = PurrWebWork(embed.ToInt32(), worker, priority, value, size, &high);
            return low | (ulong)high << 32;
        }
        public int WorkResult(IntPtr embed, ulong work, byte** result, uint* size) => PurrWebWorkResult(embed.ToInt32(), (uint)work, (uint)(work >> 32), result, size);
        public ulong WorkNext(IntPtr embed)
        {
            uint high = 0;
            var low = PurrWebWorkNext(embed.ToInt32(), &high);
            return low | (ulong)high << 32;
        }
        public void WorkEnd(IntPtr embed, ulong work) => PurrWebWorkEnd(embed.ToInt32(), (uint)work, (uint)(work >> 32));
        public void WorkPriority(IntPtr embed, ulong work, uint priority) => PurrWebWorkPriority(embed.ToInt32(), (uint)work, (uint)(work >> 32), priority);
        // The state inspected and a debugger's change of the match are the editor's (PurrInspect): a page has neither
        public byte* Inspect(IntPtr embed, uint* size)
        {
            *size = 0;
            return null;
        }
        public byte MatchField(IntPtr embed, uint type, uint offset, ulong birth, ulong lineage, void* value, uint size) => 0;
        public void NetworkSupply(IntPtr embed, byte supplied, uint datagram) => PurrWebNetworkSupply(supplied, datagram);
        public void TickRate(IntPtr embed, uint rate) => PurrWebTickRate(rate);
        public void Network(IntPtr embed, PurrEmbedNetwork* state) => PurrWebNetwork(state, sizeof(PurrEmbedNetwork));
        public void NetworkAddress(IntPtr embed, uint serial, byte* text) => PurrWebNetworkAddress(serial, text);
        public byte NetworkPeer(IntPtr embed, uint serial, uint peer, byte connected) => (byte)PurrWebNetworkPeer(serial, peer, connected);
        public byte NetworkFailed(IntPtr embed, uint serial, uint reason, byte* message) => (byte)PurrWebNetworkFailed(serial, reason, message);
        public byte NetworkPlace(IntPtr embed, uint serial, uint peer, byte* where) => (byte)PurrWebNetworkPlace(serial, peer, where);
        public void NetworkSelf(IntPtr embed, uint number) => PurrWebNetworkSelf(number);
        public uint NetworkIn(IntPtr embed, uint serial, byte* records, uint size) => PurrWebNetworkIn(serial, records, size);
        public byte* NetworkOut(IntPtr embed, uint* size) => PurrWebNetworkOut(size);
        // False until the page's program runs: said again then
        public bool Authenticates(IntPtr embed, byte on) => PurrWebAuthenticates(on) != 0;
        public byte ProofWanted(IntPtr embed) => (byte)PurrWebProofWanted();
        public void Prove(IntPtr embed, byte* proof, uint size) => PurrWebProve(proof, size);
        public void ProveFailed(IntPtr embed, byte* message) => PurrWebProveFailed(message);
        public byte CheckNext(IntPtr embed, PurrEmbedCheck* check)
        {
            *check = default;
            uint size = 0;
            check->id = PurrWebCheckNext(&size);
            check->proof = check->id != 0 ? PurrWebCheckProof() : null;
            check->size = size;
            return (byte)(check->id != 0 ? 1 : 0);
        }
        public byte CheckAnswer(IntPtr embed, ulong id, byte* account, uint size, byte* message) =>
            (byte)PurrWebCheckAnswer((uint)id, account, size, message);

        [DllImport("__Internal")] static extern IntPtr PurrWebCreate(PurrEmbedDesc* desc);
        [DllImport("__Internal")] internal static extern int PurrWebLoaded();
        [DllImport("__Internal")] static extern void PurrWebDestroy();
        [DllImport("__Internal")] static extern double PurrWebFrame(float seconds, PurrEmbedInput* input, int size, float width, float height);
        [DllImport("__Internal")] static extern void PurrWebStatus(PurrEmbedStatus* status, int size);
        [DllImport("__Internal")] static extern int PurrWebRequest(uint kind, byte* text, uint port);
        [DllImport("__Internal")] static extern void PurrWebBackground(byte hidden);
        [DllImport("__Internal")] static extern byte* PurrWebView(uint* size);
        [DllImport("__Internal")] static extern void PurrWebViewWant(ulong* bits, uint types, uint prefabs);
        [DllImport("__Internal")] static extern int PurrWebViewAgain();
        [DllImport("__Internal")] static extern int PurrWebLateViews(PurrEntityId* entities, uint count, byte rebuild);
        [DllImport("__Internal")] static extern int PurrWebViewPass(uint pass);
        [DllImport("__Internal")] static extern byte* PurrWebViewVerified(uint* size);
        [DllImport("__Internal")] static extern byte* PurrWebSchema(int embed, uint* size);
        [DllImport("__Internal")] static extern int PurrWebCommand(uint type, uint birthLow, uint birthHigh, uint lineageLow, uint lineageHigh, void* value, uint size);
        [DllImport("__Internal")] static extern int PurrWebOpening(uint type, void* value, uint size);
        [DllImport("__Internal")] static extern void PurrWebTravel(PurrTravel* travel, int size);
        [DllImport("__Internal")] static extern void PurrWebTravelKeep(float seconds);
        [DllImport("__Internal")] static extern int PurrWebPause(byte paused);
        [DllImport("__Internal")] static extern int PurrWebStep();
        [DllImport("__Internal")] static extern int PurrWebShow(uint tick);
        [DllImport("__Internal")] static extern int PurrWebContinue();
        [DllImport("__Internal")] static extern byte* PurrWebRecording(uint* size);
        [DllImport("__Internal")] static extern int PurrWebReplay(byte* data, uint size);
        [DllImport("__Internal")] static extern void PurrWebReplayEnd();
        [DllImport("__Internal")] static extern void PurrWebDesyncCheck(byte on);
        [DllImport("__Internal")] static extern byte* PurrWebCheckpointSave(uint* size);
        [DllImport("__Internal")] static extern int PurrWebCheckpointLoad(byte* data, uint size);
        [DllImport("__Internal")] static extern int PurrWebLocalObject(uint type, uint offset, uint birthLow, uint birthHigh, uint lineageLow, uint lineageHigh, uint item);
        [DllImport("__Internal")] static extern int PurrWebLocalValue(uint type, uint birthLow, uint birthHigh, uint lineageLow, uint lineageHigh, void* value, uint size);
        [DllImport("__Internal")] static extern int PurrWebLocalField(uint type, uint offset, uint birthLow, uint birthHigh, uint lineageLow, uint lineageHigh, void* value, uint size);
        [DllImport("__Internal")] static extern byte* PurrWebReadLocalField(uint type, uint offset, uint birthLow, uint birthHigh, uint lineageLow, uint lineageHigh, uint* size);
        [DllImport("__Internal")] static extern uint PurrWebWork(int embed, uint worker, uint priority, void* value, uint size, uint* high);
        [DllImport("__Internal")] static extern int PurrWebWorkResult(int embed, uint low, uint high, byte** result, uint* size);
        [DllImport("__Internal")] static extern uint PurrWebWorkNext(int embed, uint* high);
        [DllImport("__Internal")] static extern void PurrWebWorkEnd(int embed, uint low, uint high);
        [DllImport("__Internal")] static extern void PurrWebWorkPriority(int embed, uint low, uint high, uint priority);
        [DllImport("__Internal")] static extern void PurrWebNetworkSupply(byte supplied, uint datagram);
        [DllImport("__Internal")] static extern void PurrWebTickRate(uint rate);
        [DllImport("__Internal")] static extern void PurrWebNetwork(PurrEmbedNetwork* state, int size);
        [DllImport("__Internal")] static extern void PurrWebNetworkAddress(uint serial, byte* text);
        [DllImport("__Internal")] static extern int PurrWebNetworkPeer(uint serial, uint peer, byte connected);
        [DllImport("__Internal")] static extern int PurrWebNetworkFailed(uint serial, uint reason, byte* message);
        [DllImport("__Internal")] static extern int PurrWebNetworkPlace(uint serial, uint peer, byte* where);
        [DllImport("__Internal")] static extern void PurrWebNetworkSelf(uint number);
        [DllImport("__Internal")] static extern uint PurrWebNetworkIn(uint serial, byte* records, uint size);
        [DllImport("__Internal")] static extern byte* PurrWebNetworkOut(uint* size);
        [DllImport("__Internal")] static extern int PurrWebAuthenticates(byte on);
        [DllImport("__Internal")] static extern int PurrWebProofWanted();
        [DllImport("__Internal")] static extern void PurrWebProve(byte* proof, uint size);
        [DllImport("__Internal")] static extern void PurrWebProveFailed(byte* message);
        [DllImport("__Internal")] static extern uint PurrWebCheckNext(uint* size);
        [DllImport("__Internal")] static extern byte* PurrWebCheckProof();
        [DllImport("__Internal")] static extern int PurrWebCheckAnswer(uint id, byte* account, uint size, byte* message);

        // Purr's program on the page: it loads beside Unity's (PurrWebBuild put it in the page), and starts when
        // PurrRunner does.
        static PurrLibrary OpenWeb() => new PurrLibrary();
#elif PURR_LINKED
        internal IntPtr Create(PurrEmbedDesc* desc) => purr_embed_create(desc);
        public void Destroy(IntPtr embed) => purr_embed_destroy(embed);
        public void ReloadCheck(IntPtr embed) { }
        public double Frame(IntPtr embed, float seconds, PurrEmbedInput* input, float width, float height) =>
            purr_embed_frame(embed, seconds, input, width, height);
        public void Status(IntPtr embed, PurrEmbedStatus* status) => purr_embed_status_of(embed, status);
        public byte Request(IntPtr embed, uint kind, byte* text, uint port) => purr_embed_request(embed, kind, text, port);
        public void Background(IntPtr embed, byte hidden) => purr_embed_background(embed, hidden);
        public void Profile(IntPtr embed, byte on) => purr_embed_profile(embed, on);
        public byte* ProfileOf(IntPtr embed, uint* size) => purr_embed_profile_of(embed, size);
        public void DesyncCheck(IntPtr embed, byte on) => purr_embed_desync_check(embed, on);
        [DllImport("__Internal")] static extern void purr_embed_profile(IntPtr embed, byte on);
        [DllImport("__Internal")] static extern byte* purr_embed_profile_of(IntPtr embed, uint* size);
        [DllImport("__Internal")] static extern void purr_embed_desync_check(IntPtr embed, byte on);
        public byte* View(IntPtr embed, uint* size) => purr_embed_view(embed, size);
        public byte* Schema(IntPtr embed, uint* size) => purr_embed_schema(embed, size);
        public byte Command(IntPtr embed, uint type, ulong birth, ulong lineage, void* value, uint size) =>
            purr_embed_command(embed, type, birth, lineage, value, size);
        public byte Opening(IntPtr embed, uint type, void* value, uint size) => purr_embed_opening(embed, type, value, size);
        public void Travel(IntPtr embed, PurrTravel* travel) => purr_embed_travel_of(embed, travel);
        public void TravelKeep(IntPtr embed, float seconds) => purr_embed_travel_keep(embed, seconds);
        public byte Pause(IntPtr embed, byte paused) => purr_embed_pause(embed, paused);
        public byte Step(IntPtr embed) => purr_embed_step(embed);
        public byte Show(IntPtr embed, uint tick) => purr_embed_show(embed, tick);
        public byte Continue(IntPtr embed) => purr_embed_continue(embed);
        public byte* Recording(IntPtr embed, uint* size) => purr_embed_recording(embed, size);
        public byte Replay(IntPtr embed, byte* data, uint size) => purr_embed_replay(embed, data, size);
        public void ReplayEnd(IntPtr embed) => purr_embed_replay_end(embed);
        public byte CheckpointSave(IntPtr embed, byte* folder, byte* name, byte* said, uint saidSize) => purr_embed_checkpoint_save(embed, folder, name, said, saidSize);
        public byte CheckpointGo(IntPtr embed, byte* folder, byte* name, byte* said, uint saidSize) => purr_embed_checkpoint_go(embed, folder, name, said, saidSize);
        public byte* CheckpointSaveBytes(IntPtr embed, uint* size, byte* said, uint saidSize) => purr_embed_checkpoint_save_bytes(embed, size, said, saidSize);
        public byte CheckpointLoadBytes(IntPtr embed, byte* bytes, uint size, byte* said, uint saidSize) => purr_embed_checkpoint_load_bytes(embed, bytes, size, said, saidSize);
        public byte* Log(IntPtr embed, uint* size) => purr_embed_log(embed, size);
        public void ViewWant(IntPtr embed, ulong* bits, uint types, uint prefabs) =>
            purr_embed_view_want(embed, bits, types, bits != null ? bits + ((types + 63) >> 6) : null,
                                 bits != null && prefabs > 0 ? bits + ((types + 63) >> 6) * 2 : null, prefabs);
        public byte ViewAgain(IntPtr embed) => purr_embed_view_again(embed);
        public byte LateViews(IntPtr embed, PurrEntityId* entities, uint count, byte rebuild) => purr_embed_late_views(embed, entities, count, rebuild);
        public byte ViewPass(IntPtr embed, uint pass) => purr_embed_view_pass(embed, pass);
        public byte* ViewVerified(IntPtr embed, uint* size) => purr_embed_view_verified(embed, size);
        public byte LocalObject(IntPtr embed, uint type, uint offset, ulong birth, ulong lineage, uint item) =>
            purr_embed_local_object(embed, type, offset, birth, lineage, item);
        public byte LocalValue(IntPtr embed, uint type, ulong birth, ulong lineage, void* value, uint size) =>
            purr_embed_local_value(embed, type, birth, lineage, value, size);
        public byte LocalField(IntPtr embed, uint type, uint offset, ulong birth, ulong lineage, void* value, uint size) =>
            purr_embed_local_field(embed, type, offset, birth, lineage, value, size);
        public byte* ReadLocalField(IntPtr embed, uint type, uint offset, ulong birth, ulong lineage, uint* size) =>
            purr_embed_read_local_field(embed, type, offset, birth, lineage, size);
        public ulong Work(IntPtr embed, uint worker, uint priority, void* value, uint size) => purr_embed_work(embed, worker, priority, value, size);
        public int WorkResult(IntPtr embed, ulong work, byte** result, uint* size) => purr_embed_work_result(embed, work, result, size);
        public ulong WorkNext(IntPtr embed) => purr_embed_work_next(embed);
        public void WorkEnd(IntPtr embed, ulong work) => purr_embed_work_end(embed, work);
        public void WorkPriority(IntPtr embed, ulong work, uint priority) => purr_embed_work_priority(embed, work, priority);
        public byte* Inspect(IntPtr embed, uint* size) => purr_embed_inspect(embed, size);
        public byte MatchField(IntPtr embed, uint type, uint offset, ulong birth, ulong lineage, void* value, uint size) =>
            purr_embed_match_field(embed, type, offset, birth, lineage, value, size);
        public void NetworkSupply(IntPtr embed, byte supplied, uint datagram) => purr_embed_network_supply(embed, supplied, datagram);
        public void TickRate(IntPtr embed, uint rate) => purr_embed_tick_rate(embed, rate);
        public void Network(IntPtr embed, PurrEmbedNetwork* state) => purr_embed_network_of(embed, state);
        public void NetworkAddress(IntPtr embed, uint serial, byte* text) => purr_embed_network_address(embed, serial, text);
        public byte NetworkPeer(IntPtr embed, uint serial, uint peer, byte connected) => purr_embed_network_peer(embed, serial, peer, connected);
        public byte NetworkFailed(IntPtr embed, uint serial, uint reason, byte* message) => purr_embed_network_failed(embed, serial, reason, message);
        public byte NetworkPlace(IntPtr embed, uint serial, uint peer, byte* where) => purr_embed_network_place(embed, serial, peer, where);
        public void NetworkSelf(IntPtr embed, uint number) => purr_embed_network_self(embed, number);
        public uint NetworkIn(IntPtr embed, uint serial, byte* records, uint size) => purr_embed_network_in(embed, serial, records, size);
        public byte* NetworkOut(IntPtr embed, uint* size) => purr_embed_network_out(embed, size);
        public bool Authenticates(IntPtr embed, byte on) { purr_embed_authenticates(embed, on); return true; }
        public byte ProofWanted(IntPtr embed) => purr_embed_proof_wanted(embed);
        public void Prove(IntPtr embed, byte* proof, uint size) => purr_embed_prove(embed, proof, size);
        public void ProveFailed(IntPtr embed, byte* message) => purr_embed_prove_failed(embed, message);
        public byte CheckNext(IntPtr embed, PurrEmbedCheck* check) => purr_embed_check_next(embed, check);
        public byte CheckAnswer(IntPtr embed, ulong id, byte* account, uint size, byte* message) => purr_embed_check_answer(embed, id, account, size, message);

        // purr/embed.h's functions and the game's table (the generated library.c), by their own names: the player's
        // link finds them in the sources Purr's build processor added to it
        [DllImport("__Internal")] static extern uint purr_embed_abi();
        [DllImport("__Internal")] static extern IntPtr purr_host_library();
        [DllImport("__Internal")] static extern IntPtr purr_embed_create(PurrEmbedDesc* desc);
        [DllImport("__Internal")] static extern void purr_embed_destroy(IntPtr embed);
        [DllImport("__Internal")] static extern double purr_embed_frame(IntPtr embed, float seconds, PurrEmbedInput* input, float width, float height);
        [DllImport("__Internal")] static extern void purr_embed_status_of(IntPtr embed, PurrEmbedStatus* status);
        [DllImport("__Internal")] static extern byte purr_embed_request(IntPtr embed, uint kind, byte* text, uint port);
        [DllImport("__Internal")] static extern void purr_embed_background(IntPtr embed, byte hidden);
        [DllImport("__Internal")] static extern byte* purr_embed_view(IntPtr embed, uint* size);
        [DllImport("__Internal")] static extern byte* purr_embed_schema(IntPtr embed, uint* size);
        [DllImport("__Internal")] static extern byte purr_embed_command(IntPtr embed, uint type, ulong birth, ulong lineage, void* value, uint size);
        [DllImport("__Internal")] static extern byte purr_embed_opening(IntPtr embed, uint type, void* value, uint size);
        [DllImport("__Internal")] static extern void purr_embed_travel_of(IntPtr embed, PurrTravel* travel);
        [DllImport("__Internal")] static extern void purr_embed_travel_keep(IntPtr embed, float seconds);
        [DllImport("__Internal")] static extern byte purr_embed_pause(IntPtr embed, byte paused);
        [DllImport("__Internal")] static extern byte purr_embed_step(IntPtr embed);
        [DllImport("__Internal")] static extern byte purr_embed_show(IntPtr embed, uint tick);
        [DllImport("__Internal")] static extern byte purr_embed_continue(IntPtr embed);
        [DllImport("__Internal")] static extern byte* purr_embed_recording(IntPtr embed, uint* size);
        [DllImport("__Internal")] static extern byte purr_embed_replay(IntPtr embed, byte* data, uint size);
        [DllImport("__Internal")] static extern void purr_embed_replay_end(IntPtr embed);
        [DllImport("__Internal")] static extern byte purr_embed_checkpoint_save(IntPtr embed, byte* folder, byte* name, byte* said, uint saidSize);
        [DllImport("__Internal")] static extern byte purr_embed_checkpoint_go(IntPtr embed, byte* folder, byte* name, byte* said, uint saidSize);
        [DllImport("__Internal")] static extern byte* purr_embed_checkpoint_save_bytes(IntPtr embed, uint* size, byte* said, uint saidSize);
        [DllImport("__Internal")] static extern byte purr_embed_checkpoint_load_bytes(IntPtr embed, byte* bytes, uint size, byte* said, uint saidSize);
        [DllImport("__Internal")] static extern byte* purr_embed_log(IntPtr embed, uint* size);
        [DllImport("__Internal")] static extern void purr_embed_view_want(IntPtr embed, ulong* bits, uint types, ulong* local, ulong* prefabs, uint prefabCount);
        [DllImport("__Internal")] static extern byte purr_embed_view_again(IntPtr embed);
        [DllImport("__Internal")] static extern byte purr_embed_late_views(IntPtr embed, PurrEntityId* entities, uint count, byte rebuild);
        [DllImport("__Internal")] static extern byte purr_embed_view_pass(IntPtr embed, uint pass);
        [DllImport("__Internal")] static extern byte* purr_embed_view_verified(IntPtr embed, uint* size);
        [DllImport("__Internal")] static extern byte purr_embed_local_object(IntPtr embed, uint type, uint offset, ulong birth, ulong lineage, uint item);
        [DllImport("__Internal")] static extern byte purr_embed_local_value(IntPtr embed, uint type, ulong birth, ulong lineage, void* value, uint size);
        [DllImport("__Internal")] static extern byte purr_embed_local_field(IntPtr embed, uint type, uint offset, ulong birth, ulong lineage, void* value, uint size);
        [DllImport("__Internal")] static extern byte* purr_embed_read_local_field(IntPtr embed, uint type, uint offset, ulong birth, ulong lineage, uint* size);
        [DllImport("__Internal")] static extern ulong purr_embed_work(IntPtr embed, uint worker, uint priority, void* value, uint size);
        [DllImport("__Internal")] static extern int purr_embed_work_result(IntPtr embed, ulong work, byte** result, uint* size);
        [DllImport("__Internal")] static extern ulong purr_embed_work_next(IntPtr embed);
        [DllImport("__Internal")] static extern void purr_embed_work_end(IntPtr embed, ulong work);
        [DllImport("__Internal")] static extern void purr_embed_work_priority(IntPtr embed, ulong work, uint priority);
        [DllImport("__Internal")] static extern byte* purr_embed_inspect(IntPtr embed, uint* size);
        [DllImport("__Internal")] static extern byte purr_embed_match_field(IntPtr embed, uint type, uint offset, ulong birth, ulong lineage, void* value, uint size);
        [DllImport("__Internal")] static extern void purr_embed_network_supply(IntPtr embed, byte supplied, uint datagram);
        [DllImport("__Internal")] static extern void purr_embed_tick_rate(IntPtr embed, uint rate);
        [DllImport("__Internal")] static extern void purr_embed_network_of(IntPtr embed, PurrEmbedNetwork* state);
        [DllImport("__Internal")] static extern void purr_embed_network_address(IntPtr embed, uint serial, byte* text);
        [DllImport("__Internal")] static extern byte purr_embed_network_peer(IntPtr embed, uint serial, uint peer, byte connected);
        [DllImport("__Internal")] static extern byte purr_embed_network_failed(IntPtr embed, uint serial, uint reason, byte* message);
        [DllImport("__Internal")] static extern byte purr_embed_network_place(IntPtr embed, uint serial, uint peer, byte* where);
        [DllImport("__Internal")] static extern void purr_embed_network_self(IntPtr embed, uint number);
        [DllImport("__Internal")] static extern uint purr_embed_network_in(IntPtr embed, uint serial, byte* records, uint size);
        [DllImport("__Internal")] static extern byte* purr_embed_network_out(IntPtr embed, uint* size);
        [DllImport("__Internal")] static extern void purr_embed_authenticates(IntPtr embed, byte on);
        [DllImport("__Internal")] static extern byte purr_embed_proof_wanted(IntPtr embed);
        [DllImport("__Internal")] static extern void purr_embed_prove(IntPtr embed, byte* proof, uint size);
        [DllImport("__Internal")] static extern void purr_embed_prove_failed(IntPtr embed, byte* message);
        [DllImport("__Internal")] static extern byte purr_embed_check_next(IntPtr embed, PurrEmbedCheck* check);
        [DllImport("__Internal")] static extern byte purr_embed_check_answer(IntPtr embed, ulong id, byte* account, uint size, byte* message);

        // The game linked into the player: its table, and its pack from the player's files, where Purr's build
        // processor put it (an iOS app's Data/Raw/Purr)
        static PurrLibrary OpenLinked()
        {
            if (purr_embed_abi() != Abi)
            {
                Debug.LogError($"Purr: the game in this player doesn't match this package (its ABI is {purr_embed_abi()}, the package's {Abi}). Update the package and purr to matching versions, then build the player again.");
                return null;
            }
            var library = new PurrLibrary { Game = purr_host_library() };
            var pack = Path.Combine(BuildFolder, "pack");
            if (File.Exists(pack))
            {
                var bytes = File.ReadAllBytes(pack);
                library.Pack = Marshal.AllocHGlobal(Math.Max(1, bytes.Length));
                Marshal.Copy(bytes, 0, library.Pack, bytes.Length);
                library.PackSize = bytes.Length;
            }
            return library;
        }
#else
        internal IntPtr Create(PurrEmbedDesc* desc) => createFn(desc);
        public void Destroy(IntPtr embed) => destroyFn(embed);
        public void ReloadCheck(IntPtr embed) => reloadCheckFn(embed);
        public void ReloadFrom(IntPtr embed, byte* dir) => reloadFromFn(embed, dir);
        public double Frame(IntPtr embed, float seconds, PurrEmbedInput* input, float width, float height) =>
            frameFn(embed, seconds, input, width, height);
        public void Status(IntPtr embed, PurrEmbedStatus* status) => statusFn(embed, status);
        public byte Request(IntPtr embed, uint kind, byte* text, uint port) => requestFn(embed, kind, text, port);
        public void Background(IntPtr embed, byte hidden) => backgroundFn(embed, hidden);
        public void Profile(IntPtr embed, byte on) => profileFn(embed, on);
        public byte* ProfileOf(IntPtr embed, uint* size) => profileOfFn(embed, size);
        public void DesyncCheck(IntPtr embed, byte on) { if (desyncCheckFn != null) desyncCheckFn(embed, on); }
        public byte* View(IntPtr embed, uint* size) => viewFn(embed, size);
        // What of the match the packet carries from here on: a bit for each of the schema's first `types` types
        public void ViewWant(IntPtr embed, ulong* bits, uint types, uint prefabs) =>
            viewWantFn(embed, bits, types, bits != null ? bits + ((types + 63) >> 6) : null, bits != null && prefabs > 0 ? bits + ((types + 63) >> 6) * 2 : null, prefabs);
        // The last frame's packet written again with what's wanted now, for View to give: 0 where it can't be
        public byte ViewAgain(IntPtr embed) => viewAgainFn(embed);
        // The game's [Embed] views run after the scripts' own of the frame (for `entities` when non-null, else all),
        // rebuilding the packet only when `rebuild` is non-zero: 0 where none ran
        public byte LateViews(IntPtr embed, PurrEntityId* entities, uint count, byte rebuild) => lateViewsFn(embed, entities, count, rebuild);
        // The game's native pass `pass` ([View, Native] after a plain [View]) run, and the frame's packet written again: 0
        // where it has none
        public byte ViewPass(IntPtr embed, uint pass) => viewPassFn(embed, pass);
        // The last frame's packet of the confirmed world, for a [Verified] value of a plain view: null where there's none
        public byte* ViewVerified(IntPtr embed, uint* size) => viewVerifiedFn(embed, size);
        public byte* Schema(IntPtr embed, uint* size) => schemaFn(embed, size);
        public byte Command(IntPtr embed, uint type, ulong birth, ulong lineage, void* value, uint size) =>
            commandFn(embed, type, birth, lineage, value, size);
        // A command the match's start opens with, while the start is held (PurrEmbedDesc.startHeld): 0 where it isn't
        public byte Opening(IntPtr embed, uint type, void* value, uint size) =>
            openingFn != null ? openingFn(embed, type, value, size) : (byte)0;
        public void Travel(IntPtr embed, PurrTravel* travel) => travelFn(embed, travel);
        public void TravelKeep(IntPtr embed, float seconds) => travelKeepFn(embed, seconds);
        public byte Pause(IntPtr embed, byte paused) => pauseFn(embed, paused);
        public byte Step(IntPtr embed) => stepFn(embed);
        public byte Show(IntPtr embed, uint tick) => showFn(embed, tick);
        public byte Continue(IntPtr embed) => continueFn(embed);
        public byte* Recording(IntPtr embed, uint* size) => recordingFn(embed, size);
        public byte Replay(IntPtr embed, byte* data, uint size) => replayFn(embed, data, size);
        public void ReplayEnd(IntPtr embed) => replayEndFn(embed);
        // purr_embed_checkpoint_save and purr_embed_checkpoint_go: the match saved as a file, and the game started
        // again from one. What each says is written to `said`, a C string.
        public byte CheckpointSave(IntPtr embed, byte* folder, byte* name, byte* said, uint saidSize) => checkpointSaveFn(embed, folder, name, said, saidSize);
        public byte CheckpointGo(IntPtr embed, byte* folder, byte* name, byte* said, uint saidSize) => checkpointGoFn(embed, folder, name, said, saidSize);
        public byte* CheckpointSaveBytes(IntPtr embed, uint* size, byte* said, uint saidSize)
        {
            if (checkpointSaveBytesFn == null)
            {
                if (size != null) *size = 0;
                return null;
            }
            return checkpointSaveBytesFn(embed, size, said, saidSize);
        }
        public byte CheckpointLoadBytes(IntPtr embed, byte* bytes, uint size, byte* said, uint saidSize) =>
            checkpointLoadBytesFn != null ? checkpointLoadBytesFn(embed, bytes, size, said, saidSize) : (byte)0;
        // purr_embed_log: what the game and its host said since the last call, with an embed or with none
        public byte* Log(IntPtr embed, uint* size) => logFn(embed, size);
        // purr_embed_local_object: one of Unity's own objects into a local field that holds one
        public byte LocalObject(IntPtr embed, uint type, uint offset, ulong birth, ulong lineage, uint item) =>
            localObjectFn(embed, type, offset, birth, lineage, item);
        // purr_embed_local_value: a script's value into the game's local state (PurrRunner.Set, PurrEntity.Set)
        public byte LocalValue(IntPtr embed, uint type, ulong birth, ulong lineage, void* value, uint size) =>
            localValueFn(embed, type, birth, lineage, value, size);
        // purr_embed_local_field: a single field into the game's local state without touching sibling fields
        public byte LocalField(IntPtr embed, uint type, uint offset, ulong birth, ulong lineage, void* value, uint size) =>
            localFieldFn(embed, type, offset, birth, lineage, value, size);
        // purr_embed_read_local_field: reads a single flat field or plain list back from the game's local state
        public byte* ReadLocalField(IntPtr embed, uint type, uint offset, ulong birth, ulong lineage, uint* size) =>
            readLocalFieldFn(embed, type, offset, birth, lineage, size);
        // Long work on the game's worker threads (purr/embed.h, purr_embed_work): started with its inputs as
        // purr_embed_local_value takes a value, its state and result asked for, the next that stopped being pending,
        // one ended, and one given another priority
        public ulong Work(IntPtr embed, uint worker, uint priority, void* value, uint size) => workFn(embed, worker, priority, value, size);
        public int WorkResult(IntPtr embed, ulong work, byte** result, uint* size) => workResultFn(embed, work, result, size);
        public ulong WorkNext(IntPtr embed) => workNextFn(embed);
        public void WorkEnd(IntPtr embed, ulong work) => workEndFn(embed, work);
        public void WorkPriority(IntPtr embed, ulong work, uint priority) => workPriorityFn(embed, work, priority);
        // The whole state the last frame showed, as a packet of its own (purr_embed_inspect), and a debugger's change of
        // a field of the match (purr_embed_match_field): the editor's inspector (PurrRunner.Inspect)
        public byte* Inspect(IntPtr embed, uint* size) => inspectFn(embed, size);
        public byte MatchField(IntPtr embed, uint type, uint offset, ulong birth, ulong lineage, void* value, uint size) =>
            matchFieldFn(embed, type, offset, birth, lineage, value, size);
        // The match's network from one of Unity's own transports (purr/embed.h, The match's network from the other
        // program): what the match asks of it, what became of its connections, and a frame's datagrams each way as one
        // batch of records (a peer and a size, uint each, then the datagram, padded to 4 bytes)
        public void NetworkSupply(IntPtr embed, byte supplied, uint datagram) => networkSupplyFn(embed, supplied, datagram);
        // The ticks a second of its next match (PurrRunner.TickRate.cs)
        public void TickRate(IntPtr embed, uint rate) => tickRateFn(embed, rate);
        public void Network(IntPtr embed, PurrEmbedNetwork* state) => networkFn(embed, state);
        public void NetworkAddress(IntPtr embed, uint serial, byte* text) => networkAddressFn(embed, serial, text);
        public byte NetworkPeer(IntPtr embed, uint serial, uint peer, byte connected) => networkPeerFn(embed, serial, peer, connected);
        public byte NetworkFailed(IntPtr embed, uint serial, uint reason, byte* message) => networkFailedFn(embed, serial, reason, message);
        public byte NetworkPlace(IntPtr embed, uint serial, uint peer, byte* where) => networkPlaceFn(embed, serial, peer, where);
        public void NetworkSelf(IntPtr embed, uint number) => networkSelfFn(embed, number);
        public uint NetworkIn(IntPtr embed, uint serial, byte* records, uint size) => networkInFn(embed, serial, records, size);
        public byte* NetworkOut(IntPtr embed, uint* size) => networkOutFn(embed, size);
        public bool Authenticates(IntPtr embed, byte on) { authenticatesFn(embed, on); return true; }
        public byte ProofWanted(IntPtr embed) => proofWantedFn(embed);
        public void Prove(IntPtr embed, byte* proof, uint size) => proveFn(embed, proof, size);
        public void ProveFailed(IntPtr embed, byte* message) => proveFailedFn(embed, message);
        public byte CheckNext(IntPtr embed, PurrEmbedCheck* check) => checkNextFn(embed, check);
        public byte CheckAnswer(IntPtr embed, ulong id, byte* account, uint size, byte* message) => checkAnswerFn(embed, id, account, size, message);
#endif

        // The library stays loaded for the editor's life: a game running in it may hold memory and threads of it.
        public void Dispose()
        {
            handle = IntPtr.Zero;
        }
    }

    // LoadLibrary and dlopen, which Unity's Mono has no wrapper of.
    static class NativeLoader
    {
        public static IntPtr Load(string path, out string error)
        {
            error = null;
            IntPtr handle;
            if (Application.platform == RuntimePlatform.WindowsEditor || Application.platform == RuntimePlatform.WindowsPlayer)
            {
                // With the library's own folder searched for what it needs (LOAD_WITH_ALTERED_SEARCH_PATH): the
                // libraries a game's own C links are beside it, not beside the player's executable
                // (which Windows does for a whole path written with its own separators: Unity's paths have the other)
                handle = LoadLibraryExW(Path.GetFullPath(path).Replace('/', '\\'), IntPtr.Zero, 0x00000008);
                if (handle == IntPtr.Zero)
                {
                    var code = Marshal.GetLastWin32Error();
                    error = code == 126 ? "Windows error 126: it or a library it needs is missing"
                        : code == 193 ? "Windows error 193: it isn't a library for this CPU"
                        : "Windows error " + code;
                }
                return handle;
            }
            handle = Application.platform == RuntimePlatform.OSXEditor || Application.platform == RuntimePlatform.OSXPlayer
                ? MacDlopen(path, 2) // RTLD_NOW
                : Application.platform == RuntimePlatform.Android ? AndroidDlopen(path, 2)
                : LinuxDlopen(path, 2);
            if (handle == IntPtr.Zero) error = DlError();
            return handle;
        }

        public static IntPtr Find(IntPtr handle, string name)
        {
            if (handle == IntPtr.Zero) return IntPtr.Zero;
            if (Application.platform == RuntimePlatform.WindowsEditor || Application.platform == RuntimePlatform.WindowsPlayer)
                return GetProcAddress(handle, name);
            return Application.platform == RuntimePlatform.OSXEditor || Application.platform == RuntimePlatform.OSXPlayer
                ? MacDlsym(handle, name)
                : Application.platform == RuntimePlatform.Android ? AndroidDlsym(handle, name)
                : LinuxDlsym(handle, name);
        }

        static string DlError()
        {
            var e = Application.platform == RuntimePlatform.OSXEditor || Application.platform == RuntimePlatform.OSXPlayer
                ? MacDlerror()
                : Application.platform == RuntimePlatform.Android ? AndroidDlerror()
                : LinuxDlerror();
            return e == IntPtr.Zero ? "unknown error" : Marshal.PtrToStringAnsi(e);
        }

        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr LoadLibraryExW(string path, IntPtr file, uint flags);

        [DllImport("kernel32", CharSet = CharSet.Ansi, ExactSpelling = true)]
        static extern IntPtr GetProcAddress(IntPtr module, string name);

        [DllImport("/usr/lib/libSystem.B.dylib", EntryPoint = "dlopen")]
        static extern IntPtr MacDlopen(string path, int flags);

        [DllImport("/usr/lib/libSystem.B.dylib", EntryPoint = "dlsym")]
        static extern IntPtr MacDlsym(IntPtr handle, string name);

        [DllImport("/usr/lib/libSystem.B.dylib", EntryPoint = "dlerror")]
        static extern IntPtr MacDlerror();

        [DllImport("libdl.so.2", EntryPoint = "dlopen")]
        static extern IntPtr LinuxDlopen(string path, int flags);

        [DllImport("libdl.so.2", EntryPoint = "dlsym")]
        static extern IntPtr LinuxDlsym(IntPtr handle, string name);

        [DllImport("libdl.so.2", EntryPoint = "dlerror")]
        static extern IntPtr LinuxDlerror();

        // Android's is libdl.so
        [DllImport("dl", EntryPoint = "dlopen")]
        static extern IntPtr AndroidDlopen(string path, int flags);

        [DllImport("dl", EntryPoint = "dlsym")]
        static extern IntPtr AndroidDlsym(IntPtr handle, string name);

        [DllImport("dl", EntryPoint = "dlerror")]
        static extern IntPtr AndroidDlerror();
    }
}
