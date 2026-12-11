using System;
using System.Collections.Generic;
using System.Text;
using Unity.Profiling;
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
        public uint ticksAgain;      // Among the ticks, the ones a client ran again after a correction (its rollbacks)
        public double againMs;       // ...and what they took, systems and what follows them together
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

        // The window asks, or Unity's own Profiler records (its PurrNet Simulation module's counters, Count)
        void ApplyProfiling()
        {
            var want = Profiling || UnityEngine.Profiling.Profiler.enabled;
            if (profilingApplied == want) return;
            profilingApplied = want;
            library.Profile(embed, (byte)(want ? 1 : 0));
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
            if (at + 12 <= size)
            {
                profile.ticksAgain = U32(p, ref at);
                profile.againMs = F64(p, ref at);
            }
            return profile;
        }

        // Unity's Profiler: the match's counters, which the editor's PurrNet Simulation module charts
        // (Editor/PurrProfilerModule.cs). Set each frame the match is timed, from what it measured since the last one.
        // Tick and Systems are a tick's, the frame's ticks on the whole, and stay until another tick; Run again is
        // the time this frame's corrections took to run ticks again (a client's rollbacks)
        internal const string TickCounter = "Purr Tick", SystemsCounter = "Purr Systems", AgainCounter = "Purr Run again",
            TicksCounter = "Purr Ticks", TicksAgainCounter = "Purr Ticks run again";
        static readonly Counter tickCounter = new Counter(TickCounter, ProfilerMarkerDataUnit.TimeNanoseconds, false);
        static readonly Counter systemsCounter = new Counter(SystemsCounter, ProfilerMarkerDataUnit.TimeNanoseconds, false);
        static readonly Counter againCounter = new Counter(AgainCounter, ProfilerMarkerDataUnit.TimeNanoseconds, true);
        static readonly Counter ticksCounter = new Counter(TicksCounter, ProfilerMarkerDataUnit.Count, true);
        static readonly Counter ticksAgainCounter = new Counter(TicksAgainCounter, ProfilerMarkerDataUnit.Count, true);

        // A counter of Unity's Profiler, a 64-bit value it reads at the end of each frame (zeroed then where `reset`),
        // through the engine's own API: ProfilerCounterValue<T> is a package's (com.unity.profiling.core), not Unity's
        sealed class Counter
        {
            readonly long* slot;

            public Counter(string name, ProfilerMarkerDataUnit unit, bool reset)
            {
                slot = (long*)global::Unity.Profiling.LowLevel.Unsafe.ProfilerUnsafeUtility.CreateCounterValue(out _, name,
                    ProfilerCategory.Scripts, global::Unity.Profiling.LowLevel.MarkerFlags.Counter,
                    (byte)global::Unity.Profiling.LowLevel.ProfilerMarkerDataType.Int64, (byte)unit, sizeof(long),
                    ProfilerCounterOptions.FlushOnEndOfFrame | (reset ? ProfilerCounterOptions.ResetToZeroOnFlush : 0));
            }

            public long Value
            {
                set { if (slot != null) *slot = value; }
            }
        }

        // The totals as the last frame read them: a frame's are what was added since
        bool counted;
        uint countedTicks, countedAgain;
        double countedSystems, countedAfter, countedAgainMs;

        // After the frame: what it measured, into the counters. Reads the block in place, allocating nothing
        void Count()
        {
            if (!profilingApplied || embed == IntPtr.Zero)
            {
                if (counted)
                {
                    tickCounter.Value = 0;
                    systemsCounter.Value = 0;
                }
                counted = false;
                return;
            }
            uint size;
            var p = library.ProfileOf(embed, &size);
            if (p == null || size < 32 || *(uint*)p != 1) return;
            var ticks = *(uint*)(p + 4);
            var systemsMs = *(double*)(p + 8);
            var afterMs = *(double*)(p + 16);
            var rows = *(uint*)(p + 24) + *(uint*)(p + 28);
            var at = 32u;
            for (var i = 0u; i < rows && at + 42 <= size; i++)
            {
                at += 40;
                at += 2u + *(ushort*)(p + at);   // The name
                if (at + 2 > size) return;
                at += 2u + *(ushort*)(p + at);   // ...and the file
            }
            uint again = 0;
            double againMs = 0;
            if (at + 12 <= size)
            {
                again = *(uint*)(p + at);
                againMs = *(double*)(p + at + 4);
            }
            if (counted && ticks >= countedTicks)
            {
                var ran = ticks - countedTicks;
                if (ran > 0)
                {
                    tickCounter.Value = (long)((systemsMs - countedSystems + afterMs - countedAfter) / ran * 1e6);
                    systemsCounter.Value = (long)((systemsMs - countedSystems) / ran * 1e6);
                }
                ticksCounter.Value = (int)ran;
                ticksAgainCounter.Value = (int)(again - countedAgain);
                againCounter.Value = (long)((againMs - countedAgainMs) * 1e6);
            }
            counted = true;
            countedTicks = ticks;
            countedAgain = again;
            countedSystems = systemsMs;
            countedAfter = afterMs;
            countedAgainMs = againMs;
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
