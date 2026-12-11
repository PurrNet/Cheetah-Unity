using PurrNet.Simulation;
using UnityEngine;

namespace Arena
{
    // In the arena's scene: a body for each player who joins the match, the host first, and none left behind
    public class Spawner : SimulatedIdentity
    {
        public Player playerPrefab;
        public Vector3[] spawnPoints = { new Vector3(-7, 1, -7), new Vector3(7, 1, 7), new Vector3(-7, 1, 7), new Vector3(7, 1, -7) };
        public int joined;

        [On<Events.PlayerJoined>]
        void Join(Events.PlayerJoined e)
        {
            var point = spawnPoints[joined % spawnPoints.Length];
            var body = Instantiate(playerPrefab, point, Quaternion.identity);
            body.player = e.player;
            body.color = joined % 4;
            body.GiveOwnership(e.player); // their keys move it from now on
            joined++;
        }

        [On<Events.PlayerLeft>]
        void Leave(Events.PlayerLeft e)
        {
            foreach (var body in FindAll<Player>())
                if (body.player == e.player) Destroy(body.gameObject);
        }
    }
}
