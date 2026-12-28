using System;
using System.Collections.Generic;
using System.Net;
using System.Text;
using System.Threading;

namespace LiveOpener
{
    // 公式 API の代わりに、公式ドキュメントの形の応答を返す小さなサーバーを立てて試す
    static class ApiTests
    {
        static int pass, fail;
        static readonly Dictionary<string, KeyValuePair<int, string>> reply = new Dictionary<string, KeyValuePair<int, string>>();
        static readonly List<string> seen = new List<string>();
        static string lastKey;
        static readonly Dictionary<string, byte[]> files = new Dictionary<string, byte[]>();

        static void Is(string name, object got, object want)
        {
            if (Equals(got, want)) { pass++; Console.WriteLine("PASS " + name); }
            else { fail++; Console.WriteLine("FAIL " + name + "  got=" + got + " want=" + want); }
        }
        static void Set(string method, string body) { Set(method, 200, body); }
        static void Set(string method, int code, string body) { reply[method] = new KeyValuePair<int, string>(code, body); }
        static string Err(Action a) { try { a(); return "（エラーなし）"; } catch (Exception ex) { return ex.Message; } }

        static string Video(string id, string state, string extra)
        {
            return "{\"id\":\"" + id + "\",\"snippet\":{\"title\":\"題名 " + id + "\",\"liveBroadcastContent\":\"" + state + "\"}" + extra + "}";
        }
        static string Items(params string[] a) { return "{\"items\":[" + string.Join(",", a) + "]}"; }
        static byte[] Zip(string entry)
        {
            using (System.IO.MemoryStream m = new System.IO.MemoryStream())
            {
                using (System.IO.Compression.ZipArchive z = new System.IO.Compression.ZipArchive(m, System.IO.Compression.ZipArchiveMode.Create, true))
                using (System.IO.Stream e = z.CreateEntry(entry).Open()) e.Write(new byte[] { 1, 2, 3 }, 0, 3);
                return m.ToArray();
            }
        }
        static string PItem(string id) { return "{\"contentDetails\":{\"videoId\":\"" + id + "\"}}"; }

        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "soak") { Console.OutputEncoding = Encoding.UTF8; return SoakTests.Run(); }
            if (args.Length > 0 && args[0] == "soak-server") return SoakTests.Server();
            HttpListener l = new HttpListener();
            string b = "http://localhost:18765";
            l.Prefixes.Add(b + "/"); l.Start();
            Thread t = new Thread(delegate()
            {
                try
                {
                    while (true)
                    {
                        HttpListenerContext c = l.GetContext();
                        lastKey = c.Request.Headers["X-Goog-Api-Key"]; seen.Add(c.Request.RawUrl);
                        KeyValuePair<int, string> r;
                        if (!reply.TryGetValue(c.Request.Url.AbsolutePath.Trim('/'), out r)) r = new KeyValuePair<int, string>(500, "x");
                        byte[] d;
                        if (files.TryGetValue(c.Request.Url.AbsolutePath, out d)) r = new KeyValuePair<int, string>(200, "");
                        else d = Encoding.UTF8.GetBytes(r.Value);
                        c.Response.StatusCode = r.Key; c.Response.OutputStream.Write(d, 0, d.Length); c.Response.Close();
                    }
                }
                catch (HttpListenerException) { }
            });
            t.IsBackground = true; t.Start();

            const string A = "AAAAAAAAAAA", B = "BBBBBBBBBBB", C = "CCCCCCCCCCC", CH = "UC_x5XG1OV2P6uZZ5FSM9Ttw";
            YouTubeApi api = new YouTubeApi(b, "KEY1");
            ChannelInfo ci = new ChannelInfo(); ci.Id = CH; ci.UploadsId = "UU_x5XG1OV2P6uZZ5FSM9Ttw";
            List<ChannelInfo> one = new List<ChannelInfo>(); one.Add(ci);
            Func<LiveState> check = delegate { return api.Check(one)[CH]; };

            Set("playlistItems", Items(PItem(A), PItem(B), PItem(C)));
            Set("videos", Items(Video(A, "none", "")));
            Is("配信なし", check().Kind, LiveKind.None);
            Set("videos", Items(Video(A, "none", ""), Video(B, "upcoming", ",\"liveStreamingDetails\":{\"scheduledStartTime\":\"2027-01-05T12:00:00Z\"}"), Video(C, "upcoming", ",\"liveStreamingDetails\":{\"scheduledStartTime\":\"2027-01-02T12:00:00Z\"}")));
            LiveState s = check();
            Is("待機所は配信中と数えない", s.Kind, LiveKind.Waiting); Is("待機所は開く対象が 0 件", s.Lives.Count, 0);
            Is("予定は早い方", s.StartAt.Value.ToUniversalTime(), new DateTime(2027, 1, 2, 12, 0, 0, DateTimeKind.Utc));
            Is("立っている枠を全部拾う", s.Frames.Count + s.Frames[0].Id + s.Frames[1].Title, "2" + B + "題名 " + C);
            Is("枠ごとの予定", s.Frames[0].StartAt.Value.ToUniversalTime(), new DateTime(2027, 1, 5, 12, 0, 0, DateTimeKind.Utc));
            Set("videos", Items(Video(B, "upcoming", ""), Video(C, "live", ",\"liveStreamingDetails\":{\"actualStartTime\":\"2026-12-24T12:56:36Z\"}")));
            s = check();
            Is("待機所が残っていても配信中を拾う", s.Kind, LiveKind.Live); Is("開く動画", s.Lives[0].Id, C); Is("題名", s.Lives[0].Title, "題名 " + C);
            Is("実際に始まった時刻", s.Lives[0].StartedAt.Value.ToUniversalTime(), new DateTime(2026, 12, 24, 12, 56, 36, DateTimeKind.Utc));
            Set("videos", Items(Video(A, "live", ""), Video(C, "live", "")));
            s = check(); Is("同時に 2 本", s.Lives.Count, 2); Is("始まった時刻が無くても拾う", s.Lives[0].StartedAt, null);
            Set("videos", Items(Video(C, "live", ",\"liveStreamingDetails\":{\"actualEndTime\":\"2026-12-24T15:00:00Z\"}")));
            Is("終わった配信は開かない", check().Lives.Count, 0);
            Is("キーはヘッダーで送る", lastKey, "KEY1"); Is("キーが URL に出ない", string.Join(" ", seen.ToArray()).Contains("KEY1"), false);
            Set("playlistItems", Items(PItem("bad id\\\"&x=1"))); seen.Clear();
            Is("おかしな動画 ID は捨てる", check().Kind, LiveKind.None); Is("その ID では問い合わせない", seen.Count, 1);
            Set("playlistItems", 404, "{\"error\":{\"errors\":[{\"reason\":\"playlistNotFound\"}]}}");
            Is("動画が 1 本も無いチャンネル", check().Kind, LiveKind.None);
            Set("playlistItems", 400, "{\"error\":{\"errors\":[{\"reason\":\"badRequest\"}],\"details\":[{\"reason\":\"API_KEY_INVALID\"},{\"message\":\"x\"}]}}");
            Is("キー違い", Err(delegate { check(); }), "API キーが正しくありません");
            Set("playlistItems", 403, "{\"error\":{\"errors\":[{\"reason\":\"quotaExceeded\"}]}}");
            Is("使用枠切れ", Err(delegate { check(); }).StartsWith("今日の使用枠を使い切りました"), true);
            Set("playlistItems", 200, "<html>");
            Is("読めない応答", Err(delegate { check(); }), "YouTube の応答が読めません");
            Is("つながらない", Err(delegate { new YouTubeApi("http://localhost:1", "K").Check(one); }), "インターネットにつながりません");
            Is("キーなし", Err(delegate { new YouTubeApi(b, "").Check(one); }), "まだ YouTube とつながっていません。先に「YouTube とつなぐ」を済ませてください");

            Set("videos", Items("{\"snippet\":{\"channelId\":\"" + CH + "\"}}"));
            Set("channels", Items("{\"id\":\"" + CH + "\",\"snippet\":{\"title\":\"名前\"},\"contentDetails\":{\"relatedPlaylists\":{\"uploads\":\"UUx\"}}}"));
            Is("動画の URL から足す", api.Resolve("https://youtu.be/DDDDDDDDDDD?si=a").UploadsId, "UUx");
            Is("見張りが全部オフ", api.Check(new List<ChannelInfo>()).Count, 0);
            Is("アイコンの無いチャンネル", api.Resolve("https://youtu.be/DDDDDDDDDDD").IconUrl, "");
            Set("channels", Items("{\"id\":\"" + CH + "\",\"snippet\":{\"title\":\"名前\",\"thumbnails\":{\"default\":{\"url\":\"https://yt3.ggpht.com/a=s88\"}}},\"contentDetails\":{\"relatedPlaylists\":{\"uploads\":\"UUx\"}}}"));
            Is("アイコンの場所", api.Resolve("@a").IconUrl, "https://yt3.ggpht.com/a=s88");
            Is("アイコン Google の置き場所", ChannelIcon.Allowed("https://yt3.ggpht.com/a=s88") && ChannelIcon.Allowed("https://yt3.googleusercontent.com/a"), true);
            Is("アイコン よその場所は取らない", ChannelIcon.Allowed("http://yt3.ggpht.com/a") || ChannelIcon.Allowed("https://evilggpht.com/a") || ChannelIcon.Allowed("https://yt3.ggpht.com.example.com/a") || ChannelIcon.Allowed("file:///C:/a.png") || ChannelIcon.Allowed(b + "/icon") || ChannelIcon.Allowed(""), false);
            Set("channels", "{}");
            Is("無いチャンネル", Err(delegate { api.Resolve("@nai"); }), "チャンネルが見つかりませんでした。");

            Is("URL @", YouTubeApi.ToFilter("https://www.youtube.com/@example_ch/streams?x=1"), "forHandle=%40example_ch");
            Is("URL @だけ", YouTubeApi.ToFilter(" @example_ch "), "forHandle=%40example_ch");
            Is("URL 日本語の @", YouTubeApi.ToFilter("https://www.youtube.com/@%E3%81%82"), "forHandle=%40%E3%81%82");
            Is("URL スマホ版", YouTubeApi.ToFilter("m.youtube.com/channel/" + CH), "id=" + CH);
            Is("URL watch", YouTubeApi.ToFilter("https://www.youtube.com/watch?t=1&v=DDDDDDDDDDD"), "video:DDDDDDDDDDD");
            Is("URL live", YouTubeApi.ToFilter("https://www.youtube.com/live/DDDDDDDDDDD?si=a"), "video:DDDDDDDDDDD");
            Is("URL 別サイト", YouTubeApi.ToFilter("https://evil.example/youtube.com/@a"), null);
            Is("URL なりすまし", YouTubeApi.ToFilter("https://notyoutube.com/@a"), null);

            bool ok = true;
            for (int n = 1; n <= 60; n++)
            {
                int per = Math.Max(10, 50 / n), calls = n + (n * per + 49) / 50;
                if (calls * 86400.0 / YouTubeApi.SafeInterval(n) > 9000.01) ok = false;
            }
            Is("60 チャンネルまで 1 日の枠に収まる", ok, true); Is("5 チャンネルまでは 60 秒おき", YouTubeApi.SafeInterval(1) == 60 && YouTubeApi.SafeInterval(5) == 60, true);
            Is("間隔の書き方", TrayApp.EveryText(60) + "/" + TrayApp.EveryText(YouTubeApi.SafeInterval(6)) + "/" + TrayApp.EveryText(YouTubeApi.SafeInterval(10)) + "/" + TrayApp.EveryText(2), "1 分/1 分 20 秒/2 分/2 秒");
            string k39 = "AIza" + new string('x', 33) + "-_";
            Is("キーの形なら自分で受け取る", SettingsForm.LooksLikeKey(k39), true);
            Is("キーではない物は受け取らない", SettingsForm.LooksLikeKey("") || SettingsForm.LooksLikeKey("P@ssw0rd-example") || SettingsForm.LooksLikeKey(k39 + "\n") || SettingsForm.LooksLikeKey("key=" + k39) || SettingsForm.LooksLikeKey(k39 + " " + k39) || SettingsForm.LooksLikeKey("AIza"), false);
            // 枠
            AppCfg fc = new AppCfg(); ChannelCfg fch = new ChannelCfg(); DateTime day = new DateTime(2027, 1, 1, 9, 0, 0); bool ch = false;
            Func<string, DateTime?, LiveVideo> fv = delegate(string id, DateTime? at) { LiveVideo v = new LiveVideo(); v.Id = id; v.Title = "題 " + id; v.StartAt = at; return v; };
            Func<DateTime, LiveVideo[], string> step = delegate(DateTime at, LiveVideo[] f) { LiveState x = new LiveState(); x.Kind = LiveKind.Waiting; x.Frames.AddRange(f); string o = ""; foreach (LiveVideo v in fc.FramesToOpen(fch, x, at, out ch)) o += v.Id; return o; };
            LiveVideo f1 = fv("1", day.AddHours(3)), f2 = fv("2", day.AddDays(1)), f3 = fv("3", day.AddDays(90)), f4 = fv("4", null), f5 = fv("5", day.AddDays(-3));
            Is("枠 開始時だけの設定では開かない", step(day, new LiveVideo[] { f1 }) + fc.Frames.Count, "0");
            fch.When = ChannelCfg.AtFrame;
            LiveState unk = new LiveState(); unk.Kind = LiveKind.Unknown; fc.FramesToOpen(fch, unk, day, out ch);
            Is("枠 確かめられなかった回は数えない", fch.FramesKnown || ch, false);
            Is("枠 前から立っていた枠は開かない", step(day, new LiveVideo[] { f1 }) + ch, "True");
            Is("枠 後から立った枠は、翌日の予定でもすぐ開く", step(day, new LiveVideo[] { f1, f2 }), "2"); Is("枠 二度は開かない", step(day, new LiveVideo[] { f1, f2 }) + ch, "False");
            Is("枠 遠い先と昔の予定は開かない・予定なしは開く", step(day, new LiveVideo[] { f1, f2, f3, f4, f5 }), "4");
            Is("枠 遠い先の枠は、近づいても枠の設定では開かない", step(day.AddDays(80), new LiveVideo[] { f3 }), "");
            fc.ForgetFrame("2"); Is("枠 開けなかった時は次にまた開く", step(day, new LiveVideo[] { f1, f2 }), "2");
            fch.FramesKnown = false; Is("枠 見張り直した時にまとめて開かない", step(day, new LiveVideo[] { fv("6", null), fv("7", null) }), "");
            Is("枠 その時の題名を覚えている", fc.FindFrame("1").Title, "題 1");
            fc.FindFrame("1").TitleAt -= 26 * 86400; fc.FindFrame("1").At -= 2 * 86400; f1.Title = "新しい題"; step(day, new LiveVideo[] { f1 });
            Is("枠 古い題名は取り直す", fc.FindFrame("1").Title + ch, "新しい題True");
            // 予定の〇分前
            fch.When = 10; fch.FramesKnown = false;
            Is("10 分前 11 分前にはまだ開かない", step(day.AddMinutes(169), new LiveVideo[] { f1, f2, f3 }), "");
            Is("10 分前 前から立っていた枠も 10 分前に開く", step(day.AddMinutes(170), new LiveVideo[] { f1, f2, f3 }), "1"); Is("10 分前 二度は開かない", step(day.AddMinutes(171), new LiveVideo[] { f1 }), "");
            Is("10 分前 立った時に開いた枠は開き直さない", step(day.AddDays(1), new LiveVideo[] { f2 }), "");
            LiveVideo f8 = fv("8", day.AddDays(1));
            Is("10 分前 翌日の枠は立った時には開かない", step(day, new LiveVideo[] { f8 }), "");
            f8.StartAt = day.AddDays(1).AddHours(2); Is("10 分前 予定が延びたら新しい時刻で数える", step(day.AddDays(1), new LiveVideo[] { f8 }), "");
            f8.Title = "変わった題"; Is("10 分前 その時刻に開く", step(day.AddDays(1).AddMinutes(111), new LiveVideo[] { f8 }) + fc.FindFrame("8").Title, "8変わった題");
            Is("10 分前 直前に立った枠はすぐ開く", step(day, new LiveVideo[] { fv("9", day.AddMinutes(3)) }), "9");
            Is("10 分前 予定なしと昔の予定は開かない", step(day, new LiveVideo[] { fv("a", null), fv("b", day.AddDays(-3)) }), "");
            Is("いつ開くかの並び", string.Join("/", SettingsForm.WhenTimes().ConvertAll<string>(SettingsForm.WhenText).ToArray()), "配信開始時/枠が立ったら/配信 5 分前/配信 10 分前/配信 15 分前/配信 20 分前/配信 25 分前/配信 30 分前/配信 35 分前/配信 40 分前/配信 45 分前/配信 50 分前/配信 55 分前/配信 60 分前");
            // 合図の音
            Is("合図 初めは鳴らさない", new AppCfg().Chime + new AppCfg().ChimeVol, "50"); Is("合図 鳴らさない・知らない名前", Chime.Load("", 50) == null && Chime.Load(null, 50) == null && Chime.Load("logo", 50) == null, true);
            foreach (string k in Chime.Keys)
            {
                if (k == "") continue;
                byte[] full = Chime.Load(k, 100), half = Chime.Load(k, 50), zero = Chime.Load(k, 0);
                Func<byte[], int> peak = delegate(byte[] w) { int m = 0; for (int i = 44; i + 1 < w.Length; i += 2) m = Math.Max(m, Math.Abs((int)BitConverter.ToInt16(w, i))); return m; };
                Is("合図 " + k + " は 16 ビット・モノラルの wav", Encoding.ASCII.GetString(full, 0, 4) + BitConverter.ToInt16(full, 20) + BitConverter.ToInt16(full, 22) + BitConverter.ToInt16(full, 34) + Encoding.ASCII.GetString(full, 36, 4), "RIFF1116data");
                Is("合図 " + k + " の音量", peak(full) > 20000 && Math.Abs(peak(half) * 2 - peak(full)) <= 2 && peak(zero) == 0 && half.Length == full.Length, true);
                Is("合図 " + k + " は 3 秒より短い", (full.Length - 44) / BitConverter.ToInt32(full, 28) < 3, true);
            }
            Is("合図 始まってすぐなら鳴らす", Chime.Fresh(day.AddMinutes(-11), day, 60) && Chime.Fresh(day.AddMinutes(1), day, 60) && Chime.Fresh(null, day, 60) && Chime.Fresh(day.AddMinutes(-30), day, 900), true);
            Is("合図 途中から見つけた配信では鳴らさない", Chime.Fresh(day.AddMinutes(-13), day, 60) || Chime.Fresh(day.AddHours(-3), day, 60), false);
            // 設定ファイル
            string sdir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "live-opener-test-settings"); if (System.IO.Directory.Exists(sdir)) System.IO.Directory.Delete(sdir, true);
            Store.Init(sdir);
            Func<string, string> load = delegate(string json) { System.IO.File.WriteAllText(System.IO.Path.Combine(sdir, "settings.json"), json); AppCfg x = Store.Load(); return x.Started + "/" + x.Chime + "/" + x.ChimeVol; };
            Is("設定 1.2.0 の設定ファイルを読む", load("{\"Channels\":[],\"Opened\":[],\"Frames\":[],\"Front\":true,\"Started\":true,\"IntervalSec\":60}"), "True//50");
            Is("設定 合図を覚えている", load("{\"Started\":true,\"Chime\":\"zunda\",\"ChimeVol\":80}"), "True/zunda/80"); Is("設定 おかしな合図は直す", load("{\"Started\":true,\"Chime\":\"x\",\"ChimeVol\":999}") + load("{\"Started\":true,\"Chime\":null}"), "True//100True//50");
            System.IO.Directory.Delete(sdir, true);
            // 窓の題名
            Is("窓 その配信", Browser.IsVideoWindow("雑談 - YouTube - Google Chrome", "雑談") && Browser.IsVideoWindow("(3) 雑談 - YouTube - Google Chrome", "雑談") && Browser.IsVideoWindow("(1) 歌 - YouTube - Google Chrome", "(1) 歌"), true);
            Is("窓 同じ言葉を含むだけ", Browser.IsVideoWindow("今日の雑談メモ - Google ドキュメント - Google Chrome", "雑談") || Browser.IsVideoWindow("【切り抜き】雑談 - YouTube - Google Chrome", "雑談") || Browser.IsVideoWindow("雑談まとめ - YouTube - Google Chrome", "雑談"), false);
            Is("チャンネル ID の形", ChannelCfg.ValidId(CH) && !ChannelCfg.ValidId(CH + "\n") && !ChannelCfg.ValidId("UC1&key=x") && !ChannelCfg.ValidId(null), true);
            // 更新
            Func<string, UpdateInfo> latest = delegate(string now) { return new Updater(b, b + "/", now).Latest(); };
            string sha = new string('a', 64), name = "live-opener-1.0.10.zip", url = b + "/dl/" + name;
            Func<string, string, string, string, string> rel = delegate(string tag, string n, string link, string digest) { return "{\"tag_name\":\"" + tag + "\",\"assets\":[{\"name\":\"" + n + "\",\"browser_download_url\":\"" + link + "\",\"digest\":" + digest + "}],\"body\":\"## 1.0.10\\r\\n- **速く** `x`\\r\\n\"}"; };
            Set("releases/latest", rel("v1.0.10", name, url, "\"sha256:" + sha + "\""));
            Is("新しい版を見つける（1.0.9 → 1.0.10）", latest("1.0.9").Version, "1.0.10"); Is("更新内容", latest("1.0.9").Notes, "1.0.10\n- 速く x"); Is("照合する値", latest("1.0.9").Sha256, sha);
            Is("同じ版なら何もしない", latest("1.0.10"), null); Is("古い版には戻さない", latest("1.0.11"), null);
            Set("releases/latest", rel("nightly", name, url, "null")); Is("知らない形のタグは無視", latest("1.0.9"), null);
            Set("releases/latest", rel("v1.00", "live-opener-1.00.zip", b + "/dl/live-opener-1.00.zip", "\"sha256:" + sha + "\"")); Is("1.0.0 は自分（v1.00）に更新しない", latest("1.0.0"), null);
            Set("releases/latest", rel("v1.0.1", "live-opener-1.0.1.zip", b + "/dl/live-opener-1.0.1.zip", "\"sha256:" + sha + "\"")); Is("1.0.0 から 1.0.1 を見つける", latest("1.0.0").Version, "1.0.1");
            Set("releases/latest", "{\"tag_name\":\"v1.0.1\",\"body\":null,\"assets\":[{\"name\":\"live-opener-1.0.1.zip\",\"browser_download_url\":\"" + b + "/dl/live-opener-1.0.1.zip\",\"digest\":\"sha256:" + sha + "\"}]}"); Is("更新内容が空でも見つける", latest("1.0.0").Notes, "");
            Set("releases/latest", 404, "{}"); Is("Releases が無い", latest("1.0.9"), null);
            Set("releases/latest", 403, "{}"); Is("GitHub のエラー", Err(delegate { latest("1.0.9"); }), "GitHub がエラーを返しました（403）");
            const string NoFile = "新しい版 1.0.10 のファイルが見つかりません";
            Set("releases/latest", rel("v1.0.10", name, url, "null")); Is("照合する値が無ければ断る", Err(delegate { latest("1.0.9"); }), NoFile);
            Set("releases/latest", rel("v1.0.10", "other.zip", url, "\"sha256:" + sha + "\"")); Is("名前の違うファイルは使わない", Err(delegate { latest("1.0.9"); }), NoFile);
            Set("releases/latest", rel("v1.0.10", name, "https://evil.example/" + name, "\"sha256:" + sha + "\"")); Is("別の場所のファイルは使わない", Err(delegate { latest("1.0.9"); }), NoFile);
            string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "live-opener-test-update");
            Func<byte[], bool, string> dl = delegate(byte[] body, bool right)
            {
                UpdateInfo u = new UpdateInfo(); u.Version = "1.0.10"; u.Url = url; files["/dl/" + name] = body;
                using (System.Security.Cryptography.SHA256 h = System.Security.Cryptography.SHA256.Create()) u.Sha256 = right ? BitConverter.ToString(h.ComputeHash(body)).Replace("-", "").ToLowerInvariant() : sha;
                return Err(delegate { new Updater(b, b + "/", "1.0.9").Download(u, dir, true); });
            };
            Is("値が合わなければ断る", dl(Encoding.UTF8.GetBytes("zip"), false), "落としたファイルが壊れています");
            Is("zip でなければ断る", dl(Encoding.UTF8.GetBytes("zip"), true), "落としたファイルの中身が違います");
            Is("exe が無ければ断る", dl(Zip("readme.txt"), true), "落としたファイルの中身が違います");
            Is("版の番号が違えば断る", dl(Zip("live-opener.exe"), true), "落としたファイルの版が違います");
            if (System.IO.Directory.Exists(dir)) System.IO.Directory.Delete(dir, true);
            l.Stop();
            Console.WriteLine("TOTAL: " + pass + " PASS / " + fail + " FAIL");
            return fail == 0 ? 0 : 1;
        }
    }
}
