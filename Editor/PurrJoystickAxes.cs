using System;
using System.Collections.Generic;
using PurrNet.Simulation.Unity;
using UnityEditor;
using UnityEngine;

namespace PurrNet.Simulation.Editor
{
    // "Add Joystick Axes to the Input Manager" (Tools > PurrNet Simulation, and a button in Project Settings > PurrNet
    // Simulation while the last build warned). With Unity's Input Manager alone, Unity gives a game a joystick's axis
    // only under a name ProjectSettings/InputManager.asset has, so the runner reads a pad's sticks, triggers and d-pad
    // by entries of its own (PurrInputReader.JoystickAxisNames), and as 0 where the file lacks them. The package never
    // changes the file by itself: it is the project's, under its version control. The build warns where the game's
    // code reads a stick and the file lacks them (compiler/cli/unity_input.inc, axis_stick_warning), naming this. It
    // adds only what is missing, through Unity's own serialization of the file (so whatever the project's
    // serialization mode), and says in the Console what it added; asked again, it adds nothing. notes/unity.md, A
    // pad with the Input Manager alone.
    public static class PurrJoystickAxes
    {
        internal const string MenuPath = "Tools/PurrNet Simulation/Add Joystick Axes to the Input Manager";
        const string AssetPath = "ProjectSettings/InputManager.asset";

        // The sticks' dead zone, the Input System's own default for a stick (InputSettings.defaultDeadzoneMin), so
        // the pad reads alike with either; the triggers and the d-pad rest at 0 and have none. Provisional: a stick
        // resting a little off 0 would otherwise send a new number every tick.
        const float StickDeadZone = 0.125f;

        /// <summary>The runner's entries that ProjectSettings/InputManager.asset lacks, in their order.</summary>
        public static List<string> Missing()
        {
            var manager = Manager();
            var axes = manager?.FindProperty("m_Axes");
            return axes != null && axes.isArray ? Missing(axes) : new List<string>(PurrInputReader.JoystickAxisNames);
        }

        /// <summary>
        /// Adds what Missing finds to ProjectSettings/InputManager.asset, saves it, and says in the Console what it
        /// added. Returns how many entries it added.
        /// </summary>
        public static int Add()
        {
            var manager = Manager();
            var axes = manager?.FindProperty("m_Axes");
            if (axes == null || !axes.isArray)
            {
                Debug.LogWarning($"Purr: nothing was added: the project has no {AssetPath} whose entries Unity reads. Open Project Settings > Input Manager once, and ask again");
                return 0;
            }
            var asset = manager.targetObject;
            var missing = Missing(axes);
            var needless = PurrInputReader.ReadsPadItself
                ? " (this project reads input with the Input System package, which reads the pad without them)"
                : "";
            if (missing.Count == 0)
            {
                Debug.Log($"Purr: nothing is missing: {AssetPath} has the {PurrInputReader.JoystickAxisNames.Length} entries the simulation reads a pad's sticks, triggers and d-pad by{needless}", asset);
                return 0;
            }
            var said = new List<string>();
            foreach (var name in missing)
            {
                var i = Array.IndexOf(PurrInputReader.JoystickAxisNames, name);
                axes.arraySize++;
                Set(axes.GetArrayElementAtIndex(axes.arraySize - 1), i);
                said.Add($"\"{name}\" ({PurrInputReader.JoystickAxisParts[i]})");
            }
            manager.ApplyModifiedProperties();
            AssetDatabase.SaveAssets();
            Debug.Log($"Purr: added to {AssetPath}: {string.Join(", ", said)}. The simulation reads a pad's sticks, triggers and d-pad by them where the project reads input with the Input Manager alone{needless}; the project's own entries are as they were", asset);
            PurrBuild.Changed(); // The build reads the file again, and its warning goes
            return missing.Count;
        }

        // Whether a message of the build's is its warning of a stick read with the runner's entries missing
        internal static bool Answers(string message)
        {
            return message.Contains("Add Joystick Axes to the Input Manager");
        }

        [MenuItem(MenuPath)]
        static void AddFromMenu()
        {
            Add();
        }

        static SerializedObject Manager()
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath(AssetPath);
            return assets.Length > 0 && assets[0] != null ? new SerializedObject(assets[0]) : null;
        }

        static List<string> Missing(SerializedProperty axes)
        {
            var missing = new List<string>(PurrInputReader.JoystickAxisNames);
            for (var i = 0; i < axes.arraySize && missing.Count > 0; i++)
            {
                var name = axes.GetArrayElementAtIndex(i).FindPropertyRelative("m_Name");
                if (name != null) missing.Remove(name.stringValue);
            }
            return missing;
        }

        // Every field of an entry: one made by growing the array starts as a copy of the last
        static void Set(SerializedProperty entry, int i)
        {
            Text(entry, "m_Name", PurrInputReader.JoystickAxisNames[i]);
            Text(entry, "descriptiveName", $"PurrNet Simulation reads {PurrInputReader.JoystickAxisParts[i]} by it");
            Text(entry, "descriptiveNegativeName", "");
            Text(entry, "negativeButton", "");
            Text(entry, "positiveButton", "");
            Text(entry, "altNegativeButton", "");
            Text(entry, "altPositiveButton", "");
            Number(entry, "gravity", 0f);
            Number(entry, "dead", i < 4 ? StickDeadZone : 0f);
            Number(entry, "sensitivity", 1f);
            Whole(entry, "snap", 0);
            Whole(entry, "invert", 0);
            Whole(entry, "type", 2); // Joystick Axis
            Whole(entry, "axis", PurrInputReader.JoystickAxisNumbers[i]);
            Whole(entry, "joyNum", 0); // Get Motion from all Joysticks: the player's one pad
        }

        static SerializedProperty Field(SerializedProperty entry, string name)
        {
            var field = entry.FindPropertyRelative(name);
            if (field == null) throw new InvalidOperationException($"{AssetPath}'s entries have no {name} in this Unity: nothing was saved");
            return field;
        }

        static void Text(SerializedProperty entry, string name, string value)
        {
            Field(entry, name).stringValue = value;
        }

        static void Number(SerializedProperty entry, string name, float value)
        {
            Field(entry, name).floatValue = value;
        }

        // An int, an enum or a flag, as this Unity serializes the field
        static void Whole(SerializedProperty entry, string name, int value)
        {
            var field = Field(entry, name);
            if (field.propertyType == SerializedPropertyType.Boolean) field.boolValue = value != 0;
            else field.intValue = value;
        }
    }
}
