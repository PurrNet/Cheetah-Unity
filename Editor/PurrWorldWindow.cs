using System.Collections.Generic;
using System.Text;
using PurrNet.Simulation.Unity;
using UnityEditor;
using UnityEngine;

namespace PurrNet.Simulation.Editor
{
    // The simulation's state in a window (Window > PurrNet Simulation > World), in Play: every entity of the match and of
    // this machine's local state, an object showing it or not, found by a name or by what it has (`has:Health`); the
    // match's singletons and this machine's own; and the one picked, its components and fields as the Inspector's
    // Simulation section has them (PurrInspection). Picking one an object shows selects that object too. What's shown is
    // the tick the last frame showed: the latest, or the one time travel shows. notes/unity/inspect.md.
    public sealed class PurrWorldWindow : EditorWindow
    {
        const string MenuPath = "Window/PurrNet Simulation/World";
        const double Every = 0.1;
        const float Row = 18;

        string search = "";
        Vector2 listScroll, detailScroll;
        float split = 0.45f;
        // The entity picked, by its handle and world, and the singleton picked (its type), -1 for none
        PurrEntityId picked;
        bool pickedLocal;
        int pickedSingleton = -1;
        bool pickedSingletonLocal;
        double drawnAt;
        readonly List<int> found = new List<int>();
        readonly StringBuilder line = new StringBuilder();

        [MenuItem(MenuPath)]
        public static void ShowWindow()
        {
            var window = GetWindow<PurrWorldWindow>();
            window.titleContent = new GUIContent("World", "The simulation's entities and singletons, and their values");
            window.Show();
        }

        void OnEnable()
        {
            EditorApplication.update += Follow;
            Selection.selectionChanged += Picked;
        }

        void OnDisable()
        {
            EditorApplication.update -= Follow;
            Selection.selectionChanged -= Picked;
        }

        void Follow()
        {
            if (!Application.isPlaying || EditorApplication.timeSinceStartup - drawnAt < Every) return;
            drawnAt = EditorApplication.timeSinceStartup;
            Repaint();
        }

        // An object selected elsewhere that shows an entity picks it here
        void Picked()
        {
            var runner = PurrRunner.Current;
            var go = Selection.activeGameObject;
            if (!Application.isPlaying || runner == null || go == null) return;
            var id = runner.EntityOf(go);
            var local = runner.LocalEntityOf(go);
            if (!id.IsNull) Pick(id, false);
            else if (!local.IsNull) Pick(new PurrEntityId { birth = local.birth, lineage = local.lineage }, true);
            Repaint();
        }

        void Pick(PurrEntityId id, bool local)
        {
            picked = id;
            pickedLocal = local;
            pickedSingleton = -1;
        }

        void OnGUI()
        {
            var now = PurrInspection.Now();
            if (now == null)
            {
                EditorGUILayout.HelpBox("Enter Play to see the simulation's entities and singletons.", MessageType.None);
                return;
            }
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                search = GUILayout.TextField(search, EditorStyles.toolbarSearchField, GUILayout.MinWidth(120));
                var t = now.runner.Travel;
                var shown = t.state == PurrTravelState.Paused || t.state == PurrTravelState.Replay ? $"tick {t.shown} (time travel)" : $"tick {now.packet.Tick}";
                GUILayout.Label($"{now.packet.EntityCount} entities · {shown}", EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();
            }
            Find(now);
            var listHeight = Mathf.Max(80, (position.height - 22) * split);
            List(now, listHeight);
            Splitter();
            detailScroll = EditorGUILayout.BeginScrollView(detailScroll);
            Detail(now);
            EditorGUILayout.EndScrollView();
        }

        // The entities the search keeps: a word is in its object's name or a component's; `has:X` has a component named X
        void Find(PurrInspection now)
        {
            found.Clear();
            var words = search.Trim().Split(' ');
            for (var i = 0; i < now.packet.EntityCount; i++)
            {
                var keep = true;
                foreach (var w in words)
                {
                    if (w.Length == 0) continue;
                    var has = w.StartsWith("has:");
                    var word = has ? w.Substring(4) : w;
                    var any = false;
                    foreach (var part in now.entities[i])
                    {
                        var name = now.Name(part.type);
                        if (has ? string.Equals(name, word, System.StringComparison.OrdinalIgnoreCase) : name.IndexOf(word, System.StringComparison.OrdinalIgnoreCase) >= 0) any = true;
                    }
                    if (!has && !any)
                    {
                        var go = Shown(now, i);
                        any = go != null && go.name.IndexOf(word, System.StringComparison.OrdinalIgnoreCase) >= 0;
                    }
                    keep &= any;
                }
                if (keep) found.Add(i);
            }
        }

        static GameObject Shown(PurrInspection now, int place)
        {
            var row = now.packet.Entity(place);
            return row.Local ? now.runner.GameObjectOf(row.LocalId) : now.runner.GameObjectOf(row.Id);
        }

        // The entities found, then the singletons: only the rows in view are drawn
        void List(PurrInspection now, float height)
        {
            var singletonRows = 1 + now.singletons.Count + 1 + now.localSingletons.Count;
            var rows = found.Count + singletonRows;
            var view = GUILayoutUtility.GetRect(0, height, GUILayout.ExpandWidth(true));
            var all = new Rect(0, 0, view.width - 16, rows * Row);
            listScroll = GUI.BeginScrollView(view, listScroll, all);
            var first = Mathf.Max(0, Mathf.FloorToInt(listScroll.y / Row));
            var last = Mathf.Min(rows - 1, Mathf.CeilToInt((listScroll.y + view.height) / Row));
            for (var r = first; r <= last; r++)
            {
                var at = new Rect(0, r * Row, all.width, Row);
                if (r < found.Count)
                {
                    EntityRow(now, found[r], at);
                    continue;
                }
                var s = r - found.Count;
                if (s == 0)
                {
                    GUI.Label(at, "Singletons of the match", EditorStyles.boldLabel);
                    continue;
                }
                if (s <= now.singletons.Count)
                {
                    SingletonRow(now, now.singletons[s - 1].type, false, at);
                    continue;
                }
                s -= now.singletons.Count + 1;
                if (s == 0)
                {
                    GUI.Label(at, "This machine's singletons", EditorStyles.boldLabel);
                    continue;
                }
                SingletonRow(now, now.localSingletons[s - 1].type, true, at);
            }
            GUI.EndScrollView();
        }

        void EntityRow(PurrInspection now, int place, Rect at)
        {
            var row = now.packet.Entity(place);
            var isPicked = pickedSingleton < 0 && row.Birth == picked.birth && row.Lineage == picked.lineage && row.Local == pickedLocal;
            if (isPicked) EditorGUI.DrawRect(at, new Color(0.24f, 0.48f, 0.9f, 0.35f));
            var go = Shown(now, place);
            line.Clear();
            line.Append(go != null ? go.name : "(no object)");
            if (row.Local) line.Append(" · local");
            var left = new Rect(at.x + 4, at.y, at.width * 0.45f, at.height);
            var right = new Rect(left.xMax, at.y, at.width - left.width - 8, at.height);
            GUI.Label(left, line.ToString());
            line.Clear();
            foreach (var part in now.entities[place])
            {
                if (line.Length > 0) line.Append(' ');
                line.Append(now.Name(part.type));
            }
            GUI.Label(right, line.ToString(), EditorStyles.miniLabel);
            if (Event.current.type == EventType.MouseDown && at.Contains(Event.current.mousePosition))
            {
                Pick(new PurrEntityId { birth = row.Birth, lineage = row.Lineage }, row.Local);
                if (go != null) Selection.activeGameObject = go;
                Event.current.Use();
            }
        }

        void SingletonRow(PurrInspection now, int type, bool local, Rect at)
        {
            if (pickedSingleton == type && pickedSingletonLocal == local) EditorGUI.DrawRect(at, new Color(0.24f, 0.48f, 0.9f, 0.35f));
            GUI.Label(new Rect(at.x + 16, at.y, at.width - 16, at.height), now.Name(type));
            if (Event.current.type == EventType.MouseDown && at.Contains(Event.current.mousePosition))
            {
                pickedSingleton = type;
                pickedSingletonLocal = local;
                Event.current.Use();
            }
        }

        void Splitter()
        {
            var bar = GUILayoutUtility.GetRect(0, 5, GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(new Rect(bar.x, bar.y + 2, bar.width, 1), new Color(0, 0, 0, 0.4f));
            EditorGUIUtility.AddCursorRect(bar, MouseCursor.ResizeVertical);
            var id = GUIUtility.GetControlID(FocusType.Passive);
            var e = Event.current;
            if (e.type == EventType.MouseDown && bar.Contains(e.mousePosition))
            {
                GUIUtility.hotControl = id;
                e.Use();
            }
            else if (GUIUtility.hotControl == id && e.type == EventType.MouseDrag)
            {
                split = Mathf.Clamp((e.mousePosition.y - 22) / Mathf.Max(1, position.height - 22), 0.15f, 0.85f);
                e.Use();
            }
            else if (GUIUtility.hotControl == id && e.type == EventType.MouseUp)
            {
                GUIUtility.hotControl = 0;
                e.Use();
            }
        }

        void Detail(PurrInspection now)
        {
            if (pickedSingleton >= 0)
            {
                var list = pickedSingletonLocal ? now.localSingletons : now.singletons;
                foreach (var part in list)
                {
                    if (part.type != pickedSingleton) continue;
                    EditorGUILayout.LabelField(now.Name(part.type), pickedSingletonLocal ? "this machine's" : "the match's", EditorStyles.boldLabel);
                    now.DrawSingleton(part, pickedSingletonLocal, $"singleton/{part.type}");
                    return;
                }
                EditorGUILayout.HelpBox("The match has no such singleton now.", MessageType.None);
                return;
            }
            if (picked.IsNull)
            {
                EditorGUILayout.HelpBox("Pick an entity or a singleton above, or select an object that shows one.", MessageType.None);
                return;
            }
            var place = pickedLocal ? now.PlaceOfLocal(new PurrLocalEntityId { birth = picked.birth, lineage = picked.lineage }) : now.PlaceOf(picked);
            if (place < 0)
            {
                EditorGUILayout.HelpBox("That entity is gone, or isn't in the tick shown.", MessageType.None);
                return;
            }
            PurrInspectorSection.Draw(now, place);
        }
    }
}
