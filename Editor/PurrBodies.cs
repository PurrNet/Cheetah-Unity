using System;
using System.Collections.Generic;
using System.Linq;
using PurrNet.Simulation.Unity;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PurrNet.Simulation.Editor
{
    // "Make bodies simulated": a right-click on an object in the Hierarchy (PurrNet Simulation > Make Bodies Simulated,
    // which Unity lists in its GameObject menu too), and a right-click on a Rigidbody, a Rigidbody2D or a joint of
    // Unity's in the Inspector (Make Simulated (PurrRigidbody)), which makes that object's alone. The match's body
    // is the package's PurrRigidbody (PurrRigidbody2D), and what holds one the package's joint of Unity's name
    // (PurrHingeJoint...): Unity's own Rigidbody and joints are Unity's physics'. This makes an object's, and those of
    // the objects under it, the package's: each of Unity's is replaced by the package's of its name with its values,
    // a joint's Connected Body the body's replacement. What is on an object with UnityOnlyPhysics, or under one, is left
    // Unity's. A rig is made whole: the body a joint holds its own to and the joints of the scene that hold to a body
    // made are made with them, so a Connected Body is never lost. A field of a script that names a Rigidbody replaced is
    // not followed: its type is Unity's, and the code that reads it is to name the PurrRigidbody.
    // notes/unity/purr-joints.md.
    public static class PurrBodies
    {
        const string ObjectMenu = "GameObject/PurrNet Simulation/Make Bodies Simulated";

        // Unity's kinds that have one of the package's of the name, the bodies first: a joint requires its body
        static readonly string[] Bodies = { "Rigidbody", "Rigidbody2D" };
        static readonly string[] Joints =
        {
            "HingeJoint", "FixedJoint", "SpringJoint", "CharacterJoint", "ConfigurableJoint",
            "HingeJoint2D", "FixedJoint2D", "DistanceJoint2D", "SpringJoint2D", "SliderJoint2D", "WheelJoint2D", "FrictionJoint2D",
        };

        // The package's component of one of Unity's, by its name: the editor's assembly is built without the game's API,
        // which has them where the project has Unity's physics modules
        static Type TwinOf(Type unitys)
        {
            if (unitys.Namespace != "UnityEngine") return null;
            return Type.GetType("PurrNet.Simulation.Purr" + unitys.Name + ", PurrNet.Simulation.Api");
        }

        // The objects selected, and all under them. Under GameObject, so that a right-click in the Hierarchy has it
        [MenuItem(ObjectMenu, false, 20)]
        static void MakeSelected(MenuCommand command)
        {
            // A right-click in the Hierarchy calls this once for each object selected: the first's call makes them all
            if (command.context != null && Selection.objects.Length > 1 && command.context != Selection.objects[0]) return;
            var made = MakeSimulated(Selection.gameObjects, true);
            Debug.Log(made == 0
                ? "Purr: nothing selected has a Rigidbody, a Rigidbody2D or a joint of Unity's that isn't under UnityOnlyPhysics"
                : $"Purr: {made} of Unity's bodies and joints on the selected objects, and on those their joints hold them to, are now the package's (PurrRigidbody, PurrHingeJoint...). Undo brings them back");
        }

        [MenuItem(ObjectMenu, true)]
        static bool CanMakeSelected() => Selection.gameObjects.Length > 0;

        // One component's own menu in the Inspector (a right-click on its header): its object's bodies and joints, and
        // what those joints hold it to, and nothing under it
        [MenuItem("CONTEXT/Rigidbody/Make Simulated (PurrRigidbody)")]
        [MenuItem("CONTEXT/Rigidbody2D/Make Simulated (PurrRigidbody2D)")]
        [MenuItem("CONTEXT/HingeJoint/Make Simulated (PurrHingeJoint)")]
        [MenuItem("CONTEXT/FixedJoint/Make Simulated (PurrFixedJoint)")]
        [MenuItem("CONTEXT/SpringJoint/Make Simulated (PurrSpringJoint)")]
        [MenuItem("CONTEXT/CharacterJoint/Make Simulated (PurrCharacterJoint)")]
        [MenuItem("CONTEXT/ConfigurableJoint/Make Simulated (PurrConfigurableJoint)")]
        [MenuItem("CONTEXT/HingeJoint2D/Make Simulated (PurrHingeJoint2D)")]
        [MenuItem("CONTEXT/FixedJoint2D/Make Simulated (PurrFixedJoint2D)")]
        [MenuItem("CONTEXT/DistanceJoint2D/Make Simulated (PurrDistanceJoint2D)")]
        [MenuItem("CONTEXT/SpringJoint2D/Make Simulated (PurrSpringJoint2D)")]
        [MenuItem("CONTEXT/SliderJoint2D/Make Simulated (PurrSliderJoint2D)")]
        [MenuItem("CONTEXT/WheelJoint2D/Make Simulated (PurrWheelJoint2D)")]
        [MenuItem("CONTEXT/FrictionJoint2D/Make Simulated (PurrFrictionJoint2D)")]
        static void MakeThis(MenuCommand command)
        {
            // (several objects inspected call this for each, and one a joint brought is made already)
            if (!(command.context is Component of) || of == null) return;
            var name = of.name;
            var made = MakeSimulatedOn(of.gameObject, true);
            if (made > 0)
                Debug.Log($"Purr: {made} of Unity's bodies and joints on {name}, and on what its joints hold it to, are now the package's (PurrRigidbody, PurrHingeJoint...). Undo brings them back");
        }

        [MenuItem("CONTEXT/Rigidbody/Make Simulated (PurrRigidbody)", true)]
        [MenuItem("CONTEXT/Rigidbody2D/Make Simulated (PurrRigidbody2D)", true)]
        [MenuItem("CONTEXT/HingeJoint/Make Simulated (PurrHingeJoint)", true)]
        [MenuItem("CONTEXT/FixedJoint/Make Simulated (PurrFixedJoint)", true)]
        [MenuItem("CONTEXT/SpringJoint/Make Simulated (PurrSpringJoint)", true)]
        [MenuItem("CONTEXT/CharacterJoint/Make Simulated (PurrCharacterJoint)", true)]
        [MenuItem("CONTEXT/ConfigurableJoint/Make Simulated (PurrConfigurableJoint)", true)]
        [MenuItem("CONTEXT/HingeJoint2D/Make Simulated (PurrHingeJoint2D)", true)]
        [MenuItem("CONTEXT/FixedJoint2D/Make Simulated (PurrFixedJoint2D)", true)]
        [MenuItem("CONTEXT/DistanceJoint2D/Make Simulated (PurrDistanceJoint2D)", true)]
        [MenuItem("CONTEXT/SpringJoint2D/Make Simulated (PurrSpringJoint2D)", true)]
        [MenuItem("CONTEXT/SliderJoint2D/Make Simulated (PurrSliderJoint2D)", true)]
        [MenuItem("CONTEXT/WheelJoint2D/Make Simulated (PurrWheelJoint2D)", true)]
        [MenuItem("CONTEXT/FrictionJoint2D/Make Simulated (PurrFrictionJoint2D)", true)]
        static bool CanMakeThis(MenuCommand command) => command.context is Component of && of != null && TwinOf(of.GetType()) != null && !Kept(of);

        /// <summary>
        /// Replaces Unity's Rigidbody, Rigidbody2D and joints on <paramref name="root"/> and under it by the package's
        /// of the same names, with their values, but those under a UnityOnlyPhysics; and with them the bodies their
        /// joints hold them to and the joints of the scene that hold to them, so that no joint is left holding to
        /// nothing. How many were replaced.
        /// </summary>
        public static int MakeSimulated(GameObject root, bool undo = false) => MakeSimulated(new[] { root }, undo);

        /// <summary>The same of several objects.</summary>
        public static int MakeSimulated(IReadOnlyList<GameObject> roots, bool undo = false) => Make(roots, undo, true);

        // One object's own, and nothing under it: what a component's menu makes
        internal static int MakeSimulatedOn(GameObject one, bool undo = false) => Make(new[] { one }, undo, false);

        static int Make(IReadOnlyList<GameObject> roots, bool undo, bool under)
        {
            List<Component> bodies = new List<Component>(), joints = new List<Component>();
            foreach (var root in roots)
            {
                if (root == null) continue;
                Of(root, Bodies, bodies, under);
                Of(root, Joints, joints, under);
            }
            if (bodies.Count == 0 && joints.Count == 0) return 0;
            Joined(roots, bodies, joints);
            // Each body's replacement first, so a joint's Connected Body finds the one it is to name
            var replaced = new Dictionary<UnityEngine.Object, Component>();
            foreach (var body in bodies) replaced[body] = Replacement(body, undo, true);
            foreach (var joint in joints) replaced[joint] = Replacement(joint, undo, false);
            var made = 0;
            foreach (var pair in replaced)
            {
                if (pair.Value == null) continue;
                Copy((Component)pair.Key, pair.Value, replaced);
                // A Rigidbody's own Inertia Tensor is the one value the package's has no field for
                var tensor = new SerializedObject(pair.Key).FindProperty("m_ImplicitTensor");
                if (tensor != null && tensor.propertyType == SerializedPropertyType.Boolean && !tensor.boolValue)
                    Debug.LogWarning($"Purr: {pair.Key.name}'s Rigidbody had its own Inertia Tensor, which the simulation doesn't carry: its PurrRigidbody turns as its colliders make it, scaled to its mass, as Unity's Automatic Tensor does. " +
                                     "Shape the body by its colliders", pair.Value.gameObject);
            }
            // The joints go before the bodies they require
            foreach (var old in joints.Concat(bodies))
            {
                if (replaced[old] == null) continue;
                var blocking = RequiredBy(old);
                if (blocking != null)
                {
                    Debug.LogWarning($"Purr: {old.name}'s {old.GetType().Name} stays beside its {replaced[old].GetType().Name}: {blocking.GetType().Name} on the object requires it. " +
                                     $"Where {blocking.GetType().Name} is a simulated class, name the {replaced[old].GetType().Name} in its code (`GetComponent<{replaced[old].GetType().Name}>()`), and remove the {old.GetType().Name}", old.gameObject);
                    continue;
                }
                if (undo) Undo.DestroyObjectImmediate(old);
                else UnityEngine.Object.DestroyImmediate(old, true);
                made++;
            }
            return made;
        }

        // Whether a component is one of Unity's of the kinds named that the package has one for
        static bool Is(Component c, string[] kinds)
        {
            var type = c.GetType();
            return type.Namespace == "UnityEngine" && Array.IndexOf(kinds, type.Name) >= 0 && TwinOf(type) != null;
        }

        // Whether a UnityOnlyPhysics on its object or above it keeps it Unity's
        static bool Kept(Component c) => c.GetComponentInParent<UnityOnlyPhysics>(true) != null;

        /// <summary>
        /// Whether a component is a Static Rigidbody2D beside a CompositeCollider2D: Unity requires it of the composite
        /// and it moves nothing, so the object is the simulation's static scenery as it is, with no body of the
        /// package's (physics_unitys_own, compiler/cli/unity_physics.inc; notes/unity/physics2d-tilemaps.md).
        /// </summary>
        internal static bool HoldsAComposite(Component c) =>
            c is Rigidbody2D body && body.bodyType == RigidbodyType2D.Static && body.TryGetComponent<CompositeCollider2D>(out _);

        // Unity's components of the kinds named, on the object and (asked) under it, that no UnityOnlyPhysics keeps
        // Unity's
        static void Of(GameObject root, string[] kinds, List<Component> found, bool under)
        {
            foreach (var c in under ? root.GetComponentsInChildren<Component>(true) : root.GetComponents<Component>())
            {
                if (c == null || !Is(c, kinds) || Kept(c) || HoldsAComposite(c)) continue;
                if (!found.Contains(c)) found.Add(c); // (one object selected with one above it is read twice)
            }
        }

        // The body a joint of Unity's holds its own to (its Connected Body; a 2D joint's Connected Rigid Body), or null
        static Component Connected(Component joint)
        {
            var read = new SerializedObject(joint);
            return (read.FindProperty("m_ConnectedBody") ?? read.FindProperty("m_ConnectedRigidBody"))?.objectReferenceValue as Component;
        }

        // With them, what joints tie to them, until nothing more is: the body a joint among them holds to, each joint
        // of their scenes that holds to a body among them with its own body, and every joint on a body's object. A rig
        // is made whole: a joint of the package's names no body of Unity's, and one of Unity's whose Connected Body is
        // removed would hold to the world without a word. What UnityOnlyPhysics keeps is not brought, and is said
        static void Joined(IReadOnlyList<GameObject> roots, List<Component> bodies, List<Component> joints)
        {
            var others = new List<Component>(); // Unity's joints of the objects' scenes that aren't among them
            var scenes = new List<Scene>();
            foreach (var root in roots)
            {
                if (root == null || !root.scene.IsValid() || scenes.Contains(root.scene)) continue;
                scenes.Add(root.scene);
                foreach (var top in root.scene.GetRootGameObjects())
                {
                    foreach (var c in top.GetComponentsInChildren<Component>(true))
                    {
                        if (c != null && Is(c, Joints) && !joints.Contains(c)) others.Add(c);
                    }
                }
            }
            for (var more = true; more;)
            {
                more = false;
                for (var i = 0; i < joints.Count; i++)
                {
                    var to = Connected(joints[i]);
                    if (to == null || !Is(to, Bodies) || bodies.Contains(to) || Kept(to)) continue;
                    bodies.Add(to);
                    more = true;
                }
                for (var i = 0; i < bodies.Count; i++)
                {
                    foreach (var c in bodies[i].GetComponents<Component>())
                    {
                        if (c == null || !Is(c, Joints) || joints.Contains(c)) continue;
                        joints.Add(c);
                        others.Remove(c);
                        more = true;
                    }
                }
                for (var i = others.Count - 1; i >= 0; i--)
                {
                    var joint = others[i];
                    var to = Connected(joint);
                    if (to == null || !bodies.Contains(to)) continue;
                    others.RemoveAt(i);
                    if (Kept(joint))
                    {
                        Debug.LogWarning($"Purr: {joint.name}'s {joint.GetType().Name}, which UnityOnlyPhysics keeps Unity's, holds to nothing now: its Connected Body was {to.name}'s {to.GetType().Name}, which is made the package's. " +
                                         $"Keep {to.name} Unity's too (UnityOnlyPhysics), or remove the UnityOnlyPhysics above {joint.name}", joint.gameObject);
                        continue;
                    }
                    joints.Add(joint);
                    foreach (var c in joint.GetComponents<Component>())
                    {
                        if (c != null && Is(c, Bodies) && !bodies.Contains(c)) bodies.Add(c);
                    }
                    more = true;
                }
            }
        }

        // The package's component for one of Unity's, on the same object: the one the object has where a body has one
        // already (a class that requires it brought it), else added
        static Component Replacement(Component old, bool undo, bool one)
        {
            var twin = TwinOf(old.GetType());
            if (one && old.TryGetComponent(twin, out var had)) return had;
            return undo ? Undo.AddComponent(old.gameObject, twin) : old.gameObject.AddComponent(twin);
        }

        // A component on the object that requires `old` beside it, which Unity won't remove it under
        static Component RequiredBy(Component old)
        {
            foreach (var c in old.GetComponents<Component>())
            {
                if (c == null || c == old) continue;
                foreach (RequireComponent need in c.GetType().GetCustomAttributes(typeof(RequireComponent), true))
                {
                    foreach (var type in new[] { need.m_Type0, need.m_Type1, need.m_Type2 })
                    {
                        if (type != null && type.IsInstanceOfType(old)) return c;
                    }
                }
            }
            return null;
        }

        // Each value of `from` that `to` saves under the same name, as the package's components save Unity's
        static void Copy(Component from, Component to, Dictionary<UnityEngine.Object, Component> replaced)
        {
            var source = new SerializedObject(from);
            var target = new SerializedObject(to);
            var p = source.GetIterator();
            for (var enter = true; p.Next(enter); enter = p.propertyType == SerializedPropertyType.Generic && !p.isArray)
            {
                if (p.propertyType == SerializedPropertyType.Generic || p.propertyPath == "m_Script" || p.propertyPath == "m_GameObject") continue;
                // (Unity's editors before 6000.1 save a body's dampings as its drags)
                var q = target.FindProperty(p.propertyPath) ?? target.FindProperty(p.propertyPath switch
                {
                    "m_Drag" => "m_LinearDamping",
                    "m_LinearDrag" => "m_LinearDamping",
                    "m_AngularDrag" => "m_AngularDamping",
                    var other => other,
                });
                if (q == null) continue;
                switch (p.propertyType)
                {
                    case SerializedPropertyType.Float when q.propertyType == SerializedPropertyType.Float: q.doubleValue = p.doubleValue; break;
                    case SerializedPropertyType.Boolean when q.propertyType == SerializedPropertyType.Boolean: q.boolValue = p.boolValue; break;
                    case SerializedPropertyType.Boolean when Whole(q): q.intValue = p.boolValue ? 1 : 0; break;
                    case SerializedPropertyType.Integer:
                    case SerializedPropertyType.Enum:
                    case SerializedPropertyType.LayerMask:
                        if (q.propertyType == SerializedPropertyType.Boolean) q.boolValue = p.intValue != 0;
                        else if (Whole(q)) q.intValue = p.intValue;
                        break;
                    case SerializedPropertyType.Vector2 when q.propertyType == SerializedPropertyType.Vector2: q.vector2Value = p.vector2Value; break;
                    case SerializedPropertyType.Vector3 when q.propertyType == SerializedPropertyType.Vector3: q.vector3Value = p.vector3Value; break;
                    case SerializedPropertyType.Quaternion when q.propertyType == SerializedPropertyType.Quaternion: q.quaternionValue = p.quaternionValue; break;
                    case SerializedPropertyType.ObjectReference when q.propertyType == SerializedPropertyType.ObjectReference:
                        var named = p.objectReferenceValue;
                        // A body replaced is named by its replacement; one kept Unity's can't be the package's joint's
                        if (named != null && replaced.TryGetValue(named, out var twin)) q.objectReferenceValue = twin;
                        else if (!(named is Component other) || TwinOf(named.GetType()) == null || Array.IndexOf(Bodies, named.GetType().Name) < 0) q.objectReferenceValue = named;
                        // A body that isn't among those made: the package's beside it where its object has one already,
                        // else one UnityOnlyPhysics keeps (Joined brings any other)
                        else if (other.TryGetComponent(TwinOf(named.GetType()), out var beside)) q.objectReferenceValue = beside;
                        else
                            Debug.LogWarning($"Purr: {to.name}'s {to.GetType().Name} holds to nothing: its {p.displayName} was {other.name}'s {named.GetType().Name}, which UnityOnlyPhysics keeps Unity's, and a body of the match isn't joined to one of Unity's. " +
                                             $"Remove the UnityOnlyPhysics above {other.name}, or keep {to.name} Unity's too", to.gameObject);
                        break;
                }
            }
            target.ApplyModifiedPropertiesWithoutUndo();
            if (from is Behaviour was && to is Behaviour now) now.enabled = was.enabled;
        }

        static bool Whole(SerializedProperty p) =>
            p.propertyType == SerializedPropertyType.Integer || p.propertyType == SerializedPropertyType.Enum || p.propertyType == SerializedPropertyType.LayerMask;
    }
}
