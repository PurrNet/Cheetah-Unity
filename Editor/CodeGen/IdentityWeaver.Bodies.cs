// A simulated object's Rigidbody as plain C# reads and writes it: each call of one of a Rigidbody's members that
// PurrNet.Simulation.IdentityBodies (Runtime/Api/PurrNet.Simulation.Identity.Bodies.cs) has a method for, under the
// member's own name and taking the Rigidbody first, is made a call of that method, which answers from the match's
// body where the Rigidbody is a simulated object's and is Unity's own call otherwise. In plain code alone (what the
// simulation runs is lowered, and Unity never runs its body), and in every assembly the post-processor weaves.
// notes/unity.md, Piece 7: plain C# sees the simulation's body.

using System;
using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace PurrNet.Simulation.CodeGen
{
    public sealed partial class IdentityWeaver
    {
        const string RigidbodyType = "UnityEngine.Rigidbody";

        TypeDefinition bodies; // IdentityBodies: null where the API has none (a project without Unity's physics module)
        Dictionary<string, MethodDefinition> bodyCalls;

        // The call at `at` of a Rigidbody's member, made IdentityBodies' of the same name and parameters. False for any
        // other call.
        bool Body(Instruction at, MethodReference called)
        {
            // (The API's own IdentityBodies calls Unity's members, which are the ones it stands for: never made calls of
            // itself. Unity hands the post-processor no assembly of the package's, and this holds without it.)
            if (bodies == null || !called.HasThis || called.DeclaringType.FullName != RigidbodyType || module.Assembly.Name.Name == ApiAssembly) return false;
            if (at.Previous != null && at.Previous.OpCode.Code == Code.Constrained) return false;
            if (bodyCalls == null)
            {
                bodyCalls = new Dictionary<string, MethodDefinition>(StringComparer.Ordinal);
                foreach (var m in bodies.Methods)
                {
                    if (!m.IsStatic || !m.IsPublic || m.Parameters.Count == 0 || m.Parameters[0].ParameterType.FullName != RigidbodyType) continue;
                    bodyCalls[Signature(m.Name, m.Parameters.Skip(1).Select(p => p.ParameterType))] = m;
                }
            }
            if (!bodyCalls.TryGetValue(Signature(called.Name, called.Parameters.Select(p => p.ParameterType)), out var instead)) return false;
            if (instead.ReturnType.FullName != called.ReturnType.FullName) return false;
            at.OpCode = OpCodes.Call;
            at.Operand = module.ImportReference(instead);
            changed = true;
            return true;
        }

        static string Signature(string name, IEnumerable<TypeReference> parameters) => name + "(" + string.Join(",", parameters.Select(p => p.FullName)) + ")";
    }
}
