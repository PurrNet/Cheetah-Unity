using System;
using System.Collections.Generic;
using PurrNet.Cheetah.Unity;
using UnityEditor;
using UnityEngine;

namespace PurrNet.Cheetah.Editor
{
    // What the Profiler window read of a match, kept to be looked at (notes/unity/profiler-window.md). Its clock and its
    // frames are the match's own: they stand still while it's paused, Record is off or no match runs, so "the last second" is
    // the last one that was measured, however long ago that was.
    [Serializable]
    internal sealed class PurrProfilerHistory
    {
        internal const double ReadEvery = 0.25, KeptSeconds = 16;

        // What was measured, and when: the clock and the frames of this, and the runner's part of Unity's frame then
        [Serializable]
        internal sealed class Read
        {
            public PurrProfile profile;
            public double at;
            public int frame;
            public double matchMs, showMs;
        }

        public List<Read> reads = new List<Read>(); // The oldest first
        public double clearedAt;                    // Where "Since cleared" starts: a read's `at`
        public double clock;                        // Seconds the match was measured
        public int frames;                          // ...and Unity's frames in them

        public uint ticksRead;                      // As the last read had them, kept or not

        [NonSerialized] double seenAt, readAt;
        [NonSerialized] int seenFrame, still;
        [NonSerialized] bool seen;

        internal Read Last => reads.Count > 0 ? reads[reads.Count - 1] : null;

        // No tick ran in half a second: the match is paused
        internal bool Still => still >= 2;

        // An editor update. True where it's time to read, four times a second
        internal bool Goes(double now, int frame, bool measuring, bool paused)
        {
            if (!measuring)
            {
                seen = false;
                return false;
            }
            if (seen && paused && frame == seenFrame) // The editor is, and shows no frame but one stepped
            {
                seenAt = now;
                return false;
            }
            if (seen)
            {
                clock += now - seenAt;
                frames += Math.Max(0, frame - seenFrame);
            }
            seen = true;
            seenAt = now;
            seenFrame = frame;
            if (Last != null && clock - readAt < ReadEvery) return false;
            readAt = clock;
            return true;
        }

        // A read in which no tick ran isn't kept, so a pause pushes nothing out and its time isn't the ticks'. Once it's a
        // pause, the read it began in goes too, which has some of its time: the ticks of it are the next one's
        internal void Add(PurrProfile profile, double matchMs, double showMs)
        {
            if (Last != null && profile.ticks == ticksRead)
            {
                if (++still == 2 && reads.Count > 2) reads.RemoveAt(reads.Count - 1);
                return;
            }
            ticksRead = profile.ticks;
            if (Last != null && Still) readAt = clock = Last.at + ReadEvery;
            still = 0;
            if (Last != null && profile.ticks < Last.profile.ticks) Restart(); // Another match, in the same runner
            reads.Add(new Read { profile = profile, at = clock, frame = frames, matchMs = matchMs, showMs = showMs });
            if (reads.Count == 1) clearedAt = clock;
            // The oldest go, but for the one Clear left, the first
            while (reads.Count > 2)
            {
                var oldest = reads[0].at == clearedAt ? 1 : 0;
                if (clock - reads[oldest].at <= KeptSeconds || oldest >= reads.Count - 1) break;
                reads.RemoveAt(oldest);
            }
        }

        // "Since cleared" starts here. What another match left goes whole
        internal void Clear(bool running)
        {
            var last = Last;
            Restart();
            if (!running || last == null) return;
            reads.Add(last);
            clearedAt = last.at;
        }

        // A match of its own from here on
        internal void Restart()
        {
            reads.Clear();
            clearedAt = clock;
            still = 0;
        }

        // The read `seconds` before the last, or the one Clear left for 0; null where there's none but the last
        internal Read Before(double seconds)
        {
            if (reads.Count < 2) return null;
            var last = Last;
            var best = reads[0];
            foreach (var read in reads)
            {
                if (seconds <= 0 ? read.at <= clearedAt : read.at <= last.at - seconds) best = read;
            }
            return ReferenceEquals(best, last) ? null : best;
        }

        // Scripts reload after an edit, and the numbers that said what to edit are still wanted: kept for this session of
        // the editor, not in the window's layout, which is a file of the project's
        const string Key = "PurrNet.Cheetah.ProfilerHistory";

        internal void Save()
        {
            if (reads.Count > 1) SessionState.SetString(Key, JsonUtility.ToJson(this));
            else SessionState.EraseString(Key);
        }

        internal static PurrProfilerHistory Saved()
        {
            var text = SessionState.GetString(Key, "");
            return (string.IsNullOrEmpty(text) ? null : JsonUtility.FromJson<PurrProfilerHistory>(text)) ?? new PurrProfilerHistory();
        }
    }
}
