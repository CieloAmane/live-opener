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
[assembly: AssemblyVersion("1.3.0.0")]
[assembly: AssemblyInformationalVersion(LiveOpener.Updater.Current)]
[assembly: TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]

namespace LiveOpener
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length == 1 && args[0] == "--check") return 0;   // 更新の前に「この PC で動くか」だけを見る
            string data = null; bool tray = false, updated = false;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--tray") tray = true;
                if (args[i] == "--after" && i + 1 < args.Length) { updated = true; WaitExit(args[++i]); }
                else if (args[i] == "--data" && i + 1 < args.Length) data = Path.GetFullPath(args[++i]);
            }
            Store.Init(data);
            if (Store.IsTest) Browser.IgnoreExisting();
            string key = "LiveOpener" + (data == null ? "" : "-" + (uint)data.ToLowerInvariant().GetHashCode());

            bool first;
            using (Mutex mx = new Mutex(true, "Local\\" + key, out first))
            using (EventWaitHandle show = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\" + key + "-show"))
            {
                if (!first) { show.Set(); return 0; }   // もう動いている → そちらの設定画面を出す
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)12288;
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new TrayApp(show, tray, updated));
                GC.KeepAlive(mx);
                return 0;
            }
        }

        // 更新の直後は、前の版が終わるのを待つ
        static void WaitExit(string pid)
        {
            int n;
            if (!int.TryParse(pid, out n)) return;
            try { using (Process p = Process.GetProcessById(n)) p.WaitForExit(20000); } catch (ArgumentException) { } catch (System.ComponentModel.Win32Exception) { }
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
        readonly ToolStripMenuItem pauseItem, updateItem;
        SettingsForm form;
        bool checking, toldTray, toldFail;
        DateTime? failSince, waitUntil;
        public string Problem;   // 今 確認できていない理由（画面に出す）

        public UpdateInfo NewVersion;                  // 見つかった新しい版
        public bool UpdateChecking, Updating;
        public string UpdateNote = "", UpdateError;    // 設定画面に出す
        DateTime nextUpdateCheck = DateTime.MinValue;
        string toldVersion;
        int opening;
        readonly HashSet<string> rung = new HashSet<string>();   // 合図を鳴らし終えた配信。Chrome を開けずに何度もやり直す時も、鳴らすのは 1 回
        readonly Dictionary<string, DateTime> infoAsked = new Dictionary<string, DateTime>();   // 消えたチャンネルを毎分 聞き直さない

        public TrayApp(EventWaitHandle show, bool startInTray, bool updated)
        {
            Cfg = Store.Load();
            IntPtr dummy = ui.Handle;
            Store.Log("起動 " + Updater.Current);

            ContextMenuStrip m = new ContextMenuStrip();
            m.Items.Add("設定を開く", null, delegate { ShowSettings(); });
            m.Items.Add("今すぐ確認", null, delegate { CheckNow(); });
            pauseItem = new ToolStripMenuItem("見張りを一時停止", null, delegate { TogglePause(); });
            m.Items.Add(pauseItem);
            updateItem = new ToolStripMenuItem("", null, delegate { DoUpdate(); });
            updateItem.Visible = false;
            m.Items.Add(updateItem);
            m.Items.Add("記録を見る", null, delegate { try { Process.Start(Path.Combine(Environment.SystemDirectory, "notepad.exe"), "\"" + Store.LogPath + "\""); } catch (Exception ex) { Tell("記録を開けませんでした。" + ex.Message); } });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("終了", null, delegate { Quit(); });

            icon = new NotifyIcon();
            icon.Icon = AppIcon();
            icon.Text = "live-opener";
            icon.ContextMenuStrip = m;
            icon.Visible = true;
            icon.BalloonTipClicked += delegate { ShowSettings(); };
            icon.MouseDoubleClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) ShowSettings(); };

            ThreadPool.RegisterWaitForSingleObject(show, delegate { Ui(ShowSettings); }, null, -1, false);

            SetInterval();
            timer.Tick += delegate { CheckNow(); AutoCheckUpdate(); };
            timer.Start();

            if (Cfg.Started) { Store.Save(Cfg); Store.ApplyAutoStart(Cfg.AutoStart); CheckNow(); }   // 保存で 30 日を過ぎた分が消える
            if (!startInTray || !Cfg.Started) ShowSettings();
            if (updated) { Store.Log(Updater.Current + " に更新した"); if (startInTray) Tell(Updater.Current + " に更新しました。"); }
            Updater.CleanUp();
            AutoCheckUpdate();
        }

        static Icon appIcon;
        public static Icon AppIcon()
        {
            if (appIcon == null) try { appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { appIcon = SystemIcons.Application; }
            return appIcon;
        }

        // 1 日 1 回。つながらなかった時は 1 時間後にもう一度
        void AutoCheckUpdate() { if (Cfg.Started && DateTime.Now >= nextUpdateCheck) CheckUpdate(false); }

        public void CheckUpdate(bool byHand)
        {
            if (UpdateChecking || Updating) return;
            UpdateChecking = true;
            nextUpdateCheck = DateTime.Now.AddHours(1);
            Updater up = new Updater(Cfg.UpdateBase);
            ThreadPool.QueueUserWorkItem(delegate
            {
                UpdateInfo u = null; string err = null;
                try { u = up.Latest(); } catch (Exception ex) { err = ex.Message; }
                Ui(delegate
                {
                    UpdateChecking = false;
                    if (err != null) { Store.Log("新しい版を確認できない: " + err); if (byHand) UpdateError = err; Raise(); return; }
                    nextUpdateCheck = DateTime.Now.AddHours(24);
                    NewVersion = u;
                    UpdateNote = u == null && byHand ? "最新です" : "";
                    updateItem.Visible = u != null;
                    if (u != null)
                    {
                        updateItem.Text = "新しい版 " + u.Version + " に更新する";
                        if (toldVersion != u.Version) { toldVersion = u.Version; Store.Log("新しい版がある: " + u.Version); if (form == null) Tell("新しい版 " + u.Version + " があります。設定画面から更新できます。"); }
                    }
                    Raise();
                });
            });
            Raise();
        }

        public void DoUpdate()
        {
            if (NewVersion == null || Updating) return;
            Updating = true;
            updateItem.Enabled = false;
            Raise();
            UpdateInfo u = NewVersion; Updater up = new Updater(Cfg.UpdateBase);
            ThreadPool.QueueUserWorkItem(delegate
            {
                string exe = null, err = null;
                try { exe = up.Download(u, Updater.Dir, true); } catch (Exception ex) { err = ex.Message; }
                Ui(delegate
                {
                    if (err == null && opening > 0) err = "配信を開いている途中です。少し待ってから、もう一度押してください";
                    if (err == null)
                        try
                        {
                            Updater.SwapAndStart(exe, "--after " + Process.GetCurrentProcess().Id + (form == null ? " --tray" : "") + (Store.IsTest ? " --data \"" + Store.Dir + "\"" : ""));
                            Quit();
                            return;
                        }
                        catch (Exception ex) { err = ex.Message; }
                    Updating = false;
                    updateItem.Enabled = true;
                    Store.Log("更新できなかった: " + err);
                    if (form == null) Tell("更新できませんでした。" + err); else UpdateError = "更新できませんでした。" + err;
                    Raise();
                });
            });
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

        // 画面に出す確認の間隔。オン・オフや追加・削除のすぐ後でも、実際の間隔とずれないように決め直してから読む
        public string Every()
        {
            SetInterval();
            int sec = timer.Interval / 1000;
            string t = EveryText(sec);
            return sec > Cfg.IntervalSec ? "\n約 " + t + "おき（チャンネルが多いため）" : "（約 " + t + "おき）";
        }
        // 10 秒単位に丸める
        public static string EveryText(int sec)
        {
            if (sec < 60) return sec + " 秒";
            int t = (sec + 5) / 10 * 10;
            return t / 60 + " 分" + (t % 60 == 0 ? "" : " " + t % 60 + " 秒");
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
                DateTime at;
                bool old = string.IsNullOrEmpty(c.UploadsId) || c.IconUrl == null || Store.Now() - c.InfoAt > 7 * 86400;
                if (old && !(infoAsked.TryGetValue(c.ChannelId, out at) && DateTime.Now - at < TimeSpan.FromDays(1))) stale.Add(c.ChannelId);
                if (!c.Enabled) continue;
                ChannelInfo i = new ChannelInfo(); i.Id = c.ChannelId; i.UploadsId = c.UploadsId; chans.Add(i);
            }
            if (chans.Count == 0 && stale.Count == 0) return;
            checking = true;
            YouTubeApi api = Api();
            ThreadPool.QueueUserWorkItem(delegate
            {
                Dictionary<string, LiveState> r = null; Exception err = null;
                List<ChannelInfo> fresh = new List<ChannelInfo>(); bool asked = false;
                try
                {
                    for (int i = 0; i < stale.Count; i += 50)
                        fresh.AddRange(api.Channels("id=" + string.Join(",", stale.GetRange(i, Math.Min(50, stale.Count - i)).ToArray())));
                    asked = true;
                    foreach (ChannelInfo f in fresh) foreach (ChannelInfo c in chans) if (c.Id == f.Id) c.UploadsId = f.UploadsId;
                    chans.RemoveAll(delegate(ChannelInfo c) { return string.IsNullOrEmpty(c.UploadsId); });
                    r = api.Check(chans);
                }
                catch (Exception ex) { err = ex; }
                Ui(delegate { checking = false; if (asked) foreach (string id in stale) infoAsked[id] = DateTime.Now; Remember(fresh); if (err != null) Failed(err); else Apply(r); });
            });
        }

        void Remember(List<ChannelInfo> fresh)
        {
            if (fresh.Count == 0) return;
            foreach (ChannelInfo f in fresh) foreach (ChannelCfg c in Cfg.Channels)
                if (c.ChannelId == f.Id) { c.Name = f.Name; c.UploadsId = f.UploadsId; c.IconUrl = f.IconUrl; c.InfoAt = Store.Now(); }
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
            bool ring = false;
            if (!Paused && Cfg.Consented)
                foreach (ChannelCfg c in new List<ChannelCfg>(Cfg.Channels))
                {
                    LiveState s;
                    if (!c.Enabled || !r.TryGetValue(c.ChannelId, out s)) continue;
                    foreach (LiveVideo v in s.Lives) if (!Cfg.HasOpened(v.Id))
                    {
                        if (rung.Add(v.Id))
                        {
                            if (Chime.Fresh(v.StartedAt, DateTime.Now, timer.Interval / 1000)) ring = true;
                            else if (Cfg.Chime != "") Store.Log("始まってから時間がたっているので合図は鳴らさない: " + v.Id);
                        }
                        OpenLive(c, v);
                    }
                    bool changed;
                    List<LiveVideo> frames = Cfg.FramesToOpen(c, s, DateTime.Now, out changed);
                    if (changed) Store.Save(Cfg);   // 先に記録する。途中で落ちても何度も開かない
                    foreach (LiveVideo v in frames) OpenFrame(c, v);
                }
            if (ring && Cfg.Chime != "") { Store.Log("合図を鳴らす"); Chime.Play(Cfg.Chime, Cfg.ChimeVol, null); }   // 同時に何本始まっても 1 回
            Raise();
        }

        void OpenLive(ChannelCfg c, LiveVideo v)
        {
            Cfg.MarkOpened(v.Id);   // 先に記録する。途中で落ちても何度も開かない
            Store.Save(Cfg);
            FrameItem f = Cfg.FindFrame(v.Id);   // 枠で開いた後に題名が変わっていても、同じ配信の窓だと分かるように、枠の時の題名でも探す
            OpenVideo(c, v, f == null ? "" : f.Title, "配信を開く: ", " の配信が始まりましたが、", delegate { Cfg.Unmark(v.Id); });
        }

        void OpenFrame(ChannelCfg c, LiveVideo v)
        {
            OpenVideo(c, v, "", "枠を開く: ", " の枠を開く時間ですが、", delegate { Cfg.ForgetFrame(v.Id); });
        }

        void OpenVideo(ChannelCfg c, LiveVideo v, string oldTitle, string log, string told, Action undo)
        {
            Store.Log(log + v.Id);
            string name = c.Name;
            RunOpen(Cfg.WatchBase + "/watch?v=" + v.Id, new string[] { v.Title, oldTitle }, c.MonitorId, c.Mode, Cfg.ChromeArgs, delegate(OpenResult r)
            {
                if (r == OpenResult.AlreadyShowing) Store.Log("もう開いているので開かなかった: " + v.Id);
                else if (r != OpenResult.Opened)
                {
                    undo();
                    Store.Save(Cfg);
                    Tell(name + told + (r == OpenResult.NoChrome ? "Chrome が見つかりません。" : "Chrome を開けませんでした。"));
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
            RunOpen(url, new string[0], c.MonitorId, live ? c.Mode : "max", Cfg.ChromeArgs, delegate(OpenResult r)
            {
                if (r == OpenResult.NoChrome) Tell("Chrome が見つかりません。");
                done();
            });
        }

        void RunOpen(string url, string[] titles, string mon, string mode, string extra, Action<OpenResult> done)
        {
            opening++;
            Thread t = new Thread(delegate()
            {
                OpenResult r = Browser.Open(url, titles, mon, mode, extra, Cfg.Front);
                Ui(delegate { opening--; done(r); });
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
