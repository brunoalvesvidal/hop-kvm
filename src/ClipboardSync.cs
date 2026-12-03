using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace Ponte
{
    // Janela invisivel que recebe WM_CLIPBOARDUPDATE a cada copia (Ctrl+C) no Windows
    class ClipboardWatcher : NativeWindow, IDisposable
    {
        const int WM_CLIPBOARDUPDATE = 0x031D;
        readonly Action onChange;

        public ClipboardWatcher(Action onChange)
        {
            this.onChange = onChange;
            CreateHandle(new CreateParams());
            if (!Native.AddClipboardFormatListener(Handle)) Log.W("Area de transferencia: nao consegui monitorar (erro {0})", Marshal.GetLastWin32Error());
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_CLIPBOARDUPDATE) { try { onChange(); } catch (Exception e) { Log.W("Area de transferencia: {0}", e.Message); } }
            base.WndProc(ref m);
        }

        public void Dispose() { Native.RemoveClipboardFormatListener(Handle); DestroyHandle(); }
    }

    // Sincroniza texto e imagens entre os dois computadores.
    // Envio: ClipStart(tipo, tamanho) + ClipChunk(...) ate completar o tamanho.
    class ClipboardSync
    {
        public const byte KindText = 1, KindImage = 2;
        const int ChunkSize = 16000;

        readonly Control inv;
        readonly bool simulate;
        readonly int maxBytes;
        readonly Func<bool> canSend;
        readonly Action<List<byte[]>> send;   // envia a lista de mensagens, em ordem, cancelando um envio anterior
        readonly object l = new object();
        ClipboardWatcher watcher;
        string lastHash = "";

        // recepcao
        byte rxKind;
        int rxTotal;
        MemoryStream rx;

        public volatile bool Enabled;

        public ClipboardSync(Control inv, bool enabled, bool simulate, int maxMb, Func<bool> canSend, Action<List<byte[]>> send)
        {
            this.inv = inv; Enabled = enabled; this.simulate = simulate;
            maxBytes = Math.Max(1, maxMb) * 1024 * 1024;
            this.canSend = canSend; this.send = send;
            // no modo simulado (testes na mesma maquina) nao observa a area de transferencia local
            if (!simulate) watcher = new ClipboardWatcher(OnLocalChange);
        }

        // ---------- envio
        void OnLocalChange()
        {
            if (!Enabled || !canSend()) return;
            if (OwnedByThisProcess()) return;   // fomos nos que colocamos (veio do outro computador)
            byte kind; byte[] data;
            if (!ReadClipboard(out kind, out data)) return;
            SendData(kind, data);
        }

        public void SendData(byte kind, byte[] data)
        {
            string h = Hash(kind, data);
            lock (l) { if (h == lastHash) return; lastHash = h; }
            if (data.Length > maxBytes)
            {
                Log.W("Area de transferencia: conteudo de {0} KB acima do limite ({1} MB), nao enviado", data.Length / 1024, maxBytes / 1024 / 1024);
                return;
            }
            var msgs = new List<byte[]>();
            msgs.Add(new byte[] { Msg.ClipStart, kind, (byte)data.Length, (byte)(data.Length >> 8), (byte)(data.Length >> 16), (byte)(data.Length >> 24) });
            for (int o = 0; o < data.Length; o += ChunkSize)
            {
                int n = Math.Min(ChunkSize, data.Length - o);
                var c = new byte[n + 1];
                c[0] = Msg.ClipChunk;
                Buffer.BlockCopy(data, o, c, 1, n);
                msgs.Add(c);
            }
            send(msgs);
            Log.W("Area de transferencia: enviado {0} ({1} KB)", kind == KindText ? "texto" : "imagem", Math.Max(1, data.Length / 1024));
        }

        static bool OwnedByThisProcess()
        {
            IntPtr owner = Native.GetClipboardOwner();
            if (owner == IntPtr.Zero) return false;
            uint pid;
            Native.GetWindowThreadProcessId(owner, out pid);
            return pid == (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
        }

        static bool ReadClipboard(out byte kind, out byte[] data)
        {
            kind = 0; data = null;
            for (int attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    var obj = Clipboard.GetDataObject();
                    if (obj == null) return false;
                    var formats = obj.GetFormats(false);
                    // Gerenciadores de senha marcam o que copiam para nao ser monitorado
                    if (Array.IndexOf(formats, "ExcludeClipboardContentFromMonitorProcessing") >= 0 ||
                        Array.IndexOf(formats, "Clipboard Viewer Ignore") >= 0) return false;
                    if (obj.GetDataPresent(DataFormats.UnicodeText))
                    {
                        var s = obj.GetData(DataFormats.UnicodeText) as string;
                        if (string.IsNullOrEmpty(s)) return false;
                        kind = KindText; data = Encoding.UTF8.GetBytes(s);
                        return true;
                    }
                    if (Clipboard.ContainsImage())
                    {
                        using (var img = Clipboard.GetImage())
                        {
                            if (img == null) return false;
                            using (var ms = new MemoryStream()) { img.Save(ms, ImageFormat.Png); data = ms.ToArray(); }
                        }
                        kind = KindImage;
                        return true;
                    }
                    if (obj.GetDataPresent(DataFormats.FileDrop)) Log.W("Area de transferencia: copiar arquivos ainda nao e suportado");
                    return false;
                }
                catch (ExternalException) { Thread.Sleep(50); }   // outro programa esta com a area de transferencia aberta
            }
            return false;
        }

        // ---------- recepcao (thread de rede)
        public void OnMessage(byte[] m)
        {
            if (m[0] == Msg.ClipStart)
            {
                rxKind = m[1];
                rxTotal = Msg.I32(m, 2);
                rx = (rxTotal > 0 && rxTotal <= maxBytes) ? new MemoryStream(rxTotal) : null;
                if (rx == null) Log.W("Area de transferencia: recebimento de {0} KB ignorado (limite)", rxTotal / 1024);
            }
            else if (m[0] == Msg.ClipChunk && rx != null)
            {
                rx.Write(m, 1, m.Length - 1);
                if (rx.Length >= rxTotal)
                {
                    var data = rx.ToArray();
                    rx = null;
                    Received(rxKind, data);
                }
            }
        }

        void Received(byte kind, byte[] data)
        {
            string h = Hash(kind, data);
            lock (l) lastHash = h;
            Log.W("Area de transferencia: recebido {0} ({1} KB){2}", kind == KindText ? "texto" : "imagem", Math.Max(1, data.Length / 1024),
                simulate ? " hash=" + h.Substring(0, 16) : "");
            if (!Enabled || simulate) return;
            try { inv.BeginInvoke(new Action(delegate { Apply(kind, data); })); } catch { }
        }

        static void Apply(byte kind, byte[] data)
        {
            try
            {
                var obj = new DataObject();
                if (kind == KindText) obj.SetData(DataFormats.UnicodeText, true, Encoding.UTF8.GetString(data));
                else if (kind == KindImage)
                {
                    var img = Image.FromStream(new MemoryStream(data));
                    obj.SetImage(img);
                    obj.SetData("PNG", false, new MemoryStream(data));   // apps modernos preferem PNG (mantem transparencia)
                }
                else return;
                Clipboard.SetDataObject(obj, true, 10, 100);
            }
            catch (Exception e) { Log.W("Area de transferencia: nao consegui colar o conteudo recebido: {0}", e.Message); }
        }

        static string Hash(byte kind, byte[] data)
        {
            using (var sha = SHA256.Create())
            {
                var b = new byte[data.Length + 1];
                b[0] = kind;
                Buffer.BlockCopy(data, 0, b, 1, data.Length);
                return BitConverter.ToString(sha.ComputeHash(b)).Replace("-", "").ToLowerInvariant();
            }
        }

        public void Reset() { lock (l) lastHash = ""; rx = null; }
    }
}
