namespace PurrNet.Simulation.Unity
{
    // A player of the match as PurrNet has it (notes/csharp/players.md). Game C# has one type for a player, PurrNet's
    // PlayerID: the match keeps a player as its place (1 and up), and plain C# reads the PurrNet player of that
    // place, by the numbers the match's world keeps (PlayerNumber, notes/player-numbers.md). Every read of a
    // simulated PlayerID in plain C# (a field, an event's, a View's) and every one plain C# hands the match (a
    // command's, Session.Kick) goes through these two.
    public sealed unsafe partial class PurrRunner
    {
        /// <summary>
        /// The PurrNet player at a place of the match (a simulated PlayerID's number: 1 and up), as the world this
        /// frame shows has it. PurrNet's default, its server, for no player, for a place whose player the network
        /// gave no id (a server with no client of its own), outside a match, and in the first frame it is asked in.
        /// In a match on no PurrNet connection (played alone, a transport by itself) PurrNet has no players, and a
        /// player's id is its place.
        /// </summary>
        public PlayerID PlayerOf(uint place)
        {
            if (place == 0) return default;
            if (!(network is IPurrNetworkPlayers)) return new PlayerID(place, false);
            return PlayerNumber(place, out var number) ? new PlayerID(number, false) : default;
        }

        /// <summary>
        /// The place in the match of a PurrNet player: what the match keeps for it. 0, no player, for PurrNet's
        /// server and for a player the match hasn't.
        /// </summary>
        public uint PlaceOf(PlayerID player)
        {
            var id = player.id.value;
            if (id == 0 || id > uint.MaxValue) return 0;
            if (!(network is IPurrNetworkPlayers)) return (uint)id;
            if (!Numbers()) return 0;
            for (var i = 0; i < numbersCount; i++)
            {
                if (numbers[i * 2 + 1] == (uint)id) return numbers[i * 2];
            }
            return 0;
        }

        // The match player place (1 and up, 0 when unowned) in the entity's Owner component, as this frame's packet
        // has it. Subscribes Owner via purr_embed_view_want on the first read and allocates nothing.
        internal uint OwnerPlaceOf(int entity)
        {
            if (entity < 0 || Schema == null) return 0;
            if (!ReferenceEquals(ownerSchema, Schema))
            {
                ownerSchema = Schema;
                ownerType = Schema.TypeIndex("Owner");
                var field = ownerType >= 0 ? Schema.Type(ownerType).Field("player") : null;
                ownerAt = field != null && field.size >= 4 && field.offset + 4 <= Schema.Type(ownerType).size ? (int)field.offset : -1;
            }
            if (ownerType < 0 || ownerAt < 0 || !Ask(ownerType)) return 0;
            var row = Row(ownerType, entity);
            if (row < 0) return 0;
            var bytes = Packet.Row((uint)ownerType, row, out _);
            return bytes != null ? *(uint*)(bytes + ownerAt) : 0;
        }

        PurrSchema ownerSchema;
        int ownerType = -1, ownerAt = -1;

        // The same for what has no runner in hand (a codec that writes, the API's own calls): the running game's
        internal static PlayerID PlayerAt(uint place)
        {
            var runner = Current;
            return runner != null ? runner.PlayerOf(place) : default;
        }

        internal static uint PlaceAt(PlayerID player)
        {
            var runner = Current;
            return runner != null ? runner.PlaceOf(player) : 0;
        }
    }
}
