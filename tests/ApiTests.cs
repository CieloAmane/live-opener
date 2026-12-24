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
        static string PItem(string id) { return "{\"contentDetails\":{\"videoId\":\"" + id + "\"}}"; }

        static int Main()
        {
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
                        byte[] d = Encoding.UTF8.GetBytes(r.Value);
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
            Is("待機所は開かない", s.Kind, LiveKind.Waiting); Is("待機所は開く対象が 0 件", s.Lives.Count, 0);
            Is("予定は早い方", s.StartAt.Value.ToUniversalTime(), new DateTime(2027, 1, 2, 12, 0, 0, DateTimeKind.Utc));
            Set("videos", Items(Video(B, "upcoming", ""), Video(C, "live", ",\"liveStreamingDetails\":{\"actualStartTime\":\"2026-12-24T12:56:36Z\"}")));
            s = check();
            Is("待機所が残っていても配信中を拾う", s.Kind, LiveKind.Live); Is("開く動画", s.Lives[0].Id, C); Is("題名", s.Lives[0].Title, "題名 " + C);
            Set("videos", Items(Video(A, "live", ""), Video(C, "live", "")));
            Is("同時に 2 本", check().Lives.Count, 2);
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
            Is("キーなし", Err(delegate { new YouTubeApi(b, "").Check(one); }), "API キーが入っていません");

            Set("videos", Items("{\"snippet\":{\"channelId\":\"" + CH + "\"}}"));
            Set("channels", Items("{\"id\":\"" + CH + "\",\"snippet\":{\"title\":\"名前\"},\"contentDetails\":{\"relatedPlaylists\":{\"uploads\":\"UUx\"}}}"));
            Is("動画の URL から足す", api.Resolve("https://youtu.be/DDDDDDDDDDD?si=a").UploadsId, "UUx");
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
            Is("60 チャンネルまで 1 日の枠に収まる", ok, true); Is("1 チャンネルは 60 秒おき", YouTubeApi.SafeInterval(1), 60);
            l.Stop();
            Console.WriteLine("TOTAL: " + pass + " PASS / " + fail + " FAIL");
            return fail == 0 ? 0 : 1;
        }
    }
}
