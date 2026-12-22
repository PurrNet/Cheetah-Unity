// The match's status while the game plays: a box at the top of the runner's Inspector, and the main toolbar's
// "S" and "C", as PurrNet's toolbar has for a NetworkManager. Both host, join and leave with a press.

using System;
using System.Collections.Generic;
using PurrNet.Cheetah.Unity;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace PurrNet.Cheetah.Editor
{
    static class PurrStatusGUI
    {
        internal static bool Hosting(PurrRunner runner) => runner.status.server == 1 && runner.status.open == 1;
        internal static bool Joined(PurrRunner runner) => runner.state == PurrSessionState.Connected && runner.status.server == 0;
        static bool Busy(PurrRunner runner) => runner.state == PurrSessionState.Connecting || runner.status.consensus == 1;

        // Pressed here, a match PurrNet carries would be opened beside its NetworkManager, whose own buttons do it
        static bool Takes(PurrRunner runner) => runner != null && runner.running && runner.network == null && !Busy(runner) && !Alone(runner);

        // A runner made for a scene with none has no start flags, so no test room to meet in: it plays alone. A match the
        // game's own code opened or joined can still be closed and left here.
        internal static bool Alone(PurrRunner runner) => runner.madeFor != null && !Hosting(runner) && !Joined(runner);
        internal static bool CanHost(PurrRunner runner) => Takes(runner) && runner.state == PurrSessionState.Connected && runner.status.server == 1;
        internal static bool CanJoin(PurrRunner runner) => CanJoinCode(runner) && (Joined(runner) || HasSomewhere(runner));
        static bool CanJoinCode(PurrRunner runner) => Takes(runner) && !Hosting(runner);

        // Whether Join has a match to look for with no code: the test room of the start flags, or the runner's address
        internal static bool HasSomewhere(PurrRunner runner) => runner.HasTestRoom || PurrRunner.HostingOf(runner.hostingMode) != PurrHostingMode.Consensus;

        internal static void Host(PurrRunner runner)
        {
            if (Hosting(runner)) runner.Ask(PurrRequest.Close, "Close", null, 0);
            // A Consensus room is on PurrLay: no port of this machine's
            else runner.Ask(PurrRequest.Open, "Open", null, PurrRunner.HostingOf(runner.hostingMode) == PurrHostingMode.Consensus ? 0u : runner.port);
        }

        static bool Meets(PurrRunner runner) => runner.OpensTestRoom && PurrRunner.HostingOf(runner.hostingMode) == PurrHostingMode.Consensus;

        internal static void Join(PurrRunner runner) => Join(runner, null);

        static void Join(PurrRunner runner, string code)
        {
            if (Joined(runner)) runner.Ask(PurrRequest.Leave, "Leave", null, 0);
            else if (!string.IsNullOrWhiteSpace(code)) runner.Ask(PurrRequest.Join, "Join", code.Trim(), 0);
            else if (Meets(runner)) Host(runner); // Whoever comes first makes the room
            else if (runner.JoinsTestRoom) runner.Ask(PurrRequest.Join, "Join", PurrRunner.TestRoom, 0);
            else runner.Ask(PurrRequest.Connect, "Connect", runner.address, runner.port);
        }

        // What the match is now, in a few words
        internal static string Describe(PurrRunner runner)
        {
            if (runner == null || !runner.running) return "Not running";
            var status = runner.status;
            if (status.consensus == 1) return "Opening a Consensus room…";
            if (runner.state == PurrSessionState.Connecting) return "Connecting…";
            if (runner.state == PurrSessionState.Offline) return "Offline";
            if (status.consensus == 2) return $"In a Consensus room as player {status.player}, {status.pingMs} ms";
            if (status.server == 0) return $"Joined as player {status.player}, {status.pingMs} ms";
            return status.open == 1 ? "Hosting" : "Playing alone";
        }

        // The Inspector's box. What it shows is decided as the layout is, as the fields below it are
        internal struct Box
        {
            static readonly GUIContent JoinCode = new GUIContent("Join Code", "The code of the room this match is in. Another player joins it by pasting this here in their editor, or with Session.Join(code).");
            static readonly GUIContent Ask = new GUIContent("Join Code", "The code of the room to join, which a teammate copies from their runner. Empty: your own test room, where your editor, its clones and your builds meet.");
            static readonly GUIContent Room = new GUIContent("Room", "What others join this match by, on the transport that carries it.");

            string said, why, room, typed;
            bool canHost, canJoin, hosting, joined, alone, code, asks, somewhere;

            internal void Draw(PurrRunner runner)
            {
                if (Event.current.type == EventType.Layout)
                {
                    said = Describe(runner);
                    room = runner.running ? runner.room : "";
                    code = runner.network == null; // PurrNet's own transports have a room name or an address there
                    // Why it's in no match, or why the one it hosts has no room
                    why = runner.running && (runner.state == PurrSessionState.Offline || room.Length == 0 && Hosting(runner)) ? runner.message : "";
                    alone = Alone(runner);
                    (canHost, canJoin, hosting, joined) = (CanHost(runner), CanJoinCode(runner), runner.running && Hosting(runner), runner.running && Joined(runner));
                    (asks, somewhere) = (canJoin && !joined && string.IsNullOrEmpty(room), runner.running && HasSomewhere(runner));
                }
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    EditorGUILayout.LabelField(said ?? "", EditorStyles.boldLabel);
                    if (!string.IsNullOrEmpty(why)) EditorGUILayout.LabelField(why, EditorStyles.wordWrappedMiniLabel);
                    if (!string.IsNullOrEmpty(room))
                    {
                        using (new EditorGUILayout.HorizontalScope())
                        {
                            EditorGUILayout.PrefixLabel(code ? JoinCode : Room);
                            EditorGUILayout.SelectableLabel(room, GUILayout.Height(EditorGUIUtility.singleLineHeight), GUILayout.MinWidth(0));
                            if (GUILayout.Button("Copy", GUILayout.ExpandWidth(false))) EditorGUIUtility.systemCopyBuffer = room;
                        }
                    }
                    if (alone) return;
                    if (asks) typed = EditorGUILayout.TextField(Ask, typed ?? "");
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        using (new EditorGUI.DisabledScope(!canHost))
                            if (GUILayout.Button(hosting ? "Stop Hosting" : "Host")) Host(runner);
                        using (new EditorGUI.DisabledScope(!canJoin || !joined && !somewhere && string.IsNullOrWhiteSpace(typed)))
                            if (GUILayout.Button(joined ? "Leave" : "Join")) Join(runner, asks ? typed : null);
                    }
                }
            }
        }
    }

#if !UNITY_6000_3_OR_NEWER
    [InitializeOnLoad]
#endif
    static class PurrToolbar
    {
        const string Path = "Multiplayer/PurrNet Cheetah";

#if UNITY_6000_3_OR_NEWER
        // The toolbar takes an element of one's own by a class that is public from 6000.7 on, and internal under
        // another name before it
        [UnityEditor.Toolbars.MainToolbarElement(Path, defaultDockPosition = UnityEditor.Toolbars.MainToolbarDockPosition.Right)]
        static UnityEditor.Toolbars.MainToolbarElement Create() => Element(Make);

        // Beside Unity's own Play controls
        [UnityEditor.Toolbars.MainToolbarElement(PurrPlayButton.Path, defaultDockPosition = UnityEditor.Toolbars.MainToolbarDockPosition.Middle, defaultDockIndex = 1)]
        static UnityEditor.Toolbars.MainToolbarElement CreatePlay() => Element(() => new PurrPlayButton());

        // Unity keeps an element a package brings hidden until its user finds it in the toolbar's menu. This one is
        // shown once in a project; hidden after that, it stays hidden.
        [InitializeOnLoadMethod]
        static void ShowPlay()
        {
            if (Application.isBatchMode || PurrSettings.OnlyReads || PurrSettings.instance.playButtonShown) return;
            EditorApplication.update += Look;

            static void Look()
            {
                foreach (var window in Resources.FindObjectsOfTypeAll<EditorWindow>())
                {
                    if (window.GetType().Name != "MainToolbarWindow" || !window.TryGetOverlay(PurrPlayButton.Path, out var overlay)) continue;
                    overlay.displayed = true;
                    EditorApplication.update -= Look;
                    PurrSettings.instance.playButtonShown = true;
                    PurrSettings.instance.Save();
                    return;
                }
            }
        }

        static UnityEditor.Toolbars.MainToolbarElement Element(Func<VisualElement> make)
        {
            var assembly = typeof(UnityEditor.Toolbars.MainToolbarButton).Assembly;
            var type = assembly.GetType("UnityEditor.Toolbars.MainToolbarCustomElement") ?? assembly.GetType("UnityEditor.Toolbars.MainToolbarCustom");
            if (type == null) return null;
            const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            return (UnityEditor.Toolbars.MainToolbarElement)Activator.CreateInstance(type, any, null, new object[] { make }, null);
        }
#else
        static ScriptableObject toolbar;

        // The toolbar is an object of the editor's, made again as the layout changes
        static PurrToolbar()
        {
            EditorApplication.update += () =>
            {
                if (toolbar != null) return;
                var type = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.Toolbar");
                var found = type == null ? null : Resources.FindObjectsOfTypeAll(type);
                if (found == null || found.Length == 0) return;
                toolbar = (ScriptableObject)found[0];
                var root = type.GetField("m_Root", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(toolbar) as VisualElement;
                root?.Q("ToolbarZoneRightAlign")?.Add(Make());
                root?.Q("ToolbarZonePlayMode")?.Add(new PurrPlayButton());
            };
        }
#endif

        internal static VisualElement Make()
        {
            var row = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, flexShrink = 0, marginLeft = 4, marginRight = 4 } };
            var icon = new Image { image = AssetDatabase.LoadAssetAtPath<Texture2D>("Packages/dev.purrnet.cheetah/Editor/Icons/PurrRunner.png"), style = { width = 16, height = 16, marginRight = 3 } };
            var label = new Label { style = { marginRight = 3 } };
            icon.RegisterCallback<ClickEvent>(_ => Select());
            label.RegisterCallback<ClickEvent>(_ => Select());
            var host = Button("S", PurrStatusGUI.Host);
            var join = Button("C", PurrStatusGUI.Join);
            row.Add(icon);
            row.Add(label);
            row.Add(host);
            row.Add(join);
            Show(row, label, host, join);
            row.schedule.Execute(() => Show(row, label, host, join)).Every(250);
            return row;
        }

        static Button Button(string text, Action<PurrRunner> pressed)
        {
            return new Button(() => { if (PurrRunner.current != null) pressed(PurrRunner.current); })
            {
                text = text,
                style = { width = 20, marginLeft = 1, marginRight = 1, paddingLeft = 0, paddingRight = 0 },
            };
        }

        static void Select()
        {
            var runner = PurrRunner.current != null ? PurrRunner.current : UnityEngine.Object.FindAnyObjectByType<PurrRunner>(FindObjectsInactive.Include);
            if (runner == null) return;
            Selection.activeGameObject = runner.gameObject;
            EditorGUIUtility.PingObject(runner);
        }

        static void Show(VisualElement row, Label label, Button host, Button join)
        {
            var runner = Application.isPlaying ? PurrRunner.current : null;
            var on = runner != null && runner.running;
            // A match on PurrNet has its NetworkManager's buttons, in PurrNet's own toolbar
            var shown = !(on && runner.network != null);
            host.style.display = join.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
            var version = PurrToolchain.Version;
            label.text = on ? Short(runner) : "Cheetah" + (version == null ? "" : " " + version);
            row.tooltip = on ? PurrStatusGUI.Describe(runner) : "PurrNet Cheetah. Click to select the scene's runner.";
            var connecting = on && runner.state == PurrSessionState.Connecting;
            var hosting = on && PurrStatusGUI.Hosting(runner);
            var joined = on && PurrStatusGUI.Joined(runner);
            host.SetEnabled(on && PurrStatusGUI.CanHost(runner));
            join.SetEnabled(on && PurrStatusGUI.CanJoin(runner));
            Tint(host, hosting ? Color.green : on && runner.status.consensus == 1 ? Color.yellow : (Color?)null);
            Tint(join, joined ? Color.green : connecting ? Color.yellow : (Color?)null);
            host.tooltip = hosting ? "Stop hosting: the others leave, and you play on alone" : "Host: let others join this match";
            if (on && PurrStatusGUI.Alone(runner)) host.tooltip = join.tooltip = "This scene has no runner, so you're playing alone. Add one with GameObject > PurrNet Cheetah > Runner.";
            else join.tooltip = joined ? "Leave the match" : on ? runner.HasTestRoom ? "Join your test room. For a teammate's, enter its Join Code on the runner" : !PurrStatusGUI.HasSomewhere(runner) ? "Enter a Join Code on the runner to join a room" : $"Join the match at {runner.address}:{runner.port}" : "Join a match";
        }

        static string Short(PurrRunner runner)
        {
            var status = runner.status;
            if (runner.state == PurrSessionState.Connecting) return "Connecting…";
            if (runner.state == PurrSessionState.Offline) return "Offline";
            if (status.server == 0) return $"{status.pingMs} ms";
            return status.open == 1 ? "Hosting" : "Alone";
        }

        static void Tint(Button button, Color? color)
        {
            button.style.color = color.HasValue ? new StyleColor(color.Value) : new StyleColor(StyleKeyword.Null);
            button.style.unityFontStyleAndWeight = color.HasValue ? FontStyle.Bold : FontStyle.Normal;
        }
    }
}
