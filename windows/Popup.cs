using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace HubbyApp
{
    /// Own reminder window.
    class Popup : Form
    {
        static readonly List<Popup> open = new();
        readonly Timer life = new() { Interval = 100 };
        int left; // tenths of a second

        protected override bool ShowWithoutActivation => true;
        protected override CreateParams CreateParams
        {
            get { var p = base.CreateParams; p.ExStyle |= 0x08000000 | 0x80 | 0x8; return p; } // no-activate, tool window, topmost
        }

        public static void Open(string title, string body, IEnumerable<KeyValuePair<string, string>> buttons, Action<string> onAction, int seconds)
        {
            var p = new Popup(title, body, buttons.ToList(), onAction) { left = seconds * 10 };
            if (seconds > 0) p.life.Start(); // 0: stays until it is clicked or closed
            // a repeated reminder takes the place of its earlier window
            open.Where(x => x.Text == p.Text).ToList().ForEach(x => x.Close());
            open.Add(p);
            int room = Screen.PrimaryScreen.WorkingArea.Height - 24;
            while (open.Count > 1 && open.Sum(x => x.Height + 8) > room) open[0].Close();
            Arrange();
            p.Show();
        }

        public static void Arrange()
        {
            var area = Screen.PrimaryScreen.WorkingArea;
            int y = CallWindow.TopEdge is int top ? top - 8 : area.Bottom - 12;
            foreach (var p in Enumerable.Reverse(open)) { y -= p.Height; p.Location = new Point(area.Right - p.Width - 12, y); y -= 8; }
        }

        Popup(string title, string body, List<KeyValuePair<string, string>> buttons, Action<string> onAction)
        {
            float k = DeviceDpi / 96f;
            int S(int v) => (int)(v * k);
            var back = Color.FromArgb(0x1e, 0x19, 0x2e);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            Text = "Hubby: " + title;
            BackColor = back;
            ForeColor = Color.White;
            int height = S(buttons.Count > 0 ? 150 : 102);
            Size = new Size(S(380), height);
            void Act(string action) { Close(); onAction(action); }

            var head = new Label { Text = title, Font = new Font("Segoe UI Semibold", 11), Bounds = new Rectangle(S(18), S(14), S(310), S(26)), AutoEllipsis = true, UseMnemonic = false };
            var text = new Label { Text = body, Font = new Font("Segoe UI", 9.5f), ForeColor = Color.FromArgb(0xc4, 0xbd, 0xd8), Bounds = new Rectangle(S(18), S(42), S(344), S(48)), AutoEllipsis = true, UseMnemonic = false };
            var close = new Label { Text = "✕", Bounds = new Rectangle(S(346), S(10), S(24), S(24)), TextAlign = ContentAlignment.MiddleCenter, Cursor = Cursors.Hand };
            close.Click += (_, _) => Close();
            foreach (Control c in new Control[] { this, head, text }) { c.Click += (_, _) => Act("open"); c.Cursor = Cursors.Hand; }
            Controls.AddRange(new Control[] { head, text, close, new Panel { BackColor = Color.FromArgb(0xe8, 0x44, 0x7a), Bounds = new Rectangle(0, 0, S(4), height) } });
            int x = S(18);
            foreach (var b in buttons)
            {
                var btn = new Button { Text = b.Value, UseMnemonic = false, FlatStyle = FlatStyle.Flat, Font = new Font("Segoe UI", 9), Bounds = new Rectangle(x, S(102), S(165), S(34)),
                    BackColor = b.Key == "done" ? Color.FromArgb(0xe8, 0x44, 0x7a) : Color.FromArgb(0x33, 0x2b, 0x4a), Cursor = Cursors.Hand };
                btn.FlatAppearance.BorderSize = 0;
                string key = b.Key;
                btn.Click += (_, _) => Act(key);
                Controls.Add(btn);
                x += S(173);
            }
            // nobody loses a reminder they are just about to click
            life.Tick += (_, _) => { if (Bounds.Contains(Cursor.Position)) left = Math.Max(left, 10); else if (--left <= 0) Close(); };
            FormClosed += (_, _) => { life.Dispose(); open.Remove(this); Arrange(); };
        }
    }
}
