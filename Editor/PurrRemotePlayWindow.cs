using System;
using UnityEditor;
using UnityEngine;

namespace PurrNet.Simulation.Editor
{
    internal sealed class PurrRemotePlayWindow : EditorWindow
    {
        [NonSerialized] string invitation = "";

        [MenuItem("Window/PurrNet Simulation/Shared Play")]
        static void ShowWindow() => GetWindow<PurrRemotePlayWindow>("Shared Play");

        void OnInspectorUpdate() => Repaint();

        void OnGUI()
        {
            EditorGUILayout.LabelField("Share simulation edits", EditorStyles.boldLabel);
            var setting = SessionState.GetString(PurrRemotePlay.Setting, "");
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                invitation = "";
                EditorGUILayout.HelpBox(PurrRemotePlay.Status ?? (setting.Length == 0
                    ? "Stop Play to pair editors for the next match." : "Waiting for a runner."), MessageType.Info);
                return;
            }

            EditorGUILayout.HelpBox("Start on the same project revision. Pair before Play, then connect through PurrNet as usual. " +
                "Only the host's simulation code changes during this Play. Pair only with coworkers you trust to run code on your machine.", MessageType.Info);
            if (setting.Length == 0)
            {
                if (GUILayout.Button("Host and copy invitation")) Invite("");
                EditorGUILayout.Space();
                invitation = EditorGUILayout.PasswordField("Host invitation", invitation).Trim();
                using (new EditorGUI.DisabledScope(!Valid(invitation)))
                    if (GUILayout.Button("Follow this host for one Play"))
                    {
                        SessionState.SetString(PurrRemotePlay.Setting, "client:" + invitation);
                        invitation = "";
                    }
                return;
            }

            if (setting.StartsWith("host:", StringComparison.Ordinal))
            {
                EditorGUILayout.LabelField("Hosting next Play", EditorStyles.boldLabel);
                EditorGUILayout.HelpBox("Send the copied invitation privately. Each coworker needs a separate invitation.", MessageType.Info);
                var keys = setting.Substring(5).Split(',');
                for (int i = 0; i < keys.Length; i++)
                    if (GUILayout.Button($"Copy invitation {i + 1}")) EditorGUIUtility.systemCopyBuffer = keys[i];
                if (GUILayout.Button("Invite another coworker")) Invite(setting);
            }
            else EditorGUILayout.LabelField("Following the host next Play", EditorStyles.boldLabel);
            if (GUILayout.Button("Cancel sharing")) SessionState.EraseString(PurrRemotePlay.Setting);
        }

        static bool Valid(string key)
        {
            try { return key.Length == 44 && Convert.FromBase64String(key).Length == 32; }
            catch (FormatException) { return false; }
        }

        static void Invite(string existing)
        {
            var key = Convert.ToBase64String(PurrPlayPair.Random(32));
            SessionState.SetString(PurrRemotePlay.Setting, (existing.Length == 0 ? "host:" : existing + ",") + key);
            EditorGUIUtility.systemCopyBuffer = key;
        }
    }
}
