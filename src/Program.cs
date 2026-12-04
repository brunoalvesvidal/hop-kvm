// Ponte de Perifericos - compartilha mouse e teclado entre dois computadores Windows pela rede.
// Servidor: o PC que tem o mouse/teclado fisicos. Cliente: o outro computador (notebook).
// Compila com o csc do .NET Framework 4 (ja vem no Windows): ver build.bat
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
    static class Program
    {
        public const string Versao = "1.2.1";
        public static Config Cfg;

        [STAThread]
        static int Main(string[] args)
        {
            Native.EnableDpiAwareness();
            string exeDir = AppDomain.CurrentDomain.BaseDirectory;
            Cfg = Config.Load(Path.Combine(exeDir, "ponte.ini"), args);
            Log.Init(Cfg.Get("log", Path.Combine(exeDir, "ponte.log")));
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            string modo = Cfg.Get("modo", "").ToLowerInvariant();
            if (modo == "diag-audio")
            {
                // Ponte.exe modo=diag-audio [mudo=1] [silencioso=1]: mostra a saida de som e mede o que esta tocando
                string r = AudioDiag.Run(Cfg.GetBool("mudo"));
                Log.W("Diagnostico de audio:\r\n{0}", r);
                if (!Cfg.GetBool("silencioso")) MessageBox.Show(r, "Ponte de Perifericos - diagnostico de audio");
                return 0;
            }
            if (modo != "servidor" && modo != "cliente")
            {
                if (!SetupForm.Run(Cfg)) return 1;
                modo = Cfg.Get("modo", "").ToLowerInvariant();
            }
            if (Cfg.Get("senha", "").Length < 4)
            {
                MessageBox.Show("Defina uma senha (minimo 4 caracteres) em ponte.ini (senha=...).", "Ponte de Perifericos");
                return 1;
            }

            bool created;
            var mutex = new Mutex(true, "Local\\PontePerifericos_" + modo + "_" + Cfg.Get("porta", "24800"), out created);
            if (!created)
            {
                Log.W("Ja existe uma instancia em execucao ({0}); saindo.", modo);
                return 2;
            }
            Log.W("=== Ponte de Perifericos {0} iniciando em modo {1} ===", Versao, modo);
            try
            {
                if (modo == "servidor") new Server(Cfg).Run();
                else new Client(Cfg).Run();
            }
            catch (Exception e)
            {
                Log.W("ERRO FATAL: {0}", e);
                return 3;
            }
            GC.KeepAlive(mutex);
            return 0;
        }
    }
}
