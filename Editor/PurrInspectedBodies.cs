// A PurrRigidbody's and a PurrRigidbody2D's own fields in an Inspector in Play: what the match has of the body, as the
// bake wrote each from them (compiler/cli/unity_physics.inc and unity_physics2d.inc, which the table here is the other
// way round), and one changed there written into the match. A field the bake only reads as it makes the body is put
// back where it was, and said. notes/unity/inspect.md.

using System;
using System.Collections.Generic;
using System.Globalization;
using PurrNet.Simulation.Unity;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PurrNet.Simulation.Editor
{
    static unsafe class PurrInspectedBodies
    {
        // One number, flag or bit that Unity saves at `path`, and the match's field of it
        sealed class Setting
        {
            public string path;
            public int bit;            // The bit of it that this is, 0 for all of it
            public string type, field; // The match's
            public int axis;           // ...a vector's
            public Func<PurrValue, double, double> shown;   // What Unity saves for the match's value, from what is saved now
            public Func<PurrValue, double, double> written; // The match's value for what Unity saves
        }

        static Setting Same(string path, string type, string field, int axis = 0) => new Setting
        {
            path = path, type = type, field = field, axis = axis, shown = (v, had) => Get(v, axis), written = (v, now) => now,
        };

        static Setting Bit(string path, int bit, string type, string field) => new Setting
        {
            path = path, bit = bit, type = type, field = field, shown = (v, had) => Get(v, 0), written = (v, now) => now,
        };

        // Collision Detection, whose mode `fast` alone is a bullet: the others are one to the match, and stay as chosen
        static Setting Bullet(string type, int fast) => new Setting
        {
            path = "m_CollisionDetection", type = type, field = "bullet",
            shown = (v, had) => Get(v, 0) != 0 ? fast : had == fast ? 0 : had, written = (v, now) => now == fast ? 1 : 0,
        };

        const string Body = "Box3D.Body", Locks = "Box3D.BodySettings", Body2D = "Box2D.Body";

        static readonly Dictionary<string, Setting[]> Settings = new Dictionary<string, Setting[]>
        {
            ["PurrNet.Simulation.PurrRigidbody"] = new[]
            {
                Same("m_Mass", Body, "mass"),
                Same("m_LinearDamping", Body, "linearDamping"),
                Same("m_AngularDamping", Body, "angularDamping"),
                Same("m_ImplicitCom", Body, "automaticCenterOfMass"),
                Same("m_CenterOfMass.x", Body, "centerOfMass"),
                Same("m_CenterOfMass.y", Body, "centerOfMass", 1),
                Same("m_CenterOfMass.z", Body, "centerOfMass", 2),
                // A scale code gave it that isn't none is gravity on, and stays where the box is only looked at
                new Setting { path = "m_UseGravity", type = Body, field = "gravityScale", shown = (v, had) => Get(v, 0) != 0 ? 1 : 0, written = (v, now) => now == 0 ? 0 : Get(v, 0) != 0 ? Get(v, 0) : 1 },
                new Setting { path = "m_IsKinematic", type = Body, field = "type", shown = (v, had) => Get(v, 0) == Member(v, "Kinematic") ? 1 : 0, written = (v, now) => Member(v, now != 0 ? "Kinematic" : "Dynamic") },
                Bullet(Body, 2), // Continuous Dynamic
                Bit("m_Constraints", 2, Locks, "lockPositionX"),
                Bit("m_Constraints", 4, Locks, "lockPositionY"),
                Bit("m_Constraints", 8, Locks, "lockPositionZ"),
                Bit("m_Constraints", 16, Locks, "lockRotationX"),
                Bit("m_Constraints", 32, Locks, "lockRotationY"),
                Bit("m_Constraints", 64, Locks, "lockRotationZ"),
                Same("m_Rewind", Body, "rewind"),
            },
            ["PurrNet.Simulation.PurrRigidbody2D"] = new[]
            {
                // Unity's Dynamic, Kinematic, Static
                new Setting { path = "m_BodyType", type = Body2D, field = "type", shown = (v, had) => Get(v, 0) == Member(v, "Static") ? 2 : Get(v, 0) == Member(v, "Kinematic") ? 1 : 0, written = (v, now) => Member(v, now == 2 ? "Static" : now == 1 ? "Kinematic" : "Dynamic") },
                new Setting { path = "m_Simulated", type = Body2D, field = "paused", shown = (v, had) => Get(v, 0) != 0 ? 0 : 1, written = (v, now) => now != 0 ? 0 : 1 },
                Same("m_Mass", "Box2D.Weight", "mass"),
                Same("m_LinearDamping", Body2D, "linearDamping"),
                Same("m_AngularDamping", Body2D, "angularDamping"),
                Same("m_GravityScale", Body2D, "gravityScale"),
                Bullet(Body2D, 1), // Continuous
                Bit("m_Constraints", 1, Body2D, "lockPositionX"),
                Bit("m_Constraints", 2, Body2D, "lockPositionY"),
                Bit("m_Constraints", 4, Body2D, "fixedRotation"),
                Same("m_Rewind", Body2D, "rewind"),
            },
        };

        internal static bool Is(Component one) => Settings.ContainsKey(one.GetType().FullName);

        static double Get(PurrValue v, int axis)
        {
            switch (v.type.kind)
            {
                case PurrValueType.Kind.Float: return BitConverter.ToSingle(v.bytes, axis * 4);
                case PurrValueType.Kind.Bool: return v.bytes[0];
                default: // An enum
                    var whole = 0;
                    for (var i = v.bytes.Length - 1; i >= 0; i--) whole = (whole << 8) | v.bytes[i];
                    return whole;
            }
        }

        static void Set(PurrValue v, int axis, double to)
        {
            if (v.type.kind == PurrValueType.Kind.Float) BitConverter.GetBytes((float)to).CopyTo(v.bytes, axis * 4);
            else
            {
                for (var i = 0; i < v.bytes.Length; i++) v.bytes[i] = (byte)((int)to >> (i * 8));
            }
        }

        static double Member(PurrValue v, string name)
        {
            var e = v.type.@enum;
            return e.values[Array.IndexOf(e.members, name)];
        }

        // What a setting is saved as, as a number
        static double Saved(SerializedProperty p) => p.propertyType == SerializedPropertyType.Boolean ? p.boolValue ? 1 : 0 : p.propertyType == SerializedPropertyType.Float ? p.floatValue : p.intValue;

        static void Save(SerializedProperty p, double to)
        {
            if (Saved(p) == to) return;
            if (p.propertyType == SerializedPropertyType.Boolean) p.boolValue = to != 0;
            else if (p.propertyType == SerializedPropertyType.Float) p.floatValue = (float)to;
            else p.intValue = (int)to;
        }

        static PurrValueTypes types;

        // Has the component hold what the frame has of the body
        internal static void Fill(Component one, PurrEntity view)
        {
            var runner = view.Runner;
            if (runner == null || runner.Schema == null) return;
            if (types == null || types.schema != runner.Schema) types = new PurrValueTypes(runner.Schema);
            var serialized = new SerializedObject(one);
            foreach (var setting in Settings[one.GetType().FullName])
            {
                var type = runner.Schema.TypeIndex(setting.type);
                var f = type >= 0 ? runner.Schema.Type(type).Field(setting.field) : null;
                var p = serialized.FindProperty(setting.path);
                if (f == null || p == null) continue;
                var row = runner.RowOf(type, view.Row);
                // The build gives a body what locks it only where something does: without it, nothing is locked
                if (row < 0 && setting.bit == 0) continue;
                double to = 0;
                if (row >= 0) to = setting.shown(PurrValue.Read(types, types.Of(f), runner.Packet.Row((uint)type, row, out _) + f.offset, runner.Packet), Saved(p));
                if (setting.bit != 0)
                {
                    var bits = (int)Saved(p);
                    to = to != 0 ? bits | setting.bit : bits & ~setting.bit;
                }
                Save(p, to);
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        // Writes what was changed of the component into the match; what can't be is as it was, and said
        internal static void Write(Component one, PurrEntity view, UndoPropertyModification changed)
        {
            var path = changed.currentValue.propertyPath;
            var p = new SerializedObject(one).FindProperty(path);
            var why = "the simulation only reads it when it makes the body. Set it outside Play";
            var done = false;
            foreach (var setting in Settings[one.GetType().FullName])
            {
                if (setting.path != path || p == null) continue;
                var type = view.Runner.Schema.TypeIndex(setting.type);
                var f = type >= 0 ? view.Runner.Schema.Type(type).Field(setting.field) : null;
                why = "the game was built without this physics. Set it outside Play";
                if (done = f != null && PurrInspectedEdits.Write(one, view, type, f, view.Local, v =>
                {
                    var now = Saved(p);
                    if (setting.bit != 0) now = ((int)now & setting.bit) != 0 ? 1 : 0;
                    Set(v, setting.axis, setting.written(v, now));
                    return null;
                }, out why)) continue;
                break;
            }
            if (done) return;
            Debug.LogWarning($"purr: {p?.displayName ?? path} of {one.name}'s {one.GetType().Name} wasn't changed in the match: {why}", one);
            Restore(one, changed.previousValue);
        }

        static void Restore(Object of, PropertyModification was)
        {
            var serialized = new SerializedObject(of);
            var p = was != null ? serialized.FindProperty(was.propertyPath) : null;
            if (p == null) return;
            if (p.propertyType == SerializedPropertyType.ObjectReference) p.objectReferenceValue = was.objectReference;
            else if (double.TryParse(was.value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)) Save(p, number);
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
