// What plain C# reads and writes of a simulated object's Rigidbody: the package's post-processor makes each call of a
// Rigidbody's member that has a method here, in plain code, a call of that method (Editor/CodeGen/IdentityWeaver.Bodies.cs).
// The simulation's physics moves a simulated object, and Unity's copy of its body is kinematic, placed where the match
// has it each frame (Runtime/PurrRunner.Physics.cs): read from Unity, its velocity is zero and it is kinematic. So a
// read is answered from the match's body as the frame has it (the Box3D package's Body), and a write, which would
// change nothing of the match and could move Unity's copy away from it, is left undone and said once a member. A
// Rigidbody that is no simulated object's (one Unity's own physics moves, under UnityOnlyPhysics, or outside Play) is
// Unity's own, as the call was written. Compiled where the project has Unity's physics module.
// notes/unity.md, Piece 7: plain C# sees the simulation's body.

#if PURR_UNITY_PHYSICS
using System.Collections.Generic;
using System.ComponentModel;
using UnityEngine;

namespace PurrNet.Simulation
{
    /// <summary>
    /// What the code the package's post-processor writes into a game's assembly calls in place of a Rigidbody's
    /// members in plain C#: each under the member's own name, the Rigidbody first. Public for that code alone.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static class IdentityBodies
    {
        // The match's body of the object `of` is on, where it shows one
        static bool Shown(Rigidbody of, out IdentityBody body)
        {
            body = default;
            var host = IdentityHost.Current;
            return host != null && host.Body(of, out body);
        }

        public static Vector3 get_linearVelocity(Rigidbody of) => Shown(of, out var b) ? b.Velocity : of.linearVelocity;
        public static Vector3 get_velocity(Rigidbody of) => Shown(of, out var b) ? b.Velocity : of.linearVelocity;
        public static Vector3 get_angularVelocity(Rigidbody of) => Shown(of, out var b) ? b.AngularVelocity : of.angularVelocity;
        public static Vector3 get_position(Rigidbody of) => Shown(of, out var b) ? b.Position : of.position;
        public static Quaternion get_rotation(Rigidbody of) => Shown(of, out var b) ? b.Rotation : of.rotation;
        public static bool get_isKinematic(Rigidbody of) => Shown(of, out var b) ? b.Kinematic : of.isKinematic;
        public static bool get_useGravity(Rigidbody of) => Shown(of, out var b) ? b.Gravity : of.useGravity;
        public static float get_linearDamping(Rigidbody of) => Shown(of, out var b) ? b.LinearDamping : of.linearDamping;
        public static float get_drag(Rigidbody of) => Shown(of, out var b) ? b.LinearDamping : of.linearDamping;
        public static float get_angularDamping(Rigidbody of) => Shown(of, out var b) ? b.AngularDamping : of.angularDamping;
        public static float get_angularDrag(Rigidbody of) => Shown(of, out var b) ? b.AngularDamping : of.angularDamping;
        public static bool IsSleeping(Rigidbody of) => Shown(of, out var b) ? b.Asleep : of.IsSleeping();
        public static float get_mass(Rigidbody of) => Shown(of, out var b) ? b.Mass : of.mass;
        public static bool get_automaticCenterOfMass(Rigidbody of) => Shown(of, out var b) ? b.AutomaticCenterOfMass : of.automaticCenterOfMass;
        // Where code or the Inspector set it; otherwise Box3D's is from the colliders, as Unity's own copy works out
        public static Vector3 get_centerOfMass(Rigidbody of) => Shown(of, out var b) && !b.AutomaticCenterOfMass ? b.CenterOfMass : of.centerOfMass;

        // ---- Writes: what plain C# can't do to a simulated body ----

        static IdentityHost saidTo;
        static int saidGeneration;
        static readonly HashSet<string> said = new HashSet<string>();

        // Whether `of` is a simulated object's body, which a write of `member` leaves as the match has it: said once a
        // member, each game
        static bool Kept(Rigidbody of, string member, bool call)
        {
            var host = IdentityHost.Current;
            if (host == null || !host.Body(of, out _)) return false;
            if (saidTo != host || saidGeneration != host.Generation)
            {
                saidTo = host;
                saidGeneration = host.Generation;
                said.Clear();
            }
            if (said.Add(member))
                host.Say((call ? $"Plain C# called {member} on {of.name}'s Rigidbody" : $"Plain C# set {member} of {of.name}'s Rigidbody")
                         + ", which the simulation's physics moves: it is left as the match has it, here and on every machine. Change the body in a [Simulate] method of a simulated class on the object (`GetComponent<Rigidbody>()` there), from what an input or a [Command] tells it; or put UnityOnlyPhysics on the object to keep it Unity's own. Said once", of);
            return true;
        }

        public static void set_linearVelocity(Rigidbody of, Vector3 value) { if (!Kept(of, "linearVelocity", false)) of.linearVelocity = value; }
        public static void set_velocity(Rigidbody of, Vector3 value) { if (!Kept(of, "velocity", false)) of.linearVelocity = value; }
        public static void set_angularVelocity(Rigidbody of, Vector3 value) { if (!Kept(of, "angularVelocity", false)) of.angularVelocity = value; }
        public static void set_position(Rigidbody of, Vector3 value) { if (!Kept(of, "position", false)) of.position = value; }
        public static void set_rotation(Rigidbody of, Quaternion value) { if (!Kept(of, "rotation", false)) of.rotation = value; }
        public static void set_isKinematic(Rigidbody of, bool value) { if (!Kept(of, "isKinematic", false)) of.isKinematic = value; }
        public static void set_useGravity(Rigidbody of, bool value) { if (!Kept(of, "useGravity", false)) of.useGravity = value; }
        public static void set_linearDamping(Rigidbody of, float value) { if (!Kept(of, "linearDamping", false)) of.linearDamping = value; }
        public static void set_drag(Rigidbody of, float value) { if (!Kept(of, "drag", false)) of.linearDamping = value; }
        public static void set_angularDamping(Rigidbody of, float value) { if (!Kept(of, "angularDamping", false)) of.angularDamping = value; }
        public static void set_angularDrag(Rigidbody of, float value) { if (!Kept(of, "angularDrag", false)) of.angularDamping = value; }
        public static void set_mass(Rigidbody of, float value) { if (!Kept(of, "mass", false)) of.mass = value; }
        public static void set_automaticCenterOfMass(Rigidbody of, bool value) { if (!Kept(of, "automaticCenterOfMass", false)) of.automaticCenterOfMass = value; }
        public static void set_centerOfMass(Rigidbody of, Vector3 value) { if (!Kept(of, "centerOfMass", false)) of.centerOfMass = value; }
        public static void ResetCenterOfMass(Rigidbody of) { if (!Kept(of, "ResetCenterOfMass", true)) of.ResetCenterOfMass(); }

        public static void AddForce(Rigidbody of, Vector3 force) { if (!Kept(of, "AddForce", true)) of.AddForce(force); }
        public static void AddForce(Rigidbody of, Vector3 force, ForceMode mode) { if (!Kept(of, "AddForce", true)) of.AddForce(force, mode); }
        public static void AddForce(Rigidbody of, float x, float y, float z) { if (!Kept(of, "AddForce", true)) of.AddForce(x, y, z); }
        public static void AddForce(Rigidbody of, float x, float y, float z, ForceMode mode) { if (!Kept(of, "AddForce", true)) of.AddForce(x, y, z, mode); }
        public static void AddRelativeForce(Rigidbody of, Vector3 force) { if (!Kept(of, "AddRelativeForce", true)) of.AddRelativeForce(force); }
        public static void AddRelativeForce(Rigidbody of, Vector3 force, ForceMode mode) { if (!Kept(of, "AddRelativeForce", true)) of.AddRelativeForce(force, mode); }
        public static void AddRelativeForce(Rigidbody of, float x, float y, float z) { if (!Kept(of, "AddRelativeForce", true)) of.AddRelativeForce(x, y, z); }
        public static void AddRelativeForce(Rigidbody of, float x, float y, float z, ForceMode mode) { if (!Kept(of, "AddRelativeForce", true)) of.AddRelativeForce(x, y, z, mode); }
        public static void AddTorque(Rigidbody of, Vector3 torque) { if (!Kept(of, "AddTorque", true)) of.AddTorque(torque); }
        public static void AddTorque(Rigidbody of, Vector3 torque, ForceMode mode) { if (!Kept(of, "AddTorque", true)) of.AddTorque(torque, mode); }
        public static void AddTorque(Rigidbody of, float x, float y, float z) { if (!Kept(of, "AddTorque", true)) of.AddTorque(x, y, z); }
        public static void AddTorque(Rigidbody of, float x, float y, float z, ForceMode mode) { if (!Kept(of, "AddTorque", true)) of.AddTorque(x, y, z, mode); }
        public static void AddRelativeTorque(Rigidbody of, Vector3 torque) { if (!Kept(of, "AddRelativeTorque", true)) of.AddRelativeTorque(torque); }
        public static void AddRelativeTorque(Rigidbody of, Vector3 torque, ForceMode mode) { if (!Kept(of, "AddRelativeTorque", true)) of.AddRelativeTorque(torque, mode); }
        public static void AddRelativeTorque(Rigidbody of, float x, float y, float z) { if (!Kept(of, "AddRelativeTorque", true)) of.AddRelativeTorque(x, y, z); }
        public static void AddRelativeTorque(Rigidbody of, float x, float y, float z, ForceMode mode) { if (!Kept(of, "AddRelativeTorque", true)) of.AddRelativeTorque(x, y, z, mode); }
        public static void AddForceAtPosition(Rigidbody of, Vector3 force, Vector3 position) { if (!Kept(of, "AddForceAtPosition", true)) of.AddForceAtPosition(force, position); }
        public static void AddForceAtPosition(Rigidbody of, Vector3 force, Vector3 position, ForceMode mode) { if (!Kept(of, "AddForceAtPosition", true)) of.AddForceAtPosition(force, position, mode); }
        public static void AddExplosionForce(Rigidbody of, float force, Vector3 position, float radius) { if (!Kept(of, "AddExplosionForce", true)) of.AddExplosionForce(force, position, radius); }
        public static void AddExplosionForce(Rigidbody of, float force, Vector3 position, float radius, float upwards) { if (!Kept(of, "AddExplosionForce", true)) of.AddExplosionForce(force, position, radius, upwards); }
        public static void AddExplosionForce(Rigidbody of, float force, Vector3 position, float radius, float upwards, ForceMode mode) { if (!Kept(of, "AddExplosionForce", true)) of.AddExplosionForce(force, position, radius, upwards, mode); }
        public static void MovePosition(Rigidbody of, Vector3 position) { if (!Kept(of, "MovePosition", true)) of.MovePosition(position); }
        public static void MoveRotation(Rigidbody of, Quaternion rotation) { if (!Kept(of, "MoveRotation", true)) of.MoveRotation(rotation); }
        public static void Move(Rigidbody of, Vector3 position, Quaternion rotation) { if (!Kept(of, "Move", true)) of.Move(position, rotation); }
        public static void Sleep(Rigidbody of) { if (!Kept(of, "Sleep", true)) of.Sleep(); }
        public static void WakeUp(Rigidbody of) { if (!Kept(of, "WakeUp", true)) of.WakeUp(); }
    }
}
#endif
