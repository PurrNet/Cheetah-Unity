// Unity's FixedJoint2D for an object whose body is a PurrRigidbody2D: its fields, saved as Unity saves them, and its
// members (PurrJoint2D.cs). notes/unity/purr-joints.md.

#if PURR_UNITY_PHYSICS2D
using UnityEngine;

namespace PurrNet.Simulation
{
    [AddComponentMenu("PurrNet Simulation/Purr Fixed Joint 2D")]
    public sealed class PurrFixedJoint2D : PurrAnchoredJoint2D
    {
        [SerializeField] float m_DampingRatio;
        [SerializeField] float m_Frequency;

        public float dampingRatio { get => m_DampingRatio; set => Set(ref m_DampingRatio, value, "dampingRatio"); }
        public float frequency { get => m_Frequency; set => Set(ref m_Frequency, value, "frequency"); }

        // The angle between the two bodies as the joint was made, which the match alone knows: plain C# reads zero
        public float referenceAngle => 0f;
    }
}
#endif
