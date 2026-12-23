// The match's numbers on the screen, as PurrNet's StatisticsManager shows a connection's: drop it in the scene and pick
// a corner. Its values are there for a game's own UI too.

using System;
using UnityEngine;

namespace PurrNet.Cheetah.Unity
{
    // What the match counts, a second: from one look at its status to the next
    struct PurrMatchRates
    {
        ulong sent, received;
        uint again, match;
        double lookedAt;

        internal float upload, download, resimulated; // KB, KB and ticks

        internal double Since(double now) => now - lookedAt;

        internal void Look(bool on, in PurrEmbedStatus status, double now)
        {
            var passed = (float)(now - lookedAt);
            // The counts are a match's: the first look at another has none before it to compare with
            var same = on && lookedAt > 0 && status.match == match;
            upload = same ? Rate(sent, status.sentBytes, passed) / 1024f : 0;
            download = same ? Rate(received, status.receivedBytes, passed) / 1024f : 0;
            resimulated = same ? Rate(again, status.againTicks, passed) : 0;
            (sent, received, again, match, lookedAt) = (status.sentBytes, status.receivedBytes, status.againTicks, status.match, now);
        }

        static float Rate(ulong before, ulong now, float seconds) => now > before && seconds > 0 ? (now - before) / seconds : 0;
    }

    /// <summary>Shows the match's ping, bandwidth and resimulated ticks on the screen.</summary>
    [AddComponentMenu("PurrNet Cheetah/Cheetah Statistics")]
    [HelpURL("https://purrnet.dev/docs/cheetah/multiplayer/where-a-match-is-played")]
    public sealed class CheetahStatistics : MonoBehaviour
    {
        public enum Placement { None, TopLeft, TopRight, BottomLeft, BottomRight }

        [Flags]
        public enum Display
        {
            Ping = 1,
            Usage = 2,
            Resimulation = 4,
        }

        [Flags]
        public enum Target
        {
            Editor = 1,
            Build = 2,
        }

        [Range(0.05f, 1f), Tooltip("Seconds between updates.")]
        public float checkInterval = 0.33f;
        [Tooltip("The corner of the screen. With None, nothing is drawn, and the values can still be read from code.")]
        public Placement placement = Placement.TopLeft;
        [Tooltip("Ping: round trip to the host. Usage: data sent and received per second. Resimulation: ticks run again per second after a wrong guess, and times the world had to be sent again because it came out differently here.")]
        public Display displayType = Display.Ping | Display.Usage | Display.Resimulation;
        [Tooltip("Where it is drawn.")]
        public Target displayTarget = Target.Editor | Target.Build;
        public float fontSize = 13f;
        public Color textColor = Color.white;

        /// <summary>Round trip to the host in milliseconds, 0 on the host.</summary>
        public int ping => PurrRunner.current != null ? PurrRunner.current.ping : 0;
        /// <summary>KB sent a second.</summary>
        public float upload => rates.upload;
        /// <summary>KB received a second.</summary>
        public float download => rates.download;
        /// <summary>Predicted ticks run again a second, after one went otherwise than guessed.</summary>
        public float resimulated => rates.resimulated;
        /// <summary>Times in this match the host sent the world again because it came out differently here (a desync).</summary>
        public int desyncs { get; private set; }

        const int Padding = 10;
        PurrMatchRates rates;
        string text = "";
        GUIStyle style;

        void Update()
        {
            var now = Time.realtimeSinceStartupAsDouble;
            if (rates.Since(now) < checkInterval) return;
            var runner = PurrRunner.current;
            var on = runner != null && runner.running && runner.state == PurrSessionState.Connected;
            var status = on ? runner.status : default;
            desyncs = (int)status.resyncs;
            rates.Look(on, status, now);
            text = on ? Text(status) : "";
        }

        string Text(in PurrEmbedStatus status)
        {
            if (placement == Placement.None) return "";
            var lines = "";
            if ((displayType & Display.Ping) != 0) lines += status.server == 1 ? "Ping: host\n" : $"Ping: {ping}ms\n";
            if ((displayType & Display.Usage) != 0) lines += $"Upload: {upload:F2}KB/s\nDownload: {download:F2}KB/s\n";
            if ((displayType & Display.Resimulation) != 0) lines += $"Resimulated: {resimulated:F0} ticks/s\nDesyncs: {desyncs}\n";
            return lines.TrimEnd('\n');
        }

        void OnGUI()
        {
            if (text.Length == 0 || Event.current.type != EventType.Repaint) return;
            if ((displayTarget & (Application.isEditor ? Target.Editor : Target.Build)) == 0) return;
            var right = placement == Placement.TopRight || placement == Placement.BottomRight;
            var bottom = placement == Placement.BottomLeft || placement == Placement.BottomRight;
            style ??= new GUIStyle();
            style.fontSize = Mathf.RoundToInt(fontSize);
            style.normal.textColor = textColor;
            style.alignment = bottom ? right ? TextAnchor.LowerRight : TextAnchor.LowerLeft : right ? TextAnchor.UpperRight : TextAnchor.UpperLeft;
            style.Draw(new Rect(Padding, Padding, Screen.width - Padding * 2, Screen.height - Padding * 2), text, false, false, false, false);
        }
    }
}
