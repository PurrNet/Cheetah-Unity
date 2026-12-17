using System;
using PurrNet.Cheetah.Unity;
using Unity.Profiling;
using Unity.Profiling.Editor;

namespace PurrNet.Cheetah.Editor
{
    // Unity's Profiler window, its PurrNet Cheetah module (notes/unity/profiler-window.md): the match's counters as
    // the runner sets them each frame it's timed (PurrRunner.Count): what a tick took and its systems, the ticks a
    // frame ran, and what the ticks a client ran again after a correction took. Recording in Unity's Profiler times
    // the match; the Simulation Profiler window has each system and view.
    [Serializable]
    [ProfilerModuleMetadata("PurrNet Cheetah")]
    internal sealed class PurrProfilerModule : ProfilerModule
    {
        static readonly ProfilerCounterDescriptor[] Counters =
        {
            new ProfilerCounterDescriptor(PurrRunner.TickCounter, ProfilerCategory.Scripts),
            new ProfilerCounterDescriptor(PurrRunner.SystemsCounter, ProfilerCategory.Scripts),
            new ProfilerCounterDescriptor(PurrRunner.AgainCounter, ProfilerCategory.Scripts),
            new ProfilerCounterDescriptor(PurrRunner.TicksCounter, ProfilerCategory.Scripts),
            new ProfilerCounterDescriptor(PurrRunner.TicksAgainCounter, ProfilerCategory.Scripts),
        };

        public PurrProfilerModule() : base(Counters) { }
    }
}
