using System;
using System.IO;
using System.Media;
using System.Threading;

namespace LiveOpener
{
    // 配信が始まった時の合図の音。音は exe に入れてある
    public static class Chime
    {
        public static readonly string[] Keys = { "", "bell", "zunda" }, Names = { "鳴らさない", "通知音", "ずんだもんの声" };
        static readonly object gate = new object();

        // 始まってから見つけるまでにかかる普通の時間のうちか。途中から見つけた配信（PC を後から点けた時など）では「始まった」と言わない
        public static bool Fresh(DateTime? startedAt, DateTime now, int everySec)
        {
            return !startedAt.HasValue || now - startedAt.Value <= TimeSpan.FromSeconds(600 + 2 * everySec);
        }

        // 裏で鳴らす。画面も確認も待たせない。done は鳴り終わった時（失敗した時も）に、裏の処理から呼ぶ
        public static void Play(string key, int vol, Action done)
        {
            Thread t = new Thread(delegate()
            {
                try
                {
                    byte[] wav = Load(key, vol);
                    if (wav != null) lock (gate) using (MemoryStream m = new MemoryStream(wav)) using (SoundPlayer p = new SoundPlayer(m)) p.PlaySync();
                }
                catch (Exception ex) { Store.Log("合図を鳴らせない: " + ex.Message); }
                if (done != null) done();
            });
            t.IsBackground = true;
            t.Start();
        }

        // 音量は、PC の音量はそのままに、波の高さだけを変える。鳴らさない時は null
        public static byte[] Load(string key, int vol)
        {
            if (Array.IndexOf(Keys, key) < 1) return null;
            byte[] b;
            using (Stream s = typeof(Chime).Assembly.GetManifestResourceStream(key + ".wav"))
            using (MemoryStream m = new MemoryStream()) { s.CopyTo(m); b = m.ToArray(); }
            int at = 12;   // 16 ビットの wav。data の所を探す
            while (BitConverter.ToInt32(b, at) != 0x61746164) at += 8 + BitConverter.ToInt32(b, at + 4);
            int end = at + 8 + BitConverter.ToInt32(b, at + 4);
            for (int i = at + 8; i + 1 < end; i += 2)
            {
                int v = BitConverter.ToInt16(b, i) * vol / 100;
                b[i] = (byte)v; b[i + 1] = (byte)(v >> 8);
            }
            return b;
        }
    }
}
