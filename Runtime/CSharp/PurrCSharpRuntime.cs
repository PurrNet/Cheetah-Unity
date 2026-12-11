// Between the game's C# (PurrNet.Simulation.Api, which game code compiles against) and the runtime, which doesn't reference it (its
// own code is in namespace PurrNet.Simulation, where the API's Time, Debug and the rest would be the names it means by Unity's).
// notes/csharp-front-end.md, In Unity.

namespace PurrNet.Simulation.Unity
{
    public static class PurrCSharpRuntime
    {
        // A command called from plain C# (the generated PurrCommands.X(...), through PurrNet.Simulation.Commands.Submit) goes to the
        // running match, as a script's PurrRunner.SendCommand: to the entity given, or the match with none
        [global::UnityEngine.RuntimeInitializeOnLoadMethod(global::UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Hook()
        {
            Commands.Sink = Submit;
            // Unity calls this on its main thread, as a program starts playing
            mainThread = global::System.Threading.Thread.CurrentThread.ManagedThreadId;
            PlainCSharp.Requests = Ask;
        }

        static int mainThread;

        // Session.Open() and the rest, called from plain C# (PurrNet.Simulation.PlainCSharp.Ask): to the running game,
        // which does it at its frame's turn (PurrRunner.Ask says when that is). Refused in words, as an exception at
        // the call, where nothing could take it: on a thread that isn't Unity's main one, where the runner's list
        // and the game's frame are, and with no game running.
        static void Ask(int kind, string member, string text, uint number)
        {
            if (global::System.Threading.Thread.CurrentThread.ManagedThreadId != mainThread)
            {
                throw new global::System.InvalidOperationException(
                    $"{member} was called from plain C# on a thread that isn't Unity's main thread. The session is asked on the main " +
                    "thread, where the game's frame runs: call it from a MonoBehaviour's method or a button's handler, or hand " +
                    "the call over from the other thread (set a flag the main thread reads in Update, or post to " +
                    "UnitySynchronizationContext).");
            }
            var runner = PurrRunner.Current;
            var connectWaiting = runner != null && runner.Waiting && kind == (int)PurrRequest.Connect;
            if (runner == null || (!runner.Running && !connectWaiting))
            {
                throw new global::System.InvalidOperationException(
                    $"{member} was called from plain C# with no game running: " +
                    (runner == null
                        ? "there is no enabled PurrRunner (Play makes one for a scene that has simulated classes; a scene without them needs a PurrRunner component on a GameObject), or this was before it started. Call it from Start or later."
                        : runner.Waiting
                            ? "the PurrRunner is waiting for its network to start (only Session.Connect can start a dedicated server connection while waiting)."
                            : "the PurrRunner is there and its game didn't start (the Console says why, above this)."));
            }
            // A player is named by the id PurrNet has for it (PlainCSharp.Number), and the session by its place in
            // the match
            if (kind == (int)PurrRequest.Kick || kind == (int)PurrRequest.Ban || kind == (int)PurrRequest.Unban)
            {
                var place = runner.PlaceOf(new PlayerID(number, false));
                if (place == 0)
                {
                    throw new global::System.ArgumentException(
                        $"{member} was given PurrNet's player {number}, who is no player of the match this machine runs: pass " +
                        "one the match has (a simulated PlayerID field, read in plain C#; PlayerJoined's player), while it " +
                        "is in the match.", "player");
                }
                number = place;
            }
            runner.Ask((PurrRequest)kind, member, text, number);
        }

        static void Submit(string command, Entity? entity, object[] values)
        {
            var runner = PurrRunner.Current;
            if (runner == null || !runner.Running)
            {
                global::UnityEngine.Debug.LogWarning($"Purr: `{command}` was called with no match running, so it goes nowhere");
                return;
            }
            // Called on an entity that's none (`view.AsEntity().Toss()` where the view shows none, or shows one of this
            // machine's local entities, which no command goes to): refused rather than sent to the match with no entity.
            // PurrCommands.Toss(...) with no entity is the match's.
            if (entity.HasValue && entity.Value == default)
            {
                if (PurrRunner.FirstRefusal(typeof(Entity), "no entity " + command))
                {
                    global::UnityEngine.Debug.LogError($"Purr: `{command}` was called on no entity, so it wasn't sent: the Entity is none, as AsEntity() gives for a GameObject that shows none or that shows a local entity (this machine's, which no command goes to). Call PurrCommands.{command}(...) with no entity for the match, or on a match entity");
                }
                return;
            }
            var target = entity.HasValue ? new PurrEntityId { birth = entity.Value.birth, lineage = entity.Value.lineage } : default;
            runner.SendCommand(command, target, values);
        }

        // The entity a PurrEntity's GameObject shows this frame, as game C# has it (`player.AsEntity().Grow(4)`): none
        // where it shows none, or a local entity, which is no Entity (AsLocalEntity), and which a command refuses
        public static Entity AsEntity(this PurrEntity view)
        {
            return view != null && view.Showing && !view.Local ? new Entity(view.Entity.Birth, view.Entity.Lineage) : default;
        }

        public static Entity AsEntity(this PurrEntityId id) => new Entity(id.birth, id.lineage);

        // ...and the local entity it shows, by its local world's handle: none where it shows a match entity or none
        public static LocalEntity AsLocalEntity(this PurrEntity view)
        {
            return view != null && view.Showing && view.Local ? new LocalEntity(view.Entity.Birth, view.Entity.Lineage) : default;
        }

        public static LocalEntity AsLocalEntity(this PurrLocalEntityId id) => new LocalEntity(id.birth, id.lineage);

        // The GameObject a local entity shows through this frame (a view rule's, or a local scene's): what a LocalEntity
        // field of a data struct holds (`runner.GameObjectOf(runner.Get<Lights>().last)`). Null for none, or one nothing
        // shows.
        public static global::UnityEngine.GameObject GameObjectOf(this PurrRunner runner, LocalEntity entity)
        {
            return runner != null ? runner.GameObjectOf(new PurrLocalEntityId { birth = entity.birth, lineage = entity.lineage }) : null;
        }
    }
}
