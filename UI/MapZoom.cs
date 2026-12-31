using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace MinishMaker.UI
{
    /// <summary>Zoom for the drawing map and the tile lists: Ctrl + mouse wheel over one of them, or the toolbar for the map.</summary>
    public partial class MainWindow : IMessageFilter
    {
        static readonly float[] ZoomSteps = { 0.5f, 1, 1.5f, 2, 3, 4, 6 };
        ToolStripButton zoomLabel, zoomOutButton, zoomInButton;

        void SetUpZoom()
        {
            foreach (var box in new[] { mapGridBox, topTileGridBox, bottomTileGridBox }) box.Zoom = 1;
            Func<string, string, Action, ToolStripButton> button = (text, tip, act) =>
            {
                var b = new ToolStripButton(text) { DisplayStyle = ToolStripItemDisplayStyle.Text, ToolTipText = tip };
                b.Click += (s, e) => act();
                toolStrip.Items.Add(b);
                return b;
            };
            toolStrip.Items.Add(new ToolStripSeparator());
            zoomOutButton = button("Zoom out", "Ctrl + minus, or Ctrl + mouse wheel", () => StepZoom(-1));
            zoomLabel = button("100%", "Back to actual size (Ctrl + 0)", () => ZoomTo(mapGridBox, 1, Middle(mapPanel)));
            zoomInButton = button("Zoom in", "Ctrl + plus, or Ctrl + mouse wheel", () => StepZoom(1));
            Application.AddMessageFilter(this);
            Application.AddMessageFilter(new NumberKeys());
            FormClosed += (s, e) => Application.RemoveMessageFilter(this);
        }

        static Point Middle(Control panel) { return new Point(panel.ClientSize.Width / 2, panel.ClientSize.Height / 2); }

        void StepZoom(int way) { ZoomTo(mapGridBox, NextZoom(mapGridBox.Zoom, way), Middle(mapPanel)); }

        static float NextZoom(float now, int way)
        {
            return way > 0 ? ZoomSteps.Where(z => z > now).DefaultIfEmpty(ZoomSteps.Last()).First()
                : ZoomSteps.Where(z => z < now).DefaultIfEmpty(ZoomSteps[0]).Last();
        }

        /// <summary>Zooms and keeps the same part of the picture under a spot of the panel around it.</summary>
        void ZoomTo(GridBoxComponent box, float zoom, Point spot)
        {
            var panel = box.Parent as ScrollableControl;
            if (panel == null || box.Zoom == zoom) return;
            float x = (spot.X - box.Left) / box.Zoom, y = (spot.Y - box.Top) / box.Zoom;
            box.Zoom = zoom;
            if (box != mapGridBox && wrapButton.Checked) LayOutTiles(true);
            panel.PerformLayout();
            if (box == mapGridBox) { x += rimLeft * 16; y += rimTop * 16; }
            panel.AutoScrollPosition = new Point(Math.Max(0, (int)(x * zoom) - spot.X), Math.Max(0, (int)(y * zoom) - spot.Y));
            if (box == mapGridBox) zoomLabel.Text = (int)(zoom * 100) + "%";
        }

        /// <summary>Wheel over the map or a tile list. Shift scrolls sideways.</summary>
        void Wheel(GridBoxComponent box, int delta, Keys keys, Point spot)
        {
            if ((keys & Keys.Control) != 0)
            {
                ZoomTo(box, NextZoom(box.Zoom, Math.Sign(delta)), spot);
                return;
            }
            if (box == mapGridBox && ScaleSketch(delta, spot)) return;
            var panel = (ScrollableControl)box.Parent;
            bool side = (keys & Keys.Shift) != 0;
            panel.AutoScrollPosition = new Point(Math.Max(0, -panel.AutoScrollPosition.X - (side ? delta : 0)), Math.Max(0, -panel.AutoScrollPosition.Y - (side ? 0 : delta)));
        }

        /// <summary>Windows sends the wheel to the control with the focus, which is never the map, so it is caught here.</summary>
        public bool PreFilterMessage(ref Message m)
        {
            const int MouseWheelMessage = 0x20A;
            if (m.Msg != MouseWheelMessage || (ActiveForm != this && (tileWindow == null || ActiveForm != tileWindow))) return false;
            int turn = (short)((m.WParam.ToInt64() >> 16) & 0xFFFF);
            if (WorldShowing && ActiveForm == this && worldWindow.Wheel(turn)) return true;
            if (!WorldShowing && ActiveForm == this && showPanel.Wheel(turn)) return true;
            foreach (var box in new[] { topTileGridBox, bottomTileGridBox, mapGridBox })
            {
                if (WorldShowing && box.FindForm() == this) continue; // it lies under the board
                var panel = box.Parent;
                if (panel == null || !panel.Visible) continue;
                var spot = panel.PointToClient(Cursor.Position);
                if (!panel.ClientRectangle.Contains(spot)) continue;
                Wheel(box, turn, ModifierKeys, spot);
                return true;
            }
            return false;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keys)
        {
            if (keys == Keys.F5) { PlayOpenRoom(); return true; }
            if (keys == Keys.F6) { FlipOriginal(); return true; }
            if (WorldShowing) return worldWindow.Key(keys) || base.ProcessCmdKey(ref msg, keys);
            if (DrawingKey(keys)) return true;
            switch (keys)
            {
                case Keys.Control | Keys.Add:
                case Keys.Control | Keys.Oemplus:
                case Keys.Control | Keys.Shift | Keys.Oemplus: StepZoom(1); return true;
                case Keys.Control | Keys.Subtract:
                case Keys.Control | Keys.OemMinus: StepZoom(-1); return true;
                case Keys.Control | Keys.D0:
                case Keys.Control | Keys.NumPad0: ZoomTo(mapGridBox, 1, Middle(mapPanel)); return true;
            }
            return base.ProcessCmdKey(ref msg, keys);
        }
    }
}
