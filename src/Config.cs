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
        public string UploadsId;   // アップロード一覧の ID（API から取る）
        public string IconUrl;     // アイコンの場所（API から取る）。null = まだ聞いていない
        public long InfoAt;        // 名前・アイコン・UploadsId を取った時刻（7 日ごとに取り直す）
        public static bool ValidId(string id) { return System.Text.RegularExpressions.Regex.IsMatch(id ?? "", "^UC[A-Za-z0-9_-]{22}\\z"); }
        public ChannelCfg() { UploadsId = ""; Name = ""; ChannelId = ""; MonitorId = ""; Mode = "max"; Enabled = true; }
    }

    public class OpenedItem { public string Id; public long At; }

    public class AppCfg
    {
        public List<ChannelCfg> Channels;
        public List<OpenedItem> Opened;    // 開いた配信（同じ配信を二度開かない）。30 日で消す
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
