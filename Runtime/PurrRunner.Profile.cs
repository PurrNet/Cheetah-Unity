using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace PurrNet.Simulation.Unity
{
    // Where the match's time goes, for the editor's Profiler window (Window > PurrNet Simulation > Profiler;
    // notes/unity/profiler-window.md): the embed times each system of a tick and each view of a frame while it is
    // asked to (purr_embed_profile), and hands what it measured over as numbers that add up from the start
    // (purr_embed_profile_of), which the window takes twice and subtracts.

    /// <summary>A system or a view, and what was measured of it since the match began.</summary>
    internal sealed class PurrProfileRow
    {
        public string name;          // purrc's: the C# lowering's for a class's method
        public string file;          // As the build named it; null in a build without names
        public int line, column;
        public ulong revision;       // Another when the row is another declaration's, after a reload
        public ulong measurements;   // Times it ran while measured
        public double totalMs;       // ...and how long those took, all together
        public double lastMs;        // The last one
    }

    /// <summary>What the match measured, as it was when it was read.</summary>
    internal sealed class PurrProfile
    {
        public double readAt;        // Time.realtimeSinceStartupAsDouble
        public uint ticks;           // Ticks measured
        public double systemsMs;     // ...their systems, all together
        public double afterMs;       // ...and what follows them in a tick: structural changes, handlers, tasks
        public readonly List<PurrProfileRow> systems = new List<PurrProfileRow>();
        public readonly List<PurrProfileRow> views = new List<PurrProfileRow>();
    }

    public sealed unsafe partial class PurrRunner
    {
        /// <summary>
        /// Whether the match measures where its time goes, as the Profiler window asks: each system and view is
        /// timed, which reads the clock around each. Off, nothing is.
        /// </summary>
        internal static bool Profiling;

        bool profilingApplied; // What this runner's embed was told, before its frame

        void ApplyProfiling()
        {
            if (profilingApplied == Profiling) return;
            profilingApplied = Profiling;
            library.Profile(embed, (byte)(Profiling ? 1 : 0));
        }

        // A name is made once for its row (a system's or a view's, at its place), while the row is the same
        // declaration: a revision counts a row's own declarations
        readonly Dictionary<(uint row, ulong revision, int which), string> profileNames = new Dictionary<(uint, ulong, int), string>();

        /// <summary>What the match measured since it began; null where no match runs, or none was measured yet.</summary>
        internal PurrProfile ReadProfile()
        {
            if (embed == IntPtr.Zero) return null;
            uint size;
            var p = library.ProfileOf(embed, &size);
            if (p == null || size < 32) return null;
            var at = 0u;
            if (U32(p, ref at) != 1) return null; // Another layout than this package reads
            var profile = new PurrProfile { readAt = Time.realtimeSinceStartupAsDouble };
            profile.ticks = U32(p, ref at);
            profile.systemsMs = F64(p, ref at);
            profile.afterMs = F64(p, ref at);
            var systems = U32(p, ref at);
            var views = U32(p, ref at);
            for (var i = 0u; i < systems + views; i++)
            {
                if (at + 40 > size) return null;
                var row = new PurrProfileRow
                {
                    revision = U64(p, ref at),
                    measurements = U64(p, ref at),
                    totalMs = F64(p, ref at),
                    lastMs = F64(p, ref at),
                    line = (int)U32(p, ref at),
                    column = (int)U32(p, ref at),
                };
                row.name = Text(p, size, ref at, (i, row.revision, 0));
                row.file = Text(p, size, ref at, (i, row.revision, 1));
                if (row.name == null) return null;
                (i < systems ? profile.systems : profile.views).Add(row);
            }
            return profile;
        }

        static uint U32(byte* p, ref uint at)
        {
            var value = *(uint*)(p + at);
            at += 4;
            return value;
        }

        static ulong U64(byte* p, ref uint at)
        {
            var value = *(ulong*)(p + at);
            at += 8;
            return value;
        }

        static double F64(byte* p, ref uint at)
        {
            var value = *(double*)(p + at);
            at += 8;
            return value;
        }

        string Text(byte* p, uint size, ref uint at, (uint row, ulong revision, int which) key)
        {
            if (at + 2 > size) return null;
            var n = *(ushort*)(p + at);
            at += 2;
            if (at + n > size) return null;
            var start = at;
            at += n;
            if (n == 0) return key.which == 1 ? null : "";
            if (profileNames.TryGetValue(key, out var known)) return known;
            var text = Encoding.UTF8.GetString(p + start, n);
            profileNames[key] = text;
            return text;
        }
    }
}
