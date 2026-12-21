// The PurrRunner's Inspector: how the game starts (its start flags, as a NetworkManager's), how Session.Open() lets
// others join and under Consensus what a room still needs, and the rest under Advanced. And the menu that adds one.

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
        const string AdvancedKey = "PurrNet.Cheetah.RunnerAdvanced";

        // GameObject > PurrNet Cheetah > Runner: a runner to set up, with the start flags for testing (the editor
        // hosts, clones and built players join it). A scene without one gets a runner as Play starts, which starts alone.
        [MenuItem("GameObject/PurrNet Cheetah/Runner", false, 10)]
        static void Add(MenuCommand command)
        {
            var existing = FindAnyObjectByType<PurrRunner>(FindObjectsInactive.Include);
            if (existing != null)
            {
                Selection.activeGameObject = existing.gameObject;
                EditorGUIUtility.PingObject(existing);
                return;
            }
            var made = new GameObject("Purr");
            var runner = made.AddComponent<PurrRunner>();
            runner.startHostFlags = PurrRunner.TestingHostFlags;
            runner.startClientFlags = PurrRunner.TestingClientFlags;
            GameObjectUtility.SetParentAndAlign(made, command.context as GameObject);
            Undo.RegisterCreatedObjectUndo(made, "Create Cheetah Runner");
            Selection.activeGameObject = made;
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            var host = serializedObject.FindProperty(nameof(PurrRunner.startHostFlags));
            var client = serializedObject.FindProperty(nameof(PurrRunner.startClientFlags));
            var address = serializedObject.FindProperty(nameof(PurrRunner.address));
            var port = serializedObject.FindProperty(nameof(PurrRunner.port));
            var mode = serializedObject.FindProperty(nameof(PurrRunner.hostingMode));
            var region = serializedObject.FindProperty(nameof(PurrRunner.region));
            var key = serializedObject.FindProperty(nameof(PurrRunner.projectKey));
            var onNetwork = targets.Any(t => PurrHostingGUI.OnNetwork((PurrRunner)t));

            if (onNetwork)
            {
                EditorGUILayout.HelpBox("PurrNet's NetworkManager in this scene carries the match: its start flags and transport say who hosts and who joins, and its PurrTransport the hosting mode. The settings below aren't used.", MessageType.Info);
            }

            // How the game starts, for testing: as a NetworkManager's start flags
            EditorGUILayout.LabelField("Starting", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(onNetwork))
            {
                EditorGUILayout.PropertyField(host, new GUIContent("Start Host Flags", host.tooltip));
                EditorGUILayout.PropertyField(client, new GUIContent("Start Client Flags", client.tooltip));
                if (host.hasMultipleDifferentValues || client.hasMultipleDifferentValues || host.intValue != 0 || client.intValue != 0)
                {
                    using (new EditorGUI.IndentLevelScope())
                    {
                        if (client.hasMultipleDifferentValues || client.intValue != 0) EditorGUILayout.PropertyField(address);
                        EditorGUILayout.PropertyField(port);
                    }
                }
                if (!onNetwork && targets.Length == 1) EditorGUILayout.HelpBox(Starts((PurrRunner)target), MessageType.None);
            }

            // How Session.Open() lets others join, where the game opens its matches itself
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Rooms", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(onNetwork))
            {
                PurrHostingGUI.Mode(mode);
                if (!mode.hasMultipleDifferentValues && PurrRunner.HostingOf((PurrHostingMode)mode.intValue) == PurrHostingMode.Consensus)
                {
                    EditorGUILayout.PropertyField(region);
                    if (!key.hasMultipleDifferentValues && !onNetwork) PurrHostingGUI.Needs(key.stringValue);
                }
            }

            // The rest: what a game rarely changes
            EditorGUILayout.Space();
            var open = EditorGUILayout.Foldout(SessionState.GetBool(AdvancedKey, false), "Advanced", true);
            SessionState.SetBool(AdvancedKey, open);
            if (open)
            {
                using (new EditorGUI.IndentLevelScope())
                {
                    DrawPropertiesExcluding(serializedObject, "m_Script", host.name, client.name, address.name, port.name, mode.name, region.name);
                }
            }
            serializedObject.ApplyModifiedProperties();
        }

        // What the start flags do in this editor and in a built player, in a sentence each
        static string Starts(PurrRunner runner)
        {
            string In(bool hosts, bool joins) =>
                hosts ? $"hosts on port {runner.port}" : joins ? $"joins {(string.IsNullOrWhiteSpace(runner.address) ? "127.0.0.1" : runner.address.Trim())}:{runner.port}" : "plays alone";
            var here = PurrStartContext.IsClone ? PurrStartFlags.Clone : PurrStartFlags.Editor;
            var editor = In((runner.startHostFlags & here) != 0, (runner.startClientFlags & here) != 0);
            var player = In((runner.startHostFlags & PurrStartFlags.ClientBuild) != 0, (runner.startClientFlags & PurrStartFlags.ClientBuild) != 0);
            return $"Play in this editor {editor}. A built player {player}. Session.Open, Join and Connect still work from code.";
        }
    }

    // Shared by the runner's Inspector and Project Settings > PurrNet Cheetah
    static class PurrHostingGUI
    {
        const string Services = "Tools/PurrNet/PurrServices";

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
                EditorGUILayout.HelpBox("Consensus rooms need a PurrNet project. Until one is linked, Session.Open() is refused.", MessageType.Warning);
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(PurrAccount.Busy != null))
                    {
                        if (GUILayout.Button(new GUIContent(PurrAccount.Busy ?? PurrAccount.LinkLabel, "Makes a free project on purrnet.dev, named after this game, and links it"))) Do(() => PurrAccount.Link());
                        if (PurrAccount.CanList && GUILayout.Button(new GUIContent("Use Existing...", "Link one of your projects on purrnet.dev"), GUILayout.ExpandWidth(false))) Do(PurrAccount.List);
                    }
                    Cancel();
                }
                if (PurrAccount.Projects != null)
                {
                    var names = PurrAccount.Projects.Select(p => new GUIContent(p.role == "member" ? p.name + " (member)" : p.name)).ToArray();
                    var picked = EditorGUILayout.Popup(new GUIContent("Your projects", "The one this game's Consensus rooms belong to"), -1, names);
                    if (picked >= 0) Do(() => PurrAccount.Use(PurrAccount.Projects[picked]));
                }
            }
            else if (!key.StartsWith("pk_pub_", StringComparison.Ordinal))
            {
                EditorGUILayout.HelpBox("The project key isn't a public key, which starts with pk_pub_. Copy the public key from the project's page on purrnet.dev.", MessageType.Error);
            }
            else
            {
                var settings = PurrProjectSettings.instance;
                var linked = key == PurrProjectKey.Clean(settings.projectKey);
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.PrefixLabel(new GUIContent("Project", "Consensus rooms belong to this PurrNet project. " + key));
                    GUILayout.Label(linked && !string.IsNullOrEmpty(settings.projectName) ? settings.projectName : key.Substring(0, Math.Min(key.Length, 15)) + "…", GUILayout.MinWidth(0));
                    if (linked)
                    {
                        if (GUILayout.Button(new GUIContent("Unlink", "Forget the project here. It stays on purrnet.dev."), GUILayout.ExpandWidth(false))) Do(PurrAccount.Unlink);
                    }
                    else if (HasServices && string.IsNullOrWhiteSpace(own) && GUILayout.Button(new GUIContent("...", "Open PurrServices"), GUILayout.ExpandWidth(false)))
                    {
                        EditorApplication.ExecuteMenuItem(Services);
                    }
                }
                if (!PurrAccount.SignedIn)
                {
                    EditorGUILayout.HelpBox("Sign in to PurrNet as a member of this project. A Consensus room takes only registered builds, and this editor registers them with your account.", MessageType.Warning);
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        using (new EditorGUI.DisabledScope(PurrAccount.Busy != null))
                            if (GUILayout.Button(PurrAccount.Busy ?? "Sign In")) Do(() => PurrAccount.SignIn());
                        Cancel();
                    }
                }
            }
            if (PurrAccount.Problem != null) EditorGUILayout.HelpBox(PurrAccount.Problem, MessageType.Error);
            var refused = PurrRunner.ConsensusRefused;
            if (refused != null) EditorGUILayout.HelpBox("The last game played here can't use Consensus. " + refused, MessageType.Warning);
        }

        // What a press does changes what's shown below it, which this event has no layout for
        static void Do(Action pressed)
        {
            pressed();
            GUIUtility.ExitGUI();
        }

        static void Cancel()
        {
            if (PurrAccount.WaitsForBrowser && GUILayout.Button("Cancel", GUILayout.ExpandWidth(false))) Do(PurrAccount.Cancel);
        }

        // This machine's sign-in, in Project Settings alone
        internal static void Account()
        {
            if (!PurrAccount.CanList) return;
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel(new GUIContent("PurrNet account", "Registers this game's builds for Consensus rooms. Kept for you on this machine, outside the project."));
                GUILayout.Label("Signed in", GUILayout.MinWidth(0));
                if (GUILayout.Button(new GUIContent("Sign Out", "Signs PurrNet's own windows out too"), GUILayout.ExpandWidth(false))) Do(PurrAccount.SignOut);
            }
        }

        static bool HasServices => Type.GetType("PurrNet.Services.Editor.PurrServicesSetupWindow, PurrServices.Editor") != null;
    }
}
