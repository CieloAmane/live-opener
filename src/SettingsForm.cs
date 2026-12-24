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
        readonly LinkLabel verLink;
        readonly Button upBtn;
        readonly Dictionary<string, Label> stateLabels = new Dictionary<string, Label>();
        readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer();
        const int W = 720;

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
            ClientSize = new Size(S(W), S(626));

            Label h = Text1("配信が始まったら、選んだ画面に Chrome で開きます", 12.5F, FontStyle.Bold);
            h.SetBounds(S(24), S(18), S(W - 48 - 250), S(30));
            Controls.Add(h);
            verLink = Link("", delegate { app.CheckUpdate(true); });
            verLink.TextAlign = ContentAlignment.MiddleRight;
            verLink.SetBounds(S(W - 24 - 240), S(18), S(240), S(30));
            Controls.Add(verLink);
            upBtn = Btn("", true);
            upBtn.SetBounds(S(W - 24 - 180), S(16), S(180), S(34));
            upBtn.Click += delegate { app.DoUpdate(); };
            Controls.Add(upBtn);

            list.SetBounds(S(24), S(58), S(W - 48), S(196));
            list.AutoScroll = true;
            list.FlowDirection = FlowDirection.TopDown;
            list.WrapContents = false;
            Controls.Add(list);

            Label a = Text1("見張るチャンネルを足す（チャンネルの URL を貼る）", 10F, FontStyle.Regular);
            a.SetBounds(S(24), S(264), S(W - 48), S(22));
            Controls.Add(a);
            urlBox.SetBounds(S(24), S(289), S(W - 48 - 100), S(28));
            urlBox.BorderStyle = BorderStyle.FixedSingle;
            urlBox.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Add(); } };
            Controls.Add(urlBox);
            addBtn = Btn("足す", false);
            addBtn.SetBounds(S(W - 24 - 90), S(287), S(90), S(31));
            addBtn.Click += delegate { Add(); };
            Controls.Add(addBtn);
            msg.SetBounds(S(24), S(320), S(W - 48), S(22));
            msg.ForeColor = Accent;
            Controls.Add(msg);

            Label kl = Text1("YouTube の API キー", 10F, FontStyle.Regular);
            kl.SetBounds(S(24), S(350), S(200), S(22));
            Controls.Add(kl);
            keyBtn = Btn("キーを用意する", false);
            keyBtn.SetBounds(S(W - 24 - 150), S(362), S(150), S(34));
            keyBtn.Click += delegate { ShowKeyGuide(); };
            Controls.Add(keyBtn);
            keyMsg.SetBounds(S(24), S(374), S(W - 48 - 160), S(22));
            Controls.Add(keyMsg);

            Panel cp = new Panel();
            cp.BackColor = Soft; cp.SetBounds(S(24), S(408), S(W - 48), S(120));
            Controls.Add(cp);
            CheckBox agree = new CheckBox();
            agree.Text = "下の 3 つに同意し、見張るチャンネルの配信が始まったら、その都度の確認なしに\n自動で開いて再生することを許可します";
            agree.CheckAlign = ContentAlignment.TopLeft; agree.TextAlign = ContentAlignment.TopLeft;
            agree.Checked = app.Cfg.Consented;
            agree.SetBounds(S(14), S(10), S(W - 48 - 28), S(48));
            cp.Controls.Add(agree);
            LinkLabel l1 = Link("YouTube 利用規約", delegate { OpenUrl("https://www.youtube.com/t/terms"); });
            LinkLabel l2 = Link("Google プライバシーポリシー", delegate { OpenUrl("http://www.google.com/policies/privacy"); });
            LinkLabel l3 = Link("このアプリのプライバシーポリシー", delegate { OpenDoc("PRIVACY.txt"); });
            l1.SetBounds(S(32), S(60), S(130), S(22)); l2.SetBounds(S(168), S(60), S(190), S(22)); l3.SetBounds(S(366), S(60), S(240), S(22));
            cp.Controls.Add(l1); cp.Controls.Add(l2); cp.Controls.Add(l3);
            Label src = Text1("このアプリは YouTube API Services を使い、チャンネル名と配信の状態を YouTube から取得しています。", 9F, FontStyle.Regular);
            src.ForeColor = Sub; src.SetBounds(S(32), S(88), S(W - 48 - 46), S(22));
            cp.Controls.Add(src);

            CheckBox auto = new CheckBox();
            auto.Text = "PC を起動したら自動で見張りを始める";
            auto.Checked = app.Cfg.AutoStart;
            auto.SetBounds(S(24), S(536), S(330), S(26));
            auto.CheckedChanged += delegate
            {
                app.Cfg.AutoStart = auto.Checked;
                Store.Save(app.Cfg);
                if (app.Cfg.Started) Store.ApplyAutoStart(auto.Checked);
            };
            Controls.Add(auto);

            // YouTube API の公式ロゴ。形も色も変えず、周りの余白だけ詰めて出す
            PictureBox logo = new PictureBox();
            logo.SetBounds(S(W - 24 - 193), S(533), S(193), S(36));
            logo.Cursor = Cursors.Hand; logo.AccessibleName = "Developed with YouTube";
            if (logoImg == null) logoImg = new Bitmap(typeof(SettingsForm).Assembly.GetManifestResourceStream("logo.png"));
            logo.Paint += delegate(object o, PaintEventArgs e)
            {
                e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                e.Graphics.DrawImage(logoImg, logo.ClientRectangle, new Rectangle(84, 74, 536, 100), GraphicsUnit.Pixel);
            };
            logo.Click += delegate { OpenUrl("https://www.youtube.com/"); };
            Controls.Add(logo);

            status.SetBounds(S(24), S(568), S(330), S(44));
            status.ForeColor = Sub;
            Controls.Add(status);

            Button num = Btn("画面の番号を表示", false);
            num.SetBounds(S(W - 24 - 150 - 10 - 150), S(574), S(150), S(34));
            num.Click += delegate { NumberOverlay.ShowAll(); };
            Controls.Add(num);
            Button ok = Btn(app.Cfg.Started ? "閉じる" : "見張りを始める", true);
            ok.SetBounds(S(W - 24 - 150), S(574), S(150), S(34));
            ok.Click += delegate { if (!app.Cfg.Started) app.Begin(); Close(); };
            okBtn = ok;
            agree.CheckedChanged += delegate
            {
                app.Cfg.Consented = agree.Checked;
                Store.Save(app.Cfg);
                if (!agree.Checked && app.Cfg.Started) app.StopWatching();
                Refresh2();
            };
            Controls.Add(ok);

            Rebuild();
            app.Changed += Refresh2;
            FormClosed += delegate { app.Changed -= Refresh2; tick.Dispose(); };
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplay;
            FormClosed += delegate { Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplay; };
            Refresh2();
            ActiveControl = app.Cfg.Started ? ok : keyBtn;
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
            b.BackColor = main ? Accent : Soft; b.ForeColor = main ? Color.White : Ink;
            b.FlatAppearance.BorderColor = main ? Accent : Line;
            b.FlatAppearance.MouseOverBackColor = main ? Color.FromArgb(170, 72, 12) : Color.FromArgb(255, 224, 190);
            return b;
        }

        LinkLabel Link(string s, Action a)
        {
            LinkLabel l = new LinkLabel();
            l.Text = s; l.LinkColor = Accent; l.ActiveLinkColor = Ink; l.VisitedLinkColor = Accent; l.TextAlign = ContentAlignment.MiddleLeft;
            l.LinkClicked += delegate { a(); };
            return l;
        }

        static void OpenUrl(string u) { try { System.Diagnostics.Process.Start(u); } catch (Exception ex) { Store.Log("リンクを開けない: " + ex.Message); } }

        // exe に入れてある文書を窓で出す
        void OpenDoc(string name)
        {
            string body;
            using (System.IO.Stream st = typeof(SettingsForm).Assembly.GetManifestResourceStream(name))
            using (System.IO.StreamReader sr = new System.IO.StreamReader(st, System.Text.Encoding.UTF8)) body = sr.ReadToEnd().Replace("\r\n", "\n").Replace("\n", "\r\n");
            Form f = new Form();
            f.Text = "live-opener"; f.Icon = Icon; f.Font = Font; f.AutoScaleMode = AutoScaleMode.None; f.StartPosition = FormStartPosition.CenterParent;
            f.ClientSize = new Size(S(640), S(520)); f.BackColor = Page; f.Padding = new Padding(S(18)); f.ShowInTaskbar = false; f.MinimizeBox = false;
            RichTextBox t = new RichTextBox();
            t.Dock = DockStyle.Fill; t.ReadOnly = true; t.BorderStyle = BorderStyle.None; t.BackColor = Page; t.ForeColor = Ink; t.Text = body;
            t.LinkClicked += delegate(object s, LinkClickedEventArgs e) { OpenUrl(e.LinkText); };
            f.Controls.Add(t);
            using (f) f.ShowDialog(this);
        }

        // 1 回だけ問い合わせて、使えるキーの時だけ保存する。done には失敗の理由（成功は null）
        void SaveKey(string text, Action<string> done)
        {
            string k = text.Trim();
            if (k.Length == 0) { done("キーを貼ってから押してください。"); return; }
            if (!System.Text.RegularExpressions.Regex.IsMatch(k, "^[\\x21-\\x7E]+$")) { done("キーに使えない文字が入っています。もう一度コピーしてください。"); return; }
            string apiBase = app.Cfg.ApiBase;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err = null;
                try { new YouTubeApi(apiBase, k).Channels("id=UC_x5XG1OV2P6uZZ5FSM9Ttw"); } catch (Exception ex) { err = ex.Message; }   // Google Developers の公式チャンネル
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        if (err == null) { app.Cfg.SetKey(k); Store.Save(app.Cfg); Refresh2(); app.Retry(); }
                        done(err);
                    });
                }
                catch (InvalidOperationException) { }
            });
        }

        void Rebuild()
        {
            list.SuspendLayout();
            while (list.Controls.Count > 0) list.Controls[0].Dispose();
            stateLabels.Clear();
            List<MonitorItem> mons = Monitors.All();
            foreach (ChannelCfg c in app.Cfg.Channels) list.Controls.Add(Row(c, mons));
            if (app.Cfg.Channels.Count == 0)
            {
                Label l = Text1("見張るチャンネルがありません。下の欄に URL を貼って足してください。", 10F, FontStyle.Regular);
                l.Size = new Size(S(W - 80), S(40));
                list.Controls.Add(l);
            }
            list.ResumeLayout();
            Refresh2();
        }

        Panel Row(ChannelCfg c, List<MonitorItem> mons)
        {
            int w = W - 48 - 22;
            Panel p = new Panel();
            p.BackColor = Card; p.Size = new Size(S(w), S(86)); p.Margin = new Padding(0, 0, 0, S(8));
            p.Paint += delegate(object s, PaintEventArgs e) { using (Pen pen = new Pen(Line)) e.Graphics.DrawRectangle(pen, 0, 0, p.Width - 1, p.Height - 1); };

            CheckBox en = new CheckBox();
            en.Text = c.Name; en.Checked = c.Enabled; en.UseMnemonic = false; en.AutoEllipsis = true;
            en.Font = F(10.5F, FontStyle.Bold);
            en.SetBounds(S(14), S(9), S(w - 14 - 230), S(26));
            en.CheckedChanged += delegate { c.Enabled = en.Checked; Store.Save(app.Cfg); Refresh2(); app.CheckNow(); };
            p.Controls.Add(en);

            Label st = Text1("", 9.5F, FontStyle.Regular);
            st.TextAlign = ContentAlignment.MiddleRight;
            st.SetBounds(S(w - 214), S(9), S(200), S(26));
            p.Controls.Add(st);
            stateLabels[c.ChannelId] = st;

            ComboBox mon = Combo(S(14), S(230));
            int sel = -1;
            for (int i = 0; i < mons.Count; i++) { mon.Items.Add(mons[i]); if (mons[i].Id == c.MonitorId) sel = i; }
            if (sel < 0 && !string.IsNullOrEmpty(c.MonitorId)) { mon.Items.Add("前に選んだ画面（未接続）"); sel = mon.Items.Count - 1; }
            if (sel < 0) for (int i = 0; i < mons.Count; i++) if (mons[i].Primary) sel = i;
            if (sel >= 0) mon.SelectedIndex = sel;
            mon.SelectedIndexChanged += delegate { MonitorItem m = mon.SelectedItem as MonitorItem; if (m != null) { c.MonitorId = m.Id; Store.Save(app.Cfg); } };
            p.Controls.Add(mon);

            ComboBox mode = Combo(S(254), S(180));
            mode.Items.Add("窓を最大化"); mode.Items.Add("動画を全画面");
            mode.SelectedIndex = c.Mode == "full" ? 1 : 0;
            mode.SelectedIndexChanged += delegate { c.Mode = mode.SelectedIndex == 1 ? "full" : "max"; Store.Save(app.Cfg); };
            p.Controls.Add(mode);

            Button test = Btn("試しに開く", false);
            test.SetBounds(S(w - 14 - 64 - 8 - 104), S(45), S(104), S(30));
            test.Click += delegate
            {
                test.Enabled = false;
                app.TryOpen(c, delegate { if (!test.IsDisposed) test.Enabled = true; });
            };
            p.Controls.Add(test);
            Button del = Btn("外す", false);
            del.SetBounds(S(w - 14 - 64), S(45), S(64), S(30));
            del.Click += delegate
            {
                if (MessageBox.Show(this, c.Name + "\nを見張りから外しますか？", "live-opener", MessageBoxButtons.OKCancel) != DialogResult.OK) return;
                app.Cfg.Channels.Remove(c); Store.Save(app.Cfg); BeginInvoke((Action)Rebuild);
            };
            p.Controls.Add(del);
            return p;
        }

        ComboBox Combo(int x, int w)
        {
            ComboBox b = new NoWheelCombo();
            b.DropDownStyle = ComboBoxStyle.DropDownList;
            b.SetBounds(x, S(46), w, S(28));
            return b;
        }

        void Refresh2()
        {
            foreach (ChannelCfg c in app.Cfg.Channels)
            {
                Label l; LiveState s;
                if (!stateLabels.TryGetValue(c.ChannelId, out l)) continue;
                bool has = app.States.TryGetValue(c.ChannelId, out s);
                l.Text = !c.Enabled ? "見張りオフ" : has ? TrayApp.StateText(s) : "";
                l.ForeColor = c.Enabled && has && s.Kind == LiveKind.Live ? Accent : Sub;
            }
            upBtn.Visible = app.NewVersion != null; verLink.Visible = !upBtn.Visible;
            if (app.NewVersion != null) upBtn.Text = app.Updating ? "更新しています…" : app.NewVersion.Version + " に更新する";
            upBtn.Enabled = !app.Updating;
            verLink.Text = "バージョン " + Updater.Current + "　" + (app.UpdateChecking ? "確認しています…" : app.UpdateNote != "" ? app.UpdateNote : "更新を確認");
            if (app.UpdateError != null) { msg.Text = app.UpdateError; app.UpdateError = null; }
            bool hasKey = app.Cfg.GetKey() != "";
            keyMsg.ForeColor = Sub;
            keyMsg.Text = hasKey ? "登録済みです。" : "まだ登録されていません。右のボタンで案内を開きます。";
            keyBtn.Text = hasKey ? "キーを変える" : "キーを用意する";
            okBtn.Text = app.Cfg.Started ? "閉じる" : "見張りを始める";
            okBtn.Enabled = app.Cfg.Started || (hasKey && app.Cfg.Consented && app.Cfg.Channels.Count > 0);
            okBtn.BackColor = okBtn.Enabled ? Accent : Color.FromArgb(214, 198, 184);
            status.Text = !app.Cfg.Started ? (okBtn.Enabled ? "準備ができました" : "チャンネル・API キー・同意の 3 つが揃うと始められます") : app.Problem != null ? app.Problem : app.Paused ? "一時停止中" : app.LastCheck.HasValue ? "最後に確認した時刻 " + app.LastCheck.Value.ToString("HH:mm:ss") : "確認中…";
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
            n.ChannelId = info.Id; n.Name = info.Name; n.UploadsId = info.UploadsId; n.InfoAt = Store.Now();
            if (app.Cfg.Channels.Count > 0) { n.MonitorId = app.Cfg.Channels[0].MonitorId; n.Mode = app.Cfg.Channels[0].Mode; }
            app.Cfg.Channels.Add(n);
            Store.Save(app.Cfg);
            urlBox.Text = ""; msg.Text = "足しました: " + info.Name;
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
