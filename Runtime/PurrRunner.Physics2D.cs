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
}
