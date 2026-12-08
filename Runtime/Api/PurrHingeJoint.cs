// Unity's HingeJoint for an object whose body is a PurrRigidbody: its fields, saved as Unity saves them, and its
// members (PurrJoint.cs). notes/unity/purr-joints.md.

#if PURR_UNITY_PHYSICS
using System.ComponentModel;
using UnityEngine;

namespace PurrNet.Simulation
{
    [AddComponentMenu("PurrNet Simulation/Purr Hinge Joint")]
    public sealed class PurrHingeJoint : PurrJoint
    {
        [SerializeField] bool m_UseSpring;
        [SerializeField] Spring m_Spring;
        [SerializeField] bool m_UseMotor;
        [SerializeField] Motor m_Motor;
        [SerializeField] bool m_UseLimits;
        [SerializeField] bool m_ExtendedLimits;
        [SerializeField] bool m_UseAcceleration;
        [SerializeField] Limits m_Limits = new Limits { bounceMinVelocity = 0.2f };

        public bool useSpring { get => m_UseSpring; set => Set(ref m_UseSpring, value, "useSpring"); }
        public JointSpring spring { get => Of(m_Spring); set => Set(ref m_Spring, Of(value), "spring"); }
        public bool useMotor { get => m_UseMotor; set => Set(ref m_UseMotor, value, "useMotor"); }
        public JointMotor motor { get => Of(m_Motor); set => Set(ref m_Motor, Of(value), "motor"); }
        public bool useLimits { get => m_UseLimits; set => Set(ref m_UseLimits, value, "useLimits"); }
        public JointLimits limits { get => Of(m_Limits); set => Set(ref m_Limits, Of(value), "limits"); }
        public bool useAcceleration { get => m_UseAcceleration; set => Set(ref m_UseAcceleration, value, "useAcceleration"); }

        // How far the hinge is turned and how fast it turns, which the match alone knows: simulated code reads them,
        // plain C# zero
        public float angle => 0f;
        public float velocity => 0f;

        // PhysX's, which the simulation's hinge has nothing for (PCS0533 where it is simulated)
        [EditorBrowsable(EditorBrowsableState.Never)] public bool extendedLimits { get => m_ExtendedLimits; set => Set(ref m_ExtendedLimits, value, "extendedLimits"); }
    }
}
#endif
