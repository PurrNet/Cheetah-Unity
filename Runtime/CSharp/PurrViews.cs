// Unity's side of a simulated class's [View] and [On, Local] methods: plain C# on its objects, which the lowering
// writes no Purr for (notes/csharp/views.md). The post-processor writes a call of each into the class and says it to
// IdentityWeave as the assembly loads (PurrNet.Simulation.Identity.Views.cs); this is what calls them.
//
//  - An [On, Local] is called as this machine hears its event: for the predicted hearing, which the engine gives once
//    whatever the rollbacks, or with [Verified] once the server confirmed the tick. An event sent to an entity is
//    heard by the object of the class on the GameObject showing it (an entity gone by the frame that hears its event,
//    a death, is heard before its GameObject is let go); one sent to the world, by every object of the class that
//    shows an entity. What was heard is read from the frame's packet once, and handed to each.
//  - A [View] is called at the end of every frame, for each object of its class that shows an entity and is on
//    (its GameObject active and the script enabled, as Unity's Update), after the frame's fields are stored and the
//    frame's events heard.
//
// A frame costs what is called: a game with no such method tests one count, and a frame that hears none of their
// events looks at no record twice. A dedicated server's build calls none (PurrShown.Plays). notes/unity.md.

using System;
using System.Collections.Generic;

namespace PurrNet.Simulation.Unity
{
    internal static unsafe class PurrViews
    {
        // A [View] in the running game: the classes whose objects run it (its own and those under it the frame lists)
        sealed class Viewing
        {
            internal IdentityViewing Said;
            internal IdentityClass[] Classes;
        }

        // An [On, Local] in the running game: its event's bytes, and the classes whose objects hear it
        sealed class Hearing
        {
            internal IdentityHearing Said;
            internal uint Size;
            internal IdentityClass[] Classes;
            internal bool Gone; // That one confirmed after its entity's GameObject was let go heard nowhere: once a game
        }

        static PurrRunner running;
        static Viewing[] viewings = Array.Empty<Viewing>();
        static Hearing[][] byType = Array.Empty<Hearing[]>(); // By the schema's type: what hears that event, null for none
        // By the frame's heard record: the GameObject of the entity it was sent to, which hears it at the frame's end,
        // or `all` for one sent to the world. Found once a frame, before the gone are let go
        static PurrEntity[] heardBy = Array.Empty<PurrEntity>();
        static bool[] all = Array.Empty<bool>();
        static int heardCount;
        static readonly List<IdentityClass> found = new List<IdentityClass>();

        // The tests: [On, Local] calls made, and [View] calls
        internal static int Heard, Viewed;

        // The game ended, or a Play starts
        internal static void Stopped()
        {
            running = null;
            viewings = Array.Empty<Viewing>();
            byType = Array.Empty<Hearing[]>();
            Array.Clear(heardBy, 0, heardBy.Length);
            heardCount = 0;
            Heard = Viewed = 0;
        }

        // The running game's classes were found (PurrIdentities.Find): the classes each method runs for, and the
        // events heard, which are asked of the match
        internal static void Found(PurrRunner runner)
        {
            running = runner;
            viewings = Array.Empty<Viewing>();
            byType = Array.Empty<Hearing[]>();
            heardCount = 0;
            if (!PurrShown.Plays) return;
            var host = IdentityHost.Current;
            var schema = runner.Schema;
            if (host == null || schema == null) return;
            var views = new List<Viewing>();
            foreach (var said in IdentityWeave.Views)
            {
                var classes = Of(said.Class);
                if (classes.Length > 0) views.Add(new Viewing { Said = said, Classes = classes });
            }
            viewings = views.ToArray();
            foreach (var said in IdentityWeave.Hearings)
            {
                var classes = Of(said.Class);
                if (classes.Length == 0) continue;
                var type = said.Find(host, out var size);
                if (type < 0 || type >= schema.types.Length) continue;
                if (byType.Length == 0) byType = new Hearing[schema.types.Length][];
                var heard = new Hearing { Said = said, Size = size, Classes = classes };
                var had = byType[type];
                if (had == null) byType[type] = new[] { heard };
                else
                {
                    Array.Resize(ref had, had.Length + 1);
                    had[had.Length - 1] = heard;
                    byType[type] = had;
                }
                runner.Want(schema.types[type].name);
            }
        }

        // The classes of the running game whose objects run a method of `declared`: its own and those under it, each
        // that the frame goes through (lists its instances)
        static IdentityClass[] Of(Type declared)
        {
            found.Clear();
            foreach (var c in IdentityWeave.All)
            {
                if (c.Watched && declared.IsAssignableFrom(c.Type)) found.Add(c);
            }
            var classes = found.ToArray();
            found.Clear();
            return classes;
        }

        // Before the GameObjects of the entities the frame's packet hasn't are let go: each heard event's object is
        // found, and the ones about to go hear theirs now
        internal static void Leaving(PurrRunner runner)
        {
            heardCount = 0;
            if (runner != running || byType.Length == 0) return;
            // The frame's events as it first heard them, taken again after each method (PurrRunner.HeardPacket): one
            // that has the packet written again leaves them, and their places here, where they were
            var count = runner.HeardPacket.HeardCount;
            if (count == 0) return;
            if (heardBy.Length < count)
            {
                var room = count > heardBy.Length * 2 ? count : heardBy.Length * 2;
                heardBy = new PurrEntity[room];
                all = new bool[room];
            }
            heardCount = count;
            for (var i = 0; i < count; i++)
            {
                heardBy[i] = null;
                all[i] = false;
                var record = runner.HeardPacket.Heard(i);
                if (record.Type >= (uint)byType.Length) continue;
                var hearings = byType[record.Type];
                if (hearings == null || !Hears(hearings, record.Verified)) continue;
                if ((record.TargetBirth | record.TargetLineage) == 0)
                {
                    all[i] = true;
                    continue;
                }
                var view = runner.ViewFor(record.TargetBirth, record.TargetLineage);
                if (ReferenceEquals(view, null))
                {
                    if (record.Verified) Lost(hearings);
                    continue;
                }
                if (view.Seen) heardBy[i] = view;
                else Hear(runner, hearings, record, view);
            }
        }

        static bool Hears(Hearing[] hearings, bool verified)
        {
            for (var h = 0; h < hearings.Length; h++)
            {
                if (hearings[h].Said.Verified == verified) return true;
            }
            return false;
        }

        // A confirmed event of an entity no GameObject shows any more: said once a game, for each method that missed one
        static void Lost(Hearing[] hearings)
        {
            for (var h = 0; h < hearings.Length; h++)
            {
                var hearing = hearings[h];
                if (!hearing.Said.Verified || hearing.Gone) continue;
                hearing.Gone = true;
                global::UnityEngine.Debug.LogWarning($"Purr: {hearing.Said.Class.Name}.{hearing.Said.Method} hears `{hearing.Said.Event.Name}` once the server confirmed it, and the server confirmed one after its entity's GameObject was let go, so nothing heard it. Where the entity is destroyed on the tick the event is sent, take the event without [Verified], which is heard as the tick first runs here, while the GameObject still shows it; or hear it in a class of an object that stays");
            }
        }

        // At the frame's end: the events of the objects that stay, in the order they were sent, then every [View]
        internal static void Shown(PurrRunner runner)
        {
            if (runner != running) return;
            var count = heardCount < runner.HeardPacket.HeardCount ? heardCount : runner.HeardPacket.HeardCount;
            heardCount = 0;
            for (var i = 0; i < count; i++)
            {
                var view = heardBy[i];
                var whole = all[i];
                if (ReferenceEquals(view, null) && !whole) continue;
                heardBy[i] = null;
                all[i] = false;
                var record = runner.HeardPacket.Heard(i);
                // (A method's own code may have ended the game: nothing more is called then)
                if (runner != running || record.Type >= (uint)byType.Length) return;
                var hearings = byType[record.Type];
                if (hearings == null) continue;
                if (whole) HearAll(runner, hearings, record);
                else Hear(runner, hearings, record, view);
            }
            for (var v = 0; v < viewings.Length && runner == running; v++)
            {
                var viewing = viewings[v];
                foreach (var c in viewing.Classes)
                {
                    // A method's own code may let objects go as it runs: the class's list is read again after each
                    for (var i = 0; i < c.Count; i++)
                    {
                        var one = c.Shown[i];
                        if (ReferenceEquals(one, null) || one.lost || !one.isActiveAndEnabled) continue;
                        Viewed++;
                        try
                        {
                            viewing.Said.Call(one);
                        }
                        catch (Exception thrown)
                        {
                            global::UnityEngine.Debug.LogException(thrown, one);
                        }
                    }
                }
            }
        }

        // An event sent to the entity `view` shows: heard by the object of each hearing's class on it
        static void Hear(PurrRunner runner, Hearing[] hearings, in PurrHeard record, PurrEntity view)
        {
            var beside = view.Identities as SimulatedIdentity[];
            if (beside == null || view == null) return; // No simulated class on it, or destroyed by a script
            var host = IdentityHost.Current;
            for (var h = 0; h < hearings.Length; h++)
            {
                var hearing = hearings[h];
                if (hearing.Said.Verified != record.Verified) continue;
                SimulatedIdentity one = null;
                for (var b = 0; b < beside.Length; b++)
                {
                    var on = beside[b];
                    if (!ReferenceEquals(on, null) && !on.lost && hearing.Said.Class.IsInstanceOfType(on))
                    {
                        one = on;
                        break;
                    }
                }
                if (ReferenceEquals(one, null)) continue;
                var bytes = runner.HeardPacket.HeardValue(record, hearing.Size);
                if (bytes == null || host == null) continue;
                hearing.Said.Read(host, (IntPtr)bytes, hearing.Size);
                Call(hearing, one);
                hearing.Said.Forget();
            }
        }

        // ...and one sent to the world: by every object of each hearing's class that shows an entity
        static void HearAll(PurrRunner runner, Hearing[] hearings, in PurrHeard record)
        {
            var host = IdentityHost.Current;
            for (var h = 0; h < hearings.Length; h++)
            {
                var hearing = hearings[h];
                if (hearing.Said.Verified != record.Verified) continue;
                var bytes = runner.HeardPacket.HeardValue(record, hearing.Size);
                if (bytes == null || host == null) continue;
                var read = false;
                foreach (var c in hearing.Classes)
                {
                    for (var i = 0; i < c.Count; i++)
                    {
                        var one = c.Shown[i];
                        if (ReferenceEquals(one, null) || one.lost) continue;
                        if (!read)
                        {
                            hearing.Said.Read(host, (IntPtr)bytes, hearing.Size);
                            read = true;
                        }
                        Call(hearing, one);
                    }
                }
                if (read) hearing.Said.Forget();
            }
        }

        static void Call(Hearing hearing, SimulatedIdentity one)
        {
            Heard++;
            try
            {
                hearing.Said.Call(one);
            }
            catch (Exception thrown)
            {
                global::UnityEngine.Debug.LogException(thrown, one);
            }
        }
    }
}
