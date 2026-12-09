// What plain C# writes to one of the package's simulated components (PurrRigidbody, PurrRigidbody2D, the joints, PurrAnimator) while
// the match has its object: nothing of the match, which is the same on every machine and changed by simulated code
// alone. The write is left undone and said once a component's member, each game, with what to write. Outside a match
// (the editor, a prefab's asset, before the game starts) a write sets what the Inspector shows, as any field's.
// notes/unity/purr-rigidbody.md.

using System.Collections.Generic;
using UnityEngine;

namespace PurrNet.Simulation
{
    static class PurrKept
    {
        static IdentityHost saidTo;
        static int saidGeneration;
        static readonly HashSet<(string, string)> said = new HashSet<(string, string)>();

        // Whether the match has `on`'s object, so that plain C#'s write of `member` (a call, or a property set) is
        // left undone: said the first time, of the component by its class's name `kind`
        internal static bool Kept(Component on, string kind, string member, bool call, string keeps = "the simulation's physics moves")
        {
            var host = IdentityHost.Current;
            if (host == null || !host.Shows(on)) return false;
            if (saidTo != host || saidGeneration != host.Generation)
            {
                saidTo = host;
                saidGeneration = host.Generation;
                said.Clear();
            }
            if (said.Add((kind, member)))
                host.Say((call ? $"Plain C# called {member} on {on.name}'s {kind}" : $"Plain C# set {member} of {on.name}'s {kind}")
                         + $", which {keeps}: it is left as the match has it, here and on every machine. Change it in a [Simulate] method of a simulated class on the object (`GetComponent<{kind}>()` there), from what an input or a [Command] tells it. Said once", on);
            return true;
        }

        // A field set from plain C#, unless the match has the object
        internal static void Set<T>(Component on, string kind, string member, ref T field, T value)
        {
            if (!Kept(on, kind, member, false)) field = value;
        }
    }
}
