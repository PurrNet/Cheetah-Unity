using UnityEngine;

namespace PurrNet.Simulation.Unity
{
    // Keeps this GameObject's Rigidbody and colliders, and those of every object under it, Unity's own physics: purr
    // unity leaves them out of the simulation, and the runner leaves them to Unity (notes/unity.md, "Unity's own
    // Rigidbody and colliders"). Without it every Rigidbody and collider in a prefab or scene the game has is the
    // simulation's: stepped by the match, the same on every machine, rolled back and predicted. For what only this
    // machine shows, which no other has to agree on: a ragdoll after death, debris, cloth. The runner steps Unity's
    // own physics while one is enabled (PurrRunner.Physics.cs), and not otherwise. A Rigidbody plain code makes, on a
    // prefab the match never spawns, needs one too, on its prefab.
    //
    // purr finds it by its script's GUID (this file's .meta: PURR_UNITY_ONLY_PHYSICS_GUID in compiler/cli/unity_assets.h).
    [DisallowMultipleComponent]
    [AddComponentMenu("PurrNet Simulation/Unity Only Physics")]
    public sealed class UnityOnlyPhysics : MonoBehaviour
    {
        // How many are enabled: what has Unity's own physics stepped while a game runs
        internal static int Enabled;

        void OnEnable() => Enabled++;

        void OnDisable() => Enabled--;
    }
}
