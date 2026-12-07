namespace PurrNet.Simulation.Unity
{
    // What carries the game's matches in the place of Purr's own rooms and ports: Unity's side of purr/embed.h's
    // "The match's network from the other program". With one, Session.Open() opens the match on it and
    // Session.Join(text) joins through it; Session.Connect is as it was.
    //
    // PurrNet's transports are carried by PurrMatchTransport (Runtime/Transports, compiled where the project has
    // PurrNet's package), which a runner finds by itself. A game with a network of its own writes one of these
    // and sets PurrRunner.Network, or puts it beside the runner as a component.
    //
    // The runner calls it on the main thread, around the game's frame. What it hands in and takes is by
    // PurrRunner's Network* methods, each named for the purr_embed_network_* function it calls.
    public interface IPurrNetwork
    {
        // The largest datagram it carries in one unreliable message, in bytes: 0 for 1,200 or more. Asked as the
        // game starts. A match needs 800.
        int Datagram { get; }

        // Before the game's frame: hand in what arrived since the last frame (NetworkIn), and say a connection
        // that was made (NetworkPeer).
        void BeforeFrame(PurrRunner runner);

        // After it: say which connections ended (NetworkPeer, NetworkFailed), send what the match wrote
        // (NetworkOut) on the network as it is, then read what the match asks now (NetworkState) and, where its
        // serial is another than the last acted on, stop what there was and start what it says.
        //
        // Where the game's matches change hands when their host leaves (the state's `migrates`), a host also
        // names who takes its match over and where (NetworkPlace), whenever that changes. A state with `moved` is
        // of such a match on a machine its host named or told: Host listens where `text` says and gives its
        // address (NetworkAddress), which is its word that it listens; Join reaches the machine `text` says, and
        // says the connection is made (NetworkPeer), within 30 seconds. A network that names nobody loses
        // nothing: its matches end with their hosts, as where they don't change hands.
        void AfterFrame(PurrRunner runner);

        // The game is ending: send what the match wrote (its goodbyes are in NetworkOut) and stop.
        void Stop(PurrRunner runner);
    }
}
