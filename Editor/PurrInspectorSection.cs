using PurrNet.Simulation.Unity;
using UnityEditor;
using UnityEngine;

namespace PurrNet.Simulation.Editor
{
    // Full entity details belong to the World window. Component headers never ask for an inspection packet.
    static class PurrInspectorSection
    {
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
