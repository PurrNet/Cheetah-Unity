using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
#if UNITY_6000_4_OR_NEWER
using Id = UnityEngine.EntityId; // Unity 6.4 names an object by its EntityId, and 6.6 refuses its instance ID
#else
using Id = System.Int32;
#endif

namespace PurrNet.Simulation.Editor
{
    // Where the hint of what the simulation takes of an object shows (PurrObjectHints says what it is), each with its
    // switch in Project Settings > PurrNet Simulation, both on by default:
    //
    // - a line under the GameObject's header in the Inspector (Editor.finishedDefaultHeaderGUI), "Simulated: Transform,
    //   Rigidbody · Unity's: MeshRenderer · 1 not taken", which opens to whether the object is an entity of the match
    //   and why, and a line a component: what it becomes, or why it is not taken and what to do;
    // - a small mark at the right of the object's row in the Hierarchy (EditorApplication.hierarchyWindowItemOnGUI),
    //   for an entity of the match, amber where something on the object is not taken, whose tooltip says what.
    //
    // Nothing is shown for an object the simulation has nothing to say of, nor for several objects selected at once, nor
    // while the game plays.
    // Unity's Inspectors are left as they are. A GUI callback only looks up what was worked out: an object it finds no
    // hint for is put in a queue, and worked out between frames (Update), after which the window is drawn again. What is
    // worked out is forgotten when the hierarchy, an object or the build changes. notes/unity.md, "The hint in the
    // Inspector and the Hierarchy".
    [InitializeOnLoad]
    static class PurrObjectHintsGUI
    {
        const string OpenKey = "PurrNet.Simulation.HintOpen";

        static readonly Dictionary<Id, PurrObjectHint> worked = new Dictionary<Id, PurrObjectHint>();
        static readonly HashSet<Id> wanted = new HashSet<Id>();
        static readonly List<Id> taking = new List<Id>();
        static int serial = -1;
        static double lookedAt;
        static UnityEditor.Editor shownIn; // The Inspector the header's line was last wanted by
        static bool open;
        static GUIStyle summaryStyle, lineStyle, amberStyle;

        static PurrObjectHintsGUI()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess() || Application.isBatchMode) return;
            open = SessionState.GetBool(OpenKey, false);
            UnityEditor.Editor.finishedDefaultHeaderGUI += Header;
#if UNITY_6000_4_OR_NEWER
            EditorApplication.hierarchyWindowItemByEntityIdOnGUI += Row;
#else
            EditorApplication.hierarchyWindowItemOnGUI += Row;
#endif
            EditorApplication.update += Update;
            EditorApplication.hierarchyChanged += Forget;
            Undo.undoRedoPerformed += Forget;
            ObjectChangeEvents.changesPublished += (ref ObjectChangeEventStream _) => Forget();
            EditorApplication.delayCall += () =>
            {
                if (On) PurrObjectHints.Load();
            };
        }

        static bool On => PurrSettings.instance.hintInInspector || PurrSettings.instance.hintInHierarchy;

        // Not while the game plays: nothing is shown in Play that wasn't, and what a match spawns is no object of a
        // prefab or scene as the build read it
        static bool Playing => EditorApplication.isPlayingOrWillChangePlaymode;

        /// <summary>Forgets what was worked out: each hint is worked out again as it is next drawn.</summary>
        internal static void Forget()
        {
            worked.Clear();
        }

        /// <summary>Draws the windows the hints show in again: a switch was turned.</summary>
        internal static void Changed()
        {
            Forget();
            if (On) PurrObjectHints.Load();
            EditorApplication.RepaintHierarchyWindow();
            UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
        }

        static void Update()
        {
            if (!On || Playing) return;
            // What purr answered in the background, and a record a build wrote, looked at once a second
            var changed = PurrObjectHints.Poll();
            if (EditorApplication.timeSinceStartup - lookedAt > 1)
            {
                lookedAt = EditorApplication.timeSinceStartup;
                PurrObjectHints.Follow();
            }
            if (changed || serial != PurrObjectHints.Serial)
            {
                if (serial != PurrObjectHints.Serial && PurrObjectHints.RecordKnown) PurrObjectHints.Load(); // Another purr, after a build
                serial = PurrObjectHints.Serial;
                worked.Clear();
                EditorApplication.RepaintHierarchyWindow();
                if (shownIn != null) shownIn.Repaint();
            }
            if (wanted.Count == 0) return;
            taking.Clear();
            taking.AddRange(wanted);
            wanted.Clear();
            var any = false;
            foreach (var id in taking)
            {
#if UNITY_6000_3_OR_NEWER // 6.3 made InstanceIDToObject obsolete; its instance ID is an EntityId there
                var go = EditorUtility.EntityIdToObject(id) as GameObject;
#else
                var go = EditorUtility.InstanceIDToObject(id) as GameObject;
#endif
                if (go == null) continue;
                worked[id] = Made(PurrObjectHints.Of(go));
                any = true;
            }
            if (!any) return;
            EditorApplication.RepaintHierarchyWindow();
            if (shownIn != null) shownIn.Repaint();
        }

        // What is drawn of a hint, made with it
        static PurrObjectHint Made(PurrObjectHint hint)
        {
            if (!hint.shown) return hint;
            hint.summaryContent = new GUIContent(hint.summary, hint.tooltip);
            hint.entityContent = hint.entityLine != null ? new GUIContent(hint.entityLine) : null;
            hint.rowContents = new GUIContent[hint.rows.Count];
            for (var i = 0; i < hint.rows.Count; i++) hint.rowContents[i] = new GUIContent(hint.rows[i].Line);
            hint.markContent = new GUIContent("", hint.tooltip);
            return hint;
        }

        // The hint of the object `id` if it was worked out, else null, and it is wanted
        static PurrObjectHint Find(Id id)
        {
            if (worked.TryGetValue(id, out var hint)) return hint;
            wanted.Add(id);
            return null;
        }

        static Color Amber => EditorGUIUtility.isProSkin ? new Color(1f, 0.71f, 0.28f) : new Color(0.72f, 0.42f, 0f);
        static Color Marked => EditorGUIUtility.isProSkin ? new Color(0.45f, 0.68f, 0.95f) : new Color(0.16f, 0.42f, 0.75f);

        static void Styles()
        {
            if (summaryStyle != null) return;
            summaryStyle = new GUIStyle(EditorStyles.foldout) { fontSize = EditorStyles.miniLabel.fontSize, clipping = TextClipping.Clip };
            lineStyle = new GUIStyle(EditorStyles.wordWrappedMiniLabel) { richText = false };
            amberStyle = new GUIStyle(lineStyle);
            amberStyle.normal.textColor = Amber;
        }

        static void Header(UnityEditor.Editor editor)
        {
            if (!PurrSettings.instance.hintInInspector || Playing || editor.targets.Length != 1 || !(editor.target is GameObject go)) return;
            shownIn = editor;
#if UNITY_6000_4_OR_NEWER
            var hint = Find(go.GetEntityId());
#else
            var hint = Find(go.GetInstanceID());
#endif
            if (hint == null || !hint.shown) return;
            Styles();
            var was = open;
            open = EditorGUILayout.Foldout(open, hint.summaryContent, true, summaryStyle);
            if (open != was) SessionState.SetBool(OpenKey, open);
            if (!open) return;
            EditorGUI.indentLevel++;
            if (hint.entityContent != null) EditorGUILayout.LabelField(hint.entityContent, hint.entityAmber ? amberStyle : lineStyle);
            for (var i = 0; i < hint.rowContents.Length; i++)
            {
                EditorGUILayout.LabelField(hint.rowContents[i], hint.rows[i].word == PurrHintWord.NotTaken ? amberStyle : lineStyle);
            }
            EditorGUI.indentLevel--;
        }

        static void Row(Id id, Rect rect)
        {
            if (!PurrSettings.instance.hintInHierarchy || Playing) return;
            var hint = Find(id);
            if (hint == null || !hint.marked) return;
            // A dot at the right of the row, short of where Unity draws a prefab instance's arrow
            var dot = new Rect(rect.xMax - 22, rect.y + (rect.height - 6) * 0.5f, 6, 6);
            EditorGUI.DrawRect(dot, hint.notTaken ? Amber : Marked);
            GUI.Label(new Rect(dot.x - 3, rect.y, 12, rect.height), hint.markContent, GUIStyle.none);
        }
    }
}
