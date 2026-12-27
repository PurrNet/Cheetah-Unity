<!-- Written by the framework's docs tool from its shared page vr.md: edit that page and write it again, not this file. -->

# VR: a headset and hands

A headset and two hands are a player's input, like a stick or a button: the player's machine says where they are, and the
match hands them to the objects that player owns. Hold each in a `TrackedTransform`, a position and a rotation that are
sent small and that other players see move smoothly.

```csharp
public struct VrInput : IInput
{
    public TrackedTransform head;                       // where each is in the play area, and how it's turned
    public TrackedTransform leftHand;
    public TrackedTransform rightHand;
    public Vector2 stick;                               // walks
    public float turn;                                  // turns the body
}
```

## Tell the match where they are

Each frame, a script of your own reads the headset and the hands and sets the input
([Input from your own script](input.md#input-from-your-own-script)).

This one goes on the XR Origin. Give it the camera and the two controllers, which the **Tracked Pose Driver** moves:

```csharp
using PurrNet.Cheetah.Unity;                            // PurrRunner

public class VrRig : MonoBehaviour                      // plain Unity, every frame
{
    public static VrRig current;
    public Transform head;
    public Transform leftHand;
    public Transform rightHand;

    void Awake() => current = this;

    void Update()
    {
        PurrRunner.current.SetInput(new VrInput
        {
            head = InPlayArea(head),
            leftHand = InPlayArea(leftHand),
            rightHand = InPlayArea(rightHand),
            stick = new Vector2(Input.GetAxis("Horizontal"), Input.GetAxis("Vertical")),
            turn = Input.GetAxis("Turn"),
        });
    }

    TrackedTransform InPlayArea(Transform tracked) => new TrackedTransform(
        transform.InverseTransformPoint(tracked.position),
        Quaternion.Inverse(transform.rotation) * tracked.rotation);
}
```

**Set where they are in the play area, not in the world.** The match knows where the player's body is, and moves it by
the stick, a teleport or a push. A hand set in the world would be where the body was when it was sent, so it would trail
behind a player who walks.

## Move the body and its hands

The avatar walks where the head looks and keeps where its head and hands are, for everyone to see:

```csharp
public class VrAvatar : SimulatedIdentity
{
    public float speed = 2f;
    [Position] public Vector3 headAt, leftAt, rightAt;  // the match's
    [Rotation] public Quaternion headTurn = Quaternion.identity;
    [Rotation] public Quaternion leftTurn = Quaternion.identity;
    [Rotation] public Quaternion rightTurn = Quaternion.identity;
    public Transform head;                              // three children, the models other players see
    public Transform leftHand;
    public Transform rightHand;

    [Simulate]
    void Follow(in VrInput input)                       // the owner's, on every machine
    {
        transform.Rotate(0f, input.turn * 90f * Match.deltaTime, 0f);
        Vector3 walk = transform.localRotation * input.head.rotation * new Vector3(input.stick.x, 0f, input.stick.y);
        walk.y = 0f;
        transform.localPosition += walk * speed * Match.deltaTime;

        headAt = input.head.position;
        headTurn = input.head.rotation;
        leftAt = input.leftHand.position;
        leftTurn = input.leftHand.rotation;
        rightAt = input.rightHand.position;
        rightTurn = input.rightHand.rotation;
    }

    [View]
    void Show()                                         // this machine, every frame
    {
        head.gameObject.SetActive(!isOwner);
        leftHand.gameObject.SetActive(!isOwner);
        rightHand.gameObject.SetActive(!isOwner);
        if (isOwner)                                    // you: only where your play area is
        {
            VrRig.current.transform.SetPositionAndRotation(transform.position, transform.rotation);
            return;
        }
        head.localPosition = headAt;
        head.localRotation = headTurn;
        leftHand.localPosition = leftAt;
        leftHand.localRotation = leftTurn;
        rightHand.localPosition = rightAt;
        rightHand.localRotation = rightTurn;
    }
}
```

## Draw your own hands from the headset

Your own hands are drawn from the headset, never from the match. A tick is some 16 ms and the headset draws every 8 to 14,
so hands drawn from the match would lag behind the ones you feel. Put your hand models under the rig's controllers, as
above: they move with your hands every frame, and the avatar only says where the play area is.

The match still has your hands, a tick later. What they do is decided there: what a hand grabs, hits or pushes is the
match's, tested against `leftHand` and `rightHand` in simulated code, so everyone agrees on it.

## What is sent

- **Its position is a tenth of a millimetre and its rotation about a hundredth of a degree.** The match has the rounded
  values on every machine, yours too. A headset and two hands in use take about a third of what the same values take
  as plain vectors and quaternions.
- **On a bad connection it stays where it was last known.** It never goes back to its default as other fields do, so it
  needs no absolute mark. A guess of another player's follows its motion for a moment first and then comes to rest, so a
  moving hand slows down instead of stopping dead.
- **What needn't be exact can be sent coarser**, in metres a step from 0.0001 to 0.1. Its rotation is rounded more too:

```csharp
public struct BodyInput : IInput
{
    [Precision(0.001f)] public TrackedTransform hips;   // a millimetre
}

public class Body : SimulatedIdentity
{
    [Position] public Vector3 hipsAt;

    [Simulate] void Follow(in BodyInput input) => hipsAt = input.hips.position;
}
```

## What to know

- **A teleport or a snap turn is a press, not a stick.** Send it as a [command](commands.md), or as a bool that a guess
  lets go of at once.
- **The body turns about the middle of the play area.** A player who stands away from it swings around. To turn them where
  they stand, move the body back by as much as the turn moved the head.
- **The hands come from the player's machine**, so a cheater can put them anywhere. Where a hand reaches something that
  matters, check in the match how far it is from the head ([What a cheater can send](input.md#what-a-cheater-can-send)).
- **Anything tracked is the same**: a phone, a gun, a tracker on a foot. Give each a `TrackedTransform`.
