using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PurrNet.Simulation.Unity;
using UnityEditor;
using UnityEngine;

namespace PurrNet.Simulation.Editor
{
    // A value of the game's, read from the inspected packet (PurrRunner.Inspect) as the schema lays it out, drawn as the
    // Inspector draws fields, and written back as purr_embed_match_field and purr_embed_local_field take one: its bytes,
    // then its text and containers (a u32 count, an {offset, length} each, their bytes), each held as its entry's place
    // + 1, 0 for empty, 0xFFFFFFFF for one left as it is. notes/unity/inspect.md.
    internal sealed class PurrValueType
    {
        internal enum Kind { Int, UInt, Long, Float, Double, Bool, Byte, Short, Char, Enum, Struct, Text, Entity, List, Map, Set, Grid, Plain }

        public Kind kind;
        public string name;   // As the schema names it
        public int dim = 1;   // Numbers: how many
        public uint size;     // Its bytes in a value
        public int @struct = -1; // A struct's type index
        public PurrSchemaEnum @enum;
        public PurrValueType element, key, value; // A list's, a map's or a set's

        public bool Number => kind <= Kind.Char;
        public bool Holds => kind == Kind.Text || kind == Kind.List || kind == Kind.Map || kind == Kind.Set || kind == Kind.Grid;
    }

    // The types of one schema, by name, made as they're first asked for
    internal sealed class PurrValueTypes
    {
        public readonly PurrSchema schema;
        readonly Dictionary<string, PurrValueType> byName = new Dictionary<string, PurrValueType>();
        readonly Dictionary<string, PurrSchemaEnum> enums = new Dictionary<string, PurrSchemaEnum>();
        readonly Dictionary<string, uint> enumSizes = new Dictionary<string, uint>();
        // What a field holding text, a list, a map or a grid takes: as the schema's fields say
        uint textSize = 8, listSize = 8, mapSize = 8, gridSize = 8;

        public PurrValueTypes(PurrSchema schema)
        {
            this.schema = schema;
            foreach (var e in schema.enums) enums[e.name] = e;
            foreach (var t in schema.types)
            {
                foreach (var f in t.fields)
                {
                    switch (f.kind)
                    {
                        case "text": textSize = f.size; break;
                        case "list": listSize = f.size; break;
                        case "map": mapSize = f.size; break;
                        case "grid": gridSize = f.size; break;
                        case "enum": enumSizes[Bare(f.type)] = f.size; break;
                    }
                }
            }
        }

        // A field's type
        public PurrValueType Of(PurrSchemaField f)
        {
            var t = Named(f.type);
            if (t.size == 0 || t.kind == PurrValueType.Kind.Plain) t = Sized(t, f.size);
            return t;
        }

        static PurrValueType Sized(PurrValueType t, uint size)
        {
            if (t.size == size) return t;
            return new PurrValueType { kind = t.kind, name = t.name, dim = t.dim, size = size, @struct = t.@struct, @enum = t.@enum, element = t.element, key = t.key, value = t.value };
        }

        // "Map<int, Entity>#map-order-2" is a Map<int, Entity>
        static string Bare(string name)
        {
            var hash = name.IndexOf('#');
            return (hash >= 0 ? name.Substring(0, hash) : name).Trim();
        }

        public PurrValueType Named(string full)
        {
            var name = Bare(full);
            if (byName.TryGetValue(name, out var had)) return had;
            var t = Make(name);
            byName[name] = t;
            return t;
        }

        PurrValueType Make(string name)
        {
            var open = name.IndexOf('<');
            if (open > 0 && name.EndsWith(">"))
            {
                var outer = name.Substring(0, open);
                var args = Split(name.Substring(open + 1, name.Length - open - 2));
                switch (outer)
                {
                    case "List":
                        return new PurrValueType { kind = PurrValueType.Kind.List, name = name, size = listSize, element = Named(args[0]) };
                    case "Map":
                        return new PurrValueType { kind = PurrValueType.Kind.Map, name = name, size = mapSize, key = Named(args[0]), value = Named(args.Count > 1 ? args[1] : "int") };
                    case "Set":
                        return new PurrValueType { kind = PurrValueType.Kind.Set, name = name, size = mapSize, key = Named(args[0]) };
                    case "Grid2":
                    case "Grid3":
                        return new PurrValueType { kind = PurrValueType.Kind.Grid, name = name, size = gridSize };
                }
            }
            switch (name)
            {
                case "string": return new PurrValueType { kind = PurrValueType.Kind.Text, name = name, size = textSize };
                case "Entity":
                case "LocalEntity": return new PurrValueType { kind = PurrValueType.Kind.Entity, name = name, size = 16 };
                case "PlayerID": return new PurrValueType { kind = PurrValueType.Kind.UInt, name = name, size = 4 };
                case "bool": return new PurrValueType { kind = PurrValueType.Kind.Bool, name = name, size = 1 };
                case "byte": return new PurrValueType { kind = PurrValueType.Kind.Byte, name = name, size = 1 };
                case "short": return new PurrValueType { kind = PurrValueType.Kind.Short, name = name, size = 2 };
                case "char": return new PurrValueType { kind = PurrValueType.Kind.Char, name = name, size = 4 };
                case "uint": return new PurrValueType { kind = PurrValueType.Kind.UInt, name = name, size = 4 };
                case "long": return new PurrValueType { kind = PurrValueType.Kind.Long, name = name, size = 8 };
                case "double": return new PurrValueType { kind = PurrValueType.Kind.Double, name = name, size = 8 };
                case "quaternion":
                case "Color": return new PurrValueType { kind = PurrValueType.Kind.Float, name = name, dim = 4, size = 16 };
            }
            foreach (var (prefix, kind, each) in Vectors)
            {
                if (!name.StartsWith(prefix, StringComparison.Ordinal)) continue;
                var rest = name.Substring(prefix.Length);
                var dim = rest.Length == 0 ? 1 : rest.Length == 1 && rest[0] >= '2' && rest[0] <= '4' ? rest[0] - '0' : 0;
                if (dim > 0) return new PurrValueType { kind = kind, name = name, dim = dim, size = (uint)(dim * each) };
            }
            if (enums.TryGetValue(name, out var e))
            {
                return new PurrValueType { kind = PurrValueType.Kind.Enum, name = name, @enum = e, size = enumSizes.TryGetValue(name, out var s) ? s : 4 };
            }
            var index = schema.TypeIndex(name);
            if (index >= 0) return new PurrValueType { kind = PurrValueType.Kind.Struct, name = name, @struct = index, size = schema.types[index].size };
            return new PurrValueType { kind = PurrValueType.Kind.Plain, name = name };
        }

        static readonly (string, PurrValueType.Kind, int)[] Vectors =
        {
            ("int", PurrValueType.Kind.Int, 4), ("float", PurrValueType.Kind.Float, 4), ("uint", PurrValueType.Kind.UInt, 4),
            ("double", PurrValueType.Kind.Double, 8), ("bool", PurrValueType.Kind.Bool, 1),
        };

        // A type's arguments, at its own level: "int, Map<int, int>" is two
        static List<string> Split(string args)
        {
            var parts = new List<string>();
            var depth = 0;
            var start = 0;
            for (var i = 0; i < args.Length; i++)
            {
                if (args[i] == '<') depth++;
                else if (args[i] == '>') depth--;
                else if (args[i] == ',' && depth == 0)
                {
                    parts.Add(args.Substring(start, i - start).Trim());
                    start = i + 1;
                }
            }
            parts.Add(args.Substring(start).Trim());
            return parts;
        }
    }

    // A value read whole, as a tree: what's drawn and changed, and what's written back
    internal sealed class PurrValue
    {
        public PurrValueType type;
        public byte[] bytes;     // Numbers, bools, enums, entities, and what's plain: its bytes; a struct's own (what of it isn't a child)
        public string text;      // Text
        public List<(PurrSchemaField field, PurrValue value)> fields; // A struct's
        public List<PurrValue> items;  // A list's elements, a set's keys, a map's keys
        public List<PurrValue> values; // A map's values
        public uint kept;        // A grid's handle in the packet, kept as it is
        public int gridChunks;

        public static unsafe PurrValue Read(PurrValueTypes types, PurrValueType t, byte* at, PurrPacket packet)
        {
            var v = new PurrValue { type = t };
            switch (t.kind)
            {
                case PurrValueType.Kind.Text:
                    v.text = packet.Text(*(uint*)at);
                    return v;
                case PurrValueType.Kind.List:
                {
                    v.items = new List<PurrValue>();
                    var each = t.element.size;
                    var bytes = packet.Bytes(*(uint*)at, out var length);
                    if (bytes == null || each == 0) return v;
                    for (uint i = 0; i + each <= length; i += each) v.items.Add(Read(types, t.element, bytes + i, packet));
                    return v;
                }
                case PurrValueType.Kind.Map:
                case PurrValueType.Kind.Set:
                {
                    v.items = new List<PurrValue>();
                    if (t.kind == PurrValueType.Kind.Map) v.values = new List<PurrValue>();
                    var bytes = packet.Bytes(*(uint*)at, out var length);
                    if (bytes == null || length < 8) return v;
                    var count = *(uint*)bytes;
                    var keySize = t.key.size;
                    var valueSize = t.value?.size ?? 0;
                    var keyBytes = ((ulong)count * keySize + 7) & ~7ul;
                    if (8 + keyBytes + (ulong)count * valueSize > length) return v;
                    for (uint i = 0; i < count; i++)
                    {
                        v.items.Add(Read(types, t.key, bytes + 8 + i * keySize, packet));
                        if (v.values != null) v.values.Add(Read(types, t.value, bytes + 8 + (uint)keyBytes + i * valueSize, packet));
                    }
                    return v;
                }
                case PurrValueType.Kind.Grid:
                {
                    v.kept = *(uint*)at;
                    var bytes = packet.Bytes(v.kept, out var length);
                    v.gridChunks = bytes != null && length >= 48 ? ((int*)bytes)[8] : 0;
                    return v;
                }
                case PurrValueType.Kind.Struct:
                {
                    v.bytes = Copy(at, t.size);
                    v.fields = new List<(PurrSchemaField, PurrValue)>();
                    foreach (var f in types.schema.types[t.@struct].fields)
                    {
                        if (f.offset + f.size > t.size) continue;
                        v.fields.Add((f, Read(types, types.Of(f), at + f.offset, packet)));
                    }
                    return v;
                }
                default:
                    v.bytes = Copy(at, t.size);
                    return v;
            }
        }

        static unsafe byte[] Copy(byte* at, uint size)
        {
            var bytes = new byte[size];
            for (var i = 0; i < bytes.Length; i++) bytes[i] = at[i];
            return bytes;
        }

        // The value written as purr_embed_*_field takes it: its bytes, then the entries of its text and containers
        public byte[] Write()
        {
            var w = new Writer();
            var top = new byte[type.size];
            w.Put(this, top, 0);
            return w.Finish(top);
        }

        sealed class Writer
        {
            readonly List<byte[]> entries = new List<byte[]>();

            int Entry(byte[] bytes)
            {
                if (bytes == null || bytes.Length == 0) return 0;
                entries.Add(bytes);
                return entries.Count;
            }

            // `v` into `into` at `at`
            public void Put(PurrValue v, byte[] into, int at)
            {
                var t = v.type;
                switch (t.kind)
                {
                    case PurrValueType.Kind.Text:
                        Handle(into, at, Entry(string.IsNullOrEmpty(v.text) ? null : Encoding.UTF8.GetBytes(v.text)));
                        return;
                    case PurrValueType.Kind.List:
                    {
                        var each = (int)t.element.size;
                        var bytes = new byte[v.items.Count * each];
                        for (var i = 0; i < v.items.Count; i++) Put(v.items[i], bytes, i * each);
                        Handle(into, at, Entry(bytes));
                        return;
                    }
                    case PurrValueType.Kind.Map:
                    case PurrValueType.Kind.Set:
                    {
                        if (v.items.Count == 0)
                        {
                            Handle(into, at, 0);
                            return;
                        }
                        var keySize = (int)t.key.size;
                        var valueSize = (int)(t.value?.size ?? 0);
                        var keyBytes = (v.items.Count * keySize + 7) & ~7;
                        var bytes = new byte[8 + keyBytes + v.items.Count * valueSize];
                        BitConverter.GetBytes((uint)v.items.Count).CopyTo(bytes, 0);
                        for (var i = 0; i < v.items.Count; i++)
                        {
                            Put(v.items[i], bytes, 8 + i * keySize);
                            if (v.values != null) Put(v.values[i], bytes, 8 + keyBytes + i * valueSize);
                        }
                        Handle(into, at, Entry(bytes));
                        return;
                    }
                    case PurrValueType.Kind.Grid:
                        // Left as it is: a grid's cells aren't changed here. Inside a container that's no grid at all,
                        // which the drawing says
                        Handle(into, at, unchecked((int)0xFFFFFFFFu));
                        return;
                    case PurrValueType.Kind.Struct:
                        Array.Copy(v.bytes, 0, into, at, Math.Min(v.bytes.Length, into.Length - at));
                        foreach (var (field, value) in v.fields) Put(value, into, at + (int)field.offset);
                        return;
                    default:
                        Array.Copy(v.bytes, 0, into, at, Math.Min(v.bytes.Length, into.Length - at));
                        return;
                }
            }

            // A handle's slot: its first four bytes, the rest zero
            static void Handle(byte[] into, int at, int handle)
            {
                BitConverter.GetBytes(handle).CopyTo(into, at);
            }

            // With no text or container, the value alone: a field of plain bytes is taken as exactly its size
            public byte[] Finish(byte[] top)
            {
                if (entries.Count == 0) return top;
                var head = 4 + entries.Count * 8;
                var total = top.Length + head;
                foreach (var e in entries) total += e.Length;
                var all = new byte[total];
                top.CopyTo(all, 0);
                var at = top.Length;
                BitConverter.GetBytes((uint)entries.Count).CopyTo(all, at);
                var offset = 0u;
                for (var i = 0; i < entries.Count; i++)
                {
                    BitConverter.GetBytes(offset).CopyTo(all, at + 4 + i * 8);
                    BitConverter.GetBytes((uint)entries[i].Length).CopyTo(all, at + 8 + i * 8);
                    offset += (uint)entries[i].Length;
                }
                var into = at + head;
                foreach (var e in entries)
                {
                    e.CopyTo(all, into);
                    into += e.Length;
                }
                return all;
            }
        }

        // A new element for a list, a key for a map or a set: zeros, its text and containers empty
        public static PurrValue Zero(PurrValueTypes types, PurrValueType t)
        {
            var v = new PurrValue { type = t };
            switch (t.kind)
            {
                case PurrValueType.Kind.Text: v.text = ""; break;
                case PurrValueType.Kind.List:
                case PurrValueType.Kind.Set: v.items = new List<PurrValue>(); break;
                case PurrValueType.Kind.Map: v.items = new List<PurrValue>(); v.values = new List<PurrValue>(); break;
                case PurrValueType.Kind.Grid: break;
                case PurrValueType.Kind.Struct:
                    v.bytes = new byte[t.size];
                    v.fields = new List<(PurrSchemaField, PurrValue)>();
                    foreach (var f in types.schema.types[t.@struct].fields)
                    {
                        if (f.offset + f.size <= t.size) v.fields.Add((f, Zero(types, types.Of(f))));
                    }
                    break;
                default: v.bytes = new byte[t.size]; break;
            }
            return v;
        }

        // Whether two values are the same: a set's or a map's key added twice is refused
        public bool Same(PurrValue other)
        {
            var a = Write();
            var b = other.Write();
            if (a.Length != b.Length) return false;
            for (var i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i]) return false;
            }
            return true;
        }
    }

    // Draws a value as the Inspector draws fields: true when it was changed
    internal static class PurrValueGUI
    {
        public const int ListShown = 64; // A long list shows its first elements, then says how many more

        static readonly Dictionary<string, bool> open = new Dictionary<string, bool>();

        public static bool Open(string path, bool fallback = false)
        {
            return open.TryGetValue(path, out var o) ? o : fallback;
        }

        public static bool Foldout(string path, string label, string tip = null, bool fallback = false)
        {
            var was = Open(path, fallback);
            var now = EditorGUILayout.Foldout(was, new GUIContent(label, tip), true);
            if (now != was) open[path] = now;
            return now;
        }

        // `runner` names the objects that show entities; `editable` false draws it greyed
        public static bool Draw(string label, PurrValue v, string path, PurrValueTypes types, PurrRunner runner, bool editable)
        {
            var t = v.type;
            switch (t.kind)
            {
                case PurrValueType.Kind.Struct:
                {
                    if (!Foldout(path, label, t.name)) return false;
                    var changed = false;
                    EditorGUI.indentLevel++;
                    foreach (var (field, value) in v.fields)
                    {
                        if (Hidden(field.name)) continue;
                        changed |= Draw(Nice(field.name), value, path + "." + field.name, types, runner, editable);
                    }
                    EditorGUI.indentLevel--;
                    return changed;
                }
                case PurrValueType.Kind.List:
                    return Items(label, v, path, types, runner, editable, v.items, null);
                case PurrValueType.Kind.Set:
                    return Items(label, v, path, types, runner, editable, v.items, null);
                case PurrValueType.Kind.Map:
                    return Items(label, v, path, types, runner, editable, v.items, v.values);
                case PurrValueType.Kind.Grid:
                    EditorGUILayout.LabelField(new GUIContent(label, t.name), new GUIContent($"{t.name} · {v.gridChunks} chunks", "A grid's cells are shown and changed by the game's own code"));
                    return false;
                case PurrValueType.Kind.Text:
                {
                    using (new EditorGUI.DisabledScope(!editable))
                    {
                        var now = EditorGUILayout.DelayedTextField(new GUIContent(label, t.name), v.text ?? "");
                        if (now == v.text) return false;
                        v.text = now;
                        return true;
                    }
                }
                case PurrValueType.Kind.Entity:
                    return Entity(label, v, runner, editable);
                case PurrValueType.Kind.Enum:
                    return Enum(label, v, editable);
                case PurrValueType.Kind.Plain:
                    EditorGUILayout.LabelField(new GUIContent(label, t.name), new GUIContent(Hex(v.bytes), $"{t.name}: its bytes"));
                    return false;
                default:
                    return Number(label, v, editable);
            }
        }

        static bool Items(string label, PurrValue v, string path, PurrValueTypes types, PurrRunner runner, bool editable,
            List<PurrValue> items, List<PurrValue> values)
        {
            var t = v.type;
            if (!Foldout(path, $"{label}  ({items.Count})", t.name)) return false;
            var changed = false;
            var remove = -1;
            EditorGUI.indentLevel++;
            var shown = Math.Min(items.Count, ListShown);
            for (var i = 0; i < shown; i++)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUILayout.VerticalScope())
                    {
                        if (values == null)
                        {
                            // A set's keys stay as they are: one is taken out and another put in
                            changed |= Draw(t.kind == PurrValueType.Kind.Set ? $"[{i}]" : $"[{i}]", items[i], $"{path}[{i}]", types, runner,
                                editable && t.kind != PurrValueType.Kind.Set);
                        }
                        else
                        {
                            changed |= Draw(KeyLabel(items[i]), values[i], $"{path}[{KeyLabel(items[i])}]", types, runner, editable);
                        }
                    }
                    if (editable && GUILayout.Button(new GUIContent("−", "Take it out"), EditorStyles.miniButton, GUILayout.Width(22))) remove = i;
                }
            }
            if (items.Count > shown) EditorGUILayout.LabelField(" ", $"… {items.Count - shown} more");
            if (editable)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Space(EditorGUI.indentLevel * 15);
                    var add = t.kind == PurrValueType.Kind.List ? "Add an element" : "Add a key (zero, or empty text)";
                    if (GUILayout.Button(new GUIContent("+", add), EditorStyles.miniButton, GUILayout.Width(22)))
                    {
                        var key = PurrValue.Zero(types, t.kind == PurrValueType.Kind.List ? t.element : t.key);
                        var taken = false;
                        if (t.kind != PurrValueType.Kind.List)
                        {
                            foreach (var had in items) taken |= had.Same(key);
                        }
                        if (!taken)
                        {
                            items.Add(key);
                            values?.Add(PurrValue.Zero(types, t.value));
                            changed = true;
                        }
                    }
                    GUILayout.FlexibleSpace();
                }
            }
            EditorGUI.indentLevel--;
            if (remove >= 0)
            {
                items.RemoveAt(remove);
                values?.RemoveAt(remove);
                changed = true;
            }
            return changed;
        }

        // A map's key as its row's label
        static string KeyLabel(PurrValue key)
        {
            switch (key.type.kind)
            {
                case PurrValueType.Kind.Text: return $"\"{key.text}\"";
                case PurrValueType.Kind.Entity: return EntityText(key.bytes);
                case PurrValueType.Kind.Enum: return EnumName(key);
                case PurrValueType.Kind.Struct: return key.type.name;
                default: return NumberText(key);
            }
        }

        static unsafe bool Entity(string label, PurrValue v, PurrRunner runner, bool editable)
        {
            var id = new PurrEntityId { birth = BitConverter.ToUInt64(v.bytes, 0), lineage = BitConverter.ToUInt64(v.bytes, 8) };
            var local = v.type.name == "LocalEntity";
            var shown = runner == null || id.IsNull ? null
                : local ? runner.GameObjectOf(new PurrLocalEntityId { birth = id.birth, lineage = id.lineage }) : runner.GameObjectOf(id);
            using (new EditorGUILayout.HorizontalScope())
            {
                var tip = id.IsNull ? "None" : $"{v.type.name} {EntityText(v.bytes)}";
                if (!editable || local)
                {
                    using (new EditorGUI.DisabledScope(shown == null))
                    {
                        EditorGUILayout.ObjectField(new GUIContent(label, tip), shown, typeof(GameObject), true);
                    }
                    if (shown == null) GUILayout.Label(id.IsNull ? "none" : EntityText(v.bytes), EditorStyles.miniLabel, GUILayout.ExpandWidth(false));
                    return false;
                }
                // An object that shows an entity names it: what's dropped here is its entity
                var picked = (GameObject)EditorGUILayout.ObjectField(new GUIContent(label, tip + "\nDrop an object that shows an entity to set it"), shown, typeof(GameObject), true);
                if (shown == null && !id.IsNull) GUILayout.Label(EntityText(v.bytes), EditorStyles.miniLabel, GUILayout.ExpandWidth(false));
                if (picked == shown) return false;
                var entity = picked == null ? default : runner.EntityOf(picked);
                if (picked != null && entity.IsNull)
                {
                    EditorUtility.DisplayDialog("Not an entity", $"{picked.name} shows no entity of the match, so it can't be {label}.", "OK");
                    return false;
                }
                BitConverter.GetBytes(entity.birth).CopyTo(v.bytes, 0);
                BitConverter.GetBytes(entity.lineage).CopyTo(v.bytes, 8);
                return true;
            }
        }

        public static string EntityText(byte[] b)
        {
            var birth = BitConverter.ToUInt64(b, 0);
            var lineage = BitConverter.ToUInt64(b, 8);
            return birth == 0 && lineage == 0 ? "none" : $"{birth:x}:{lineage:x}";
        }

        static bool Enum(string label, PurrValue v, bool editable)
        {
            var e = v.type.@enum;
            var value = Read(v.bytes, (int)v.type.size);
            var index = Array.IndexOf(e.values, (int)value);
            using (new EditorGUI.DisabledScope(!editable))
            {
                var names = new string[e.members.Length + (index < 0 ? 1 : 0)];
                Array.Copy(e.members, names, e.members.Length);
                if (index < 0)
                {
                    names[names.Length - 1] = value.ToString(CultureInfo.InvariantCulture);
                    index = names.Length - 1;
                }
                var now = EditorGUILayout.Popup(new GUIContent(label, e.name), index, names);
                if (now == index || now >= e.members.Length) return false;
                Store(v.bytes, (int)v.type.size, e.values[now]);
                return true;
            }
        }

        static string EnumName(PurrValue v)
        {
            var value = (int)Read(v.bytes, (int)v.type.size);
            var i = Array.IndexOf(v.type.@enum.values, value);
            return i >= 0 ? v.type.@enum.members[i] : value.ToString(CultureInfo.InvariantCulture);
        }

        static long Read(byte[] b, int size)
        {
            switch (size)
            {
                case 1: return b[0];
                case 2: return BitConverter.ToInt16(b, 0);
                case 8: return BitConverter.ToInt64(b, 0);
                default: return BitConverter.ToInt32(b, 0);
            }
        }

        static void Store(byte[] b, int size, long value)
        {
            switch (size)
            {
                case 1: b[0] = (byte)value; break;
                case 2: BitConverter.GetBytes((short)value).CopyTo(b, 0); break;
                case 8: BitConverter.GetBytes(value).CopyTo(b, 0); break;
                default: BitConverter.GetBytes((int)value).CopyTo(b, 0); break;
            }
        }

        static string NumberText(PurrValue v)
        {
            var sb = new StringBuilder();
            var each = (int)(v.type.size / (uint)Math.Max(1, v.type.dim));
            for (var i = 0; i < v.type.dim; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(One(v, i * each));
            }
            return v.type.dim > 1 ? $"({sb})" : sb.ToString();
        }

        static string One(PurrValue v, int at)
        {
            var b = v.bytes;
            switch (v.type.kind)
            {
                case PurrValueType.Kind.Float: return BitConverter.ToSingle(b, at).ToString("G", CultureInfo.InvariantCulture);
                case PurrValueType.Kind.Double: return BitConverter.ToDouble(b, at).ToString("G", CultureInfo.InvariantCulture);
                case PurrValueType.Kind.Long: return BitConverter.ToInt64(b, at).ToString(CultureInfo.InvariantCulture);
                case PurrValueType.Kind.UInt: return BitConverter.ToUInt32(b, at).ToString(CultureInfo.InvariantCulture);
                case PurrValueType.Kind.Bool: return b[at] != 0 ? "true" : "false";
                case PurrValueType.Kind.Byte: return b[at].ToString(CultureInfo.InvariantCulture);
                case PurrValueType.Kind.Short: return BitConverter.ToInt16(b, at).ToString(CultureInfo.InvariantCulture);
                case PurrValueType.Kind.Char: return char.ConvertFromUtf32(Math.Max(0, Math.Min(0x10FFFF, BitConverter.ToInt32(b, at))));
                default: return BitConverter.ToInt32(b, at).ToString(CultureInfo.InvariantCulture);
            }
        }

        static bool Number(string label, PurrValue v, bool editable)
        {
            var t = v.type;
            var b = v.bytes;
            var content = new GUIContent(label, t.name);
            using (new EditorGUI.DisabledScope(!editable))
            {
                if (t.name == "Color" && b.Length >= 16)
                {
                    var had = new Color(BitConverter.ToSingle(b, 0), BitConverter.ToSingle(b, 4), BitConverter.ToSingle(b, 8), BitConverter.ToSingle(b, 12));
                    var now = EditorGUILayout.ColorField(content, had, true, true, true);
                    if (now == had) return false;
                    PutFloats(b, now.r, now.g, now.b, now.a);
                    return true;
                }
                if (t.kind == PurrValueType.Kind.Float && t.dim > 1)
                {
                    var had = new Vector4(BitConverter.ToSingle(b, 0), BitConverter.ToSingle(b, 4), t.dim > 2 ? BitConverter.ToSingle(b, 8) : 0, t.dim > 3 ? BitConverter.ToSingle(b, 12) : 0);
                    Vector4 now;
                    switch (t.dim)
                    {
                        case 2: now = EditorGUILayout.Vector2Field(content, had); break;
                        case 3: now = EditorGUILayout.Vector3Field(content, had); break;
                        default: now = EditorGUILayout.Vector4Field(content, had); break;
                    }
                    if (now == had) return false;
                    PutFloats(b, now.x, now.y, now.z, now.w);
                    return true;
                }
                if (t.kind == PurrValueType.Kind.Int && t.dim > 1)
                {
                    var had = new Vector3Int(BitConverter.ToInt32(b, 0), BitConverter.ToInt32(b, 4), t.dim > 2 ? BitConverter.ToInt32(b, 8) : 0);
                    var w = t.dim > 3 ? BitConverter.ToInt32(b, 12) : 0;
                    Vector3Int now;
                    var nowW = w;
                    if (t.dim == 2)
                    {
                        var two = EditorGUILayout.Vector2IntField(content, new Vector2Int(had.x, had.y));
                        now = new Vector3Int(two.x, two.y, 0);
                    }
                    else if (t.dim == 3) now = EditorGUILayout.Vector3IntField(content, had);
                    else
                    {
                        var four = EditorGUILayout.Vector4Field(content, new Vector4(had.x, had.y, had.z, w));
                        now = new Vector3Int((int)four.x, (int)four.y, (int)four.z);
                        nowW = (int)four.w;
                    }
                    if (now == had && nowW == w) return false;
                    BitConverter.GetBytes(now.x).CopyTo(b, 0);
                    BitConverter.GetBytes(now.y).CopyTo(b, 4);
                    if (t.dim > 2) BitConverter.GetBytes(now.z).CopyTo(b, 8);
                    if (t.dim > 3) BitConverter.GetBytes(nowW).CopyTo(b, 12);
                    return true;
                }
                if (t.dim > 1)
                {
                    EditorGUILayout.LabelField(content, new GUIContent(NumberText(v)));
                    return false;
                }
                switch (t.kind)
                {
                    case PurrValueType.Kind.Bool:
                    {
                        var had = b[0] != 0;
                        var now = EditorGUILayout.Toggle(content, had);
                        if (now == had) return false;
                        b[0] = (byte)(now ? 1 : 0);
                        return true;
                    }
                    case PurrValueType.Kind.Float:
                    {
                        var had = BitConverter.ToSingle(b, 0);
                        var now = EditorGUILayout.FloatField(content, had);
                        if (now.Equals(had) || float.IsNaN(now) || float.IsInfinity(now)) return false;
                        BitConverter.GetBytes(now).CopyTo(b, 0);
                        return true;
                    }
                    case PurrValueType.Kind.Double:
                    {
                        var had = BitConverter.ToDouble(b, 0);
                        var now = EditorGUILayout.DoubleField(content, had);
                        if (now.Equals(had) || double.IsNaN(now) || double.IsInfinity(now)) return false;
                        BitConverter.GetBytes(now).CopyTo(b, 0);
                        return true;
                    }
                    case PurrValueType.Kind.Long:
                    {
                        var had = BitConverter.ToInt64(b, 0);
                        var now = EditorGUILayout.LongField(content, had);
                        if (now == had) return false;
                        BitConverter.GetBytes(now).CopyTo(b, 0);
                        return true;
                    }
                    case PurrValueType.Kind.UInt:
                    {
                        var had = (long)BitConverter.ToUInt32(b, 0);
                        var now = Math.Max(0, Math.Min(uint.MaxValue, EditorGUILayout.LongField(content, had)));
                        if (now == had) return false;
                        BitConverter.GetBytes((uint)now).CopyTo(b, 0);
                        return true;
                    }
                    case PurrValueType.Kind.Byte:
                    {
                        var had = (int)b[0];
                        var now = Math.Max(0, Math.Min(255, EditorGUILayout.IntField(content, had)));
                        if (now == had) return false;
                        b[0] = (byte)now;
                        return true;
                    }
                    case PurrValueType.Kind.Short:
                    {
                        var had = (int)BitConverter.ToInt16(b, 0);
                        var now = Math.Max(short.MinValue, Math.Min(short.MaxValue, EditorGUILayout.IntField(content, had)));
                        if (now == had) return false;
                        BitConverter.GetBytes((short)now).CopyTo(b, 0);
                        return true;
                    }
                    case PurrValueType.Kind.Char:
                    {
                        var code = BitConverter.ToInt32(b, 0);
                        var had = code > 0 && code <= 0x10FFFF && (code < 0xD800 || code > 0xDFFF) ? char.ConvertFromUtf32(code) : "";
                        var now = EditorGUILayout.DelayedTextField(content, had);
                        if (now == had || string.IsNullOrEmpty(now)) return false;
                        BitConverter.GetBytes(char.ConvertToUtf32(now, 0)).CopyTo(b, 0);
                        return true;
                    }
                    default:
                    {
                        var had = BitConverter.ToInt32(b, 0);
                        var now = EditorGUILayout.IntField(content, had);
                        if (now == had) return false;
                        BitConverter.GetBytes(now).CopyTo(b, 0);
                        return true;
                    }
                }
            }
        }

        static void PutFloats(byte[] b, float x, float y, float z, float w)
        {
            var all = new[] { x, y, z, w };
            for (var i = 0; i < all.Length && i * 4 + 4 <= b.Length; i++) BitConverter.GetBytes(all[i]).CopyTo(b, i * 4);
        }

        static string Hex(byte[] b)
        {
            if (b == null) return "";
            var sb = new StringBuilder();
            for (var i = 0; i < b.Length && i < 16; i++) sb.Append(b[i].ToString("x2"));
            if (b.Length > 16) sb.Append('…');
            return sb.ToString();
        }

        // The engine's own fields, which no tool shows or changes
        public static bool Hidden(string name)
        {
            return name.StartsWith("purr_", StringComparison.Ordinal);
        }

        // A field's name as the Inspector says one: "maxHealth" is "Max Health"
        public static string Nice(string name)
        {
            return ObjectNames.NicifyVariableName(name);
        }
    }
}
