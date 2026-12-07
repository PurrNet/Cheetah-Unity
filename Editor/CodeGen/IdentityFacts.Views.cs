// What the lowering wrote of a simulated class's [View] and [On, Local] methods (`"views"` in
// <assembly>.identities.json): plain C# on its object, which the runtime calls, and what each takes. Read of this
// assembly's classes alone. notes/csharp/views.md; IdentityWeaver.Views.cs is what is done with it.

using System.Collections.Generic;

namespace PurrNet.Simulation.CodeGen
{
    public sealed partial class IdentityFacts
    {
        public sealed class View
        {
            public string Method;  // The C# method
            public bool Heard;     // An [On, Local], called as this machine hears its event; else a [View], every frame
            public string Event;   // ...its event, as metadata names it (Arena.Hit, PurrNet.Simulation.PlayerJoined)
            public bool Verified;  // ...heard once the server confirmed the tick
            // What each parameter is handed, in order: "event", "component" (a struct the entity has), "singleton",
            // "identity" (another class on its object), "entity"; each "in " where it is taken `in`
            public readonly List<string> Takes = new List<string>();
            public int Line;
        }

        public sealed partial class Identity
        {
            public readonly List<View> Views = new List<View>(); // None for a class with none
        }

        void AddViews(Identity identity, Dictionary<string, object> said)
        {
            foreach (var v in List(said, "views"))
            {
                if (!(v is Dictionary<string, object> view)) continue;
                var kind = Text(view, "kind");
                var found = new View
                {
                    Method = Text(view, "method"), Heard = kind == "heard", Event = Text(view, "event"),
                    Verified = view.TryGetValue("verified", out var verified) && verified is bool yes && yes, Line = Whole(view, "line"),
                };
                if (found.Method == null || (kind != "heard" && kind != "view") || (found.Heard && found.Event == null))
                    throw new System.FormatException($"the identities file says a view of `{identity.Class}` with no method, or of the kind `{kind}`, where this package knows `view` and `heard` (an event with it)");
                foreach (var takes in List(view, "takes"))
                {
                    if (takes is string what) found.Takes.Add(what);
                }
                identity.Views.Add(found);
            }
        }
    }
}
