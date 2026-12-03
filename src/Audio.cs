using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Ponte
{
    // ================================================================== Interop WASAPI (Core Audio) minimo
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class MMDeviceEnumeratorCom { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
        [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore props);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }

    [StructLayout(LayoutKind.Sequential)] struct PROPERTYKEY { public Guid fmtid; public int pid; }
    [StructLayout(LayoutKind.Sequential)] struct PROPVARIANT { public ushort vt; public ushort r1, r2, r3; public IntPtr p; public IntPtr p2; }

    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint i, out PROPERTYKEY key);
        [PreserveSig] int GetValue(ref PROPERTYKEY key, out PROPVARIANT value);
    }

    [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioClient
    {
        [PreserveSig] int Initialize(int shareMode, uint streamFlags, long bufferDuration, long periodicity, IntPtr format, IntPtr sessionGuid);
        [PreserveSig] int GetBufferSize(out uint frames);
        [PreserveSig] int GetStreamLatency(out long latency);
        [PreserveSig] int GetCurrentPadding(out uint padding);
        [PreserveSig] int IsFormatSupported(int shareMode, IntPtr format, out IntPtr closest);
        [PreserveSig] int GetMixFormat(out IntPtr format);
        [PreserveSig] int GetDevicePeriod(out long def, out long min);
        [PreserveSig] int Start();
        [PreserveSig] int Stop();
        [PreserveSig] int Reset();
        [PreserveSig] int SetEventHandle(IntPtr h);
        [PreserveSig] int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
    }

    [ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioCaptureClient
    {
        [PreserveSig] int GetBuffer(out IntPtr data, out uint frames, out uint flags, out ulong devPos, out ulong qpcPos);
        [PreserveSig] int ReleaseBuffer(uint frames);
        [PreserveSig] int GetNextPacketSize(out uint frames);
    }

    [ComImport, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioRenderClient
    {
        [PreserveSig] int GetBuffer(uint frames, out IntPtr data);
        [PreserveSig] int ReleaseBuffer(uint frames, uint flags);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr n);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr n);
        [PreserveSig] int GetChannelCount(out uint n);
        [PreserveSig] int SetMasterVolumeLevel(float db, ref Guid ctx);
        [PreserveSig] int SetMasterVolumeLevelScalar(float v, ref Guid ctx);
        [PreserveSig] int GetMasterVolumeLevel(out float db);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float v);
        [PreserveSig] int SetChannelVolumeLevel(uint ch, float db, ref Guid ctx);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint ch, float v, ref Guid ctx);
        [PreserveSig] int GetChannelVolumeLevel(uint ch, out float db);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint ch, out float v);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid ctx);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    static class CoreAudio
    {
        public const int eRender = 0, eConsole = 0, CLSCTX_ALL = 23;
        public const uint LOOPBACK = 0x00020000, AUTOCONVERTPCM = 0x80000000, SRC_DEFAULT_QUALITY = 0x08000000;
        public const uint BUFFERFLAGS_SILENT = 0x2;
        public static Guid IID_IAudioClient = new Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2");
        public static Guid IID_IAudioCaptureClient = new Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317");
        public static Guid IID_IAudioRenderClient = new Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2");
        public static Guid IID_IAudioEndpointVolume = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");
        static readonly Guid FloatSubtype = new Guid("00000003-0000-0010-8000-00aa00389b71");

        [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
        static int timerSet;

        // Sleep com resolucao de 1 ms (o padrao do Windows e ~15 ms, grosso demais para audio)
        public static void FineTimer()
        {
            if (Interlocked.Exchange(ref timerSet, 1) == 0) { try { timeBeginPeriod(1); } catch { } }
        }

        public static void Check(int hr, string what)
        {
            if (hr < 0) throw new COMException(what + " falhou (0x" + hr.ToString("X8") + ")", hr);
        }

        public static IMMDevice DefaultOutput()
        {
            var en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
            IMMDevice dev;
            Check(en.GetDefaultAudioEndpoint(eRender, eConsole, out dev), "GetDefaultAudioEndpoint");
            Marshal.ReleaseComObject(en);
            return dev;
        }

        public static string DeviceId(IMMDevice dev) { string id; return dev.GetId(out id) >= 0 ? id : ""; }

        public static string DefaultOutputId()
        {
            try { var d = DefaultOutput(); var id = DeviceId(d); Marshal.ReleaseComObject(d); return id; }
            catch { return ""; }
        }

        public static string FriendlyName(IMMDevice dev)
        {
            try
            {
                IPropertyStore ps;
                if (dev.OpenPropertyStore(0, out ps) < 0) return "?";
                var key = new PROPERTYKEY { fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 14 };
                PROPVARIANT v;
                string name = "?";
                if (ps.GetValue(ref key, out v) >= 0 && v.vt == 31) name = Marshal.PtrToStringUni(v.p);
                Marshal.ReleaseComObject(ps);
                return name;
            }
            catch { return "?"; }
        }

        public static T Activate<T>(IMMDevice dev, Guid iid)
        {
            object o;
            Check(dev.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out o), "Activate");
            return (T)o;
        }

        public static T Service<T>(IAudioClient ac, Guid iid)
        {
            object o;
            Check(ac.GetService(ref iid, out o), "GetService");
            return (T)o;
        }

        public static bool GetMute()
        {
            var dev = CoreAudio.DefaultOutput();
            var ev = CoreAudio.Activate<IAudioEndpointVolume>(dev, CoreAudio.IID_IAudioEndpointVolume);
            bool m; ev.GetMute(out m);
            CoreAudio.Release(ev); CoreAudio.Release(dev);
            return m;
        }

        public static void SetMute(bool mute)
        {
            var dev = CoreAudio.DefaultOutput();
            var ev = CoreAudio.Activate<IAudioEndpointVolume>(dev, CoreAudio.IID_IAudioEndpointVolume);
            var ctx = Guid.Empty;
            ev.SetMute(mute, ref ctx);
            CoreAudio.Release(ev); CoreAudio.Release(dev);
        }

        public static void Release(object o) { try { if (o != null) Marshal.ReleaseComObject(o); } catch { } }
    }

    // Formato de amostras lido de um WAVEFORMATEX(TENSIBLE)
    class WaveFormat
    {
        public int Rate, Channels, Bits;
        public bool IsFloat;

        public static WaveFormat Read(IntPtr p)
        {
            var f = new WaveFormat();
            ushort tag = (ushort)Marshal.ReadInt16(p, 0);
            f.Channels = Marshal.ReadInt16(p, 2);
            f.Rate = Marshal.ReadInt32(p, 4);
            f.Bits = Marshal.ReadInt16(p, 14);
            f.IsFloat = tag == 3;
            if (tag == 0xFFFE)
            {
                var g = new byte[16];
                Marshal.Copy(new IntPtr(p.ToInt64() + 24), g, 0, 16);
                f.IsFloat = new Guid(g) == new Guid("00000003-0000-0010-8000-00aa00389b71");
            }
            return f;
        }

        public override string ToString() { return Rate + " Hz, " + Channels + " canais, " + Bits + " bits" + (IsFloat ? " float" : " PCM"); }

        // Converte para PCM 16 bits estereo (o formato enviado pela rede)
        public void ToPcm16Stereo(byte[] src, int frames, byte[] dst)
        {
            int bps = Bits / 8;
            for (int i = 0; i < frames; i++)
            {
                for (int c = 0; c < 2; c++)
                {
                    int ch = Channels == 1 ? 0 : c;
                    int o = (i * Channels + ch) * bps;
                    int s;
                    if (IsFloat && Bits == 32)
                    {
                        float v = BitConverter.ToSingle(src, o) * 32767f;
                        s = v > 32767f ? 32767 : (v < -32768f ? -32768 : (int)v);
                    }
                    else if (Bits == 16) s = BitConverter.ToInt16(src, o);
                    else if (Bits == 24) s = (short)(src[o + 1] | (src[o + 2] << 8));
                    else if (Bits == 32) s = BitConverter.ToInt32(src, o) >> 16;
                    else s = 0;
                    dst[(i * 2 + c) * 2] = (byte)s;
                    dst[(i * 2 + c) * 2 + 1] = (byte)(s >> 8);
                }
            }
        }
    }

    // ================================================================== Fontes de audio (cliente)
    interface IAudioSource
    {
        // onFormat(taxa) e chamado antes dos dados; onData recebe PCM 16 bits estereo
        void Start(Action<int> onFormat, Action<byte[]> onData);
        void Stop();
    }

    // Captura tudo o que esta tocando na saida padrao (loopback do WASAPI)
    class LoopbackCapture : IAudioSource
    {
        volatile bool stop;
        Thread thread;

        public void Start(Action<int> onFormat, Action<byte[]> onData)
        {
            stop = false;
            CoreAudio.FineTimer();
            thread = new Thread(delegate () { Loop(onFormat, onData); }) { IsBackground = true, Name = "audio-captura" };
            thread.Start();
        }

        public void Stop() { stop = true; }

        void Loop(Action<int> onFormat, Action<byte[]> onData)
        {
            while (!stop)
            {
                try { RunOnce(onFormat, onData); }
                catch (Exception e) { Log.W("Audio (captura): {0}", e.Message); }
                if (!stop) Thread.Sleep(1000);
            }
        }

        void RunOnce(Action<int> onFormat, Action<byte[]> onData)
        {
            IMMDevice dev = null; IAudioClient ac = null; IAudioCaptureClient cap = null;
            try
            {
                dev = CoreAudio.DefaultOutput();
                string devId = CoreAudio.DeviceId(dev);
                ac = CoreAudio.Activate<IAudioClient>(dev, CoreAudio.IID_IAudioClient);
                IntPtr mix;
                CoreAudio.Check(ac.GetMixFormat(out mix), "GetMixFormat");
                var fmt = WaveFormat.Read(mix);
                try { CoreAudio.Check(ac.Initialize(0, CoreAudio.LOOPBACK, 2000000, 0, mix, IntPtr.Zero), "Initialize (loopback)"); }
                finally { Marshal.FreeCoTaskMem(mix); }
                cap = CoreAudio.Service<IAudioCaptureClient>(ac, CoreAudio.IID_IAudioCaptureClient);
                Log.W("Audio: capturando '{0}' ({1})", CoreAudio.FriendlyName(dev), fmt);
                onFormat(fmt.Rate);
                CoreAudio.Check(ac.Start(), "Start");
                int frameBytes = fmt.Channels * fmt.Bits / 8;
                var raw = new byte[0];
                DateTime nextDeviceCheck = DateTime.UtcNow.AddSeconds(2);
                while (!stop)
                {
                    Thread.Sleep(10);
                    if (DateTime.UtcNow > nextDeviceCheck)
                    {
                        nextDeviceCheck = DateTime.UtcNow.AddSeconds(2);
                        if (CoreAudio.DefaultOutputId() != devId) { Log.W("Audio: saida padrao mudou, reabrindo"); return; }
                    }
                    uint n;
                    CoreAudio.Check(cap.GetNextPacketSize(out n), "GetNextPacketSize");
                    while (n > 0 && !stop)
                    {
                        IntPtr data; uint frames, flags; ulong p1, p2;
                        CoreAudio.Check(cap.GetBuffer(out data, out frames, out flags, out p1, out p2), "GetBuffer");
                        var pcm = new byte[frames * 4];
                        if ((flags & CoreAudio.BUFFERFLAGS_SILENT) == 0 && frames > 0)
                        {
                            int len = (int)frames * frameBytes;
                            if (raw.Length < len) raw = new byte[len];
                            Marshal.Copy(data, raw, 0, len);
                            fmt.ToPcm16Stereo(raw, (int)frames, pcm);
                        }
                        cap.ReleaseBuffer(frames);
                        if (frames > 0) onData(pcm);
                        CoreAudio.Check(cap.GetNextPacketSize(out n), "GetNextPacketSize");
                    }
                }
            }
            finally
            {
                if (ac != null) { try { ac.Stop(); } catch { } }
                CoreAudio.Release(cap); CoreAudio.Release(ac); CoreAudio.Release(dev);
            }
        }
    }

    // Gera bipes de 440 Hz (meio segundo sim, meio nao). Usado nos testes, evita realimentacao.
    class ToneSource : IAudioSource
    {
        volatile bool stop;

        public void Start(Action<int> onFormat, Action<byte[]> onData)
        {
            stop = false;
            new Thread(delegate ()
            {
                const int rate = 48000, chunk = 480;
                onFormat(rate);
                long n = 0;
                var sw = System.Diagnostics.Stopwatch.StartNew();
                while (!stop)
                {
                    var pcm = new byte[chunk * 4];
                    for (int i = 0; i < chunk; i++, n++)
                    {
                        bool on = (n / (rate / 2)) % 2 == 0;
                        short s = on ? (short)(Math.Sin(2 * Math.PI * 440 * n / rate) * 6000) : (short)0;
                        for (int c = 0; c < 2; c++) { pcm[(i * 2 + c) * 2] = (byte)s; pcm[(i * 2 + c) * 2 + 1] = (byte)(s >> 8); }
                    }
                    onData(pcm);
                    long due = n * 1000 / rate;
                    long wait = due - sw.ElapsedMilliseconds;
                    if (wait > 0) Thread.Sleep((int)wait);
                }
            }) { IsBackground = true, Name = "audio-tom" }.Start();
        }

        public void Stop() { stop = true; }
    }

    // ================================================================== Reproducao (servidor)
    // Fila com controle de atraso: acumula ~50 ms antes de tocar, mantem ~30 ms no dispositivo e
    // descarta o excesso acima de 200 ms (para o atraso nao crescer).
    class AudioPlayer
    {
        const int PrebufferMs = 50, DeviceMs = 30, MaxQueueMs = 200;

        readonly object l = new object();
        readonly Queue<byte[]> queue = new Queue<byte[]>();
        int headOffset, queuedBytes, rate;
        bool prebuffering = true;
        volatile bool stop;
        volatile int formatVersion;

        public long BytesReceived, FramesPlayed, BytesDropped, Underruns;

        public void Start()
        {
            CoreAudio.FineTimer();
            new Thread(Loop) { IsBackground = true, Name = "audio-reproducao" }.Start();
        }

        public void Stop() { stop = true; }

        public void SetFormat(int newRate)
        {
            lock (l)
            {
                if (newRate == rate) return;
                rate = newRate;
                ClearLocked();
                formatVersion++;
            }
            Log.W("Audio: recebendo {0} Hz do cliente", newRate);
        }

        public void Clear() { lock (l) ClearLocked(); }

        void ClearLocked() { queue.Clear(); queuedBytes = 0; headOffset = 0; prebuffering = true; }

        public void Push(byte[] buf, int offset)
        {
            int len = buf.Length - offset;
            if (len <= 0 || (len & 3) != 0) return;
            var pcm = new byte[len];
            Buffer.BlockCopy(buf, offset, pcm, 0, len);
            lock (l)
            {
                if (rate == 0) return;
                BytesReceived += len;
                queue.Enqueue(pcm);
                queuedBytes += len;
                int max = rate * 4 * MaxQueueMs / 1000;
                while (queuedBytes > max && queue.Count > 1)
                {
                    var old = queue.Dequeue();
                    int drop = old.Length - headOffset;
                    queuedBytes -= drop; BytesDropped += drop; headOffset = 0;
                }
            }
        }

        void Loop()
        {
            while (!stop)
            {
                if (rate == 0) { Thread.Sleep(100); continue; }
                try { RunDevice(); }
                catch (Exception e) { Log.W("Audio (reproducao): {0}", e.Message); Thread.Sleep(1000); }
            }
        }

        void RunDevice()
        {
            IMMDevice dev = null; IAudioClient ac = null; IAudioRenderClient rc = null;
            IntPtr wf = IntPtr.Zero;
            int myVersion = formatVersion, myRate = rate;
            try
            {
                dev = CoreAudio.DefaultOutput();
                string devId = CoreAudio.DeviceId(dev);
                ac = CoreAudio.Activate<IAudioClient>(dev, CoreAudio.IID_IAudioClient);
                wf = Marshal.AllocCoTaskMem(18);
                Marshal.WriteInt16(wf, 0, 1);              // PCM
                Marshal.WriteInt16(wf, 2, 2);              // estereo
                Marshal.WriteInt32(wf, 4, myRate);
                Marshal.WriteInt32(wf, 8, myRate * 4);
                Marshal.WriteInt16(wf, 12, 4);
                Marshal.WriteInt16(wf, 14, 16);
                Marshal.WriteInt16(wf, 16, 0);
                CoreAudio.Check(ac.Initialize(0, CoreAudio.AUTOCONVERTPCM | CoreAudio.SRC_DEFAULT_QUALITY, 1000000, 0, wf, IntPtr.Zero), "Initialize (reproducao)");
                uint bufFrames;
                CoreAudio.Check(ac.GetBufferSize(out bufFrames), "GetBufferSize");
                rc = CoreAudio.Service<IAudioRenderClient>(ac, CoreAudio.IID_IAudioRenderClient);
                CoreAudio.Check(ac.Start(), "Start");
                Log.W("Audio: tocando em '{0}'", CoreAudio.FriendlyName(dev));
                int deviceTarget = myRate * DeviceMs / 1000, prebuffer = myRate * 4 * PrebufferMs / 1000;
                var tmp = new byte[bufFrames * 4];
                DateTime nextDeviceCheck = DateTime.UtcNow.AddSeconds(2);
                while (!stop && formatVersion == myVersion)
                {
                    Thread.Sleep(5);
                    if (DateTime.UtcNow > nextDeviceCheck)
                    {
                        nextDeviceCheck = DateTime.UtcNow.AddSeconds(2);
                        if (CoreAudio.DefaultOutputId() != devId) { Log.W("Audio: saida padrao mudou, reabrindo"); return; }
                    }
                    uint pad;
                    CoreAudio.Check(ac.GetCurrentPadding(out pad), "GetCurrentPadding");
                    int want = deviceTarget - (int)pad;
                    if (want <= 0) continue;
                    int frames;
                    lock (l)
                    {
                        if (prebuffering)
                        {
                            if (queuedBytes < prebuffer) continue;
                            prebuffering = false;
                        }
                        if (queuedBytes == 0)
                        {
                            if (pad == 0) { prebuffering = true; Underruns++; }
                            continue;
                        }
                        frames = Math.Min(want, Math.Min((int)bufFrames - (int)pad, queuedBytes / 4));
                        int need = frames * 4, got = 0;
                        while (got < need)
                        {
                            var head = queue.Peek();
                            int take = Math.Min(need - got, head.Length - headOffset);
                            Buffer.BlockCopy(head, headOffset, tmp, got, take);
                            got += take; headOffset += take;
                            if (headOffset == head.Length) { queue.Dequeue(); headOffset = 0; }
                        }
                        queuedBytes -= need;
                    }
                    if (frames <= 0) continue;
                    IntPtr dst;
                    CoreAudio.Check(rc.GetBuffer((uint)frames, out dst), "GetBuffer");
                    Marshal.Copy(tmp, 0, dst, frames * 4);
                    CoreAudio.Check(rc.ReleaseBuffer((uint)frames, 0), "ReleaseBuffer");
                    FramesPlayed += frames;
                }
            }
            finally
            {
                if (ac != null) { try { ac.Stop(); } catch { } }
                if (wf != IntPtr.Zero) Marshal.FreeCoTaskMem(wf);
                CoreAudio.Release(rc); CoreAudio.Release(ac); CoreAudio.Release(dev);
            }
        }
    }

    // ================================================================== Diagnostico (modo=diag-audio)
    static class AudioDiag
    {
        // Mede o pico do que esta tocando por 'ms' milissegundos (0..32767)
        public static int MeasurePeak(int ms)
        {
            int peak = 0;
            var cap = new LoopbackCapture();
            var done = new ManualResetEvent(false);
            cap.Start(delegate (int r) { }, delegate (byte[] pcm)
            {
                for (int i = 0; i + 1 < pcm.Length; i += 2)
                {
                    int s = Math.Abs((int)BitConverter.ToInt16(pcm, i));
                    if (s > peak) peak = s;
                }
            });
            Thread.Sleep(ms);
            cap.Stop();
            Thread.Sleep(50);
            return peak;
        }

        public static string Run(bool testMute)
        {
            var sb = new StringBuilder();
            try
            {
                var dev = CoreAudio.DefaultOutput();
                var ac = CoreAudio.Activate<IAudioClient>(dev, CoreAudio.IID_IAudioClient);
                IntPtr mix; CoreAudio.Check(ac.GetMixFormat(out mix), "GetMixFormat");
                sb.AppendLine("Saida padrao: " + CoreAudio.FriendlyName(dev));
                sb.AppendLine("Formato: " + WaveFormat.Read(mix));
                sb.AppendLine("No mudo: " + (CoreAudio.GetMute() ? "sim" : "nao"));
                Marshal.FreeCoTaskMem(mix);
                CoreAudio.Release(ac); CoreAudio.Release(dev);
                sb.AppendLine("Pico capturado em 2 s: " + MeasurePeak(2000));
                if (testMute)
                {
                    bool was = CoreAudio.GetMute();
                    CoreAudio.SetMute(true);
                    try { sb.AppendLine("Pico com a saida no mudo: " + MeasurePeak(2000)); }
                    finally { CoreAudio.SetMute(was); }
                }
            }
            catch (Exception e) { sb.AppendLine("ERRO: " + e.Message); }
            return sb.ToString();
        }
    }
}
