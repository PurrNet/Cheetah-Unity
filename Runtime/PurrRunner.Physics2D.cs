using UnityEngine;

namespace PurrNet.Simulation.Unity
{
    // The simulation's 2D physics as Unity sees it (notes/unity.md, "Unity's own 2D physics"), as PurrRunner.Physics.cs
    // has the 3D: a simulated object's Rigidbody2D and 2D colliders are the match's (purr unity baked them into the
    // Box2D package's components), and Unity's own 2D physics must never move it. As a GameObject first shows an entity
    // its Rigidbody2D is made kinematic, with no interpolation, and the simulation's place and turn are shown on its
    // Transform. The mirror (physicsMirror, the 3D's setting) keeps its 2D colliders where the simulation has them for
    // what asks Unity's 2D physics (a plain script's Physics2D.Raycast, Unity's own step of UnityOnlyPhysics' bodies,
    // the Physics Debugger), or turns them off. While the game runs Unity's 2D simulation is the runner's to step
    // (Physics2D.simulationMode is Script), which it does in its FixedUpdate while an object with UnityOnlyPhysics is
    // enabled, and not otherwise. `unityPhysics` leaves it as the project has it.
    public sealed unsafe partial class PurrRunner
    {
#if PURR_UNITY_PHYSICS2D
        // An object with a 2D collider was placed this frame, as Leave hears before each write
        static bool physics2dPlaced;
        bool physics2dModeSet, physics2dSyncSet, physics2dSyncBefore;
        SimulationMode2D physics2dModeBefore;

        void Physics2DStart()
        {
            physics2dPlaced = false;
            if (unityPhysics || physics2dModeSet || !Application.isPlaying) return;
            physics2dModeBefore = Physics2D.simulationMode;
            physics2dModeSet = true;
            Physics2D.simulationMode = SimulationMode2D.Script;
        }

        void Physics2DStop()
        {
            Physics2DSyncWhenAsked(false);
            if (!physics2dModeSet) return;
            physics2dModeSet = false;
            Physics2D.simulationMode = physics2dModeBefore;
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

        // Unity's own 2D physics, for what UnityOnlyPhysics keeps Unity's, stepped as Unity would have: at each of its
        // fixed steps, while one is enabled
        void Physics2DStep()
        {
            if (physics2dModeSet && UnityOnlyPhysics.Enabled > 0) Physics2D.Simulate(Time.fixedDeltaTime);
        }

        // A GameObject shows an entity from now on: its Rigidbody2D kinematic, and its 2D colliders the mirror's or off
        void Physics2DBound(PurrEntity view)
        {
            view.Collides2D = false;
            if (view.GetComponentInParent<UnityOnlyPhysics>(true) != null) return;
            if (view.TryGetComponent<Rigidbody2D>(out var body))
            {
                body.bodyType = RigidbodyType2D.Kinematic;
                body.interpolation = RigidbodyInterpolation2D.None;
            }
            if (physicsMirror != PhysicsMirror.Off)
            {
                view.Collides2D = view.GetComponentInChildren<Collider2D>(true) != null;
                // Its collider turned off and on by the game's code (Physics2DSwitched) is read from the next packet on
                if (view.Collides2D) Want(FilterName);
                return;
            }
            foreach (var collider in view.GetComponents<Collider2D>()) collider.enabled = false;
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
        // A project without Unity's 2D physics module has no Rigidbody2D or 2D collider
        void Physics2DStart() { }
        void Physics2DStop() { }
        void Physics2DStep() { }
        void Physics2DBound(PurrEntity view) { }
        void Physics2DSwitched(PurrEntity view, int row) { }
        static void Physics2DHome(PurrEntity view) { }
        static void Physics2DMoved(PurrEntity view) { }
        void Physics2DPlaced() { }
#endif
    }
}
