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
    // Lado = onde o CLIENTE fica em relacao ao servidor.
    enum Side : byte { Direita = 0, Esquerda = 1, Cima = 2, Baixo = 3 }

    static class Msg
    {
        public const byte Move = 1, Button = 2, Wheel = 3, Key = 4, Enter = 5, Leave = 6, Ping = 7, ReleaseAll = 8;
        // Audio (cliente -> servidor). Hello: servidor anuncia recursos logo apos o handshake.
        public const byte Hello = 9, AudioFormat = 10, AudioData = 11;
        // Area de transferencia (nos dois sentidos)
        public const byte ClipStart = 12, ClipChunk = 13;
        // Recursos anunciados no Hello (servidor -> cliente e cliente -> servidor)
        public const byte FeatureAudio = 1, FeatureClipboard = 2;

        public static byte[] MakeHello(byte features) { return new byte[] { Hello, features }; }
        public static byte[] MakeAudioFormat(int rate) { return new byte[] { AudioFormat, (byte)rate, (byte)(rate >> 8), (byte)(rate >> 16), (byte)(rate >> 24) }; }
        public static byte[] MakeAudioData(byte[] pcm)
        {
            var m = new byte[pcm.Length + 1];
            m[0] = AudioData;
            Buffer.BlockCopy(pcm, 0, m, 1, pcm.Length);
            return m;
        }
        public static int I32(byte[] b, int o) { return b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24); }

        public static byte[] MakeMove(int dx, int dy) { return new byte[] { Move, (byte)dx, (byte)(dx >> 8), (byte)dy, (byte)(dy >> 8) }; }
        public static byte[] MakeButton(byte btn, bool down) { return new byte[] { Button, btn, (byte)(down ? 1 : 0) }; }
        public static byte[] MakeWheel(int delta, bool horiz) { return new byte[] { Wheel, (byte)delta, (byte)(delta >> 8), (byte)(horiz ? 1 : 0) }; }
        public static byte[] MakeKey(ushort vk, ushort scan, bool up, bool ext)
        {
            return new byte[] { Key, (byte)vk, (byte)(vk >> 8), (byte)scan, (byte)(scan >> 8), (byte)((up ? 1 : 0) | (ext ? 2 : 0)) };
        }
        public static byte[] MakeEnter(Side s, ushort ratio) { return new byte[] { Enter, (byte)s, (byte)ratio, (byte)(ratio >> 8) }; }
        public static byte[] MakeLeave(ushort ratio) { return new byte[] { Leave, (byte)ratio, (byte)(ratio >> 8) }; }
        public static short I16(byte[] b, int o) { return (short)(b[o] | (b[o + 1] << 8)); }
        public static ushort U16(byte[] b, int o) { return (ushort)(b[o] | (b[o + 1] << 8)); }

        public static ushort Ratio(int v, int start, int len)
        {
            if (len <= 1) return 0;
            long r = (long)(v - start) * 65535 / (len - 1);
            return (ushort)Math.Max(0, Math.Min(65535, r));
        }
        public static int FromRatio(ushort r, int start, int len) { return start + (int)((long)r * (len - 1) / 65535); }

        public static Side ParseSide(string s)
        {
            switch ((s ?? "").ToLowerInvariant())
            {
                case "esquerda": return Side.Esquerda;
                case "cima": return Side.Cima;
                case "baixo": return Side.Baixo;
                default: return Side.Direita;
            }
        }
    }
}
