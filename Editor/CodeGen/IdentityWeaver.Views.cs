// A simulated class's [View] and [On, Local] methods (notes/csharp/views.md): plain C# on its object, which the
// lowering writes no Purr for and records in the facts (`views`). Here:
//
//   - each is plain code, as Update is (Scan): the fields it reads are stored for it each frame, and a [Local] field it
//     writes is sent where the simulation's code reads it; and it keeps its name, as a [Command] does, so plain C# may
//     call it (IdentityMessages.Hide leaves it);
//   - a static call of each is written into the class, which hands the method what it takes, as this frame has it:
//
//       internal static void <Purr>View0(SimulatedIdentity one)               // [View] void Show(in Owner owner, Session session)
//       {
//           Owner a0; if (!IdentityWeave.TryRead<Owner>(one.entity, out a0)) return;  // a component: where it has one
//           Session a1 = IdentityWeave.Single<Session>();                             // a singleton
//           ((Body)one).Show(in a0, a1);
//       }
//       internal static void <Purr>Heard0(SimulatedIdentity one, Hit heard) => ((Body)one).ShowHit(heard);
//
//     another class on its object is IdentityWeave.Get<T>(one) (the call is skipped where there is none), and the
//     entity `one.entity`;
//   - each is said to IdentityWeave as the assembly loads, after its class (IdentityWeave.View, IdentityWeave.Heard<T>),
//     and the runtime calls them (Runtime/CSharp/PurrViews.cs).

using System;
using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace PurrNet.Simulation.CodeGen
{
    public sealed partial class IdentityWeaver
    {
        const string ViewPrefix = "<Purr>View", HeardPrefix = "<Purr>Heard";

        // The methods the facts say are plain C# the runtime calls, which keep their names...
        readonly HashSet<MethodDefinition> moved = new HashSet<MethodDefinition>();

        // ...and each with its call, said as the assembly loads
        sealed class ViewCall
        {
            public TypeDefinition Class;
            public IdentityFacts.View Said;
            public MethodDefinition Method, Call;
            public TypeReference Event; // An [On, Local]'s event
        }

        readonly List<ViewCall> viewCalls = new List<ViewCall>();
        readonly List<TypeReference> subscribedEvents = new List<TypeReference>();
        readonly HashSet<string> subscribedEventsSeen = new HashSet<string>();

        // Plain-C# PurrEvents.Subscribe<T> / SimulatedIdentity.Subscribe<T>: remember concrete event types so
        // Registration emits IdentityWeave.Subscribed<T>() for IL2CPP/AOT safety.
        void SubscribedEvent(MethodReference called)
        {
            if (!(called is GenericInstanceMethod generic) || generic.GenericArguments.Count != 1 || called.Name != "Subscribe") return;
            var on = called.DeclaringType.FullName;
            if (on != Space + ".PurrEvents" && on != Base) return;
            var ev = generic.GenericArguments[0];
            if (ev.IsGenericParameter || !ev.IsValueType) return;
            if (subscribedEventsSeen.Add(ev.FullName)) subscribedEvents.Add(module.ImportReference(ev));
        }

        // Before anything is read of the assembly's code: the methods the facts name are no method the simulation runs
        void Unlower()
        {
            if (facts == null) return;
            foreach (var said in facts.ByClass.Values)
            {
                if (said.Views.Count == 0) continue;
                var type = module.GetType(said.Class.Replace('+', '/'));
                if (type == null) continue;
                foreach (var view in said.Views)
                {
                    var method = Declared(type, view);
                    if (method == null) continue;
                    lowered.Remove(method);
                    moved.Add(method);
                }
            }
        }

        static MethodDefinition Declared(TypeDefinition type, IdentityFacts.View view) =>
            type.Methods.FirstOrDefault(m => m.Name == view.Method && !m.IsStatic && m.HasBody && m.Parameters.Count == view.Takes.Count);

        // The calls, for each class the facts name methods of
        void Views()
        {
            foreach (var identity in ordered)
            {
                if (identity.Facts == null || identity.Facts.Views.Count == 0) continue;
                int views = 0, heard = 0;
                foreach (var view in identity.Facts.Views)
                {
                    var method = Declared(identity.Type, view);
                    var why = method == null ? $"the compiled class has no `{view.Method}` taking {Count(view.Takes.Count, "parameter")}" : Unlike(method, view);
                    if (why != null)
                    {
                        Say(true, method ?? identity.Type.Methods.FirstOrDefault(m => m.Name == view.Method), null,
                            $"{identity.Type.Name}.{view.Method} was compiled twice and not alike: {why}. The record is what the lowering wrote as Unity compiled {module.Assembly.Name.Name} (Library/Purr/csharp/{module.Assembly.Name.Name}.identities.json): compile the scripts again (right-click a script of {module.Assembly.Name.Name} > Reimport)");
                        continue;
                    }
                    var heardEvent = view.Heard ? HeardEventType(method) : null;
                    if (view.Heard && heardEvent == null)
                    {
                        Say(true, method, null, $"{identity.Type.Name}.{view.Method} has no `[On<T>]` event type");
                        continue;
                    }
                    var made = new ViewCall { Class = identity.Type, Said = view, Method = method, Event = heardEvent != null ? module.ImportReference(heardEvent) : null };
                    made.Call = Call(identity.Type, made, view.Heard ? heard++ : views++);
                    viewCalls.Add(made);
                    changed = true;
                }
            }
        }

        static TypeReference HeardEventType(MethodDefinition method)
        {
            if (method.HasCustomAttributes)
                foreach (var a in method.CustomAttributes)
                    if (a.AttributeType is GenericInstanceType g && g.ElementType.Name == "OnAttribute`1" && g.ElementType.Namespace == Space && g.GenericArguments.Count == 1)
                        return g.GenericArguments[0];
            return method.Parameters.Count > 0 ? Bare(method.Parameters[0].ParameterType) : null;
        }

        static bool TakesEventParam(IdentityFacts.View view) =>
            view.Heard && view.Takes.Count > 0 && (view.Takes[0] == "event" || view.Takes[0] == "in event");

        // What makes the compiled method another than the one the facts say: null where it is the same
        string Unlike(MethodDefinition method, IdentityFacts.View view)
        {
            if (method.ReturnType.MetadataType != MetadataType.Void) return "it returns a value";
            if (view.Heard)
            {
                var attrEvent = HeardEventType(method);
                if (attrEvent == null) return "it has no `[On<T>]` event type";
                if (attrEvent.FullName.Replace('/', '+') != view.Event) return $"it hears `{attrEvent.FullName}`, and the record says `{view.Event}`";
            }
            for (var i = 0; i < view.Takes.Count; i++)
            {
                var takes = view.Takes[i];
                var by = takes.StartsWith("in ", StringComparison.Ordinal);
                var what = by ? takes.Substring(3) : takes;
                var given = method.Parameters[i].ParameterType;
                if (by != (given is ByReferenceType || given is RequiredModifierType))
                    return $"its parameter `{method.Parameters[i].Name}` is {(by ? "not taken `in`, and the record says it is" : "taken `in`, and the record says it isn't")}";
                var type = Resolve(Bare(given));
                if (type == null) return $"the type of `{method.Parameters[i].Name}` can't be found";
                switch (what)
                {
                case "event":
                    if (i != 0 || type.FullName.Replace('/', '+') != view.Event) return $"it hears `{type.FullName}`, and the record says `{view.Event}`";
                    break;
                case "component":
                case "singleton":
                    if (!type.IsValueType) return $"`{method.Parameters[i].Name}` is no struct";
                    break;
                case "identity":
                    if (!IsIdentity(type)) return $"`{method.Parameters[i].Name}` is no simulated class";
                    break;
                case "entity":
                    if (type.FullName != Space + ".Entity") return $"`{method.Parameters[i].Name}` is no Entity";
                    break;
                default:
                    return $"the record says it takes `{takes}`, which this package doesn't know";
                }
            }
            return null;
        }

        // The type a parameter holds, without `in`
        static TypeReference Bare(TypeReference type)
        {
            while (type is IModifierType modified) type = modified.ElementType;
            return type is ByReferenceType reference ? reference.ElementType : type;
        }

        MethodDefinition Call(TypeDefinition type, ViewCall view, int n)
        {
            var baseType = module.ImportReference(api.GetType(Base));
            // (The assembly's: the registration, another class, takes its address)
            var call = new MethodDefinition((view.Said.Heard ? HeardPrefix : ViewPrefix) + n, MethodAttributes.Assembly | MethodAttributes.Static | MethodAttributes.HideBySig, module.TypeSystem.Void);
            call.Parameters.Add(new ParameterDefinition("one", ParameterAttributes.None, baseType));
            if (view.Said.Heard) call.Parameters.Add(new ParameterDefinition("heard", ParameterAttributes.None, view.Event));
            var il = call.Body.GetILProcessor();
            var end = Instruction.Create(OpCodes.Ret);
            var entity = module.ImportReference(api.GetType(Base).Properties.First(p => p.Name == "entity").GetMethod);
            var handed = new List<VariableDefinition>();
            var takesEvent = TakesEventParam(view.Said);
            for (var i = takesEvent ? 1 : 0; i < view.Said.Takes.Count; i++)
            {
                var takes = view.Said.Takes[i];
                var what = takes.StartsWith("in ", StringComparison.Ordinal) ? takes.Substring(3) : takes;
                var of = module.ImportReference(Bare(view.Method.Parameters[i].ParameterType));
                var local = Variable(call.Body, of);
                handed.Add(local);
                switch (what)
                {
                case "component":
                    // IdentityWeave.TryRead<T>(one.entity, out local): where the entity has none, the method isn't called
                    il.Emit(OpCodes.Ldarg_0);
                    il.Emit(OpCodes.Call, entity);
                    il.Emit(OpCodes.Ldloca, local);
                    il.Emit(OpCodes.Call, Generic("TryRead", 2, of));
                    il.Emit(OpCodes.Brfalse, end);
                    break;
                case "singleton":
                    il.Emit(OpCodes.Call, Generic("Single", 0, of));
                    il.Emit(OpCodes.Stloc, local);
                    break;
                case "identity":
                    // IdentityWeave.Get<T>(one): another class on its object, where the entity has it
                    il.Emit(OpCodes.Ldarg_0);
                    il.Emit(OpCodes.Call, GetOnComponent(of));
                    il.Emit(OpCodes.Stloc, local);
                    il.Emit(OpCodes.Ldloc, local);
                    il.Emit(OpCodes.Brfalse, end);
                    break;
                default: // "entity"
                    il.Emit(OpCodes.Ldarg_0);
                    il.Emit(OpCodes.Call, entity);
                    il.Emit(OpCodes.Stloc, local);
                    break;
                }
            }
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Castclass, type);
            var next = 0;
            for (var i = 0; i < view.Said.Takes.Count; i++)
            {
                var by = view.Said.Takes[i].StartsWith("in ", StringComparison.Ordinal);
                if (takesEvent && i == 0)
                {
                    if (by) il.Emit(OpCodes.Ldarga_S, call.Parameters[1]);
                    else il.Emit(OpCodes.Ldarg_1);
                }
                else il.Emit(by ? OpCodes.Ldloca : OpCodes.Ldloc, handed[next++]);
            }
            il.Emit(OpCodes.Callvirt, view.Method);
            il.Append(end);
            type.Methods.Add(call);
            return call;
        }

        // IdentityWeave.Get<T>(Component)
        MethodReference GetOnComponent(TypeReference of)
        {
            var found = weave.Methods.First(m => m.Name == "Get" && m.HasGenericParameters && m.Parameters.Count == 1 && m.Parameters[0].ParameterType.FullName == "UnityEngine.Component");
            var made = new GenericInstanceMethod(module.ImportReference(found));
            made.GenericArguments.Add(of);
            return made;
        }

        // As the assembly loads, after the classes: IdentityWeave.View(typeof(C), "Show", <Purr>View0),
        // IdentityWeave.Heard<Hit>(typeof(C), "ShowHit", false, <Purr>Heard0), and IdentityWeave.Subscribed<T>()
        void SayViews(ILProcessor il, MethodReference typeOf)
        {
            if (viewCalls.Count > 0)
            {
                var viewType = api.GetType(Space + ".IdentityView");
                var heardType = api.GetType(Space + ".IdentityHeard`1");
                foreach (var view in viewCalls)
                {
                    il.Emit(OpCodes.Ldtoken, view.Class);
                    il.Emit(OpCodes.Call, typeOf);
                    il.Emit(OpCodes.Ldstr, view.Said.Method);
                    if (view.Said.Heard) il.Emit(view.Said.Verified ? OpCodes.Ldc_I4_1 : OpCodes.Ldc_I4_0);
                    TypeReference delegateType = module.ImportReference(viewType);
                    if (view.Said.Heard)
                    {
                        var made = new GenericInstanceType(module.ImportReference(heardType));
                        made.GenericArguments.Add(view.Event);
                        delegateType = made;
                    }
                    var constructor = new MethodReference(".ctor", module.TypeSystem.Void, delegateType) { HasThis = true };
                    constructor.Parameters.Add(new ParameterDefinition(module.TypeSystem.Object));
                    constructor.Parameters.Add(new ParameterDefinition(module.TypeSystem.IntPtr));
                    il.Emit(OpCodes.Ldnull);
                    il.Emit(OpCodes.Ldftn, view.Call);
                    il.Emit(OpCodes.Newobj, constructor);
                    il.Emit(OpCodes.Call, view.Said.Heard ? Generic("Heard", 4, view.Event) : Api("View", 3));
                }
            }
            foreach (var ev in subscribedEvents)
            {
                il.Emit(OpCodes.Call, Generic("Subscribed", 0, ev));
            }
        }
    }
}
