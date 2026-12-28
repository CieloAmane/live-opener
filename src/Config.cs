using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace LiveOpener
{
    public class ChannelCfg
    {
        public string Name;
        public string ChannelId;
        public string MonitorId;   // 空 = メイン画面
        public string Mode;        // "max" = 最大化 / "full" = 動画を全画面
        public bool Enabled;
        public int When;           // 配信の開始のほかに、いつ開くか。0 = 開始の時だけ / AtFrame = 枠（待機所）が立った時も / 1 以上 = 予定の何分前にも
        public bool FramesKnown;   // もう立っている枠を覚え終わったか。AtFrame の時は、覚え終わってから立った枠だけを開く
        public const int AtFrame = -1;
        public string UploadsId;   // アップロード一覧の ID（API から取る）
        public string IconUrl;     // アイコンの場所（API から取る）。null = まだ聞いていない
        public long InfoAt;        // 名前・アイコン・UploadsId を取った時刻（7 日ごとに取り直す）
        public static bool ValidId(string id) { return System.Text.RegularExpressions.Regex.IsMatch(id ?? "", "^UC[A-Za-z0-9_-]{22}\\z"); }
        public ChannelCfg() { UploadsId = ""; Name = ""; ChannelId = ""; MonitorId = ""; Mode = "max"; Enabled = true; }
    }

    public class OpenedItem { public string Id; public long At; }
    public class FrameItem { public string Id; public string Title; public long At; public long TitleAt; public bool Opened; }

    public class AppCfg
    {
        public List<ChannelCfg> Channels;
        public List<OpenedItem> Opened;    // 開いた配信（同じ配信を二度開かない）。30 日で消す
        public List<FrameItem> Frames;     // 見つけた枠と、その時の題名。30 日で消す（立っている間は残す）
        public string Chime;               // 配信が始まった時の合図。"" = 鳴らさない / "bell" = 通知音 / "zunda" = ずんだもんの声
        public int ChimeVol;               // 合図の音量（10〜100 %）
        public bool Front;                 // もう開いている配信は、そのタブを選んだ画面の手前に出す
        public string KeyProtected;    // API キー。この PC のこのユーザーでしか読めない形で保存する
        public bool Consented;         // 規約と「自動で開いて再生すること」への同意
        public bool AutoStart;
        public bool Started;           // 最初の設定が終わったか
        public int IntervalSec;
        public string ApiBase, WatchBase, UpdateBase;   // 試験の時だけ設定ファイルの値を使う
        public string ChromeArgs;      // 試験用。ふだんは空

        public AppCfg()
        {
            Channels = new List<ChannelCfg>();
            Opened = new List<OpenedItem>();
            Frames = new List<FrameItem>();
            Chime = ""; ChimeVol = 50;
            KeyProtected = "";
            AutoStart = true;
            Started = false;
            IntervalSec = 60;
            ApiBase = DefaultApi;
            WatchBase = DefaultWatch;
            UpdateBase = Updater.DefaultBase;
            ChromeArgs = "";
        }
        public const string DefaultApi = "https://www.googleapis.com/youtube/v3", DefaultWatch = "https://www.youtube.com";

        // 初回の設定。exe の隣に preset.json があれば、そこに書いたチャンネルを最初から入れておく
        public static AppCfg Default()
        {
            AppCfg c = new AppCfg();
            string p = Path.Combine(System.Windows.Forms.Application.StartupPath, "preset.json");
            if (!File.Exists(p)) return c;
            try
            {
                AppCfg pre = new JavaScriptSerializer().Deserialize<AppCfg>(File.ReadAllText(p, Encoding.UTF8));
                foreach (ChannelCfg ch in pre.Channels)
                    if (ChannelCfg.ValidId(ch.ChannelId)) c.Channels.Add(ch);
            }
            catch (Exception ex) { Store.Log("preset.json が読めない: " + ex.Message); }
            return c;
        }

        public bool HasOpened(string id)
        {
            foreach (OpenedItem o in Opened) if (o.Id == id) return true;
            return false;
        }
        public void MarkOpened(string id)
        {
            OpenedItem o = new OpenedItem(); o.Id = id; o.At = Store.Now(); Opened.Add(o);
        }
        public void Unmark(string id) { Opened.RemoveAll(delegate(OpenedItem o) { return o.Id == id; }); }

        public FrameItem FindFrame(string id) { return Frames.Find(delegate(FrameItem f) { return f.Id == id; }); }
        public void ForgetFrame(string id) { Frames.RemoveAll(delegate(FrameItem f) { return f.Id == id; }); }

        // 立っている枠のうち、今開く物を返す。見つけた枠は、開かない物も覚えておく
        // （AtFrame では開かない枠 = 前から立っていた枠・フリーチャットのような遠い先の枠。半日以上前の予定の枠は、どの設定でも開かない）
        public List<LiveVideo> FramesToOpen(ChannelCfg c, LiveState s, DateTime now, out bool changed)
        {
            List<LiveVideo> open = new List<LiveVideo>();
            changed = false;
            if (c.When == 0 || s.Kind == LiveKind.Unknown) return open;   // 確かめられなかった回を「枠は無い」と数えない
            foreach (LiveVideo v in s.Frames)
            {
                FrameItem f = FindFrame(v.Id);
                bool isNew = f == null;
                long t = Store.Now();
                if (isNew)
                {
                    f = new FrameItem(); f.Id = v.Id; f.Title = v.Title; f.At = f.TitleAt = t;
                    Frames.Add(f); changed = true;
                }
                else if (t - f.At > 86400)
                {
                    f.At = t; changed = true;
                    if (t - f.TitleAt > 25 * 86400) { f.Title = v.Title; f.TitleAt = t; }   // YouTube から取った題名を 30 日より長く持たない
                }
                if (f.Opened || (v.StartAt.HasValue && v.StartAt.Value < now.AddHours(-12))) continue;
                bool go = c.When > 0
                    ? v.StartAt.HasValue && v.StartAt.Value <= now.AddMinutes(c.When)
                    : isNew && c.FramesKnown && (!v.StartAt.HasValue || v.StartAt.Value < now.AddDays(30));
                if (!go) continue;
                f.Opened = true; f.Title = v.Title; f.TitleAt = t; changed = true;
                open.Add(v);
            }
            if (!c.FramesKnown) { c.FramesKnown = true; changed = true; }
            return open;
        }

        public string GetKey()
        {
            if (string.IsNullOrEmpty(KeyProtected)) return "";
            try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(KeyProtected), null, DataProtectionScope.CurrentUser)); }
            catch (Exception) { return ""; }   // 別の PC から設定ファイルを写した時など
        }
        public void SetKey(string k)
        {
            KeyProtected = string.IsNullOrEmpty(k) ? "" : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(k), null, DataProtectionScope.CurrentUser));
        }
    }

    public static class Store
    {
        public static string Dir;
        public static bool IsTest;   // --data 指定時。自動起動の登録をしない

        public static void Init(string dataDir)
        {
            IsTest = dataDir != null;
            Dir = dataDir ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "live-opener");
            Directory.CreateDirectory(Dir);
            TrimLog();
        }

        public static long Now() { return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds; }
        const long Days30 = 30L * 24 * 3600;

        static DateTime trimmedAt;
        // 記録は 30 日分だけ残す
        static void TrimLog()
        {
            trimmedAt = DateTime.Now;
            try
            {
                if (!File.Exists(LogPath)) return;
                string limit = DateTime.Now.AddDays(-30).ToString("yyyy-MM-dd");
                List<string> keep = new List<string>();
                foreach (string l in File.ReadAllLines(LogPath, Encoding.UTF8))
                    if (string.CompareOrdinal(l, limit) >= 0) keep.Add(l);
                if (keep.Count > 3000) keep.RemoveRange(0, keep.Count - 3000);
                File.WriteAllLines(LogPath, keep.ToArray(), Encoding.UTF8);
            }
            catch { }
        }

        static string FilePath { get { return Path.Combine(Dir, "settings.json"); } }
        public static string LogPath { get { return Path.Combine(Dir, "log.txt"); } }

        public static AppCfg Load()
        {
            if (!File.Exists(FilePath)) return AppCfg.Default();
            try
            {
                AppCfg c = new JavaScriptSerializer().Deserialize<AppCfg>(File.ReadAllText(FilePath, Encoding.UTF8));
                if (c == null) throw new InvalidDataException("空の設定");
                if (c.Channels == null) c.Channels = new List<ChannelCfg>();
                int bad = c.Channels.RemoveAll(delegate(ChannelCfg h) { return h == null || !ChannelCfg.ValidId(h.ChannelId); });
                if (bad > 0) Log("ID の形がおかしいチャンネルを " + bad + " 件外した");
                if (c.Opened == null) c.Opened = new List<OpenedItem>();
                if (c.Frames == null) c.Frames = new List<FrameItem>();
                foreach (ChannelCfg h in c.Channels) h.When = Math.Max(ChannelCfg.AtFrame, Math.Min(1440, h.When));
                if (Array.IndexOf(LiveOpener.Chime.Keys, c.Chime) < 0) c.Chime = "";
                c.ChimeVol = Math.Max(IsTest ? 0 : 10, Math.Min(100, c.ChimeVol));   // 試験では、音を出さずに鳴らす所まで通せるように 0 も許す
                if (c.IntervalSec < 30 && !IsTest) c.IntervalSec = 60;
                if (c.IntervalSec < 1) c.IntervalSec = 60;
                if (!IsTest) { c.ApiBase = AppCfg.DefaultApi; c.WatchBase = AppCfg.DefaultWatch; c.UpdateBase = Updater.DefaultBase; c.ChromeArgs = ""; }
                return c;
            }
            catch (Exception ex)
            {
                Log("設定ファイルが読めないので初期設定に戻した: " + ex.Message);
                try { File.Copy(FilePath, FilePath + ".bad", true); } catch { }
                return AppCfg.Default();
            }
        }

        public static void Save(AppCfg c)
        {
            c.Opened.RemoveAll(delegate(OpenedItem o) { return Now() - o.At > Days30; });
            c.Frames.RemoveAll(delegate(FrameItem f) { return Now() - f.At > Days30; });
            if ((DateTime.Now - trimmedAt).TotalDays >= 1) lock (logLock) TrimLog();   // 何日も起動したままの時
            string tmp = FilePath + ".tmp";
            try
            {
                File.WriteAllText(tmp, new JavaScriptSerializer().Serialize(c), new UTF8Encoding(false));
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null);
                else File.Move(tmp, FilePath);
            }
            catch (Exception ex) { Log("設定を保存できなかった: " + ex.Message); }
        }

        static readonly object logLock = new object();
        public static void Log(string s)
        {
            lock (logLock)
            {
                try
                {
                    File.AppendAllText(LogPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + s + "\r\n", Encoding.UTF8);
                }
                catch { }
            }
        }

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public static void ApplyAutoStart(bool on)
        {
            if (IsTest) return;
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (on) k.SetValue("LiveOpener", "\"" + System.Windows.Forms.Application.ExecutablePath + "\" --tray");
                    else k.DeleteValue("LiveOpener", false);
                }
            }
            catch (Exception ex) { Log("自動起動を設定できなかった: " + ex.Message); }
        }
    }
}
