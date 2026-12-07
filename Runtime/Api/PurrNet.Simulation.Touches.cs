// What the physics sends a simulated class, in Unity's words: a touch starts (Touched) and ends (Parted), two bodies
// meet fast (Hit), a joint breaks (JointBroke), and 2D's under Unity's suffix (Touched2D, Parted2D, Hit2D). Each is a
// physics package's event (Box3D's Touched, Parted, Hit and JointBroke, Box2D's Touched, Parted and Hit), which the
// simulation hears for it and whose members it reads in the package's words (compiler/csharp/Lowering/Lowerer.Touches.cs);
// the package's own C# of those events isn't written (compiler/src/csharp_data.c). What was touched is a GameObject and
// its collider a Collider, as code names any other object: in simulated code each is an entity. Compiled where the
// project has Unity's physics module, and 2D's where it has the 2D one. notes/csharp/touches.md.

#if PURR_UNITY_PHYSICS || PURR_UNITY_PHYSICS2D
using UnityEngine;
#endif

namespace PurrNet.Simulation
{
#if PURR_UNITY_PHYSICS
    /// <summary>
    /// One of this object's colliders started touching another's, came into a trigger, or had another come into its
    /// trigger: Unity's <c>OnCollisionEnter</c> and <c>OnTriggerEnter</c> as one event, <c>trigger</c> saying which. Sent
    /// to each of the two objects, once for each pair of their colliders, in the tick whose physics step found it.
    /// </summary>
    public struct Touched : IEvent
    {
        /// <summary>The object touched: the other body's.</summary>
        public GameObject other;

        /// <summary>The other's collider that touched: Unity's <c>collision.collider</c>.</summary>
        public Collider collider;

        /// <summary>This object's collider that touched: Unity's <c>collision.thisCollider</c>.</summary>
        public Collider thisCollider;

        /// <summary>One of the two colliders is a trigger, and the other came into it.</summary>
        public bool trigger;

        /// <summary>The other's velocity less this one's, as the tick began. Worked out only where a handler reads it.</summary>
        public Vector3 relativeVelocity;

        /// <summary>Where the two colliders touch, as the step left them. Worked out only where a handler reads it.</summary>
        public ContactPoint[] contacts;
    }

    /// <summary>
    /// A simulated class that has it hears Touched in its <c>On(Touched e)</c>.
    /// </summary>
    public interface IOnTouched : IOn<Touched> { }

    /// <summary>
    /// Two colliders that touched stopped touching, or one left a trigger: Unity's <c>OnCollisionExit</c> and
    /// <c>OnTriggerExit</c> as one event. <c>other</c> is no object where the other was destroyed while they touched.
    /// </summary>
    public struct Parted : IEvent
    {
        /// <summary>The object that was touched: the other body's.</summary>
        public GameObject other;

        /// <summary>The other's collider that touched: Unity's <c>collision.collider</c>.</summary>
        public Collider collider;

        /// <summary>This object's collider that touched: Unity's <c>collision.thisCollider</c>.</summary>
        public Collider thisCollider;

        /// <summary>One of the two colliders is a trigger, and the other left it.</summary>
        public bool trigger;
    }

    /// <summary>
    /// A simulated class that has it hears Parted in its <c>On(Parted e)</c>.
    /// </summary>
    public interface IOnParted : IOn<Parted> { }

    /// <summary>
    /// Two bodies met faster than the physics' hit speed: sent to each, once a step for each pair of their colliders,
    /// while they go on meeting that fast.
    /// </summary>
    public struct Hit : IEvent
    {
        /// <summary>The object hit: the other body's.</summary>
        public GameObject other;

        /// <summary>Where they met.</summary>
        public Vector3 point;

        /// <summary>The way this object was pushed there: from the other towards it.</summary>
        public Vector3 normal;

        /// <summary>How fast they closed on each other there, along the normal, in meters a second.</summary>
        public float speed;
    }

    /// <summary>
    /// A simulated class that has it hears Hit in its <c>On(Hit e)</c>.
    /// </summary>
    public interface IOnHit : IOn<Hit> { }

    /// <summary>
    /// A joint holding this object's body broke, its Break Force or Break Torque passed: Unity's <c>OnJointBreak</c>.
    /// Sent in the tick it broke, while the joint is still there.
    /// </summary>
    public struct JointBroke : IEvent
    {
        /// <summary>The joint that broke.</summary>
        public Joint joint;

        /// <summary>The object it joined this one to.</summary>
        public GameObject other;

        /// <summary>What it held this body by over the step it broke in, in world space, in newtons.</summary>
        public Vector3 force;

        /// <summary>...and the torque about its anchor, in newton meters.</summary>
        public Vector3 torque;
    }

    /// <summary>
    /// A simulated class that has it hears JointBroke in its <c>On(JointBroke e)</c>.
    /// </summary>
    public interface IOnJointBroke : IOn<JointBroke> { }
#endif

#if PURR_UNITY_PHYSICS2D
    /// <summary>
    /// One of this object's 2D colliders started touching another's, came into a trigger, or had another come into its
    /// trigger: Unity's <c>OnCollisionEnter2D</c> and <c>OnTriggerEnter2D</c> as one event, <c>trigger</c> saying which.
    /// Sent to each of the two objects, once for each pair of their colliders, in the tick whose physics step found it.
    /// </summary>
    public struct Touched2D : IEvent
    {
        /// <summary>The object touched: the other body's.</summary>
        public GameObject other;

        /// <summary>The other's collider that touched: Unity's <c>collision.collider</c>.</summary>
        public Collider2D collider;

        /// <summary>
        /// This object's collider that touched: what Unity's Collision2D calls <c>collision.otherCollider</c>, under the
        /// word 3D's Collision has for it.
        /// </summary>
        public Collider2D thisCollider;

        /// <summary>One of the two colliders is a trigger, and the other came into it.</summary>
        public bool trigger;

        /// <summary>The other's velocity less this one's, as the tick began. Worked out only where a handler reads it.</summary>
        public Vector2 relativeVelocity;

        /// <summary>Where the two colliders touch, as the step left them. Worked out only where a handler reads it.</summary>
        public ContactPoint2D[] contacts;
    }

    /// <summary>
    /// A simulated class that has it hears Touched2D in its <c>On(Touched2D e)</c>.
    /// </summary>
    public interface IOnTouched2D : IOn<Touched2D> { }

    /// <summary>
    /// Two 2D colliders that touched stopped touching, or one left a trigger: Unity's <c>OnCollisionExit2D</c> and
    /// <c>OnTriggerExit2D</c> as one event. <c>other</c> is no object where the other was destroyed while they touched.
    /// </summary>
    public struct Parted2D : IEvent
    {
        /// <summary>The object that was touched: the other body's.</summary>
        public GameObject other;

        /// <summary>The other's collider that touched: Unity's <c>collision.collider</c>.</summary>
        public Collider2D collider;

        /// <summary>
        /// This object's collider that touched: what Unity's Collision2D calls <c>collision.otherCollider</c>, under the
        /// word 3D's Collision has for it.
        /// </summary>
        public Collider2D thisCollider;

        /// <summary>One of the two colliders is a trigger, and the other left it.</summary>
        public bool trigger;
    }

    /// <summary>
    /// A simulated class that has it hears Parted2D in its <c>On(Parted2D e)</c>.
    /// </summary>
    public interface IOnParted2D : IOn<Parted2D> { }

    /// <summary>
    /// Two 2D bodies met faster than the physics' hit speed: sent to each, in the tick whose step they met in.
    /// </summary>
    public struct Hit2D : IEvent
    {
        /// <summary>The object hit: the other body's.</summary>
        public GameObject other;

        /// <summary>The other's collider: Unity's <c>collision.collider</c>.</summary>
        public Collider2D collider;

        /// <summary>This object's collider that met it: Unity 2D's <c>otherCollider</c>, under 3D's word.</summary>
        public Collider2D thisCollider;

        /// <summary>Where they met.</summary>
        public Vector2 point;

        /// <summary>The way from this body into the other.</summary>
        public Vector2 normal;

        /// <summary>How fast they closed, in meters a second.</summary>
        public float speed;
    }

    /// <summary>
    /// A simulated class that has it hears Hit2D in its <c>On(Hit2D e)</c>.
    /// </summary>
    public interface IOnHit2D : IOn<Hit2D> { }
#endif
}
