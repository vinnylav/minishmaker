using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace MinishMaker.Core
{
    /// <summary>The light of the day, the way the game puts it on its colors. It copies src/hackTime.c and src/hackLights.c of the game's source: change both together.</summary>
    public static class DayLight
    {
        public const int Night = 19 * 60, Day = 6 * 60; // when one turns into the other

        // When, and the red, green and blue of the ground in 32nds. The same as sLight in hackTime.c.
        static readonly int[][] Table =
        {
            new[] { 0, 11, 14, 23 }, new[] { 5 * 60, 11, 14, 23 }, new[] { 6 * 60, 30, 25, 27 }, new[] { 7 * 60, 32, 32, 32 },
            new[] { 18 * 60, 32, 32, 32 }, new[] { 19 * 60, 32, 24, 20 }, new[] { 20 * 60, 11, 14, 23 }, new[] { 24 * 60, 11, 14, 23 }
        };

        public class Lamp { public int X, Y, W = 1, H = 1, Look, Color; public bool Always; } // the middle, in pixels. Look and Color are numbers from WorldStory

        public static bool IsNight(int minute) { return minute >= Night || minute < Day; }

        /// <summary>The red, green and blue of the light, in 32nds, and how much blue the moon adds.</summary>
        public static int[] Levels(int minute)
        {
            int n = 0;
            while (minute >= Table[n + 1][0]) n++;
            int[] a = Table[n], b = Table[n + 1];
            int part = ((minute - a[0]) << 12) / (b[0] - a[0]);
            var light = new int[4];
            for (int i = 0; i < 3; i++) light[i] = a[i + 1] + (((b[i + 1] - a[i + 1]) * part + 2048) >> 12);
            light[3] = (32 - light[0]) >> 2;
            return light;
        }

        /// <summary>How strongly lamps shine, from 0 to 12. See HackNightPower.</summary>
        public static int Power(int minute, bool sky)
        {
            if (sky) return (32 - Levels(minute)[1]) * 43 >> 6;
            return IsNight(minute) ? 10 : 0;
        }

        /// <summary>Whether a room lies under the sky. See HasSky.</summary>
        public static bool HasSky(WorldLayout world, string room)
        {
            WorldLayout.Settings s;
            if (world != null && world.Setups.TryGetValue(room, out s))
            {
                if (s["sky"] != "") return s["sky"] == "yes";
                if (s["light"] != "" && s["light"] != "100" || s["dungeon"].Trim() != "") return false;
            }
            return WorldTables.Outdoors.Contains(Convert.ToInt32(room.Substring(0, 2), 16));
        }

        /// <summary>The lamps of a room that are there at this time. Signals can't be known here, so they count as on.</summary>
        public static List<Lamp> Lamps(WorldLayout world, string room, int minute)
        {
            var found = new List<Lamp>();
            if (world == null) return found;
            foreach (var t in world.Things)
            {
                if (t.Name != "light" || t.Room != room || t.Set["there"] == (IsNight(minute) ? "day" : "night")) continue;
                int[] size = WorldStory.LightSize(t.Set);
                found.Add(new Lamp { X = t.X * 16 + size[0] * 8, Y = t.Y * 16 + size[1] * 8, W = size[0], H = size[1], Look = WorldStory.LightLook(t.Set), Color = WorldStory.LightColor(t.Set), Always = t.Set["always"] == "1" });
            }
            return found;
        }

        // The colors of a glow from its rim to its middle: the rows of RAMPS in tools/hack/build_lights.py, in the game's palettes.
        static readonly int[][] Ramps =
        {
            new[] { 0, 0x684828, 0xA86020, 0xE09028, 0xF8D020 }, new[] { 0, 0x706060, 0x988888, 0xC0B0B0, 0xF8F8F8 }, new[] { 0, 0x183090, 0x2068C8, 0x28A0F0, 0xA8E8F8 }
        };
        static readonly int[] Bayer = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };

        public static Color ColorOf(int color) { return Color.FromArgb(255, Color.FromArgb(Ramps[color][3])); }

        /// <summary>How bright a lamp is at a place, seen from its middle: a step of its ramp.</summary>
        static int Step(Lamp l, int dx, int dy)
        {
            double at;
            int x, y;
            if (l.Look == 2)
            {
                x = (dx + l.W * 8) & 15; y = (dy + l.H * 8) & 15;
                int edge = Math.Min(Math.Min(x, 15 - x), Math.Min(y, 15 - y));
                at = edge < 1 ? 0 : edge == 1 ? .5 : x == 7 || x == 8 || y == 7 || y == 8 ? .85 : 1;
            }
            else
            {
                int size = l.Look == 0 ? 32 : 16;
                double px = dx + .5, py = dy + .5;
                at = Math.Pow(Math.Max(0, 1 - Math.Sqrt(px * px + py * py) / size), 1.3);
                x = dx < 0 ? size + dx : size - 1 - dx; y = dy < 0 ? size + dy : size - 1 - dy; // the four quarters are mirrored
            }
            return Math.Min(4, (int)(at * 4 + (Bayer[(y & 3) * 4 + (x & 3)] + .5) / 16));
        }

        /// <summary>A copy of a room's picture in the light of this time.</summary>
        public static Bitmap Shine(Image picture, int minute, bool sky, List<Lamp> lamps)
        {
            var made = new Bitmap(picture.Width, picture.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(made)) g.DrawImage(picture, new Rectangle(0, 0, made.Width, made.Height));
            var data = made.LockBits(new Rectangle(0, 0, made.Width, made.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            var pixels = new int[made.Width * made.Height];
            Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
            var light = sky ? Levels(minute) : new[] { 32, 32, 32, 0 };
            var tables = new int[3][];
            for (int i = 0; i < 3; i++)
            {
                tables[i] = new int[256];
                for (int v = 0; v < 256; v++) tables[i][v] = Math.Min(31, (((v >> 3) * light[i] + 16) >> 5) + (i == 2 ? light[3] : 0)) << 3;
            }
            if (sky)
                for (int i = 0; i < pixels.Length; i++)
                {
                    int c = pixels[i];
                    if ((c >> 24 & 255) != 0) pixels[i] = c & -16777216 | tables[0][c >> 16 & 255] << 16 | tables[1][c >> 8 & 255] << 8 | tables[2][c & 255];
                }
            int power = Power(minute, sky);
            foreach (var l in lamps) if (l.Always && power < 10) power = -power; // the screen adds all of them equally strongly
            bool raised = power < 0;
            int normal = Math.Abs(power);
            foreach (var l in lamps)
            {
                if (normal == 0 && !l.Always) continue;
                int strength = raised ? 10 : normal, wide = l.Look == 2 ? l.W * 8 : l.Look == 0 ? 32 : 16, high = l.Look == 2 ? l.H * 8 : wide;
                for (int y = Math.Max(0, l.Y - high); y < Math.Min(made.Height, l.Y + high); y++)
                    for (int x = Math.Max(0, l.X - wide); x < Math.Min(made.Width, l.X + wide); x++)
                    {
                        int step = Step(l, x - l.X, y - l.Y);
                        if (step == 0) continue;
                        int c = pixels[y * made.Width + x], add = Ramps[l.Color][step];
                        Func<int, int> sum = shift => Math.Min(31, (c >> shift + 3 & 31) + ((add >> shift + 3 & 31) * strength >> 4)) << shift + 3;
                        pixels[y * made.Width + x] = c & -16777216 | sum(16) | sum(8) | sum(0);
                    }
            }
            Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
            made.UnlockBits(data);
            return made;
        }

        /// <summary>The same light for a picture that is drawn at another size.</summary>
        public static ImageAttributes Look(int minute)
        {
            var light = Levels(minute);
            var look = new ImageAttributes();
            look.SetColorMatrix(new ColorMatrix { Matrix00 = light[0] / 32f, Matrix11 = light[1] / 32f, Matrix22 = light[2] / 32f, Matrix42 = light[3] / 31f });
            return look;
        }
    }
}
