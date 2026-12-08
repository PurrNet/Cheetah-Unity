// Unity's WheelJoint2D for an object whose body is a PurrRigidbody2D: its fields, saved as Unity saves them, and its
// members (PurrJoint2D.cs). notes/unity/purr-joints.md.

#if PURR_UNITY_PHYSICS2D
using UnityEngine;

namespace PurrNet.Simulation
{
    [AddComponentMenu("PurrNet Simulation/Purr Wheel Joint 2D")]
    public sealed class PurrWheelJoint2D : PurrAnchoredJoint2D
    {
        [SerializeField] Suspension m_Suspension = new Suspension { m_DampingRatio = 0.7f, m_Frequency = 2f, m_Angle = 90f };
        [SerializeField] bool m_UseMotor;
        [SerializeField] Motor m_Motor = new Motor { m_MaximumMotorForce = 10000f };

        public JointSuspension2D suspension { get => Of(m_Suspension); set => Set(ref m_Suspension, Of(value), "suspension"); }
        public bool useMotor { get => m_UseMotor; set => Set(ref m_UseMotor, value, "useMotor"); }
        public JointMotor2D motor { get => Of(m_Motor); set => Set(ref m_Motor, Of(value), "motor"); }

        // How the wheel is along its suspension and turns, which the match alone knows: plain C# reads zero
        public float jointTranslation => 0f;
        public float jointLinearSpeed => 0f;
        public float jointSpeed => 0f;
        public float jointAngle => 0f;
        public float GetMotorTorque(float timeStep) => 0f;
    }
}
#endif
