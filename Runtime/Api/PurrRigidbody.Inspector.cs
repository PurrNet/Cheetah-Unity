// PurrRigidbody in the Inspector, as Unity shows its own Rigidbody: the fields by Unity's labels, the center of mass
// under Automatic Center Of Mass where that is off, and Constraints as a box for each axis (the field is one number of
// bits, which Unity's own popup can only set one of). It is here, beside the component, because the package's editor
// assembly doesn't read this one (notes/unity/purr-rigidbody.md).

#if UNITY_EDITOR && PURR_UNITY_PHYSICS
using UnityEditor;
using UnityEngine;

namespace PurrNet.Simulation
{
    [CustomEditor(typeof(PurrRigidbody)), CanEditMultipleObjects]
    sealed class PurrRigidbodyInspector : Editor
    {
        static readonly GUIContent AutomaticCenterOfMass = new GUIContent("Automatic Center Of Mass", "The center of mass is worked out from the object's colliders. Off, it is where Center Of Mass says, in the object's own space.");
        static readonly GUIContent Constraints = new GUIContent("Constraints", "What the simulation's physics never moves the body along, and never turns it about.");
        static readonly GUIContent Rewind = new GUIContent("Rewind", "Keep this body's collider history for lag-compensated PurrPhysics.Rewind queries (requires [assembly: Settings(maxRewind = ...)]).");
        static readonly GUIContent FreezePosition = new GUIContent("Freeze Position");
        static readonly GUIContent FreezeRotation = new GUIContent("Freeze Rotation");
        static readonly string[] Axes = { "X", "Y", "Z" };
        static bool constraintsOpen;

        SerializedProperty mass, linearDamping, angularDamping, implicitCom, centerOfMass, useGravity, isKinematic, collisionDetection, constraints, rewind;

        void OnEnable()
        {
            mass = serializedObject.FindProperty("m_Mass");
            linearDamping = serializedObject.FindProperty("m_LinearDamping");
            angularDamping = serializedObject.FindProperty("m_AngularDamping");
            implicitCom = serializedObject.FindProperty("m_ImplicitCom");
            centerOfMass = serializedObject.FindProperty("m_CenterOfMass");
            useGravity = serializedObject.FindProperty("m_UseGravity");
            isKinematic = serializedObject.FindProperty("m_IsKinematic");
            collisionDetection = serializedObject.FindProperty("m_CollisionDetection");
            constraints = serializedObject.FindProperty("m_Constraints");
            rewind = serializedObject.FindProperty("m_Rewind");
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EditorGUILayout.PropertyField(mass);
            EditorGUILayout.PropertyField(linearDamping);
            EditorGUILayout.PropertyField(angularDamping);
            EditorGUILayout.PropertyField(implicitCom, AutomaticCenterOfMass);
            if (!implicitCom.boolValue || implicitCom.hasMultipleDifferentValues)
            {
                EditorGUI.indentLevel++;
                EditorGUILayout.PropertyField(centerOfMass);
                EditorGUI.indentLevel--;
            }
            EditorGUILayout.PropertyField(useGravity);
            EditorGUILayout.PropertyField(isKinematic);
            EditorGUILayout.PropertyField(collisionDetection);
            constraintsOpen = EditorGUILayout.Foldout(constraintsOpen, Constraints, true);
            if (constraintsOpen)
            {
                EditorGUI.indentLevel++;
                Axis(FreezePosition, (int)RigidbodyConstraints.FreezePositionX);
                Axis(FreezeRotation, (int)RigidbodyConstraints.FreezeRotationX);
                EditorGUI.indentLevel--;
            }
            EditorGUILayout.PropertyField(rewind, Rewind);
            serializedObject.ApplyModifiedProperties();
        }

        // A row of three boxes, X Y Z, for the three bits from `first` up
        void Axis(GUIContent label, int first)
        {
            var row = EditorGUI.PrefixLabel(EditorGUILayout.GetControlRect(), label);
            var indent = EditorGUI.indentLevel;
            EditorGUI.indentLevel = 0;
            for (var i = 0; i < 3; i++)
            {
                var bit = first << i;
                var bits = constraints.intValue;
                EditorGUI.BeginChangeCheck();
                EditorGUI.showMixedValue = constraints.hasMultipleDifferentValues;
                var frozen = EditorGUI.ToggleLeft(new Rect(row.x + i * 32, row.y, 30, row.height), Axes[i], (bits & bit) != 0);
                EditorGUI.showMixedValue = false;
                if (EditorGUI.EndChangeCheck()) constraints.intValue = frozen ? bits | bit : bits & ~bit;
            }
            EditorGUI.indentLevel = indent;
        }
    }
}
#endif
