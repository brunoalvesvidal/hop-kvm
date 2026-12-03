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
    static class Tray
    {
        public static Icon Dot(Color c)
        {
            var bmp = new Bitmap(16, 16);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (var b = new SolidBrush(c)) g.FillEllipse(b, 1, 1, 14, 14);
                using (var p = new Pen(Color.FromArgb(60, 60, 60))) g.DrawEllipse(p, 1, 1, 14, 14);
            }
            return Icon.FromHandle(bmp.GetHicon());
        }
        public static readonly Icon Gray = Dot(Color.Silver), Green = Dot(Color.LimeGreen), Blue = Dot(Color.DodgerBlue), Red = Dot(Color.IndianRed);

        public static string Trunc(string s) { return s.Length > 63 ? s.Substring(0, 63) : s; }
    }
}
