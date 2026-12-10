# What the simulation takes of an object

When you select a GameObject, a line under its header in the Inspector says what the simulation does with each of its
components, and the Hierarchy marks each object that becomes an entity of the match. You see it as you build your
scene, before you write a line of code that relies on it, and long before a build error tells you.

## The three words

Each component on the object gets one of three words:

- **Simulated**: the match has it, and the line says what it becomes. A `PurrRigidbody` becomes a body of the match's
  physics, a `BoxCollider` a box of that body (or, with no `PurrRigidbody` on the object or above it, a static body of
  its own), a `MeshCollider` the mesh the editor exports for the match (a hull of it, where it's **Convex**), a Terrain's
  `TerrainCollider` its heights and holes, the `Transform` the match's where the match places the object, and a
  script whose class derives from `SimulatedIdentity` a simulated class, whose fields are the match's but the `[Local]`
  ones. A collider of a scene with no `PurrRigidbody` and nothing of your game's on its object is scenery, a static
  body that stays where Unity has it, so its `Transform` stays Unity's.
- **Unity's**: the simulation doesn't see it and doesn't need to. A `MeshRenderer`, a `Light`, an `AudioSource`, a plain
  `MonoBehaviour` stay as they are on the object the player sees: the match places the object, and Unity draws it. The
  physics of an object under a `UnityOnlyPhysics` is Unity's too, and the line says which `UnityOnlyPhysics` keeps it.
  So is a `Rigidbody` of Unity's own, with its colliders and those under it: the match's body is a `PurrRigidbody`.
- **Not taken**, in amber: something you would expect to matter in the match that it leaves out, with what is lost
  and what to do. A `MeshCollider` that isn't **Convex** on a `PurrRigidbody`, a `TerrainCollider` with no Terrain Data,
  or a `WheelCollider`; a `NavMeshAgent`, or an `Animator` with Apply Root Motion, on an object of the match, which
  would move what the match places. Where the build reads the component, it says the same of the object as a warning.

## Where it shows

**In the Inspector**, under the GameObject's header, one line such as:

```
Simulated: Transform, BoxCollider, PurrRigidbody · Unity's: MeshFilter, MeshRenderer
```

Click it to open a line a component, after one that says whether the object becomes an entity of the match and why:

```
An entity of the match: its PurrRigidbody
Transform — Simulated: the match's Transform where the object is an entity: the match places the object
BoxCollider — Simulated: a box of the match's body: this object's, the one of the PurrRigidbody above it, or with none a static body of its own
PurrRigidbody — Simulated: a body of the match's physics (Box3D), with its Mass, drag and gravity
MeshFilter — Unity's
MeshRenderer — Unity's
```

An object with a `WheelCollider` shows `1 not taken`, and its line, in amber:

```
WheelCollider — Not taken: a WheelCollider, PhysX's vehicle wheel, which the simulation has none of: it's left out. Make a wheel from a ray down (Physics.Raycast) and a force, or put UnityOnlyPhysics on the object
```

An object with a `Rigidbody` of Unity's own is Unity's physics', and each of its lines says so:

```
SphereCollider — Unity's: left to Unity's physics by the Rigidbody on this object, a body of Unity's own: the match's is a PurrRigidbody
Rigidbody — Unity's: a body of Unity's own physics, which moves the object: its colliders and those under it stay Unity's, and the match has none of them. The match's body is the package's PurrRigidbody
```

An object with a `CharacterController` is an entity of the match, and its line says what it becomes:

```
CharacterController — Simulated: a character of the match's physics, which its code moves (Move): an upright capsule with its slope limit, step offset and skin width
```

**In the Hierarchy**, a small dot at the right of the row of each object that becomes an entity of the match: blue,
or amber where something on the object is not taken. Hover over it to read why.

Nothing is shown for an object the simulation has nothing to say of (a light, a camera, a menu's UI), for several
objects selected together, or while the game plays. Unity's own Inspectors are left as they are.

## Where it comes from

Every word is the build's own. What the build does with each kind of component is asked once of the `purr` your
project uses. What only the whole game decides (that an object is an entity because your code finds it by name, or
asks what is under the object above it; the body a collider joins; what the build warned of at that object) is read
from the last build, which writes it beside the game in `Library/Purr/objects.json`, for the editor alone: a player
never has it.

An object you added or changed since the last build (a new object, or another component the build reads) is answered
by its components alone until the next build, and the entity's line then says "once built". What only the build can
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
