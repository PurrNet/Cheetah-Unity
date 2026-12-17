#if UNITY_EDITOR || UNITY_STANDALONE || UNITY_ANDROID || UNITY_IOS
// The Cheetah player and the PurrLay service ship independently. The
// loopback UDP test compiles both copies and checks their wire compatibility.
#nullable disable
using System;
using System.IO;
using System.Net.Security;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;

namespace PurrNet.Cheetah.Unity
{
    // One writer, one reader. A LiteNetLib receive event borrows its buffer
    // and may be running on the only thread that can acknowledge the sender.
    // Copy bounded ciphertext and leave TLS and user code on the worker.
    internal sealed class ConsensusUdpStream : Stream
    {
        const int Capacity = 512 * 1024;
        readonly object gate = new object();
        readonly SemaphoreSlim ready = new SemaphoreSlim(0, 1);
        readonly Action<ArraySegment<byte>> send;
        readonly Action disconnect;
        byte[] ring = new byte[4096];
        int head, length;
        bool waiting;
        volatile bool closed;

        internal ConsensusUdpStream(Action<ArraySegment<byte>> send, Action disconnect)
        {
            this.send = send;
            this.disconnect = disconnect;
        }

        internal bool Input(ReadOnlySpan<byte> bytes)
        {
            lock (gate)
            {
                if (closed || bytes.Length == 0 || bytes.Length > 1000 || bytes.Length > Capacity - length)
                    return false;
                if (length + bytes.Length > ring.Length)
                {
                    var grown = new byte[ring.Length * 2];
                    CopyOut(grown.AsSpan(0, length));
                    ring = grown;
                    head = 0;
                }
                int tail = (head + length) & (ring.Length - 1);
                int first = Math.Min(bytes.Length, ring.Length - tail);
                bytes.Slice(0, first).CopyTo(ring.AsSpan(tail));
                bytes.Slice(first).CopyTo(ring);
                length += bytes.Length;
                Wake();
                return true;
            }
        }

        void Wake()
        {
            if (!waiting) return;
            waiting = false;
            ready.Release();
        }

        void CopyOut(Span<byte> dest)
        {
            int first = Math.Min(dest.Length, ring.Length - head);
            ring.AsSpan(head, first).CopyTo(dest);
            ring.AsSpan(0, dest.Length - first).CopyTo(dest.Slice(first));
        }

        public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken token)
        {
            while (true)
            {
                Task pending;
                lock (gate)
                {
                    token.ThrowIfCancellationRequested();
                    if (closed) return 0;
                    if (length > 0)
                    {
                        int n = Math.Min(count, length);
                        CopyOut(buffer.AsSpan(offset, n));
                        head = (head + n) & (ring.Length - 1);
                        length -= n;
                        return n;
                    }
                    waiting = true;
                    pending = ready.WaitAsync(token);
                }
                await pending.ConfigureAwait(false);
            }
        }

        public override int Read(byte[] buffer, int offset, int count) =>
            ReadAsync(buffer, offset, count, CancellationToken.None).GetAwaiter().GetResult();

        public override void Write(byte[] buffer, int offset, int count)
        {
            // Fit below LiteNetLib's smallest MTU. TLS records can span
            // several reliable messages, including during authentication.
            while (count > 0)
            {
                if (closed) throw new IOException("The relay disconnected.");
                int n = Math.Min(count, 1000);
                send(new ArraySegment<byte>(buffer, offset, n));
                offset += n;
                count -= n;
            }
        }

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Write(buffer, offset, count);
            return Task.CompletedTask;
        }

        protected override void Dispose(bool disposing)
        {
            lock (gate)
            {
                if (closed) return;
                closed = true;
                Wake();
            }
            disconnect();
            base.Dispose(disposing);
        }

        public override bool CanRead => true;
        public override bool CanWrite => true;
        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }

    // Only the .NET message API is shared with WebSockets. On the wire each
    // TLS-protected binary frame starts with a little-endian uint16 length.
    // Zero closes one direction. No fragmented, empty or text messages.
    internal sealed class ConsensusUdpSocket : WebSocket
    {
        const int MaxPacket = 6144;
        readonly ConsensusUdpStream wire;
        readonly SslStream tls;
        readonly byte[] header = new byte[2], output = new byte[MaxPacket + 2];
        volatile bool receivedClose, sentClose;
        int disposed;

        internal ConsensusUdpSocket(ConsensusUdpStream wire, SslStream tls)
        {
            this.wire = wire;
            this.tls = tls;
        }

        public override WebSocketState State =>
            Volatile.Read(ref disposed) != 0 ? WebSocketState.Closed :
            receivedClose ? (sentClose ? WebSocketState.Closed : WebSocketState.CloseReceived) :
            sentClose ? WebSocketState.CloseSent : WebSocketState.Open;

        public override WebSocketCloseStatus? CloseStatus =>
            receivedClose ? WebSocketCloseStatus.NormalClosure : (WebSocketCloseStatus?)null;
        public override string CloseStatusDescription => null;
        public override string SubProtocol => null;

        public override Task SendAsync(ArraySegment<byte> data, WebSocketMessageType type, bool end, CancellationToken token)
        {
            if (sentClose || type != WebSocketMessageType.Binary || !end || data.Count < 1 || data.Count > MaxPacket)
                throw new InvalidDataException("Expected one binary consensus frame.");
            output[0] = (byte)data.Count;
            output[1] = (byte)(data.Count >> 8);
            Buffer.BlockCopy(data.Array, data.Offset, output, 2, data.Count);
            return tls.WriteAsync(output, 0, data.Count + 2, token);
        }

        async Task ReadFull(byte[] data, int offset, int remaining, CancellationToken token)
        {
            while (remaining > 0)
            {
                int n = await tls.ReadAsync(data, offset, remaining, token).ConfigureAwait(false);
                if (n == 0) throw new EndOfStreamException("The consensus relay disconnected.");
                offset += n;
                remaining -= n;
            }
        }

        public override async Task<WebSocketReceiveResult> ReceiveAsync(ArraySegment<byte> data, CancellationToken token)
        {
            if (receivedClose) throw new EndOfStreamException();
            await ReadFull(header, 0, 2, token).ConfigureAwait(false);
            int size = header[0] | (header[1] << 8);
            if (size == 0)
            {
                receivedClose = true;
                return new WebSocketReceiveResult(0, WebSocketMessageType.Close, true, CloseStatus, null);
            }
            if (size > MaxPacket || size > data.Count) throw new InvalidDataException("Oversized consensus frame.");
            await ReadFull(data.Array, data.Offset, size, token).ConfigureAwait(false);
            return new WebSocketReceiveResult(size, WebSocketMessageType.Binary, true);
        }

        public override Task CloseOutputAsync(WebSocketCloseStatus status, string reason, CancellationToken token)
        {
            if (sentClose) return Task.CompletedTask;
            sentClose = true;
            output[0] = output[1] = 0;
            return tls.WriteAsync(output, 0, 2, token);
        }

        public override async Task CloseAsync(WebSocketCloseStatus status, string reason, CancellationToken token)
        {
            await CloseOutputAsync(status, reason, token).ConfigureAwait(false);
            if (!receivedClose)
            {
                var scratch = new ArraySegment<byte>(new byte[MaxPacket]);
                while (!receivedClose) await ReceiveAsync(scratch, token).ConfigureAwait(false);
            }
        }

        public override void Abort() => Dispose();
        public override void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            try { wire.Dispose(); }
            finally { tls.Dispose(); }
        }
    }
}
#endif
