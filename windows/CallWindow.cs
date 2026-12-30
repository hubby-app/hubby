using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace HubbyApp
{
    /// The small window in the corner after "Привет, Хабби": listening, recognising, what was understood.
    class CallWindow : Form
    {
        public enum Step { Listen, Busy, Result, Note }

        static readonly Color Back = Color.FromArgb(0x1e, 0x19, 0x2e), Soft = Color.FromArgb(0x33, 0x2b, 0x4a), Muted = Color.FromArgb(0xc4, 0xbd, 0xd8),
            Pink = Color.FromArgb(0xe8, 0x44, 0x7a), Violet = Color.FromArgb(0x7c, 0x5c, 0xff);

        readonly Timer clock = new() { Interval = 40 };
        readonly Action<string> answer;
        readonly float k;
        readonly Button main, draft;
        readonly Label close;
        readonly Font big = new("Segoe UI Semibold", 11.5f), text = new("Segoe UI", 9.5f), small = new("Segoe UI", 8.5f);
        Step step;
        string title = "", when = "", details = "", said = "";
        double level, shown;
        int ticks, left;
        bool ready;

        /// The edge above which other notifications are placed.
        public static int? TopEdge { get; private set; }

        protected override bool ShowWithoutActivation => true;
        protected override CreateParams CreateParams
        {
            get { var p = base.CreateParams; p.ExStyle |= 0x08000000 | 0x80 | 0x8; return p; } // no-activate, tool window, topmost
        }

        /// answer: finish, cancel, save, draft, edit
        public CallWindow(Action<string> answer)
        {
            this.answer = answer;
            k = DeviceDpi / 96f;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            DoubleBuffered = true;
            BackColor = Back;
            ForeColor = Color.White;
            Text = "Hubby: голос";
            close = new Label { Text = "✕", TextAlign = ContentAlignment.MiddleCenter, Cursor = Cursors.Hand, BackColor = Color.Transparent, Bounds = new Rectangle(S(346), S(8), S(26), S(26)) };
            close.Click += (_, _) => { if (step == Step.Result) answer("draft"); else if (step == Step.Note) Close(); else answer("cancel"); };
            Button Make(Color c)
            {
                var b = new Button { UseMnemonic = false, FlatStyle = FlatStyle.Flat, Font = new Font("Segoe UI Semibold", 9.5f), BackColor = c, Cursor = Cursors.Hand, Visible = false, TabStop = false };
                b.FlatAppearance.BorderSize = 0;
                return b;
            }
            main = Make(Pink);
            draft = Make(Soft);
            draft.Text = "В черновик";
            main.Click += (_, _) => answer(ready ? "save" : "edit");
            draft.Click += (_, _) => answer("draft");
            Controls.AddRange(new Control[] { main, draft, close });
            MouseClick += (_, e) => { if (step == Step.Listen) answer("finish"); else if (step == Step.Result) answer("edit"); };
            Cursor = Cursors.Hand;
            clock.Tick += (_, _) => Beat();
            clock.Start();
            Listen(0);
        }

        int S(double v) => (int)Math.Round(v * k);

        public void Listen(double newLevel)
        {
            level = newLevel;
            if (step == Step.Listen && Visible) return;
            step = Step.Listen;
            Lay(96);
        }

        public void Busy() { step = Step.Busy; Lay(96); }

        /// ready: there is a title and a time, so it can be saved at once
        public void Result(string title, string when, string details, string said, bool ready)
        {
            (this.title, this.when, this.details, this.said, this.ready) = (title, when, details, said, ready);
            step = Step.Result;
            left = 60 * 25; // then it goes to the drafts by itself
            int y = 48 + Lines(title, big, 344, 2) + 4 + 22 + (details == "" ? 0 : 20) + 8 + Lines("«" + said + "»", small, 344, 3) + 12;
            main.Text = ready ? "Сохранить" : "Указать время";
            main.Bounds = new Rectangle(S(18), S(y), S(168), S(36));
            draft.Bounds = new Rectangle(S(194), S(y), S(168), S(36));
            Lay(y + 50);
        }

        public void Note(string text, bool good, double seconds)
        {
            title = text;
            ready = good;
            step = Step.Note;
            left = (int)(seconds * 25);
            Lay(Math.Max(76, 36 + Lines(text, this.text, 270, 5)));
        }

        // height in units of 96 dpi
        int Lines(string s, Font f, int width, int max)
        {
            int one = TextRenderer.MeasureText("Ay", f).Height;
            int all = TextRenderer.MeasureText(s, f, new Size(S(width), 10000), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;
            return (int)Math.Ceiling(Math.Min(all, one * max) / k);
        }

        void Lay(int height)
        {
            main.Visible = draft.Visible = step == Step.Result;
            var area = Screen.PrimaryScreen.WorkingArea;
            Bounds = new Rectangle(area.Right - S(380) - 12, area.Bottom - 12 - S(height), S(380), S(height));
            TopEdge = Top;
            Popup.Arrange();
            Invalidate();
        }

        void Beat()
        {
            ticks++;
            shown += (level - shown) * 0.35;
            if (step == Step.Result && Bounds.Contains(Cursor.Position)) left = Math.Max(left, 10 * 25);
            else if (step == Step.Result && --left == 0) answer("draft");
            else if (step == Step.Note && --left <= 0) { Close(); return; }
            if (step == Step.Listen || step == Step.Busy) Invalidate(new Rectangle(0, 0, S(100), Height));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var b = new SolidBrush(Pink)) g.FillRectangle(b, 0, 0, S(4), Height);
            void Put(string s, Font f, Color c, double x, double y, double w, double h) => TextRenderer.DrawText(g, s, f, new Rectangle(S(x), S(y), S(w), S(h)), c,
                TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl);

            if (step == Step.Result)
            {
                Circle(g, 30, 25, 12, Violet, Pink);
                Check(g, 30, 25, 0.55f);
                Put("Hubby понял так", small, Muted, 48, 16, 280, 20);
                double y = 48, h = Lines(title, big, 344, 2);
                Put(title, big, Color.White, 18, y, 344, h);
                y += h + 4;
                Put(when, text, ready ? Color.White : Color.FromArgb(0xff, 0xb3, 0x5c), 18, y, 344, 22);
                y += 22;
                if (details != "") { Put(details, small, Muted, 18, y, 344, 20); y += 20; }
                Put("«" + said + "»", small, Muted, 18, y + 8, 344, Lines("«" + said + "»", small, 344, 3));
                return;
            }
            float cy = Height / k / 2;
            if (step == Step.Note)
            {
                Circle(g, 44, cy, 20, ready ? Color.FromArgb(0x1f, 0xa9, 0x71) : Soft, ready ? Color.FromArgb(0x1f, 0xa9, 0x71) : Soft);
                if (ready) Check(g, 44, cy, 1); else TextRenderer.DrawText(g, "!", big, new Rectangle(S(24), S(cy - 20), S(40), S(40)), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                Put(title, text, Color.White, 78, 18, 262, Height / k - 26);
                return;
            }
            if (step == Step.Listen)
            {
                float ring = 24 + (float)Math.Min(1, shown) * 14;
                using (var b = new SolidBrush(Color.FromArgb(70, Pink))) g.FillEllipse(b, S(50 - ring), S(cy - ring), S(ring * 2), S(ring * 2));
                Circle(g, 50, cy, 24, Violet, Pink);
                Microphone(g, 50, cy);
                Put("Слушаю…", big, Color.White, 102, cy - 24, 230, 26);
                Put("Скажите, что и когда напомнить", text, Muted, 102, cy + 3, 262, 22);
            }
            else
            {
                Circle(g, 50, cy, 24, Violet, Pink);
                // lines of text that are being written
                using (var p = new Pen(Color.White, 2.4f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    for (int i = 0; i < 3; i++)
                    {
                        double part = Math.Max(0.08, Math.Min(1, ((ticks % 45) - i * 11) / 11.0));
                        g.DrawLine(p, S(41), S(cy - 7 + i * 7), S(41 + 18 * part * (i == 2 ? 0.6 : 1)), S(cy - 7 + i * 7));
                    }
                using (var p = new Pen(Muted, 2.4f * k)) g.DrawArc(p, S(50 - 30), S(cy - 30), S(60), S(60), ticks * 9 % 360, 80);
                Put("Расшифровываю…", big, Color.White, 102, cy - 24, 230, 26);
                Put("Разбираю, что и когда напомнить", text, Muted, 102, cy + 3, 262, 22);
            }
        }

        void Circle(Graphics g, float x, float y, float r, Color a, Color b)
        {
            var box = new RectangleF((x - r) * k, (y - r) * k, r * 2 * k, r * 2 * k);
            using var brush = new LinearGradientBrush(box, a, b, 45f);
            g.FillEllipse(brush, box);
        }

        void Check(Graphics g, float x, float y, float size)
        {
            using var p = new Pen(Color.White, 3f * size * k) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            g.DrawLines(p, new[] { new PointF((x - 8 * size) * k, y * k), new PointF((x - 2 * size) * k, (y + 6 * size) * k), new PointF((x + 8 * size) * k, (y - 6 * size) * k) });
        }

        void Microphone(Graphics g, float x, float y)
        {
            using var p = new Pen(Color.White, 2.2f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            using var body = new GraphicsPath();
            body.AddArc((x - 4) * k, (y - 12) * k, 8 * k, 8 * k, 180, 180);
            body.AddArc((x - 4) * k, (y - 5) * k, 8 * k, 8 * k, 0, 180);
            body.CloseFigure();
            g.DrawPath(p, body);
            g.DrawArc(p, (x - 8.5f) * k, (y - 9) * k, 17 * k, 17 * k, 0, 180);
            g.DrawLine(p, x * k, (y + 8) * k, x * k, (y + 12) * k);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            clock.Dispose();
            TopEdge = null;
            Popup.Arrange();
            base.OnFormClosed(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { big.Dispose(); text.Dispose(); small.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
