// The match's cars to plain C#: its reads of a PurrCar (speed, throttle, topSpeed...) are answered from the row the frame
// has of the entity its object shows, the Box3D package's Car.

#if PURR_UNITY_PHYSICS && PURR_UNITY_VEHICLES
using UnityEngine;

namespace PurrNet.Cheetah.Unity
{
    public static unsafe partial class PurrIdentities
    {
        sealed partial class Host
        {
            internal override bool Car(Component of, out IdentityCar car) => PurrCarsShown.Read(Runner, of, out car);
        }
    }

    static unsafe class PurrCarsShown
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Hook()
        {
            schema = null;
            type = -1;
        }

        // Where the running game's Box3D.Car has what is read, found by name once a schema: none (type -1) in a game
        // without the package, or with a Car laid out otherwise
        static PurrSchema schema;
        static int type = -1;
        static int throttle, steer, brake, handbrake, drive, topSpeed, reverseSpeed, acceleration, brakeForce, steerAngle,
            steerAngleAtTopSpeed, steerSpeed, antiRoll, downforce, speed;

        static bool Lay(PurrRunner runner)
        {
            var now = runner.schema;
            if (now == null) return false;
            if (now == schema) return type >= 0;
            schema = now;
            type = -1;
            var index = now.TypeIndex("Box3D.Car");
            var t = now.Type(index);
            if (t == null) return false;
            bool Laid(string name, string kind, uint size, out int offset)
            {
                var f = t.Field(name);
                offset = f != null ? (int)f.offset : 0;
                return f != null && f.kind == kind && f.size == size && f.offset + size <= t.size;
            }
            if (!Laid("throttle", "float", 4, out throttle) || !Laid("steer", "float", 4, out steer) || !Laid("brake", "float", 4, out brake)
                || !Laid("handbrake", "bool", 1, out handbrake) || !Laid("drive", "enum", 4, out drive)
                || !Laid("topSpeed", "float", 4, out topSpeed) || !Laid("reverseSpeed", "float", 4, out reverseSpeed)
                || !Laid("acceleration", "float", 4, out acceleration) || !Laid("brakeForce", "float", 4, out brakeForce)
                || !Laid("steerAngle", "float", 4, out steerAngle) || !Laid("steerAngleAtTopSpeed", "float", 4, out steerAngleAtTopSpeed)
                || !Laid("steerSpeed", "float", 4, out steerSpeed) || !Laid("antiRoll", "float", 4, out antiRoll)
                || !Laid("downforce", "float", 4, out downforce) || !Laid("speed", "float", 4, out speed))
                return false;
            type = index;
            return true;
        }

        // What the frame has of the car `of` (a PurrCar) is
        internal static bool Read(PurrRunner runner, Component of, out IdentityCar car)
        {
            car = default;
            if (runner == null || of == null || !(of is PurrCar) || !of.TryGetComponent<PurrEntity>(out var view)
                || view.runner != runner || view.Row < 0 || !Lay(runner))
                return false;
            var row = runner.RowOf(type, view.Row);
            if (row < 0) return false;
            var at = runner.packet.Row((uint)type, row, out _);
            if (at == null) return false;
            car.Throttle = *(float*)(at + throttle);
            car.Steer = *(float*)(at + steer);
            car.Brake = *(float*)(at + brake);
            car.Handbrake = at[handbrake] != 0;
            car.Drive = (CarDrive)(*(int*)(at + drive)); // Whose members are the package's, in its order
            car.TopSpeed = *(float*)(at + topSpeed);
            car.ReverseSpeed = *(float*)(at + reverseSpeed);
            car.Acceleration = *(float*)(at + acceleration);
            car.BrakeForce = *(float*)(at + brakeForce);
            car.SteerAngle = *(float*)(at + steerAngle);
            car.SteerAngleAtTopSpeed = *(float*)(at + steerAngleAtTopSpeed);
            car.SteerSpeed = *(float*)(at + steerSpeed);
            car.AntiRoll = *(float*)(at + antiRoll);
            car.Downforce = *(float*)(at + downforce);
            car.Speed = *(float*)(at + speed);
            return true;
        }
    }
}
#endif
