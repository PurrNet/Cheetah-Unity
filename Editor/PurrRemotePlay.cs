using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using PurrNet.Simulation.Unity;
using Kind = PurrNet.Simulation.Editor.PurrPlayPair.Kind;

namespace PurrNet.Simulation.Editor
{
    // One opt-in, one runner, one match. Never follow a host migration or a reconnect with the same invitation.
    [InitializeOnLoad]
    internal sealed class PurrRemotePlay
    {
        internal const string Setting = "PurrNet.Simulation.RemotePlay";
        static PurrRemotePlay current;
        internal static bool Active => current != null;
        internal static bool HoldBuild => current != null && (!current.host || current.phase != Phase.Idle);
        internal static string Status => current?.status;
        static double Now => EditorApplication.timeSinceStartup;

        static PurrRemotePlay()
        {
            PlayLink.Open = Open;
            PurrRunner.Stopped += runner => { if (current?.runner == runner) Close(); };
            AssemblyReloadEvents.beforeAssemblyReload += Close;
            EditorApplication.playModeStateChanged += change =>
            {
                if (change == PlayModeStateChange.EnteredEditMode)
                {
                    Close();
                    SessionState.EraseString(Setting);
                }
            };
        }

        static string Open(PurrRunner runner)
        {
            var setting = SessionState.GetString(Setting, "");
            if (setting.Length == 0) return null;
            SessionState.EraseString(Setting);
            try
            {
                current = new PurrRemotePlay(runner, setting);
                PlayLink.Receive = current.Receive;
                EditorApplication.update += current.Update;
                return current.build.Watch;
            }
            catch (Exception e)
            {
                Debug.LogError("Purr: could not start shared Play. Rebuild and pair again. " + e.Message);
                return Path.Combine(PurrLibrary.BuildFolder, "no-shared-build");
            }
        }

        static void Close()
        {
            if (current == null) return;
            EditorApplication.update -= current.Update;
            PlayLink.Receive = null;
            var ended = current;
            current = null;
            ended.build.Dispose();
        }

        internal static void Built()
        {
            if (current == null) PurrRunner.CheckBuild();
            else if (current.host) current.publish = true;
        }

        readonly PurrRunner runner;
        readonly PurrPlayBuild build;
        readonly bool host;
        readonly List<PurrPlayPair> pairs = new List<PurrPlayPair>();
        readonly List<uint> peers = new List<uint>();
        readonly MemoryStream incoming = new MemoryStream();
        enum Phase { Idle, Sending, Receiving, Building, Waiting, Applying, Ended }
        Phase phase;
        bool publish, hello, failed;
        int round, offset, taken;
        uint serial;
        byte[] outgoing;
        IPlayLink link;
        double deadline;
        string status = "Waiting for the match";

        PurrRemotePlay(PurrRunner runner, string setting)
        {
            this.runner = runner;
            host = setting.StartsWith("host:", StringComparison.Ordinal);
            foreach (var key in setting.Substring(setting.IndexOf(':') + 1).Split(','))
                pairs.Add(new PurrPlayPair(key, host));
            build = new PurrPlayBuild();
        }

        void Send(PurrPlayPair pair, Kind kind, int revision)
        {
            link.Send(pair.Peer, pair.Packet(kind, revision));
        }

        void All(Kind kind)
        {
            foreach (var pair in pairs) if (pair.Paired) Send(pair, kind, round);
        }

        // Called while PurrNet is pumping. Queue work for the editor update, outside that callback.
        void Receive(IPlayLink from, uint peer, bool server, byte[] bytes, int at, int size)
        {
            if (phase == Phase.Ended || server != host || !ReferenceEquals(from, runner.Network)) return;
            runner.NetworkState(out var state);
            if (state.moved != 0 || (serial != 0 && serial != state.serial)
                || state.Ask != (host ? PurrNetworkAsk.Host : PurrNetworkAsk.Join)) return;
            foreach (var pair in pairs)
            {
                if (pair.Paired && pair.Peer != peer) continue;
                try
                {
                    if (!pair.Read(bytes, at, size, out var kind, out var revision, out var body)) continue;
                    if (!pair.Paired)
                    {
                        if (host ? kind != Kind.Hello : (kind != Kind.Welcome || !hello)) return;
                        if (host && pairs.Exists(p => p.Paired && p.Peer == peer)) return;
                        pair.Peer = peer;
                        pair.Paired = true;
                        link = from;
                        if (host)
                        {
                            Send(pair, Kind.Welcome, 0);
                            if (phase == Phase.Sending || phase == Phase.Waiting)
                            {
                                Refuse("The roster changed. Save again once everyone has paired.");
                                return;
                            }
                        }
                        status = host ? $"Paired with {pairs.FindAll(p => p.Paired).Count} editor(s)" : "Following the host";
                        PurrBuild.Notify(status);
                        return;
                    }
                    if (host)
                    {
                        if (revision != round) return;
                        if (kind == Kind.Ready && phase == Phase.Waiting) pair.Ready = true;
                        if (kind == Kind.Applied && phase == Phase.Applying) pair.Applied = true;
                        if (kind == Kind.Failed) failed = true;
                        return;
                    }
                    if (kind == Kind.Begin && revision > round && phase == Phase.Idle && body.Length == 8)
                    {
                        round = revision;
                        offset = BitConverter.ToInt32(body, 4);
                        if (offset <= 0 || offset > PurrPlayBuild.Limit) throw new InvalidDataException();
                        incoming.SetLength(0);
                        phase = Phase.Receiving;
                        status = "Receiving the host's edit";
                        deadline = Now + 150;
                    }
                    else if (revision == round)
                    {
                        if (kind == Kind.Data && phase == Phase.Receiving)
                        {
                            if (body.Length - 4 > offset - incoming.Length) throw new InvalidDataException();
                            incoming.Write(body, 4, body.Length - 4);
                        }
                        if (kind == Kind.Commit && phase == Phase.Waiting) Apply();
                        if (kind == Kind.Cancel && phase != Phase.Applying) Reset();
                    }
                }
                catch (Exception e) { Refuse(e.Message); }
                return;
            }
        }

        void Reset()
        {
            build.Stop();
            outgoing = null;
            incoming.SetLength(0);
            phase = Phase.Idle;
            failed = false;
            status = host ? "Waiting for the next save" : "Following the host";
        }

        void Refuse(string why)
        {
            var ended = phase == Phase.Applying;
            try { All(host ? Kind.Cancel : Kind.Failed); }
            catch (Exception) { } // Connection already down.
            Reset();
            if (ended) phase = Phase.Ended;
            status = ended ? "Restart Play and pair again" : "Edit skipped";
            Debug.LogWarning($"Purr: {status}. {why}");
        }

        void Apply()
        {
            taken = runner.BuildsTaken;
            phase = Phase.Applying;
            status = "Taking in the new build";
            deadline = Now + 15;
            build.Commit();
        }

        bool AllPresent()
        {
            peers.Clear();
            link.Peers(peers);
            if (peers.Count == 0) return false;
            var count = 0;
            foreach (var pair in pairs)
            {
                if (!pair.Paired) continue;
                if (!peers.Contains(pair.Peer)) return false;
                count++;
            }
            return count == peers.Count;
        }

        void Update()
        {
            if (phase == Phase.Ended || runner == null || !runner.Running) return;
            runner.NetworkState(out var state);
            if (state.moved != 0 || (serial != 0 && (serial != state.serial || !ReferenceEquals(link, runner.Network))))
            {
                Reset();
                phase = Phase.Ended;
                status = "The match ended. Pair again for the next Play.";
                return;
            }
            if (state.Ask == PurrNetworkAsk.Idle || runner.State != PurrSessionState.Connected) return;
            // Request(Join) changes the network ask immediately. Status can still describe the solo game until
            // the next frame, before the transport has even been asked to connect.
            if (state.Ask == PurrNetworkAsk.Join && (state.connected == 0 || runner.Status.server != 0)) return;
            if (state.Ask != (host ? PurrNetworkAsk.Host : PurrNetworkAsk.Join) || !(runner.Network is IPlayLink network))
            {
                phase = Phase.Ended;
                status = "Check your sharing role and use a PurrNet connection, then restart Play.";
                Debug.LogWarning("Purr: " + status);
                return;
            }
            link = network;
            serial = state.serial;
            try
            {
                if (!host && !hello)
                {
                    hello = true;
                    status = "Waiting for the host to accept this invitation";
                    deadline = Now + 30;
                    Send(pairs[0], Kind.Hello, 0);
                }
                if (!host && !pairs[0].Paired && Now > deadline)
                {
                    phase = Phase.Ended;
                    status = "Pairing timed out. Copy a fresh invitation and restart Play.";
                    Debug.LogWarning("Purr: " + status);
                    return;
                }
                if (failed) { Refuse("A coworker's editor refused the build. Check its Console."); return; }
                if (phase != Phase.Idle && Now > deadline) { Refuse("Timed out. Check all editors and restart Play."); return; }
                if (host && phase == Phase.Idle && publish && !PurrBuild.Building)
                {
                    if (!AllPresent())
                    {
                        const string waiting = "Waiting for every connected client to pair";
                        if (status != waiting) PurrBuild.Notify(waiting);
                        status = waiting;
                        return;
                    }
                    publish = false;
                    outgoing = build.Prepare();
                    if (outgoing == null) return;
                    round++;
                    offset = 0;
                    phase = Phase.Sending;
                    deadline = Now + 150;
                    status = "Sending the simulation edit";
                    foreach (var pair in pairs)
                    {
                        pair.Ready = pair.Applied = false;
                        if (pair.Paired) link.Send(pair.Peer, pair.Packet(Kind.Begin, round, BitConverter.GetBytes(outgoing.Length), 0, 4));
                    }
                }
                if (phase == Phase.Sending)
                {
                    // Leave room for the match's own traffic and bound main-thread work on a large change.
                    for (int i = 0; i < 12 && offset < outgoing.Length; i++)
                    {
                        var count = Math.Min(PurrPlayPair.Chunk, outgoing.Length - offset);
                        foreach (var pair in pairs)
                            if (pair.Paired) link.Send(pair.Peer, pair.Packet(Kind.Data, round, outgoing, offset, count));
                        offset += count;
                    }
                    if (offset == outgoing.Length)
                    {
                        outgoing = null;
                        phase = Phase.Waiting;
                        status = "Waiting for matching builds";
                    }
                }
                if (phase == Phase.Receiving && incoming.Length == offset)
                {
                    build.Start(incoming);
                    phase = Phase.Building;
                    status = "Building the host's edit";
                }
                if (phase == Phase.Building && build.Built())
                {
                    phase = Phase.Waiting;
                    status = "Waiting for the host";
                    All(Kind.Ready);
                }
                if (host && phase == Phase.Waiting && pairs.TrueForAll(p => !p.Paired || p.Ready))
                {
                    if (!AllPresent()) { Refuse("The roster changed. Save again once everyone has paired."); return; }
                    Apply();
                    All(Kind.Commit);
                }
                if (phase == Phase.Applying && runner.BuildsTaken > taken)
                {
                    if (!host) All(Kind.Applied);
                    if (!host || pairs.TrueForAll(p => !p.Paired || p.Applied)) Reset();
                }
            }
            catch (Exception e) { Refuse(e.Message); }
        }
    }
}
