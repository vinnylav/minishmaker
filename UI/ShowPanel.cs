using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace MinishMaker.UI
{
    /// <summary>
    /// A panel over a map or board, with a tick for everything that can be shown. It stays open until it is closed with its button,
    /// its left and lower edges and the corner between them resize it, and it keeps both for the next time.
    /// </summary>
    class ShowPanel : Panel
    {
        const int Edge = 8, Narrowest = 220, Lowest = 90, Usual = 356;
        readonly ToolTip tips = new ToolTip();
        readonly string key;
        readonly Label title;
        readonly Panel body;
        readonly HashSet<Control> hidden = new HashSet<Control>();
        Rectangle place;
        int width = Usual, height; // 0 is as high as it needs
        int wanted;
        Size held; // from the mouse to the edges, so that they don't jump when they are grabbed
        bool resizeWidth, resizeHeight, stacking;

        /// <summary>True if it was left open.</summary>
        public bool Wanted { get; private set; }

        /// <summary>`key` is the name that its size is kept under.</summary>
        public ShowPanel(string text, string key)
        {
            this.key = key;
            BorderStyle = BorderStyle.FixedSingle;
            Padding = new Padding(Edge, 2, 0, Edge);
            var kept = Theme.Setting(key).Split(',');
            int w, h;
            if (kept.Length == 3 && int.TryParse(kept[1], out w) && int.TryParse(kept[2], out h))
            {
                Wanted = kept[0] == "1";
                width = Math.Max(Narrowest, w);
                height = h <= 0 ? 0 : Math.Max(Lowest, h);
            }
            Width = width;
            body = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
            title = new Label { Text = text, Font = Theme.Bold, Dock = DockStyle.Top, Height = 28, TextAlign = ContentAlignment.MiddleLeft };
            Controls.Add(body);
            Controls.Add(title);
            tips.SetToolTip(this, "Drag the left edge, the lower edge or the corner to resize");
            body.SizeChanged += (s, e) => Stack();
        }

        void Keep() { Theme.Keep(key, (Wanted ? 1 : 0) + "," + width + "," + height); }

        /// <summary>Opens or closes it. It is not seen while `covered`, but it comes back after that.</summary>
        public void Open(bool open, bool covered = false)
        {
            if (Wanted != open) { Wanted = open; Keep(); }
            Visible = open && !covered;
            if (Visible) { Stack(); BringToFront(); }
        }

        /// <summary>Sits in the top right corner of a part of the window, and scrolls if that is too small.</summary>
        public void Fit(Rectangle part)
        {
            place = part;
            Fit();
        }

        void Fit()
        {
            if (place.Width <= 0) return;
            int bar = SystemInformation.VerticalScrollBarWidth + 8;
            int w = Math.Min(width, Math.Max(Narrowest, place.Width - bar - 8)), most = Math.Max(60, place.Height - 16);
            int h = Math.Min(height > 0 ? height : wanted, most);
            var bounds = new Rectangle(Math.Max(place.Left, place.Right - w - bar), place.Top + 8, w, h);
            if (Bounds != bounds) Bounds = bounds;
        }

        // ---- resizing

        void Grip(Point p, out bool left, out bool low)
        {
            left = p.X < Edge;
            low = p.Y >= ClientSize.Height - Edge;
            if (left && p.Y >= ClientSize.Height - 2 * Edge) low = true; // the corner is easier to hit
            else if (low && p.X < 2 * Edge) left = true;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Grip(e.Location, out resizeWidth, out resizeHeight);
            held = new Size(e.X, Height - e.Y);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            bool left = resizeWidth, low = resizeHeight;
            if (left || low)
            {
                if (left) width = Math.Max(Narrowest, Math.Min(Width - e.X + held.Width, Math.Max(Narrowest, place.Width - SystemInformation.VerticalScrollBarWidth - 16)));
                if (low) height = Math.Max(Lowest, Math.Min(e.Y + held.Height, Math.Max(Lowest, place.Height - 16)));
                Fit();
                return;
            }
            Grip(e.Location, out left, out low);
            Cursor = left && low ? Cursors.SizeNESW : left ? Cursors.SizeWE : low ? Cursors.SizeNS : Cursors.Default;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (resizeWidth || resizeHeight) Keep();
            resizeWidth = resizeHeight = false;
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var pen = new Pen(ForeColor))
                for (int i = 4; i <= 12; i += 4) e.Graphics.DrawLine(pen, 1, ClientSize.Height - 2 - i, 1 + i, ClientSize.Height - 2);
        }

        /// <summary>True if the mouse is over it, and then the wheel scrolls it.</summary>
        public bool Wheel(int delta)
        {
            if (!Visible || !ClientRectangle.Contains(PointToClient(Cursor.Position))) return false;
            body.AutoScrollPosition = new Point(0, Math.Max(0, -body.AutoScrollPosition.Y - delta / 2));
            return true;
        }

        // ---- what is in it

        public CheckBox Tick(string text, string tip, Func<bool> get, Action<bool> set, Action<EventHandler> changed, int indent = 0)
        {
            var box = new CheckBox { Text = text, Checked = get(), Height = 24, Margin = new Padding(indent, 0, 0, 0) };
            if (!string.IsNullOrEmpty(tip)) tips.SetToolTip(box, tip);
            box.CheckedChanged += (s, e) => { if (get() != box.Checked) set(box.Checked); };
            changed((s, e) => box.Checked = get());
            Add(box);
            return box;
        }

        public void Add(Control c)
        {
            c.Dock = DockStyle.None;
            c.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            c.Font = c.Font.Bold ? Theme.Bold : Theme.Plain;
            hidden.Remove(c);
            body.Controls.Add(c);
            Stack();
        }

        /// <summary>Leaves a control out until it is needed.</summary>
        public void Need(Control c, bool needed)
        {
            if (needed) hidden.Remove(c); else hidden.Add(c);
            c.Visible = needed;
            Stack();
        }

        /// <summary>Lays a row of buttons out next to each other, or under each other if the panel is too narrow for that.</summary>
        static void Lay(ToolStrip strip, int width)
        {
            var items = strip.Items.Cast<ToolStripItem>().Where(i => i.Available).ToList();
            var sizes = items.Select(i => (i.AutoSize ? i.GetPreferredSize(Size.Empty) : i.Size) + i.Margin.Size).ToList();
            bool row = sizes.Sum(s => s.Width) + strip.Padding.Horizontal + 4 <= width;
            var style = row ? ToolStripLayoutStyle.HorizontalStackWithOverflow : ToolStripLayoutStyle.VerticalStackWithOverflow;
            if (strip.LayoutStyle != style) strip.LayoutStyle = style;
            strip.AutoSize = false;
            int height = sizes.Count == 0 ? 0 : row ? sizes.Max(s => s.Height) : sizes.Sum(s => s.Height);
            strip.Size = new Size(width, height + strip.Padding.Vertical + 4);
        }

        /// <summary>Puts the controls under each other.</summary>
        public void Stack()
        {
            if (stacking) return;
            stacking = true;
            try
            {
                // The scroll bar's place is always kept free, or the width would change back and forth as it comes and goes.
                int inside = Math.Max(120, Width - 2 * Edge - SystemInformation.VerticalScrollBarWidth - 4);
                var at = body.AutoScrollPosition;
                body.SuspendLayout();
                body.AutoScrollPosition = Point.Empty;
                int y = 2;
                foreach (Control c in body.Controls)
                {
                    if (hidden.Contains(c)) continue;
                    var strip = c as ToolStrip;
                    int left = 2 + c.Margin.Left * (c is CheckBox ? 1 : 0);
                    if (strip != null) Lay(strip, inside);
                    else c.Width = inside - (left - 2);
                    c.Location = new Point(left, y);
                    y += c.Height + 1;
                }
                body.ResumeLayout(true);
                body.AutoScrollPosition = new Point(0, -at.Y);
                wanted = y + 6 + title.Height + Padding.Vertical + 2;
                Fit();
            }
            finally { stacking = false; }
        }
    }
}
