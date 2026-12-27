namespace PurrNet.Cheetah
{
    /// <summary>
    /// How a call of <c>Session.JoinAsync</c>, <c>OpenAsync</c> or <c>ConnectAsync</c> went.
    /// </summary>
    public readonly struct SessionResult
    {
        /// <summary>
        /// Whether this machine is in the match, or others can join the one it opened.
        /// </summary>
        public readonly bool ok;

        /// <summary>
        /// Why it failed. <c>Left</c> if another <c>Session</c> call took its place.
        /// </summary>
        public readonly DisconnectReason reason;

        /// <summary>
        /// Why it failed, in words to show the player. "" if there is nothing to add.
        /// </summary>
        public readonly string message;

        /// <summary>
        /// The code others join the match with. "" for a match without one.
        /// </summary>
        public readonly string room;

        internal SessionResult(bool ok, DisconnectReason reason, string message, string room)
        {
            this.ok = ok;
            this.reason = reason;
            this.message = message ?? "";
            this.room = room ?? "";
        }
    }
}
