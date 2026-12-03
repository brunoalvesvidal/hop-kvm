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
    class Config
    {
        public Dictionary<string, string> V = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public string FilePath;

        public static Config Load(string defaultPath, string[] args)
        {
            var c = new Config();
            var argv = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var a in args)
            {
                int i = a.IndexOf('=');
                if (i > 0) argv[a.Substring(0, i).Trim().TrimStart('-', '/')] = a.Substring(i + 1).Trim();
            }
            string ini;
            c.FilePath = argv.TryGetValue("ini", out ini) ? ini : defaultPath;
            if (File.Exists(c.FilePath))
            {
                foreach (var raw in File.ReadAllLines(c.FilePath, Encoding.UTF8))
                {
                    var line = raw.Trim();
                    if (line.Length == 0 || line[0] == '#' || line[0] == ';') continue;
                    int i = line.IndexOf('=');
                    if (i > 0) c.V[line.Substring(0, i).Trim()] = line.Substring(i + 1).Trim();
                }
            }
            foreach (var kv in argv) c.V[kv.Key] = kv.Value;
            return c;
        }

        public string Get(string k, string d) { string v; return V.TryGetValue(k, out v) && v.Length > 0 ? v : d; }
        public int GetInt(string k, int d) { int r; return int.TryParse(Get(k, ""), out r) ? r : d; }
        public bool GetBool(string k) { var v = Get(k, "0").ToLowerInvariant(); return v == "1" || v == "sim" || v == "true"; }

        public void Save()
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Ponte de Perifericos - configuracao");
            sb.AppendLine("# modo: servidor (PC com mouse e teclado) ou cliente (o outro computador)");
            sb.AppendLine("modo=" + Get("modo", ""));
            sb.AppendLine("# senha: tem que ser IGUAL nos dois computadores");
            sb.AppendLine("senha=" + Get("senha", ""));
            sb.AppendLine("# lado (so no servidor): onde o outro computador fica em relacao a este: direita, esquerda, cima, baixo");
            sb.AppendLine("lado=" + Get("lado", "direita"));
            sb.AppendLine("# host (so no cliente): IP do servidor. Vazio = encontrar automaticamente na rede");
            sb.AppendLine("host=" + Get("host", ""));
            sb.AppendLine("porta=" + Get("porta", "24800"));
            sb.AppendLine("# audio: 1 = levar o som do cliente para o fone do PC, 0 = desligado");
            sb.AppendLine("audio=" + Get("audio", "1"));
            sb.AppendLine("# area_transferencia: 1 = Ctrl+C num computador, Ctrl+V no outro (texto e imagens)");
            sb.AppendLine("area_transferencia=" + Get("area_transferencia", "1"));
            sb.AppendLine("# silenciar_local (so no cliente): 1 = deixa os alto-falantes do cliente no mudo enquanto envia o som");
            sb.AppendLine("silenciar_local=" + Get("silenciar_local", "1"));
            File.WriteAllText(FilePath, sb.ToString(), new UTF8Encoding(false));
        }
    }

    static class Log
    {
        static readonly object L = new object();
        static string path;
        public static string PathName { get { return path; } }
        public static void Init(string p)
        {
            path = p;
            try { if (File.Exists(p) && new FileInfo(p).Length > 5 * 1024 * 1024) File.Delete(p); } catch { }
        }
        public static void W(string fmt, params object[] a)
        {
            string s = DateTime.Now.ToString("HH:mm:ss.fff") + " " + (a.Length > 0 ? string.Format(fmt, a) : fmt);
            lock (L) { try { File.AppendAllText(path, s + "\r\n"); } catch { } }
        }
    }
}
