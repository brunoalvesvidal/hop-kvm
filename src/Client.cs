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
    class Client
    {
        readonly int port;
        readonly string host;
        readonly bool simulate;
        readonly byte[] pk;
        readonly Config cfg;

        // audio: enviado so quando ligado aqui E o servidor pediu (mensagem Hello)
        volatile bool audioOn, serverWantsAudio, muteSpeakers;
        bool mutedByUs;
        IAudioSource audioSource;
        readonly object audioLock = new object();
        ClipboardSync clip;
        int clipVersion;
        bool clipTestSent;

        volatile bool active;
        volatile Channel chan;
        Side side;
        int posX, posY;
        DateTime lastMove = DateTime.MinValue;
        readonly Dictionary<ushort, byte[]> keysDown = new Dictionary<ushort, byte[]>();
        readonly HashSet<byte> buttonsDown = new HashSet<byte>();
        readonly object stateLock = new object();

        Control inv;
        NotifyIcon tray;
        ToolStripMenuItem statusItem;
        UdpClient discovery;

        public Client(Config c)
        {
            port = c.GetInt("porta", 24800);
            host = c.Get("host", "");
            simulate = c.GetBool("simular");
            pk = Crypto.PasswordKey(c.Get("senha", ""));
            cfg = c;
            audioOn = c.Get("audio", "1") != "0";
            muteSpeakers = c.Get("silenciar_local", "1") != "0";
        }

        public void Run()
        {
            inv = new Control();
            inv.CreateControl();
            var unused = inv.Handle;
            var menu = new ContextMenuStrip();
            statusItem = new ToolStripMenuItem("Procurando o PC...") { Enabled = false };
            menu.Items.Add(new ToolStripMenuItem("Ponte de Perifericos - cliente") { Enabled = false });
            menu.Items.Add(statusItem);
            menu.Items.Add(new ToolStripSeparator());
            clip = new ClipboardSync(inv, cfg.Get("area_transferencia", "1") != "0", simulate, cfg.GetInt("area_max_mb", 20),
                delegate { var c = chan; return c != null && (c.PeerFeatures & Msg.FeatureClipboard) != 0; }, SendClip);
            var clipItem = new ToolStripMenuItem("Compartilhar a area de transferencia (Ctrl+C / Ctrl+V)") { CheckOnClick = true, Checked = clip.Enabled };
            clipItem.CheckedChanged += delegate
            {
                clip.Enabled = clipItem.Checked;
                Log.W("Area de transferencia: {0}", clip.Enabled ? "ligada" : "desligada");
                cfg.V["area_transferencia"] = clip.Enabled ? "1" : "0";
                try { cfg.Save(); } catch { }
            };
            menu.Items.Add(clipItem);
            var audioItem = new ToolStripMenuItem("Enviar o som para o PC") { CheckOnClick = true, Checked = audioOn };
            audioItem.CheckedChanged += delegate
            {
                audioOn = audioItem.Checked;
                Log.W("Envio de som: {0}", audioOn ? "ligado" : "desligado");
                cfg.V["audio"] = audioOn ? "1" : "0";
                try { cfg.Save(); } catch (Exception e) { Log.W("Nao consegui salvar ponte.ini: {0}", e.Message); }
                UpdateAudio();
            };
            menu.Items.Add(audioItem);
            var muteItem = new ToolStripMenuItem("Silenciar os alto-falantes deste computador enquanto envia") { CheckOnClick = true, Checked = muteSpeakers };
            muteItem.CheckedChanged += delegate
            {
                muteSpeakers = muteItem.Checked;
                cfg.V["silenciar_local"] = muteSpeakers ? "1" : "0";
                try { cfg.Save(); } catch { }
                lock (audioLock) { if (audioSource != null) ApplyLocalMute(muteSpeakers); }
            };
            menu.Items.Add(muteItem);
            menu.Items.Add("Abrir log", null, delegate { try { Process.Start("notepad.exe", "\"" + Log.PathName + "\""); } catch { } });
            menu.Items.Add("Sair", null, delegate { tray.Visible = false; ReleaseAll(); lock (audioLock) ApplyLocalMute(false); Environment.Exit(0); });
            tray = new NotifyIcon { Icon = Tray.Gray, Visible = true, ContextMenuStrip = menu, Text = "Ponte de Perifericos" };
            if (File.Exists(MuteMarker))
            {
                try { CoreAudio.SetMute(false); File.Delete(MuteMarker); Log.W("Audio: desfeito o mudo deixado por uma execucao anterior"); }
                catch (Exception e) { Log.W("Audio: nao consegui desfazer o mudo anterior: {0}", e.Message); }
            }
            new Thread(ConnectLoop) { IsBackground = true, Name = "connect" }.Start();
            Application.Run();
        }

        void Status(string s, Icon ic)
        {
            Log.W("Status: {0}", s);
            try { inv.BeginInvoke(new Action(delegate { statusItem.Text = s; tray.Text = Tray.Trunc("Ponte de Perifericos: " + s); tray.Icon = ic; })); } catch { }
        }

        void ConnectLoop()
        {
            while (true)
            {
                int wait = 2000;
                TcpClient t = null;
                Channel ch = null;
                try
                {
                    IPEndPoint ep = host.Length > 0 ? new IPEndPoint(Resolve(host), port) : Discover();
                    if (ep == null) continue;
                    t = new TcpClient();
                    var ar = t.BeginConnect(ep.Address, ep.Port, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(3000)) throw new IOException("tempo esgotado conectando a " + ep);
                    t.EndConnect(ar);
                    t.NoDelay = true;
                    t.ReceiveTimeout = 5000;
                    t.SendTimeout = 5000;
                    ch = Channel.ClientHandshake(t, pk);
                    chan = ch;
                    clip.Reset();
                    ch.Send(Msg.MakeHello(Msg.FeatureClipboard));
                    Status("Conectado ao PC " + ch.Peer, Tray.Green);
                    var c2 = ch;
                    new Thread(() => PingLoop(c2)) { IsBackground = true }.Start();
                    while (true) Handle(ch.Receive());
                }
                catch (AuthException e) { Status("Senha incorreta: " + e.Message, Tray.Red); wait = 5000; }
                catch (Exception e) { Log.W("Conexao: {0}", e.Message); }
                finally
                {
                    if (ch != null) { ch.Close(); chan = null; Status("Conexao perdida, procurando o PC...", Tray.Gray); }
                    else if (t != null) { try { t.Close(); } catch { } }
                    active = false;
                    ReleaseAll();
                    serverWantsAudio = false;
                    UpdateAudio();
                }
                Thread.Sleep(wait);
            }
        }

        static IPAddress Resolve(string h)
        {
            IPAddress a;
            if (IPAddress.TryParse(h, out a)) return a;
            foreach (var x in Dns.GetHostAddresses(h)) if (x.AddressFamily == AddressFamily.InterNetwork) return x;
            throw new IOException("nao achei o host " + h);
        }

        IPEndPoint Discover()
        {
            if (discovery == null)
            {
                discovery = new UdpClient();
                discovery.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                discovery.Client.Bind(new IPEndPoint(IPAddress.Any, port));
                discovery.Client.ReceiveTimeout = 3000;
                Log.W("Procurando o servidor na rede (UDP {0})...", port);
            }
            var from = new IPEndPoint(IPAddress.Any, 0);
            byte[] d;
            try { d = discovery.Receive(ref from); }
            catch (SocketException) { return null; }
            var s = Encoding.ASCII.GetString(d).Split(' ');
            int p;
            if (s.Length == 2 && s[0] == "PONTE1" && int.TryParse(s[1], out p))
            {
                Log.W("Servidor encontrado em {0}:{1}", from.Address, p);
                return new IPEndPoint(from.Address, p);
            }
            return null;
        }

        void PingLoop(Channel ch)
        {
            try { while (!ch.Closed) { ch.Send(new byte[] { Msg.Ping }); Thread.Sleep(1000); } }
            catch { ch.Close(); }
        }

        // ---------- audio
        void UpdateAudio()
        {
            lock (audioLock)
            {
                var ch = chan;
                bool want = audioOn && serverWantsAudio && ch != null;
                if (want && audioSource == null)
                {
                    audioSource = cfg.Get("audio_fonte", "") == "tom" ? (IAudioSource)new ToneSource() : new LoopbackCapture();
                    audioSource.Start(delegate (int rate) { SendAudio(ch, Msg.MakeAudioFormat(rate)); },
                                      delegate (byte[] pcm) { SendAudio(ch, Msg.MakeAudioData(pcm)); });
                    Log.W("Audio: enviando o som para o PC");
                    if (muteSpeakers) ApplyLocalMute(true);
                }
                else if (!want && audioSource != null)
                {
                    audioSource.Stop();
                    audioSource = null;
                    Log.W("Audio: envio parado");
                    ApplyLocalMute(false);
                }
            }
        }

        // Silencia os alto-falantes locais (a captura por loopback continua recebendo o som).
        // So desfaz o mudo que este programa colocou.
        // Um arquivo-marca registra que o mudo foi colocado por este programa: se ele for fechado a forca,
        // a proxima execucao desfaz o mudo.
        static string MuteMarker { get { return Path.Combine(Path.GetDirectoryName(Path.GetFullPath(Log.PathName)), "ponte.mudo"); } }

        void ApplyLocalMute(bool mute)
        {
            try
            {
                if (mute && !mutedByUs && !CoreAudio.GetMute())
                {
                    File.WriteAllText(MuteMarker, "mudo colocado pela Ponte de Perifericos");
                    CoreAudio.SetMute(true); mutedByUs = true; Log.W("Audio: alto-falantes locais silenciados");
                }
                else if (!mute && mutedByUs)
                {
                    CoreAudio.SetMute(false); mutedByUs = false; Log.W("Audio: alto-falantes locais reativados");
                    try { File.Delete(MuteMarker); } catch { }
                }
            }
            catch (Exception e) { Log.W("Audio: nao consegui mudar o mudo: {0}", e.Message); }
        }

        // Envia a area de transferencia em segundo plano; uma copia nova cancela a anterior
        void SendClip(List<byte[]> msgs)
        {
            var ch = chan;
            if (ch == null) return;
            int v = Interlocked.Increment(ref clipVersion);
            new Thread(delegate ()
            {
                try { foreach (var m in msgs) { if (v != clipVersion || ch.Closed) return; ch.Send(m); } }
                catch { ch.Close(); }
            }) { IsBackground = true, Name = "clip-envio" }.Start();
        }

        static void SendAudio(Channel ch, byte[] m)
        {
            if (ch.Closed) return;
            try { ch.Send(m); } catch { ch.Close(); }
        }

        // ---------- tratamento das mensagens
        void Handle(byte[] m)
        {
            lock (stateLock)
            {
                switch (m[0])
                {
                    case Msg.Enter: OnEnter((Side)m[1], Msg.U16(m, 2)); break;
                    case Msg.Move: if (active) OnMove(Msg.I16(m, 1), Msg.I16(m, 3)); break;
                    case Msg.Button: if (active) Button(m[1], m[2] != 0); break;
                    case Msg.Wheel: if (active) Wheel(Msg.I16(m, 1), m[3] != 0); break;
                    case Msg.Key: if (active) Key(Msg.U16(m, 1), Msg.U16(m, 3), m[5]); break;
                    case Msg.ReleaseAll: active = false; ReleaseAll(); break;
                    case Msg.Hello:
                        {
                            var ch = chan;
                            if (ch != null) ch.PeerFeatures = m[1];
                            serverWantsAudio = (m[1] & Msg.FeatureAudio) != 0;
                            UpdateAudio();
                            string t = cfg.Get("clip_teste", "");   // usado pelos testes automatizados
                            if (t.Length > 0 && !clipTestSent && (m[1] & Msg.FeatureClipboard) != 0) { clipTestSent = true; clip.SendData(ClipboardSync.KindText, Encoding.UTF8.GetBytes(t)); }
                            break;
                        }
                    case Msg.ClipStart:
                    case Msg.ClipChunk: clip.OnMessage(m); break;
                }
            }
        }

        void OnEnter(Side s, ushort ratio)
        {
            side = s;
            var vs = Native.VirtualScreen();
            switch (s)
            {
                case Side.Direita: posX = vs.Left + 2; posY = Msg.FromRatio(ratio, vs.Top, vs.Height); break;
                case Side.Esquerda: posX = vs.Right - 3; posY = Msg.FromRatio(ratio, vs.Top, vs.Height); break;
                case Side.Cima: posX = Msg.FromRatio(ratio, vs.Left, vs.Width); posY = vs.Bottom - 3; break;
                default: posX = Msg.FromRatio(ratio, vs.Left, vs.Width); posY = vs.Top + 2; break;
            }
            active = true;
            Log.W("ENTER lado={0} ratio={1} pos=({2},{3})", s, ratio, posX, posY);
            MoveAbs(posX, posY);
            Status("Em uso pelo mouse do PC", Tray.Blue);
        }

        void OnMove(int dx, int dy)
        {
            var vs = Native.VirtualScreen();
            if (!simulate && (DateTime.UtcNow - lastMove).TotalMilliseconds > 150)
            {
                Native.POINT p;
                if (Native.GetCursorPos(out p)) { posX = p.X; posY = p.Y; }
            }
            int tx = posX + dx, ty = posY + dy;
            bool leave = false;
            switch (side)
            {
                case Side.Direita: leave = tx < vs.Left; break;
                case Side.Esquerda: leave = tx > vs.Right - 1; break;
                case Side.Cima: leave = ty > vs.Bottom - 1; break;
                default: leave = ty < vs.Top; break;
            }
            if (leave && buttonsDown.Count == 0)
            {
                ushort r = (side == Side.Direita || side == Side.Esquerda) ? Msg.Ratio(posY, vs.Top, vs.Height) : Msg.Ratio(posX, vs.Left, vs.Width);
                active = false;
                Log.W("LEAVE ratio={0} pos=({1},{2})", r, posX, posY);
                var ch = chan;
                if (ch != null) { try { ch.Send(Msg.MakeLeave(r)); } catch { } }
                Status("Conectado (mouse no PC)", Tray.Green);
                return;
            }
            posX = Math.Max(vs.Left, Math.Min(vs.Right - 1, tx));
            posY = Math.Max(vs.Top, Math.Min(vs.Bottom - 1, ty));
            if (simulate) Log.W("MOVE d=({0},{1}) pos=({2},{3})", dx, dy, posX, posY);
            MoveAbs(posX, posY);
            lastMove = DateTime.UtcNow;
        }

        // ---------- injecao de entrada
        void SendOne(Native.INPUT i)
        {
            if (simulate) return;
            if (Native.SendInput(1, new[] { i }, Marshal.SizeOf(typeof(Native.INPUT))) == 0)
                Log.W("SendInput falhou (erro {0}) - janela de administrador em foco?", Marshal.GetLastWin32Error());
        }

        static Native.INPUT MouseInput(int dx, int dy, uint data, uint flags)
        {
            var i = new Native.INPUT { type = 0 };
            i.u.mi.dx = dx; i.u.mi.dy = dy; i.u.mi.mouseData = data; i.u.mi.dwFlags = flags;
            return i;
        }

        void MoveAbs(int x, int y)
        {
            var vs = Native.VirtualScreen();
            int nx = (int)((long)(x - vs.Left) * 65535 / Math.Max(1, vs.Width - 1));
            int ny = (int)((long)(y - vs.Top) * 65535 / Math.Max(1, vs.Height - 1));
            SendOne(MouseInput(nx, ny, 0, 0x0001 | 0x8000 | 0x4000)); // MOVE | ABSOLUTE | VIRTUALDESK
        }

        void Button(byte b, bool down)
        {
            if (simulate) Log.W("BUTTON {0} {1}", b, down ? "down" : "up");
            if (down) buttonsDown.Add(b); else buttonsDown.Remove(b);
            uint flags; uint data = 0;
            switch (b)
            {
                case 0: flags = down ? 0x0002u : 0x0004u; break;
                case 1: flags = down ? 0x0008u : 0x0010u; break;
                case 2: flags = down ? 0x0020u : 0x0040u; break;
                default: flags = down ? 0x0080u : 0x0100u; data = b == 3 ? 1u : 2u; break;
            }
            SendOne(MouseInput(0, 0, data, flags));
        }

        void Wheel(int delta, bool horiz)
        {
            if (simulate) Log.W("WHEEL {0} {1}", delta, horiz ? "h" : "v");
            SendOne(MouseInput(0, 0, unchecked((uint)delta), horiz ? 0x1000u : 0x0800u));
        }

        void Key(ushort vk, ushort scan, byte fl)
        {
            bool up = (fl & 1) != 0, ext = (fl & 2) != 0;
            if (simulate) Log.W("KEY vk=0x{0:X2} scan=0x{1:X2} {2}{3}", vk, scan, up ? "up" : "down", ext ? " ext" : "");
            if (up) keysDown.Remove(vk); else keysDown[vk] = new byte[] { (byte)scan, (byte)(scan >> 8), (byte)(ext ? 1 : 0) };
            InjectKey(vk, scan, up, ext);
        }

        void InjectKey(ushort vk, ushort scan, bool up, bool ext)
        {
            var i = new Native.INPUT { type = 1 };
            uint f = 0;
            if (up) f |= 0x0002;
            if (ext) f |= 0x0001;
            // Teclas de midia/navegador vao por codigo virtual; o resto por scancode (tecla fisica)
            bool useScan = scan != 0 && !(vk >= 0xA6 && vk <= 0xB7);
            if (useScan) f |= 0x0008;
            i.u.ki.wVk = useScan ? (ushort)0 : vk;
            i.u.ki.wScan = scan;
            i.u.ki.dwFlags = f;
            SendOne(i);
        }

        void ReleaseAll()
        {
            lock (stateLock)
            {
                if (simulate && (keysDown.Count > 0 || buttonsDown.Count > 0))
                    Log.W("RELEASEALL teclas={0} botoes={1}", keysDown.Count, buttonsDown.Count);
                foreach (var kv in keysDown)
                    InjectKey(kv.Key, (ushort)(kv.Value[0] | (kv.Value[1] << 8)), true, kv.Value[2] != 0);
                keysDown.Clear();
                foreach (var b in new List<byte>(buttonsDown)) Button(b, false);
                buttonsDown.Clear();
            }
        }
    }
}
