using System;
using System.Collections.Generic;
using System.Linq;
using PurrNet.Simulation.Unity;
using Unity.Profiling;
using UnityEditor;
using UnityEngine;

namespace PurrNet.Simulation.Editor
{
    // Where the match's time goes, in a window (Window > PurrNet Simulation > Profiler; notes/unity/profiler-window.md):
    // each system of a tick and each view of a frame, by its name in C# and a link to its line, slowest first, over
    // the last second, the last five or since it was cleared; a tick's time over the last seconds as bars; and the
    // runner's own part of Unity's frame. The match times them only while Record is on (PurrRunner.Profiling), which
    // reads the clock around each system and view; off, nothing is timed. Read four times a second while playing.
    public sealed class PurrProfilerWindow : EditorWindow
    {
        const string MenuPath = "Window/PurrNet Simulation/Profiler";
        const string RecordKey = "PurrNet.Simulation.ProfilerRecord";
        const double ReadEvery = 0.25, KeptSeconds = 16;
        const float Pad = 6, Number = 76, Graph = 64;

        static readonly GUIContent[] SpanNames =
        {
            new GUIContent("Last second"), new GUIContent("Last 5 seconds"), new GUIContent("Since cleared"),
        };
        static readonly double[] SpanSeconds = { 1, 5, 0 };

        [SerializeField] int span;
        [SerializeField] bool record;
        Vector2 scroll;

        // What was read while this runner played: the oldest first, and what Clear left as the start
        [NonSerialized] readonly List<Read> history = new List<Read>();
        [NonSerialized] Read cleared;
        [NonSerialized] PurrRunner of;
        [NonSerialized] double readAt;
        // A name of purrc's as the C# has it, with its line, made once (PurrSchedule.Made)
        [NonSerialized] readonly Dictionary<string, (string shown, PurrPlace place)> names = new Dictionary<string, (string, PurrPlace)>();
        // The runner's own markers in Unity's frame (PurrRunner.Frame, Show)
        [NonSerialized] ProfilerRecorder frameRecorder, showRecorder;
        [NonSerialized] GUIStyle right, link, header;

        // What was measured, and Unity's frame then
        sealed class Read
        {
            public PurrProfile profile;
            public int frame;
        }

        // A row worked out over the span
        struct Shown
        {
            public string name;
            public PurrPlace place;
            public double ms, each, last, runs; // All its runs; one run on average; the last; runs in the span
        }

        [MenuItem(MenuPath)]
        public static void ShowWindow()
        {
            var window = GetWindow<PurrProfilerWindow>();
            window.titleContent = new GUIContent("Simulation Profiler", "Where the match's time goes: each system and view, timed while Record is on");
            window.Show();
        }

        void OnEnable()
        {
            record = EditorPrefs.GetBool(RecordKey, true);
            Apply();
            EditorApplication.update += Follow;
            frameRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "PurrNet.Simulation.Frame", 256);
            showRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "PurrNet.Simulation.Show", 256);
        }

        void OnDisable()
        {
            EditorApplication.update -= Follow;
            frameRecorder.Dispose();
            showRecorder.Dispose();
            // Nothing is timed with no window to show it: another one open says so again in its next Follow
            PurrRunner.Profiling = false;
        }

        void Apply()
        {
            PurrRunner.Profiling = record;
        }

        void Clear()
        {
            cleared = history.Count > 0 ? history[history.Count - 1] : null;
            history.Clear();
            if (cleared != null) history.Add(cleared);
        }

        // Between the editor's frames: what the match measured, read four times a second while it plays
        void Follow()
        {
            Apply();
            if (!EditorApplication.isPlaying) return;
            var runner = PurrRunner.Current;
            if (!ReferenceEquals(runner, of))
            {
                of = runner;
                history.Clear();
                cleared = null;
            }
            if (runner == null || !record || EditorApplication.timeSinceStartup - readAt < ReadEvery) return;
            readAt = EditorApplication.timeSinceStartup;
            var profile = runner.ReadProfile();
            if (profile == null) return;
            var read = new Read { profile = profile, frame = Time.frameCount };
            history.Add(read);
            cleared ??= read;
            while (history.Count > 2 && read.profile.readAt - history[0].profile.readAt > KeptSeconds && history[0] != cleared) history.RemoveAt(0);
            Repaint();
        }

        // The read `seconds` before the last, or the one Clear left for 0
        Read Before(double seconds)
        {
            var last = history[history.Count - 1];
            if (seconds <= 0) return cleared;
            var best = history[0];
            foreach (var read in history)
            {
                if (read.profile.readAt <= last.profile.readAt - seconds) best = read;
            }
            return best;
        }

        void Styles()
        {
            if (right != null) return;
            right = new GUIStyle(EditorStyles.label) { alignment = TextAnchor.MiddleRight, padding = new RectOffset(0, 4, 0, 0) };
            link = new GUIStyle(EditorStyles.label) { clipping = TextClipping.Clip };
            link.normal.textColor = link.hover.textColor = EditorStyles.linkLabel.normal.textColor;
            header = new GUIStyle(EditorStyles.miniBoldLabel) { alignment = TextAnchor.MiddleRight, padding = new RectOffset(0, 4, 0, 0) };
        }

        void OnGUI()
        {
            Styles();
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                var recording = GUILayout.Toggle(record, new GUIContent("Record", "Time each system and view of the match: off, nothing is timed"), EditorStyles.toolbarButton, GUILayout.ExpandWidth(false));
                if (recording != record)
                {
                    record = recording;
                    EditorPrefs.SetBool(RecordKey, record);
                    Apply();
                }
                if (GUILayout.Button(new GUIContent("Clear", "Start \"Since cleared\" from now"), EditorStyles.toolbarButton, GUILayout.ExpandWidth(false))) Clear();
                GUILayout.Space(8);
                span = EditorGUILayout.Popup(span, SpanNames, EditorStyles.toolbarPopup, GUILayout.Width(110));
                GUILayout.FlexibleSpace();
            }
            if (!EditorApplication.isPlaying)
            {
                Say("Enter Play: the match's systems and views are timed here while Record is on.");
                return;
            }
            if (PurrRunner.Current == null)
            {
                Say("No match plays: a scene with a PurrRunner starts one.");
                return;
            }
            if (!record)
            {
                Say("Record is off, and nothing is timed. Turn it on to see where the match's time goes.");
                return;
            }
            if (history.Count < 2 || Before(SpanSeconds[span]) == null || ReferenceEquals(Before(SpanSeconds[span]), history[history.Count - 1]))
            {
                Say("Measuring...");
                return;
            }
            var newest = history[history.Count - 1];
            var older = Before(SpanSeconds[span]);
            var seconds = newest.profile.readAt - older.profile.readAt;
            var ticks = newest.profile.ticks - older.profile.ticks;
            var frames = Math.Max(1, newest.frame - older.frame);
            var systems = Rows(newest.profile.systems, older.profile.systems, (int)Math.Max(1u, ticks));
            var views = Rows(newest.profile.views, older.profile.views, frames);

            scroll = EditorGUILayout.BeginScrollView(scroll);
            GUILayout.Space(Pad);
            Summary(newest.profile, older.profile, ticks, seconds);
            GUILayout.Space(Pad);
            Bars();
            GUILayout.Space(Pad);
            Table("Systems", "a tick", systems, ticks == 0 ? "No tick ran." : null);
            GUILayout.Space(Pad * 2);
            Table("Views", "a frame", views, views.Count == 0 ? "The game has no views." : null);
            GUILayout.Space(Pad);
            EditorGUILayout.LabelField("A system is timed from its first task's start to its last's end: systems that ran at once on several threads add up to more than the tick took.", EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.EndScrollView();
        }

        void Say(string text)
        {
            GUILayout.Space(Pad);
            EditorGUILayout.LabelField(text, EditorStyles.wordWrappedLabel);
        }

        void Summary(PurrProfile newest, PurrProfile older, uint ticks, double seconds)
        {
            var systems = newest.systemsMs - older.systemsMs;
            var after = newest.afterMs - older.afterMs;
            var line = ticks == 0
                ? "No tick ran."
                : $"{ticks / seconds:0} ticks a second, a tick {Ms((systems + after) / ticks)}: its systems {Ms(systems / ticks)}, after them {Ms(after / ticks)} (adds and removes, handlers, tasks)";
            EditorGUILayout.LabelField(line, EditorStyles.boldLabel);
            var again = newest.ticksAgain - older.ticksAgain;
            if (again > 0 && newest.ticksAgain >= older.ticksAgain) // A client's rollbacks, among the ticks above
            {
                var againMs = newest.againMs - older.againMs;
                EditorGUILayout.LabelField($"Ran again after a correction: {again / seconds:0} ticks a second, {Ms(againMs / again)} each, {Ms(againMs / seconds)} a second");
            }
            var frame = Average(frameRecorder);
            var show = Average(showRecorder);
            if (frame > 0 || show > 0)
                EditorGUILayout.LabelField($"In Unity's frame: the match {Ms(frame)} (its ticks, views and what it hands Unity), showing it on Unity's objects {Ms(show)}");
        }

        // A tick's time in each quarter second kept, as bars: the last 16 seconds, the newest at the right
        void Bars()
        {
            var rect = GUILayoutUtility.GetRect(0, Graph, GUILayout.ExpandWidth(true));
            rect.xMin += Pad;
            rect.xMax -= Pad;
            EditorGUI.DrawRect(rect, new Color(0, 0, 0, EditorGUIUtility.isProSkin ? 0.25f : 0.08f));
            var each = new List<double>();
            for (var i = 1; i < history.Count; i++)
            {
                var a = history[i - 1].profile;
                var b = history[i].profile;
                var ticks = b.ticks - a.ticks;
                each.Add(ticks == 0 ? 0 : (b.systemsMs - a.systemsMs + b.afterMs - a.afterMs) / ticks);
            }
            if (each.Count == 0) return;
            var most = Math.Max(each.Max(), 1e-6);
            var width = rect.width / (float)(KeptSeconds / ReadEvery);
            var bar = EditorGUIUtility.isProSkin ? new Color(0.35f, 0.65f, 1f) : new Color(0.15f, 0.45f, 0.85f);
            for (var i = 0; i < each.Count; i++)
            {
                var height = (float)(each[i] / most) * (rect.height - 2);
                var x = rect.xMax - (each.Count - i) * width;
                if (x < rect.xMin) continue;
                EditorGUI.DrawRect(new Rect(x + 1, rect.yMax - height, Math.Max(1, width - 2), height), bar);
            }
            GUI.Label(new Rect(rect.x + 4, rect.y + 2, 260, 16), $"a tick, the most {Ms(most)}", EditorStyles.miniLabel);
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
                GUILayout.Label(new GUIContent("ms " + per, $"Its time in {per}, on average over the span"), header, GUILayout.Width(Number));
                GUILayout.Label(new GUIContent("%", $"Its share of all the {title.ToLowerInvariant()}' time"), header, GUILayout.Width(Number));
                GUILayout.Label(new GUIContent("ms a run", "One run's time, on average"), header, GUILayout.Width(Number));
                GUILayout.Label(new GUIContent("last ms", "Its last run's time"), header, GUILayout.Width(Number));
                GUILayout.Label(new GUIContent("runs " + per, $"How many times it ran in {per}, on average"), header, GUILayout.Width(Number));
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
