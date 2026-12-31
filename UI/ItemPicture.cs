using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using MinishMaker.Core;

namespace MinishMaker.UI
{
    /// <summary>
    /// The small drawing board for the picture of an item: 16 by 16 dots in one of the three sets of colors that the game has for items.
    /// A picture is 256 digits, row by row, and 0 is see-through.
    /// </summary>
    class ItemPicture : Panel
    {
        public const int Side = 16;
        static readonly string[] SetNames = { "Reds and yellows", "Greens and purples", "Browns and grays" };
        static readonly string Empty = new string('0', Side * Side);
        static readonly string Box = string.Concat(Enumerable.Range(0, Side * Side).Select(i => { int e = Math.Min(Math.Min(i % Side, Side - 1 - i % Side), Math.Min(i / Side, Side - 1 - i / Side)); return e < 3 ? "0" : e == 3 ? "F" : "D"; }));

        /// <summary>Called after each stroke, with the picture and its set of colors. An empty picture is "".</summary>
        public Action<string, int> Change;

        class Board : Control
        {
            public Board() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); }
        }

        readonly Board board = new Board(), swatches = new Board(), small = new Board();
        readonly ToolStripButton draw, fill;
        readonly ToolStripDropDownButton colorMenu;
        readonly ToolTip tips = new ToolTip();
        char[] dots;
        int set, picked, dot, swatch;
        bool stroke, changed;
        Point last;

        public ItemPicture(string pixels, int colors, int wide, IEnumerable<KeyValuePair<string, WorldLayout.Item>> others)
        {
            dots = (WorldLayout.IsPicture(pixels) ? pixels : Empty).ToUpperInvariant().ToCharArray();
            set = colors;
            dot = Math.Max(8, Math.Min(18, (wide - 50) / Side));
            swatch = dot * 2;
            picked = 15;

            var bar = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Dock = DockStyle.None, AutoSize = false, Bounds = new Rectangle(0, 0, wide, 26), Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right };
            draw = Button(bar, "Draw", "Left button draws. Right button picks up the color under the mouse.", () => Pick(false));
            fill = Button(bar, "Fill", "Fills everything of one color that touches", () => Pick(true));
            Button(bar, "Clear", "Empties the picture", () => { dots = Empty.ToCharArray(); Tell(); });
            var from = new ToolStripDropDownButton("Start from") { DisplayStyle = ToolStripItemDisplayStyle.Text, ToolTipText = "Copies another picture, to draw on from there" };
            foreach (var o in others)
            {
                var item = o.Value;
                from.DropDownItems.Add(o.Key, Icon(item.Key, item.Set), (s, e) => { int c; var p = PixelsOf(item.Key, item.Set, out c); dots = (p == "" ? Empty : p).ToUpperInvariant().ToCharArray(); set = c; Tell(); });
            }
            from.DropDownItems.Add(new ToolStripSeparator());
            from.DropDownItems.Add("A picture file...", null, (s, e) => OpenFile());
            bar.Items.Add(from);
            colorMenu = new ToolStripDropDownButton("Colors") { DisplayStyle = ToolStripItemDisplayStyle.Text, ToolTipText = "The game has three sets of colors for items. What you drew takes the nearest ones." };
            for (int i = 0; i < SetNames.Length; i++) { int to = i * 2; colorMenu.DropDownItems.Add(SetNames[i], null, (s, e) => Recolor(to)); }
            bar.Items.Add(colorMenu);

            board.Bounds = new Rectangle(0, 30, dot * Side + 1, dot * Side + 1);
            board.Cursor = Cursors.Cross;
            board.Paint += (s, e) => PaintBoard(e.Graphics);
            board.MouseDown += (s, e) => Press(e.Button, At(e.Location));
            board.MouseMove += (s, e) => { if (stroke && (e.Button & MouseButtons.Left) != 0) Line(At(e.Location)); };
            board.MouseUp += (s, e) => Release();
            small.Bounds = new Rectangle(board.Right + 9, 30, 34, 80);
            small.Paint += (s, e) => PaintSmall(e.Graphics);
            tips.SetToolTip(small, "In the game, and twice as large");
            swatches.Bounds = new Rectangle(0, board.Bottom + 6, swatch * 8 + 1, swatch * 2 + 1);
            swatches.Paint += (s, e) => PaintSwatches(e.Graphics);
            swatches.MouseDown += (s, e) => { picked = Math.Max(0, Math.Min(7, e.X / swatch)) + 8 * Math.Max(0, Math.Min(1, e.Y / swatch)); swatches.Invalidate(); };
            tips.SetToolTip(swatches, "The checked one is see-through: it erases");
            Controls.AddRange(new Control[] { bar, board, small, swatches });
            Height = swatches.Bottom + 4;
            Pick(false);
            Sync();
        }

        ToolStripButton Button(ToolStrip bar, string text, string tip, Action act)
        {
            var b = new ToolStripButton(text) { DisplayStyle = ToolStripItemDisplayStyle.Text, ToolTipText = tip };
            b.Click += (s, e) => act();
            bar.Items.Add(b);
            return b;
        }

        void Pick(bool toFill) { draw.Checked = !toFill; fill.Checked = toFill; }

        void Sync()
        {
            for (int i = 0; i < SetNames.Length; i++) ((ToolStripMenuItem)colorMenu.DropDownItems[i]).Checked = set == i * 2;
            foreach (var b in new[] { board, small, swatches }) b.Invalidate();
        }

        void Tell()
        {
            Sync();
            var now = new string(dots);
            Change(now == Empty ? "" : now, set);
        }

        // ---- drawing

        Point At(Point p) { return new Point((int)Math.Floor(p.X / (double)dot), (int)Math.Floor(p.Y / (double)dot)); }
        static bool Inside(Point p) { return p.X >= 0 && p.Y >= 0 && p.X < Side && p.Y < Side; }

        void Press(MouseButtons button, Point p)
        {
            if (!Inside(p)) return;
            if (button == MouseButtons.Right) { picked = Value(dots[p.Y * Side + p.X]); swatches.Invalidate(); return; }
            if (button != MouseButtons.Left) return;
            changed = false;
            if (fill.Checked) { Fill(p); if (changed) Tell(); return; }
            stroke = true;
            last = p;
            Line(p);
        }

        void Release()
        {
            if (!stroke) return;
            stroke = false;
            if (changed) Tell();
        }

        void Dot(Point p)
        {
            if (!Inside(p) || dots[p.Y * Side + p.X] == Digit(picked)) return;
            dots[p.Y * Side + p.X] = Digit(picked);
            changed = true;
        }

        void Line(Point to)
        {
            int steps = Math.Max(1, Math.Max(Math.Abs(to.X - last.X), Math.Abs(to.Y - last.Y)));
            for (int i = 0; i <= steps; i++) Dot(new Point(last.X + (int)Math.Round((to.X - last.X) * i / (double)steps), last.Y + (int)Math.Round((to.Y - last.Y) * i / (double)steps)));
            last = to;
            board.Invalidate();
            small.Invalidate();
        }

        void Fill(Point p)
        {
            char old = dots[p.Y * Side + p.X];
            if (old == Digit(picked)) return;
            var next = new Stack<Point>(new[] { p });
            while (next.Count > 0)
            {
                p = next.Pop();
                if (!Inside(p) || dots[p.Y * Side + p.X] != old) continue;
                Dot(p);
                foreach (var d in new[] { new Size(1, 0), new Size(-1, 0), new Size(0, 1), new Size(0, -1) }) next.Push(p + d);
            }
        }

        void Recolor(int to)
        {
            if (to == set) return;
            Color[] was = Colors(set), now = Colors(to);
            for (int i = 0; i < dots.Length; i++) if (dots[i] != '0') dots[i] = Digit(Nearest(was[Value(dots[i])], now));
            set = to;
            Tell();
        }

        void OpenFile()
        {
            using (var f = new OpenFileDialog { Title = "Picture for the item", Filter = "Pictures|*.png;*.bmp;*.gif" })
            {
                if (f.ShowDialog(FindForm()) != DialogResult.OK) return;
                try { using (var b = new Bitmap(f.FileName)) Take(b); }
                catch (Exception e) { MessageBox.Show(FindForm(), "This picture can't be opened: " + e.Message, "Picture for the item"); }
            }
        }

        /// <summary>Makes any picture fit: 16 by 16 dots, with the set of colors that comes closest.</summary>
        public void Take(Bitmap b)
        {
            // An odd shape keeps its shape, in the middle.
            double step = Math.Max(b.Width, b.Height) / (double)Side;
            var seen = new Color[Side * Side];
            for (int i = 0; i < seen.Length; i++)
            {
                int x = (int)Math.Floor((i % Side + .5) * step - (Math.Max(b.Width, b.Height) - b.Width) / 2.0), y = (int)Math.Floor((i / Side + .5) * step - (Math.Max(b.Width, b.Height) - b.Height) / 2.0);
                seen[i] = x < 0 || y < 0 || x >= b.Width || y >= b.Height ? Color.Transparent : b.GetPixel(x, y);
            }
            var solid = seen.Where(c => c.A >= 128).ToList();
            set = WorldStory.ItemColorSets.OrderBy(k => { var all = Colors(k); return solid.Sum(c => (double)Far(c, all[Nearest(c, all)])); }).First();
            var colors = Colors(set);
            dots = seen.Select(c => c.A < 128 ? '0' : Digit(Nearest(c, colors))).ToArray();
            Tell();
        }

        void PaintBoard(Graphics g)
        {
            var colors = Colors(set);
            for (int i = 0; i < dots.Length; i++) Cell(g, colors, Value(dots[i]), new Rectangle(i % Side * dot, i / Side * dot, dot, dot));
            using (var p = new Pen(Color.FromArgb(70, 128, 128, 128)))
                for (int i = 0; i <= Side; i++) { g.DrawLine(p, i * dot, 0, i * dot, Side * dot); g.DrawLine(p, 0, i * dot, Side * dot, i * dot); }
        }

        static void Cell(Graphics g, Color[] colors, int n, Rectangle r)
        {
            if (n != 0) { using (var b = new SolidBrush(colors[n])) g.FillRectangle(b, r); return; }
            using (var b = new SolidBrush(Theme.Field)) g.FillRectangle(b, r);
            using (var b = new SolidBrush(Theme.Hover)) { int h = r.Width / 2; g.FillRectangle(b, r.X, r.Y, h, h); g.FillRectangle(b, r.X + h, r.Y + h, r.Width - h, r.Height - h); }
        }

        void PaintSmall(Graphics g)
        {
            using (var b = Picture(new string(dots), set))
            {
                g.DrawImage(b, new Rectangle(1, 1, 16, 16));
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                g.DrawImage(b, new Rectangle(1, 28, 32, 32));
            }
        }

        void PaintSwatches(Graphics g)
        {
            var colors = Colors(set);
            for (int i = 0; i < 16; i++) Cell(g, colors, i, new Rectangle(i % 8 * swatch, i / 8 * swatch, swatch, swatch));
            var at = new Rectangle(picked % 8 * swatch, picked / 8 * swatch, swatch, swatch);
            using (var p = new Pen(Color.Black, 3)) g.DrawRectangle(p, at.X + 2, at.Y + 2, at.Width - 5, at.Height - 5);
            using (var p = new Pen(Color.White, 1)) g.DrawRectangle(p, at.X + 2, at.Y + 2, at.Width - 5, at.Height - 5);
        }

        // ---- colors and pictures

        static char Digit(int n) { return "0123456789ABCDEF"[n]; }
        static int Value(char c) { return Convert.ToInt32(c.ToString(), 16); }

        static Color[] Colors(int set)
        {
            if (!WorldStory.ItemColorSets.Contains(set)) set = 4;
            var rom = ROM.Instance;
            if (rom == null || rom.version != RegionVersion.US) return Enumerable.Range(0, 16).Select(i => Color.FromArgb(i * 17, i * 17, i * 17)).ToArray(); // Play needs the US version anyway
            const int palettes = 0x5A2E80; // the game's own colors for objects
            return Enumerable.Range(0, 16).Select(i => rom.romData[palettes + set * 32 + i * 2] | rom.romData[palettes + set * 32 + i * 2 + 1] << 8)
                .Select(c => Color.FromArgb((c & 31) << 3, (c >> 5 & 31) << 3, (c >> 10 & 31) << 3)).ToArray();
        }

        static int Far(Color a, Color b) { int r = a.R - b.R, g = a.G - b.G, l = a.B - b.B; return 3 * r * r + 4 * g * g + 2 * l * l; }
        static int Nearest(Color c, Color[] colors) { return Enumerable.Range(1, 15).OrderBy(n => Far(c, colors[n])).First(); }

        /// <summary>The picture that an item has in this world: its own, else that of the ready-made item, else "".</summary>
        public static string PixelsOf(string key, WorldLayout.Settings o, out int colors)
        {
            if (WorldLayout.IsPicture(o["pixels"]))
            {
                if (!int.TryParse(o["colors"], out colors) || !WorldStory.ItemColorSets.Contains(colors)) colors = 4;
                return o["pixels"];
            }
            if (!GamePack.Colors.TryGetValue(key, out colors)) colors = 4;
            string pixels;
            return GamePack.Pictures.TryGetValue(key, out pixels) ? pixels : "";
        }

        static Bitmap Picture(string pixels, int set)
        {
            var b = new Bitmap(Side, Side, PixelFormat.Format32bppArgb);
            if (!WorldLayout.IsPicture(pixels)) return b;
            var colors = Colors(set);
            for (int i = 0; i < pixels.Length; i++) if (pixels[i] != '0') b.SetPixel(i % Side, i / Side, colors[Value(pixels[i])]);
            return b;
        }

        /// <summary>The picture of an item for lists. The caller owns it.</summary>
        public static Bitmap Icon(string key, WorldLayout.Settings o)
        {
            int colors;
            // One without a picture shows as a stone in the game, and as a plain box here if that isn't known.
            var pixels = PixelsOf(key, o, out colors);
            return pixels != "" ? Picture(pixels, colors) : GamePack.Pictures.ContainsKey("stone") ? Picture(GamePack.Pictures["stone"], GamePack.Colors["stone"]) : Picture(Box, 4);
        }
    }
}
