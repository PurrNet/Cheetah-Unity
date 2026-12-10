using PurrNet.Simulation.Unity;
using UnityEditor;
using UnityEngine;

namespace PurrNet.Simulation.Editor
{
    // In Play, under the header of a selected GameObject that shows an entity, a Simulation section: the entity, and each
    // of its components with every field, as the last frame showed them (the tick time travel shows, while it shows one).
    // A field changed there is written: a match's through the machine that runs the match, which goes on from the tick
    // shown as Continue From Here goes on; a [Local] one, and a local entity's, at once. Unity's own Inspectors are left as
    // they are. notes/unity/inspect.md.
    [InitializeOnLoad]
    static class PurrInspectorSection
    {
        const double Every = 0.1; // How often the Inspector showing one is drawn again while the game plays
        static UnityEditor.Editor shownIn;
        static double drawnAt;

        static PurrInspectorSection()
        {
            UnityEditor.Editor.finishedDefaultHeaderGUI += Header;
            EditorApplication.update += Follow;
        }

        static void Follow()
        {
            if (shownIn == null || !Application.isPlaying) return;
            if (EditorApplication.timeSinceStartup - drawnAt < Every) return;
            drawnAt = EditorApplication.timeSinceStartup;
            shownIn.Repaint();
        }

        static void Header(UnityEditor.Editor editor)
        {
            if (!Application.isPlaying || editor.targets.Length != 1 || !(editor.target is GameObject shown)) return;
            var now = PurrInspection.Now();
            if (now == null) return;
            var place = now.PlaceOf(now.runner.EntityOf(shown));
            if (place < 0) place = now.PlaceOfLocal(now.runner.LocalEntityOf(shown));
            if (place < 0) return;
            shownIn = editor;
            Draw(now, place);
        }

        internal static void Draw(PurrInspection now, int place)
        {
            var row = now.packet.Entity(place);
            var travel = now.runner.Travel;
            var paused = travel.state == PurrTravelState.Paused || travel.state == PurrTravelState.Replay;
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                var title = row.Local ? "Simulation · this machine's local entity" : "Simulation";
                var at = paused ? $"tick {travel.shown}" : $"tick {now.packet.Tick}";
                using (new EditorGUILayout.HorizontalScope())
                {
                    var open = PurrValueGUI.Foldout("inspector", title, "The entity this object shows, as the simulation has it", true);
                    GUILayout.FlexibleSpace();
                    GUILayout.Label(new GUIContent(at, paused ? "Time travel shows this tick" : "The latest tick"), paused ? Amber : EditorStyles.miniLabel);
                    if (!open) return;
                }
                EditorGUILayout.LabelField("Entity", $"{row.Birth:x}:{row.Lineage:x}{(row.Mine ? " · mine" : row.Owned ? " · a player's" : "")}");
                if (paused && !row.Local && now.MatchEditable(out _) && travel.shown < travel.last)
                {
                    EditorGUILayout.LabelField(" ", "A change goes on from this tick", EditorStyles.miniLabel);
                }
                EditorGUI.indentLevel++;
                now.DrawEntity(place, $"entity/{row.Birth:x}:{row.Lineage:x}");
                EditorGUI.indentLevel--;
            }
        }

        static GUIStyle amber;

        static GUIStyle Amber
        {
            get
            {
                if (amber != null) return amber;
                amber = new GUIStyle(EditorStyles.miniLabel);
                amber.normal.textColor = new Color(1f, 0.7f, 0.2f);
                return amber;
            }
        }
    }
}
