// Unity's FixedJoint for an object whose body is a PurrRigidbody (PurrJoint.cs): the two bodies held as they are when
// the joint is made, so its anchors and axis say nothing and the Inspector leaves them out.
// notes/unity/purr-joints.md.

#if PURR_UNITY_PHYSICS
using UnityEngine;

namespace PurrNet.Simulation
{
    [AddComponentMenu("PurrNet Simulation/Purr Fixed Joint")]
    public sealed class PurrFixedJoint : PurrJoint
    {
        private protected override string Settings => "Box3D.WeldJoint";
    }
}
#endif
