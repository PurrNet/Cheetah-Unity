using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace PurrNet.Simulation.Unity
{
    // The match's body of an entity, as plain C# reads it through the object's Rigidbody (PurrRunner.BodyOf)
    internal struct PurrBody
    {
        internal Vector3 Velocity, AngularVelocity, Position, CenterOfMass;
        internal Quaternion Rotation;
        internal bool Kinematic, Gravity, Asleep, AutomaticCenterOfMass;
        internal float LinearDamping, AngularDamping, Mass;
    }

    // How a simulated object's colliders follow it for Unity's own physics (PurrRunner.physicsMirror)
    public enum PhysicsMirror
    {
        // Colliders turned off: Unity's physics doesn't see the simulation's objects, and they cost it nothing
        Off,
        // Colliders on, and Unity's physics told where they are as a query or a step of its own asks
        // (Physics.autoSyncTransforms, while the game runs): a frame no plain script queries pays nothing for them
        WhenAsked,
        // Colliders on, and Unity's physics told where they are once each frame that moved one
        // (Physics.SyncTransforms()): the Physics Debugger right every frame, for a cost in each frame that moved one
        EveryFrame,
    }

    // The simulation's physics as Unity sees it (notes/unity.md, "Unity's own Rigidbody and colliders"). A simulated
    // object's Rigidbody and colliders are the match's (purr unity baked them into the Box3D package's components), and
    // Unity's own physics must never move it: as a GameObject first shows an entity its Rigidbody is made kinematic,
    // with no interpolation. The mirror (WhenAsked by default) then keeps its colliders where the simulation has them
    // for what asks Unity's physics: a plain script's Physics.Raycast, Unity's own step of UnityOnlyPhysics' bodies,
    // and the Physics Debugger (EveryFrame for it to be right in a frame nothing queried). Off, a simulated object's
    // colliders are turned off and cost Unity nothing. An object with UnityOnlyPhysics, or under one, is left as it
    // is. While the game runs Unity's simulation is the runner's to step (Physics.simulationMode is Script), which it
    // does in its FixedUpdate while an object with UnityOnlyPhysics is enabled, and not otherwise: a project with none
    // pays nothing for it, and no OnTrigger or OnCollision message comes from Unity's step of the simulation's
    // objects. `unityPhysics` leaves Unity's simulation as the project has it, for physics of its own that no
    // UnityOnlyPhysics marks.
    public sealed unsafe partial class PurrRunner
    {
        [Tooltip("How simulated objects' colliders follow them for Unity's own physics. When Asked: Unity is told where they are as a plain Physics.Raycast (or another query) or Unity's own step asks, and a frame that asks nothing pays nothing. Every Frame: told in each frame that moved one, for the Physics Debugger to be right every frame, at a cost in each such frame. Off: their colliders are turned off, Unity's physics doesn't see them, and they cost it nothing")]
        public PhysicsMirror physicsMirror = PhysicsMirror.WhenAsked;

        [Tooltip("Leave Unity's own physics stepping as the project has it, for Rigidbodies of its own that no UnityOnlyPhysics marks. Off, Unity's physics steps only while an object with UnityOnlyPhysics is enabled (the runner steps it then), and costs nothing otherwise")]
        public bool unityPhysics;

        // ---------------------------------------------------------------------------------------------------------------
        // The match's body of an entity, for plain C#'s reads of its Rigidbody (PurrNet.Simulation.IdentityBodies,
        // through the identity host): the Box3D package's Body as the frame's packet has it, its fields found by name in
        // the running game's schema once a schema. Asking reads the Body from the match from then on (the packet is
        // written again with it the first time), so a game no plain C# reads a Rigidbody of pays nothing for it.

        PurrSchema bodySchema;
        int bodyType = -1, bodyVelocity, bodyAngularVelocity, bodyPosition, bodyRotation, bodyKind, bodyKindSize, bodyGravity,
            bodyLinearDamping, bodyAngularDamping, bodyAsleep, bodyMass, bodyAutomaticCenter, bodyCenter;

        const int BodyKinematic = 1; // Box3D.BodyType's Kinematic: Static, Kinematic, Dynamic

        // The packet's entity `entity`'s Body: false where it has none (an object no Rigidbody or collider of which was
        // baked, as one UnityOnlyPhysics keeps Unity's), or the running game's Body isn't laid out as the package's
        internal bool BodyOf(int entity, out PurrBody body)
        {
            body = default;
            if (Schema == null) return false;
            if (bodySchema != Schema) BodyLaid();
            if (bodyType < 0 || !Ask(bodyType)) return false;
            var row = Row(bodyType, entity);
            if (row < 0) return false;
            var at = Packet.Row((uint)bodyType, row, out _);
            if (at == null) return false;
            body.Velocity = BodyVector(at + bodyVelocity);
            body.AngularVelocity = BodyVector(at + bodyAngularVelocity);
            body.Position = BodyVector(at + bodyPosition);
            var q = (float*)(at + bodyRotation);
            body.Rotation = new Quaternion(q[0], q[1], q[2], q[3]);
            var kind = bodyKindSize == 1 ? at[bodyKind] : bodyKindSize == 2 ? *(ushort*)(at + bodyKind) : *(int*)(at + bodyKind);
            body.Kinematic = kind == BodyKinematic;
            body.Gravity = *(float*)(at + bodyGravity) != 0;
            body.LinearDamping = *(float*)(at + bodyLinearDamping);
            body.AngularDamping = *(float*)(at + bodyAngularDamping);
            body.Asleep = at[bodyAsleep] != 0;
            body.Mass = *(float*)(at + bodyMass);
            body.AutomaticCenterOfMass = at[bodyAutomaticCenter] != 0;
            body.CenterOfMass = BodyVector(at + bodyCenter);
            return true;
        }

        // Purr is left-handed, y up, z forward, as Unity: the same numbers
        static Vector3 BodyVector(byte* at)
        {
            var v = (float*)at;
            return new Vector3(v[0], v[1], v[2]);
        }

        // Where the running game's Body has each field read: none (bodyType -1) for a game without Box3D, or one whose
        // Body has another shape than the package's
        void BodyLaid()
        {
            bodySchema = Schema;
            bodyType = -1;
            var index = Schema.TypeIndex("Box3D.Body");
            var t = Schema.Type(index);
            if (t == null) return;
            bool Laid(string name, string type, uint size, out int offset)
            {
                var f = t.Field(name);
                offset = f != null ? (int)f.offset : 0;
                return f != null && f.type == type && f.size == size && f.offset + size <= t.size;
            }
            var kind = t.Field("type");
            if (kind == null || kind.kind != "enum" || (kind.size != 1 && kind.size != 2 && kind.size != 4) || kind.offset + kind.size > t.size) return;
            bodyKind = (int)kind.offset;
            bodyKindSize = (int)kind.size;
            if (!Laid("velocity", "float3", 12, out bodyVelocity) || !Laid("angularVelocity", "float3", 12, out bodyAngularVelocity)
                || !Laid("position", "float3", 12, out bodyPosition) || !Laid("rotation", "quaternion", 16, out bodyRotation)
                || !Laid("gravityScale", "float", 4, out bodyGravity) || !Laid("linearDamping", "float", 4, out bodyLinearDamping)
                || !Laid("angularDamping", "float", 4, out bodyAngularDamping) || !Laid("asleep", "bool", 1, out bodyAsleep)
                || !Laid("mass", "float", 4, out bodyMass) || !Laid("automaticCenterOfMass", "bool", 1, out bodyAutomaticCenter)
                || !Laid("centerOfMass", "float3", 12, out bodyCenter))
                return;
            bodyType = index;
        }

#if PURR_UNITY_PHYSICS
        // An object with a collider was placed this frame, as Leave hears before each write: one runner runs at a time
        static bool physicsPlaced;
        bool physicsModeSet, physicsSyncSet, physicsSyncBefore;
        SimulationMode physicsModeBefore;

        void PhysicsStart()
        {
            physicsPlaced = false;
#if UNITY_EDITOR
            touchSaid.Clear();
#endif
            if (unityPhysics || physicsModeSet || !Application.isPlaying) return;
            physicsModeBefore = Physics.simulationMode;
            physicsModeSet = true;
            Physics.simulationMode = SimulationMode.Script;
        }

        void PhysicsStop()
        {
            PhysicsSyncWhenAsked(false);
            if (!physicsModeSet) return;
            physicsModeSet = false;
            Physics.simulationMode = physicsModeBefore;
        }

        // Unity syncing moved colliders itself before a query or a step, as WhenAsked has it, and as the project had it
        // once the runner ends. Physics.autoSyncTransforms is deprecated from 6000.6 on (a warning, not an error: it
        // still does what it did), with Physics.SyncTransforms() named in its place, which is EveryFrame
        void PhysicsSyncWhenAsked(bool on)
        {
            if (on == physicsSyncSet) return;
#pragma warning disable CS0618
            if (on)
            {
                physicsSyncBefore = Physics.autoSyncTransforms;
                Physics.autoSyncTransforms = true;
            }
            else Physics.autoSyncTransforms = physicsSyncBefore;
#pragma warning restore CS0618
            physicsSyncSet = on;
        }

        // Unity's own physics, for what UnityOnlyPhysics keeps Unity's, stepped as Unity would have: at each of its
        // fixed steps, while one is enabled (FixedUpdate, with the 2D's: PurrRunner.Physics2D.cs)
        void PhysicsStep()
        {
            if (physicsModeSet && UnityOnlyPhysics.Enabled > 0) Physics.Simulate(Time.fixedDeltaTime);
        }

        // A GameObject shows an entity from now on: its Rigidbody kinematic, and its colliders the mirror's or off
        void PhysicsBound(PurrEntity view)
        {
            view.Collides = false;
            if (view.GetComponentInParent<UnityOnlyPhysics>(true) != null) return;
#if UNITY_EDITOR
            PhysicsUnheard(view);
#endif
            if (view.TryGetComponent<Rigidbody>(out var body))
            {
                // A kinematic body takes no continuous mode but speculation, which Unity would say each time
                if (body.collisionDetectionMode == CollisionDetectionMode.Continuous || body.collisionDetectionMode == CollisionDetectionMode.ContinuousDynamic)
                    body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                body.isKinematic = true;
                body.interpolation = RigidbodyInterpolation.None;
            }
            if (physicsMirror != PhysicsMirror.Off)
            {
                view.Collides = view.GetComponentInChildren<Collider>(true) != null;
                return;
            }
            foreach (var collider in view.GetComponents<Collider>()) collider.enabled = false;
        }

        static void PhysicsMoved(PurrEntity view)
        {
            if (view.Collides) physicsPlaced = true;
        }

        // Once the frame's objects are placed: Unity's colliders where the simulation put them, as the mirror says.
        // The setting is read each frame (a test, or a project's own script, may change it after the runner starts)
        void PhysicsPlaced()
        {
            PhysicsSyncWhenAsked(physicsMirror == PhysicsMirror.WhenAsked && Application.isPlaying);
            if (!physicsPlaced) return;
            physicsPlaced = false;
            if (physicsMirror == PhysicsMirror.EveryFrame) Physics.SyncTransforms();
        }

#if UNITY_EDITOR
        // A plain script's touch message on a simulated object, said in the editor's Console as the object first shows
        // its entity, once a class each game, with the script to click: the simulation's physics moves the object, so
        // Unity's never finds it touching anything and never sends the message (only an object Unity's own physics
        // moves, under UnityOnlyPhysics, touching it would). A simulated class's own is the lowering's to say
        // (PCS0909), and what is marked is renamed (IdentityMessages), so neither is looked at here. Only the scene
        // says which object a script is on, which no compile knows: so it is said here, and costs the editor alone.
        static readonly string[] TouchMessages = { "OnCollisionEnter", "OnCollisionExit", "OnCollisionStay", "OnTriggerEnter", "OnTriggerExit", "OnTriggerStay" };
        static readonly Dictionary<Type, string> touchOf = new Dictionary<Type, string>(); // A script's class: its first touch message, or null
        static readonly HashSet<Type> touchSaid = new HashSet<Type>();
        static readonly List<MonoBehaviour> touchScripts = new List<MonoBehaviour>(), touchBeside = new List<MonoBehaviour>();
        static readonly List<Collider> touchColliders = new List<Collider>();

        static void PhysicsUnheard(PurrEntity view)
        {
            view.GetComponentsInChildren(true, touchColliders);
            var simulated = view.TryGetComponent<Rigidbody>(out _);
            foreach (var collider in touchColliders)
            {
                if (collider.GetComponentInParent<PurrEntity>(true) != view) continue; // Another entity's
                if (collider.gameObject == view.gameObject) simulated = true;
                else Unheard(view, collider.gameObject);
            }
            touchColliders.Clear();
            if (simulated) Unheard(view, view.gameObject);
        }

        static void Unheard(PurrEntity view, GameObject on)
        {
            on.GetComponents(touchScripts);
            foreach (var script in touchScripts)
            {
                if (script == null) continue; // A script the project no longer has
                var type = script.GetType();
                if (!touchOf.TryGetValue(type, out var message)) touchOf[type] = message = TouchMessage(type);
                if (message == null || !touchSaid.Add(type)) continue;
                var collision = message.StartsWith("OnCollision", StringComparison.Ordinal);
                var stay = message.EndsWith("Stay", StringComparison.Ordinal);
                var given = collision ? "Collision collision" : "Collider other";
                var enter = collision ? "OnCollisionEnter" : "OnTriggerEnter";
                var write = stay
                    ? $"The simulation sends a touch as it starts and as it ends: `[On, Local] void {enter}({given})` and `{(collision ? "OnCollisionExit" : "OnTriggerExit")}` in"
                    : $"Write it as `[On, Local] void {message}({given})` in";
                Debug.LogWarning($"Purr: {type.Name}.{message} on {on.name} never runs for the simulation's touches: the simulation's physics moves {view.name}, "
                                 + "and Unity's physics sends a touch only of what it moves itself (an object with UnityOnlyPhysics). "
                                 + $"{write} {SimulatedClassOn(view.gameObject)}: it runs as this machine's simulation sees the touch, for what only shows it (a sound, a spark); "
                                 + "marked `[On]`, it is the game's, on every machine. Said once a class", script);
            }
            touchScripts.Clear();
        }

        // The first of Unity's touch messages a plain script's class has, its base classes' too; null for a simulated
        // class (the lowering says its own) and for one with none
        static string TouchMessage(Type type)
        {
            for (var t = type; t != null && t != typeof(MonoBehaviour); t = t.BaseType)
            {
                if (t.FullName == "PurrNet.Simulation.SimulatedIdentity") return null;
            }
            for (var t = type; t != null && t != typeof(MonoBehaviour); t = t.BaseType)
            {
                foreach (var method in t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (Array.IndexOf(TouchMessages, method.Name) >= 0) return method.Name;
                }
            }
            return null;
        }

        // A simulated class on the object, by name, for where to write a message the simulation sends
        static string SimulatedClassOn(GameObject on)
        {
            on.GetComponents(touchBeside);
            string found = null;
            foreach (var script in touchBeside)
            {
                for (var t = script != null ? script.GetType().BaseType : null; found == null && t != null; t = t.BaseType)
                {
                    if (t.FullName == "PurrNet.Simulation.SimulatedIdentity") found = script.GetType().Name;
                }
            }
            touchBeside.Clear();
            return found != null ? $"{found}, the simulated class on {on.name}" : $"a simulated class (a SimulatedIdentity) on {on.name}";
        }
#endif
#else
        // A project without Unity's physics module has no Rigidbody or collider
        void PhysicsStart() { }
        void PhysicsStop() { }
        void PhysicsStep() { }
        void PhysicsBound(PurrEntity view) { }
        static void PhysicsMoved(PurrEntity view) { }
        void PhysicsPlaced() { }
#endif

#if PURR_UNITY_PHYSICS || PURR_UNITY_PHYSICS2D
        // Unity's own physics and 2D physics, stepped for UnityOnlyPhysics: a project with neither module has no
        // FixedUpdate for Unity to call
        void FixedUpdate()
        {
            PhysicsStep();
            Physics2DStep();
        }
#endif
    }
}
