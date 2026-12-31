using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using MinishMaker.Core;

namespace MinishMaker.UI
{
    /// <summary>"Time of day" under Show: the drawing map and the World board in the light of any hour, with the lamps on.</summary>
    public partial class MainWindow
    {
        const int PreviewStep = 15; // minutes
        int previewMinute = 20 * 60;
        bool previewOn;
        Bitmap lit;          // the open room in that light
        Image litFrom;       // the picture that it was made from
        string litState;
        Action previewChanged = () => { };

        /// <summary>The time that shows, in minutes after midnight, or -1 for the picture as it is.</summary>
        internal int PreviewTime { get { return previewOn ? previewMinute : -1; } }

        internal static string ClockText(int minute) { return (minute / 60).ToString("00") + ":" + (minute % 60).ToString("00"); }

        static string PartOfDay(int minute)
        {
            int h = minute / 60;
            return h < 5 || h >= 20 ? "night" : h < 7 ? "dawn" : h < 18 ? "day" : "dusk";
        }

        void SetUpTimePreview()
        {
            int kept;
            if (int.TryParse(Theme.Setting("previewtime"), out kept)) previewMinute = Math.Max(0, Math.Min(24 * 60 - PreviewStep, kept));
            mapGridBox.OverPicture = DrawTime;
            AddTimePreview(showPanel);
        }

        internal void SetPreview(bool on, int minute)
        {
            previewOn = on;
            previewMinute = Math.Max(0, Math.Min(24 * 60 - PreviewStep, minute));
            Theme.Keep("previewtime", previewMinute.ToString());
            previewChanged();
            mapGridBox.Invalidate();
            if (worldWindow != null) worldWindow.Redraw();
        }

        /// <summary>Both the drawing map and the board have the tick and the slider, for the same time.</summary>
        internal void AddTimePreview(ShowPanel panel)
        {
            var slider = new TrackBar { Minimum = 0, Maximum = 24 * 60 / PreviewStep - 1, SmallChange = 1, LargeChange = 4, TickFrequency = 4, Height = 34, AutoSize = false, Value = previewMinute / PreviewStep };
            var tick = panel.Tick("Time of day", "Shows the light and the lamps at any hour. Play then begins at that hour too.", () => previewOn, on => SetPreview(on, previewMinute), h => { });
            slider.ValueChanged += (s, e) => { if (slider.Value != previewMinute / PreviewStep) SetPreview(previewOn, slider.Value * PreviewStep); };
            panel.Add(slider);
            Action show = () =>
            {
                tick.Checked = previewOn;
                tick.Text = previewOn ? "Time of day: " + ClockText(previewMinute) + ", " + PartOfDay(previewMinute) : "Time of day";
                slider.Value = previewMinute / PreviewStep;
                panel.Need(slider, previewOn);
            };
            show();
            previewChanged += show;
            panel.Disposed += (s, e) => previewChanged -= show;
        }

        void DrawTime(Graphics g)
        {
            var picture = mapGridBox.Image;
            if (!previewOn || currentRoom == null || picture == null || picture.Width < 16) return;
            var id = WorldWindow.IdOf(currentArea, currentRoom.Index);
            var lamps = ShowsOriginal ? new List<DayLight.Lamp>() : DayLight.Lamps(World, id, previewMinute);
            bool sky = DayLight.HasSky(World, id);
            var state = id + previewMinute + sky + string.Join(";", lamps.Select(l => l.X + "," + l.Y + "," + l.W + "," + l.H + "," + l.Look + "," + l.Color + l.Always));
            // A single layer is drawn on in place, so its picture has to be looked at every time.
            if (lit == null || litFrom != picture || litState != state || viewLayer != ViewLayer.Both)
            {
                if (lit != null) lit.Dispose();
                lit = DayLight.Shine(picture, previewMinute, sky, lamps);
                litFrom = picture;
                litState = state;
            }
            var part = Rectangle.Intersect(Rectangle.Ceiling(g.VisibleClipBounds), new Rectangle(Point.Empty, lit.Size));
            if (part.Width > 0 && part.Height > 0) g.DrawImage(lit, part, part, GraphicsUnit.Pixel);
        }
    }

    public partial class WorldWindow
    {
        internal void Redraw() { board.Invalidate(); }

        void DrawInLight(Graphics g, Bitmap picture, WorldLayout.PlacedRoom r, RectangleF rect)
        {
            int minute = main.PreviewTime;
            bool sky = DayLight.HasSky(world, r.Id);
            if (!sky) g.DrawImage(picture, rect);
            else
                using (var look = DayLight.Look(minute))
                    g.DrawImage(picture, new[] { rect.Location, new PointF(rect.Right, rect.Top), new PointF(rect.Left, rect.Bottom) }, new RectangleF(0, 0, picture.Width, picture.Height), GraphicsUnit.Pixel, look);
            if (main.OriginalOn) return;
            int power = DayLight.Power(minute, sky);
            float scale = rect.Width / (r.W * 16);
            foreach (var l in DayLight.Lamps(world, r.Id, minute).Where(l => power > 0 || l.Always))
            {
                float wide = (l.Look == 2 ? l.W * 8 : l.Look == 0 ? 28 : 14) * scale, high = l.Look == 2 ? l.H * 8 * scale : wide;
                var box = new RectangleF(rect.X + l.X * scale - wide, rect.Y + l.Y * scale - high, wide * 2, high * 2);
                if (box.Width < 1 || box.Height < 1) continue;
                var color = DayLight.ColorOf(l.Color);
                int alpha = Math.Min(220, Math.Max(power, l.Always ? 10 : 0) * 18);
                if (l.Look == 2) { using (var fill = new SolidBrush(Color.FromArgb(alpha, color))) g.FillRectangle(fill, box); continue; }
                using (var path = new GraphicsPath())
                {
                    path.AddEllipse(box);
                    using (var fill = new PathGradientBrush(path) { CenterColor = Color.FromArgb(alpha, color), SurroundColors = new[] { Color.FromArgb(0, color) } }) g.FillPath(fill, path);
                }
            }
        }
    }
}
