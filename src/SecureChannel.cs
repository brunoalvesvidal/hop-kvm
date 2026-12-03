using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace Ponte
{
    static class Crypto
    {
        public static byte[] PasswordKey(string pw)
        {
            using (var k = new Rfc2898DeriveBytes(pw, Encoding.ASCII.GetBytes("PontePerifericos/v1/salt"), 20000))
                return k.GetBytes(32);
        }
        public static byte[] Hmac(byte[] key, params byte[][] parts)
        {
            var ms = new MemoryStream();
            foreach (var p in parts) ms.Write(p, 0, p.Length);
            using (var h = new HMACSHA256(key)) return h.ComputeHash(ms.ToArray());
        }
        public static byte[] A(string s) { return Encoding.ASCII.GetBytes(s); }
        public static bool Eq(byte[] a, byte[] b, int len)
        {
            if (a.Length < len || b.Length < len) return false;
            int d = 0;
            for (int i = 0; i < len; i++) d |= a[i] ^ b[i];
            return d == 0;
        }
        public static byte[] Random(int n) { var b = new byte[n]; using (var r = new RNGCryptoServiceProvider()) r.GetBytes(b); return b; }
        public static byte[] Sub(byte[] b, int len) { var r = new byte[len]; Buffer.BlockCopy(b, 0, r, 0, len); return r; }
    }

    // AES-256 em modo CTR (cifra de fluxo)
    class Ctr
    {
        readonly ICryptoTransform ecb;
        readonly byte[] counter = new byte[16], ks = new byte[16];
        int pos = 16;
        public Ctr(byte[] key, byte[] iv)
        {
            var aes = new AesManaged();
            aes.Mode = CipherMode.ECB; aes.Padding = PaddingMode.None; aes.Key = key;
            ecb = aes.CreateEncryptor();
            Buffer.BlockCopy(iv, 0, counter, 0, 16);
        }
        public void Apply(byte[] b, int off, int len)
        {
            for (int i = off; i < off + len; i++)
            {
                if (pos == 16)
                {
                    ecb.TransformBlock(counter, 0, 16, ks, 0);
                    pos = 0;
                    for (int j = 15; j >= 0; j--) if (++counter[j] != 0) break;
                }
                b[i] ^= ks[pos++];
            }
        }
    }

    class AuthException : Exception { public AuthException(string m) : base(m) { } }

    class Channel
    {
        readonly TcpClient tcp;
        readonly NetworkStream ns;
        Ctr encOut, decIn;
        byte[] macOutKey, macInKey;
        ulong seqOut, seqIn;
        readonly object wl = new object();
        volatile bool closed;
        public readonly string Peer;
        public readonly BlockingCollection<byte[]> Queue = new BlockingCollection<byte[]>();
        // Fila de baixa prioridade (area de transferencia): so e enviada quando Queue esta vazia
        public readonly ConcurrentQueue<byte[]> Bulk = new ConcurrentQueue<byte[]>();
        // Recursos anunciados pelo outro lado (mensagem Hello)
        public volatile byte PeerFeatures;
        public bool Closed { get { return closed; } }

        Channel(TcpClient t)
        {
            tcp = t;
            ns = t.GetStream();
            Peer = t.Client.RemoteEndPoint.ToString();
        }

        static readonly byte[] Magic = Crypto.A("PNT1");

        public static Channel ServerHandshake(TcpClient t, byte[] pk)
        {
            var c = new Channel(t);
            byte[] nS = Crypto.Random(16);
            var hello = new byte[20];
            Buffer.BlockCopy(Magic, 0, hello, 0, 4); Buffer.BlockCopy(nS, 0, hello, 4, 16);
            c.ns.Write(hello, 0, 20);
            byte[] resp = c.ReadExact(48);
            byte[] nC = new byte[16]; Buffer.BlockCopy(resp, 0, nC, 0, 16);
            byte[] proofC = new byte[32]; Buffer.BlockCopy(resp, 16, proofC, 0, 32);
            if (!Crypto.Eq(proofC, Crypto.Hmac(pk, Crypto.A("cliente"), nS, nC), 32))
                throw new AuthException("senha incorreta do lado do cliente " + c.Peer);
            byte[] proofS = Crypto.Hmac(pk, Crypto.A("servidor"), nS, nC);
            c.ns.Write(proofS, 0, 32);
            c.SetupKeys(pk, nS, nC, true);
            return c;
        }

        public static Channel ClientHandshake(TcpClient t, byte[] pk)
        {
            var c = new Channel(t);
            byte[] hello = c.ReadExact(20);
            if (!Crypto.Eq(hello, Magic, 4)) throw new IOException("servidor nao e uma Ponte de Perifericos");
            byte[] nS = new byte[16]; Buffer.BlockCopy(hello, 4, nS, 0, 16);
            byte[] nC = Crypto.Random(16);
            byte[] proofC = Crypto.Hmac(pk, Crypto.A("cliente"), nS, nC);
            var resp = new byte[48];
            Buffer.BlockCopy(nC, 0, resp, 0, 16); Buffer.BlockCopy(proofC, 0, resp, 16, 32);
            c.ns.Write(resp, 0, 48);
            byte[] proofS;
            try { proofS = c.ReadExact(32); }
            catch (IOException) { throw new AuthException("o servidor recusou a conexao (senha diferente?)"); }
            if (!Crypto.Eq(proofS, Crypto.Hmac(pk, Crypto.A("servidor"), nS, nC), 32))
                throw new AuthException("o servidor nao conhece a senha");
            c.SetupKeys(pk, nS, nC, false);
            return c;
        }

        void SetupKeys(byte[] pk, byte[] nS, byte[] nC, bool isServer)
        {
            byte[] sess = Crypto.Hmac(pk, Crypto.A("sessao"), nS, nC);
            string outDir = isServer ? "s2c" : "c2s", inDir = isServer ? "c2s" : "s2c";
            encOut = new Ctr(Crypto.Hmac(sess, Crypto.A("enc " + outDir)), Crypto.Sub(Crypto.Hmac(sess, Crypto.A("iv " + outDir)), 16));
            decIn = new Ctr(Crypto.Hmac(sess, Crypto.A("enc " + inDir)), Crypto.Sub(Crypto.Hmac(sess, Crypto.A("iv " + inDir)), 16));
            macOutKey = Crypto.Hmac(sess, Crypto.A("mac " + outDir));
            macInKey = Crypto.Hmac(sess, Crypto.A("mac " + inDir));
        }

        byte[] ReadExact(int n)
        {
            var b = new byte[n];
            int got = 0;
            while (got < n)
            {
                int r = ns.Read(b, got, n - got);
                if (r <= 0) throw new IOException("conexao encerrada");
                got += r;
            }
            return b;
        }

        public void Send(byte[] msg) { Send(new List<byte[]> { msg }); }

        public void Send(List<byte[]> msgs)
        {
            lock (wl)
            {
                var ms = new MemoryStream();
                foreach (var p in msgs)
                {
                    var ct = (byte[])p.Clone();
                    encOut.Apply(ct, 0, ct.Length);
                    var hdr = new byte[] { (byte)ct.Length, (byte)(ct.Length >> 8) };
                    var mac = Crypto.Hmac(macOutKey, BitConverter.GetBytes(seqOut++), hdr, ct);
                    ms.Write(hdr, 0, 2); ms.Write(ct, 0, ct.Length); ms.Write(mac, 0, 16);
                }
                var buf = ms.ToArray();
                ns.Write(buf, 0, buf.Length);
            }
        }

        public byte[] Receive()
        {
            var hdr = ReadExact(2);
            int len = hdr[0] | (hdr[1] << 8);
            if (len == 0 || len > 16384) throw new IOException("quadro invalido");
            var ct = ReadExact(len);
            var tag = ReadExact(16);
            var mac = Crypto.Hmac(macInKey, BitConverter.GetBytes(seqIn++), hdr, ct);
            if (!Crypto.Eq(mac, tag, 16)) throw new IOException("autenticacao da mensagem falhou");
            decIn.Apply(ct, 0, len);
            return ct;
        }

        public void Close()
        {
            closed = true;
            try { tcp.Close(); } catch { }
            try { Queue.Add(new byte[] { Msg.Ping }); } catch { }
        }
    }
}
