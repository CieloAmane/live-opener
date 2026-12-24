using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace LiveOpener
{
    public class UpdateInfo { public string Version, Url, Sha256, Notes; }

    // GitHub の Releases に新しい版があれば、落として確かめてから exe を入れ替える
    // 公開する側の決まり: タグは v1.0.1 の形、zip は live-opener-1.0.1.zip（build.ps1 が作る）
    // 1.0.0 だけは、タグ v1.00・zip live-opener-1.00.zip。0.02 と 0.03 が「0.00」の形しか探せず、exe の製品バージョンとも照合するため
    public class Updater
    {
        public const string Current = "1.0.0", FileVersion = "1.00";   // 次の版からは、2 つとも同じ番号にする
        public const string DefaultBase = "https://api.github.com/repos/CieloAmane/live-opener";
        const string DefaultFiles = "https://github.com/CieloAmane/live-opener/releases/download/", ExeName = "live-opener.exe";
        const int MaxBytes = 20 * 1024 * 1024;

        readonly string api, files, current;
        public Updater(string api) : this(api, api == DefaultBase ? DefaultFiles : api + "/", Current) { }
        public Updater(string api, string files, string current) { this.api = api; this.files = files; this.current = current; }

        // 新しい版が無ければ null
        public UpdateInfo Latest()
        {
            string body;
            try { body = Encoding.UTF8.GetString(Fetch(api + "/releases/latest")); }
            catch (WebException ex)
            {
                HttpWebResponse r = ex.Response as HttpWebResponse;
                if (r == null) throw new Exception("GitHub につながりません");
                using (r) { if (r.StatusCode == HttpStatusCode.NotFound) return null; throw new Exception("GitHub がエラーを返しました（" + (int)r.StatusCode + "）"); }
            }
            object j;
            try { j = new JavaScriptSerializer().DeserializeObject(body); } catch (ArgumentException) { throw new Exception("GitHub の応答が読めません"); }
            Match m = Regex.Match(YouTubeApi.Str(j, "tag_name"), "^v([0-9]{1,4}\\.[0-9]{1,4}\\.[0-9]{1,4})$");
            if (!m.Success || new Version(m.Groups[1].Value) <= new Version(current)) return null;
            UpdateInfo u = new UpdateInfo(); u.Version = m.Groups[1].Value; u.Notes = PlainNotes(YouTubeApi.Str(j, "body"));
            foreach (object a in YouTubeApi.List(YouTubeApi.Get(j, "assets")))
            {
                if (YouTubeApi.Str(a, "name") != "live-opener-" + u.Version + ".zip") continue;
                Match d = Regex.Match(YouTubeApi.Str(a, "digest"), "^sha256:([0-9a-f]{64})$");
                u.Url = YouTubeApi.Str(a, "browser_download_url");
                if (d.Success && u.Url.StartsWith(files, StringComparison.Ordinal)) { u.Sha256 = d.Groups[1].Value; return u; }
            }
            throw new Exception("新しい版 " + u.Version + " のファイルが見つかりません");
        }

        // Releases に書いた文章から、飾りの記号を外す
        public static string PlainNotes(string s)
        {
            s = Regex.Replace(s.Replace("\r\n", "\n"), "^#+ +", "", RegexOptions.Multiline).Replace("**", "").Replace("`", "").Trim();
            return s.Length > 20000 ? s.Substring(0, 20000) + "…" : s;
        }

        // 落とす → GitHub の SHA-256 と照合 → exe を取り出す → 版の番号を確かめる → このPC で動くかを試す
        public string Download(UpdateInfo u, string dir, bool tryRun)
        {
            byte[] zip;
            try { zip = Fetch(u.Url); }
            catch (WebException ex) { if (ex.Response != null) ex.Response.Close(); throw new Exception("新しい版を落とせませんでした"); }
            using (SHA256 h = SHA256.Create())
                if (BitConverter.ToString(h.ComputeHash(zip)).Replace("-", "").ToLowerInvariant() != u.Sha256) throw new Exception("落としたファイルが壊れています");
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);
            string exe = Path.Combine(dir, ExeName);
            try
            {
                using (ZipArchive z = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read))
                {
                    ZipArchiveEntry e = z.GetEntry(ExeName);
                    if (e == null || e.Length > MaxBytes) throw new InvalidDataException();
                    using (Stream i = e.Open()) using (FileStream o = File.Create(exe)) i.CopyTo(o);
                }
            }
            catch (InvalidDataException) { throw new Exception("落としたファイルの中身が違います"); }
            if (FileVersionInfo.GetVersionInfo(exe).ProductVersion != u.Version) throw new Exception("落としたファイルの版が違います");
            if (tryRun && !Runs(exe)) throw new Exception("新しい版がこの PC で動きませんでした");
            return exe;
        }

        static bool Runs(string exe)
        {
            ProcessStartInfo si = new ProcessStartInfo(exe, "--check"); si.UseShellExecute = false;
            try
            {
                using (Process p = Process.Start(si))
                {
                    if (p.WaitForExit(30000)) return p.ExitCode == 0;
                    p.Kill(); return false;
                }
            }
            catch (System.ComponentModel.Win32Exception) { return false; }   // ウイルス対策ソフトが止めた時など
        }

        // 動いている exe は消せないが、名前は変えられる。失敗したら必ず元に戻す
        public static void SwapAndStart(string newExe, string args)
        {
            string exe = Application.ExecutablePath, old = exe + ".old", tmp = exe + ".new";
            try { File.Copy(newExe, tmp, true); File.Delete(old); }
            catch (Exception ex) { throw new Exception("アプリのフォルダに書き込めません（" + ex.Message.Trim() + "）"); }
            File.Move(exe, old);
            try
            {
                File.Move(tmp, exe);
                ProcessStartInfo si = new ProcessStartInfo(exe, args); si.UseShellExecute = false;
                using (Process.Start(si)) { }
            }
            catch (Exception)
            {
                if (File.Exists(exe)) File.Delete(exe);
                File.Move(old, exe);
                throw;
            }
        }

        // 新しい版が無事に起動した後で、前の版を片付ける
        public static void CleanUp()
        {
            try
            {
                foreach (string s in new string[] { ".old", ".new" }) File.Delete(Application.ExecutablePath + s);
                string d = Dir; if (Directory.Exists(d)) Directory.Delete(d, true);
            }
            catch (Exception ex) { Store.Log("前の版を片付けられなかった: " + ex.Message); }
        }
        public static string Dir { get { return Path.Combine(Store.Dir, "update"); } }

        static byte[] Fetch(string url)
        {
            HttpWebRequest r = (HttpWebRequest)WebRequest.Create(url);
            r.UserAgent = "live-opener/" + Current;   // GitHub は名乗らない相手を断る
            r.Timeout = 30000; r.ReadWriteTimeout = 30000;
            using (WebResponse res = r.GetResponse())
            using (Stream s = res.GetResponseStream())
            using (MemoryStream m = new MemoryStream())
            {
                byte[] b = new byte[65536];
                for (int n; (n = s.Read(b, 0, b.Length)) > 0; )
                {
                    m.Write(b, 0, n);
                    if (m.Length > MaxBytes) throw new Exception("ファイルが大きすぎます");
                }
                return m.ToArray();
            }
        }
    }
}
