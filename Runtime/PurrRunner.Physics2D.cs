using UnityEngine;

namespace PurrNet.Simulation.Unity
{
    // The simulation's 2D physics as Unity sees it (notes/unity/physics-runner.md), as PurrRunner.Physics.cs has the
    // 3D: the match's 2D body is the package's PurrRigidbody2D (purr unity bakes it into the Box2D package's), no
    // object of the match has a Rigidbody2D, and Unity's 2D physics is the project's, which the runner neither sets
    // nor steps. The mirror (physicsMirror, the 3D's setting) says what Unity's 2D physics sees of the match's 2D
    // colliders: Off, those of what the match moves are turned off and scenery's are left; WhenAsked and EveryFrame
    // leave all on and keep Unity told where the moved ones are (a plain script's Physics2D.Raycast, the Physics
    // Debugger).
    public sealed unsafe partial class PurrRunner
    {
#if PURR_UNITY_PHYSICS2D
        // An object with a 2D collider was placed this frame, as Leave hears before each write
        static bool physics2dPlaced;
        bool physics2dSyncSet, physics2dSyncBefore;

        // The package's 2D body, found by name, as the 3D's is
        static readonly System.Type PurrBody2DClass = System.Type.GetType("PurrNet.Simulation.PurrRigidbody2D, PurrNet.Simulation.Api");

        void Physics2DStart()
        {
            physics2dPlaced = false;
        }

        void Physics2DStop()
        {
            Physics2DSyncWhenAsked(false);
        }

        // Unity syncing moved 2D colliders itself before a query or a step, as WhenAsked has it, and as the project had
        // it once the runner ends (Physics2D.autoSyncTransforms, deprecated as 3D's is, still does what it did)
        void Physics2DSyncWhenAsked(bool on)
        {
            if (on == physics2dSyncSet) return;
#pragma warning disable CS0618
            if (on)
            {
                physics2dSyncBefore = Physics2D.autoSyncTransforms;
                Physics2D.autoSyncTransforms = true;
            }
            else Physics2D.autoSyncTransforms = physics2dSyncBefore;
#pragma warning restore CS0618
            physics2dSyncSet = on;
        }

        static readonly System.Collections.Generic.List<Collider2D> bound2DColliders = new System.Collections.Generic.List<Collider2D>();

        // A GameObject shows an entity from now on: its 2D colliders the mirror's, or, Off, turned off where the match
        // moves them (a PurrRigidbody2D on the object or above it). `unitys`: UnitysPhysics
        void Physics2DBound(PurrEntity view, bool unitys)
        {
            view.Collides2D = false;
            if (unitys) return;
            if (physicsMirror != PhysicsMirror.Off)
            {
                view.Collides2D = view.GetComponentInChildren<Collider2D>(true) != null;
                // Its collider turned off and on by the game's code (Physics2DSwitched) is read from the next packet on
                if (view.Collides2D) Want(FilterName);
                return;
            }
            if (PurrBody2DClass == null || view.GetComponentInParent(PurrBody2DClass, true) == null) return; // Scenery: Unity's physics' too
            view.GetComponents(bound2DColliders);
            foreach (var collider in bound2DColliders) collider.enabled = false;
            bound2DColliders.Clear();
        }

        const string FilterName = "Box2D.CollisionFilter";
        PurrSchema filterSchema;
        int filterType = -1, filterOff;

        // Where the running game's CollisionFilter keeps `off`: none (filterType -1) for a game without one, or one
        // whose CollisionFilter has another shape than the package's
        void FilterLaid()
        {
            filterSchema = Schema;
            filterType = -1;
            var index = Schema.TypeIndex(FilterName);
            var t = Schema.Type(index);
            var off = t?.Field("off");
            if (off == null || off.type != "bool" || off.size != 1 || off.offset + 1 > t.size) return;
            filterType = index;
            filterOff = (int)off.offset;
        }

        // As Place shows the packet's entity `row`: its object's first Collider2D, the one `GetComponent<Collider2D>()`
        // gives the game's code and whose `enabled` it sets, off while the entity's CollisionFilter is (purr unity bakes
        // that switch only where the collider is the entity's one shape), so a plain script's Physics2D.Raycast misses
        // it as the simulation's queries do. Written only as `off` changes, from not off as the GameObject is bound: one
        // the scene had off that nothing turns has no `off` and stays as it is
        void Physics2DSwitched(PurrEntity view, int row)
        {
            if (!view.Collides2D || Schema == null) return;
            if (filterSchema != Schema) FilterLaid();
            if (filterType < 0 || !InPacket(filterType)) return;
            var r = Row(filterType, row);
            var at = r >= 0 ? Packet.Row((uint)filterType, r, out _) : null;
            var off = at != null && at[filterOff] != 0;
            if (off == view.Filter2DOff) return;
            view.Filter2DOff = off;
            if (!view.TryGetComponent<Collider2D>(out var collider)) return;
            if (!view.Switched2D)
            {
                view.Switched2D = true;
                view.Switched2DHome = collider.enabled;
            }
            collider.enabled = !off;
        }

        // A GameObject let go: its first Collider2D as Unity's file had it, which Physics2DSwitched may have turned
        static void Physics2DHome(PurrEntity view)
        {
            if (view.Switched2D && view.TryGetComponent<Collider2D>(out var collider)) collider.enabled = view.Switched2DHome;
            view.Switched2D = false;
            view.Filter2DOff = false;
        }

        static void Physics2DMoved(PurrEntity view)
        {
            if (view.Collides2D) physics2dPlaced = true;
        }

        // Once the frame's objects are placed: Unity's 2D colliders where the simulation put them, as the mirror says
        void Physics2DPlaced()
        {
            Physics2DSyncWhenAsked(physicsMirror == PhysicsMirror.WhenAsked && Application.isPlaying);
            if (!physics2dPlaced) return;
            physics2dPlaced = false;
            if (physicsMirror == PhysicsMirror.EveryFrame) Physics2D.SyncTransforms();
        }
#else
        // A project without Unity's 2D physics module has no 2D collider
        void Physics2DStart() { }
        void Physics2DStop() { }
        void Physics2DBound(PurrEntity view, bool unitys) { }
        void Physics2DSwitched(PurrEntity view, int row) { }
        static void Physics2DHome(PurrEntity view) { }
        static void Physics2DMoved(PurrEntity view) { }
        void Physics2DPlaced() { }
#endif
    }

    // The match's 2D body of an entity, as plain C# reads it through the object's PurrRigidbody2D (PurrRunner.Body2DOf):
    // the Box2D package's Body as the frame has it. Angles in radians, as the package's
    internal struct PurrBody2D
    {
        internal Vector2 Position, Velocity;
        internal float Angle, Spin, GravityScale, LinearDamping, AngularDamping;
        internal int Type; // Box2D.BodyType: Static, Kinematic, Dynamic
        internal bool Asleep, Paused, Rewind;
    }

    // ...and one of its 2D joints, as plain C# reads it through the joint's component (PurrRunner.Joint2DOf): the
    // package's Joint and the two bodies it holds, as the frame has them
    internal struct PurrJoint2DRead
    {
        internal PurrBody2D A, B;
        internal Vector2 AnchorA, AnchorB, Force;
        internal float AngleA, AngleB, Torque;
        internal bool Enabled;
    }

    public sealed unsafe partial class PurrRunner
    {
        // ---------------------------------------------------------------------------------------------------------------
        // The match's 2D body of an entity, and its 2D joints, for plain C#'s reads of its PurrRigidbody2D and its joint
        // components (through the identity host), as BodyOf has the 3D's: the Box2D package's Body and Joint as the
        // frame's packet has them, their fields found by name in the running game's schema once a schema. Asking reads
        // the type from the match from then on, so a game no plain C# reads a 2D body or joint of pays nothing for it.
        PurrSchema body2DSchema;
        int body2DType = -1, body2DPosition, body2DAngle, body2DVelocity, body2DSpin, body2DKind, body2DKindSize, body2DGravity,
            body2DLinearDamping, body2DAngularDamping, body2DAsleep, body2DPaused, body2DRewind;
        int joint2DType = -1, joint2DA, joint2DB, joint2DAnchorA, joint2DAnchorB, joint2DAngleA, joint2DAngleB, joint2DEnabled,
            joint2DForce, joint2DTorque;
        int distance2DType = -1, distance2DSpring, distance2DLimit, distance2DMin, distance2DMax;

        // Where each joint plain C# read was found in the packet (its entity's place), looked at again first next time
        // and looked for again only where it isn't that joint any more: a read costs the same however many entities
        // the match has
        readonly System.Collections.Generic.Dictionary<(int entity, string settings, int sprung, int nth), int> joint2DFound = new();

        // The packet's entity `entity`'s 2D Body: false where it has none, or the running game's Body isn't laid out as
        // the package's
        internal bool Body2DOf(int entity, out PurrBody2D body)
        {
            body = default;
            if (Schema == null) return false;
            if (body2DSchema != Schema) Body2DLaid();
            if (body2DType < 0 || !Ask(body2DType)) return false;
            var row = Row(body2DType, entity);
            if (row < 0) return false;
            var at = Packet.Row((uint)body2DType, row, out _);
            if (at == null) return false;
            body.Position = Body2DVector(at + body2DPosition);
            body.Angle = *(float*)(at + body2DAngle);
            body.Velocity = Body2DVector(at + body2DVelocity);
            body.Spin = *(float*)(at + body2DSpin);
            body.Type = body2DKindSize == 1 ? at[body2DKind] : body2DKindSize == 2 ? *(ushort*)(at + body2DKind) : *(int*)(at + body2DKind);
            body.GravityScale = *(float*)(at + body2DGravity);
            body.LinearDamping = *(float*)(at + body2DLinearDamping);
            body.AngularDamping = *(float*)(at + body2DAngularDamping);
            body.Asleep = at[body2DAsleep] != 0;
            body.Paused = at[body2DPaused] != 0;
            body.Rewind = at[body2DRewind] != 0;
            return true;
        }

        // The `nth` (from 0) 2D joint the object the packet's entity `entity` is holds by `settings` (the package's
        // component of the kind: "Box2D.RevoluteJoint"), and of a distance joint whether it's a spring's (`sprung` 1)
        // or not (0), -1 for either: an entity under the object's whose Joint's `a` is the object, as purr unity bakes
        // a joint, in the packet's order. False where there's none (one the bake didn't join, one broken or
        // destroyed), or the running game hasn't the package's types
        internal bool Joint2DOf(int entity, string settings, int sprung, int nth, out PurrJoint2DRead joint)
        {
            joint = default;
            if (Schema == null || (uint)entity >= (uint)Packet.EntityCount) return false;
            if (body2DSchema != Schema) Body2DLaid();
            if (joint2DType < 0 || body2DType < 0) return false;
            var kind = Schema.TypeIndex(settings);
            if (kind < 0 || !Ask(joint2DType) || !Ask(body2DType) || !Ask(kind)) return false;
            if (sprung >= 0 && (distance2DType < 0 || !Ask(distance2DType))) return false;
            var own = Packet.Entity(entity);
            var key = (entity, settings, sprung, nth);
            byte* found = null;
            if (joint2DFound.TryGetValue(key, out var was)) found = Joint2DAt(was, entity, own, kind, sprung);
            if (found == null)
            {
                var count = Packet.EntityCount;
                for (var i = 0; i < count && found == null; i++)
                {
                    var j = Joint2DAt(i, entity, own, kind, sprung);
                    if (j == null || nth-- > 0) continue;
                    found = j;
                    joint2DFound[key] = i;
                }
                if (found == null) return false;
            }
            var b = PlaceOf(((ulong*)(found + joint2DB))[0], ((ulong*)(found + joint2DB))[1]);
            if (!Body2DOf(entity, out joint.A) || b < 0 || !Body2DOf(b, out joint.B)) return false;
            joint.AnchorA = Body2DVector(found + joint2DAnchorA);
            joint.AnchorB = Body2DVector(found + joint2DAnchorB);
            joint.AngleA = *(float*)(found + joint2DAngleA);
            joint.AngleB = *(float*)(found + joint2DAngleB);
            joint.Enabled = found[joint2DEnabled] != 0;
            joint.Force = Body2DVector(found + joint2DForce);
            joint.Torque = *(float*)(found + joint2DTorque);
            return true;
        }

        // The packet's entity `i`'s Joint where it is a joint of the object `entity` (`own`) of the kind: under it, its
        // `a` the object, with the settings `kind` (and of a distance joint, a spring's or not as `sprung` says)
        byte* Joint2DAt(int i, int entity, PurrEntityRow own, int kind, int sprung)
        {
            if ((uint)i >= (uint)Packet.EntityCount) return null;
            var row = Packet.Entity(i);
            if (row.Parent != (uint)entity || row.Local) return null;
            var at = Row(joint2DType, i);
            if (at < 0 || Row(kind, i) < 0) return null;
            var j = Packet.Row((uint)joint2DType, at, out _);
            if (j == null || ((ulong*)(j + joint2DA))[0] != own.Birth || ((ulong*)(j + joint2DA))[1] != own.Lineage) return null;
            if (sprung >= 0)
            {
                var dr = Row(distance2DType, i);
                var d = dr >= 0 ? Packet.Row((uint)distance2DType, dr, out _) : null;
                if (d == null) return null;
                var spring = d[distance2DSpring] != 0 && !(d[distance2DLimit] != 0 && *(float*)(d + distance2DMin) < *(float*)(d + distance2DMax));
                if (spring != (sprung == 1)) return null;
            }
            return j;
        }

        static Vector2 Body2DVector(byte* at)
        {
            var v = (float*)at;
            return new Vector2(v[0], v[1]);
        }

        // Where the running game's Box2D Body, Joint and DistanceJoint have each field read: none (-1) for a game
        // without Box2D, or one whose type has another shape than the package's
        void Body2DLaid()
        {
            body2DSchema = Schema;
            joint2DFound.Clear();
            body2DType = joint2DType = distance2DType = -1;
            PurrSchemaType t = null;
            bool Laid(string name, string type, uint size, out int offset)
            {
                var f = t.Field(name);
                offset = f != null ? (int)f.offset : 0;
                return f != null && (type == null || f.type == type) && f.size == size && f.offset + size <= t.size;
            }
            var index = Schema.TypeIndex("Box2D.Body");
            t = Schema.Type(index);
            if (t == null) return;
            var kind = t.Field("type");
            if (kind == null || kind.kind != "enum" || (kind.size != 1 && kind.size != 2 && kind.size != 4) || kind.offset + kind.size > t.size) return;
            body2DKind = (int)kind.offset;
            body2DKindSize = (int)kind.size;
            if (!Laid("position", "float2", 8, out body2DPosition) || !Laid("angle", "float", 4, out body2DAngle)
                || !Laid("velocity", "float2", 8, out body2DVelocity) || !Laid("spin", "float", 4, out body2DSpin)
                || !Laid("gravityScale", "float", 4, out body2DGravity) || !Laid("linearDamping", "float", 4, out body2DLinearDamping)
                || !Laid("angularDamping", "float", 4, out body2DAngularDamping) || !Laid("asleep", "bool", 1, out body2DAsleep)
                || !Laid("paused", "bool", 1, out body2DPaused) || !Laid("rewind", "bool", 1, out body2DRewind))
                return;
            body2DType = index;
            index = Schema.TypeIndex("Box2D.Joint");
            t = Schema.Type(index);
            if (t == null) return;
            if (!Laid("a", null, 16, out joint2DA) || !Laid("b", null, 16, out joint2DB) || !Laid("anchorA", "float2", 8, out joint2DAnchorA)
                || !Laid("anchorB", "float2", 8, out joint2DAnchorB) || !Laid("angleA", "float", 4, out joint2DAngleA)
                || !Laid("angleB", "float", 4, out joint2DAngleB) || !Laid("enabled", "bool", 1, out joint2DEnabled)
                || !Laid("force", "float2", 8, out joint2DForce) || !Laid("torque", "float", 4, out joint2DTorque))
                return;
            joint2DType = index;
            index = Schema.TypeIndex("Box2D.DistanceJoint");
            t = Schema.Type(index);
            if (t == null) return;
            if (!Laid("enableSpring", "bool", 1, out distance2DSpring) || !Laid("enableLimit", "bool", 1, out distance2DLimit)
                || !Laid("minLength", "float", 4, out distance2DMin) || !Laid("maxLength", "float", 4, out distance2DMax))
                return;
            distance2DType = index;
        }
    }
}
