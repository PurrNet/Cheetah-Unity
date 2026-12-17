// PurrTask: what an `async` method of the game's returns. In simulated code Purr runs the task, and what is here is
// only what the C# compiler needs to accept it. In plain C# (a [Local] async method, which a [View] or an
// [On<T>, Local] starts) it is run by what is here: until its first `await` as it is called, and on from there on
// Unity's thread, as its SynchronizationContext runs what is posted to it each frame. `PurrTask.Run(BuildMesh, source)`
// does a [Worker] method's work on a thread of .NET's pool. notes/csharp/workers.md.
//
// Everything of a task but the worker's own work happens on Unity's thread, so nothing here is locked.

using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Threading;

namespace PurrNet.Cheetah
{
    /// <summary>
    /// Marks a static method that does long work away from Unity's thread, such as building a chunk's mesh. Start it
    /// with <c>await PurrTask.Run(BuildMesh, source)</c> in a <c>[Local] async PurrTask</c> method. It gets its own copy
    /// of what it takes, so it can't use Unity's objects, the match or static fields that change.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method)] public sealed class WorkerAttribute : Attribute { }

    /// <summary>What an <c>async</c> method returns when it gives no value.</summary>
    [AsyncMethodBuilder(typeof(PurrTaskBuilder))]
    public struct PurrTask
    {
        internal readonly TaskState state;
        internal PurrTask(TaskState state) => this.state = state;

        [EditorBrowsable(EditorBrowsableState.Never)]
        public PurrTaskAwaiter GetAwaiter() => new PurrTaskAwaiter(state);

        /// <summary>
        /// Runs a <c>[Worker]</c> method on another thread, with its own copy of what you pass it. Await it in a
        /// <c>[Local] async PurrTask</c> method: <c>mesh = await PurrTask.Run(BuildMesh, source);</c>. If the object
        /// shows another entity or is destroyed before it is done, the result is dropped.
        /// </summary>
        public static PurrTask<R> Run<R>(Func<R> worker) => Workers.Start(worker);

        /// <inheritdoc cref="Run{R}(Func{R})"/>
        public static PurrTask<R> Run<A, R>(Func<A, R> worker, A a)
        {
            a = WorkerCopy.Of(a);
            return Workers.Start(() => worker(a));
        }

        /// <inheritdoc cref="Run{R}(Func{R})"/>
        public static PurrTask<R> Run<A, B, R>(Func<A, B, R> worker, A a, B b)
        {
            a = WorkerCopy.Of(a);
            b = WorkerCopy.Of(b);
            return Workers.Start(() => worker(a, b));
        }

        /// <inheritdoc cref="Run{R}(Func{R})"/>
        public static PurrTask<R> Run<A, B, C, R>(Func<A, B, C, R> worker, A a, B b, C c)
        {
            a = WorkerCopy.Of(a);
            b = WorkerCopy.Of(b);
            c = WorkerCopy.Of(c);
            return Workers.Start(() => worker(a, b, c));
        }

        /// <inheritdoc cref="Run{R}(Func{R})"/>
        public static PurrTask<R> Run<A, B, C, D, R>(Func<A, B, C, D, R> worker, A a, B b, C c, D d)
        {
            a = WorkerCopy.Of(a);
            b = WorkerCopy.Of(b);
            c = WorkerCopy.Of(c);
            d = WorkerCopy.Of(d);
            return Workers.Start(() => worker(a, b, c, d));
        }
    }

    /// <summary>What an <c>async</c> method returns when it gives a value.</summary>
    [AsyncMethodBuilder(typeof(PurrTaskBuilder<>))]
    public struct PurrTask<T>
    {
        internal readonly TaskState<T> state;
        internal PurrTask(TaskState<T> state) => this.state = state;

        [EditorBrowsable(EditorBrowsableState.Never)]
        public PurrTaskAwaiter<T> GetAwaiter() => new PurrTaskAwaiter<T>(state);
    }

    // Where a task is: null in a `default` one, which is done.
    internal class TaskState
    {
        internal bool done;
        internal ExceptionDispatchInfo error;
        internal Action next; // What awaits it
        internal Action run;  // What goes on with the async method whose task it is

        internal void Finish()
        {
            done = true;
            var waiting = next;
            next = null;
            waiting?.Invoke();
        }

        // An async method threw. With nothing awaiting it nobody would hear of it, so Unity's Console says it.
        internal void Fail(Exception exception)
        {
            error = ExceptionDispatchInfo.Capture(exception);
            if (next == null)
                global::UnityEngine.Debug.LogException(exception);
            Finish();
        }
    }

    internal sealed class TaskState<T> : TaskState
    {
        internal T value;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    public readonly struct PurrTaskAwaiter : INotifyCompletion
    {
        readonly TaskState state;
        internal PurrTaskAwaiter(TaskState state) => this.state = state;
        public bool IsCompleted => state == null || state.done;
        public void GetResult() => state?.error?.Throw();
        public void OnCompleted(Action continuation) => Workers.After(state, continuation);
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    public readonly struct PurrTaskAwaiter<T> : INotifyCompletion
    {
        readonly TaskState<T> state;
        internal PurrTaskAwaiter(TaskState<T> state) => this.state = state;
        public bool IsCompleted => state == null || state.done;
        public T GetResult()
        {
            if (state == null)
                return default;
            state.error?.Throw();
            return state.value;
        }
        public void OnCompleted(Action continuation) => Workers.After(state, continuation);
    }

    // What the C# compiler writes an `async PurrTask` method with
    [EditorBrowsable(EditorBrowsableState.Never)]
    public struct PurrTaskBuilder
    {
        TaskState state;
        public static PurrTaskBuilder Create() => new PurrTaskBuilder { state = new TaskState() };
        public PurrTask Task => new PurrTask(state);
        public void Start<TStateMachine>(ref TStateMachine stateMachine) where TStateMachine : IAsyncStateMachine => stateMachine.MoveNext();
        public void SetStateMachine(IAsyncStateMachine stateMachine) { }
        public void SetResult() => state.Finish();
        public void SetException(Exception exception) => state.Fail(exception);
        public void AwaitOnCompleted<TAwaiter, TStateMachine>(ref TAwaiter awaiter, ref TStateMachine stateMachine)
            where TAwaiter : INotifyCompletion where TStateMachine : IAsyncStateMachine => awaiter.OnCompleted(AsyncMethod<TStateMachine>.Next(state, ref stateMachine));
        public void AwaitUnsafeOnCompleted<TAwaiter, TStateMachine>(ref TAwaiter awaiter, ref TStateMachine stateMachine)
            where TAwaiter : ICriticalNotifyCompletion where TStateMachine : IAsyncStateMachine => awaiter.UnsafeOnCompleted(AsyncMethod<TStateMachine>.Next(state, ref stateMachine));
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    public struct PurrTaskBuilder<T>
    {
        TaskState<T> state;
        public static PurrTaskBuilder<T> Create() => new PurrTaskBuilder<T> { state = new TaskState<T>() };
        public PurrTask<T> Task => new PurrTask<T>(state);
        public void Start<TStateMachine>(ref TStateMachine stateMachine) where TStateMachine : IAsyncStateMachine => stateMachine.MoveNext();
        public void SetStateMachine(IAsyncStateMachine stateMachine) { }
        public void SetResult(T result)
        {
            state.value = result;
            state.Finish();
        }
        public void SetException(Exception exception) => state.Fail(exception);
        public void AwaitOnCompleted<TAwaiter, TStateMachine>(ref TAwaiter awaiter, ref TStateMachine stateMachine)
            where TAwaiter : INotifyCompletion where TStateMachine : IAsyncStateMachine => awaiter.OnCompleted(AsyncMethod<TStateMachine>.Next(state, ref stateMachine));
        public void AwaitUnsafeOnCompleted<TAwaiter, TStateMachine>(ref TAwaiter awaiter, ref TStateMachine stateMachine)
            where TAwaiter : ICriticalNotifyCompletion where TStateMachine : IAsyncStateMachine => awaiter.UnsafeOnCompleted(AsyncMethod<TStateMachine>.Next(state, ref stateMachine));
    }

    // An async method that waits: its locals, kept between one `await` and the next, and the object it is of. The
    // runner shows one entity after another through an object, so a method that began for one entity doesn't go on once
    // the object shows another, or none, or is destroyed: what it awaited is dropped, and what awaits it never goes on.
    internal sealed class AsyncMethod<TStateMachine> where TStateMachine : IAsyncStateMachine
    {
        // `this` of the method, as the C# compiler keeps it: none for a static one
        static readonly FieldInfo Of = typeof(TStateMachine).GetField("<>4__this", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        TStateMachine stateMachine;
        global::UnityEngine.Object of;
        SimulatedIdentity identity;
        Entity entity;

        internal static Action Next(TaskState state, ref TStateMachine stateMachine)
        {
            if (state.run != null)
                return state.run;
            var kept = new AsyncMethod<TStateMachine> { of = Of?.GetValue(stateMachine) as global::UnityEngine.Object };
            kept.identity = kept.of as SimulatedIdentity;
            if (kept.identity is object)
                kept.entity = kept.identity.shown;
            state.run = kept.GoOn; // (before the copy below, though its builder holds `state` itself)
            kept.stateMachine = stateMachine;
            return state.run;
        }

        void GoOn()
        {
            if (of is object && (of == null || identity is object && !identity.shown.Equals(entity)))
                return;
            stateMachine.MoveNext();
        }
    }

    internal static class Workers
    {
        internal static void After(TaskState state, Action continuation)
        {
            if (state == null || state.done)
                continuation();
            else
                state.next += continuation;
        }

        // Does `work` on a thread of the pool, and finishes its task on this one. Where there is no thread to come back
        // to (no SynchronizationContext: a worker's own), or no threads (the web), it is done here and now.
        internal static PurrTask<R> Start<R>(Func<R> work)
        {
            var state = new TaskState<R>();
            var here = SynchronizationContext.Current;
#if UNITY_WEBGL && !UNITY_EDITOR
            here = null;
#endif
            if (here == null)
            {
                Do(state, work);
                state.done = true;
            }
            else
            {
                ThreadPool.UnsafeQueueUserWorkItem(_ =>
                {
                    Do(state, work);
                    here.Post(done => ((TaskState)done).Finish(), state);
                }, null);
            }
            return new PurrTask<R>(state);
        }

        static void Do<R>(TaskState<R> state, Func<R> work)
        {
            try
            {
                state.value = work();
            }
            catch (Exception exception)
            {
                state.error = ExceptionDispatchInfo.Capture(exception); // Thrown at the `await`
            }
        }
    }

    // A worker's own copy of what it is handed, made as it is started: its arrays, lists, maps and sets, at any depth, in
    // the structs that hold them too. Text never changes, and a value that holds none of these is its own copy. The
    // lowering refuses a worker that takes anything else (PCS0597).
    internal static class WorkerCopy
    {
        // What is found by reflection below, named here so that a player's managed code stripping keeps it
        static readonly object[] Kept =
        {
            new List<object>(new List<object>()),
            new Dictionary<object, object>(new Dictionary<object, object>(), new Dictionary<object, object>().Comparer),
            new HashSet<object>(new HashSet<object>(), new HashSet<object>().Comparer),
        };

        internal static T Of<T>(T value) =>
            RuntimeHelpers.IsReferenceOrContainsReferences<T>() ? (T)Deep(value) : value;

        static object Deep(object value)
        {
            if (value == null || value is string)
                return value;
            var type = value.GetType();
            if (type.IsPrimitive || type.IsEnum)
                return value;
            if (value is Array array)
            {
                var copy = (Array)array.Clone();
                if (Holds(type.GetElementType()))
                    CopyElements(copy);
                return copy;
            }
            if (type.IsGenericType && type.IsClass)
            {
                var of = type.GetGenericTypeDefinition();
                var arguments = type.GetGenericArguments();
                if (of == typeof(List<>))
                {
                    var copy = (IList)Activator.CreateInstance(type, value);
                    if (Holds(arguments[0]))
                        for (int i = 0; i < copy.Count; i++)
                            copy[i] = Deep(copy[i]);
                    return copy;
                }
                if (of == typeof(Dictionary<,>))
                {
                    // With the comparer it has; its keys are values or text, which the lowering holds it to
                    var copy = (IDictionary)Activator.CreateInstance(type, value, type.GetProperty("Comparer").GetValue(value));
                    if (Holds(arguments[1]))
                        foreach (DictionaryEntry pair in (IDictionary)value)
                            copy[pair.Key] = Deep(pair.Value);
                    return copy;
                }
                if (of == typeof(HashSet<>))
                    return Activator.CreateInstance(type, value, type.GetProperty("Comparer").GetValue(value));
            }
            if (type.IsValueType)
            {
                // (`value` is a box of this call's own: GetValue and the callers' boxing made it)
                foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                    if (Holds(field.FieldType))
                        field.SetValue(value, Deep(field.GetValue(value)));
                return value;
            }
            throw new InvalidOperationException($"A worker can't take `{type.Name}`. Pass it the values it needs: numbers, text, structs, arrays and lists.");
        }

        static void CopyElements(Array array)
        {
            var at = new int[array.Rank];
            for (int i = 0; i < array.Rank; i++)
            {
                if (array.GetLength(i) == 0)
                    return;
                at[i] = array.GetLowerBound(i);
            }
            for (;;)
            {
                array.SetValue(Deep(array.GetValue(at)), at);
                int last = array.Rank - 1;
                while (last >= 0 && ++at[last] > array.GetUpperBound(last))
                    at[last] = array.GetLowerBound(last--);
                if (last < 0)
                    return;
            }
        }

        // Whether a value of the type can hold what has to be copied
        static bool Holds(Type type)
        {
            if (type.IsPrimitive || type.IsEnum || type.IsPointer || type == typeof(string))
                return false;
            if (!type.IsValueType)
                return true;
            foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                if (field.FieldType != type && Holds(field.FieldType))
                    return true;
            return false;
        }
    }
}
