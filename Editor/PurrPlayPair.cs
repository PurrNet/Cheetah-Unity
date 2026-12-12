using System;
using System.IO;
using System.Security.Cryptography;
using PurrNet.Simulation.Unity;

namespace PurrNet.Simulation.Editor
{
    // One random invitation per follower. Keys never travel over the match connection. Authenticate the role,
    // follower's fresh challenge, sequence, IV and ciphertext before decryption, including for control messages.
    internal sealed class PurrPlayPair
    {
        internal enum Kind : byte { Hello, Welcome, Begin, Data, Ready, Failed, Commit, Cancel, Applied }
        const int Header = 4 + 1 + 1 + 16 + 4 + 16;
        const int Tag = 32;
        internal const int Chunk = 672; // With header, padding and MAC fits the smallest match transport (800).
        readonly bool host;
        readonly byte[] encryption, authentication;
        readonly byte[] challenge;
        uint sent, received;
        internal uint Peer;
        internal bool Paired, Ready, Applied;

        internal static byte[] Random(int size)
        {
            using var rng = RandomNumberGenerator.Create();
            var bytes = new byte[size];
            rng.GetBytes(bytes);
            return bytes;
        }

        internal PurrPlayPair(string invitation, bool host)
        {
            this.host = host;
            var key = Convert.FromBase64String(invitation);
            if (key.Length != 32) throw new FormatException("Copy a new invitation from the host.");
            using var derive = new HMACSHA256(key);
            encryption = derive.ComputeHash(new byte[] { 1 });
            authentication = derive.ComputeHash(new byte[] { 2 });
            challenge = Random(16);
        }

        internal byte[] Packet(Kind kind, int round, byte[] payload = null, int at = 0, int length = 0)
        {
            using var aes = Aes.Create();
            aes.Key = encryption;
            using var plain = new MemoryStream();
            using var writer = new BinaryWriter(plain);
            writer.Write(round);
            if (length > 0) writer.Write(payload, at, length);
            using var encrypt = aes.CreateEncryptor();
            var cipher = encrypt.TransformFinalBlock(plain.GetBuffer(), 0, (int)plain.Length);
            var packet = new byte[Header + cipher.Length + Tag];
            using var outer = new BinaryWriter(new MemoryStream(packet));
            outer.Write(PlayLink.Magic);
            outer.Write(host);
            outer.Write((byte)kind);
            outer.Write(challenge);
            outer.Write(++sent);
            outer.Write(aes.IV);
            outer.Write(cipher);
            using var mac = new HMACSHA256(authentication);
            outer.Write(mac.ComputeHash(packet, 0, packet.Length - Tag));
            return packet;
        }

        internal bool Read(byte[] data, int at, int size, out Kind kind, out int round, out byte[] body)
        {
            kind = default;
            round = 0;
            body = null;
            if (size < Header + 16 + Tag || size > 800 || (size - Header - Tag) % 16 != 0
                || data[at + 4] != (host ? 0 : 1) || BitConverter.ToUInt32(data, at + 22) != received + 1) return false;
            using var mac = new HMACSHA256(authentication);
            var tag = mac.ComputeHash(data, at, size - Tag);
            var difference = 0;
            for (var i = 0; i < Tag; i++) difference |= tag[i] ^ data[at + size - Tag + i];
            if (difference != 0) return false;
            kind = (Kind)data[at + 5];
            if (host && received == 0 && kind == Kind.Hello) Buffer.BlockCopy(data, at + 6, challenge, 0, 16);
            for (var i = 0; i < 16; i++) if (challenge[i] != data[at + 6 + i]) return false;
            var iv = new byte[16];
            Buffer.BlockCopy(data, at + Header - 16, iv, 0, 16);
            using var aes = Aes.Create();
            using var decrypt = aes.CreateDecryptor(encryption, iv);
            body = decrypt.TransformFinalBlock(data, at + Header, size - Header - Tag);
            round = BitConverter.ToInt32(body, 0);
            received++;
            return true;
        }
    }
}
