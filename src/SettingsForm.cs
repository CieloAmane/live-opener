using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace LiveOpener
{
    public partial class SettingsForm : Form
    {
        static readonly Color Page = Color.FromArgb(255, 249, 241), Card = Color.White, Line = Color.FromArgb(236, 217, 196),
            Ink = Color.FromArgb(62, 44, 32), Sub = Color.FromArgb(125, 98, 78), Accent = Color.FromArgb(196, 88, 20), Soft = Color.FromArgb(255, 236, 214);

        readonly TrayApp app;
        readonly float k;   // 画面の拡大率
        readonly FlowLayoutPanel list = new FlowLayoutPanel();
        readonly TextBox urlBox = new TextBox();
        readonly Button addBtn, keyBtn, okBtn;
        readonly Label keyMsg = new Label();
        readonly Label msg = new Label(), status = new Label();
        readonly LinkLabel verLink, noteLink;
        readonly Button upBtn;
        readonly Dictionary<string, Label> stateLabels = new Dictionary<string, Label>();
        readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer();
        readonly Dictionary<string, PictureBox> pics = new Dictionary<string, PictureBox>();
        readonly Label listHead;
        readonly ToolTip tips = new ToolTip();
        readonly Panel low = new Panel();   // 一覧より下の部分。一覧の高さに合わせて動く
        const int W = 950, Top0 = 112, LowH = 260, RowH = 42, Gap = 4, MaxRows = 10, IconPx = 32;

        int S(int px) { return (int)Math.Round(px * k); }

        public SettingsForm(TrayApp app)
        {
            this.app = app;
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) k = g.DpiX / 96f;
            AutoScaleMode = AutoScaleMode.None;
            Font = F(10F, FontStyle.Regular);
            Text = "live-opener";
            Icon = TrayApp.AppIcon();
            BackColor = Page; ForeColor = Ink;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(S(W), S(600));   // 高さは Rebuild で決まる

            Label h = Text1("配信が始まったら、選んだ画面に Chrome で開きます", 12.5F, FontStyle.Bold);
            h.SetBounds(S(24), S(12), S(W - 48 - 270), S(30));
            Controls.Add(h);
            verLink = Link("", delegate { app.CheckUpdate(true); });
            verLink.TextAlign = ContentAlignment.MiddleRight;
            verLink.SetBounds(S(W - 24 - 240), S(12), S(240), S(30));
            Controls.Add(verLink);
            upBtn = Btn("", true);
            upBtn.SetBounds(S(W - 24 - 180), S(10), S(180), S(32));
            upBtn.Click += delegate { app.DoUpdate(); };
            Controls.Add(upBtn);
            noteLink = Link("更新内容", delegate { if (app.NewVersion != null) ShowText(app.NewVersion.Version + " の更新内容", app.NewVersion.Notes); });
            noteLink.TextAlign = ContentAlignment.MiddleRight;
            noteLink.SetBounds(S(W - 24 - 180 - 8 - 70), S(12), S(70), S(30));
            Controls.Add(noteLink);

            Label a = Text1("チャンネルの URL", 10F, FontStyle.Regular);
            a.SetBounds(S(24), S(49), S(124), S(28));
            Controls.Add(a);
            urlBox.SetBounds(S(150), S(50), S(W - 24 - 110 - 10 - 150), S(28));
            urlBox.BorderStyle = BorderStyle.FixedSingle;
            urlBox.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Add(); } };
            Controls.Add(urlBox);
            addBtn = Btn("登録する", false);
            addBtn.SetBounds(S(W - 24 - 110), S(48), S(110), S(31));
            addBtn.Click += delegate { Add(); };
            Controls.Add(addBtn);

            listHead = Text1("", 10.5F, FontStyle.Bold);
            listHead.SetBounds(S(24), S(85), S(210), S(24));
            Controls.Add(listHead);
            msg.SetBounds(S(238), S(85), S(W - 24 - 238), S(24));
            msg.ForeColor = Accent; msg.TextAlign = ContentAlignment.MiddleRight; msg.AutoEllipsis = true;
            Controls.Add(msg);
            list.Location = new Point(S(24), S(Top0));
            list.AutoScroll = true;
            list.FlowDirection = FlowDirection.TopDown;
            list.WrapContents = false;
            Controls.Add(list);
            low.Size = new Size(S(W), S(LowH));
            Controls.Add(low);

            Label kl = Text1("YouTube との接続", 10F, FontStyle.Regular);
            kl.SetBounds(S(24), S(0), S(140), S(32));
            low.Controls.Add(kl);
            keyMsg.SetBounds(S(168), S(0), S(W - 24 - 150 - 10 - 168), S(32)); keyMsg.TextAlign = ContentAlignment.MiddleLeft;
            low.Controls.Add(keyMsg);
            keyBtn = Btn("", false);
            keyBtn.SetBounds(S(W - 24 - 150), S(0), S(150), S(32));
            keyBtn.Click += delegate { ShowKeyGuide(); };
            low.Controls.Add(keyBtn);

            Panel cp = new Panel();
            cp.BackColor = Soft; cp.SetBounds(S(24), S(38), S(W - 48), S(80));
            low.Controls.Add(cp);
            CheckBox agree = new CheckBox();
            agree.Text = "下の 3 つに同意し、見張るチャンネルの配信や枠を、選んだ時に、その都度の確認なしで自動で開いて再生することを許可します";
            agree.CheckAlign = ContentAlignment.TopLeft; agree.TextAlign = ContentAlignment.TopLeft;
            agree.Checked = app.Cfg.Consented;
            agree.SetBounds(S(14), S(7), S(W - 48 - 28), S(24));
            cp.Controls.Add(agree);
            LinkLabel l1 = Link("YouTube 利用規約", delegate { OpenUrl("https://www.youtube.com/t/terms"); });
            LinkLabel l2 = Link("Google プライバシーポリシー", delegate { OpenUrl("https://www.google.com/policies/privacy"); });
            LinkLabel l3 = Link("このアプリのプライバシーポリシー", delegate { OpenDoc("PRIVACY.txt"); });
            l1.SetBounds(S(32), S(31), S(130), S(22)); l2.SetBounds(S(168), S(31), S(190), S(22)); l3.SetBounds(S(366), S(31), S(240), S(22));
            cp.Controls.Add(l1); cp.Controls.Add(l2); cp.Controls.Add(l3);
            Label src = Text1("このアプリは YouTube API Services を使い、チャンネル名・アイコン・配信の状態を YouTube から取得しています。", 9F, FontStyle.Regular);
            src.ForeColor = Sub; src.SetBounds(S(32), S(54), S(W - 48 - 46), S(20));
            cp.Controls.Add(src);

            AddChime(S(125));

            CheckBox front = new CheckBox();
            front.Text = "もう開いている配信は、新しく開かずに、そのタブを選んだ画面の手前に出す（操作は今使っている窓のまま）";
            front.Checked = app.Cfg.Front;
            front.SetBounds(S(24), S(161), S(W - 48), S(26));
            front.CheckedChanged += delegate { app.Cfg.Front = front.Checked; Store.Save(app.Cfg); };
            low.Controls.Add(front);

            CheckBox auto = new CheckBox();
            auto.Text = "PC を起動したら自動で見張りを始める";
            auto.Checked = app.Cfg.AutoStart;
            auto.SetBounds(S(24), S(187), S(310), S(26));
            auto.CheckedChanged += delegate
            {
                app.Cfg.AutoStart = auto.Checked;
                Store.Save(app.Cfg);
                if (app.Cfg.Started) Store.ApplyAutoStart(auto.Checked);
            };
            low.Controls.Add(auto);

            // YouTube API の公式ロゴ。形も色も変えず、周りの余白だけ詰めて出す
            PictureBox logo = new PictureBox();
            logo.SetBounds(S(W - 24 - 310 - 14 - 193), S(196), S(193), S(36));
            logo.Cursor = Cursors.Hand; logo.AccessibleName = "Developed with YouTube";
            if (logoImg == null) logoImg = new Bitmap(typeof(SettingsForm).Assembly.GetManifestResourceStream("logo.png"));
            logo.Paint += delegate(object o, PaintEventArgs e)
            {
                e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                e.Graphics.DrawImage(logoImg, logo.ClientRectangle, new Rectangle(84, 74, 536, 100), GraphicsUnit.Pixel);
            };
            logo.Click += delegate { OpenUrl("https://www.youtube.com/"); };
            low.Controls.Add(logo);

            status.SetBounds(S(24), S(213), S(330), S(42)); status.AutoEllipsis = true;
            status.ForeColor = Sub;
            low.Controls.Add(status);

            Button num = Btn("画面の番号を表示", false);
            num.SetBounds(S(W - 24 - 150 - 10 - 150), S(197), S(150), S(34));
            num.Click += delegate { NumberOverlay.ShowAll(); };
            low.Controls.Add(num);
            Button ok = Btn(app.Cfg.Started ? "閉じる" : "見張りを始める", true);
            ok.SetBounds(S(W - 24 - 150), S(197), S(150), S(34));
            ok.Click += delegate { if (!app.Cfg.Started) app.Begin(); Close(); };
            okBtn = ok;
            agree.CheckedChanged += delegate
            {
                app.Cfg.Consented = agree.Checked;
                Store.Save(app.Cfg);
                if (!agree.Checked && app.Cfg.Started) app.StopWatching();
                Refresh2();
            };
            low.Controls.Add(ok);

            Rebuild();
            app.Changed += Refresh2;
            FormClosed += delegate { app.Changed -= Refresh2; tick.Dispose(); tips.Dispose(); };
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplay;
            FormClosed += delegate { Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplay; };
            Refresh2();
            ActiveControl = app.Cfg.Started ? ok : keyBtn;
        }

        // 配信が始まった時の合図。音の種類・音量・試し聞き
        void AddChime(int y)
        {
            Label l = Text1("配信が始まった時の合図", 10F, FontStyle.Regular);
            l.SetBounds(S(24), y, S(166), S(30));
            low.Controls.Add(l);
            ComboBox kind = Combo(S(194), S(150)), vol = Combo(S(352), S(110));
            kind.Top = vol.Top = y + S(2);
            kind.AccessibleName = "合図の音"; vol.AccessibleName = "合図の音量";
            foreach (string n in Chime.Names) kind.Items.Add(n);
            kind.SelectedIndex = Array.IndexOf(Chime.Keys, app.Cfg.Chime);
            for (int v = 10; v <= 100; v += 10) vol.Items.Add("音量 " + v + "%");
            vol.MaxDropDownItems = vol.Items.Count;
            vol.SelectedIndex = Math.Max(0, (app.Cfg.ChimeVol + 5) / 10 - 1);
            tips.SetToolTip(kind, "配信が始まったのを見つけた時に、1 回だけ鳴らします。\n枠を先に開いてあった時も鳴らします。枠が開いた時には鳴らしません。");
            Button hear = Btn("試し聞き", false);
            hear.SetBounds(S(470), y, S(92), S(30));
            Action set = delegate { vol.Enabled = hear.Enabled = kind.SelectedIndex > 0; hear.BackColor = hear.Enabled ? Soft : Page; };
            kind.SelectedIndexChanged += delegate { app.Cfg.Chime = Chime.Keys[kind.SelectedIndex]; Store.Save(app.Cfg); set(); };
            vol.SelectedIndexChanged += delegate { app.Cfg.ChimeVol = (vol.SelectedIndex + 1) * 10; Store.Save(app.Cfg); };
            hear.Click += delegate
            {
                hear.Enabled = false; hear.BackColor = Page;
                Chime.Play(app.Cfg.Chime, app.Cfg.ChimeVol, delegate { try { BeginInvoke(set); } catch (InvalidOperationException) { } });
            };
            set();
            low.Controls.Add(kind); low.Controls.Add(vol); low.Controls.Add(hear);
            Label by = Text1("声: VOICEVOX:ずんだもん", 9F, FontStyle.Regular);
            by.ForeColor = Sub; by.SetBounds(S(576), y, S(W - 24 - 576), S(30));
            low.Controls.Add(by);
        }

        void OnDisplay(object s, EventArgs e) { if (IsHandleCreated && !IsDisposed) BeginInvoke((Action)Rebuild); }

        // 文字と絵の部品は使い回す（画面を開くたびに作ると溜まる）
        static Image logoImg;
        static readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();
        static Font F(float size, FontStyle st)
        {
            Font f; string k = size + "/" + st;
            if (!fonts.TryGetValue(k, out f)) fonts[k] = f = new Font("Yu Gothic UI", size, st);
            return f;
        }

        Label Text1(string s, float size, FontStyle st)
        {
            Label l = new Label();
            l.Text = s; l.Font = F(size, st); l.AutoEllipsis = true; l.UseMnemonic = false;
            l.TextAlign = ContentAlignment.MiddleLeft;
            return l;
        }

        Button Btn(string s, bool main)
        {
            Button b = new Button();
            b.Text = s; b.FlatStyle = FlatStyle.Flat; b.UseVisualStyleBackColor = false; b.Cursor = Cursors.Hand;
            Tone(b, main);
            return b;
        }

        // main = その画面でいちばん押してほしいボタン
        static void Tone(Button b, bool main)
        {
            b.BackColor = main ? Accent : Soft; b.ForeColor = main ? Color.White : Ink;
            b.FlatAppearance.BorderColor = main ? Accent : Line;
            b.FlatAppearance.MouseOverBackColor = main ? Color.FromArgb(170, 72, 12) : Color.FromArgb(255, 224, 190);
        }

        LinkLabel Link(string s, Action a)
        {
            LinkLabel l = new LinkLabel();
            l.Text = s; l.LinkColor = Accent; l.ActiveLinkColor = Ink; l.VisitedLinkColor = Accent; l.TextAlign = ContentAlignment.MiddleLeft;
            l.LinkClicked += delegate { a(); };
            return l;
        }

        // 文章の中のリンクも通るので、https のほかは開かない
        static void OpenUrl(string u) { if (!u.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return; try { System.Diagnostics.Process.Start(u); } catch (Exception ex) { Store.Log("リンクを開けない: " + ex.Message); } }

        // exe に入れてある文書を窓で出す
        void OpenDoc(string name)
        {
            string body;
            using (System.IO.Stream st = typeof(SettingsForm).Assembly.GetManifestResourceStream(name))
            using (System.IO.StreamReader sr = new System.IO.StreamReader(st, System.Text.Encoding.UTF8)) body = sr.ReadToEnd();
            ShowText("live-opener", body);
        }

        void ShowText(string title, string body)
        {
            Form f = new Form();
            f.Text = title; f.Icon = Icon; f.Font = Font; f.AutoScaleMode = AutoScaleMode.None; f.StartPosition = FormStartPosition.CenterParent;
            f.ClientSize = new Size(S(640), S(520)); f.BackColor = Page; f.Padding = new Padding(S(18)); f.ShowInTaskbar = false; f.MinimizeBox = false;
            RichTextBox t = new RichTextBox();
            t.Dock = DockStyle.Fill; t.ReadOnly = true; t.BorderStyle = BorderStyle.None; t.BackColor = Page; t.ForeColor = Ink; t.Text = body.Replace("\r\n", "\n").Replace("\n", "\r\n");
            t.LinkClicked += delegate(object s, LinkClickedEventArgs e) { OpenUrl(e.LinkText); };
            f.Controls.Add(t);
            using (f) f.ShowDialog(this);
        }

        // 1 回だけ問い合わせて、使えるキーの時だけ保存する。done には失敗の理由（成功は null）と、YouTube が返したエラーの名前
        void SaveKey(string text, Action<string, string> done)
        {
            string k = text.Trim();
            if (k.Length == 0) { done("キーを貼ってから押してください。", ""); return; }
            if (!System.Text.RegularExpressions.Regex.IsMatch(k, "^[\\x21-\\x7E]+$")) { done("キーに使えない文字が入っています。もう一度コピーしてください。", ""); return; }
            string apiBase = app.Cfg.ApiBase;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err = null, code = "";
                try { new YouTubeApi(apiBase, k).Channels("id=UC_x5XG1OV2P6uZZ5FSM9Ttw"); } catch (Exception ex) { err = ex.Message; ApiException a = ex as ApiException; if (a != null) code = a.Code; }   // Google Developers の公式チャンネル
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        if (err == null) { app.Cfg.SetKey(k); Store.Save(app.Cfg); Refresh2(); app.Retry(); }
                        done(err, code);
                    });
                }
                catch (InvalidOperationException) { }
            });
        }

        void Rebuild()
        {
            int n = app.Cfg.Channels.Count, row = S(RowH) + S(Gap);
            // 10 件まで並べ、それより多い分は一覧の中で回して見る。画面が低い時は入る数だけ
            Rectangle wa = (Visible ? Screen.FromControl(this) : Screen.FromPoint(Cursor.Position)).WorkingArea;
            int fit = (wa.Height - SizeFromClientSize(Size.Empty).Height - S(Top0) - S(8) - S(LowH)) / row;
            int rows = Math.Max(2, Math.Min(n, Math.Min(MaxRows, fit)));
            int w = W - 48 - (n > rows ? 22 : 0);
            int y = -list.AutoScrollPosition.Y;
            bool added = n > list.Controls.Count && list.Controls.Count > 0;
            SuspendLayout(); list.SuspendLayout();
            while (list.Controls.Count > 0) list.Controls[0].Dispose();
            stateLabels.Clear(); pics.Clear();
            list.Size = new Size(S(W - 48), row * rows);
            low.Top = list.Bottom + S(8);
            ClientSize = new Size(S(W), low.Bottom);
            if (Visible && Bottom > wa.Bottom) Top = Math.Max(wa.Top, wa.Bottom - Height);
            List<MonitorItem> mons = Monitors.All();
            foreach (ChannelCfg c in app.Cfg.Channels) list.Controls.Add(Row(c, mons, w));
            if (n == 0)
            {
                Label l = Text1("まだ登録がありません。上の欄に URL を貼って登録してください。", 10F, FontStyle.Regular);
                l.Size = new Size(S(w), S(RowH)); l.Margin = Padding.Empty;
                list.Controls.Add(l);
            }
            list.ResumeLayout(); ResumeLayout();
            if (added) list.ScrollControlIntoView(list.Controls[n - 1]);   // 登録した 1 件が見える所まで送る
            else list.AutoScrollPosition = new Point(0, y);
            Refresh2();
        }

        Panel Row(ChannelCfg c, List<MonitorItem> mons, int w)
        {
            Panel p = new Panel();
            p.BackColor = Card; p.Size = new Size(S(w), S(RowH)); p.Margin = new Padding(0, 0, 0, S(Gap));
            p.Paint += delegate(object s, PaintEventArgs e) { using (Pen pen = new Pen(Line)) e.Graphics.DrawRectangle(pen, 0, 0, p.Width - 1, p.Height - 1); };

            CheckBox en = new CheckBox();
            en.Checked = c.Enabled; en.AccessibleName = c.Name + " を見張る";
            en.SetBounds(S(12), S(11), S(18), S(20));
            en.CheckedChanged += delegate { c.Enabled = en.Checked; c.FramesKnown = false; Store.Save(app.Cfg); Refresh2(); app.CheckNow(); };
            p.Controls.Add(en);

            // アイコン。取れるまでと取れない時は、名前の 1 文字目を出しておく
            PictureBox pic = new PictureBox();
            pic.SetBounds(S(36), S((RowH - IconPx) / 2), S(IconPx), S(IconPx)); pic.BackColor = Soft;
            pic.Paint += delegate(object s, PaintEventArgs e)
            {
                if (pic.Image == null && c.Name.Length > 0) TextRenderer.DrawText(e.Graphics, System.Globalization.StringInfo.GetNextTextElement(c.Name), F(12F, FontStyle.Bold), pic.ClientRectangle, Accent, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            };
            p.Controls.Add(pic);
            pics[c.ChannelId] = pic;

            int xDel = w - 10 - 48, xTest = xDel - 6 - 92, xMode = xTest - 8 - 124, xMon = xMode - 8 - 190, xWhen = xMon - 8 - 136;
            Label name = Text1(c.Name, 10F, FontStyle.Bold);
            name.SetBounds(S(76), S(2), S(xWhen - 8 - 76), S(21));
            p.Controls.Add(name);
            Label st = Text1("", 9F, FontStyle.Regular);
            st.SetBounds(S(76), S(22), S(xWhen - 8 - 76), S(17));
            p.Controls.Add(st);
            stateLabels[c.ChannelId] = st;

            ComboBox when = Combo(S(xWhen), S(136));
            List<int> times = WhenTimes();
            if (!times.Contains(c.When)) times.Add(c.When);
            foreach (int m in times) when.Items.Add(WhenText(m));
            when.SelectedIndex = times.IndexOf(c.When);
            when.MaxDropDownItems = times.Count;   // 全部を一度に見せる（送りを出さない）
            tips.SetToolTip(when, "配信開始時: 配信が始まった時に開きます。\n枠が立ったら: 枠（待機所）が立った時に、すぐ開きます。\n配信〇分前: 枠の予定時刻の〇分前に開きます。\n下の 2 つは、配信が始まった時にもう一度確かめて、Chrome で開いていなければ開きます。");
            when.SelectedIndexChanged += delegate
            {
                c.When = times[when.SelectedIndex]; c.FramesKnown = false; Store.Save(app.Cfg);
                msg.Text = c.When == ChannelCfg.AtFrame ? "次に立つ枠から開きます: " + c.Name : "";
                app.CheckNow();
            };
            p.Controls.Add(when);

            ComboBox mon = Combo(S(xMon), S(190));
            int sel = -1;
            for (int i = 0; i < mons.Count; i++) { mon.Items.Add(mons[i]); if (mons[i].Id == c.MonitorId) sel = i; }
            if (sel < 0 && !string.IsNullOrEmpty(c.MonitorId)) { mon.Items.Add("前に選んだ画面（未接続）"); sel = mon.Items.Count - 1; }
            if (sel < 0) for (int i = 0; i < mons.Count; i++) if (mons[i].Primary) sel = i;
            if (sel >= 0) mon.SelectedIndex = sel;
            mon.SelectedIndexChanged += delegate { MonitorItem m = mon.SelectedItem as MonitorItem; if (m != null) { c.MonitorId = m.Id; Store.Save(app.Cfg); } };
            p.Controls.Add(mon);

            ComboBox mode = Combo(S(xMode), S(124));
            mode.Items.Add("窓を最大化"); mode.Items.Add("動画を全画面");
            mode.SelectedIndex = c.Mode == "full" ? 1 : 0;
            mode.SelectedIndexChanged += delegate { c.Mode = mode.SelectedIndex == 1 ? "full" : "max"; Store.Save(app.Cfg); };
            p.Controls.Add(mode);

            Button test = Btn("試しに開く", false);
            test.SetBounds(S(xTest), S(6), S(92), S(30));
            test.Click += delegate
            {
                test.Enabled = false;
                app.TryOpen(c, delegate { if (!test.IsDisposed) test.Enabled = true; });
            };
            p.Controls.Add(test);
            Button del = Btn("外す", false);
            del.SetBounds(S(xDel), S(6), S(48), S(30));
            del.Click += delegate
            {
                if (MessageBox.Show(this, c.Name + "\nを見張りから外しますか？", "live-opener", MessageBoxButtons.OKCancel) != DialogResult.OK) return;
                app.Cfg.Channels.Remove(c); Store.Save(app.Cfg); BeginInvoke((Action)Rebuild);
            };
            p.Controls.Add(del);
            return p;
        }

        // 選択欄に出す順: 配信開始時、枠が立ったら、5 分前から 60 分前まで 5 分刻み
        public static List<int> WhenTimes()
        {
            List<int> t = new List<int>(new int[] { 0, ChannelCfg.AtFrame });
            for (int m = 5; m <= 60; m += 5) t.Add(m);
            return t;
        }

        public static string WhenText(int m)
        {
            return m == 0 ? "配信開始時" : m == ChannelCfg.AtFrame ? "枠が立ったら" : "配信 " + m + " 分前";
        }

        ComboBox Combo(int x, int w)
        {
            ComboBox b = new NoWheelCombo();
            b.DropDownStyle = ComboBoxStyle.DropDownList;
            b.SetBounds(x, S(8), w, S(28));
            return b;
        }

        void LoadIcon(ChannelCfg c)
        {
            PictureBox pic; int px = S(IconPx); string url = c.IconUrl;
            if (string.IsNullOrEmpty(url) || !pics.TryGetValue(c.ChannelId, out pic) || (string)pic.Tag == url) return;
            pic.Tag = url;
            Bitmap have = ChannelIcon.Cached(url, px);
            if (have != null) { pic.Image = have; return; }
            ThreadPool.QueueUserWorkItem(delegate
            {
                Bitmap b = ChannelIcon.Load(url, px);
                if (b == null) return;
                try { BeginInvoke((Action)delegate { ChannelIcon.Keep(url, px, b); if (!pic.IsDisposed) pic.Image = b; }); } catch (InvalidOperationException) { }
            });
        }

        void Refresh2()
        {
            listHead.Text = "登録済みチャンネル（" + app.Cfg.Channels.Count + "）";
            foreach (ChannelCfg c in app.Cfg.Channels)
            {
                LoadIcon(c);
                Label l; LiveState s;
                if (!stateLabels.TryGetValue(c.ChannelId, out l)) continue;
                bool has = app.States.TryGetValue(c.ChannelId, out s);
                l.Text = !c.Enabled ? "見張りオフ" : has ? TrayApp.StateText(s) : "";
                l.ForeColor = c.Enabled && has && s.Kind == LiveKind.Live ? Accent : Sub;
            }
            upBtn.Visible = app.NewVersion != null; verLink.Visible = !upBtn.Visible;
            if (app.NewVersion != null) upBtn.Text = app.Updating ? "更新しています…" : app.NewVersion.Version + " に更新する";
            upBtn.Enabled = !app.Updating; noteLink.Visible = app.NewVersion != null && app.NewVersion.Notes != "";
            verLink.Text = "バージョン " + Updater.Current + "　" + (app.UpdateChecking ? "確認しています…" : app.UpdateNote != "" ? app.UpdateNote : "更新を確認");
            if (app.UpdateError != null) { msg.Text = app.UpdateError; app.UpdateError = null; }
            bool hasKey = app.Cfg.GetKey() != "";
            keyMsg.ForeColor = Sub;
            keyMsg.Text = hasKey ? "API キーは登録済みです。" : "まだつながっていません。右のボタンから、案内のとおりに進めます。";
            keyBtn.Text = hasKey ? "キーを変える" : "YouTube とつなぐ";
            okBtn.Text = app.Cfg.Started ? "閉じる" : "見張りを始める";
            okBtn.Enabled = app.Cfg.Started || (hasKey && app.Cfg.Consented && app.Cfg.Channels.Count > 0);
            okBtn.BackColor = okBtn.Enabled ? Accent : Color.FromArgb(214, 198, 184);
            status.Text = !app.Cfg.Started ? (okBtn.Enabled ? "準備ができました" : "チャンネル・YouTube との接続・同意の 3 つが揃うと始められます") : app.Problem != null ? app.Problem : app.Paused ? "一時停止中" : app.LastCheck.HasValue ? "最後に確認した時刻 " + app.LastCheck.Value.ToString("HH:mm:ss") + app.Every() : "確認中…";
        }

        void Add()
        {
            string input = urlBox.Text;
            if (input.Trim().Length == 0) { msg.Text = "チャンネルの URL を貼ってください。"; return; }
            addBtn.Enabled = false; msg.Text = "チャンネルを探しています…";
            YouTubeApi api = app.Api();
            ThreadPool.QueueUserWorkItem(delegate
            {
                ChannelInfo info = null; string err = null;
                try { info = api.Resolve(input); } catch (Exception ex) { err = ex.Message; }
                try { BeginInvoke((Action)delegate { Added(info, err); }); } catch (InvalidOperationException) { }
            });
        }

        void Added(ChannelInfo info, string err)
        {
            addBtn.Enabled = true;
            if (info == null) { msg.Text = err; return; }
            foreach (ChannelCfg c in app.Cfg.Channels) if (c.ChannelId == info.Id) { msg.Text = "もう入っています: " + c.Name; return; }
            ChannelCfg n = new ChannelCfg();
            n.ChannelId = info.Id; n.Name = info.Name; n.UploadsId = info.UploadsId; n.IconUrl = info.IconUrl; n.InfoAt = Store.Now();
            if (app.Cfg.Channels.Count > 0) { n.MonitorId = app.Cfg.Channels[0].MonitorId; n.Mode = app.Cfg.Channels[0].Mode; n.When = app.Cfg.Channels[0].When; }
            app.Cfg.Channels.Add(n);
            Store.Save(app.Cfg);
            urlBox.Text = ""; msg.Text = "登録しました: " + info.Name;
            Rebuild();
            app.CheckNow();
        }
    }

    // 一覧を回した時に、上に乗った選択欄の中身が変わらないようにする
    class NoWheelCombo : ComboBox
    {
        protected override void OnMouseWheel(MouseEventArgs e) { if (!DroppedDown) ((HandledMouseEventArgs)e).Handled = true; else base.OnMouseWheel(e); }
    }

    class NumberOverlay : Form
    {
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams { get { CreateParams p = base.CreateParams; p.ExStyle |= 0x08000088; return p; } }

        public static void ShowAll()
        {
            Monitors.InRealPixels(delegate
            {
                foreach (MonitorItem m in Monitors.All())
                {
                    NumberOverlay f = new NumberOverlay();
                    f.AutoScaleMode = AutoScaleMode.None;
                    f.FormBorderStyle = FormBorderStyle.None;
                    f.StartPosition = FormStartPosition.Manual;
                    f.BackColor = Color.FromArgb(196, 88, 20);
                    int s = Math.Min(m.Bounds.W, m.Bounds.H) / 4;
                    f.Bounds = new Rectangle(m.Bounds.Left + (m.Bounds.W - s) / 2, m.Bounds.Top + (m.Bounds.H - s) / 2, s, s);
                    Label l = new Label();
                    l.Dock = DockStyle.Fill; l.Text = m.Number.ToString(); l.ForeColor = Color.White;
                    l.TextAlign = ContentAlignment.MiddleCenter;
                    l.Font = new Font("Yu Gothic UI", s * 0.6f, FontStyle.Bold, GraphicsUnit.Pixel);
                    f.FormClosed += delegate { l.Font.Dispose(); };
                    f.Controls.Add(l);
                    System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
                    t.Interval = 2500;
                    t.Tick += delegate { t.Dispose(); f.Close(); };
                    f.Show();
                    t.Start();
                }
            });
        }
    }
}
