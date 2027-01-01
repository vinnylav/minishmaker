using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace MinishMaker.UI
{
    /// <summary>
    /// The line under the tool options: what the picked tool does now, and the keys that go with it.
    /// The keys stand at the right, or under the words if the window is too narrow for both.
    /// </summary>
    class HintBar : Control
    {
        const int Side = 9, Gap = 16, Row = 20;
        string words = "";
        string[][] keys = new string[0][]; // the key, and what it does

        public HintBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            Dock = DockStyle.Top;
            Height = Row + 8;
        }

        public string Words { get { return words; } }

        public void Tell(string words, IEnumerable<string[]> keys)
        {
            this.words = words ?? "";
            this.keys = keys.ToArray();
            Text = this.words; // for screen readers
            Fit();
            Invalidate();
        }

        static int Wide(string text, Font font) { return TextRenderer.MeasureText(text, font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width; }

        static int KeyWide(string[] key) { return Wide(key[0], Theme.Plain) + 10 + 5 + Wide(key[1], Theme.Plain); }

        int KeysWide { get { return keys.Sum(k => KeyWide(k)) + Gap * Math.Max(0, keys.Length - 1); } }

        bool OneRow { get { return Side * 2 + Wide(words, Theme.Plain) + (keys.Length == 0 ? 0 : Gap * 2 + KeysWide) <= Width; } }

        int WordsHigh()
        {
            return Math.Max(Row, TextRenderer.MeasureText(words, Theme.Plain, new Size(Math.Max(50, Width - Side * 2), 1000), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak).Height + 2);
        }

        void Fit()
        {
            if (Width < 100) return;
            int high = (OneRow ? Row : WordsHigh() + (keys.Length == 0 ? 0 : Row + 2)) + 8;
            if (Height != high) Height = high;
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            Fit();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Theme.Field);
            using (var pen = new Pen(Theme.Line)) g.DrawLine(pen, 0, Height - 1, Width, Height - 1);
            const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
            bool one = OneRow;
            int y = 3, x = Side;
            if (one) TextRenderer.DrawText(g, words, Theme.Plain, new Rectangle(Side, y, Width - Side, Row), Theme.Ink, flags | TextFormatFlags.VerticalCenter);
            else
            {
                int high = WordsHigh();
                TextRenderer.DrawText(g, words, Theme.Plain, new Rectangle(Side, y + 1, Width - Side * 2, high), Theme.Ink, flags | TextFormatFlags.WordBreak);
                y += high + 2;
            }
            if (one) x = Width - Side - KeysWide;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            foreach (var key in keys)
            {
                int wide = Wide(key[0], Theme.Plain) + 10;
                using (var path = Theme.Round(new RectangleF(x, y + 1, wide, Row - 3), 3))
                using (var pen = new Pen(Theme.Dim)) g.DrawPath(pen, path);
                TextRenderer.DrawText(g, key[0], Theme.Plain, new Rectangle(x, y, wide, Row - 1), Theme.Ink, flags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                x += wide + 5;
                int does = Wide(key[1], Theme.Plain);
                TextRenderer.DrawText(g, key[1], Theme.Plain, new Rectangle(x, y, does + 4, Row - 1), Theme.Dim, flags | TextFormatFlags.VerticalCenter);
                x += does + Gap;
            }
        }
    }

    public partial class MainWindow
    {
        HintBar hintBar;

        /// <summary>Says under the tool options what the picked tool does now. A new tool needs its words here.</summary>
        void ShowHint(ToolStripButton tool)
        {
            if (hintBar == null) return;
            var keys = new List<string[]>();
            Action<string, string> key = (name, does) => keys.Add(new[] { name, does });
            string words;
            if (currentRoom == null) words = "Open a room first: double-click one in the list on the left.";
            else if (ShowsOriginal && tool != selectButton) words = "This is the original map. You can look at it, and copy from it with Select. \"Original map\" above goes back to yours.";
            else if (tool == drawTool)
            {
                words = selectedTileData < 0 ? "Click a tile on the right, then draw with it on the map." : "Draws the picked tile exactly as it is. For edges that draw themselves, use Auto brush.";
                key("Right-click", "picks a tile up from the map");
                key("[ ]", "size");
            }
            else if (tool == autoButton) words = AutoWords(false, key);
            else if (tool == bucketButton)
            {
                words = bucketAuto ? AutoWords(true, key) : selectedTileData < 0 ? "Click a tile on the right, then click the map to fill with it."
                    : fillEverywhere ? "Click a tile on the map: every tile like it in this room becomes the picked tile." : "Click a spot on the map: it and all touching tiles that look the same become the picked tile.";
                key("Shift + click", fillEverywhere ? "fills only touching tiles" : "replaces it in the whole room");
            }
            else if (tool == selectButton)
            {
                words = ShowsOriginal ? "Drag a box around a piece of the original, then copy it or put it in your own map." : "Drag a box around tiles, then copy, cut or delete them, or keep them as a stamp.";
                key("Ctrl + A", "whole room");
                key("Del", "clears the box");
            }
            else if (tool == stampButton) words = stampList.Items.Count == 0 ? "No stamps yet. Press \"From the game\" on the right for ready-made ones, or \"New from the map\" above to save a piece of your own."
                : "Pick a stamp on the right, then click the map to place it. A stamp is a saved piece of a room, such as a house.";
            else if (tool == climbButton)
            {
                words = "Paint over a wall, up to the ground above it, and Link can climb it. The mark is green here and can't be seen in the game.";
                key("Start on a green tile", "takes marks away");
                key("[ ]", "size");
            }
            else if (tool == roughMapButton)
            {
                words = RoughHome == null ? RoughWords() : "Paint a colored plan first" + (neighbors.Count > 0 ? ", also into the rooms around this one" : "") + ". The room changes only when you press \"Fill strokes\".";
                key("Shift", "straight line");
                key("Right-drag", "erases");
                key("[ ]", "size");
            }
            else
            {
                words = "Pick a thing on the right, then click the map. With nothing picked, a click lists what can go there.";
                key("Drag", "moves a placed thing");
            }
            hintBar.Tell(words, keys);
        }
    }
}
