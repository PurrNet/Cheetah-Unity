// Consensus rooms with no PurrNet network: the runner's Hosting Mode, handed to the embed, whose room client carries
// them on desktop and the web (platform/src/consensus.c, notes/standalone-consensus.md). In the editor, the build a
// project doesn't know is registered here as its first room opens, with the account signed in to PurrBackend.

using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace PurrNet.Cheetah.Unity
{
    public sealed unsafe partial class PurrRunner
    {
        // A component added in the editor. One a scene had before the field was there keeps the project's
        void Reset()
        {
            hostingMode = PurrHostingMode.Consensus;
        }

        // What this runner's game starts with: its own, the player build's, or the project's settings
        internal static PurrHostingMode HostingOf(PurrHostingMode own)
        {
            if (own != PurrHostingMode.ProjectDefault) return own;
            var mode = PurrBuilt.HostingMode;
            if (mode == PurrHostingMode.ProjectDefault && FindHosting != null) mode = FindHosting().mode;
            return mode == PurrHostingMode.Consensus ? mode : PurrHostingMode.PlayerHosted;
        }

        static string RegionOf(string own)
        {
            if (!string.IsNullOrWhiteSpace(own)) return own.Trim();
            if (!string.IsNullOrWhiteSpace(PurrBuilt.Region)) return PurrBuilt.Region.Trim();
            return FindHosting == null ? "" : (FindHosting().region ?? "").Trim();
        }

        void HostingWords(List<string> words)
        {
            if (HostingOf(hostingMode) != PurrHostingMode.Consensus) return;
            words.Add("--hosting");
            words.Add("consensus");
            var where = RegionOf(region);
            if (where.Length == 0) return;
            words.Add("--region");
            words.Add(where);
        }

#if UNITY_EDITOR
        // Why the last game this editor ran can't use Consensus, or null: the Inspector's (Editor/PurrRunnerEditor.cs)
        internal static string ConsensusRefused { get; private set; }

        Task<string> registering;
        CancellationTokenSource registeringEnds;

        void ConsensusStart()
        {
            if (embed == IntPtr.Zero) return;
            library.ConsensusRegisters(embed, 1);
            ConsensusRefused = null;
            var why = library.ConsensusRefusal(embed);
            if (why == null) return;
            var length = 0;
            while (why[length] != 0) length++;
            ConsensusRefused = Encoding.UTF8.GetString(why, length);
        }

        void ConsensusFrame()
        {
            if (embed == IntPtr.Zero || statusNow.consensus != 1) return;
            var simulation = stackalloc byte[32];
            uint players = 0;
            if (library.ConsensusUnregistered(embed, simulation, &players) == 0) return;
            if (registering == null)
            {
                registeringEnds = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                registering = RegisterBuild(simulation, players, registeringEnds.Token);
            }
            if (!registering.IsCompleted) return;
            var why = registering.IsCanceled ? "Registering the build took too long. Check the network connection and try again."
                : registering.IsFaulted ? registering.Exception.GetBaseException().Message : registering.Result;
            ConsensusStop();
            fixed (byte* text = Encoding.UTF8.GetBytes((why ?? "") + "\0")) library.ConsensusRegistered(embed, text);
        }

        void ConsensusStop()
        {
            registering = null;
            registeringEnds?.Cancel();
            registeringEnds?.Dispose();
            registeringEnds = null;
        }

        Task<string> RegisterBuild(byte* simulation, uint players, CancellationToken token)
        {
#if PURR_PURRNET
            var build = new StringBuilder(64);
            for (var i = 0; i < 32; i++) build.Append(simulation[i].ToString("x2"));
            // A relay on this machine is a test's, whose registry its fixture names: no signed-in account goes to it
            var address = string.IsNullOrEmpty(relay) ? Environment.GetEnvironmentVariable("PURR_RELAY") : relay;
            var local = address != null && address.StartsWith("http://", StringComparison.OrdinalIgnoreCase);
            var editor = PurrConsensusRegistration.Capture(effectiveProjectKey, local);
            return PurrConsensusRegistration.Register(editor, build.ToString(), (int)Math.Min(players, 8u), token);
#else
            return Task.FromResult("This build isn't registered for Consensus, which takes PurrNet's editor tools. Install PurrNet, sign in under " +
                                   "Tools > PurrNet > PurrBackend and open the room again, or set Hosting Mode to Player Hosted on the PurrRunner.");
#endif
        }
#else
        void ConsensusStart() { }
        void ConsensusFrame() { }
        void ConsensusStop() { }
#endif
    }
}
