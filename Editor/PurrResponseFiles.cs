using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
#if UNITY_6000_4_OR_NEWER
using Id = UnityEngine.EntityId;
#else
using Id = System.Int32;
#endif

namespace PurrNet.Cheetah.Editor
{
    // Unity reserves .rsp for compilation but shows a DefaultAsset. Replacing the importer rewrites
    // metadata and requests another compile. Mark the existing asset in the Project window instead.
    static class PurrResponseFiles
    {
        const string Explanation = "Cheetah uses this C# language version for generic attributes such as [On<T>].";
        static readonly Dictionary<Id, string> options = new Dictionary<Id, string>();
        static readonly GUIContent badge = new GUIContent("C#", "C# compiler options (csc.rsp)\n" + Explanation);
        static GUIStyle style;

        internal static void Show(string[] assemblyFolders)
        {
            foreach (var folder in assemblyFolders)
            {
                var path = Path.GetRelativePath(PurrSettings.ProjectFolder, folder).Replace('\\', '/') + "/csc.rsp";
                if (!path.StartsWith("Assets/", System.StringComparison.Ordinal)) continue;
                var file = AssetDatabase.LoadAssetAtPath<DefaultAsset>(path);
                if (file == null) continue;
                var option = LanguageVersion(path);
                if (option != null) options[IdOf(file)] = option;
            }
            if (options.Count == 0) return;
#if UNITY_6000_4_OR_NEWER
            EditorApplication.projectWindowItemByEntityIdOnGUI += Draw;
#else
            EditorApplication.projectWindowItemInstanceOnGUI += Draw;
#endif
            UnityEditor.Editor.finishedDefaultHeaderGUI += Header;
        }

        internal static string LanguageVersion(string path)
        {
            try
            {
                var option = File.ReadAllText(path).Trim();
                return option == "-langversion:preview" || option == "-langversion:11" ? option : null;
            }
            catch (IOException) { return null; }
            catch (System.UnauthorizedAccessException) { return null; }
        }

        static Id IdOf(DefaultAsset file)
        {
#if UNITY_6000_4_OR_NEWER
            return file.GetEntityId();
#else
            return file.GetInstanceID();
#endif
        }

        static void Header(UnityEditor.Editor editor)
        {
            if (editor.target is DefaultAsset file && options.TryGetValue(IdOf(file), out var option))
            {
                EditorGUILayout.LabelField("C# compiler options", option);
                EditorGUILayout.HelpBox(Explanation, MessageType.None);
            }
        }

        internal static Rect IconRect(Rect item)
        {
            // List rows start with a small icon. Grid tiles have their name below the square.
            var size = item.height <= 20 ? Mathf.Min(item.height, 16) : Mathf.Min(item.width, item.height - 14);
            return new Rect(item.height <= 20 ? item.x : item.center.x - size / 2, item.y, size, size);
        }

        static void Draw(Id id, Rect item)
        {
            if (!options.ContainsKey(id) || Event.current.type != EventType.Repaint) return;
            var icon = IconRect(item);
            style ??= new GUIStyle(EditorStyles.miniBoldLabel)
            {
                alignment = TextAnchor.MiddleCenter, padding = new RectOffset(), fixedHeight = 0,
                normal = { textColor = new Color(0.1f, 0.12f, 0.15f) }
            };
            style.fontSize = Mathf.Clamp(Mathf.RoundToInt(icon.width * 0.55f), 9, 32);
            EditorGUI.DrawRect(icon, new Color32(255, 154, 13, 255));
            GUI.Label(icon, badge, style);
        }
    }
}
