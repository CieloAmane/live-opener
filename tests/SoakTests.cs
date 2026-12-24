using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace LiveOpener
{
    // 使い方: build\tests.exe soak   → 1 週間分（10,080 回）の確認を待ち時間なしで続けて、重くならないかを測る
    // 設定画面を何度も開け閉めするので、画面がちらつく
    static class SoakTests
    {
        [DllImport("user32.dll")] static extern int GetGuiResources(IntPtr h, int kind);
        const int Port = 18766, Day = 1440;
        static readonly string Base = "http://localhost:" + Port;
        static TrayApp app;
        static int checks;

        // 計測に混ざらないよう、応答する側は別のプロセスにする
        public static int Server()
        {
            HttpListener l = new HttpListener(); l.Prefixes.Add(Base + "/"); l.Start();
            byte[] png;
            using (Bitmap b0 = new Bitmap(88, 88)) using (MemoryStream m = new MemoryStream())
            {
                using (Graphics g = Graphics.FromImage(b0)) g.Clear(Color.Orange);
                b0.Save(m, System.Drawing.Imaging.ImageFormat.Png); png = m.ToArray();
            }
            for (int n = 0; ; )
            {
                HttpListenerContext c = l.GetContext();
                string p = c.Request.Url.AbsolutePath, b;
                if (p == "/quit") { c.Response.Close(); return 0; }
                if (p == "/icon") { c.Response.OutputStream.Write(png, 0, png.Length); c.Response.Close(); continue; }
                if (p == "/playlistItems")
                {
                    n++;
                    StringBuilder sb = new StringBuilder("{\"items\":[");
                    for (int i = 0; i < 50; i++) sb.Append(i == 0 ? "" : ",").Append("{\"contentDetails\":{\"videoId\":\"V" + ((n / 100 + i) % 1000000).ToString("D10") + "\"}}");
                    b = n % 50 == 49 ? "<html>" : sb + "]}";   // ときどき壊れた応答を返して、失敗と復帰も通す
                }
                else if (p == "/videos")
                {
                    StringBuilder sb = new StringBuilder("{\"items\":[");
                    for (int i = 0; i < 50; i++) sb.Append(i == 0 ? "" : ",").Append("{\"id\":\"V" + ((n / 100 + i) % 1000000).ToString("D10") + "\",\"snippet\":{\"title\":\"とても長い題名の配信アーカイブ 【雑談】 その " + i + "\",\"liveBroadcastContent\":\"" + (i == 0 && n % 200 < 60 ? "upcoming" : "none") + "\"}}");
                    b = sb + "]}";
                }
                else b = "{\"items\":[{\"id\":\"UC" + new string('a', 22) + "\",\"snippet\":{\"title\":\"試験チャンネル\",\"thumbnails\":{\"default\":{\"url\":\"" + Base + "/icon\"}}},\"contentDetails\":{\"relatedPlaylists\":{\"uploads\":\"UUtest\"}}}]}";
                byte[] d = Encoding.UTF8.GetBytes(b);
                c.Response.OutputStream.Write(d, 0, d.Length); c.Response.Close();
            }
        }

        static long[] Sample(string name)
        {
            for (int i = 0; i < 2; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); }
            return Show(name);
        }
        static long[] Show(string name)
        {
            using (Process p = Process.GetCurrentProcess())
            {
                long[] v = { p.PrivateMemorySize64 / 1024, GC.GetTotalMemory(false) / 1024, p.HandleCount, GetGuiResources(p.Handle, 0), GetGuiResources(p.Handle, 1), p.Threads.Count, (long)p.TotalProcessorTime.TotalMilliseconds };
                Console.WriteLine(string.Format("{0,-22} メモリ {1,7:N0} KB  うちデータ {2,6:N0} KB  ハンドル {3,4}  絵の部品 {4,4}  窓の部品 {5,4}  スレッド {6,3}  CPU {7,7:N0} ms", name, v[0], v[1], v[2], v[3], v[4], v[5], v[6]));
                return v;
            }
        }

        static void RunChecks(int n)
        {
            int goal = checks + n;
            Stopwatch w = Stopwatch.StartNew();
            app.CheckNow();
            while (checks < goal && w.Elapsed.TotalSeconds < 300) { Application.DoEvents(); Thread.Sleep(0); }
            if (checks < goal) throw new Exception("確認が進まない: " + checks + "/" + goal);
        }

        static void Pump(int ms) { Stopwatch w = Stopwatch.StartNew(); while (w.ElapsedMilliseconds < ms) { Application.DoEvents(); Thread.Sleep(1); } }

        public static int Run()
        {
            string dir = Path.Combine(Path.GetTempPath(), "live-opener-soak"); if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Store.Init(dir); Application.EnableVisualStyles();
            AppCfg c = new AppCfg(); c.ApiBase = c.UpdateBase = Base; c.Started = c.Consented = true; c.IntervalSec = 86400; c.SetKey("TEST");
            ChannelCfg ch = new ChannelCfg(); ch.ChannelId = "UC" + new string('a', 22); ch.Name = "試験チャンネル"; c.Channels.Add(ch);
            Store.Save(c);
            ProcessStartInfo si = new ProcessStartInfo(Application.ExecutablePath, "soak-server"); si.UseShellExecute = false; si.CreateNoWindow = true;
            using (Process srv = Process.Start(si))
            using (EventWaitHandle show = new EventWaitHandle(false, EventResetMode.AutoReset))
                try
                {
                    Thread.Sleep(700);
                    app = new TrayApp(show, true, false);
                    foreach (string f in new string[] { "toldTray", "toldFail" }) typeof(TrayApp).GetField(f, BindingFlags.NonPublic | BindingFlags.Instance).SetValue(app, true);   // 通知は出さない
                    bool go = true;
                    Dictionary<string, DateTime> asked = (Dictionary<string, DateTime>)typeof(TrayApp).GetField("infoAsked", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(app);
                    app.Changed += delegate { checks++; if (checks % Day == 0) { app.Cfg.Channels[0].InfoAt = 0; asked.Clear(); } if (go) app.CheckNow(); };
                    RunChecks(Day);
                    long[] a = Sample("1 日分のあと"), b = a;
                    for (int d = 2; d <= 7; d++) { RunChecks(Day); Show("  片付け前"); b = Sample(d + " 日分のあと"); }
                    double cpu = (b[6] - a[6]) / (6.0 * Day);
                    go = false; Pump(300);

                    // 12 件にして、開くたびに違うアイコンを取らせる（実際は 1 度取ったら使い回すので、これより軽い）
                    for (int k = 1; k < 12; k++) { ChannelCfg x = new ChannelCfg(); x.ChannelId = "UC" + new string((char)('a' + k), 22); x.Name = "試験チャンネル " + k; x.Enabled = false; app.Cfg.Channels.Add(x); }
                    int icons = 0;
                    long[] e = null, g = null;
                    MethodInfo close = typeof(TrayApp).GetMethod("ShowSettings");
                    for (int i = 1; i <= 300; i++)
                    {
                        for (int k = 0; k < 12; k++) app.Cfg.Channels[k].IconUrl = Base + "/icon?" + i + "-" + k;
                        close.Invoke(app, null);
                        Form f = Application.OpenForms[0]; f.Refresh(); Pump(40);
                        for (int k = 0; k < 12; k++) for (int px = 24; px <= 96; px++) if (ChannelIcon.Cached(app.Cfg.Channels[k].IconUrl, px) != null) icons++;
                        f.Close(); Application.DoEvents();
                        if (i == 100) e = Sample("設定画面 100 回");   // 100 回くらいまでは、Windows 側の部品が出そろうまで増える
                        if (i == 300) { Show("  片付け前"); g = Sample("設定画面 300 回"); }
                    }
                    Console.WriteLine("1 回の確認に使う CPU: " + cpu.ToString("0.00") + " ミリ秒 / log.txt " + new FileInfo(Store.LogPath).Length / 1024 + " KB / 出したアイコン " + icons);
                    bool ok = icons > 1000 && b[1] - a[1] < 500 && b[0] - a[0] < 10000 && b[2] - a[2] < 30 && b[3] - a[3] < 10 && b[4] - a[4] < 10 && b[5] - a[5] < 10
                        && g[1] - e[1] < 500 && g[2] - e[2] < 30 && g[3] - e[3] < 20 && g[4] - e[4] < 20;
                    Console.WriteLine(ok ? "PASS 増え続けるものは無い" : "FAIL 増え続けるものがある");
                    return ok ? 0 : 1;
                }
                finally { try { using (WebRequest.Create(Base + "/quit").GetResponse()) { } } catch (WebException) { } if (!srv.WaitForExit(2000)) srv.Kill(); }
        }
    }
}
