using System;
using System.Collections.Generic;
using PurrNet.Simulation.Unity;
using UnityEditor;
using UnityEngine;

namespace PurrNet.Simulation.Editor
{
    // The state the editor's inspector shows, indexed once a frame: the inspected packet's entities with the components
    // each has, the match's singletons and this machine's own, and what each local part holds. Drawn by the Simulation
    // section of a selected object's Inspector (PurrInspectorSection) and by the World window (PurrWorldWindow).
    // notes/unity/inspect.md.
    internal sealed unsafe class PurrInspection
    {
        internal struct Part
        {
            public int type;      // The component's (or singleton's) type
            public int local;     // ...its local part's, -1 for none
            public byte* value;   // Its value in the packet, null for none (a local part alone)
            public byte* locals;  // ...and its local fields', null for none
        }

        public PurrRunner runner;
        public PurrPacket packet;
        public PurrSchema schema;
        public PurrValueTypes types;
        public readonly List<List<Part>> entities = new List<List<Part>>(); // By the packet's entity
        public readonly List<Part> singletons = new List<Part>();          // The match's
        public readonly List<Part> localSingletons = new List<Part>();     // This machine's own
        readonly Dictionary<PurrEntityId, int> places = new Dictionary<PurrEntityId, int>();

        static PurrInspection last;
        static int lastFrame = -1;

        // The runner's state this frame: null outside Play or a running game
        public static PurrInspection Now()
        {
            var runner = PurrRunner.Current;
            if (!Application.isPlaying || runner == null || !runner.Running) return null;
            var frame = Time.frameCount;
            if (last != null && lastFrame == frame && last.runner == runner) return last;
            var packet = runner.Inspect();
            if (packet == null) return null;
            lastFrame = frame;
            if (last == null || last.schema != runner.Schema) last = new PurrInspection { schema = runner.Schema, types = new PurrValueTypes(runner.Schema) };
            last.runner = runner;
            last.Index(packet);
            return last;
        }

        // Read again at the next Now, after a change
        public static void Again()
        {
            lastFrame = -1;
            PurrRunner.Current?.InspectAgain();
        }

        void Index(PurrPacket p)
        {
            packet = p;
            places.Clear();
            singletons.Clear();
            localSingletons.Clear();
            while (entities.Count < p.EntityCount) entities.Add(new List<Part>());
            for (var i = 0; i < entities.Count; i++) entities[i].Clear();
            for (var i = 0; i < p.EntityCount; i++)
            {
                var row = p.Entity(i);
                if (!row.Local) places[new PurrEntityId { birth = row.Birth, lineage = row.Lineage }] = i; // A local entity's handle is its own world's
            }
            var matchSingletons = new HashSet<int>(schema.singletons);
            for (var t = 0; t < schema.types.Length; t++)
            {
                var laid = schema.types[t];
                if (PurrValueGUI.Hidden(laid.name)) continue;
                if (laid.kind == "component")
                {
                    var count = p.Rows((uint)t, out var stride, out var rows, out var values);
                    for (var r = 0; r < count; r++)
                    {
                        if (rows[r] >= (uint)p.EntityCount) continue;
                        entities[(int)rows[r]].Add(new Part { type = t, local = laid.local, value = values + r * stride });
                    }
                    if (laid.local < 0) continue;
                    var localCount = p.Rows((uint)laid.local, out var localStride, out var localRows, out var localValues, true);
                    for (var r = 0; r < localCount; r++)
                    {
                        if (localRows[r] >= (uint)p.EntityCount) continue;
                        var parts = entities[(int)localRows[r]];
                        var found = false;
                        for (var k = 0; k < parts.Count && !found; k++)
                        {
                            if (parts[k].type != t) continue;
                            var part = parts[k];
                            part.locals = localValues + r * localStride;
                            parts[k] = part;
                            found = true;
                        }
                        if (!found) parts.Add(new Part { type = t, local = laid.local, locals = localValues + r * localStride });
                    }
                }
                else if (laid.kind == "singleton" || laid.kind == "struct")
                {
                    var value = p.Singleton((uint)t, out _);
                    var locals = laid.local >= 0 ? p.Singleton((uint)laid.local, out _, true) : null;
                    if (value == null && locals == null) continue;
                    var part = new Part { type = t, local = laid.local, value = value, locals = locals };
                    if (matchSingletons.Contains(t)) singletons.Add(part);
                    else localSingletons.Add(part);
                }
            }
        }

        // Where the match's entity is among the packet's, -1 for none
        public int PlaceOf(PurrEntityId id)
        {
            return places.TryGetValue(id, out var i) ? i : -1;
        }

        public int PlaceOfLocal(PurrLocalEntityId id)
        {
            if (id.IsNull) return -1;
            for (var i = 0; i < packet.EntityCount; i++)
            {
                var row = packet.Entity(i);
                if (row.Local && row.Birth == id.birth && row.Lineage == id.lineage) return i;
            }
            return -1;
        }

        // The field `f` of a part's value, or of its local fields: null where the packet hasn't them
        public PurrValue Read(Part part, bool local, PurrSchemaField f)
        {
            var at = local ? part.locals : part.value;
            return at == null ? null : PurrValue.Read(types, types.Of(f), at + f.offset, packet);
        }

        // A type's name as a developer wrote it: its last part ("UnityEngine.Game.Enemy" is Enemy)
        public string Name(int type)
        {
            var name = schema.types[type].name;
            var dot = name.LastIndexOf('.');
            return dot >= 0 ? name.Substring(dot + 1) : name;
        }

        // Whether this machine can change the match's state: it runs the match, and no recording shows
        public bool MatchEditable(out string why)
        {
            why = "";
            if (runner.Travel.state == PurrTravelState.Replay)
            {
                why = "A recording shows: its ticks are as they were played";
                return false;
            }
            if (runner.Status.server == 0)
            {
                why = "Another machine runs the match: change it there";
                return false;
            }
            if (runner.Travel.followed != 0)
            {
                why = "This match is followed, not run, here";
                return false;
            }
            return true;
        }

        // ---- Drawing ----

        // An entity's components, each a foldout of its fields: the match's fields changed through the server, this
        // machine's at once
        public void DrawEntity(int place, string path)
        {
            if ((uint)place >= (uint)packet.EntityCount) return;
            var row = packet.Entity(place);
            var matchEditable = MatchEditable(out var why);
            var parts = entities[place];
            if (parts.Count == 0) EditorGUILayout.LabelField(" ", "No components");
            foreach (var part in parts)
            {
                // What the change callbacks use, apart from the part (it holds pointers)
                int type = part.type, localType = part.local;
                ulong birth = row.Birth, lineage = row.Lineage;
                var local = row.Local;
                var name = Name(part.type);
                if (!PurrValueGUI.Foldout($"{path}/{part.type}", name, schema.types[part.type].name, true)) continue;
                EditorGUI.indentLevel++;
                if (part.value != null)
                {
                    // A local entity's components are all this machine's
                    var editable = row.Local || matchEditable;
                    DrawFields(part.type, part.value, $"{path}/{part.type}", editable, row.Local ? "" : why, (offset, bytes) =>
                        local ? runner.SetLocalField(type, offset, birth, lineage, bytes)
                              : runner.SetMatchField(type, offset, new PurrEntityId { birth = birth, lineage = lineage }, bytes));
                }
                if (part.locals != null && part.local >= 0)
                {
                    if (PurrValueGUI.Foldout($"{path}/{part.type}/local", "Local (this machine)", "Its [Local] fields: this machine's own, never sent or rolled back", true))
                    {
                        EditorGUI.indentLevel++;
                        DrawFields(part.local, part.locals, $"{path}/{part.type}/local", true, "", (offset, bytes) =>
                            runner.SetLocalField(localType, offset, birth, lineage, bytes));
                        EditorGUI.indentLevel--;
                    }
                }
                EditorGUI.indentLevel--;
            }
        }

        // A singleton: the match's fields and its local ones
        public void DrawSingleton(Part part, bool local, string path)
        {
            var matchEditable = MatchEditable(out var why);
            int type = part.type, localType = part.local;
            if (part.value != null)
            {
                DrawFields(part.type, part.value, path, local || matchEditable, local ? "" : why, (offset, bytes) =>
                    local ? runner.SetLocalField(type, offset, 0, 0, bytes) : runner.SetMatchField(type, offset, default, bytes));
            }
            if (part.locals != null && part.local >= 0 && PurrValueGUI.Foldout(path + "/local", "Local (this machine)", null, true))
            {
                EditorGUI.indentLevel++;
                DrawFields(part.local, part.locals, path + "/local", true, "", (offset, bytes) => runner.SetLocalField(localType, offset, 0, 0, bytes));
                EditorGUI.indentLevel--;
            }
        }

        // Each field of the type `type` at `value`; one changed is written by `write` (its offset, and the field written
        // as purr_embed_*_field takes one), which says whether it was taken
        void DrawFields(int type, byte* value, string path, bool editable, string why, Func<uint, byte[], bool> write)
        {
            var laid = schema.types[type];
            foreach (var f in laid.fields)
            {
                if (PurrValueGUI.Hidden(f.name) || f.offset + f.size > laid.size) continue;
                var t = types.Of(f);
                var v = PurrValue.Read(types, t, value + f.offset, packet);
                var label = PurrValueGUI.Nice(f.name);
                var changed = PurrValueGUI.Draw(label, v, $"{path}.{f.name}", types, runner, editable);
                if (!editable && !string.IsNullOrEmpty(why) && Event.current.type == EventType.Repaint)
                {
                    var rect = GUILayoutUtility.GetLastRect();
                    GUI.Label(rect, new GUIContent("", why));
                }
                if (!changed) continue;
                if (!write(f.offset, v.Write()))
                {
                    Debug.LogWarning($"Purr: {laid.name}.{f.name} wasn't changed: {(editable ? "the game took none of it (a value of another build, or one it can't hold)" : why)}");
                }
                Again();
                GUI.changed = true;
            }
        }
    }
}
