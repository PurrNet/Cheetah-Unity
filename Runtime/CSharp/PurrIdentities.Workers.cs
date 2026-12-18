// The game's [Worker] methods, started by plain C# (notes/csharp/workers.md). The post-processor writes a start into
// each (IdentityWeaver.cs, Workers): where the running game has the worker, its call is begun here, given each value
// the call passes, written as the game's C lays its inputs out, and started on the game's worker threads; its task is
// done in the frame its result comes back in, before that frame's [View]s run. A value C# can't give the game, a
// game built from other code, and a call off Unity's thread leave the method's own C# to run, said once.
//
// A call makes its task and one small object that waits for it; what it is given is written into memory the runner
// keeps (PurrLocalWriter). A frame with nothing waiting asks the game nothing.

using System;
using System.Collections.Generic;

namespace PurrNet.Cheetah.Unity
{
    public static unsafe partial class PurrIdentities
    {
        static int unityThread;

        [global::UnityEngine.RuntimeInitializeOnLoadMethod(global::UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void HookWorkers()
        {
            unityThread = global::System.Threading.Thread.CurrentThread.ManagedThreadId;
            PurrRunner.WorkDone = runner =>
            {
                if (host.Runner == runner) host.Worked(runner);
            };
        }

        sealed partial class Host
        {
            // What is kept of a [Worker] for the running game (IdentityWorker.Kept): its place among the game's
            // workers, where each of its parameters goes among its inputs, and where its result is read. What writes
            // and reads each is made the first time a value of its type is given or awaited.
            sealed class Worker
            {
                internal int Index;
                internal int Size;                  // Its inputs' bytes: 0 for one that takes nothing
                internal PurrSchemaField[] Inputs;  // Each parameter's field, in the method's order
                internal object[] Writes;           // PurrCodec<P> of each
                internal int ResultType;
                internal PurrSchemaField Result;
                internal object Reads;              // PurrCodec<T> of its result
                internal bool Refused;              // A value of the call begun couldn't be given
            }

            // A call that waits for its result
            abstract class Waiting
            {
                internal Worker Of;
                internal string Method;
                internal abstract TaskState State { get; }
                internal abstract bool Read(PurrPacket packet, byte* value, uint stride, PurrRunner runner);
            }

            sealed class Waiting<T> : Waiting
            {
                internal TaskState<T> Task;
                internal override TaskState State => Task;

                internal override bool Read(PurrPacket packet, byte* value, uint stride, PurrRunner runner)
                {
                    var codec = (PurrCodec<T>)Of.Reads;
                    if (value == null || Of.Result.offset + (uint)codec.Size > stride) return false;
                    Task.value = codec.Read(value + Of.Result.offset, packet, runner, default);
                    return true;
                }
            }

            readonly Dictionary<ulong, Waiting> working = new Dictionary<ulong, Waiting>();
            PurrLocalWriter workWriter;
            byte* workInto;

            // The game's worker of a [Worker] method, by the name its code has there: null, said once, where the game
            // hasn't it or takes other parameters (it was built from other code)
            Worker Found(IdentityWorker worker, PurrSchema schema)
            {
                var index = -1;
                for (var i = 0; i < schema.workers.Length && index < 0; i++)
                {
                    if (schema.workers[i].name == worker.Name) index = i;
                }
                if (index < 0)
                {
                    PurrLayout.Say($"Purr: the running game has no worker for {worker.Method}, so its work runs on Unity's thread. Build the game again.");
                    return null;
                }
                var inputs = schema.Type(schema.workers[index].inputs);
                var result = schema.Type(schema.workers[index].result);
                var kept = new Worker
                {
                    Index = index, Size = inputs != null ? (int)inputs.size : 0, Inputs = new PurrSchemaField[worker.Inputs.Length],
                    Writes = new object[worker.Inputs.Length], ResultType = schema.workers[index].result, Result = result?.Field("value"),
                };
                var same = kept.Result != null && (inputs != null ? inputs.fields.Length : 0) == worker.Inputs.Length;
                for (var i = 0; same && i < worker.Inputs.Length; i++)
                {
                    kept.Inputs[i] = inputs.Field(worker.Inputs[i]);
                    same = kept.Inputs[i] != null;
                }
                if (same) return kept;
                PurrLayout.Say($"Purr: {worker.Method} isn't what the running game's worker takes and returns, so its work runs on Unity's thread. Build the game again.");
                return null;
            }

            internal override bool WorkBegin(IdentityWorker worker)
            {
                var runner = Runner;
                if (runner == null || runner.Schema == null) return false;
                // Everything of a task is Unity's thread's: a call from another runs the method's own code there
                if (global::System.Threading.Thread.CurrentThread.ManagedThreadId != unityThread) return false;
                if (worker.Host != this || worker.Generation != Generation)
                {
                    worker.Host = this;
                    worker.Generation = Generation;
                    worker.Kept = Found(worker, runner.Schema);
                }
                if (!(worker.Kept is Worker kept)) return false;
                kept.Refused = false;
                workInto = runner.WorkBegin(kept.Size, out workWriter);
                return true;
            }

            internal override void WorkGive<P>(IdentityWorker worker, int input, P value)
            {
                var kept = (Worker)worker.Kept;
                if (kept.Refused) return;
                var field = kept.Inputs[input];
                if (kept.Writes[input] == null)
                {
                    var made = PurrCodecs.Make(typeof(P), field.type, Runner.Schema, field.element);
                    if (!(made is PurrCodec<P> fits) || fits.Size != field.size || field.offset + field.size > kept.Size)
                    {
                        PurrLayout.Say($"Purr: {worker.Method} takes `{worker.Inputs[input]}`, a {typeof(P).Name} the game's worker can't be given ({field.type} there), so its work runs on Unity's thread. " +
                                       "Pass numbers, text, structs, arrays, lists, dictionaries and sets of those, and build the game again.");
                        kept.Refused = true;
                        return;
                    }
                    kept.Writes[input] = made;
                }
                ((PurrCodec<P>)kept.Writes[input]).Write(value, workInto + field.offset, workWriter, -1);
            }

            internal override bool WorkStart<T>(IdentityWorker worker, out PurrTask<T> task)
            {
                task = default;
                var kept = (Worker)worker.Kept;
                var runner = Runner;
                if (kept.Refused || runner == null) return false;
                if (kept.Reads == null)
                {
                    var made = PurrCodecs.Make(typeof(T), kept.Result.type, runner.Schema, kept.Result.element);
                    if (!(made is PurrCodec<T> fits) || fits.Size != kept.Result.size)
                    {
                        PurrLayout.Say($"Purr: {worker.Method} returns a {typeof(T).Name} the game's worker can't give back ({kept.Result.type} there), so its work runs on Unity's thread. " +
                                       "Return numbers, text, structs, arrays, lists, dictionaries and sets of those, and build the game again.");
                        worker.Kept = null; // Not asked again for this game
                        return false;
                    }
                    kept.Reads = made;
                }
                var work = runner.WorkStart(kept.Index, worker.Priority, kept.Size > 0);
                if (work == 0) return false;
                var state = new TaskState<T> { work = work, host = this };
                working[work] = new Waiting<T> { Of = kept, Method = worker.Method, Task = state };
                task = new PurrTask<T>(state);
                return true;
            }

            internal override void WorkPriority(ulong work, WorkerPriority priority)
            {
                if (working.ContainsKey(work)) Runner?.WorkPriority(work, (int)priority);
            }

            internal override void WorkEnd(ulong work)
            {
                if (working.Remove(work)) Runner?.WorkEnd(work);
            }

            // The work that came back since the last frame: each one's result read, its work ended, and what awaits
            // its task run. One the game refused throws where it is awaited; one the game dropped (it was built again
            // while the work ran) is abandoned, so a [View] that waited for it is run again.
            internal void Worked(PurrRunner runner)
            {
                if (working.Count == 0) return;
                for (var work = runner.WorkNext(); work != 0; work = runner.WorkNext())
                {
                    if (!working.TryGetValue(work, out var waiting))
                    {
                        runner.WorkEnd(work);
                        continue;
                    }
                    working.Remove(work);
                    var became = runner.WorkResult(work, waiting.Of.ResultType, out var packet, out var value, out var stride);
                    var read = became == 2 && waiting.Read(packet, value, stride, runner);
                    runner.WorkEnd(work);
                    var state = waiting.State;
                    state.work = 0;
                    if (read) state.Finish();
                    else if (became == 2 || became == 3)
                        state.Fail(new InvalidOperationException($"{waiting.Method}'s worker in the running game takes or returns other values than this code's. Build the game again."));
                    else state.Abandon();
                    if (working.Count == 0) return;
                }
            }

            // The game ended: nothing it was asked comes back
            internal void WorkStopped()
            {
                if (working.Count == 0) return;
                var left = new List<Waiting>(working.Values);
                working.Clear();
                foreach (var waiting in left)
                {
                    waiting.State.work = 0;
                    waiting.State.Abandon();
                }
            }
        }
    }
}
