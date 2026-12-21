// Unity's side of what the simulation's code asks of the player's camera and screen (notes/csharp-front-end.md,
// "Built: a place on the screen, sent for the developer"; notes/unity.md, The camera and the screen). The lowering
// makes each such expression (`Camera.main.ScreenPointToRay(Input.mousePosition)`) a field of the game's local
// singleton `UnityScreen` and of the player's input, whose `Sample` copies it; the package's generator writes a sampler
// for the assembly that works each out with Unity's camera (ScreenSampling). This runs the samplers every frame before
// the game's, on every machine with a player, with where the pointer is as the runner read it, and writes what they
// say into the singleton. A frame of a game that asks nothing of the screen tests one count.

using System;
using UnityEngine;

namespace PurrNet.Cheetah.Unity
{
    static unsafe class PurrScreen
    {
        static float[] numbers = Array.Empty<float>();
        static byte[] bytes = Array.Empty<byte>();

        // The player's camera, which every input carries whatever the game reads (notes/player-camera.md): the numbers
        // last written, kept while no camera is tagged MainCamera, and where the schema has it
        static readonly int[] camera = new int[12];
        static PurrSchema cameraSchema;
        static int cameraType = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Hook()
        {
            PurrRunner.Sampled = Sample;
            Array.Clear(camera, 0, camera.Length);
            cameraSchema = null;
            cameraType = -1;
        }

        static void Sample(PurrRunner runner)
        {
            SampleCamera(runner);
            var count = ScreenSampling.Count;
            if (count == 0) return;
            runner.Pointing(out var mouse, out var pointer);
            ScreenSampling.mousePosition = mouse;
            ScreenSampling.pointerPosition = pointer;
            runner.Fingers(ScreenSampling.touchPositions, out ScreenSampling.touchCount, out ScreenSampling.primaryTouchPosition);
            var schema = runner.schema;
            for (var i = 0; i < count; i++)
            {
                // A singleton the running build hasn't is another build's (a game built from other scripts)
                var type = schema.TypeIndex(ScreenSampling.SingletonAt(i));
                var laid = schema.Type(type);
                if (laid == null || laid.kind != "struct") continue;
                var n = ScreenSampling.NumbersAt(i);
                if (numbers.Length < n) numbers = new float[n];
                ScreenSampling.SampleAt(i, numbers);
                if (bytes.Length < laid.size) bytes = new byte[laid.size];
                Array.Clear(bytes, 0, (int)laid.size);
                fixed (byte* into = bytes)
                {
                    var at = 0;
                    foreach (var field in laid.fields) at = Write(schema, field, into, 0, at, n);
                    runner.WriteLocalSingleton(type, into, laid.size);
                }
            }
        }

        // A field's numbers, from `at` on: a number, a vector's parts, a struct's fields in order (a ray's origin, then
        // its direction). What the sampler gave too few of is zero. (No `Math` here: in this namespace it is the
        // simulation's, PurrNet.Cheetah.Math, whose members are lowered code's and throw outside it.)
        static int Write(PurrSchema schema, PurrSchemaField field, byte* into, uint offset, int at, int n)
        {
            var place = into + offset + field.offset;
            var parts = field.dim > 1 ? (int)field.dim : 1;
            switch (field.kind)
            {
                case "float":
                    for (var d = 0; d < parts; d++) ((float*)place)[d] = at < n ? numbers[at++] : 0f;
                    return at;
                case "int":
                    for (var d = 0; d < parts; d++) ((int*)place)[d] = at < n ? (int)numbers[at++] : 0;
                    return at;
                case "bool":
                    *place = (byte)(at < n && numbers[at++] != 0f ? 1 : 0);
                    return at;
                case "struct":
                    var laid = schema.Type(field.@ref);
                    if (laid == null) return at;
                    foreach (var part in laid.fields) at = Write(schema, part, into, offset + field.offset, at, n);
                    return at;
            }
            return at;
        }

        // Camera.main into PurrCameraNow, quantized as the input sends it (compiler/src/compile.c, add_player_camera):
        // the place in tenths of a millimetre; pitch, yaw and roll in 1/16777216 of a turn, each kept unwrapped (the
        // representative nearest the last), so turning past 360 degrees is a small change; the clip planes and size in
        // millimetres, the field of view in hundredths of a degree, 1/10000 of the aspect. A game built without it (an
        // older build's schema) writes nothing.
        static void SampleCamera(PurrRunner runner)
        {
            var schema = runner.schema;
            if (schema != cameraSchema)
            {
                cameraSchema = schema;
                cameraType = schema == null ? -1 : schema.TypeIndex("PurrCameraNow");
            }
            var laid = cameraType < 0 ? null : schema.Type(cameraType);
            if (laid == null || laid.kind != "struct") return;
            var cam = Camera.main;
            if (cam != null)
            {
                var t = cam.transform;
                var p = t.position;
                camera[0] = Tenths(p.x);
                camera[1] = Tenths(p.y);
                camera[2] = Tenths(p.z);
                var angles = ScreenSampling.Angles(t.rotation);
                camera[3] = Unwrapped(camera[3], angles.x);
                camera[4] = Unwrapped(camera[4], angles.y);
                camera[5] = Unwrapped(camera[5], angles.z);
                camera[6] = Mathf.RoundToInt(Mathf.Clamp(cam.fieldOfView, 0f, 180f) * 100f);
                camera[7] = Mathf.RoundToInt(Mathf.Clamp(cam.aspect, 0f, 100000f) * 10000f);
                camera[8] = Millimetres(cam.nearClipPlane);
                camera[9] = Millimetres(cam.farClipPlane);
                camera[10] = Millimetres(cam.orthographicSize);
                camera[11] = cam.orthographic ? 1 : 0;
            }
            if (bytes.Length < laid.size) bytes = new byte[laid.size];
            Array.Clear(bytes, 0, (int)laid.size);
            fixed (byte* into = bytes)
            {
                var at = 0;
                foreach (var field in laid.fields) at = WriteInts(schema, field, into, 0, at);
                runner.WriteLocalSingleton(cameraType, into, laid.size);
            }
        }

        static int Millimetres(float metres) => Mathf.RoundToInt(Mathf.Clamp(metres * 1000f, -2.0e9f, 2.0e9f));
        // System.Math by its whole name: Math alone is Cheetah's here, which only simulated code can call
        static int Tenths(float metres) => (int)System.Math.Round(System.Math.Clamp(metres * 10000.0, -2.0e9, 2.0e9));

        // An angle in degrees from 0 to 360 as a turn's 16777216ths, moved from `last` by the shortest way round
        static int Unwrapped(int last, float degrees)
        {
            var now = (int)System.Math.Round(degrees * (16777216.0 / 360.0)) & 0xFFFFFF;
            var change = ((now - (last & 0xFFFFFF) + 8388608) & 0xFFFFFF) - 8388608;
            return unchecked(last + change);
        }

        // The camera's numbers into its fields in order, as Write does with the screen's
        static int WriteInts(PurrSchema schema, PurrSchemaField field, byte* into, uint offset, int at)
        {
            var place = into + offset + field.offset;
            var parts = field.dim > 1 ? (int)field.dim : 1;
            switch (field.kind)
            {
                case "int":
                    for (var d = 0; d < parts; d++) ((int*)place)[d] = at < camera.Length ? camera[at++] : 0;
                    return at;
                case "bool":
                    *place = (byte)(at < camera.Length && camera[at++] != 0 ? 1 : 0);
                    return at;
                case "struct":
                    var laid = schema.Type(field.@ref);
                    if (laid == null) return at;
                    foreach (var part in laid.fields) at = WriteInts(schema, part, into, offset + field.offset, at);
                    return at;
            }
            return at;
        }
    }
}
