using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace FilmTarayici;

/// <summary>Film sonu puanı ("Kalp Ölçer"): iki taraf da gönderene kadar puanlar gizli kalır.</summary>
partial class MainForm
{
    record Vote(int Stars, string Film, string Note);
    record Memory(string Title, int Me, string MyNote, int You, string YourNote);
    Vote? myVote, peerVote;
    string filmName = "";   // 1. PC link açarken yazar, iki tarafta da hazır gelir
    Memory? lastReveal;
    Form? rateForm;
    RateView? rateView;

    static string DiaryPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FilmGecesi", "puanlar.txt");

    static string StarText(int n) => new string('★', n) + new string('☆', 10 - n) + $" {n}/10";

    void ShowRating()
    {
        if (rateForm is { IsDisposed: false }) { rateForm.Activate(); rateView!.Sync(); return; }
        float k = Math.Min(DeviceDpi / 96f, (Screen.FromControl(this).WorkingArea.Height - 20) / 620f);
        var f = new Form
        {
            Text = "Film Sonu Puanı", FormBorderStyle = FormBorderStyle.None, TopMost = true,
            ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
            AutoScaleMode = AutoScaleMode.None, ClientSize = new Size((int)(380 * k), (int)(620 * k))
        };
        using (var shape = Round(new RectangleF(0, 0, f.Width, f.Height), 28 * k)) f.Region = new Region(shape);
        f.Location = new Point(Left + (Width - f.Width) / 2, Math.Max(0, Top + (Height - f.Height) / 2));
        var v = new RateView(this, k) { Dock = DockStyle.Fill };
        f.Controls.Add(v);
        rateForm = f;
        rateView = v;
        f.Show(this);
        v.Sync();
    }

    /// <summary>1. PC "Film bitti" deyince iki tarafta da temiz bir puan penceresi açılır.</summary>
    void FilmEnded()
    {
        myVote = peerVote = null;
        lastReveal = null;
        rateForm?.Close();
        ShowRating();
    }

    void OnPeerVote(JsonElement r)
    {
        int s = Math.Clamp(r.GetProperty("s").GetInt32(), 1, 10);
        peerVote = new Vote(s, r.GetProperty("f").GetString() ?? "", r.GetProperty("c").GetString() ?? "");
        if (myVote == null)
        {
            lastReveal = null;
            Flash("Sevgilin puanını verdi 💗 sıra sende");
            ShowRating();
        }
        RevealIfBoth();
    }

    void SubmitVote(int stars, string film, string note)
    {
        myVote = new Vote(stars, film, note);
        SendSig(JsonSerializer.Serialize(new { t = "rate", s = stars, f = film, c = note }));
        rateView?.Sync();
        RevealIfBoth();
    }

    void RevealIfBoth()
    {
        if (myVote == null || peerVote == null) return;
        var film = myVote.Film.Length > 0 ? myVote.Film : peerVote.Film.Length > 0 ? peerVote.Film : "İsimsiz film";
        var title = $"{film} ({DateTime.Now:dd.MM.yyyy})";
        var text = $"{title}\r\nBen: {StarText(myVote.Stars)} {myVote.Note}\r\n" +
                   $"Sevgilim: {StarText(peerVote.Stars)} {peerVote.Note}\r\n";
        lastReveal = new Memory(title, myVote.Stars, myVote.Note, peerVote.Stars, peerVote.Note);
        myVote = peerVote = null;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(DiaryPath)!);
            File.AppendAllText(DiaryPath, text + "\r\n");
        }
        catch { Flash("Anı kaydedilemedi"); }
        ShowRating();
    }

    static List<Memory> ReadDiary()
    {
        var list = new List<Memory>();
        try
        {
            if (!File.Exists(DiaryPath)) return list;
            var rx = new Regex(@"^(?<t>.+)\r?\nBen: \S+ (?<a>\d+)/10 ?(?<an>[^\r\n]*)\r?\nSevgilim: \S+ (?<b>\d+)/10 ?(?<bn>[^\r\n]*)", RegexOptions.Multiline);
            foreach (Match m in rx.Matches(File.ReadAllText(DiaryPath)))
                list.Add(new Memory(m.Groups["t"].Value, int.Parse(m.Groups["a"].Value), m.Groups["an"].Value,
                    int.Parse(m.Groups["b"].Value), m.Groups["bn"].Value));
            list.Reverse();
        }
        catch { }
        return list;
    }

    static GraphicsPath Round(RectangleF r, float rad)
    {
        var p = new GraphicsPath();
        float d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    sealed class RateView : Control
    {
        static readonly Color Night = Color.FromArgb(38, 8, 30), Plum = Color.FromArgb(78, 18, 58),
            Hot = Color.FromArgb(255, 61, 139), Blush = Color.FromArgb(255, 190, 215), Lilac = Color.FromArgb(176, 128, 255);
        static readonly string[] Words = { "Kalbine dokun", "Felaketti", "Çok kötüydü", "Sıkıldım", "Eh işte", "İdare eder",
            "Fena değil", "Güzeldi", "Çok sevdim", "Bayıldım", "Efsane!" };

        readonly MainForm host;
        readonly float k;
        readonly TextBox film, note;
        readonly System.Windows.Forms.Timer anim = new() { Interval = 33 };
        readonly RectangleF heart = new(75, 138, 230, 205), main = new(30, 530, 320, 48),
            link = new(90, 584, 200, 26), close = new(334, 14, 32, 32);
        int picked, scroll;
        float shown, phase;
        bool diary, dragHeart;
        string warn = "";
        Point? grab;
        List<Memory> memories = new();

        bool Picking => !diary && host.myVote == null && host.lastReveal == null;

        public RateView(MainForm owner, float scale)
        {
            host = owner;
            k = scale;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.UserPaint | ControlStyles.Selectable, true);
            film = Field("Filmin adı", 80, 439);
            note = Field("Bir cümle yorum (isteğe bağlı)", 150, 487);
            anim.Tick += (_, _) => { phase += .12f; shown += (picked - shown) * .18f; Invalidate(); };
            anim.Start();
        }

        TextBox Field(string hint, int max, int y)
        {
            var t = new TextBox
            {
                PlaceholderText = hint, MaxLength = max, BorderStyle = BorderStyle.None, BackColor = Plum,
                ForeColor = Color.White, Font = new Font("Segoe UI", 15 * k, GraphicsUnit.Pixel),
                Location = new Point((int)(46 * k), (int)(y * k)), Width = (int)(288 * k)
            };
            Controls.Add(t);
            return t;
        }

        public void Sync()
        {
            film.Visible = note.Visible = Picking;
            if (Picking && film.Text.Length == 0) film.Text = host.filmName;
            warn = "";
            if (Picking) Focus();
            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) anim.Dispose();
            base.Dispose(disposing);
        }

        // ---------- çizim ----------
        static GraphicsPath Heart(RectangleF r)
        {
            float x = r.X, y = r.Y, w = r.Width, h = r.Height;
            var p = new GraphicsPath();
            p.AddBezier(x + w / 2, y + h * .22f, x + w * .65f, y - h * .1f, x + w, y, x + w, y + h * .33f);
            p.AddBezier(x + w, y + h * .33f, x + w, y + h * .62f, x + w * .68f, y + h * .77f, x + w / 2, y + h);
            p.AddBezier(x + w / 2, y + h, x + w * .32f, y + h * .77f, x, y + h * .62f, x, y + h * .33f);
            p.AddBezier(x, y + h * .33f, x, y, x + w * .35f, y - h * .1f, x + w / 2, y + h * .22f);
            p.CloseFigure();
            return p;
        }

        static void Say(Graphics g, string s, float size, Color c, RectangleF r, bool bold = false)
        {
            using var font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
            using var brush = new SolidBrush(c);
            using var fmt = new StringFormat
            { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter };
            g.DrawString(s, font, brush, r, fmt);
        }

        static void Box(Graphics g, RectangleF r, float rad, Color c)
        {
            using var p = Round(r, rad);
            using var b = new SolidBrush(c);
            g.FillPath(b, p);
        }

        /// <summary>Puan kadar dolan, dalgalanan kalp.</summary>
        void Liquid(Graphics g, RectangleF r, float score, Color color, bool number)
        {
            using var shape = Heart(r);
            using (var back = new SolidBrush(Color.FromArgb(35, color))) g.FillPath(back, shape);
            var state = g.Save();
            g.SetClip(shape, CombineMode.Intersect);
            if (score > .05f)
            {
                float level = r.Bottom - r.Height * score / 10f, amp = score >= 9.9f ? 0 : r.Height * .025f;
                var pts = new List<PointF>();
                for (float x = r.X; x <= r.Right + 8; x += 8)
                    pts.Add(new PointF(x, level + MathF.Sin(x / r.Width * 9 + phase) * amp));
                pts.Add(new PointF(r.Right + 8, r.Bottom + 8));
                pts.Add(new PointF(r.X, r.Bottom + 8));
                using var fill = new SolidBrush(color);
                g.FillPolygon(fill, pts.ToArray());
            }
            g.Restore(state);
            using (var rim = new Pen(Blush, 3)) g.DrawPath(rim, shape);
            if (number) Say(g, score < .5f ? "?" : MathF.Round(score).ToString(), r.Height * .36f, Color.White, r, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.ScaleTransform(k, k);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            using (var bg = new LinearGradientBrush(new Rectangle(0, 0, 380, 620), Plum, Night, 90f))
                g.FillRectangle(bg, 0, 0, 380, 620);
            Say(g, "✕", 16, Blush, close);

            if (diary) PaintDiary(g);
            else if (host.lastReveal is { } m) PaintReveal(g, m);
            else if (host.myVote is { } v)
            {
                Say(g, "Puanın mühürlendi", 26, Color.White, new(20, 62, 340, 40), true);
                Say(g, "Sevgilin de verince ikisi birden açılır.", 14, Blush, new(20, 104, 340, 24));
                float beat = 1 + MathF.Max(0, MathF.Sin(phase)) * .05f;
                Liquid(g, new(190 - 115 * beat, 250 - 102 * beat, 230 * beat, 205 * beat), v.Stars, Hot, true);
                Say(g, "Sevgilin düşünüyor" + new string('.', (int)(phase / 2) % 4), 15, Blush, new(20, 400, 340, 26));
            }
            else
            {
                Say(g, "Film nasıldı?", 28, Color.White, new(20, 50, 340, 44), true);
                Say(g, host.peerVote != null ? "Sevgilin puanını verdi, sıra sende!" : "Puanlar ikiniz de verince açılır.",
                    14, Blush, new(20, 96, 340, 24));
                Liquid(g, heart, shown, Hot, true);
                Say(g, warn.Length > 0 ? warn : Words[picked], 18, warn.Length > 0 ? Color.Gold : Color.White, new(20, 350, 340, 30), true);
                for (int i = 0; i < 10; i++)
                {
                    using var dot = Heart(new(32 + i * 32, 394, 26, 23));
                    using var b = new SolidBrush(i < picked ? Hot : Color.FromArgb(55, 255, 190, 215));
                    g.FillPath(b, dot);
                }
                Box(g, new(30, 430, 320, 38), 14, Plum);
                Box(g, new(30, 478, 320, 38), 14, Plum);
            }

            Box(g, main, 24, Hot);
            Say(g, diary ? "Geri dön" : Picking ? "Puanımı mühürle" : host.lastReveal != null ? "Yeni puan ver" : "Kapat",
                17, Color.White, main, true);
            if (!diary) Say(g, "Anı defterimiz", 14, Blush, link);
        }

        void PaintReveal(Graphics g, Memory m)
        {
            Say(g, m.Title, 18, Color.White, new(24, 56, 332, 52), true);
            float grow = Math.Min(1, shown / Math.Max(1, picked));
            if (picked == 0) grow = 1;
            Liquid(g, new(30, 128, 150, 134), m.Me * grow, Hot, true);
            Liquid(g, new(200, 128, 150, 134), m.You * grow, Lilac, true);
            Say(g, "Sen", 16, Hot, new(30, 268, 150, 24), true);
            Say(g, "Sevgilin", 16, Lilac, new(200, 268, 150, 24), true);
            Say(g, m.MyNote, 13, Blush, new(24, 296, 162, 58));
            Say(g, m.YourNote, 13, Blush, new(194, 296, 162, 58));
            Box(g, new(30, 368, 320, 140), 22, Color.FromArgb(45, 255, 190, 215));
            Say(g, ((m.Me + m.You) / 2f).ToString("0.#"), 58, Color.White, new(30, 374, 320, 76), true);
            int gap = Math.Abs(m.Me - m.You);
            Say(g, gap == 0 ? "Kalpleriniz aynı attı!" : gap <= 2 ? "Neredeyse aynı fikirdesiniz" : "Bunu konuşmanız lazım",
                15, Blush, new(30, 458, 320, 28));
        }

        void PaintDiary(Graphics g)
        {
            Say(g, "Anı defterimiz", 24, Color.White, new(20, 48, 340, 38), true);
            if (memories.Count == 0) Say(g, "İlk filmi puanlayınca burada görünecek.", 14, Blush, new(20, 260, 340, 40));
            var state = g.Save();
            g.SetClip(new RectangleF(0, 98, 380, 420));
            for (int i = scroll; i < memories.Count && i < scroll + 5; i++)
            {
                var m = memories[i];
                float y = 100 + (i - scroll) * 82;
                Box(g, new(24, y, 332, 72), 18, Color.FromArgb(40, 255, 190, 215));
                Say(g, m.Title, 14, Color.White, new(32, y + 8, 208, 56), true);
                Liquid(g, new(248, y + 14, 46, 41), m.Me, Hot, true);
                Liquid(g, new(300, y + 14, 46, 41), m.You, Lilac, true);
            }
            g.Restore(state);
        }

        // ---------- etkileşim ----------
        void Pick(int n) { picked = Math.Clamp(n, 1, 10); warn = ""; Invalidate(); }
        void PickAt(float y) => Pick((int)Math.Ceiling((heart.Bottom - y) / heart.Height * 10));

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            var p = new PointF(e.X / k, e.Y / k);
            if (e.Button != MouseButtons.Left) return;
            if (close.Contains(p)) { FindForm()?.Close(); return; }
            if (main.Contains(p)) { MainClick(); return; }
            if (!diary && link.Contains(p)) { memories = ReadDiary(); scroll = 0; diary = true; Sync(); return; }
            if (Picking && heart.Contains(p)) { dragHeart = true; PickAt(p.Y); }
            else if (Picking && p.Y >= 388 && p.Y <= 424 && p.X >= 29 && p.X < 349) Pick((int)((p.X - 29) / 32) + 1);
            else if (p.Y < 48) grab = e.Location; // başlıktan sürükle
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var p = new PointF(e.X / k, e.Y / k);
            if (dragHeart) PickAt(p.Y);
            if (grab is { } from && FindForm() is { } f) f.Location = new Point(f.Left + e.X - from.X, f.Top + e.Y - from.Y);
            Cursor = close.Contains(p) || main.Contains(p) || (!diary && link.Contains(p)) ||
                (Picking && (heart.Contains(p) || (p.Y >= 388 && p.Y <= 424))) ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); dragHeart = false; grab = null; }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            int d = Math.Sign(e.Delta);
            if (diary) scroll = Math.Clamp(scroll - d, 0, Math.Max(0, memories.Count - 5));
            else if (Picking) Pick(picked + d);
            Invalidate();
        }

        protected override bool IsInputKey(Keys key) => key is Keys.Left or Keys.Right or Keys.Up or Keys.Down || base.IsInputKey(key);

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape) FindForm()?.Close();
            else if (Picking && e.KeyCode is Keys.Right or Keys.Up) Pick(picked + 1);
            else if (Picking && e.KeyCode is Keys.Left or Keys.Down) Pick(picked - 1);
            else if (e.KeyCode == Keys.Enter) MainClick();
        }

        void MainClick()
        {
            if (diary) { diary = false; Sync(); }
            else if (host.lastReveal != null) { host.lastReveal = null; picked = 0; shown = 0; film.Clear(); note.Clear(); Sync(); }
            else if (host.myVote != null) FindForm()?.Close();
            else if (!host.paired) { warn = "Önce bağlanmanız lazım"; Invalidate(); }
            else if (picked == 0) { warn = "Önce kalbi doldur"; Invalidate(); }
            else host.SubmitVote(picked, film.Text.Trim(), note.Text.Trim());
        }
    }
}
