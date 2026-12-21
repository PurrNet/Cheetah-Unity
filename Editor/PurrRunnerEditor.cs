// The PurrRunner's Inspector: its fields, with how others join first, and under Consensus what a room still needs.

using System;
using System.Linq;
using PurrNet.Cheetah.Unity;
using UnityEditor;
using UnityEngine;

namespace PurrNet.Cheetah.Editor
{
    [CustomEditor(typeof(PurrRunner))]
    [CanEditMultipleObjects]
    sealed class PurrRunnerEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            var mode = serializedObject.FindProperty(nameof(PurrRunner.hostingMode));
            var region = serializedObject.FindProperty(nameof(PurrRunner.region));
            var key = serializedObject.FindProperty(nameof(PurrRunner.projectKey));
            PurrHostingGUI.Mode(mode);
            if (!mode.hasMultipleDifferentValues && PurrRunner.HostingOf((PurrHostingMode)mode.intValue) == PurrHostingMode.Consensus)
            {
                EditorGUILayout.PropertyField(region);
                if (!key.hasMultipleDifferentValues && !targets.Any(t => PurrHostingGUI.OnNetwork((PurrRunner)t)))
                    PurrHostingGUI.Needs(key.stringValue);
            }
            if (targets.Any(t => PurrHostingGUI.OnNetwork((PurrRunner)t)))
                EditorGUILayout.HelpBox("PurrNet's NetworkManager in this scene carries the match. Set its hosting mode on its PurrTransport. The one here isn't used.", MessageType.Info);
            DrawPropertiesExcluding(serializedObject, mode.name, region.name);
            serializedObject.ApplyModifiedProperties();
        }
    }

    // Shared by the runner's Inspector and Project Settings > PurrNet Cheetah
    static class PurrHostingGUI
    {
        const string Services = "Tools/PurrNet/PurrServices";
        const string Packages = "Tools/PurrNet/PurrNet Packages";

        // The runner's Mode, its first choice saying what the project's is now
        internal static void Mode(SerializedProperty mode)
        {
            var names = new[] { new GUIContent($"Project Setting ({Name(PurrProjectSettings.instance.Hosting)})"), new GUIContent("Player Hosted"), new GUIContent("Consensus") };
            var line = EditorGUILayout.GetControlRect();
            var label = EditorGUI.BeginProperty(line, new GUIContent("Hosting Mode", mode.tooltip), mode);
            EditorGUI.showMixedValue = mode.hasMultipleDifferentValues;
            EditorGUI.BeginChangeCheck();
            var picked = EditorGUI.Popup(line, label, mode.intValue, names);
            if (EditorGUI.EndChangeCheck()) mode.intValue = picked;
            EditorGUI.showMixedValue = false;
            EditorGUI.EndProperty();
        }

        internal static string Name(PurrHostingMode mode) => mode == PurrHostingMode.Consensus ? "Consensus" : "Player Hosted";

        // Whether PurrNet, and not the runner, carries the matches of the scene `runner` is in
        internal static bool OnNetwork(PurrRunner runner)
        {
            if (runner.GetComponents<MonoBehaviour>().Any(c => c is IPurrNetwork && c.enabled)) return true;
            return PurrConsensusBuild.HasNetwork(runner.gameObject.scene);
        }

        // What a Consensus room still needs, each with what to do about it. `own` is the runner's key, "" for none
        internal static void Needs(string own)
        {
            var key = PurrProjectKey.Resolve(own);
            if (key == null)
            {
                EditorGUILayout.HelpBox("Consensus rooms need a linked PurrNet project. Until one is linked, Session.Open() is refused.", MessageType.Warning);
                if (GUILayout.Button(HasServices ? "Link a project in PurrServices" : HasPurrNet ? "Install PurrServices to link a project" : "Get PurrNet to link a project")) Open();
            }
            else if (!key.StartsWith("pk_pub_", StringComparison.Ordinal))
            {
                EditorGUILayout.HelpBox("The project key isn't a public key, which starts with pk_pub_. Copy the public key from the project's page on purrnet.dev.", MessageType.Error);
            }
            else
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.PrefixLabel(new GUIContent("Project", "Consensus rooms belong to this PurrNet project."));
                    GUILayout.Label(key.Substring(0, Math.Min(key.Length, 15)) + "…", GUILayout.MinWidth(0));
                    if (HasServices && GUILayout.Button(new GUIContent("...", "Open PurrServices"), GUILayout.ExpandWidth(false))) Open();
                }
                if (!HasPurrNet)
                    EditorGUILayout.HelpBox("Consensus rooms take builds registered with the project, which PurrNet's editor tools do. Install PurrNet and sign in to register this one.", MessageType.Warning);
            }
            var refused = PurrRunner.ConsensusRefused;
            if (refused != null) EditorGUILayout.HelpBox("The last game played here can't use Consensus. " + refused, MessageType.Warning);
        }

        static bool HasServices => Type.GetType("PurrNet.Services.Editor.PurrServicesSetupWindow, PurrServices.Editor") != null;
        static bool HasPurrNet =>
#if PURR_PURRNET
            true;
#else
            false;
#endif

        static void Open()
        {
            if (HasServices) EditorApplication.ExecuteMenuItem(Services);
            else if (HasPurrNet) EditorApplication.ExecuteMenuItem(Packages);
            else Application.OpenURL("https://purrnet.dev");
        }
    }
}
