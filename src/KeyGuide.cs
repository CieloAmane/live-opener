using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace LiveOpener
{
    public partial class SettingsForm
    {
        void ShowKeyGuide() { using (KeyGuide f = new KeyGuide(this)) f.ShowDialog(this); }

        // コピーされた文字を、押さなくても受け取ってよい形か。パスワードなど、キーではない物を YouTube に送らないための門
        internal static bool LooksLikeKey(string t) { return Regex.IsMatch(t, "^AIza[0-9A-Za-z_-]{30,60}\\z"); }

        // API キーを自分で用意してもらうための案内。1 画面に 1 手順、Google の実際の画面に丸印を重ねて出す
        class KeyGuide : Form
        {
            const string EnableUrl = "https://console.cloud.google.com/apis/enableflow;apiid=youtube.googleapis.com",
                WizardUrl = "https://console.cloud.google.com/apis/credentials/wizard?api=youtube.googleapis.com",
                KeysUrl = "https://console.cloud.google.com/apis/credentials",
                ProjectUrl = "https://console.cloud.google.com/projectcreate";
            const int W = 1060, H = 612, Copy = 3, Limit = 4;   // Copy = キーをコピーする画面、Limit = 登録の後のおすすめ

            static readonly string[] Titles = { "「次へ」を押す", "「有効にする」を押す", "「一般公開データ」を選んで「次へ」", "キーをコピーする", "キーを YouTube 専用にする" };
            static readonly string[] Leads =
            {
                "「ページを開く」を押すと、Google のこの画面が出ます。ログインを求められたら、自分の Google アカウントで入ります。live-opener の所は人によって違います。",
                "同じページのまま、この画面に変わります。押して 10 秒ほどで「有効になりました」と出たら、次へ進みます。",
                "「ページを開く」を押すと、この画面が出ます。YouTube は最初から選ばれています。",
                "コピーしたら、このアプリが自分で受け取ります。貼り付けは要りません。",
                "もしキーが漏れても、ほかの事に使われにくくなります。飛ばしてもアプリは使えます。",
            };
            static readonly string[] Urls = { EnableUrl, EnableUrl, WizardUrl, null, KeysUrl };
            // 丸印を付ける所（画面の絵の中の座標）
            static readonly Rectangle[][] Marks =
            {
                new[] { Rectangle.FromLTRB(390, 251, 444, 283) },
                new[] { Rectangle.FromLTRB(390, 211, 486, 243) },
                new[] { Rectangle.FromLTRB(88, 219, 558, 272), Rectangle.FromLTRB(83, 300, 137, 332) },
                new[] { Rectangle.FromLTRB(527, 250, 549, 272) },
                new[] { Rectangle.FromLTRB(60, 218, 218, 243), Rectangle.FromLTRB(562, 264, 606, 294) },
            };
            static readonly Color Ring = Color.FromArgb(240, 120, 20), Stop = Color.FromArgb(190, 40, 30);

            readonly SettingsForm s;
            readonly float z;   // 画面の拡大率。低い画面では、窓が収まる所まで小さくする
            readonly Bitmap[] shots = new Bitmap[5];
            readonly Bitmap stopShot;
            readonly Label title, lead, say, sub;
            readonly PictureBox pic = new PictureBox();
            readonly Button open, next, fix, again, reg;
            readonly LinkLabel back;
            readonly TextBox box = new TextBox();
            readonly Panel strip = new Panel();
            readonly List<Control>[] only = new List<Control>[5];   // その画面だけに出す物
            readonly System.Windows.Forms.Timer wait = new System.Windows.Forms.Timer();
            int cur, turn;
            string busy, last, fixUrl;   // busy = 確かめている最中のキー
            bool failed, listening;
            Action onWait;

            int Z(int px) { return (int)Math.Round(px * z); }
            Font Fz(float pt, FontStyle st) { return F((float)Math.Round(pt * z / s.k, 2), st); }

            public KeyGuide(SettingsForm s)
            {
                this.s = s;
                Text = "YouTube とつなぐ"; Icon = s.Icon; AutoScaleMode = AutoScaleMode.None; BackColor = Page; ForeColor = Ink; DoubleBuffered = true;
                StartPosition = FormStartPosition.CenterParent; FormBorderStyle = FormBorderStyle.FixedDialog; MinimizeBox = false; MaximizeBox = false; ShowInTaskbar = false;
                Size wa = Screen.FromControl(s).WorkingArea.Size - SizeFromClientSize(Size.Empty);
                z = Math.Min(s.k, Math.Min((float)wa.Width / W, (float)wa.Height / H));
                Font = Fz(10F, FontStyle.Regular);
                ClientSize = new Size(Z(W), Z(H));
                for (int i = 0; i < 5; i++) { shots[i] = Res("guide" + (i + 1) + ".png"); only[i] = new List<Control>(); }
                stopShot = Res("guide-stop.png");

                title = Put(this, 196, 14, 840, 36, "", 18F, FontStyle.Bold, Ink);
                lead = Put(this, 24, 54, 1012, 26, "", 11F, FontStyle.Regular, Sub);
                pic.SetBounds(Z(24), Z(86), Z(1012) + 2, Z(359) + 2); pic.Paint += PaintShot;
                Controls.Add(pic);

                // 1 枚目
                PictureBox stop = new PictureBox();
                stop.SetBounds(Z(24), Z(458), Z(214) + 2, Z(44) + 2); stop.AccessibleName = "「無料で利用開始」のボタンに取り消し線を引いた絵";
                stop.Paint += delegate(object o, PaintEventArgs e)
                {
                    DrawShot(e.Graphics, stopShot, stop);
                    e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    using (Pen p = new Pen(Stop, 5 * z)) e.Graphics.DrawLine(p, Z(78), Z(42), Z(210), Z(4));
                };
                Controls.Add(stop); only[0].Add(stop);
                only[0].Add(Put(this, 254, 455, 782, 26, "右上のこのボタンは押さない", 11.5F, FontStyle.Bold, Stop));
                only[0].Add(Put(this, 254, 481, 782, 24, "カードなどの登録が要る、別の申し込みです。このアプリには使いません。", 10F, FontStyle.Regular, Sub));
                only[0].Add(PutLink(264, 543, 560, "プロジェクトが無いと出たら、先にここで作る（名前は何でもよい）", delegate { OpenUrl(ProjectUrl); }));
                only[0].Add(PutLink(264, 569, 270, "もうキーを持っている（貼るだけで終わり）", delegate { Go(Copy); Manual(); }));
                if (s.app.Cfg.GetKey() != "") only[0].Add(PutLink(550, 569, 270, "いまのキーを YouTube 専用にする", delegate { Go(Limit); }));

                // 4 枚目
                strip.BackColor = Soft; strip.SetBounds(Z(24), Z(457), Z(1012) + 2, Z(74));
                Controls.Add(strip); only[Copy].Add(strip);
                say = Put(strip, 14, 7, 984, 28, "", 12F, FontStyle.Bold, Accent);
                sub = Put(strip, 14, 38, 984, 26, "", 10F, FontStyle.Regular, Sub);
                box.BorderStyle = BorderStyle.FixedSingle; box.UseSystemPasswordChar = true; box.SetBounds(Z(16), Z(39), Z(850), Z(28)); box.AccessibleName = "API キー";
                box.KeyDown += delegate(object o, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Try(box.Text.Trim()); } };
                strip.Controls.Add(box);
                reg = s.Btn("登録", true); reg.SetBounds(Z(880), Z(37), Z(116), Z(30)); reg.Click += delegate { Try(box.Text.Trim()); };
                strip.Controls.Add(reg);
                fix = PutBtn(24, 250, "", delegate { OpenUrl(fixUrl); });
                again = PutBtn(286, 190, "もう一度確かめる", delegate { Try(last); });

                // 5 枚目
                only[Limit].Add(Put(this, 24, 455, 1012, 26, "「ページを開く」→ 一覧の「API キー 1」→「API の制限の選択」の欄を押すと、この画面です。", 10.5F, FontStyle.Regular, Ink));
                only[Limit].Add(Put(this, 24, 481, 1012, 26, "「OK」の後に、ページの一番下の「保存」を押します。", 10.5F, FontStyle.Regular, Ink));

                open = PutBtn(24, 220, "ページを開く", delegate
                {
                    OpenUrl(Urls[cur]);
                    Tone(open, false); Tone(next, true);
                    if (cur == Limit) next.Text = "終わった・閉じる";
                });
                next = PutBtn(W - 24 - 200, 200, "", delegate { if (cur == Limit) Close(); else if (cur == Copy) Manual(); else Go(cur + 1); });
                back = PutLink(W - 24 - 200 - 76, 544, 60, "戻る", delegate { Go(cur - 1); });
                back.Height = Z(48); back.TextAlign = ContentAlignment.MiddleRight;
                wait.Tick += delegate { wait.Stop(); onWait(); };
                Go(0);
            }

            static Bitmap Res(string name) { return new Bitmap(typeof(SettingsForm).Assembly.GetManifestResourceStream(name)); }

            Label Put(Control parent, int x, int y, int w, int h, string t, float pt, FontStyle st, Color c)
            {
                Label l = s.Text1(t, 10F, FontStyle.Regular);
                l.Font = Fz(pt, st); l.ForeColor = c; l.SetBounds(Z(x), Z(y), Z(w), Z(h));
                parent.Controls.Add(l);
                return l;
            }
            LinkLabel PutLink(int x, int y, int w, string t, Action a) { LinkLabel l = s.Link(t, a); l.SetBounds(Z(x), Z(y), Z(w), Z(24)); Controls.Add(l); return l; }
            Button PutBtn(int x, int w, string t, Action a)
            {
                Button b = s.Btn(t, false);
                b.Font = Fz(11.5F, FontStyle.Bold); b.SetBounds(Z(x), Z(544), Z(w), Z(48)); b.Click += delegate { a(); };
                Controls.Add(b);
                return b;
            }

            void Go(int i)
            {
                cur = i; turn++; busy = null; failed = false; wait.Stop();
                title.Text = Titles[i]; lead.Text = Leads[i];
                pic.AccessibleName = "Google の画面の見本。" + Titles[i];
                for (int n = 0; n < 5; n++) foreach (Control c in only[n]) c.Visible = n == i;
                open.Visible = Urls[i] != null; back.Visible = i > 0 && i < Limit; fix.Visible = again.Visible = false;
                next.Visible = true; next.Text = i == Copy ? "手で貼り付ける" : i == Limit ? "あとでやる" : "押した・次へ";
                Tone(open, i != 1); Tone(next, i == 1);   // 2 枚目は、開いてあるページの続き
                box.Visible = reg.Visible = false; box.Text = ""; sub.Visible = true;
                Invalidate(); pic.Invalidate();
                Listen(i == Copy);
                if (i == Copy) { Say("コピーを待っています…", "見るのは、この画面を開いている間だけです。"); Look(true); }
                ActiveControl = i == 1 || i == Copy ? next : open;
            }

            void Say(string a, string b) { say.Text = a; sub.Text = b; }

            void Manual()
            {
                if (cur != Copy) return;   // 開いた時にもう受け取り終わっていた
                box.Visible = reg.Visible = true; sub.Visible = next.Visible = false;
                if (busy == null && !failed) Say("キーを貼り付けて「登録」を押してください。人には見せないでください。", "");
                box.Focus();
            }

            void Try(string key)
            {
                if (key == busy) return;   // 1 回のコピーで、知らせが何度か来ることがある
                busy = last = key; failed = false; turn++; wait.Stop();
                fix.Visible = again.Visible = false; reg.Enabled = false;
                Say("キーを確かめています…", "");
                Ask(key, turn, LooksLikeKey(key) ? 3 : 0);
            }

            void Ask(string key, int my, int left)
            {
                s.SaveKey(key, delegate(string err, string code)
                {
                    if (IsDisposed || my != turn) return;
                    bool notReady = code == "SERVICE_DISABLED" || code == "accessNotConfigured", bad = code == "API_KEY_INVALID" || code == "keyInvalid";
                    if (err != null && left > 0 && (notReady || bad))
                    {
                        Say("Google の側に反映されるのを待っています…", "作った直後は、少し時間がかかることがあります。このまま 30 秒ほどお待ちください。");
                        onWait = delegate { Ask(key, my, left - 1); };
                        wait.Interval = Store.IsTest ? 700 : 10000; wait.Start();
                        return;
                    }
                    busy = null; reg.Enabled = true;
                    if (err == null) { Go(Limit); lead.Text = "キーを登録できました。最後におすすめの設定です。" + Leads[Limit]; Front(); return; }
                    failed = true; again.Visible = code != "";
                    if (notReady) Fail(err, "キーと同じプロジェクトで「有効にする」を押してから、もう一度確かめてください。", "有効にするページを開く", EnableUrl);
                    else if (bad) Fail(err, "丸印のボタンで、もう一度コピーしてください。閉じてしまった時は、一覧から見られます。", "キーの一覧を開く", KeysUrl);
                    else if (code == "API_KEY_SERVICE_BLOCKED") Fail(err, "キーの「API の制限」で YouTube Data API v3 を選んで保存してから、もう一度確かめてください。", "キーの一覧を開く", KeysUrl);
                    else Fail(err, "", "", null);
                    Front();
                });
            }

            void Fail(string err, string how, string button, string url)
            {
                Say(err, how); fix.Text = button; fixUrl = url; fix.Visible = url != null;
                if (box.Visible && how != "") say.Text = err + "。" + how;   // 貼り付け欄が 2 行目を使っている時
                again.Left = Z(url == null ? 24 : 286);
                Tone(fix, true);
            }

            // Chrome の後ろに隠れている時に、結果を見える所へ出す
            void Front() { if (ActiveForm == this) return; TopMost = true; TopMost = false; Activate(); }

            void Look(bool entry)
            {
                string t = "";
                try
                {
                    if (Clipboard.ContainsData("ExcludeClipboardContentFromMonitorProcessing")) return;   // パスワード管理のアプリなどが「見ないで」と付ける印
                    if (Clipboard.ContainsText()) t = Clipboard.GetText().Trim();
                }
                catch (ExternalException) { return; }   // ほかのアプリが使っている最中
                if (LooksLikeKey(t)) { if (!entry || t != s.app.Cfg.GetKey()) Try(t); }
                else if (!entry && t != "" && busy == null && !failed && !box.Visible) Say("コピーされたのは、キーではないようです。", "丸印のボタンでコピーしてください。うまくいかない時は「手で貼り付ける」を押してください。");
            }

            [DllImport("user32.dll")] static extern bool AddClipboardFormatListener(IntPtr h);
            [DllImport("user32.dll")] static extern bool RemoveClipboardFormatListener(IntPtr h);
            void Listen(bool on)
            {
                if (on == listening) return;
                listening = on;
                if (on) AddClipboardFormatListener(Handle); else RemoveClipboardFormatListener(Handle);
            }
            protected override void WndProc(ref Message m)
            {
                base.WndProc(ref m);
                if (m.Msg == 0x031D && listening) Look(false);   // WM_CLIPBOARDUPDATE
            }
            protected override void OnFormClosed(FormClosedEventArgs e) { Listen(false); turn++; wait.Stop(); base.OnFormClosed(e); }
            protected override void Dispose(bool all)
            {
                if (all) { wait.Dispose(); stopShot.Dispose(); foreach (Bitmap b in shots) b.Dispose(); }
                base.Dispose(all);
            }

            void DrawShot(Graphics g, Bitmap b, Control c)
            {
                if (z != 1F) g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(b, new Rectangle(1, 1, c.Width - 2, c.Height - 2));
                using (Pen p = new Pen(Color.FromArgb(205, 200, 196))) g.DrawRectangle(p, 0, 0, c.Width - 1, c.Height - 1);
            }

            const TextFormatFlags Center = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding;

            void PaintShot(object o, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                DrawShot(g, shots[cur], pic);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                if (cur == Copy)
                {
                    Rectangle r = new Rectangle(Z(88), Z(250), Z(417), Z(23));
                    using (SolidBrush b = new SolidBrush(Soft)) g.FillRectangle(b, r);
                    TextRenderer.DrawText(g, "あなたのキーが出ます", Fz(9.5F, FontStyle.Bold), r, Accent, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                }
                for (int i = 0; i < Marks[cur].Length; i++)
                {
                    Rectangle m = Marks[cur][i]; m.Inflate(8, 8);
                    float d = Math.Min(44, m.Height) * z;
                    using (GraphicsPath p = new GraphicsPath())
                    using (Pen pen = new Pen(Ring, 5 * z))
                    {
                        p.AddArc(m.Left * z, m.Top * z, d, d, 180, 90); p.AddArc(m.Right * z - d, m.Top * z, d, d, 270, 90);
                        p.AddArc(m.Right * z - d, m.Bottom * z - d, d, d, 0, 90); p.AddArc(m.Left * z, m.Bottom * z - d, d, d, 90, 90);
                        p.CloseFigure(); g.DrawPath(pen, p);
                    }
                    Rectangle tag = new Rectangle(Z(m.Right + 12), Z(m.Top + m.Height / 2 - 18), Z(36), Z(36));
                    if (Marks[cur].Length > 1) { Dot(g, tag, Ring, Ring, Color.White, (i + 1).ToString(), 13F); continue; }
                    tag.Width = Z(66);   // 1 か所だけの時は、上の手順の番号と紛れないように「ここ」と書く
                    using (GraphicsPath p = new GraphicsPath())
                    using (SolidBrush b = new SolidBrush(Ring))
                    {
                        p.AddArc(tag.X, tag.Y, tag.Height, tag.Height, 90, 180); p.AddArc(tag.Right - tag.Height, tag.Y, tag.Height, tag.Height, 270, 180);
                        p.CloseFigure(); g.FillPath(b, p);
                    }
                    TextRenderer.DrawText(g, "ここ", Fz(12F, FontStyle.Bold), tag, Color.White, Center);
                }
            }

            void Dot(Graphics g, Rectangle r, Color fill, Color line, Color ink, string t, float pt)
            {
                using (SolidBrush b = new SolidBrush(fill)) g.FillEllipse(b, r);
                using (Pen p = new Pen(line, 1.5F * z)) g.DrawEllipse(p, r);
                if (t != null) { TextRenderer.DrawText(g, t, Fz(pt, FontStyle.Bold), r, ink, Center); return; }
                using (Pen p = new Pen(ink, 3 * z)) g.DrawLines(p, new[] { new PointF(r.X + r.Width * .27F, r.Y + r.Height * .53F), new PointF(r.X + r.Width * .44F, r.Y + r.Height * .69F), new PointF(r.X + r.Width * .74F, r.Y + r.Height * .34F) });
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                for (int i = 0; i < 4; i++)
                    Dot(e.Graphics, new Rectangle(Z(24 + i * 40), Z(17), Z(30), Z(30)), i <= cur ? Accent : Card, i <= cur ? Accent : Line, i <= cur ? Color.White : Sub, i < cur ? null : (i + 1).ToString(), 10.5F);
            }
        }
    }
}
