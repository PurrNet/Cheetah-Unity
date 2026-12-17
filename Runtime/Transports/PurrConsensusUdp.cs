#if UNITY_EDITOR || UNITY_STANDALONE || UNITY_ANDROID || UNITY_IOS
using System;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using LiteNetLib;

namespace PurrNet.Cheetah.Unity
{
    // Use the existing PurrLay V2 reliable channel. Only the authenticated
    // HTTPS grant names this process's certificate. A UDP peer never gets
    // the ticket, proof or any game bytes until authentication succeeds.
    internal static class PurrConsensusUdp
    {
        static byte[] DecodePin(string pin)
        {
            if (pin == null || pin.Length != 64) throw new AuthenticationException("Missing UDP certificate pin.");
            var bytes = new byte[32];
            for (int i = 0; i < pin.Length; ++i)
            {
                char c = pin[i];
                int n = c >= '0' && c <= '9' ? c - '0' : c >= 'a' && c <= 'f' ? c - 'a' + 10 : -1;
                if (n < 0) throw new AuthenticationException("Invalid UDP certificate pin.");
                bytes[i / 2] = (byte)((bytes[i / 2] << 4) | n);
            }
            return bytes;
        }

        static async Task<IPAddress> Address(string host, CancellationToken cancel)
        {
            if (!IPAddress.TryParse(host, out var address))
            {
                var dns = Dns.GetHostAddressesAsync(host);
                var cancelled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                using (cancel.Register(() => cancelled.TrySetResult(true)))
                {
                    if (await Task.WhenAny(dns, cancelled.Task).ConfigureAwait(false) != dns)
                        throw new OperationCanceledException(cancel);
                }
                address = Array.Find(await dns.ConfigureAwait(false), ip => ip.AddressFamily == AddressFamily.InterNetwork);
            }
            if (address?.AddressFamily != AddressFamily.InterNetwork) throw new IOException("PurrLay UDP requires IPv4.");
            return address;
        }

        internal static async Task<WebSocket> ConnectAsync(string host, int port, string pin, CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            var expected = DecodePin(pin);
            var target = new IPEndPoint(await Address(host, cancel).ConfigureAwait(false), port);
            var listener = new EventBasedLiteNetListener();
            // The socket lives on the worker. Never subscribe to Unity's
            // application callbacks from the networking thread.
            var manager = new LiteNetManager(listener
#if UNITY_2018_3_OR_NEWER
                , useSocketFix: false
#endif
            )
            {
                AutoRecycle = true, UnsyncedEvents = true, IPv6Enabled = false,
                UpdateTime = 5, ReliableRepairs = true, MaxConnectAttempts = 4,
                ReconnectDelay = 300, DisconnectTimeout = 10000,
            };
            var connected = new TaskCompletionSource<LiteNetPeer>(TaskCreationOptions.RunContinuationsAsynchronously);
            LiteNetPeer peer = null;
            bool first = true;
            void Send(ArraySegment<byte> data)
            {
                if (peer.ConnectionState != LiteNetLib.ConnectionState.Connected ||
                    peer.GetPacketsCountInReliableQueue(true) >= 1024)
                    throw new IOException("The PurrLay UDP connection stalled.");
                if (first)
                {
                    first = false;
                    var hello = new byte[data.Count + 2];
                    hello[0] = 0xc3;
                    hello[1] = 3;
                    Buffer.BlockCopy(data.Array, data.Offset, hello, 2, data.Count);
                    peer.Send(hello, DeliveryMethod.ReliableOrdered);
                }
                else peer.Send(data.Array, data.Offset, data.Count, DeliveryMethod.ReliableOrdered);
                manager.TriggerUpdate();
            }

            // Stop joins LiteNetLib's threads. Do not call it synchronously
            // inside a disconnect or receive callback on either thread.
            var wire = new ConsensusUdpStream(Send, () => ThreadPool.QueueUserWorkItem(_ => manager.Stop()));
            listener.ConnectionRequestEvent += request => request.RejectForce();
            listener.PeerConnectedEvent += remote => connected.TrySetResult(remote);
            listener.PeerDisconnectedEvent += (_, _) =>
            {
                connected.TrySetException(new IOException("The PurrLay UDP peer disconnected."));
                wire.Dispose();
            };
            listener.NetworkReceiveEvent += (_, reader, method) =>
            {
                if (method != DeliveryMethod.ReliableOrdered || !wire.Input(reader.GetRemainingBytesSegment().AsSpan()))
                    wire.Dispose();
            };
            var tls = new SslStream(wire, false, (_, cert, _, _) =>
            {
                if (cert == null) return false;
                using var sha = SHA256.Create();
                byte[] digest = sha.ComputeHash(cert.GetRawCertData());
                int diff = 0;
                for (int i = 0; i < expected.Length; ++i) diff |= digest[i] ^ expected[i];
                return diff == 0;
            });
            try
            {
                cancel.ThrowIfCancellationRequested();
                if (!manager.Start() || manager.Connect(target, "PurrNet") == null)
                    throw new IOException("Could not start PurrLay UDP.");
                using (cancel.Register(() => { connected.TrySetCanceled(); wire.Dispose(); }))
                {
                    peer = await connected.Task.ConfigureAwait(false);
                    await tls.AuthenticateAsClientAsync("purrlay-udp", null, SslProtocols.Tls12, false).ConfigureAwait(false);
                    cancel.ThrowIfCancellationRequested();
                }
                return new ConsensusUdpSocket(wire, tls);
            }
            catch
            {
                wire.Dispose();
                tls.Dispose();
                throw;
            }
        }
    }
}
#endif
