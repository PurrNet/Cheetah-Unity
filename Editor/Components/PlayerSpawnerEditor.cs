using PurrNet.Cheetah.Unity;
using UnityEditor;
using UnityEngine;

namespace PurrNet.Cheetah.Editor
{
    // A spawn point is most often an empty object, and the match only knows of objects that are entities: one put in the
    // list becomes one, as part of the same undo step.
    [CustomEditor(typeof(PlayerSpawner)), CanEditMultipleObjects]
    sealed class PlayerSpawnerEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            EditorGUI.BeginChangeCheck();
            DrawDefaultInspector();
            if (!EditorGUI.EndChangeCheck()) return;
            foreach (var each in targets) AddEntities((PlayerSpawner)each);
        }

        internal static void AddEntities(PlayerSpawner spawner)
        {
            foreach (var point in spawner.spawnPoints)
                if (point != null && !EditorUtility.IsPersistent(point) && !point.TryGetComponent(out PurrEntity _) && !point.TryGetComponent(out SimulatedIdentity _))
                    Undo.AddComponent<PurrEntity>(point.gameObject);
        }
    }
}
