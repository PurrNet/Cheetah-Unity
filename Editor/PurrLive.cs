using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace PurrNet.Simulation.Editor
{
    // Simulated C# changed while a match plays (notes/unity.md, Simulated C# changed while it plays). Unity, set as
    // most have it, compiles a changed script when Play ends; until then the simulation would run the code it was
    // built from. This runs Unity's own compiler for the script's assembly as Unity's compile last ran it (the node of
    // Unity's build graph, Library/Bee/<name>.dag.json, with the same response file but for where the DLL goes:
    // Library/Purr/live, which nothing loads), so the package's analyzer lowers the assembly's simulated code into
    // Library/Purr/csharp as it does in Unity's compile, and the editor's build (PurrBuild) takes it from there into
    // the match that plays. Nothing Unity loaded is touched: its assemblies, the methods its post-processor renamed
    // and the C# purr wrote of the game's types are Unity's last compile's until Play ends, where Unity compiles the
    // same sources itself and loads them.
    //
    // So only what those don't know of may go in: the code of the simulated methods there were. What the lowering
    // says of the assembly but its code (its simulated classes' fields, methods and commands, and every type it
    // declares) has to be what it was when the scripts last loaded; a change to any of it waits for Play's end, with
    // a line saying what and why, and the lowered files are put back so the rest of the game still builds.
    //
    // What a compile here lowered goes with the Play it was for. Unity's build graph compiles an assembly again where
    // its scripts are other than at its last compile, and knows nothing of the lowered files, which its compiler
    // writes on the side: left as a compile here wrote them, they would be the lowering of bytes Unity never
    // compiled, and stay so where the scripts are put back as Unity last compiled them (nothing then compiles). So
    // when Play ends the files are again what Unity's last compile wrote, and Unity's compile of what changed, which
    // starts then, lowers it itself. An editor that ended while it played couldn't: a mark in Library/Purr/live says
    // so to the next one, which has Unity compile every script again from nothing.
    public static class PurrLive
    {
        sealed class MethodFact
        {
            public string Identity;
            public string Class;
            public string Method;
        }

        // What Unity's last compile lowered of an assembly, as the scripts that are loaded were made with
        sealed class Lowered
        {
            public byte[] purr, facts, map, hints;
            public string shape;     // The Purr but for its code (Shape)
            public string told;      // The loaded-assembly-relevant facts (Told)
            public Dictionary<string, string> parts; // Per-identity canonical facts, for naming what changed
            public List<MethodFact> methods;         // Simulated methods listed in identities.json
        }

        const int ConsoleIdentifier = 0x7075726c; // Its C# errors in the Console, apart from the build's
        const string TaskName = "PurrNet Simulation: C#";
        const int LimitSeconds = 120;

        static readonly Dictionary<string, Lowered> loaded = new Dictionary<string, Lowered>(); // By assembly, as Play found them
        static readonly HashSet<string> pending = new HashSet<string>();   // Assemblies with a script that changed
        static readonly Dictionary<string, string> waits = new Dictionary<string, string>(); // Assemblies whose change waits for Play's end, and why
        static readonly Dictionary<string, string> structural = new Dictionary<string, string>(); // ...a script added, moved or removed
        static readonly Dictionary<string, HashSet<string>> scripts = new Dictionary<string, HashSet<string>>(); // The scripts that changed, by assembly
        static readonly HashSet<string> lowered = new HashSet<string>();   // Assemblies whose lowered files a compile here wrote, this Play
        static double pendingAt;
        static Process process;
        static readonly ConcurrentQueue<string> heard = new ConcurrentQueue<string>();
        static string compiling;
        static Lowered before;
        static double startedAt;
        static int task = -1;

        /// <summary>Whether a script's assembly is being compiled for the match that plays.</summary>
        public static bool Compiling => process != null;

        /// <summary>How many times an assembly was compiled here for a match that plays, since the scripts loaded.</summary>
        public static int Compiles { get; private set; }

        /// <summary>How long the last such compile took, in seconds.</summary>
        public static double LastSeconds { get; private set; }

        /// <summary>Whether the last such compile had C# errors: the match plays on as it was.</summary>
        public static bool HasErrors { get; private set; }

        static readonly List<PurrMessage> errors = new List<PurrMessage>();

        /// <summary>The errors of the last such compile, each where a double click on its Console entry goes.</summary>
        public static IReadOnlyList<PurrMessage> Errors => errors;

        /// <summary>The assemblies whose change waits for Play's end, each with what changed.</summary>
        public static IReadOnlyDictionary<string, string> Waiting => waits;

        static string Project => PurrSettings.ProjectFolder;
        static string LoweredFolder => Path.Combine(Project, PurrCSharp.Folder);

        // There while Library/Purr/csharp has what a compile here lowered, and not Unity's own
        static string Mark => Path.Combine(Project, "Library", "Purr", "live", "lowered");

        // As the scripts load, outside Play: an editor that ended while it played left what a compile here lowered
        // (it is put back when Play ends), which may be of scripts that are no longer so. Unity compiles them all
        // again, which lowers them all.
        internal static void Recover()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || !File.Exists(Mark)) return;
            File.Delete(Mark);
            Debug.LogFormat(LogType.Warning, LogOption.NoStacktrace, null, "{0}",
                "purr: the editor ended while a match played with C# that was lowered for it outside Unity's own compile (Project Settings > PurrNet Simulation > Simulated C# while playing), " +
                "so Unity compiles every script again now, from nothing: the game is then built from the scripts as they are, whatever became of them since");
            CompilationPipeline.RequestScriptCompilation(RequestScriptCompilationOptions.CleanBuildCache);
        }

        // Unity imported, moved or deleted scripts while the game plays
        internal static void Scripts(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            if (!PurrSettings.instance.lowerWhilePlaying) return;
            foreach (var path in imported) Script(path, null);
            foreach (var path in deleted) Script(path, "was removed");
            foreach (var path in moved) Script(path, "was moved");
            foreach (var path in movedFrom) Script(path, "was moved");
        }

        static void Script(string path, string structure)
        {
            if (!path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)) return;
            var dll = CompilationPipeline.GetAssemblyNameFromScriptPath(path);
            if (string.IsNullOrEmpty(dll)) return;
            var assembly = Path.GetFileNameWithoutExtension(dll);
            // An assembly with no simulated code is Unity's alone, as it was: its scripts load when Unity loads them
            if (Array.IndexOf(PurrCSharp.PackageAssemblies, assembly) >= 0 || !File.Exists(Path.Combine(LoweredFolder, assembly + ".purr"))) return;
            Keep(assembly);
            if (structure != null) structural[assembly] = $"{path} {structure}";
            else
            {
                if (!scripts.TryGetValue(assembly, out var changed)) scripts[assembly] = changed = new HashSet<string>();
                changed.Add(path);
            }
            pending.Add(assembly);
            pendingAt = EditorApplication.timeSinceStartup;
        }

        static byte[] ReadOrNone(string path)
        {
            try
            {
                return File.Exists(path) ? File.ReadAllBytes(path) : null;
            }
            catch (IOException)
            {
                return null;
            }
        }

        static Lowered Read(string assembly)
        {
            var at = Path.Combine(LoweredFolder, assembly);
            var read = new Lowered
            {
                purr = ReadOrNone(at + ".purr"), facts = ReadOrNone(at + ".identities.json"),
                map = ReadOrNone(at + ".purr.map"), hints = ReadOrNone(at + ".purr.hints"),
            };
            read.shape = read.purr == null ? null : Shape(Encoding.UTF8.GetString(read.purr));
            if (read.facts == null)
            {
                read.told = "";
                read.parts = new Dictionary<string, string>();
                read.methods = new List<MethodFact>();
            }
            else
            {
                read.told = ParseFacts(Encoding.UTF8.GetString(read.facts), out read.parts, out read.methods);
            }
            return read;
        }

        // The first time one of an assembly's scripts changes in a Play, before anything compiles it: what is there
        // is what Unity's last compile lowered, which the loaded scripts were made with
        static void Keep(string assembly)
        {
            if (!loaded.ContainsKey(assembly)) loaded[assembly] = Read(assembly);
        }

        static void Write(string path, byte[] bytes)
        {
            var there = ReadOrNone(path);
            if (bytes == null)
            {
                if (there != null) File.Delete(path);
            }
            else if (there == null || !System.Linq.Enumerable.SequenceEqual(there, bytes)) File.WriteAllBytes(path, bytes);
        }

        static void PutBack(string assembly, Lowered what)
        {
            var at = Path.Combine(LoweredFolder, assembly);
            Write(at + ".purr", what.purr);
            Write(at + ".identities.json", what.facts);
            Write(at + ".purr.map", what.map);
            Write(at + ".purr.hints", what.hints);
        }

        // What the lowering says of an assembly's simulated classes (<assembly>.identities.json) that the loaded C#
        // assembly depends on: class names/bases/interfaces, fields (types/kinds/local uses), commands, shown lines,
        // views, statics, shapes, enums and data. Simulated methods ("methods") and bake-only facts ("transform",
        // "requires", "touches", "tags", "layers", etc.) are omitted so adding/renaming/removing [Simulate]/[On<T>]
        // methods or helper methods hot-reloads without waiting for Play's end.
        internal static string Told(string facts)
        {
            return ParseFacts(facts, out _, out _);
        }

        static readonly string[] KeptTopKeys =
        {
            "version", "assembly", "identities", "shapes", "enums", "data"
        };

        static readonly HashSet<string> KeptIdentityKeys = new HashSet<string>(StringComparer.Ordinal)
        {
            "name", "class", "base", "interfaces", "fields", "commands", "shown", "views", "statics"
        };

        static string ParseFacts(string facts, out Dictionary<string, string> parts, out List<MethodFact> methods)
        {
            parts = new Dictionary<string, string>(StringComparer.Ordinal);
            methods = new List<MethodFact>();
            try
            {
                var root = new MiniJson(facts).Value() as Dictionary<string, object>;
                if (root == null) return facts;
                var canonical = new StringBuilder();
                canonical.Append('{');
                var firstTop = true;
                foreach (var key in KeptTopKeys)
                {
                    if (!root.TryGetValue(key, out var val)) continue;
                    if (!firstTop) canonical.Append(',');
                    firstTop = false;
                    WriteJsonString(canonical, key);
                    canonical.Append(':');
                    if (key == "identities" && val is List<object> idList)
                    {
                        canonical.Append('[');
                        for (var i = 0; i < idList.Count; i++)
                        {
                            if (i > 0) canonical.Append(',');
                            if (idList[i] is Dictionary<string, object> idObj)
                            {
                                var idName = idObj.TryGetValue("name", out var n) ? n as string : null;
                                var idClass = idObj.TryGetValue("class", out var c) ? c as string : null;
                                if (idName != null && idClass != null && idObj.TryGetValue("methods", out var mVal) && mVal is List<object> mList)
                                {
                                    foreach (var item in mList)
                                    {
                                        if (item is Dictionary<string, object> mObj && mObj.TryGetValue("method", out var mn) && mn is string methodName)
                                            methods.Add(new MethodFact { Identity = idName, Class = idClass, Method = methodName });
                                    }
                                }
                                var idBuilder = new StringBuilder();
                                WriteFilteredObject(idBuilder, idObj, KeptIdentityKeys);
                                var idText = idBuilder.ToString();
                                if (idName != null) parts[idName] = idText;
                                canonical.Append(idText);
                            }
                            else
                            {
                                WriteCanonical(canonical, idList[i]);
                            }
                        }
                        canonical.Append(']');
                    }
                    else
                    {
                        WriteCanonical(canonical, val);
                    }
                }
                canonical.Append('}');
                return canonical.ToString();
            }
            catch (FormatException)
            {
                return facts;
            }
        }

        static void WriteFilteredObject(StringBuilder o, Dictionary<string, object> obj, HashSet<string> allowed)
        {
            o.Append('{');
            var first = true;
            var keys = new List<string>(obj.Keys);
            keys.Sort(StringComparer.Ordinal);
            foreach (var key in keys)
            {
                if (!allowed.Contains(key)) continue;
                if (!first) o.Append(',');
                first = false;
                WriteJsonString(o, key);
                o.Append(':');
                WriteCanonical(o, obj[key]);
            }
            o.Append('}');
        }

        static void WriteCanonical(StringBuilder o, object val)
        {
            switch (val)
            {
            case null:
                o.Append("null");
                break;
            case bool b:
                o.Append(b ? "true" : "false");
                break;
            case double d:
                o.Append(d.ToString("R", CultureInfo.InvariantCulture));
                break;
            case string s:
                WriteJsonString(o, s);
                break;
            case List<object> list:
                o.Append('[');
                for (var i = 0; i < list.Count; i++)
                {
                    if (i > 0) o.Append(',');
                    WriteCanonical(o, list[i]);
                }
                o.Append(']');
                break;
            case Dictionary<string, object> obj:
                o.Append('{');
                var first = true;
                var keys = new List<string>(obj.Keys);
                keys.Sort(StringComparer.Ordinal);
                foreach (var key in keys)
                {
                    // Source line/file locations move whenever code above them is edited and don't affect loaded scripts
                    if (key == "line" || key == "file") continue;
                    if (!first) o.Append(',');
                    first = false;
                    WriteJsonString(o, key);
                    o.Append(':');
                    WriteCanonical(o, obj[key]);
                }
                o.Append('}');
                break;
            }
        }

        static void WriteJsonString(StringBuilder o, string s)
        {
            o.Append('"');
            for (var i = 0; i < s.Length; i++)
            {
                var c = s[i];
                if (c == '"' || c == '\\') o.Append('\\').Append(c);
                else if (c == '\n') o.Append("\\n");
                else if (c == '\r') o.Append("\\r");
                else if (c == '\t') o.Append("\\t");
                else o.Append(c);
            }
            o.Append('"');
        }

        // Minimal JSON reader for <assembly>.identities.json
        sealed class MiniJson
        {
            readonly string text;
            int at;

            public MiniJson(string text) { this.text = text; }

            public object Value()
            {
                Blank();
                if (at >= text.Length) throw new FormatException("unexpected end");
                var c = text[at];
                if (c == '{') return Object();
                if (c == '[') return Array();
                if (c == '"') return String();
                if (Word("true")) return true;
                if (Word("false")) return false;
                if (Word("null")) return null;
                var start = at;
                while (at < text.Length && (char.IsDigit(text[at]) || text[at] == '-' || text[at] == '+' || text[at] == '.' || text[at] == 'e' || text[at] == 'E')) at++;
                if (at == start) throw new FormatException("unexpected char");
                return double.Parse(text.Substring(start, at - start), CultureInfo.InvariantCulture);
            }

            bool Word(string w)
            {
                if (at + w.Length > text.Length || string.CompareOrdinal(text, at, w, 0, w.Length) != 0) return false;
                at += w.Length;
                return true;
            }

            void Blank()
            {
                while (at < text.Length && char.IsWhiteSpace(text[at])) at++;
            }

            void Take(char c)
            {
                Blank();
                if (at >= text.Length || text[at] != c) throw new FormatException("missing char");
                at++;
            }

            bool Next(char close)
            {
                Blank();
                if (at < text.Length && text[at] == close) { at++; return false; }
                return true;
            }

            Dictionary<string, object> Object()
            {
                var made = new Dictionary<string, object>(StringComparer.Ordinal);
                var first = true;
                Take('{');
                while (Next('}'))
                {
                    if (!first) Take(',');
                    first = false;
                    Blank();
                    var key = String();
                    Take(':');
                    made[key] = Value();
                }
                return made;
            }

            List<object> Array()
            {
                var made = new List<object>();
                Take('[');
                while (Next(']'))
                {
                    if (made.Count > 0) Take(',');
                    made.Add(Value());
                }
                return made;
            }

            string String()
            {
                Take('"');
                var made = new StringBuilder();
                while (true)
                {
                    if (at >= text.Length) throw new FormatException("unterminated string");
                    var c = text[at++];
                    if (c == '"') return made.ToString();
                    if (c != '\\') { made.Append(c); continue; }
                    if (at >= text.Length) throw new FormatException("unterminated escape");
                    c = text[at++];
                    switch (c)
                    {
                    case 'n': made.Append('\n'); break;
                    case 't': made.Append('\t'); break;
                    case 'r': made.Append('\r'); break;
                    case 'b': made.Append('\b'); break;
                    case 'f': made.Append('\f'); break;
                    case 'u':
                        if (at + 4 > text.Length) throw new FormatException("short unicode escape");
                        made.Append((char)int.Parse(text.Substring(at, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                        at += 4;
                        break;
                    default: made.Append(c); break;
                    }
                }
            }
        }

        // Where a string that starts at `at` ends (after its closing quote), or -1. `holes`: an interpolated one, whose
        // { } hold code, which may hold strings of its own.
        static int SkipString(string text, int at, bool holes)
        {
            for (var i = at + 1; i < text.Length; i++)
            {
                var c = text[i];
                if (c == '\\') i++;
                else if (c == '"') return i + 1;
                else if (holes && c == '{')
                {
                    if (i + 1 < text.Length && text[i + 1] == '{') i++;
                    else
                    {
                        i = SkipCode(text, i + 1, '}');
                        if (i < 0) return -1;
                        i--;
                    }
                }
            }
            return -1;
        }

        // Where code that starts at `at` meets the `close` that ends it (after it), strings, comments and nested
        // brackets passed over, or -1 where it never does
        static int SkipCode(string text, int at, char close)
        {
            for (var i = at; i < text.Length; i++)
            {
                var c = text[i];
                if (c == close) return i + 1;
                if (c == '"') i = SkipString(text, i, i > 0 && text[i - 1] == '$') - 1;
                else if (c == '\'')
                {
                    // A character: 'x' or an escape
                    var end = text.IndexOf('\'', i + (i + 1 < text.Length && text[i + 1] == '\\' ? 3 : 2));
                    if (end < 0 || end - i > 12) continue; // No character after all
                    i = end;
                }
                else if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
                {
                    i = text.IndexOf('\n', i);
                    if (i < 0) return -1;
                }
                else if (c == '/' && i + 1 < text.Length && text[i + 1] == '*')
                {
                    i = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                    if (i < 0) return -1;
                    i++;
                }
                else if (c == '{') i = SkipCode(text, i + 1, '}') - 1;
                else if (c == '(') i = SkipCode(text, i + 1, ')') - 1;
                else if (c == '[') i = SkipCode(text, i + 1, ']') - 1;
                if (i < 0) return -1;
            }
            return -1;
        }

        static readonly Regex commandHead = new Regex(@"^(?<attributes>(\[[^\]]*\]\s*)*)command\b");
        static readonly Regex invokeEventHead = new Regex(@"^event\s+[A-Za-z_][A-Za-z0-9_]*_(Invoked|Repeated)$");

        // Lowered Purr but for its code: every declaration of a type whole (a component, a singleton, a struct, an
        // enum, an event, an input, a scene, the settings), a command's attributes, payload and name, and nothing of
        // a system, a handler, a view or a function, whose parameters are what its code reaches and so change with
        // it. Single-pass O(N); empty namespace blocks (holding only functions/systems/handlers) and internal Invoke
        // events are omitted so adding a new method anywhere doesn't trip the gate. Null where the text can't be read.
        internal static string Shape(string text)
        {
            var stack = new Stack<(string head, StringBuilder body)>();
            stack.Push((null, new StringBuilder()));
            var headBuf = new StringBuilder();
            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
                {
                    var end = text.IndexOf('\n', i);
                    if (end < 0) break;
                    i = end;
                    continue;
                }
                if (c == '/' && i + 1 < text.Length && text[i + 1] == '*')
                {
                    var end = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                    if (end < 0) return null;
                    i = end + 1;
                    continue;
                }
                if (c == '"')
                {
                    var afterStr = SkipString(text, i, false);
                    if (afterStr < 0) return null;
                    headBuf.Append(text, i, afterStr - i);
                    i = afterStr - 1;
                    continue;
                }
                if (c == '(' || c == '[')
                {
                    var afterGroup = SkipCode(text, i + 1, c == '(' ? ')' : ']');
                    if (afterGroup < 0) return null;
                    headBuf.Append(text, i, afterGroup - i);
                    i = afterGroup - 1;
                    continue;
                }
                if (c == ';')
                {
                    var stmt = headBuf.ToString().Trim();
                    headBuf.Clear();
                    if (stmt.Length > 0) stack.Peek().body.Append(stmt).Append(";\n");
                    continue;
                }
                if (c == '}')
                {
                    if (headBuf.ToString().Trim().Length > 0 || stack.Count <= 1) return null;
                    headBuf.Clear();
                    var closed = stack.Pop();
                    if (closed.body.Length > 0)
                        stack.Peek().body.Append(closed.head).Append(" {\n").Append(closed.body).Append("}\n");
                    continue;
                }
                if (c != '{')
                {
                    headBuf.Append(c);
                    continue;
                }
                var head = headBuf.ToString().Trim();
                headBuf.Clear();
                if (head.StartsWith("namespace", StringComparison.Ordinal))
                {
                    stack.Push((head, new StringBuilder()));
                    continue;
                }
                var after = SkipCode(text, i + 1, '}');
                if (after < 0) return null;
                if (!head.EndsWith(")", StringComparison.Ordinal))
                {
                    if (!invokeEventHead.IsMatch(head))
                        stack.Peek().body.Append(head).Append(' ').Append(text, i, after - i).Append('\n');
                }
                else if (commandHead.IsMatch(head))
                {
                    // command(payload) Name(what its code reaches)
                    var payload = head.IndexOf('(', commandHead.Match(head).Length);
                    var named = payload < 0 ? -1 : SkipCode(head, payload + 1, ')');
                    var reaches = named < 0 ? -1 : head.IndexOf('(', named);
                    if (reaches < 0) return null;
                    stack.Peek().body.Append(head, 0, reaches).Append('\n');
                }
                i = after - 1;
            }
            return stack.Count == 1 && headBuf.ToString().Trim().Length == 0 ? stack.Pop().body.ToString() : null;
        }

        // What of an assembly's lowering is other than the loaded scripts were made with, in words, or null
        static string Differs(Lowered now, Lowered then, string assembly)
        {
            if (now.purr == null) return "it has no simulated code any more";
            if (now.told != then.told)
            {
                // Which simulated classes: each one's part of the facts, by its name
                var was = new Dictionary<string, string>(then.parts, StringComparer.Ordinal);
                var named = new List<string>();
                foreach (var part in now.parts)
                {
                    if (!was.TryGetValue(part.Key, out var old)) named.Add(part.Key + " (new)");
                    else if (old != part.Value) named.Add(part.Key);
                    was.Remove(part.Key);
                }
                foreach (var gone in was.Keys) named.Add(gone + " (gone)");
                return named.Count > 0
                    ? "the fields, simulated methods or commands of " + string.Join(", ", named)
                    : "a type its simulated classes hold";
            }
            // A newly added [Simulate] / [On<T>] method is safe to hot reload unless the loaded assembly already has a
            // plain C# method of that exact name (which Unity could still send MonoBehaviour messages to).
            if (now.methods != null && then.methods != null)
            {
                var known = new HashSet<string>(StringComparer.Ordinal);
                foreach (var m in then.methods) known.Add(m.Class + "\n" + m.Method);
                foreach (var m in now.methods)
                {
                    if (known.Contains(m.Class + "\n" + m.Method)) continue;
                    var loadedType = Type.GetType($"{m.Class}, {assembly}");
                    if (loadedType == null) continue;
                    const BindingFlags Own = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
                    foreach (var existing in loadedType.GetMethods(Own))
                    {
                        if (existing.Name == m.Method)
                            return $"{m.Identity}.{m.Method} is already plain C# in the loaded scripts";
                    }
                }
            }
            if (now.shape == null || now.shape != then.shape) return "a component, singleton, struct, enum, event, input or command it declares";
            return null;
        }

        // Exposed for tests of the live hot-reload gate (LiveTests)
        internal static string CheckChange(string nowPurr, string nowFacts, string thenPurr, string thenFacts, string assembly)
        {
            var now = new Lowered
            {
                purr = nowPurr == null ? null : Encoding.UTF8.GetBytes(nowPurr),
                shape = nowPurr == null ? null : Shape(nowPurr),
            };
            now.told = nowFacts == null ? "" : ParseFacts(nowFacts, out now.parts, out now.methods);
            var then = new Lowered
            {
                purr = thenPurr == null ? null : Encoding.UTF8.GetBytes(thenPurr),
                shape = thenPurr == null ? null : Shape(thenPurr),
            };
            then.told = thenFacts == null ? "" : ParseFacts(thenFacts, out then.parts, out then.methods);
            return Differs(now, then, assembly);
        }

        const string WaitsAs = "The match plays on as it was built. Changes to .purr files, prefabs and scenes still go in as they are saved";

        static void Waits(string assembly, string what, bool putBack)
        {
            if (waits.TryGetValue(assembly, out var said) && said == what) return;
            waits[assembly] = what;
            Debug.LogFormat(LogType.Warning, LogOption.NoStacktrace, null, "{0}",
                $"purr: {assembly}'s C# changed in more than the code of its simulated methods ({what}), which waits for Play's end: " +
                "the scripts Unity has loaded were made for the simulated classes as they were, and Unity loads the new ones when Play ends. " +
                (putBack ? $"{WaitsAs}, and {assembly}'s code does again once that change is undone or Play has ended."
                         : "The match plays on as it was built, and the game isn't built again until Play ends."));
            PurrBuild.Notify($"{assembly}'s change waits for Play's end (the Console says why)");
        }

        /// <summary>
        /// Whether the game may be built for the match that plays: false where the C# Unity itself compiled while
        /// playing changed more than the code of its simulated methods, which the loaded scripts weren't made for.
        /// </summary>
        internal static bool Fits()
        {
            var fits = true;
            foreach (var kept in loaded)
            {
                var what = Differs(Read(kept.Key), kept.Value, kept.Key);
                if (what == null) continue;
                Waits(kept.Key, what, false);
                fits = false;
            }
            return fits;
        }

        // Once an editor's frame while the game plays. True while a compile goes on, which the game's build waits for.
        internal static bool Update()
        {
            if (process != null)
            {
                if (process.HasExited || EditorApplication.timeSinceStartup - startedAt > LimitSeconds) Finish();
                return process != null;
            }
            if (pending.Count == 0) return false;
            // Unity compiles the scripts itself while playing where it is set to, and its compile lowers them
            if (PurrBuild.ScriptsWhilePlaying != 1)
            {
                pending.Clear();
                return false;
            }
            // The game's build waits for a script that changed to be lowered: a .purr file saved with it goes in the
            // same build, not one before. Unity's AssetPostprocessor already batches imported files; 50 ms catches
            // back-to-back saves without adding noticeable latency.
            if (EditorApplication.timeSinceStartup - pendingAt < 0.05) return true;
            string next = null;
            foreach (var assembly in pending)
            {
                if (next == null || string.CompareOrdinal(assembly, next) < 0) next = assembly;
            }
            pending.Remove(next);
            Start(next);
            return process != null;
        }

        [Serializable]
        sealed class Graph
        {
            public Node[] Nodes;
        }

        [Serializable]
        sealed class Node
        {
            public string Annotation;
            public string Action;
            public Variable[] Env;
        }

        [Serializable]
        sealed class Variable
        {
            public string Key;
            public string Value;
        }

        sealed class CachedGraph
        {
            public long written;
            public readonly List<Node> compiles = new List<Node>();
            public readonly Dictionary<string, Node> editorByAssembly = new Dictionary<string, Node>(StringComparer.Ordinal);
        }

        static readonly Dictionary<string, CachedGraph> graphCache = new Dictionary<string, CachedGraph>(StringComparer.OrdinalIgnoreCase);

        // What Unity's build graph runs to compile `assembly` for the editor: the newest graph that has it
        static Node Compile(string assembly)
        {
            var bee = Path.Combine(Project, "Library", "Bee");
            if (!Directory.Exists(bee)) return null;
            var graphs = Directory.GetFiles(bee, "*.dag.json");
            Array.Sort(graphs, (a, b) => File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a)));
            var ending = "/" + assembly + ".dll";
            foreach (var graph in graphs)
            {
                var written = File.GetLastWriteTimeUtc(graph).Ticks;
                if (!graphCache.TryGetValue(graph, out var cached) || cached.written != written)
                {
                    cached = new CachedGraph { written = written };
                    var read = JsonUtility.FromJson<Graph>(File.ReadAllText(graph));
                    foreach (var node in read?.Nodes ?? Array.Empty<Node>())
                    {
                        if (node.Annotation != null && node.Annotation.StartsWith("Csc ", StringComparison.Ordinal)) cached.compiles.Add(node);
                    }
                    graphCache[graph] = cached;
                }
                if (cached.editorByAssembly.TryGetValue(assembly, out var hit))
                {
                    if (hit != null) return hit;
                    continue;
                }
                Node found = null;
                foreach (var node in cached.compiles)
                {
                    var output = node.Annotation.Substring(4).Split(' ')[0];
                    if (!output.EndsWith(ending, StringComparison.Ordinal) || string.IsNullOrEmpty(node.Action)) continue;
                    var response = responseFile.Match(node.Action);
                    if (!response.Success) continue;
                    var text = File.Exists(Path.Combine(Project, response.Groups["path"].Value)) ? File.ReadAllText(Path.Combine(Project, response.Groups["path"].Value)) : "";
                    if (text.Contains("-define:UNITY_EDITOR"))
                    {
                        found = node; // The editor's compile, not a player's
                        break;
                    }
                }
                cached.editorByAssembly[assembly] = found;
                if (found != null) return found;
            }
            return null;
        }

        static readonly Regex responseFile = new Regex("\"@(?<path>[^\"]+\\.rsp)\"");

        static void Start(string assembly)
        {
            HasErrors = false;
            if (structural.TryGetValue(assembly, out var moved))
            {
                Waits(assembly, moved + ": Unity's own compile lists an assembly's scripts", true);
                return;
            }
            Node node;
            try
            {
                node = Compile(assembly);
            }
            catch (Exception e)
            {
                Debug.LogFormat(LogType.Warning, LogOption.NoStacktrace, null, "{0}",
                    $"purr: {assembly}'s C# isn't lowered while the game plays, as Unity's build graph (Library/Bee) couldn't be read ({e.Message}): its change goes in when Play ends");
                return;
            }
            if (node == null)
            {
                Debug.LogFormat(LogType.Warning, LogOption.NoStacktrace, null, "{0}",
                    $"purr: {assembly}'s C# isn't lowered while the game plays, as Unity's build graph (Library/Bee) has no compile of it: its change goes in when Play ends");
                return;
            }
            var action = node.Action.Trim();
            var response = responseFile.Match(action);
            var from = Path.Combine(Project, response.Groups["path"].Value);
            var live = Path.Combine(Project, "Library", "Purr", "live");
            Directory.CreateDirectory(live);
            // The same compile, its DLL written where nothing loads it, with no PDB emitted
            var text = new StringBuilder();
            var listed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var line in File.ReadAllLines(from))
            {
                if (line.StartsWith("-refout:", StringComparison.Ordinal)
                    || line.StartsWith("-pdb:", StringComparison.Ordinal)
                    || line.StartsWith("-debug:", StringComparison.Ordinal)
                    || line == "-debug" || line == "-debug+") continue;
                if (line.StartsWith("-out:", StringComparison.Ordinal)) text.Append($"-out:\"Library/Purr/live/{assembly}.dll\"\n");
                else text.Append(line).Append('\n');
                if (line.Length > 2 && line[0] == '"') listed.Add(line.Trim('"').Replace('\\', '/'));
            }
            text.Append("-debug-\n");
            // A script Unity's compile hasn't listed yet is in none of this: it waits for Unity's own
            if (scripts.TryGetValue(assembly, out var changed))
            {
                foreach (var script in changed)
                {
                    if (listed.Contains(script)) continue;
                    structural[assembly] = $"{script} is new";
                    Waits(assembly, structural[assembly] + ": Unity's own compile lists an assembly's scripts", true);
                    return;
                }
            }
            File.WriteAllText(Path.Combine(live, assembly + ".rsp"), text.ToString());
            // Keep Roslyn's compiler server (VBCSCompiler) warm across edits so a 1-script edit takes ~80 ms instead
            // of cold-starting .NET + JITing Roslyn and the analyzer (~1 s). Keyed to this editor version so two Unity
            // versions never collide on one pipe.
            var sharedFlag = action.IndexOf("-shared", StringComparison.OrdinalIgnoreCase) >= 0 || action.IndexOf("/shared", StringComparison.OrdinalIgnoreCase) >= 0
                ? ""
                : $"-shared:purr-live-{Hash128.Compute(Application.unityVersion + "|" + action.Substring(0, response.Index)).ToString().Substring(0, 12)} ";
            action = action.Remove(response.Index, response.Length).Insert(response.Index, $"{sharedFlag}\"@Library/Purr/live/{assembly}.rsp\"");
            // "program" its arguments
            string program, arguments;
            if (action.StartsWith("\"", StringComparison.Ordinal))
            {
                var end = action.IndexOf('"', 1);
                program = action.Substring(1, end - 1);
                arguments = action.Substring(end + 1).TrimStart();
            }
            else
            {
                var end = action.IndexOf(' ');
                program = end < 0 ? action : action.Substring(0, end);
                arguments = end < 0 ? "" : action.Substring(end + 1);
            }
            var start = new ProcessStartInfo
            {
                FileName = program,
                Arguments = arguments,
                WorkingDirectory = Project,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            foreach (var variable in node.Env ?? Array.Empty<Variable>())
            {
                if (!string.IsNullOrEmpty(variable.Key)) start.EnvironmentVariables[variable.Key] = variable.Value ?? "";
            }
            while (heard.TryDequeue(out _))
            {
            }
            before = Read(assembly);
            try
            {
                var started = new Process { StartInfo = start };
                var into = heard;
                started.OutputDataReceived += (_, e) => { if (e.Data != null) into.Enqueue(e.Data); };
                started.ErrorDataReceived += (_, e) => { if (e.Data != null) into.Enqueue(e.Data); };
                started.Start();
                started.BeginOutputReadLine();
                started.BeginErrorReadLine();
                process = started;
            }
            catch (Exception e)
            {
                Debug.LogFormat(LogType.Warning, LogOption.NoStacktrace, null, "{0}",
                    $"purr: {assembly}'s C# isn't lowered while the game plays, as Unity's compiler couldn't be started ({program}: {e.Message}): its change goes in when Play ends");
                return;
            }
            compiling = assembly;
            startedAt = EditorApplication.timeSinceStartup;
            task = Progress.Start(TaskName, $"Lowering {assembly} for the match that plays", Progress.Options.Indefinite);
        }

        static readonly Regex said = new Regex(@"^(?<file>.+?)\((?<line>\d+),(?<column>\d+)\): (?<kind>error|warning) (?<text>.*)$");

        static void Finish()
        {
            var assembly = compiling;
            var texts = new List<string>();
            int code;
            try
            {
                if (process.HasExited)
                {
                    process.WaitForExit(); // ...and for the last of what it said
                    code = process.ExitCode;
                }
                else
                {
                    process.Kill();
                    code = 1;
                    texts.Add($"error: Unity's compiler took longer than {LimitSeconds} seconds for {assembly} and was ended");
                }
            }
            catch (Exception e)
            {
                code = 1;
                texts.Add("error: Unity's compiler ended unexpectedly: " + e.Message);
            }
            process.Dispose();
            process = null;
            compiling = null;
            Compiles++;
            LastSeconds = EditorApplication.timeSinceStartup - startedAt;
            while (heard.TryDequeue(out var line)) texts.Add(line);
            if (task >= 0 && Progress.Exists(task))
            {
                Progress.Finish(task);
                Progress.Remove(task);
            }
            task = -1;
            PurrBuild.RemoveLocated(ConsoleIdentifier);
            errors.Clear();
            var now = Read(assembly);
            if (code != 0)
            {
                // The C#'s own errors, or the lowering's: each at its file and line, as Unity's compile says them
                // when Play ends. The lowering writes nothing of an assembly with errors, so the game is as it was.
                HasErrors = true;
                var any = false;
                foreach (var text in texts)
                {
                    var match = said.Match(text);
                    if (match.Success && match.Groups["kind"].Value != "error") continue;
                    if (!match.Success && !text.Contains("error")) continue;
                    any = true;
                    var message = "purr: " + (match.Success ? match.Groups["text"].Value : text);
                    var file = match.Success ? match.Groups["file"].Value.Replace('\\', '/') : "";
                    int.TryParse(match.Groups["line"].Value, out var atLine);
                    int.TryParse(match.Groups["column"].Value, out var atColumn);
                    errors.Add(new PurrMessage { text = message, error = true, file = file, line = atLine, column = atColumn });
                    if (!PurrBuild.LogLocated(message, file, atLine, atColumn, true, ConsoleIdentifier))
                    {
                        Debug.LogFormat(LogType.Error, LogOption.NoStacktrace, AssetDatabase.LoadMainAssetAtPath(file), "{0}",
                            match.Success ? $"{file}({atLine},{atColumn}): {message}" : message);
                    }
                }
                if (!any)
                {
                    Debug.LogFormat(LogType.Error, LogOption.NoStacktrace, null, "{0}",
                        $"purr: Unity's compiler ended with {code} for {assembly}" + (texts.Count > 0 ? ", having said:\n" + string.Join("\n", texts) : " and said nothing"));
                }
                PutBack(assembly, before); // Whatever it wrote before it failed
                Debug.LogFormat(LogType.Warning, LogOption.NoStacktrace, null, "{0}",
                    $"purr: {assembly}'s C# has errors, so the match plays on as it was built: fix what is said above and save, and the change goes in");
                PurrBuild.Notify($"{assembly} has errors: the match plays on as it was (see the Console)");
                return;
            }
            var what = Differs(now, loaded[assembly], assembly);
            if (what != null)
            {
                PutBack(assembly, before);
                Waits(assembly, what, true);
                return;
            }
            // Its simulated classes are as the loaded scripts were made for again: its code goes in as it changes
            waits.Remove(assembly);
            // The code of its simulated methods alone: the editor's build takes it from here
            if (lowered.Add(assembly) && lowered.Count == 1)
            {
                File.WriteAllText(Mark, "Library/Purr/csharp has C# lowered while a match played, outside Unity's own compile: put back when Play ends (PurrLive.cs)");
            }
            PurrBuild.ChangedNow();
        }

        // Play ends: what waits is Unity's to compile and load now
        internal static void End()
        {
            if (process != null)
            {
                try
                {
                    if (!process.HasExited) process.Kill();
                }
                catch (Exception)
                {
                    // It ended meanwhile
                }
                process.Dispose();
                process = null;
                if (before != null && compiling != null) PutBack(compiling, before);
            }
            if (task >= 0 && Progress.Exists(task)) Progress.Remove(task);
            task = -1;
            compiling = null;
            before = null;
            HasErrors = false;
            // What was lowered here goes with the Play it was for: the files are Unity's last compile's again, and
            // Unity's compile of what changed, which starts now, lowers it itself
            if (lowered.Count > 0)
            {
                foreach (var assembly in lowered)
                {
                    if (loaded.TryGetValue(assembly, out var was)) PutBack(assembly, was);
                }
                lowered.Clear();
                File.Delete(Mark);
            }
            pending.Clear();
            waits.Clear();
            structural.Clear();
            scripts.Clear();
            errors.Clear();
            loaded.Clear();
            PurrBuild.RemoveLocated(ConsoleIdentifier);
        }
    }
}
