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
    class Server
    {
        readonly Side side;
        readonly int port;
        readonly bool acceptInjected;
        readonly byte[] pk;
        readonly Config cfg;
        volatile bool audioOn;
        readonly AudioPlayer player = new AudioPlayer();
        ClipboardSync clip;

        volatile bool remote;
        volatile Channel chan;
        ushort enterRatio;
        DateTime lastReturn = DateTime.MinValue;
        readonly HashSet<ushort> keysDown = new HashSet<ushort>();

        Native.LowLevelProc mouseProc, kbdProc;
        IntPtr hMouse, hKbd;
        Control inv;
        NotifyIcon tray;
        ToolStripMenuItem statusItem;
        System.Windows.Forms.Timer recenter;

        public Server(Config c)
        {
            side = Msg.ParseSide(c.Get("lado", "direita"));
            port = c.GetInt("porta", 24800);
            acceptInjected = c.GetBool("teste");
            pk = Crypto.PasswordKey(c.Get("senha", ""));
            cfg = c;
            audioOn = c.Get("audio", "1") != "0";
        }

        public void Run()
        {
            inv = new Control();
            inv.CreateControl();
            var unused = inv.Handle;

            var menu = new ContextMenuStrip();
            statusItem = new ToolStripMenuItem("Aguardando o outro computador...") { Enabled = false };
            menu.Items.Add(new ToolStripMenuItem("Ponte de Perifericos - servidor (" + side.ToString().ToLowerInvariant() + ")") { Enabled = false });
            menu.Items.Add(statusItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Voltar ao PC  (Ctrl+Alt+P)", null, delegate { ReturnLocal(enterRatio, null); });
            clip = new ClipboardSync(inv, cfg.Get("area_transferencia", "1") != "0", false, cfg.GetInt("area_max_mb", 20),
                delegate { var c = chan; return c != null && (c.PeerFeatures & Msg.FeatureClipboard) != 0; }, SendBulk);
            var clipItem = new ToolStripMenuItem("Compartilhar a area de transferencia (Ctrl+C / Ctrl+V)") { CheckOnClick = true, Checked = clip.Enabled };
            clipItem.CheckedChanged += delegate
            {
                clip.Enabled = clipItem.Checked;
                Log.W("Area de transferencia: {0}", clip.Enabled ? "ligada" : "desligada");
                cfg.V["area_transferencia"] = clip.Enabled ? "1" : "0";
                try { cfg.Save(); } catch { }
            };
            menu.Items.Add(clipItem);
            var audioItem = new ToolStripMenuItem("Tocar o som do outro computador") { CheckOnClick = true, Checked = audioOn };
            audioItem.CheckedChanged += delegate { SetAudio(audioItem.Checked); };
            menu.Items.Add(audioItem);
            menu.Items.Add("Abrir log", null, delegate { try { Process.Start("notepad.exe", "\"" + Log.PathName + "\""); } catch { } });
            menu.Items.Add("Sair", null, delegate { Exit(); });
            tray = new NotifyIcon { Icon = Tray.Gray, Visible = true, ContextMenuStrip = menu, Text = "Ponte de Perifericos" };

            StartHookThread();
            Log.W("Hooks instalados. Lado do cliente: {0}. Porta: {1}. Teste: {2}", side, port, acceptInjected);

            var watchdog = new System.Windows.Forms.Timer { Interval = 1000 };
            watchdog.Tick += delegate { CheckHooks(); };
            watchdog.Start();

            recenter = new System.Windows.Forms.Timer { Interval = 250 };
            recenter.Tick += delegate { if (remote) { var c = Center(); Native.SetCursorPos(c.X, c.Y); } };
            recenter.Start();

            player.Start();
            var audioStats = new System.Windows.Forms.Timer { Interval = 30000 };
            long lastReceived = 0;
            audioStats.Tick += delegate
            {
                if (player.BytesReceived == lastReceived) return;
                lastReceived = player.BytesReceived;
                Log.W("Audio: recebidos {0} KB, tocados {1} quadros, descartados {2} KB, interrupcoes {3}",
                    player.BytesReceived / 1024, player.FramesPlayed, player.BytesDropped / 1024, player.Underruns);
            };
            audioStats.Start();

            StartThread(ListenLoop, "listen");
            StartThread(BeaconLoop, "beacon");
            UpdateStatus();
            Application.Run();
            Native.PostThreadMessage(hookThreadId, Native.WM_QUIT, IntPtr.Zero, IntPtr.Zero);
        }

        // ---------- thread dos hooks
        // Os hooks ficam numa thread so deles, que nao faz mais nada: se a thread da interface demorar
        // (ex.: converter uma imagem copiada para PNG), o Windows nao desliga os hooks por "demora".
        const uint WM_REINSTALL = Native.WM_APP + 1, WM_SIMULATE_LOSS = Native.WM_APP + 2;
        volatile uint hookThreadId;
        volatile int lastHookTick = Environment.TickCount;   // ultimo evento visto pelos hooks
        int lastReinstallTick = Environment.TickCount;

        void StartHookThread()
        {
            var ready = new ManualResetEvent(false);
            Exception error = null;
            var t = new Thread(delegate ()
            {
                try
                {
                    hookThreadId = Native.GetCurrentThreadId();
                    mouseProc = MouseHook;
                    kbdProc = KbdHook;
                    InstallHooks();
                }
                catch (Exception e) { error = e; }
                ready.Set();
                if (error != null) return;
                Native.MSG msg;
                while (Native.GetMessage(out msg, IntPtr.Zero, 0, 0) > 0)
                {
                    if (msg.message == WM_REINSTALL)
                    {
                        Native.UnhookWindowsHookEx(hMouse);
                        Native.UnhookWindowsHookEx(hKbd);
                        try { InstallHooks(); Log.W("Hooks reinstalados (o Windows tinha desligado a captura do mouse/teclado)"); }
                        catch (Exception e) { Log.W("Falha ao reinstalar hooks: {0}", e.Message); }
                    }
                    else if (msg.message == WM_SIMULATE_LOSS)
                    {
                        Native.UnhookWindowsHookEx(hMouse);
                        Native.UnhookWindowsHookEx(hKbd);
                        Log.W("Teste: hooks removidos de proposito");
                    }
                }
                Native.UnhookWindowsHookEx(hMouse);
                Native.UnhookWindowsHookEx(hKbd);
            }) { IsBackground = true, Name = "hooks", Priority = ThreadPriority.Highest };
            t.Start();
            ready.WaitOne();
            if (error != null) throw error;
        }

        void InstallHooks()
        {
            IntPtr hmod = Native.GetModuleHandle(null);
            hMouse = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, mouseProc, hmod, 0);
            hKbd = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, kbdProc, hmod, 0);
            if (hMouse == IntPtr.Zero || hKbd == IntPtr.Zero) throw new Exception("falha ao instalar hooks: " + Marshal.GetLastWin32Error());
            lastHookTick = Environment.TickCount;
        }

        // Vigia: se o Windows registrou mouse/teclado fisico recente que os hooks nao viram, eles foram
        // desligados em silencio. Reinstala (no maximo a cada 5 s).
        void CheckHooks()
        {
            var li = new Native.LASTINPUTINFO();
            li.cbSize = (uint)Marshal.SizeOf(typeof(Native.LASTINPUTINFO));
            if (!Native.GetLastInputInfo(ref li)) return;
            int now = Environment.TickCount, lastInput = (int)li.dwTime;
            if (unchecked(lastInput - lastHookTick) > 1500 && unchecked(now - lastInput) < 10000
                && unchecked(now - lastReinstallTick) > 5000)
            {
                lastReinstallTick = now;
                Log.W("Vigia: entrada do mouse/teclado sem passar pelos hooks; reinstalando");
                Native.PostThreadMessage(hookThreadId, WM_REINSTALL, IntPtr.Zero, IntPtr.Zero);
            }
        }

        void Exit()
        {
            Log.W("Encerrando.");
            Native.PostThreadMessage(hookThreadId, Native.WM_QUIT, IntPtr.Zero, IntPtr.Zero);
            tray.Visible = false;
            var c = chan; if (c != null) c.Close();
            Application.Exit();
            Environment.Exit(0);
        }

        void SetAudio(bool on)
        {
            audioOn = on;
            if (!on) player.Clear();
            Enqueue(Msg.MakeHello(Features()));
            Log.W("Audio do outro computador: {0}", on ? "ligado" : "desligado");
            cfg.V["audio"] = on ? "1" : "0";
            try { cfg.Save(); } catch (Exception e) { Log.W("Nao consegui salvar ponte.ini: {0}", e.Message); }
        }

        byte Features() { return (byte)((audioOn ? Msg.FeatureAudio : 0) | Msg.FeatureClipboard); }

        // Envio de baixa prioridade: cancela o que ainda nao foi enviado de uma copia anterior
        void SendBulk(List<byte[]> msgs)
        {
            var c = chan;
            if (c == null || c.Closed) return;
            byte[] old;
            while (c.Bulk.TryDequeue(out old)) { }
            foreach (var m in msgs) c.Bulk.Enqueue(m);
            try { c.Queue.Add(new byte[] { Msg.Ping }); } catch { }   // acorda a thread de envio
        }

        static void StartThread(ThreadStart f, string name) { new Thread(f) { IsBackground = true, Name = name }.Start(); }

        void UI(Action a) { try { inv.BeginInvoke(a); } catch { } }

        void UpdateStatus()
        {
            var c = chan;
            string s = c == null ? "Aguardando o outro computador..." : (remote ? "Controlando " + c.Peer : "Conectado a " + c.Peer);
            statusItem.Text = s;
            tray.Text = Tray.Trunc("Ponte de Perifericos: " + s);
            tray.Icon = c == null ? Tray.Gray : (remote ? Tray.Blue : Tray.Green);
        }

        static Point Center() { var vs = Native.VirtualScreen(); return new Point(vs.Left + vs.Width / 2, vs.Top + vs.Height / 2); }

        void Enqueue(byte[] m)
        {
            var c = chan;
            if (c != null && !c.Closed) { try { c.Queue.Add(m); } catch { } }
        }

        // ---------- hooks (rodam na thread principal)
        static bool AnyButtonDown()
        {
            foreach (int vk in new[] { 1, 2, 4, 5, 6 }) if ((Native.GetAsyncKeyState(vk) & 0x8000) != 0) return true;
            return false;
        }

        bool AtEdge(Native.POINT p)
        {
            var vs = Native.VirtualScreen();
            switch (side)
            {
                case Side.Direita: return p.X >= vs.Right - 1;
                case Side.Esquerda: return p.X <= vs.Left;
                case Side.Cima: return p.Y <= vs.Top;
                default: return p.Y >= vs.Bottom - 1;
            }
        }

        IntPtr MouseHook(int code, IntPtr w, IntPtr l)
        {
            lastHookTick = Environment.TickCount;
            if (code >= 0)
            {
                var m = (Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(l, typeof(Native.MSLLHOOKSTRUCT));
                bool injected = (m.flags & 1) != 0;
                if (!injected || acceptInjected)
                {
                    int msg = w.ToInt32();
                    if (remote)
                    {
                        ForwardMouse(msg, m);
                        return (IntPtr)1;
                    }
                    if (msg == 0x200 && chan != null && AtEdge(m.pt)
                        && (DateTime.UtcNow - lastReturn).TotalMilliseconds > 300 && !AnyButtonDown())
                    {
                        EnterRemote(m.pt);
                        return (IntPtr)1;
                    }
                }
            }
            return Native.CallNextHookEx(IntPtr.Zero, code, w, l);
        }

        void ForwardMouse(int msg, Native.MSLLHOOKSTRUCT m)
        {
            switch (msg)
            {
                case 0x200: // WM_MOUSEMOVE
                    {
                        Native.POINT cur;
                        Native.GetCursorPos(out cur);
                        int dx = m.pt.X - cur.X, dy = m.pt.Y - cur.Y;
                        if (dx != 0 || dy != 0) Enqueue(Msg.MakeMove(dx, dy));
                        break;
                    }
                case 0x201: Enqueue(Msg.MakeButton(0, true)); break;
                case 0x202: Enqueue(Msg.MakeButton(0, false)); break;
                case 0x204: Enqueue(Msg.MakeButton(1, true)); break;
                case 0x205: Enqueue(Msg.MakeButton(1, false)); break;
                case 0x207: Enqueue(Msg.MakeButton(2, true)); break;
                case 0x208: Enqueue(Msg.MakeButton(2, false)); break;
                case 0x20B: Enqueue(Msg.MakeButton((byte)((m.mouseData >> 16) == 2 ? 4 : 3), true)); break;
                case 0x20C: Enqueue(Msg.MakeButton((byte)((m.mouseData >> 16) == 2 ? 4 : 3), false)); break;
                case 0x20A: Enqueue(Msg.MakeWheel((short)(m.mouseData >> 16), false)); break;
                case 0x20E: Enqueue(Msg.MakeWheel((short)(m.mouseData >> 16), true)); break;
            }
        }

        void EnterRemote(Native.POINT p)
        {
            var vs = Native.VirtualScreen();
            enterRatio = (side == Side.Direita || side == Side.Esquerda)
                ? Msg.Ratio(p.Y, vs.Top, vs.Height) : Msg.Ratio(p.X, vs.Left, vs.Width);
            lock (keysDown) keysDown.Clear();
            remote = true;
            var c = Center();
            Native.SetCursorPos(c.X, c.Y);
            Enqueue(Msg.MakeEnter(side, enterRatio));
            Log.W("-> controle passou para o cliente (ratio {0})", enterRatio);
            UI(UpdateStatus);
        }

        IntPtr KbdHook(int code, IntPtr w, IntPtr l)
        {
            lastHookTick = Environment.TickCount;
            if (code >= 0 && remote)
            {
                var k = (Native.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(l, typeof(Native.KBDLLHOOKSTRUCT));
                bool injected = (k.flags & 0x10) != 0;
                // Somente teste: F24 injetada remove os hooks em silencio, como o Windows faz (testa o vigia)
                if (acceptInjected && injected && k.vkCode == 0x87 && (k.flags & 0x80) == 0)
                {
                    Native.PostThreadMessage(hookThreadId, WM_SIMULATE_LOSS, IntPtr.Zero, IntPtr.Zero);
                    return (IntPtr)1;
                }
                if (!injected || acceptInjected)
                {
                    bool up = (k.flags & 0x80) != 0;
                    bool ext = (k.flags & 0x01) != 0;
                    ushort vk = (ushort)k.vkCode;
                    bool ctrl, alt;
                    lock (keysDown)
                    {
                        ctrl = keysDown.Contains(0xA2) || keysDown.Contains(0xA3);
                        alt = keysDown.Contains(0xA4) || keysDown.Contains(0xA5);
                    }
                    if (!up && vk == 0x50 && ctrl && alt)
                    {
                        Log.W("Atalho Ctrl+Alt+P: voltando ao PC");
                        UI(delegate { ReturnLocal(enterRatio, null); });
                        return (IntPtr)1;
                    }
                    lock (keysDown) { if (up) keysDown.Remove(vk); else keysDown.Add(vk); }
                    Enqueue(Msg.MakeKey(vk, (ushort)k.scanCode, up, ext));
                    return (IntPtr)1;
                }
            }
            return Native.CallNextHookEx(IntPtr.Zero, code, w, l);
        }

        // Volta o controle para este PC. ch != null: pedido veio desse canal (cliente chegou na borda).
        void ReturnLocal(ushort ratio, Channel ch)
        {
            if (!remote) return;
            if (ch != null && ch != chan) return;
            remote = false;
            lock (keysDown) keysDown.Clear();
            Enqueue(new byte[] { Msg.ReleaseAll });
            var vs = Native.VirtualScreen();
            int x, y;
            switch (side)
            {
                case Side.Direita: x = vs.Right - 3; y = Msg.FromRatio(ratio, vs.Top, vs.Height); break;
                case Side.Esquerda: x = vs.Left + 2; y = Msg.FromRatio(ratio, vs.Top, vs.Height); break;
                case Side.Cima: x = Msg.FromRatio(ratio, vs.Left, vs.Width); y = vs.Top + 2; break;
                default: x = Msg.FromRatio(ratio, vs.Left, vs.Width); y = vs.Bottom - 3; break;
            }
            Native.SetCursorPos(x, y);
            lastReturn = DateTime.UtcNow;
            Log.W("<- controle voltou ao PC em ({0},{1})", x, y);
            UpdateStatus();
        }

        // ---------- rede
        void ListenLoop()
        {
            var listener = new TcpListener(IPAddress.Any, port);
            listener.Start();
            Log.W("Escutando TCP na porta {0}", port);
            while (true)
            {
                TcpClient t;
                try { t = listener.AcceptTcpClient(); }
                catch (Exception e) { Log.W("accept: {0}", e.Message); Thread.Sleep(500); continue; }
                StartThread(delegate { HandleClient(t); }, "client");
            }
        }

        void HandleClient(TcpClient t)
        {
            Channel ch = null;
            try
            {
                t.NoDelay = true;
                t.ReceiveTimeout = 5000;
                t.SendTimeout = 5000;
                ch = Channel.ServerHandshake(t, pk);
                var old = chan;
                chan = ch;
                if (old != null) { Log.W("Substituindo conexao anterior {0}", old.Peer); Disconnected(old); }
                Log.W("Cliente conectado: {0}", ch.Peer);
                ch.Queue.Add(Msg.MakeHello(Features()));
                clip.Reset();
                UI(UpdateStatus);
                var c2 = ch;
                StartThread(delegate { SenderLoop(c2); }, "sender");
                while (true)
                {
                    var m = ch.Receive();
                    if (m[0] == Msg.AudioData) { if (audioOn) player.Push(m, 1); }
                    else if (m[0] == Msg.ClipStart || m[0] == Msg.ClipChunk) clip.OnMessage(m);
                    else if (m[0] == Msg.Hello) ch.PeerFeatures = m[1];
                    else if (m[0] == Msg.AudioFormat) player.SetFormat(Msg.I32(m, 1));
                    else if (m[0] == Msg.Leave)
                    {
                        ushort r = Msg.U16(m, 1);
                        UI(delegate { ReturnLocal(r, c2); });
                    }
                }
            }
            catch (AuthException e) { Log.W("Conexao recusada: {0}", e.Message); try { t.Close(); } catch { } }
            catch (Exception e)
            {
                if (ch != null) Log.W("Cliente {0} desconectou: {1}", ch.Peer, e.Message);
                else { Log.W("Falha na conexao: {0}", e.Message); try { t.Close(); } catch { } }
            }
            finally { if (ch != null) Disconnected(ch); }
        }

        void SenderLoop(Channel ch)
        {
            var list = new List<byte[]>();
            try
            {
                while (!ch.Closed)
                {
                    byte[] m;
                    // Prioridade: mouse/teclado (Queue). Um pedaco da area de transferencia (Bulk) so quando nao ha mais nada.
                    while (list.Count < 256 && ch.Queue.TryTake(out m)) list.Add(m);
                    if (list.Count == 0 && ch.Bulk.TryDequeue(out m)) list.Add(m);
                    if (list.Count == 0)
                    {
                        if (ch.Queue.TryTake(out m, 1000)) list.Add(m);
                        else list.Add(new byte[] { Msg.Ping });
                    }
                    if (ch.Closed) break;
                    ch.Send(Coalesce(list));
                    list.Clear();
                }
            }
            catch (Exception e) { Log.W("Envio falhou: {0}", e.Message); }
            Disconnected(ch);
        }

        // Junta movimentos consecutivos do mouse em um so
        static List<byte[]> Coalesce(List<byte[]> l)
        {
            var r = new List<byte[]>(l.Count);
            foreach (var m in l)
            {
                if (m[0] == Msg.Move && r.Count > 0 && r[r.Count - 1][0] == Msg.Move)
                {
                    var p = r[r.Count - 1];
                    int dx = Msg.I16(p, 1) + Msg.I16(m, 1), dy = Msg.I16(p, 3) + Msg.I16(m, 3);
                    if (Math.Abs(dx) < 30000 && Math.Abs(dy) < 30000) { r[r.Count - 1] = Msg.MakeMove(dx, dy); continue; }
                }
                r.Add(m);
            }
            return r;
        }

        void Disconnected(Channel ch)
        {
            ch.Close();
#pragma warning disable 420
            if (Interlocked.CompareExchange(ref chan, null, ch) == ch)
#pragma warning restore 420
            {
                Log.W("Sem cliente conectado.");
                player.Clear();
                UI(delegate
                {
                    if (remote)
                    {
                        // Seguranca: se a conexao cair, o mouse volta para o PC
                        remote = false;
                        lock (keysDown) keysDown.Clear();
                        lastReturn = DateTime.UtcNow;
                        var c = Center();
                        Native.SetCursorPos(c.X, c.Y);
                        Log.W("<- conexao perdida, controle voltou ao PC");
                    }
                    UpdateStatus();
                });
            }
        }

        void BeaconLoop()
        {
            var msg = Encoding.ASCII.GetBytes("PONTE1 " + port);
            using (var u = new UdpClient())
            {
                u.EnableBroadcast = true;
                while (true)
                {
                    if (chan == null)
                    {
                        foreach (var a in BroadcastAddresses())
                        {
                            try { u.Send(msg, msg.Length, new IPEndPoint(a, port)); } catch { }
                        }
                    }
                    Thread.Sleep(2000);
                }
            }
        }

        static List<IPAddress> BroadcastAddresses()
        {
            var r = new List<IPAddress> { IPAddress.Broadcast };
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily != AddressFamily.InterNetwork || ua.IPv4Mask == null) continue;
                        var ip = ua.Address.GetAddressBytes(); var mask = ua.IPv4Mask.GetAddressBytes();
                        var b = new byte[4];
                        for (int i = 0; i < 4; i++) b[i] = (byte)(ip[i] | ~mask[i]);
                        r.Add(new IPAddress(b));
                    }
                }
            }
            catch { }
            return r;
        }
    }
}
