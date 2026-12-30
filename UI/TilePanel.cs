using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using MinishMaker.Core;

namespace MinishMaker.UI
{
    /// <summary>Lets the tile lists sit on the left, on the right, or in a window of their own.</summary>
    public partial class MainWindow
    {
        public enum TileSide { Right, Left, Window }

        /// <summary>The window that holds the tiles. It passes the drawing keys on, so that shortcuts work from here too.</summary>
        class TileWindow : Form
        {
            readonly MainWindow main;
            public TileWindow(MainWindow main)
            {
                this.main = main;
                Text = "Tiles";
                FormBorderStyle = FormBorderStyle.SizableToolWindow;
                StartPosition = FormStartPosition.Manual;
                ShowInTaskbar = false;
                MinimumSize = new Size(180, 200);
            }
            protected override bool ProcessCmdKey(ref Message msg, Keys keys)
            {
                return main.ProcessCmdKey(ref msg, keys) || base.ProcessCmdKey(ref msg, keys);
            }
        }

        /// <summary>The blue box that shows where the panel will land.</summary>
        class LandingBox : Form
        {
            public LandingBox()
            {
                FormBorderStyle = FormBorderStyle.None;
                StartPosition = FormStartPosition.Manual;
                ShowInTaskbar = false;
                BackColor = Color.DodgerBlue;
                Opacity = .35;
            }
            protected override bool ShowWithoutActivation { get { return true; } }
        }

        TileSide tileSide = TileSide.Right;
        TileWindow tileWindow;
        LandingBox landing;
        Splitter tileSplitter, roomSplitter;
        Label tileHandle;
        readonly ToolStripMenuItem[] tileSideItems = new ToolStripMenuItem[3];
        Rectangle tileWindowBounds; // empty until it has been a window
        Point? tileGrab;

        static string TilePanelFile { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tile-panel.txt"); } }

        void SetUpTilePanel()
        {
            SuspendLayout();
            mapPanel.MinimumSize = Size.Empty;
            mapPanel.Dock = DockStyle.Fill;
            tileSplitter = new Splitter { Width = 6, MinSize = 150, MinExtra = 150 };
            roomSplitter = new Splitter { Width = 6, MinSize = 80, MinExtra = 150, Dock = DockStyle.Left };
            Controls.Add(tileSplitter);
            Controls.Add(roomSplitter);
            // The first one here is laid out last, and takes the space that is left.
            var order = new Control[] { mapPanel, tileSplitter, tilePanel, roomSplitter, roomPanel };
            for (int i = 0; i < order.Length; i++) Controls.SetChildIndex(order[i], i);

            tileHandle = new Label
            {
                Text = "\u2237 Tiles: drag to move", Dock = DockStyle.Top, Height = 22, TextAlign = ContentAlignment.MiddleLeft,
                BackColor = SystemColors.ControlDark, ForeColor = SystemColors.ControlText, Cursor = Cursors.SizeAll
            };
            tilePanel.Controls.Add(tileHandle);
            tilePanel.Controls.SetChildIndex(tileHandle, 1);
            tileHandle.MouseDown += (s, e) => { if (e.Button == MouseButtons.Left) tileGrab = Cursor.Position; };
            tileHandle.MouseMove += (s, e) => { if (tileGrab != null) DragTiles(Cursor.Position); };
            tileHandle.MouseUp += (s, e) => DropTiles(Cursor.Position);
            tileHandle.MouseCaptureChanged += (s, e) => { if (!tileHandle.Capture) { tileGrab = null; HideLanding(); } };

            var menu = new ToolStripMenuItem("Tile panel");
            string[] names = { "On the right", "On the left", "In its own window" };
            for (int i = 0; i < 3; i++)
            {
                var side = (TileSide)i;
                menu.DropDownItems.Add(tileSideItems[i] = new ToolStripMenuItem(names[i], null, (s, e) => PutTiles(side)));
            }
            viewToolStripMenuItem.DropDownItems.Add(new ToolStripSeparator());
            viewToolStripMenuItem.DropDownItems.Add(menu);
            PutTiles(TileSide.Right);
            ResumeLayout(true);
            Load += (s, e) => RestoreTilePanel();
            FormClosed += (s, e) => SaveTilePanel();
        }

        /// <summary>Where the panel goes when it is let go here: near a side of the main window it docks, and anywhere else it floats.</summary>
        TileSide SideAt(Point screen)
        {
            var all = RectangleToScreen(ClientRectangle);
            int edge = Math.Min(120, all.Width / 5);
            if (all.Contains(screen))
            {
                if (screen.X < all.Left + edge) return TileSide.Left;
                if (screen.X >= all.Right - edge) return TileSide.Right;
            }
            return TileSide.Window;
        }

        Rectangle LandingAt(Point screen)
        {
            var side = SideAt(screen);
            if (side == TileSide.Window) return new Rectangle(new Point(screen.X - 60, screen.Y - 12), TileWindowSize());
            var map = mapPanel.RectangleToScreen(new Rectangle(Point.Empty, mapPanel.Size));
            int width = Math.Min(tilePanel.Width, 400);
            var all = RectangleToScreen(ClientRectangle);
            return new Rectangle(side == TileSide.Left ? all.Left + roomPanel.Width : all.Right - width, map.Top, width, map.Height);
        }

        Size TileWindowSize() { return tileWindowBounds.Width > 0 ? tileWindowBounds.Size : new Size(Math.Max(300, tilePanel.Width + 20), 600); }

        void DragTiles(Point screen)
        {
            var from = tileGrab.Value;
            if (landing == null && Math.Abs(screen.X - from.X) + Math.Abs(screen.Y - from.Y) < 8) return;
            if (landing == null) { landing = new LandingBox { Bounds = LandingAt(screen) }; landing.Show(this); }
            landing.Bounds = LandingAt(screen);
        }

        void DropTiles(Point screen)
        {
            bool moved = landing != null;
            tileGrab = null;
            HideLanding();
            if (!moved) return;
            var side = SideAt(screen);
            if (side == TileSide.Window) tileWindowBounds = LandingAt(screen);
            // Once this mouse event is over, because moving the panel now would pull it out from under the mouse.
            if (IsHandleCreated) BeginInvoke((Action)(() => PutTiles(side)));
        }

        void HideLanding()
        {
            if (landing == null) return;
            var box = landing;
            landing = null;
            box.Dispose();
        }

        public void PutTiles(TileSide side)
        {
            var old = tileWindow;
            tileWindow = null;
            if (old != null && side == TileSide.Window) old.Bounds = OnScreen(tileWindowBounds);
            if (old != null && side == TileSide.Window) { tileWindow = old; return; }
            if (side == TileSide.Window)
            {
                if (tilePanel.Parent == this) dockedWidth = tilePanel.Width;
                if (tileWindowBounds.Width == 0)
                {
                    var corner = RectangleToScreen(ClientRectangle);
                    tileWindowBounds = new Rectangle(new Point(corner.Right - TileWindowSize().Width - 30, corner.Top + 80), TileWindowSize());
                }
                tileWindow = new TileWindow(this) { Bounds = OnScreen(tileWindowBounds) };
                tilePanel.Dock = DockStyle.Fill;
                tilePanel.Parent = tileWindow;
                tileWindow.Move += (s, e) => KeepTileBounds((Form)s);
                tileWindow.Resize += (s, e) => KeepTileBounds((Form)s);
                tileWindow.FormClosing += (s, e) =>
                {
                    // Its X puts the tiles back. When the whole program closes, it just goes along.
                    if (e.CloseReason != CloseReason.UserClosing || s != tileWindow) return;
                    e.Cancel = true;
                    BeginInvoke((Action)(() => PutTiles(lastDock)));
                };
                tileWindow.Show(this);
            }
            else
            {
                SuspendLayout();
                if (tilePanel.Parent != this)
                {
                    tilePanel.Parent = this;
                    tilePanel.Width = dockedWidth;
                }
                tilePanel.Dock = tileSplitter.Dock = side == TileSide.Left ? DockStyle.Left : DockStyle.Right;
                var order = new Control[] { mapPanel, tileSplitter, tilePanel, roomSplitter, roomPanel };
                for (int i = 0; i < order.Length; i++) Controls.SetChildIndex(order[i], i);
                ResumeLayout(true);
                lastDock = side;
            }
            tileSplitter.Visible = side != TileSide.Window;
            if (old != null) old.Dispose();
            tileSide = side;
            for (int i = 0; i < 3; i++) tileSideItems[i].Checked = i == (int)side;
        }

        TileSide lastDock = TileSide.Right;
        int dockedWidth = 281;

        void KeepTileBounds(Form window)
        {
            if (window == tileWindow && window.WindowState == FormWindowState.Normal) tileWindowBounds = window.Bounds;
        }

        /// <summary>Brings a window back into view, for example after a second screen was unplugged.</summary>
        static Rectangle OnScreen(Rectangle r)
        {
            if (Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(new Rectangle(r.X + 20, r.Y, Math.Max(1, r.Width - 40), 24)))) return r;
            var area = Screen.PrimaryScreen.WorkingArea;
            return new Rectangle(area.X + 60, area.Y + 60, Math.Min(r.Width, area.Width - 80), Math.Min(r.Height, area.Height - 80));
        }

        void SaveTilePanel()
        {
            if (tileSide != TileSide.Window) dockedWidth = tilePanel.Width;
            var b = tileWindowBounds;
            try { File.WriteAllText(TilePanelFile, string.Join("|", (int)tileSide, (int)lastDock, dockedWidth, roomPanel.Width, b.X, b.Y, b.Width, b.Height)); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        void RestoreTilePanel()
        {
            try
            {
                if (!File.Exists(TilePanelFile)) return;
                var v = File.ReadAllText(TilePanelFile).Split('|').Select(int.Parse).ToArray();
                if (v.Length != 8 || v[0] < 0 || v[0] > 2 || v[1] < 0 || v[1] > 1) return;
                lastDock = (TileSide)v[1];
                dockedWidth = Math.Max(150, Math.Min(v[2], Math.Max(150, ClientSize.Width - 350)));
                roomPanel.Width = Math.Max(80, Math.Min(v[3], 400));
                tileWindowBounds = v[6] >= 180 && v[7] >= 200 ? new Rectangle(v[4], v[5], v[6], v[7]) : Rectangle.Empty;
                tilePanel.Width = dockedWidth;
                PutTiles((TileSide)v[0]);
            }
            catch (Exception ex) { CrashReport.Write(ex); } // a damaged file only means the usual layout
        }
    }
}
