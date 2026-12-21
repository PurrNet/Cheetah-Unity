using System;
using System.Runtime.InteropServices;
using Unity.Collections;

namespace PurrNet.Cheetah
{
    public partial struct NativeArgument
    {
        public static ref T First<T>(T[] array) where T : unmanaged
        {
            if (array == null) throw new ArgumentNullException(nameof(array), "[Native] requires an array. Pass an empty array for zero elements.");
            return ref MemoryMarshal.GetReference(array.AsSpan());
        }

        public static NativeArgument Buffer<T>(NativeArray<T> array, uint size) where T : unmanaged
        {
#if UNITY_5_3_OR_NEWER
            return Value<T>(Unity.PurrNative.Pointer(array), array.Length, size);
#else
            throw new PlatformNotSupportedException("NativeArray needs Unity.");
#endif
        }

#if !UNITY_5_3_OR_NEWER
        internal static Func<uint, IntPtr, int, int> Invoke { get; set; }
#endif
        public static void Call(uint id, IntPtr args, int count, string method)
        {
#if UNITY_5_3_OR_NEWER
            int status = Unity.PurrNative.Invoke(id, args, count);
#else
            int status = Invoke?.Invoke(id, args, count) ?? 0;
#endif
            if (status != 1)
                throw new InvalidOperationException($"[Native] {method} {(status == 0 ? "is missing from the build" : "has an incompatible argument or result layout")}. Rebuild Cheetah and check the types and field order.");
        }
    }
}
