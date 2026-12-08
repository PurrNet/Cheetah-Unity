namespace PurrNet.Simulation.Unity
{
    // Unity's objects that are off (notes/unity.md, "Objects that are off"). Where the game's simulated C# turns an
    // object off, the schema has UnityEngine.InactiveSelf, the component an entity has while its object's own flag is
    // off (`activeSelf` false), and a shown GameObject's own flag is what its entity's is, on every machine: turned off
    // and on as the simulation turns it, once placed, written only where it differs. Unity's hierarchy does the rest,
    // as the entities under it are under its GameObject. A GameObject first shown for an entity that is off is not
    // woken, so its scripts' Awake and OnEnable run as the entity is first turned on, as Unity's do. Where the game
    // turns nothing off, the schema has no such component and none of this runs.
    public sealed unsafe partial class PurrRunner
    {
        // The schema's UnityEngine.InactiveSelf, read from the match from its binding on; -1 where it has none
        int inactiveSelfType = -1;

        // Whether the build has parts of bodies (Box3D.Part, Box2D.Part: a collider of an object under a PurrRigidbody),
        // whose objects the simulation turns off are looked at as they go off (PartsOff)
        bool partsBaked;

        void ActiveBound()
        {
            inactiveSelfType = Schema?.TypeIndex("UnityEngine.InactiveSelf") ?? -1;
            if (inactiveSelfType >= 0) asked[ownerOf[inactiveSelfType]] = true;
            partsBaked = Schema != null && (Schema.TypeIndex("Box3D.Part") >= 0 || Schema.TypeIndex("Box2D.Part") >= 0);
        }

        // Whether the packet's entity at `row` is off: its own flag
        bool EntityOff(int row)
        {
            return inactiveSelfType >= 0 && row >= 0 && Row(inactiveSelfType, row) >= 0;
        }

        // Each shown GameObject on or off as its entity is
        void ActivePlaced(int count)
        {
            if (inactiveSelfType < 0) return;
            for (var i = 0; i < count; i++)
            {
                var view = byRow[i];
                if (view == null || view.Waking) continue;
                var on = Row(inactiveSelfType, i) < 0;
                var turned = view.ActiveKnown && view.ActiveWas == on; // The entity's flag stayed since the last frame
                view.ActiveKnown = true;
                view.ActiveWas = on;
                if (view.gameObject.activeSelf == on) continue;
                if (turned) TurnedBack(view.gameObject, on);
                if (!on && partsBaked) PartsOff(view.gameObject);
                view.gameObject.SetActive(on);
            }
        }

        // An entity's GameObject turned on or off by code outside the simulation (a [View], a `View(...)`, plain C#),
        // which the runner turns back to its entity's flag: said once a name, so a prefab's many copies say it once
        System.Collections.Generic.HashSet<string> turnedSaid;

        void TurnedBack(global::UnityEngine.GameObject shown, bool on)
        {
            turnedSaid ??= new System.Collections.Generic.HashSet<string>();
            if (!turnedSaid.Add(shown.name)) return;
            global::UnityEngine.Debug.LogWarning(
                $"Purr: {shown.name} was turned {(on ? "off" : "on")} outside the simulation (by a [View], a View(...) or plain C#), " +
                $"and the runner turned it back {(on ? "on" : "off")}: it shows an entity, and the match decides whether an entity's " +
                "object is active, the same on every machine. Turn it in the simulation's code (`gameObject.SetActive(false);` " +
                "in a [Simulate], [On] or [Command] method); for what only this machine shows, turn a child object that is not " +
                "an entity", shown);
        }

        // ---------------------------------------------------------------------------------------------------------------
        // A collider in the body of a PurrRigidbody above the object the simulation turns off (on it, or under it): the
        // packages take a part's shapes out of the world only with its body, so the simulation keeps the collider in the
        // body while it is off, touching and weighing, where Unity takes it out (notes/csharp-front-end.md, physics gap 1).
        // Said once for each object turned so, as it first goes off, with what to write; the build says the same of one
        // saved off (compiler/cli/unity_active.inc, active_part). Looked at only in a frame that turns an object off, and
        // each kind only where the project has its module (a project with neither has no parts to bake).

#if PURR_UNITY_PHYSICS
        readonly System.Collections.Generic.List<global::UnityEngine.Collider> partColliders = new System.Collections.Generic.List<global::UnityEngine.Collider>();
#endif
#if PURR_UNITY_PHYSICS2D
        readonly System.Collections.Generic.List<global::UnityEngine.Collider2D> partColliders2D = new System.Collections.Generic.List<global::UnityEngine.Collider2D>();
#endif
        System.Collections.Generic.HashSet<global::UnityEngine.GameObject> partsSaid;

        internal void PartsOff(global::UnityEngine.GameObject turned)
        {
            if (partsSaid != null && partsSaid.Contains(turned)) return;
            var above = turned.transform;
#if PURR_UNITY_PHYSICS
            turned.GetComponentsInChildren(false, partColliders);
            foreach (var collider in partColliders)
            {
                var body = PurrBodyClass != null ? collider.GetComponentInParent(PurrBodyClass) : null;
                if (body != null && !body.transform.IsChildOf(above))
                {
                    PartSaid(turned, collider, body.gameObject, "Collider");
                    return;
                }
            }
#endif
#if PURR_UNITY_PHYSICS2D
            turned.GetComponentsInChildren(false, partColliders2D);
            foreach (var collider in partColliders2D)
            {
                var body = PurrBody2DClass != null ? collider.GetComponentInParent(PurrBody2DClass) : null;
                if (body != null && !body.transform.IsChildOf(above))
                {
                    PartSaid(turned, collider, body.gameObject, "Collider2D");
                    return;
                }
            }
#endif
        }

        void PartSaid(global::UnityEngine.GameObject turned, global::UnityEngine.Component collider, global::UnityEngine.GameObject body, string kind)
        {
            partsSaid ??= new System.Collections.Generic.HashSet<global::UnityEngine.GameObject>();
            partsSaid.Add(turned);
            var whose = collider.gameObject == turned ? "its " + kind : collider.gameObject.name + "'s " + kind + " under it";
            global::UnityEngine.Debug.LogWarning(
                $"Purr: the simulation turned {turned.name} off, and {whose} is in the body of {body.name}'s PurrRigidbody{(kind == "Collider2D" ? "2D" : "")} above it: " +
                "the simulation keeps that collider in the body while the object is off, where it touches and weighs, and Unity " +
                $"takes it out. Where it must stop touching, turn the collider off as well, in a class of that object's own " +
                $"(`GetComponent<{kind}>().enabled = false;`), which leaves its mass in the body", turned);
        }
    }
}
