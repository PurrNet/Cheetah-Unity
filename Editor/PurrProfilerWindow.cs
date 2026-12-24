using System;
using System.Collections.Generic;
using System.Linq;
using PurrNet.Cheetah.Unity;
using Unity.Profiling;
using UnityEditor;
using UnityEngine;

namespace PurrNet.Cheetah.Editor
{
    // Where the match's time goes, in a window (Tools > PurrNet Cheetah > Profiler; notes/unity/profiler-window.md):
    // each system of a tick and each view of a frame, by its name in C# and a link to its line, slowest first, over
    // the last second, the last five or since it was cleared; a tick's time over the last seconds as bars; and the
    // runner's own part of Unity's frame. The match times them only while Record is on (PurrRunner.Profiling), which
    // reads the clock around each system and view; off, nothing is timed. Read four times a second while playing. What
    // was read stays to be looked at while the game is paused, with Record off and after Play, until another match runs.
    public sealed class PurrProfilerWindow : EditorWindow
    {
        const string MenuPath = "Tools/PurrNet Cheetah/Profiler";
        const string RecordKey = "PurrNet.Cheetah.ProfilerRecord";
        const float Pad = 6, Number = 76, Graph = 64;

        static readonly GUIContent[] SpanNames =
        {
            new GUIContent("Last second"), new GUIContent("Last 5 seconds"), new GUIContent("Since cleared"),
        };
        static readonly double[] SpanSeconds = { 1, 5, 0 };

        [SerializeField] int span;
        [SerializeField] bool record;
        Vector2 scroll;

        [NonSerialized] PurrProfilerHistory history = new PurrProfilerHistory();
        [NonSerialized] PurrRunner of; // Whose it is
        // A name of purrc's as the C# has it, with its line, made once (PurrSchedule.Made)
        [NonSerialized] readonly Dictionary<string, (string shown, PurrPlace place)> names = new Dictionary<string, (string, PurrPlace)>();
        // The runner's own markers in Unity's frame (PurrRunner.Frame, Show)
        [NonSerialized] ProfilerRecorder frameRecorder, showRecorder;
        [NonSerialized] GUIStyle right, link, header, summary;

        // A row worked out over the span
        struct Shown
        {
            public string name;
            public PurrPlace place;
            public double ms, each, last, runs; // All its runs; one run on average; the last; runs in the span
        }

        [MenuItem(MenuPath, false, 102)]
        public static void ShowWindow()
        {
            var window = GetWindow<PurrProfilerWindow>();
            window.Show();
        }

        void OnEnable()
        {
            titleContent = PurrWindowIcons.Title<PurrProfilerWindow>("Simulation Profiler", "Shows how long each system and view takes while Record is on");
            record = EditorPrefs.GetBool(RecordKey, true);
            history = PurrProfilerHistory.Saved();
            Apply();
            EditorApplication.update += Follow;
            EditorApplication.pauseStateChanged += Paused;
            EditorApplication.playModeStateChanged += Played;
            frameRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "PurrNet.Cheetah.Frame", 256);
            showRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "PurrNet.Cheetah.Show", 256);
        }

        void OnDisable()
        {
            EditorApplication.update -= Follow;
            EditorApplication.pauseStateChanged -= Paused;
            EditorApplication.playModeStateChanged -= Played;
            history.Save();
            frameRecorder.Dispose();
            showRecorder.Dispose();
            // Nothing is timed with no window to show it: another one open says so again in its next Follow
            PurrRunner.Profiling = false;
        }

        void Apply()
        {
            PurrRunner.Profiling = record;
        }

        // Which numbers these are is said in the window (State)
        void Paused(PauseState _) => Repaint();
        void Played(PlayModeStateChange _) => Repaint();

        bool Running => EditorApplication.isPlaying && PurrRunner.current != null;

        // Between the editor's frames: what the match measured, read four times a second while it plays
        void Follow()
        {
            Apply();
            var runner = EditorApplication.isPlaying ? PurrRunner.current : null;
            if (runner != null && !ReferenceEquals(runner, of)) // The last match's numbers stay until another one's come
            {
                of = runner;
                history.Restart();
                Repaint();
            }
            if (!history.Goes(EditorApplication.timeSinceStartup, Time.frameCount, runner != null && record, EditorApplication.isPaused)) return;
            var profile = runner.ReadProfile();
            if (profile == null) return;
            history.Add(profile, Average(frameRecorder), Average(showRecorder));
            Repaint();
        }

        void Styles()
        {
            if (right != null) return;
            right = new GUIStyle(EditorStyles.label) { alignment = TextAnchor.MiddleRight, padding = new RectOffset(0, 4, 0, 0) };
            link = new GUIStyle(EditorStyles.label) { clipping = TextClipping.Clip };
            link.normal.textColor = link.hover.textColor = EditorStyles.linkLabel.normal.textColor;
            summary = new GUIStyle(EditorStyles.boldLabel) { wordWrap = true };
            header = new GUIStyle(EditorStyles.miniBoldLabel) { alignment = TextAnchor.MiddleRight, padding = new RectOffset(0, 4, 0, 0) };
        }

        void OnGUI()
        {
            Styles();
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                var recording = GUILayout.Toggle(record, new GUIContent("Record", "Time each system and view of the match. Turn it off to hold the numbers still while the game goes on"), EditorStyles.toolbarButton, GUILayout.ExpandWidth(false));
                if (recording != record)
                {
                    record = recording;
                    EditorPrefs.SetBool(RecordKey, record);
                    Apply();
                }
                if (GUILayout.Button(new GUIContent("Clear", "Restart \"Since cleared\""), EditorStyles.toolbarButton, GUILayout.ExpandWidth(false))) history.Clear(Running);
                GUILayout.Space(8);
                span = EditorGUILayout.Popup(span, SpanNames, EditorStyles.toolbarPopup, GUILayout.Width(110));
                GUILayout.FlexibleSpace();
                if (history.Before(0) != null && State() is { } state) GUILayout.Label(state, EditorStyles.miniLabel);
            }
            var older = history.Before(SpanSeconds[span]);
            if (older == null)
            {
                Say(!EditorApplication.isPlaying ? "Enter Play with Record on to time the match's systems and views."
                    : PurrRunner.current == null ? "No match is running. Open a scene with a PurrRunner."
                    : !record ? "Turn on Record to see where the match's time goes."
                    : "Measuring...");
                return;
            }
            var newest = history.Last;
            var seconds = newest.at - older.at;
            var ticks = newest.profile.ticks - older.profile.ticks;
            var frames = Math.Max(1, newest.frame - older.frame);
            var systems = Rows(newest.profile.systems, older.profile.systems, (int)Math.Max(1u, ticks));
            var views = Rows(newest.profile.views, older.profile.views, frames);

            scroll = EditorGUILayout.BeginScrollView(scroll);
            GUILayout.Space(Pad);
            Summary(newest, older.profile, ticks, seconds);
            GUILayout.Space(Pad);
            Bars();
            GUILayout.Space(Pad);
            Table("Systems", "a tick", systems, ticks == 0 ? "No tick ran." : null);
            GUILayout.Space(Pad * 2);
            Table("Views", "a frame", views, views.Count == 0 ? "The game has no views." : null);
            GUILayout.Space(Pad);
            EditorGUILayout.LabelField("Systems that run at the same time on several threads can add up to more than the tick took.", EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.EndScrollView();
        }

        void Say(string text)
        {
            GUILayout.Space(Pad);
            EditorGUILayout.LabelField(text, EditorStyles.wordWrappedLabel);
        }

        // Which numbers these are, where they aren't the match's as it runs: null where they are
        GUIContent State()
        {
            if (!Running) return new GUIContent("Last Play", "The match that ran last. These stay until another one runs");
            if (!record) return new GUIContent("Record is off", "The match goes on, and these are from before Record was turned off");
            return EditorApplication.isPaused || history.Still ? new GUIContent("Paused", "These are from before the pause") : null;
        }

        void Summary(PurrProfilerHistory.Read read, PurrProfile older, uint ticks, double seconds)
        {
            var newest = read.profile;
            var systems = newest.systemsMs - older.systemsMs;
            var after = newest.afterMs - older.afterMs;
            // A client's rollbacks are among the ticks, and said apart: the rest are as many a second as the match's rate
            var again = newest.ticksAgain - older.ticksAgain;
            GUILayout.Label(ticks == 0
                ? "No tick ran."
                : $"{(ticks - again) / seconds:0} ticks a second, {Ms((systems + after) / ticks)} a tick: systems {Ms(systems / ticks)}, then {Ms(after / ticks)} for adds, removes, handlers and tasks", summary);
            if (again > 0)
            {
                var againMs = newest.againMs - older.againMs;
                GUILayout.Label(new GUIContent($"Run again after corrections: {again / seconds:0} more ticks a second, {Ms(againMs / again)} each. All ticks take {Ms((systems + after) / seconds)} a second",
                    "This machine guesses the other players' inputs. Where a guess was wrong, it runs that tick and the ones after it again"), EditorStyles.wordWrappedLabel);
            }
            if (read.matchMs > 0 || read.showMs > 0)
                GUILayout.Label($"In Unity's frame: the match {Ms(read.matchMs)}, updating Unity's objects {Ms(read.showMs)}", EditorStyles.wordWrappedLabel);
        }

        // A tick's time in each quarter second kept, as bars: the last 16 seconds, the newest at the right
        void Bars()
        {
            var rect = GUILayoutUtility.GetRect(0, Graph, GUILayout.ExpandWidth(true));
            rect.xMin += Pad;
            rect.xMax -= Pad;
            EditorGUI.DrawRect(rect, new Color(0, 0, 0, EditorGUIUtility.isProSkin ? 0.25f : 0.08f));
            var each = new List<double>();
            var reads = history.reads;
            for (var i = 1; i < reads.Count; i++)
            {
                var a = reads[i - 1].profile;
                var b = reads[i].profile;
                var ticks = b.ticks - a.ticks;
                each.Add(ticks == 0 ? 0 : (b.systemsMs - a.systemsMs + b.afterMs - a.afterMs) / ticks);
            }
            if (each.Count == 0) return;
            var most = Math.Max(each.Max(), 1e-6);
            var width = rect.width / (float)(PurrProfilerHistory.KeptSeconds / PurrProfilerHistory.ReadEvery);
            var bar = EditorGUIUtility.isProSkin ? new Color(0.35f, 0.65f, 1f) : new Color(0.15f, 0.45f, 0.85f);
            for (var i = 0; i < each.Count; i++)
            {
                var height = (float)(each[i] / most) * (rect.height - 2);
                var x = rect.xMax - (each.Count - i) * width;
                if (x < rect.xMin) continue;
                EditorGUI.DrawRect(new Rect(x + 1, rect.yMax - height, Math.Max(1, width - 2), height), bar);
            }
            GUI.Label(new Rect(rect.x + 4, rect.y + 2, 260, 16), $"highest bar: {Ms(most)} a tick", EditorStyles.miniLabel);
        }

        List<Shown> Rows(List<PurrProfileRow> newest, List<PurrProfileRow> older, int per)
        {
            Name(newest);
            var rows = new List<Shown>(newest.Count);
            for (var i = 0; i < newest.Count; i++)
            {
                var now = newest[i];
                var then = i < older.Count && older[i].revision == now.revision ? older[i] : null; // Another declaration's starts over
                var runs = now.measurements - (then?.measurements ?? 0);
                var ms = now.totalMs - (then?.totalMs ?? 0);
                var (shown, place) = names.TryGetValue(now.name, out var known) ? known : (now.name, default(PurrPlace));
                rows.Add(new Shown { name = shown, place = place, ms = ms / per, each = runs == 0 ? 0 : ms / runs, last = now.lastMs, runs = runs / (double)per });
            }
            rows.Sort((a, b) => b.ms.CompareTo(a.ms));
            return rows;
        }

        // The names not yet known, as the C# has them and with their lines, by the schedule's reading of the build
        void Name(List<PurrProfileRow> rows)
        {
            var unknown = rows.Select(r => r.name).Where(n => !string.IsNullOrEmpty(n) && !names.ContainsKey(n)).Distinct().ToArray();
            if (unknown.Length == 0) return;
            var made = PurrSchedule.Made(unknown);
            for (var i = 0; i < unknown.Length; i++)
            {
                var spans = made[i];
                var place = spans.FirstOrDefault(s => s.place.Known).place;
                names[unknown[i]] = (string.Concat(spans.Select(s => s.text)), place);
            }
        }

        void Table(string title, string per, List<Shown> rows, string none)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(title, EditorStyles.boldLabel, GUILayout.ExpandWidth(true));
                GUILayout.Label(new GUIContent("ms " + per, $"Average time in {per}"), header, GUILayout.Width(Number));
                GUILayout.Label(new GUIContent("%", $"Share of all {title.ToLowerInvariant()}' time"), header, GUILayout.Width(Number));
                GUILayout.Label(new GUIContent("ms a run", "Average time of one run"), header, GUILayout.Width(Number));
                GUILayout.Label(new GUIContent("last ms", "Time of the last run"), header, GUILayout.Width(Number));
                GUILayout.Label(new GUIContent("runs " + per, $"Average runs in {per}"), header, GUILayout.Width(Number));
            }
            if (none != null)
            {
                EditorGUILayout.LabelField(none, EditorStyles.miniLabel);
                return;
            }
            var all = Math.Max(rows.Sum(r => r.ms), 1e-9);
            var fill = EditorGUIUtility.isProSkin ? new Color(0.35f, 0.65f, 1f, 0.25f) : new Color(0.15f, 0.45f, 0.85f, 0.18f);
            foreach (var row in rows)
            {
                var rect = EditorGUILayout.GetControlRect();
                var nameRect = new Rect(rect.x, rect.y, rect.width - Number * 5, rect.height);
                var share = row.ms / all;
                EditorGUI.DrawRect(new Rect(rect.x, rect.y + 1, (float)(rect.width * share), rect.height - 2), fill);
                if (row.place.Known)
                {
                    if (GUI.Button(nameRect, new GUIContent(row.name, row.place.ToString()), link)) PurrSchedule.Open(row.place);
                    EditorGUIUtility.AddCursorRect(nameRect, MouseCursor.Link);
                }
                else GUI.Label(nameRect, row.name);
                var x = rect.xMax - Number * 5;
                GUI.Label(new Rect(x, rect.y, Number, rect.height), Ms(row.ms, false), right);
                GUI.Label(new Rect(x + Number, rect.y, Number, rect.height), $"{share * 100:0.0}", right);
                GUI.Label(new Rect(x + Number * 2, rect.y, Number, rect.height), Ms(row.each, false), right);
                GUI.Label(new Rect(x + Number * 3, rect.y, Number, rect.height), Ms(row.last, false), right);
                GUI.Label(new Rect(x + Number * 4, rect.y, Number, rect.height), row.runs.ToString(row.runs < 10 ? "0.##" : "0"), right);
            }
        }

        // Milliseconds, as precise as they are small
        static string Ms(double ms, bool unit = true)
        {
            var text = ms >= 10 ? ms.ToString("0.0") : ms >= 1 ? ms.ToString("0.00") : ms.ToString("0.000");
            return unit ? text + " ms" : text;
        }

        // A marker's time a frame over the frames the recorder holds, in milliseconds
        static double Average(ProfilerRecorder recorder)
        {
            if (!recorder.Valid || recorder.Count == 0) return 0;
            double sum = 0;
            for (var i = 0; i < recorder.Count; i++) sum += recorder.GetSample(i).Value;
            return sum / recorder.Count * 1e-6;
        }
    }
}
