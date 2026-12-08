// A crowd that moves is written by Unity's worker threads (notes/unity/placing-job.md). An object the simulation
// moved is written its place by one call into Unity on the main thread, a tenth of a microsecond each, which for
// thousands that move every frame is most of what showing them costs. Unity writes Transforms from its job threads
// through a TransformAccessArray: the objects whose only work is that write are kept in one, and a frame in which
// thousands of them moved hands them to a job, waited for inside the placing, so what runs after it sees every
// object where the match has it, as before.
//
// The array costs more to make than a frame of it saves, and a job costs something for every object in it, moved or
// not: so it is made only for a crowd whose entities stayed the same for some frames, used only in a frame in which
// enough of its objects moved, and let go with the first frame whose entities are others.

using System;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.Jobs;

namespace PurrNet.Simulation.Unity
{
    public sealed unsafe partial class PurrRunner
    {
        // Off for the tests' measure to hold the job against the main thread's writes
        internal static bool PlacesByJob = true;
        // How many frames a job wrote objects in, and how many objects the job's array holds now (the tests)
        internal int JobFrames;
        internal int JobHolds => jobValid ? jobCount : 0;
        // ...and the stopwatch's ticks those jobs took, how many times the array was made, and how many times it
        // was let go for being no faster than the main thread (the tests' measure)
        internal long JobTicks;
        internal int JobBuilds, JobSlow;

        // A job is worth scheduling from this many moved objects and a quarter of those it holds (it looks at each
        // one it holds, and a thousand objects are written no faster by a job than by the main thread; measured:
        // notes/optimize-later/unity-frame.md); the array is made once the Transform section's entities stayed the
        // same this many frames, twice as many each time one was let go younger than `JobLives` frames, up to
        // `JobLong`
        const int JobFew = 1000, JobSettled = 4, JobLives = 16, JobLong = 512;

        TransformAccessArray jobAccess;     // The objects a job writes, in no order of the packet's
        bool jobValid;                      // ...which are the kept section's rows `jobRows`, while this holds
        PurrEntity[] jobViews = Array.Empty<PurrEntity>(); // Each one's view
        Transform[] jobScratch;             // Their Transforms as the array is made, as many as it holds
        int* jobRows;                       // Each one's row in the Transform section
        ulong* jobMask;                     // By the section's row: a job writes it
        int jobRoom, jobMaskRoom, jobCount, jobSection;
        long jobHead;                       // Where the kept section's values start
        int jobStable;                      // The frames in a row whose Transform section had the last one's entities
        int jobNeed = JobSettled, jobBuiltAt, jobUnworthy;

        struct PlaceJob : IJobParallelForTransform
        {
            [NativeDisableUnsafePtrRestriction] public byte* now, then;
            [NativeDisableUnsafePtrRestriction] public int* rows;
            public long stride;
            public int position, rotation, scale;

            // As PlaceRow: what differs from the row kept is written, and nothing else is asked
            public void Execute(int index, TransformAccess transform)
            {
                var at = rows[index] * stride;
                var value = now + at;
                var last = then + at;
                var went = !Same12(value + position, last + position) || !Same12(value + rotation, last + rotation)
                    || ((uint*)(value + rotation))[3] != ((uint*)(last + rotation))[3];
                var grew = !Same12(value + scale, last + scale);
                if ((!went && !grew) || !transform.isValid) return;
                if (went) transform.SetLocalPositionAndRotation(*(Vector3*)(value + position), *(Quaternion*)(value + rotation));
                if (grew) transform.localScale = *(Vector3*)(value + scale);
            }
        }

        // An object a job may write: placed by its own row under the parent it has, moved before (where it was is
        // kept for when it is let go), and with nothing of the physics' that a move tells (PlaceRow's long way)
        static bool JobTakes(PurrEntity view)
        {
            return view.Placed && view.PlacedRow && view.Moved && !view.Collides && !view.Collides2D;
        }

        // A quiet frame's moved objects, by a job where enough of them moved: the `n` rows of the Transform section
        // against the values kept of them (`was`, after `head` bytes of their entities), which are the frame's from
        // here on. False where the main thread is to write them all (PlaceMoved).
        bool JobPlaced(int count, int n, uint* rowEntities, byte* was, long head)
        {
            if (!PlacesByJob)
            {
                if (jobValid) JobEnd(true);
                return false;
            }
            if (!jobValid && (jobStable < jobNeed || n < JobFew)) return false;
            // How many moved, by four rows of every 64
            var stride = (long)placeStride;
            int looked = 0, differ = 0;
            for (var from = 5; from < n; from += 16)
            {
                looked++;
                if (!SameBytes(placeValues + from * stride, was + from * stride, stride)) differ++;
            }
            if (looked == 0) return false;
            if (!jobValid)
            {
                if ((long)n * differ / looked < JobFew + n / 4) return false;
                if (global::Unity.Jobs.LowLevel.Unsafe.JobsUtility.JobWorkerCount < 1) return false; // The main thread would run it
                JobBuild(count, n, rowEntities, head);
                if (!jobValid) return false;
            }
            var mine = (int)((long)jobCount * differ / looked);
            if (mine < JobFew + jobCount / 4) return false;

            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            new PlaceJob
            {
                now = placeValues, then = was, rows = jobRows, stride = stride,
                position = transformPosition, rotation = transformRotation, scale = transformScale,
            }.Schedule(jobAccess).Complete();
            var took = System.Diagnostics.Stopwatch.GetTimestamp() - started;
            JobFrames++;
            JobTicks += took;
            Placings += mine;

            // The rows no job writes, and the frame's values kept
            var missed = 0;
            for (var from = 0; from < n; from += 64)
            {
                var rows = Math.Min(64, n - from);
                var now = placeValues + from * stride;
                var then = was + from * stride;
                if (UnsafeUtility.MemCmp(now, then, rows * stride) == 0) continue;
                var word = jobMask[from >> 6];
                for (var k = 0; word != ulong.MaxValue && k < rows; k++)
                {
                    if ((word >> k & 1) != 0) continue;
                    var value = now + k * stride;
                    if (SameBytes(value, then + k * stride, stride)) continue;
                    var e = rowEntities[from + k];
                    if (e >= (uint)count) continue;
                    var view = byRow[e];
                    if (view == null) continue;
                    PlaceRow(view, (int)e, value, then + k * stride);
                    if (JobTakes(view)) missed++;
                }
                Buffer.MemoryCopy(now, then, rows * stride, rows * stride);
            }
            // Held against 0.12 microseconds an object, which the main thread's write is: a job that is no faster
            // (every object under one root is one thread's; a machine with few threads) is let go for long
            if (took * 25_000_000L > mine * 3L * System.Diagnostics.Stopwatch.Frequency)
            {
                if (++jobUnworthy >= 3)
                {
                    JobEnd(false);
                    jobNeed = JobLong;
                    JobSlow++;
                }
            }
            else jobUnworthy = 0;
            // Objects that could be a job's and aren't in its array (they first moved after it was made): made again
            if (jobValid && missed > 256 + jobCount / 4) JobEnd(true);
            return true;
        }

        // The array of the objects a job may write, of the frame's Transform section
        void JobBuild(int count, int n, uint* rowEntities, long head)
        {
            if (jobViews.Length < n) jobViews = new PurrEntity[Math.Max(n, jobViews.Length * 2)];
            if (jobRoom < n)
            {
                if (jobRows != null) UnsafeUtility.Free(jobRows, Allocator.Persistent);
                jobRoom = Math.Max(n, jobRoom * 2);
                jobRows = (int*)UnsafeUtility.Malloc((long)jobRoom * 4, 4, Allocator.Persistent);
            }
            var words = (n + 63) >> 6;
            if (jobMaskRoom < words)
            {
                if (jobMask != null) UnsafeUtility.Free(jobMask, Allocator.Persistent);
                jobMaskRoom = Math.Max(words, jobMaskRoom * 2);
                jobMask = (ulong*)UnsafeUtility.Malloc((long)jobMaskRoom * 8, 8, Allocator.Persistent);
            }
            UnsafeUtility.MemClear(jobMask, (long)words * 8);
            var found = 0;
            for (var r = 0; r < n; r++)
            {
                var e = rowEntities[r];
                if (e >= (uint)count) continue;
                var view = byRow[e];
                if (ReferenceEquals(view, null) || !JobTakes(view)) continue;
                jobViews[found] = view;
                jobRows[found++] = r;
            }
            if (found < JobFew)
            {
                // Too few for a job: not looked for again until the section stayed as it is for twice as long
                Array.Clear(jobViews, 0, found);
                jobNeed = Math.Min(jobNeed * 2, JobLong);
                jobStable = 0;
                return;
            }
            if (jobScratch == null || jobScratch.Length != found) jobScratch = new Transform[found];
            for (var k = 0; k < found; k++)
            {
                var view = jobViews[k];
                var self = view.Self;
                if (ReferenceEquals(self, null)) self = view.Self = view.transform;
                jobScratch[k] = self;
                jobMask[jobRows[k] >> 6] |= 1UL << (jobRows[k] & 63);
            }
            jobAccess = new TransformAccessArray(jobScratch);
            Array.Clear(jobScratch, 0, found);
            jobCount = found;
            jobSection = n;
            jobHead = head;
            jobBuiltAt = frames;
            jobUnworthy = 0;
            jobValid = true;
            JobBuilds++;
        }

        // The frame's Transform section isn't the one the array was made for (or the array is to be made again,
        // `again`): the array is let go. What a job wrote to each object is the row kept of it, which is what its
        // view is told it was placed by, so the long way holds the next value against that (Place).
        void JobEnd(bool again)
        {
            if (!again) jobStable = 0;
            if (!jobValid) return;
            jobValid = false;
            if (!again) jobNeed = frames - jobBuiltAt < JobLives ? Math.Min(jobNeed * 2, JobLong) : JobSettled;
            if (placedWhole && placedRows == jobSection)
            {
                var values = placedKept.At + jobHead;
                var stride = (long)placedStride;
                for (var k = 0; k < jobCount; k++)
                {
                    var view = jobViews[k];
                    if (!view.Placed || !view.PlacedRow) continue; // Let go since: where it goes isn't the runner's
                    var value = values + jobRows[k] * stride;
                    view.PlacedPosition = *(Vector3*)(value + transformPosition);
                    view.PlacedTurn = *(Quaternion*)(value + transformRotation);
                    view.PlacedSize = *(Vector3*)(value + transformScale);
                }
            }
            Array.Clear(jobViews, 0, jobCount);
            jobCount = 0;
            if (jobAccess.isCreated) jobAccess.Dispose();
        }

        // The runner stops: nothing of a job's is kept
        void JobFree()
        {
            jobValid = false;
            Array.Clear(jobViews, 0, jobViews.Length);
            jobCount = 0;
            jobStable = 0;
            jobNeed = JobSettled;
            if (jobAccess.isCreated) jobAccess.Dispose();
            if (jobRows != null) UnsafeUtility.Free(jobRows, Allocator.Persistent);
            if (jobMask != null) UnsafeUtility.Free(jobMask, Allocator.Persistent);
            jobRows = null;
            jobMask = null;
            jobRoom = jobMaskRoom = 0;
        }
    }
}
