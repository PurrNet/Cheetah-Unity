# What the simulation takes of an object

Select one GameObject and look beside each component's menu in the Inspector. The **S** stays visible when
you collapse a component. Hover over it to see what the simulation takes or why it left something out.

| Component header | Meaning |
|---|---|
| Blue **S** | The simulation uses this component. |
| Gray **S** | The simulation leaves something out. Hover for the reason and what you can change. |
| No mark | Unity handles the component, or the simulation has no hint for it. |

For example, a crate with a `PurrRigidbody` has blue marks on its Transform, Box Collider and Purr Rigidbody.
Its Mesh Filter and Mesh Renderer have no marks. A Mesh Collider with no mesh gets a gray mark.

## Which components participate?

- The simulation uses scripts derived from `SimulatedIdentity`, generated simulation components and the
  Transform when the match places the object. A static floor can have a simulated Box Collider and an
  unmarked Transform.
- A Unity `Rigidbody` keeps its colliders in Unity's physics, including those on children. The same applies
  to physics under `UnityOnlyPhysics`.
- In Play, the blue marks appear when the object shows an entity. Open **Window > PurrNet Simulation > World**
  to inspect or edit the selected entity's fields at the current tick. You can also select an entity there.

In Edit mode the Hierarchy has a separate dot beside each object that becomes an entity. Blue means the
object participates and amber means something was left out. Hover for details.

## Where it comes from

Every word is the build's own. What the build does with each kind of component is asked once of the `purr` your
project uses. What only the whole game decides (that an object is an entity because your code finds it by name, or
asks what is under the object above it; the body a collider joins; what the build warned of at that object) is read
from the last build, which writes it beside the game in `Library/Purr/objects.json`, for the editor alone: a player
never has it.

An object you added or changed since the last build (a new object, or another component the build reads) is answered
by its components alone until the next build. What only the build can
say is left unsaid until then. An object that shares its name with a sibling, or sits under one that does, is always
answered by its components alone.

## Turning it off

Project Settings > PurrNet Simulation: **Hint in the Inspector** and **Mark in the Hierarchy**, each on by default.
They are this machine's own settings (kept in `UserSettings`), so turning one off changes nothing for anyone else.

## From the command line

`purr unity --kinds` reads names of Unity's components, a name a line, and prints as JSON what the build does with
each: simulated and what it becomes, Unity's, or not taken with why and what to do. The package's body and joints are
asked by their class's name (`PurrRigidbody`, `PurrHingeJoint`); Unity's own `Rigidbody` and joints are answered
Unity's, with what the match's is. It reads no project and writes nothing:

```
echo WheelCollider | purr unity --kinds
```
