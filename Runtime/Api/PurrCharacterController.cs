// The simulation's character controller on a GameObject: what Unity's CharacterController is to Unity's physics, for
// the match's. An object with one is an entity whose capsule mover runs inside the simulation's Box3D physics
// (compiler/cli/unity_physics.inc, physics_controller_write), with no PhysX collider on Unity's side and a Rewind
// toggle for lag-compensated PurrPhysics.Rewind queries.
//
// purr finds it by its script's GUID (this file's .meta: PURR_CHARACTER_CONTROLLER_GUID in compiler/cli/unity_assets.h),
// and reads its fields by the names Unity's CharacterController saves its own under.

#if PURR_UNITY_PHYSICS
using System.ComponentModel;
using UnityEngine;

namespace PurrNet.Simulation
{
    [DisallowMultipleComponent]
    [AddComponentMenu("PurrNet Simulation/Purr Character Controller")]
    public sealed class PurrCharacterController : MonoBehaviour
    {
        [SerializeField] float m_SlopeLimit = 45f;
        [SerializeField] float m_StepOffset = 0.3f;
        [SerializeField] float m_SkinWidth = 0.08f;
        [SerializeField] float m_MinMoveDistance = 0.001f;
        [SerializeField] Vector3 m_Center;
        [SerializeField] float m_Radius = 0.5f;
        [SerializeField] float m_Height = 2f;
        [SerializeField] bool m_DetectCollisions = true;
        [Tooltip("Keep this character's collider history for lag-compensated PurrPhysics.Rewind queries (requires [assembly: Settings(maxRewind = ...)]).")]
        [SerializeField] bool m_Rewind;

        void OnValidate()
        {
            m_SlopeLimit = Mathf.Clamp(m_SlopeLimit, 0f, 90f);
            m_StepOffset = Mathf.Max(0f, m_StepOffset);
            m_SkinWidth = Mathf.Max(0.0001f, m_SkinWidth);
            m_MinMoveDistance = Mathf.Max(0f, m_MinMoveDistance);
            m_Radius = Mathf.Max(0f, m_Radius);
            m_Height = Mathf.Max(0f, m_Height);
        }

        bool Shown(out IdentityBody body)
        {
            body = default;
            var host = IdentityHost.Current;
            return host != null && host.Body(this, out body);
        }

        bool Kept(string member, bool call = true) => PurrKept.Kept(this, "PurrCharacterController", member, call);
        void Set<T>(ref T field, T value, string member) => PurrKept.Set(this, "PurrCharacterController", member, ref field, value);

        public float slopeLimit { get => m_SlopeLimit; set => Set(ref m_SlopeLimit, value, "slopeLimit"); }
        public float stepOffset { get => m_StepOffset; set => Set(ref m_StepOffset, value, "stepOffset"); }
        public float skinWidth { get => m_SkinWidth; set => Set(ref m_SkinWidth, value, "skinWidth"); }
        public float minMoveDistance { get => m_MinMoveDistance; set => Set(ref m_MinMoveDistance, value, "minMoveDistance"); }
        public Vector3 center { get => m_Center; set => Set(ref m_Center, value, "center"); }
        public float radius { get => m_Radius; set => Set(ref m_Radius, value, "radius"); }
        public float height { get => m_Height; set => Set(ref m_Height, value, "height"); }
        public bool detectCollisions { get => m_DetectCollisions; set => Set(ref m_DetectCollisions, value, "detectCollisions"); }
        public bool rewind { get => Shown(out var b) ? b.Rewind : m_Rewind; set => Set(ref m_Rewind, value, "rewind"); }

        public Vector3 velocity => Shown(out var b) ? b.Velocity : default;
        public bool isGrounded => false;
        public CollisionFlags collisionFlags => CollisionFlags.None;

        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool enableOverlapRecovery { get => true; set => Kept("enableOverlapRecovery", false); }

        public CollisionFlags Move(Vector3 motion) { Kept("Move"); return CollisionFlags.None; }
        public bool SimpleMove(Vector3 speed) { Kept("SimpleMove"); return false; }
    }
}
#endif
