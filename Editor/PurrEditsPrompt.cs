using UnityEditor;
using UnityEngine;

namespace PurrNet.Cheetah.Editor
{
    // Asked once the host of a joined match has an edit to send, or another player of a Consensus room, and not before. A window of its own and not a dialog:
    // a dialog stops the editor, and the match would time out behind it.
    internal sealed class PurrEditsPrompt : EditorWindow
    {
        internal static void Open()
        {
            if (Application.isBatchMode) return; // Unseen: a test answers for itself (PurrRemotePlay.Answer)
            var window = CreateInstance<PurrEditsPrompt>();
            window.titleContent = new GUIContent(PurrMatchEdits.Room ? "Player's edits" : "Host's edits");
            var main = EditorGUIUtility.GetMainWindowPosition();
            var size = new Vector2(500, 130);
            window.minSize = window.maxSize = size;
            window.position = new Rect(main.center - size / 2, size);
            window.ShowUtility();
        }

        internal static void Dismiss()
        {
            foreach (var window in Resources.FindObjectsOfTypeAll<PurrEditsPrompt>()) window.Close();
        }

        void OnInspectorUpdate()
        {
            if (!PurrRemotePlay.Asking) Close(); // The match ended, or the scripts loaded
        }

        void OnDestroy()
        {
            if (PurrRemotePlay.Asking) PurrRemotePlay.Answer(false); // Closed with no answer is no
        }

        void OnGUI()
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField((PurrMatchEdits.Room ? "Another player" : "The host") + " changed the game's code. Run their edits on this machine?", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("Only accept from someone you trust. This compiles and runs their code in your editor. " +
                "Your project files don't change.", EditorStyles.wordWrappedLabel);
            GUILayout.FlexibleSpace();
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("This match")) Say(true, false);
                if (GUILayout.Button("Always in this project")) Say(true, true);
                if (GUILayout.Button("No")) Say(false, false);
            }
            EditorGUILayout.Space();
        }

        void Say(bool yes, bool always)
        {
            PurrRemotePlay.Answer(yes, always);
            Close();
            GUIUtility.ExitGUI();
        }
    }
}
