using System;
using System.Drawing;
using System.Windows.Forms;

namespace LiveOpener
{
    // API キーを自分で用意してもらうための案内。Google のページを順番に開く
    public partial class SettingsForm
    {
        static readonly string[,] Steps =
        {
            { "プロジェクトを作る", "Google にログインして「作成」を押す。名前は何でもよい。", "https://console.cloud.google.com/projectcreate" },
            { "YouTube Data API v3 を有効にする", "上の欄で今作ったプロジェクトを選び、「有効にする」を押す。", "https://console.cloud.google.com/apis/library/youtube.googleapis.com" },
            { "API キーを作る", "「認証情報を作成」→「API キー」。「API の制限」で YouTube Data API v3 だけを選んで作る。", "https://console.cloud.google.com/apis/credentials" },
        };

        void ShowKeyGuide()
        {
            Form f = new Form();
            f.Text = "API キーを用意する"; f.Icon = Icon; f.Font = Font; f.AutoScaleMode = AutoScaleMode.None; f.BackColor = Page; f.ForeColor = Ink;
            f.StartPosition = FormStartPosition.CenterParent; f.FormBorderStyle = FormBorderStyle.FixedDialog; f.MinimizeBox = false; f.MaximizeBox = false; f.ShowInTaskbar = false;
            f.ClientSize = new Size(S(640), S(470));
            Label top = Text1("最初の 1 回だけ、自分の Google アカウントで作ります。上から順に進めてください。", 10F, FontStyle.Regular);
            top.SetBounds(S(20), S(14), S(600), S(26)); f.Controls.Add(top);
            int y = 48;
            for (int i = 0; i < Steps.GetLength(0); i++, y += 88)
            {
                string url = Steps[i, 2];
                Panel p = StepPanel(f, y, i + 1, Steps[i, 0], Steps[i, 1]);
                Button b = Btn("ページを開く", i == 0);
                b.SetBounds(S(600 - 14 - 110), S(23), S(110), S(32));
                b.Click += delegate { OpenUrl(url); };
                p.Controls.Add(b);
            }
            Panel last = StepPanel(f, y, 4, "できたキーを貼って登録する", "キーはこの PC の中だけに、暗号化して保存します。人には見せないでください。");
            last.Height = S(108);
            TextBox box = new TextBox();
            box.BorderStyle = BorderStyle.FixedSingle; box.UseSystemPasswordChar = true; box.SetBounds(S(52), S(68), S(410), S(28));
            last.Controls.Add(box);
            Button reg = Btn("登録", true);
            reg.SetBounds(S(600 - 14 - 110), S(66), S(110), S(32));
            last.Controls.Add(reg);
            Label res = Text1("", 9.5F, FontStyle.Regular);
            res.ForeColor = Accent; res.SetBounds(S(20), S(y + 116), S(600), S(26)); f.Controls.Add(res);
            reg.Click += delegate
            {
                reg.Enabled = false; res.Text = "確かめています…";
                SaveKey(box.Text, delegate(string err)
                {
                    if (f.IsDisposed) return;
                    if (err == null) { f.Close(); return; }
                    reg.Enabled = true; res.Text = err;
                });
            };
            using (f) f.ShowDialog(this);
        }

        Panel StepPanel(Form f, int y, int n, string title, string body)
        {
            Panel p = new Panel();
            p.BackColor = Card; p.SetBounds(S(20), S(y), S(600), S(80));
            p.Paint += delegate(object s, PaintEventArgs e) { using (Pen pen = new Pen(Line)) e.Graphics.DrawRectangle(pen, 0, 0, p.Width - 1, p.Height - 1); };
            Label num = Text1(n.ToString(), 16F, FontStyle.Bold); num.ForeColor = Accent; num.TextAlign = ContentAlignment.MiddleCenter; num.SetBounds(S(8), S(10), S(38), S(34)); p.Controls.Add(num);
            Label t = Text1(title, 10.5F, FontStyle.Bold); t.SetBounds(S(50), S(8), S(415), S(24)); p.Controls.Add(t);
            Label d = Text1(body, 9.5F, FontStyle.Regular); d.ForeColor = Sub; d.TextAlign = ContentAlignment.TopLeft; d.SetBounds(S(50), S(33), n == 4 ? S(535) : S(415), S(42)); p.Controls.Add(d);
            if (n == 4) d.Height = S(24);
            f.Controls.Add(p);
            return p;
        }
    }
}
