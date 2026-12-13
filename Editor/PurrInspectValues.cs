using System;
using System.Collections.Generic;
using System.Text;
using PurrNet.Simulation.Unity;

namespace PurrNet.Simulation.Editor
{
    // A value of the game's, read from the inspected packet (PurrRunner.Inspect) as the schema lays it out, and
    // written back as purr_embed_match_field and purr_embed_local_field take one: its bytes,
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
}
