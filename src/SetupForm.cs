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
    static class SetupForm
    {
        public static bool Run(Config cfg)
        {
            var f = new Form { Text = "Ponte de Perifericos - configuracao", FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, StartPosition = FormStartPosition.CenterScreen, AutoScaleMode = AutoScaleMode.Font, ClientSize = new Size(460, 330), Font = new Font("Segoe UI", 9f) };
            int y = 12;
            Func<string, Label> lbl = delegate (string t) { var l = new Label { Text = t, Left = 12, Top = y, Width = 436, AutoSize = false, Height = 20 }; f.Controls.Add(l); y += 22; return l; };
            lbl("Este computador e:");
            var rbS = new RadioButton { Text = "O PC que tem o mouse e o teclado (servidor)", Left = 24, Top = y, Width = 420, Checked = true }; f.Controls.Add(rbS); y += 26;
            var rbC = new RadioButton { Text = "O outro computador, que vai ser controlado (cliente)", Left = 24, Top = y, Width = 420 }; f.Controls.Add(rbC); y += 34;
            lbl("Senha (a mesma nos dois computadores):");
            var tbPw = new TextBox { Left = 24, Top = y, Width = 250, Text = cfg.Get("senha", "") }; f.Controls.Add(tbPw); y += 34;
            var lLado = lbl("Onde fica o outro computador em relacao a este PC?");
            var cbLado = new ComboBox { Left = 24, Top = y, Width = 150, DropDownStyle = ComboBoxStyle.DropDownList }; cbLado.Items.AddRange(new object[] { "direita", "esquerda", "cima", "baixo" }); cbLado.SelectedItem = cfg.Get("lado", "direita"); if (cbLado.SelectedIndex < 0) cbLado.SelectedIndex = 0; f.Controls.Add(cbLado); y += 34;
            var lHost = lbl("IP do PC servidor (deixe vazio para encontrar sozinho):");
            var tbHost = new TextBox { Left = 24, Top = y, Width = 250, Text = cfg.Get("host", "") }; f.Controls.Add(tbHost); y += 40;
            var ok = new Button { Text = "Salvar e iniciar", Left = 300, Top = y, Width = 148, Height = 30 }; f.Controls.Add(ok);
            EventHandler sync = delegate { lLado.Enabled = cbLado.Enabled = rbS.Checked; lHost.Enabled = tbHost.Enabled = rbC.Checked; };
            rbS.CheckedChanged += sync; rbC.CheckedChanged += sync; sync(null, null);
            bool saved = false;
            ok.Click += delegate
            {
                if (tbPw.Text.Trim().Length < 4) { MessageBox.Show(f, "A senha precisa ter pelo menos 4 caracteres."); return; }
                cfg.V["modo"] = rbS.Checked ? "servidor" : "cliente";
                cfg.V["senha"] = tbPw.Text.Trim();
                cfg.V["lado"] = (string)cbLado.SelectedItem;
                cfg.V["host"] = tbHost.Text.Trim();
                try { cfg.Save(); } catch (Exception e) { MessageBox.Show(f, "Nao consegui salvar ponte.ini: " + e.Message); return; }
                saved = true; f.Close();
            };
            f.AcceptButton = ok;
            Application.Run(f);
            return saved;
        }
    }
}
