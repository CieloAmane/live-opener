using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("live-opener")]
[assembly: AssemblyProduct("live-opener")]
[assembly: AssemblyVersion("0.0.1.0")]
[assembly: AssemblyInformationalVersion("0.01")]
[assembly: TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]

namespace LiveOpener
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            string data = null; bool tray = false;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--tray") tray = true;
                if (args[i] == "--data" && i + 1 < args.Length) data = Path.GetFullPath(args[++i]);
            }
            Store.Init(data);
            if (Store.IsTest) Browser.IgnoreExisting();
            string key = "LiveOpener" + (data == null ? "" : "-" + (uint)data.ToLowerInvariant().GetHashCode());

            bool first;
            using (Mutex mx = new Mutex(true, "Local\\" + key, out first))
            using (EventWaitHandle show = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\" + key + "-show"))
            {
                if (!first) { show.Set(); return; }   // もう動いている → そちらの設定画面を出す
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)12288;
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new TrayApp(show, tray));
                GC.KeepAlive(mx);
            }
        }
    }

    public class TrayApp : ApplicationContext
    {
        public readonly AppCfg Cfg;
        public readonly Dictionary<string, LiveState> States = new Dictionary<string, LiveState>();
        public DateTime? LastCheck;
        public bool Paused;
        public event Action Changed;

        readonly NotifyIcon icon;
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly Control ui = new Control();   // 裏の処理から画面側へ戻すための窓口
        readonly ToolStripMenuItem pauseItem;
        SettingsForm form;
        bool checking, toldTray, toldFail;
        DateTime? failSince, waitUntil;
        public string Problem;   // 今 確認できていない理由（画面に出す）

        public TrayApp(EventWaitHandle show, bool startInTray)
        {
            Cfg = Store.Load();
            IntPtr dummy = ui.Handle;
            Store.Log("起動");

            ContextMenuStrip m = new ContextMenuStrip();
            m.Items.Add("設定を開く", null, delegate { ShowSettings(); });
            m.Items.Add("今すぐ確認", null, delegate { CheckNow(); });
            pauseItem = new ToolStripMenuItem("見張りを一時停止", null, delegate { TogglePause(); });
            m.Items.Add(pauseItem);
            m.Items.Add("記録を見る", null, delegate { try { Process.Start("notepad.exe", "\"" + Store.LogPath + "\""); } catch { } });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("終了", null, delegate { Quit(); });

            icon = new NotifyIcon();
            icon.Icon = AppIcon();
            icon.Text = "live-opener";
            icon.ContextMenuStrip = m;
            icon.Visible = true;
            icon.MouseDoubleClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) ShowSettings(); };

            ThreadPool.RegisterWaitForSingleObject(show, delegate { Ui(ShowSettings); }, null, -1, false);

            SetInterval();
            timer.Tick += delegate { CheckNow(); };
            timer.Start();

            if (Cfg.Started) { Store.Save(Cfg); Store.ApplyAutoStart(Cfg.AutoStart); CheckNow(); }   // 保存で 30 日を過ぎた分が消える
            if (!startInTray || !Cfg.Started) ShowSettings();
        }

        public static Icon AppIcon()
        {
            try { return Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { return SystemIcons.Application; }
        }

        void Ui(Action a) { try { ui.BeginInvoke(a); } catch (InvalidOperationException) { } }
        void Raise() { if (Changed != null) Changed(); }

        public void ShowSettings()
        {
            if (form == null || form.IsDisposed)
            {
                form = new SettingsForm(this);
                form.FormClosed += delegate
                {
                    form = null;
                    if (!toldTray)
                    {
                        toldTray = true;
                        Tell(Cfg.Started ? "裏で見張っています。設定は右下のアイコンから開けます。" : "まだ見張りは始まっていません。右下のアイコンから設定を開けます。");
                    }
                };
                form.Show();
            }
            if (form.WindowState == FormWindowState.Minimized) form.WindowState = FormWindowState.Normal;
            form.Activate();
        }

        void Tell(string s) { icon.ShowBalloonTip(6000, "live-opener", s, ToolTipIcon.None); }

        public void Begin()
        {
            Cfg.Started = true;
            Store.Save(Cfg);
            Store.ApplyAutoStart(Cfg.AutoStart);
            CheckNow();
        }

        // 同意を外した時
        public void StopWatching()
        {
            Cfg.Started = false;
            Store.Save(Cfg);
            Store.ApplyAutoStart(false);
            States.Clear(); LastCheck = null; Problem = null;
            Raise();
        }

        void SetInterval()
        {
            int n = 0;
            foreach (ChannelCfg c in Cfg.Channels) if (c.Enabled) n++;
            int sec = Store.IsTest ? Cfg.IntervalSec : Math.Max(Cfg.IntervalSec, YouTubeApi.SafeInterval(n));
            if (timer.Interval != sec * 1000) timer.Interval = sec * 1000;
        }

        public YouTubeApi Api() { return new YouTubeApi(Cfg.ApiBase, Cfg.GetKey()); }
        public void Retry() { waitUntil = null; CheckNow(); }

        void TogglePause()
        {
            Paused = !Paused;
            pauseItem.Text = Paused ? "見張りを再開" : "見張りを一時停止";
            icon.Text = Paused ? "live-opener（一時停止中）" : "live-opener";
            Store.Log(Paused ? "一時停止" : "再開");
            Raise();
            if (!Paused) CheckNow();
        }

        public void CheckNow()
        {
            if (checking || Paused || !Cfg.Started || !Cfg.Consented) return;
            if (waitUntil.HasValue && DateTime.Now < waitUntil.Value) return;
            SetInterval();
            List<ChannelInfo> chans = new List<ChannelInfo>();
            List<string> stale = new List<string>();
            foreach (ChannelCfg c in Cfg.Channels)
            {
                if (!c.Enabled) continue;
                ChannelInfo i = new ChannelInfo(); i.Id = c.ChannelId; i.UploadsId = c.UploadsId; chans.Add(i);
                if (string.IsNullOrEmpty(c.UploadsId) || Store.Now() - c.InfoAt > 7 * 86400) stale.Add(c.ChannelId);
            }
            if (chans.Count == 0) return;
            checking = true;
            YouTubeApi api = Api();
            ThreadPool.QueueUserWorkItem(delegate
            {
                Dictionary<string, LiveState> r = null; Exception err = null;
                List<ChannelInfo> fresh = new List<ChannelInfo>();
                try
                {
                    for (int i = 0; i < stale.Count; i += 50)
                        fresh.AddRange(api.Channels("id=" + string.Join(",", stale.GetRange(i, Math.Min(50, stale.Count - i)).ToArray())));
                    foreach (ChannelInfo f in fresh) foreach (ChannelInfo c in chans) if (c.Id == f.Id) c.UploadsId = f.UploadsId;
                    chans.RemoveAll(delegate(ChannelInfo c) { return string.IsNullOrEmpty(c.UploadsId); });
                    r = api.Check(chans);
                }
                catch (Exception ex) { err = ex; }
                Ui(delegate { checking = false; Remember(fresh); if (err != null) Failed(err); else Apply(r); });
            });
        }

        void Remember(List<ChannelInfo> fresh)
        {
            if (fresh.Count == 0) return;
            foreach (ChannelInfo f in fresh) foreach (ChannelCfg c in Cfg.Channels)
                if (c.ChannelId == f.Id) { c.Name = f.Name; c.UploadsId = f.UploadsId; c.InfoAt = Store.Now(); }
            Store.Save(Cfg);
        }

        void Failed(Exception ex)
        {
            ApiException api = ex as ApiException;
            if (api != null && api.Quota) waitUntil = DateTime.Now.AddMinutes(15);
            if (Problem != ex.Message) Store.Log("確認できない: " + ex.Message);
            Problem = ex.Message;
            if (failSince == null) failSince = DateTime.Now;
            bool needsHand = api != null && api.Code != "network" && api.Code != "badResponse";
            if (!toldFail && (needsHand || DateTime.Now - failSince.Value > TimeSpan.FromMinutes(15)))
            {
                toldFail = true;   // 黙って止まったままにしない
                Tell("配信を確認できていません: " + ex.Message);
            }
            Raise();
        }

        void Apply(Dictionary<string, LiveState> r)
        {
            LastCheck = DateTime.Now;
            if (Problem != null) Store.Log("確認できるようになった");
            Problem = null; failSince = null; toldFail = false;
            foreach (KeyValuePair<string, LiveState> kv in r)
            {
                LiveState old;
                if (!States.TryGetValue(kv.Key, out old) || old.Kind != kv.Value.Kind) Store.Log(kv.Key + ": " + StateText(kv.Value));
                States[kv.Key] = kv.Value;
            }
            if (!Paused && Cfg.Consented)
                foreach (ChannelCfg c in new List<ChannelCfg>(Cfg.Channels))
                {
                    LiveState s;
                    if (!c.Enabled || !r.TryGetValue(c.ChannelId, out s)) continue;
                    foreach (LiveVideo v in s.Lives) if (!Cfg.HasOpened(v.Id)) OpenLive(c, v);
                }
            Raise();
        }

        void OpenLive(ChannelCfg c, LiveVideo v)
        {
            Cfg.MarkOpened(v.Id);   // 先に記録する。途中で落ちても何度も開かない
            Store.Save(Cfg);
            Store.Log("配信を開く: " + v.Id);
            string name = c.Name;
            RunOpen(Cfg.WatchBase + "/watch?v=" + v.Id, v.Title, c.MonitorId, c.Mode, Cfg.ChromeArgs, delegate(OpenResult r)
            {
                if (r == OpenResult.AlreadyShowing) Store.Log("もう表示中なので開かなかった");
                else if (r != OpenResult.Opened)
                {
                    Cfg.Unmark(v.Id);
                    Store.Save(Cfg);
                    Tell(name + " の配信が始まりましたが、" + (r == OpenResult.NoChrome ? "Chrome が見つかりません。" : "Chrome を開けませんでした。"));
                }
            });
        }

        // 設定画面の「試しに開く」。配信中ならその配信、なければチャンネルのページ
        public void TryOpen(ChannelCfg c, Action done)
        {
            LiveState s;
            bool live = States.TryGetValue(c.ChannelId, out s) && s.Kind == LiveKind.Live;
            string url = live ? Cfg.WatchBase + "/watch?v=" + s.Lives[0].Id : Cfg.WatchBase + "/channel/" + c.ChannelId;
            // 配信がない時は動画が無いので全画面にはできない
            RunOpen(url, "", c.MonitorId, live ? c.Mode : "max", Cfg.ChromeArgs, delegate(OpenResult r)
            {
                if (r == OpenResult.NoChrome) Tell("Chrome が見つかりません。");
                done();
            });
        }

        void RunOpen(string url, string title, string mon, string mode, string extra, Action<OpenResult> done)
        {
            Thread t = new Thread(delegate()
            {
                OpenResult r = Browser.Open(url, title, mon, mode, extra);
                Ui(delegate { done(r); });
            });
            t.IsBackground = true;
            t.Start();
        }

        public static string StateText(LiveState s)
        {
            switch (s.Kind)
            {
                case LiveKind.Live: return "配信中";
                case LiveKind.Waiting: return "待機所" + (s.StartAt.HasValue ? "（" + s.StartAt.Value.ToString("M/d HH:mm") + " 予定）" : "");
                case LiveKind.None: return "配信なし";
                default: return "確認できていません";
            }
        }

        void Quit()
        {
            Store.Log("終了");
            icon.Visible = false;
            icon.Dispose();
            timer.Stop();
            ExitThread();
        }
    }
}
