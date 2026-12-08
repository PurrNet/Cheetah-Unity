// The simulation's 2D joints on a GameObject: what Unity's Joint2D and its kinds are to Unity's 2D physics, for the
// match's. Unity's own Joint2D requires Unity's Rigidbody2D on its object, which an object whose body is a
// PurrRigidbody2D hasn't, so each kind has a twin, named Purr before Unity's name (the owner's, 2026-12-08):
// PurrHingeJoint2D, PurrFixedJoint2D, PurrDistanceJoint2D, PurrSpringJoint2D, PurrSliderJoint2D, PurrWheelJoint2D,
// PurrFrictionJoint2D, each in a file of its own beside this one. A twin has Unity's fields, saved under the names
// Unity saves its own (m_ConnectedRigidBody, m_Motor.m_MotorSpeed...), so purr unity bakes one as it bakes Unity's
// (compiler/cli/unity_joints2d.inc, found by its script's GUID: unity_assets.h), and Unity's members.
//
// The simulation's code reaches no 2D joint yet, Unity's or these: they are set in the Inspector. In plain C# a member
// reads what the Inspector has, and what the match alone knows (a hinge's angle, a joint's reaction) reads zero; a
// write while the match has the object is left undone and said once (PurrKept). notes/unity/purr-joints.md.

#if PURR_UNITY_PHYSICS2D
using System;
using UnityEngine;

namespace PurrNet.Simulation
{
    [RequireComponent(typeof(PurrRigidbody2D))]
    public abstract class PurrJoint2D : MonoBehaviour
    {
        [SerializeField] bool m_EnableCollision;
        [SerializeField] PurrRigidbody2D m_ConnectedRigidBody;
        [SerializeField] float m_BreakForce = float.PositiveInfinity;
        [SerializeField] float m_BreakTorque = float.PositiveInfinity;
        [SerializeField] JointBreakAction2D m_BreakAction = JointBreakAction2D.Destroy;

        // Unity's values of a 2D joint as Unity saves them in its own joints
        [Serializable] protected struct Motor { public float m_MotorSpeed, m_MaximumMotorForce; }
        [Serializable] protected struct AngleLimits { public float m_LowerAngle, m_UpperAngle; }
        [Serializable] protected struct TranslationLimits { public float m_LowerTranslation, m_UpperTranslation; }
        [Serializable] protected struct Suspension { public float m_DampingRatio, m_Frequency, m_Angle; }

        protected static JointMotor2D Of(Motor m) => new JointMotor2D { motorSpeed = m.m_MotorSpeed, maxMotorTorque = m.m_MaximumMotorForce };
        protected static Motor Of(JointMotor2D m) => new Motor { m_MotorSpeed = m.motorSpeed, m_MaximumMotorForce = m.maxMotorTorque };
        protected static JointAngleLimits2D Of(AngleLimits l) => new JointAngleLimits2D { min = l.m_LowerAngle, max = l.m_UpperAngle };
        protected static AngleLimits Of(JointAngleLimits2D l) => new AngleLimits { m_LowerAngle = l.min, m_UpperAngle = l.max };
        protected static JointTranslationLimits2D Of(TranslationLimits l) => new JointTranslationLimits2D { min = l.m_LowerTranslation, max = l.m_UpperTranslation };
        protected static TranslationLimits Of(JointTranslationLimits2D l) => new TranslationLimits { m_LowerTranslation = l.min, m_UpperTranslation = l.max };
        protected static JointSuspension2D Of(Suspension s) => new JointSuspension2D { dampingRatio = s.m_DampingRatio, frequency = s.m_Frequency, angle = s.m_Angle };
        protected static Suspension Of(JointSuspension2D s) => new Suspension { m_DampingRatio = s.dampingRatio, m_Frequency = s.frequency, m_Angle = s.angle };

        // Here so that the Inspector shows the tick Unity's joints have, which purr unity reads: a joint unticked isn't
        // baked
        protected virtual void OnEnable() { }

        // A field set from plain C#, unless the match has the object: then left, and said once (PurrKept)
        protected void Set<T>(ref T field, T value, string member) => PurrKept.Set(this, GetType().Name, member, ref field, value);

        public PurrRigidbody2D attachedRigidbody => GetComponent<PurrRigidbody2D>();
        public PurrRigidbody2D connectedBody { get => m_ConnectedRigidBody; set => Set(ref m_ConnectedRigidBody, value, "connectedBody"); }
        public bool enableCollision { get => m_EnableCollision; set => Set(ref m_EnableCollision, value, "enableCollision"); }
        public float breakForce { get => m_BreakForce; set => Set(ref m_BreakForce, value, "breakForce"); }
        public float breakTorque { get => m_BreakTorque; set => Set(ref m_BreakTorque, value, "breakTorque"); }
        public JointBreakAction2D breakAction { get => m_BreakAction; set => Set(ref m_BreakAction, value, "breakAction"); }

        // What the joint holds its bodies with, which the match alone knows: plain C# reads zero
        public Vector2 reactionForce => default;
        public float reactionTorque => 0f;
        public Vector2 GetReactionForce(float timeStep) => default;
        public float GetReactionTorque(float timeStep) => 0f;
    }

    // ...and Unity's AnchoredJoint2D, which every kind the simulation has is
    public abstract class PurrAnchoredJoint2D : PurrJoint2D
    {
        [SerializeField] bool m_AutoConfigureConnectedAnchor = true;
        [SerializeField] Vector2 m_Anchor;
        [SerializeField] Vector2 m_ConnectedAnchor;

        public Vector2 anchor { get => m_Anchor; set => Set(ref m_Anchor, value, "anchor"); }
        public Vector2 connectedAnchor { get => m_ConnectedAnchor; set => Set(ref m_ConnectedAnchor, value, "connectedAnchor"); }
        public bool autoConfigureConnectedAnchor { get => m_AutoConfigureConnectedAnchor; set => Set(ref m_AutoConfigureConnectedAnchor, value, "autoConfigureConnectedAnchor"); }
    }
}
#endif
