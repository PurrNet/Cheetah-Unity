// PurrAnimator in the Inspector, as Unity shows its own Animator: Controller, Avatar and Apply Root Motion, by Unity's
// labels. It is here, beside the component, because the package's editor assembly doesn't read this one
// (notes/unity/purr-animator.md).

#if UNITY_EDITOR && PURR_UNITY_ANIMATION
using UnityEditor;
using UnityEngine;

namespace PurrNet.Simulation
{
    [CustomEditor(typeof(PurrAnimator)), CanEditMultipleObjects]
    sealed class PurrAnimatorInspector : Editor
    {
        static readonly GUIContent Controller = new GUIContent("Controller", "The AnimatorController (or an Animator Override Controller) the match plays: its states, transitions, parameters, layers and clips, the same on every machine.");
        static readonly GUIContent Avatar = new GUIContent("Avatar", "The model's Avatar: the controller's clips are sampled on its model as the game is built, and its bones show the match's pose.");
        static readonly GUIContent ApplyRootMotion = new GUIContent("Apply Root Motion", "The match moves the object by its clips' root motion.");

        SerializedProperty controller, avatar, applyRootMotion;

        void OnEnable()
        {
            controller = serializedObject.FindProperty("m_Controller");
            avatar = serializedObject.FindProperty("m_Avatar");
            applyRootMotion = serializedObject.FindProperty("m_ApplyRootMotion");
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EditorGUILayout.PropertyField(controller, Controller);
            EditorGUILayout.PropertyField(avatar, Avatar);
            EditorGUILayout.PropertyField(applyRootMotion, ApplyRootMotion);
            serializedObject.ApplyModifiedProperties();
        }
    }
}
#endif
