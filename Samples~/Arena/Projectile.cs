using PurrNet.Simulation;
using UnityEngine;

namespace Arena
{
    // A shot: flies straight, hurts the first player it meets, and ends at a wall, a pillar or after two seconds.
    // `partial` because it shows an effect with View(() => ...), which the simulation's compile adds code for.
    public partial class Projectile : SimulatedIdentity
    {
        public float speed = 14;
        public float radius = 0.2f;
        public float lifetime = 2;
        public GameObject hitEffect; // a particle prefab: shown on each machine, never part of the match

        public float age;
        public Vector3 direction;
        public Player shooter;

        [Simulate]
        void Fly()
        {
            var step = speed * Match.deltaTime;
            if (Physics.SphereCast(transform.position, radius, direction, out RaycastHit hit, step))
            {
                var target = hit.transform.GetComponent<Player>();
                if (target != null && target != shooter) target.TakeHit(shooter);
                var point = hit.point;
                // Not simulated: each machine shows it once, as this tick is final there
                View(() => Instantiate(hitEffect, point, Quaternion.identity));
                Destroy(gameObject);
                return;
            }

            transform.position += direction * step;
            age += Match.deltaTime;
            if (age >= lifetime) Destroy(gameObject);
        }
    }
}
