using System;
using System.IO;
using System.Text;
using PurrNet.Simulation.Unity;
using UnityEditor;
using UnityEngine;

namespace PurrNet.Simulation.Editor
{
    // Play stopped and entered again goes on with the match where it was stopped, where a developer asked for that
    // (Project Settings > PurrNet Simulation > Resume the match in the next Play; off unless turned on) and the game
    // allows it.
    //
    // As Play ends, the match is saved as Library/Purr/resume/play.checkpoint (the world of the server this machine
    // runs, with its layout, its tick and this machine's player: purr/checkpoint.h's file, which the embed writes),
    // with what it was saved beside in play.with: the scenes the editor had open as that Play started, and what was
    // baked of the project's prefabs and scenes. As the next Play's game starts, before its first frame, the game is
    // started again from that world (purr_embed_checkpoint_go): carried over by names where the game's data changed
    // meanwhile, as a checkpoint is.
    //
    // What makes the next Play start the game from its start instead, each said in the Console as it happens:
    //   - the option is off, or Tools > PurrNet Simulation > Start the Next Play Afresh was chosen;
    //   - the match that Play ended in wasn't this machine's own alone (joined to another machine's, or one other
    //     machines can join: they wouldn't be in the match gone on with), or no game ran;
    //   - other scenes are open than when that Play started;
    //   - what was baked of the project's prefabs and scenes changed (a GameObject moved, a component's values, a
    //     field added to a component they carry): the saved world was made from the old ones;
    //   - the world can't be carried over to the game as it is now (the reason is the checkpoint's own).
    // The saved match is the project's, in Library: it outlives the editor, and goes with Library.
    [InitializeOnLoad]
    public static class PurrResume
    {
        const string Name = "play";
        const string MenuPath = "Tools/PurrNet Simulation/Start the Next Play Afresh";
        const string ScenesKey = "PurrNet.Simulation.Resume.Scenes"; // The scenes open as this Play started
        const string AskedKey = "PurrNet.Simulation.Resume.Asked";   // This Play's first game was asked to go on
        const string ResumedKey = "PurrNet.Simulation.Resume.Resumed";
        const string SaidKey = "PurrNet.Simulation.Resume.Said";
        const string SavedKey = "PurrNet.Simulation.Resume.Saved";

        /// <summary>Where the match a Play ended in is kept: Library/Purr/resume in the project.</summary>
        public static string Folder => Path.Combine(PurrSettings.ProjectFolder, "Library", "Purr", "resume");

        static string SavedFile => Path.Combine(Folder, Name + ".checkpoint");
        static string WithFile => Path.Combine(Folder, Name + ".with");

        /// <summary>A match is saved for the next Play to go on with.</summary>
        public static bool HasSaved => File.Exists(SavedFile);

        /// <summary>The Play that started last went on with the match the one before it was stopped in.</summary>
        public static bool Resumed => SessionState.GetBool(ResumedKey, false);

        /// <summary>
        /// What was said as the Play that started last began: where it went on from, or why it started the game from
        /// its start. Empty where there was no saved match to speak of.
        /// </summary>
        public static string LastSaid => SessionState.GetString(SaidKey, "");

        /// <summary>
        /// What was said as the Play that ended last was saved, or why it wasn't. Empty with the option off.
        /// </summary>
        public static string LastSavedSaid => SessionState.GetString(SavedKey, "");

        static PurrResume()
        {
            PurrRunner.Started -= Started;
            PurrRunner.Started += Started;
            EditorApplication.playModeStateChanged -= PlayChanged;
            EditorApplication.playModeStateChanged += PlayChanged;
        }

        static void PlayChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingEditMode) SessionState.SetBool(AskedKey, false);
            if (change == PlayModeStateChange.ExitingPlayMode) Save();
        }

        [MenuItem(MenuPath)]
        static void Afresh()
        {
            Forget();
            Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, null, "{0}", "purr: the next Play starts the game from its start");
        }

        [MenuItem(MenuPath, true)]
        static bool CanAfresh() => HasSaved && !EditorApplication.isPlayingOrWillChangePlaymode;

        /// <summary>Forgets the saved match: the next Play starts the game from its start.</summary>
        public static void Forget()
        {
            if (!Directory.Exists(Folder)) return;
            try
            {
                File.Delete(SavedFile);
                File.Delete(WithFile);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        // Play ends: the match it ends in is saved, or what was saved before is forgotten (never the match of a Play
        // before the last one)
        static void Save()
        {
            SessionState.SetString(SavedKey, "");
            if (!PurrSettings.instance.resumePlay)
            {
                Forget();
                return;
            }
            var runner = PurrRunner.Current;
            string why = null, said = null;
            if (runner == null || !runner.isActiveAndEnabled) why = "no game ran as Play ended";
            else if (runner.Status.server == 0) why = "the match is another machine's, which this one had joined";
            else if (runner.Status.open != 0) why = "other machines can join the match, and they wouldn't be in the one gone on with";
            if (why == null)
            {
                Directory.CreateDirectory(Folder);
                if (runner.SaveMatch(Folder, Name, out said))
                {
                    File.WriteAllText(WithFile, Stamp() + "\n" + SessionState.GetString(ScenesKey, ""));
                    SessionState.SetString(SavedKey, said);
                    return;
                }
                why = said;
            }
            Forget();
            said = "purr: the next Play starts the game from its start, as the match wasn't saved: " + why +
                   " (Project Settings > PurrNet Simulation > Resume the match in the next Play)";
            SessionState.SetString(SavedKey, said);
            Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, null, "{0}", said);
        }

        // A runner's game started in Play, with no frame of it run: the Play's first goes on from the saved match
        static void Started(PurrRunner runner)
        {
            if (SessionState.GetBool(AskedKey, false)) return; // One started later in the same Play is the game's own
            SessionState.SetBool(AskedKey, true);
            SessionState.SetBool(ResumedKey, false);
            SessionState.SetString(SaidKey, "");
            var scenes = OpenScenes();
            SessionState.SetString(ScenesKey, scenes);
            if (!HasSaved) return;
            if (!PurrSettings.instance.resumePlay)
            {
                Forget();
                return;
            }
            var why = ChangedSince(scenes);
            if (why == null)
            {
                if (runner.GoOnFrom(Folder, Name, out var loaded))
                {
                    // "Loaded play, from tick 41, carried over to this build; ..." is what a checkpoint says
                    var from = loaded.StartsWith("Loaded " + Name + ", ", StringComparison.Ordinal) ? loaded.Substring(Name.Length + 9) : loaded;
                    var said = "purr: Play goes on with the match the last Play was stopped in, " + from +
                               ". To start the game from its start: Tools > PurrNet Simulation > Start the Next Play Afresh before Play, or turn off " +
                               "Project Settings > PurrNet Simulation > Resume the match in the next Play";
                    SessionState.SetBool(ResumedKey, true);
                    SessionState.SetString(SaidKey, said);
                    Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, runner, "{0}", said);
                    PurrBuild.Notify("The match goes on from where Play was stopped");
                    return;
                }
                why = loaded;
            }
            Forget();
            var fresh = "purr: Play starts the game from its start, not from where the last Play was stopped: " + why;
            SessionState.SetString(SaidKey, fresh);
            Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, runner, "{0}", fresh);
        }

        // Why the saved match isn't one to go on with here, or null: what it was saved beside is what there is now
        static string ChangedSince(string scenes)
        {
            string[] with;
            try
            {
                with = File.ReadAllText(WithFile).Split(new[] { '\n' }, 2);
            }
            catch (IOException)
            {
                return "nothing says what its match was saved beside (Library/Purr/resume/play.with can't be read)";
            }
            if (with.Length != 2) return "what its match was saved beside isn't written whole (Library/Purr/resume/play.with)";
            if (with[1] != scenes)
            {
                return "other scenes are open (" + Listed(scenes) + ") than as that Play started (" + Listed(with[1]) + ")";
            }
            if (with[0] != Stamp()) return "the project's prefabs or scenes changed since, and the saved match was made from the ones before";
            return null;
        }

        static string Listed(string scenes) => scenes.Length == 0 ? "none" : scenes.Replace("\n", ", ");

        // The scenes loaded, by their paths in order: as a Play starts, the ones the editor had open
        static string OpenScenes()
        {
            var paths = new string[UnityEngine.SceneManagement.SceneManager.sceneCount];
            for (var i = 0; i < paths.Length; i++)
            {
                var path = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i).path;
                paths[i] = string.IsNullOrEmpty(path) ? "an untitled scene" : path;
            }
            Array.Sort(paths, StringComparer.Ordinal);
            return string.Join("\n", paths);
        }

        // What was baked of the project's prefabs and scenes, in a few bytes: which GameObject shows which entity
        // (unity.json) and every entity's values as authored (the files under prefabs), beside the game's build
        static string Stamp()
        {
            var text = new StringBuilder();
            var build = PurrLibrary.BuildFolder;
            Add(text, build, Path.Combine(build, "unity.json"));
            var baked = Path.Combine(build, "prefabs");
            if (Directory.Exists(baked))
            {
                var files = Directory.GetFiles(baked, "*", SearchOption.AllDirectories);
                Array.Sort(files, StringComparer.Ordinal);
                foreach (var file in files) Add(text, build, file);
            }
            return Hash128.Compute(text.ToString()).ToString();
        }

        static void Add(StringBuilder text, string folder, string file)
        {
            text.Append(file.Substring(folder.Length).Replace('\\', '/')).Append('|');
            try
            {
                text.Append(Hash128.Compute(File.ReadAllBytes(file)).ToString());
            }
            catch (IOException)
            {
                text.Append("unread");
            }
            text.Append('\n');
        }
    }
}
