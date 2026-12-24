using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Net;

namespace LiveOpener
{
    // チャンネルのアイコン。YouTube API が返した URL をそのまま使い、縮めるだけで切り抜きや加工はしない。PC には保存しない
    public static class ChannelIcon
    {
        const int MaxBytes = 1024 * 1024;
        static readonly Dictionary<string, Bitmap> cache = new Dictionary<string, Bitmap>();   // 画面側の処理からだけ触る

        public static Bitmap Cached(string url, int px) { Bitmap b; return cache.TryGetValue(px + " " + url, out b) ? b : null; }
        public static void Keep(string url, int px, Bitmap b) { if (cache.Count > 200) cache.Clear(); cache[px + " " + url] = b; }

        // Google の画像の置き場所（https）だけ
        public static bool Allowed(string url)
        {
            Uri u;
            if (!Uri.TryCreate(url, UriKind.Absolute, out u)) return false;
            if (Store.IsTest && u.IsLoopback) return true;
            string h = u.Host.ToLowerInvariant();
            return u.Scheme == "https" && u.IsDefaultPort && (h.EndsWith(".ggpht.com") || h.EndsWith(".googleusercontent.com"));
        }

        // API キーは送らない。取れない時は null（名前だけで使える）
        public static Bitmap Load(string url, int px)
        {
            if (!Allowed(url)) return null;
            try
            {
                HttpWebRequest r = (HttpWebRequest)WebRequest.Create(url);
                r.UserAgent = "live-opener/" + Updater.Current; r.Accept = "image/jpeg,image/png";
                r.AllowAutoRedirect = false; r.Timeout = 10000; r.ReadWriteTimeout = 10000;
                using (HttpWebResponse res = (HttpWebResponse)r.GetResponse())
                using (Stream s = res.GetResponseStream())
                using (MemoryStream m = new MemoryStream())
                {
                    if (res.StatusCode != HttpStatusCode.OK) return null;
                    byte[] buf = new byte[16384]; int n;
                    while ((n = s.Read(buf, 0, buf.Length)) > 0) { m.Write(buf, 0, n); if (m.Length > MaxBytes) return null; }
                    m.Position = 0;
                    using (Image src = Image.FromStream(m))
                    {
                        Bitmap b = new Bitmap(px, px);
                        using (Graphics g = Graphics.FromImage(b))
                        {
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            float k = Math.Min((float)px / src.Width, (float)px / src.Height);
                            g.DrawImage(src, (px - src.Width * k) / 2, (px - src.Height * k) / 2, src.Width * k, src.Height * k);
                        }
                        return b;
                    }
                }
            }
            catch (WebException ex) { if (ex.Response != null) ex.Response.Close(); return null; }
            catch (Exception) { return null; }   // 飾りなので、何があってもアプリは止めない
        }
    }
}
