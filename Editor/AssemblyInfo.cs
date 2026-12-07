using System.Runtime.CompilerServices;

// The identities project's editor tests (unity/Identities) ask where a message of purr's is said, and which
// assemblies' C# isn't lowered
[assembly: InternalsVisibleTo("Identities.EditorTests")]
// The Android build step (Editor/Android), which is compiled only while Android is the build target, asks the
// player's build processor which CPUs purr builds for
[assembly: InternalsVisibleTo("PurrNet.Simulation.Editor.Android")]
