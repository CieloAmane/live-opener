using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace LiveOpener
{
    public enum LiveKind { Unknown, None, Waiting, Live }

    public class LiveVideo { public string Id; public string Title; public DateTime? StartAt; public DateTime? StartedAt; }   // 開始の予定と、実際に始まった時刻（PC の時刻）

    public class LiveState
    {
        public LiveKind Kind;
        public List<LiveVideo> Lives = new List<LiveVideo>();
        public List<LiveVideo> Frames = new List<LiveVideo>();   // 立っている枠（待機所）
        public DateTime? StartAt;   // 待機所の開始予定（PC の時刻）
        public string Reason;       // Unknown の時の理由
    }

    public class ChannelInfo { public string Id; public string Name; public string UploadsId; public string IconUrl; }

    public class ApiException : Exception
    {
        public bool Quota;
        public string Code;
        public ApiException(string msg, string code) : base(msg) { Code = code; Quota = code == "quotaExceeded" || code == "dailyLimitExceeded" || code == "rateLimitExceeded"; }
    }

    // YouTube Data API v3 だけを使う。YouTube のページは読みに行かない（利用規約で禁止されているため）
    public class YouTubeApi
    {
        readonly string baseUrl, key;
        public YouTubeApi(string baseUrl, string key) { this.baseUrl = baseUrl; this.key = key; }

        // 1 日 10,000 の使用枠に収まる確認の間隔（秒）。9,000 を超えないようにする
        public static int SafeInterval(int channels)
        {
            if (channels < 1) return 60;
            int per = PerChannel(channels);
            int calls = channels + (channels * per + 49) / 50;
            return Math.Max(60, (int)Math.Ceiling(calls * 86400.0 / 9000));
        }
        static int PerChannel(int channels) { return Math.Max(10, 50 / Math.Max(1, channels)); }

        public Dictionary<string, LiveState> Check(List<ChannelInfo> chans)
        {
            Dictionary<string, LiveState> result = new Dictionary<string, LiveState>();
            Dictionary<string, string> owner = new Dictionary<string, string>();
            int per = PerChannel(chans.Count);
            foreach (ChannelInfo c in chans)
            {
                LiveState s = new LiveState();
                s.Kind = LiveKind.None;
                result[c.Id] = s;
                try
                {
                    foreach (object o in Items(Call("playlistItems", "part=contentDetails&maxResults=" + per + "&playlistId=" + Uri.EscapeDataString(c.UploadsId) + "&fields=items(contentDetails(videoId))")))
                    {
                        string id = Str(o, "contentDetails", "videoId");
                        if (Regex.IsMatch(id, "^[A-Za-z0-9_-]{11}$")) owner[id] = c.Id;
                    }
                }
                catch (ApiException ex) { if (ex.Code != "playlistNotFound") throw; }   // 動画がまだ 1 本も無いチャンネル
            }
            List<string> ids = new List<string>(owner.Keys);
            for (int i = 0; i < ids.Count; i += 50)
            {
                string q = string.Join(",", ids.GetRange(i, Math.Min(50, ids.Count - i)).ToArray());
                foreach (object o in Items(Call("videos", "part=snippet,liveStreamingDetails&id=" + q + "&fields=items(id,snippet(title,liveBroadcastContent),liveStreamingDetails(scheduledStartTime,actualStartTime,actualEndTime))")))
                {
                    string ch;
                    if (owner.TryGetValue(Str(o, "id"), out ch)) Merge(result[ch], o);
                }
            }
            return result;
        }

        public static void Merge(LiveState s, object video)
        {
            string b = Str(video, "snippet", "liveBroadcastContent");
            LiveVideo v = new LiveVideo(); v.Id = Str(video, "id"); v.Title = Str(video, "snippet", "title");
            DateTimeOffset d;
            if (b == "live" && Str(video, "liveStreamingDetails", "actualEndTime") == "")
            {
                if (DateTimeOffset.TryParse(Str(video, "liveStreamingDetails", "actualStartTime"), out d)) v.StartedAt = d.LocalDateTime;
                s.Lives.Add(v);
                s.Kind = LiveKind.Live;
            }
            else if (b == "upcoming")
            {
                if (s.Kind == LiveKind.None) s.Kind = LiveKind.Waiting;
                if (DateTimeOffset.TryParse(Str(video, "liveStreamingDetails", "scheduledStartTime"), out d))
                {
                    v.StartAt = d.LocalDateTime;
                    if (!s.StartAt.HasValue || d.LocalDateTime < s.StartAt.Value) s.StartAt = d.LocalDateTime;
                }
                s.Frames.Add(v);
            }
        }

        public List<ChannelInfo> Channels(string filter)
        {
            List<ChannelInfo> l = new List<ChannelInfo>();
            foreach (object o in Items(Call("channels", "part=snippet,contentDetails&maxResults=50&" + filter + "&fields=items(id,snippet(title,thumbnails(default(url))),contentDetails(relatedPlaylists(uploads)))")))
            {
                ChannelInfo c = new ChannelInfo();
                c.Id = Str(o, "id"); c.Name = Str(o, "snippet", "title"); c.UploadsId = Str(o, "contentDetails", "relatedPlaylists", "uploads"); c.IconUrl = Str(o, "snippet", "thumbnails", "default", "url");
                l.Add(c);
            }
            return l;
        }

        // 貼られた文字を channels.list の絞り込みに直す。"video:<ID>" は動画から持ち主を引く。分からなければ null
        public static string ToFilter(string input)
        {
            string s = (input ?? "").Trim();
            if (Regex.IsMatch(s, "^UC[A-Za-z0-9_-]{22}$")) return "id=" + s;
            if (Regex.IsMatch(s, "^@[^\\s/?#]+$")) return "forHandle=" + Uri.EscapeDataString(s);
            if (!s.StartsWith("http", StringComparison.OrdinalIgnoreCase)) s = "https://" + s;
            Uri u;
            if (!Uri.TryCreate(s, UriKind.Absolute, out u)) return null;
            string host = u.Host.ToLowerInvariant(), path = Uri.UnescapeDataString(u.AbsolutePath);
            Match m;
            if (host == "youtu.be") { m = Regex.Match(path, "^/([A-Za-z0-9_-]{11})"); return m.Success ? "video:" + m.Groups[1].Value : null; }
            if (host != "youtube.com" && !host.EndsWith(".youtube.com")) return null;
            m = path == "/watch" ? Regex.Match(u.Query, "[?&]v=([A-Za-z0-9_-]{11})") : Regex.Match(path, "^/live/([A-Za-z0-9_-]{11})");
            if (m.Success) return "video:" + m.Groups[1].Value;
            m = Regex.Match(path, "^/(@[^/]+)"); if (m.Success) return "forHandle=" + Uri.EscapeDataString(m.Groups[1].Value);
            m = Regex.Match(path, "^/channel/(UC[A-Za-z0-9_-]{22})"); if (m.Success) return "id=" + m.Groups[1].Value;
            m = Regex.Match(path, "^/user/([^/]+)"); if (m.Success) return "forUsername=" + Uri.EscapeDataString(m.Groups[1].Value);
            return null;
        }

        public ChannelInfo Resolve(string input)
        {
            string f = ToFilter(input);
            if (f == null) throw new Exception("チャンネルの URL（youtube.com/@… の形）を貼ってください。");
            if (f.StartsWith("video:"))
            {
                string ch = "";
                foreach (object o in Items(Call("videos", "part=snippet&id=" + f.Substring(6) + "&fields=items(snippet(channelId))"))) ch = Str(o, "snippet", "channelId");
                if (ch == "") throw new Exception("その動画が見つかりませんでした。");
                f = "id=" + ch;
            }
            List<ChannelInfo> l = Channels(f);
            if (l.Count == 0) throw new Exception("チャンネルが見つかりませんでした。");
            return l[0];
        }

        object Call(string method, string query)
        {
            if (string.IsNullOrEmpty(key)) throw new ApiException("まだ YouTube とつながっていません。先に「YouTube とつなぐ」を済ませてください", "noKey");
            HttpWebRequest r = (HttpWebRequest)WebRequest.Create(baseUrl + "/" + method + "?" + query);
            r.UserAgent = "live-opener/" + Updater.Current + " (gzip)";
            r.Headers["X-Goog-Api-Key"] = key;   // URL に載せない
            r.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            r.AllowAutoRedirect = false;
            r.Timeout = 20000; r.ReadWriteTimeout = 20000;
            try
            {
                using (HttpWebResponse res = (HttpWebResponse)r.GetResponse())
                {
                    if (res.StatusCode != HttpStatusCode.OK) throw new ApiException("YouTube の応答が想定と違います（" + (int)res.StatusCode + "）", "badResponse");
                    return Json(res);
                }
            }
            catch (WebException ex)
            {
                if (ex.Response == null) throw new ApiException("インターネットにつながりません", "network");
                using (ex.Response) throw ToError(ex.Response);
            }
        }

        static object Json(WebResponse res)
        {
            using (StreamReader sr = new StreamReader(res.GetResponseStream(), Encoding.UTF8))
            {
                JavaScriptSerializer js = new JavaScriptSerializer(); js.MaxJsonLength = 20 * 1024 * 1024;
                try { return js.DeserializeObject(sr.ReadToEnd()); }
                catch (ArgumentException) { throw new ApiException("YouTube の応答が読めません", "badResponse"); }
            }
        }

        static ApiException ToError(WebResponse res)
        {
            int http = (int)((HttpWebResponse)res).StatusCode;
            string reason = "";
            try
            {
                object j = Json(res);
                foreach (object d in List(Get(j, "error", "details"))) if (Str(d, "reason") != "") reason = Str(d, "reason");
                foreach (object e in List(Get(j, "error", "errors"))) if (reason == "" || Str(e, "reason") == "quotaExceeded") reason = Str(e, "reason");
            }
            catch (ApiException) { }
            switch (reason)
            {
                case "API_KEY_INVALID": case "keyInvalid": return new ApiException("API キーが正しくありません", reason);
                case "SERVICE_DISABLED": case "accessNotConfigured": return new ApiException("キーを作ったプロジェクトで YouTube Data API v3 が有効になっていません", reason);
                case "API_KEY_SERVICE_BLOCKED": return new ApiException("そのキーは YouTube Data API v3 に使えない設定です", reason);
                case "quotaExceeded": case "dailyLimitExceeded": return new ApiException("今日の使用枠を使い切りました（日本時間の 16〜17 時に戻ります）", reason);
                default: return new ApiException("YouTube がエラーを返しました（" + http + " " + reason + "）", reason);
            }
        }

        internal static object Get(object o, params string[] path)
        {
            foreach (string p in path)
            {
                Dictionary<string, object> d = o as Dictionary<string, object>;
                if (d == null || !d.TryGetValue(p, out o)) return null;
            }
            return o;
        }
        internal static string Str(object o, params string[] path) { return (Get(o, path) as string) ?? ""; }
        internal static IEnumerable List(object o) { return (o as IEnumerable) ?? new object[0]; }
        static IEnumerable Items(object o) { return List(Get(o, "items")); }
    }
}
