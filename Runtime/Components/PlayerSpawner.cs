// Spawns a prefab for each player who joins, as PurrNet's PlayerSpawner does, with its fields. Simulated as a game's
// own scripts are: this assembly isn't among the package's that hold no game code (GameCode.PackageAssemblies).
using System.Collections.Generic;
using UnityEngine;

namespace PurrNet.Cheetah
{
    /// <summary>Spawns the player prefab for each player who joins the match, and gives it to them.</summary>
    [AddComponentMenu("PurrNet Cheetah/Player Spawner")]
    public class PlayerSpawner : SimulatedIdentity
    {
        [Tooltip("Spawned for each player who joins, who then owns it. Needs a simulated script on it.")]
        public GameObject playerPrefab;

        [Tooltip("Where players appear, in turn. With none, they appear at the spawner.")]
        public List<Transform> spawnPoints = new List<Transform>();

        [Tooltip("Destroy a player's object when they leave the match.")]
        public bool despawnOnLeave = true;

        int next;
        Dictionary<PlayerID, GameObject> players = new Dictionary<PlayerID, GameObject>();

        [On<Events.PlayerJoined>]
        void Joined(Events.PlayerJoined e)
        {
            // Theirs is there yet where a checkpoint was loaded, which sends no PlayerLeft
            if (despawnOnLeave && players.TryGetValue(e.player, out var last) && last != null) Destroy(last);
            var at = transform;
            if (spawnPoints.Count > 0)
            {
                at = spawnPoints[next % spawnPoints.Count];
                next++;
            }
            var spawned = Instantiate(playerPrefab, at.position, at.rotation);
            spawned.GetComponent<SimulatedIdentity>().GiveOwnership(e.player);
            players[e.player] = spawned;
        }

        [On<Events.PlayerLeft>]
        void Left(Events.PlayerLeft e)
        {
            if (!players.TryGetValue(e.player, out var spawned)) return;
            players.Remove(e.player);
            if (despawnOnLeave && spawned != null) Destroy(spawned);
        }
    }
}
