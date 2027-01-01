using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace MinishMaker.Core
{
    /// <summary>
    /// Draws the World board as small pictures for the Map page of the game's menu, one for each group of rooms that touch.
    /// It follows tools/hack/worldmap.py in the game's source.
    /// </summary>
    class WorldPicture
    {
        const int TileSets = 0x10246C, Palettes = 0xFF850, PaletteData = 0x5A2E80;
        const int Width = 160, Height = 128, Most = 48, Edge = 15;
        const int FirstSeen = 621, Seen = 380; // numbers after the signals of WorldStory

        public class MapRoom { public int Picture, Key, Left, Top, Right, Bottom, Seen; public string Name; }

        public readonly ushort[] Palette = new ushort[16];
        public readonly uint[] Tiles = new uint[20 * 16 * 8];
        public readonly List<MapRoom> Rooms = new List<MapRoom>();

        public static List<WorldPicture> Draw(WorldBuild world, byte[] rom)
        {
            var left = world.Layout.Rooms.Where(r => world.Rooms.ContainsKey(WorldBuild.KeyOf(r.Id))).OrderBy(r => WorldBuild.KeyOf(r.Id)).ToList();
            var groups = new List<List<WorldLayout.PlacedRoom>>();
            while (left.Count > 0)
            {
                var group = new List<WorldLayout.PlacedRoom> { left[0] };
                left.RemoveAt(0);
                for (int i = 0; i < group.Count; i++)
                {
                    var near = group[i].Bounds;
                    near.Inflate(1, 1);
                    var touching = left.Where(o => o.X <= near.Right && near.X <= o.X + o.W && o.Y <= near.Bottom && near.Y <= o.Y + o.H).ToList();
                    group.AddRange(touching);
                    left.RemoveAll(touching.Contains);
                }
                groups.Add(group);
            }
            var painter = new Painter { Rom = rom, MixOf = world.MixOf, World = world };
            var pictures = new List<WorldPicture>();
            var taken = new HashSet<int>();
            foreach (var g in groups.OrderByDescending(g => g.Sum(r => r.W * r.H)).ThenBy(g => WorldBuild.KeyOf(g.Min(r => r.Id))).Take(Most))
            {
                var p = new WorldPicture();
                p.Paint(world, g, painter);
                foreach (var r in p.Rooms)
                {
                    int seen = r.Key / 256 * 64 + r.Key % 256; // from the room's own number, so that saves still fit later
                    seen = seen * 7919 % Seen;
                    while (taken.Contains(seen) && taken.Count < Seen) seen = (seen + 1) % Seen;
                    taken.Add(seen);
                    r.Picture = pictures.Count;
                    r.Seen = FirstSeen + seen;
                }
                pictures.Add(p);
            }
            return pictures;
        }

        void Paint(WorldBuild world, List<WorldLayout.PlacedRoom> group, Painter painter)
        {
            int left = group.Min(r => r.X), top = group.Min(r => r.Y), wide = group.Max(r => r.X + r.W) - left, high = group.Max(r => r.Y + r.H) - top;
            double scale = Math.Min(2, Math.Min((Width - 2.0) / wide, (Height - 2.0) / high));
            double ox = (Width - wide * scale) / 2 - left * scale, oy = (Height - high * scale) / 2 - top * scale;
            var image = new float[Width * Height][];
            var edges = new bool[Width * Height];
            foreach (var r in group.OrderByDescending(r => r.W * r.H).ThenBy(r => WorldBuild.KeyOf(r.Id)))
            {
                int x0 = (int)Math.Round(ox + r.X * scale), y0 = (int)Math.Round(oy + r.Y * scale);
                int x1 = Math.Min(Width - 1, Math.Max(x0 + 2, (int)Math.Round(ox + (r.X + r.W) * scale)));
                int y1 = Math.Min(Height - 1, Math.Max(y0 + 2, (int)Math.Round(oy + (r.Y + r.H) * scale)));
                painter.Room(world.Rooms[WorldBuild.KeyOf(r.Id)], new Rectangle(x0, y0, x1 - x0, y1 - y0), image, Width);
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                        edges[y * Width + x] = x == x0 || y == y0 || x == x1 || y == y1;
                Rooms.Add(new MapRoom { Key = WorldBuild.KeyOf(r.Id), Left = x0, Top = y0, Right = x1 + 1, Bottom = y1 + 1, Name = r.Region == "x" ? "" : r.Region });
            }
            var colors = Pick(image.Where(c => c != null).ToList(), 14);
            for (int i = 0; i < colors.Count; i++) Palette[i + 1] = Gba(colors[i]);
            Palette[Edge] = Gba(new float[] { 72, 88, 104 });
            for (int i = 0; i < image.Length; i++)
            {
                int c = 0;
                if (edges[i]) c = Edge;
                else if (image[i] != null)
                {
                    double best = double.MaxValue;
                    for (int k = 0; k < colors.Count; k++)
                    {
                        double far = Far(image[i], colors[k]);
                        if (far < best) { best = far; c = k + 1; }
                    }
                }
                int x = i % Width, y = i / Width;
                Tiles[(y / 8 * 20 + x / 8) * 8 + y % 8] |= (uint)c << x % 8 * 4;
            }
        }

        static ushort Gba(float[] c) { return (ushort)((int)c[0] >> 3 | (int)c[1] >> 3 << 5 | (int)c[2] >> 3 << 10); }
        static double Far(float[] a, float[] b) { double r = a[0] - b[0], g = a[1] - b[1], q = a[2] - b[2]; return r * r + g * g + q * q; }

        /// <summary>The colors that stand for all of these best: the widest box of colors is cut in the middle until there are enough.</summary>
        static List<float[]> Pick(List<float[]> all, int most)
        {
            var boxes = new List<List<float[]>>();
            if (all.Count > 0) boxes.Add(all);
            Func<List<float[]>, int, float> wide = (b, i) => b.Max(c => c[i]) - b.Min(c => c[i]);
            while (boxes.Count < most)
            {
                List<float[]> widest = null;
                int along = 0;
                double score = 0;
                foreach (var b in boxes)
                    for (int i = 0; i < 3; i++)
                    {
                        double s = wide(b, i) * Math.Sqrt(b.Count);
                        if (s > score) { score = s; widest = b; along = i; }
                    }
                if (widest == null) break;
                var sorted = widest.OrderBy(c => c[along]).ToList();
                boxes.Remove(widest);
                boxes.Add(sorted.Take(sorted.Count / 2).ToList());
                boxes.Add(sorted.Skip(sorted.Count / 2).ToList());
            }
            return boxes.Select(b => new[] { b.Average(c => c[0]), b.Average(c => c[1]), b.Average(c => c[2]) }).ToList();
        }

        /// <summary>The average color of each quarter of each tile. That is as fine as the pictures get.</summary>
        class Painter
        {
            public byte[] Rom;
            public Func<int, int, MixedTiles> MixOf;
            public WorldBuild World;
            readonly Dictionary<string, float[][][]> areas = new Dictionary<string, float[][][]>();

            /// <summary>For the ground and the top: red, green, blue and how much of it is covered, by tile * 4 + quarter.</summary>
            float[][][] Area(int area, int room)
            {
                Func<int, int> address = at => (int)(WorldBuild.U32(Rom, at) - 0x8000000);
                int variant = WorldBuild.U16(Rom, address(WorldBuild.RoomHeaders + area * 4) + room * 10 + 8);
                float[][][] found;
                var mix = MixOf(area, room);
                string key = area + " " + variant + (mix == null ? "" : " mixed");
                if (areas.TryGetValue(key, out found)) return found;
                var vram = new byte[0x10000];
                var colors = new float[256][];
                for (int i = 0; i < 256; i++) colors[i] = new float[3];
                foreach (var e in WorldBuild.Entries(Rom, address(address(TileSets + area * 4) + variant * 4)))
                {
                    if (e[1] == 0)
                    {
                        int p = address(Palettes + (int)e[0] * 4), first = WorldBuild.U16(Rom, p), start = Rom[p + 2] * 16;
                        for (int i = 0; i < Rom[p + 3] * 16 && start + i < 256; i++)
                        {
                            int c = WorldBuild.U16(Rom, PaletteData + first * 32 + i * 2);
                            colors[start + i] = new[] { (c & 31) * 255 / 31f, (c >> 5 & 31) * 255 / 31f, (c >> 10 & 31) * 255 / 31f };
                        }
                    }
                    else if (e[1] >= 0x6000000 && e[1] < 0x6010000)
                    {
                        var raw = WorldBuild.Data(Rom, e);
                        int to = (int)(e[1] & 0xFFFF);
                        Buffer.BlockCopy(raw, 0, vram, to, Math.Min(raw.Length, 0x10000 - to));
                    }
                }
                found = new float[2][][];
                var tiles = new List<KeyValuePair<int, byte[]>>();
                if (mix != null)
                {
                    Buffer.BlockCopy(mix.Picture, 0, vram, 0, mix.Picture.Length);
                    for (int i = 32; i < 240; i++) colors[i] = new[] { (mix.Colors[i] & 31) * 255 / 31f, (mix.Colors[i] >> 5 & 31) * 255 / 31f, (mix.Colors[i] >> 10 & 31) * 255 / 31f };
                    for (int layer = 0; layer < 2; layer++) tiles.Add(new KeyValuePair<int, byte[]>(layer, MixedTiles.Bytes(mix.Parts[1 - layer])));
                }
                else foreach (var e in WorldBuild.Entries(Rom, address(WorldBuild.AreaTiles + area * 4)))
                {
                    int layer = e[1] == 0x0202CEB4 ? 0 : e[1] == 0x02012654 ? 1 : -1;
                    if (layer < 0) continue;
                    var raw = WorldBuild.Data(Rom, e);
                    foreach (var t in World.OwnOf(area).Where(t => t.Layer == 2 - layer))
                    {
                        if (raw.Length < t.Tile * 8 + 8) Array.Resize(ref raw, t.Tile * 8 + 8);
                        Buffer.BlockCopy(t.Parts, 0, raw, t.Tile * 8, 8);
                    }
                    tiles.Add(new KeyValuePair<int, byte[]>(layer, raw));
                }
                if (mix == null) foreach (var p in World.PiecesOf(area)) Buffer.BlockCopy(p.Value, 0, vram, p.Key * 32, 32);
                foreach (var t in tiles)
                {
                    int layer = t.Key;
                    var raw = t.Value;
                    found[layer] = new float[raw.Length / 8 * 4][];
                    for (int i = 0; i < found[layer].Length; i++)
                    {
                        int part = WorldBuild.U16(raw, i * 2), at = ((part & 0x3FF) + layer * 0x200) * 32, n = 0;
                        var sum = new float[4];
                        for (int k = 0; k < 64 && at + 32 <= vram.Length; k++)
                        {
                            int pixel = vram[at + k / 2] >> k % 2 * 4 & 15;
                            if (pixel == 0) continue;
                            n++;
                            for (int q = 0; q < 3; q++) sum[q] += colors[(part >> 12) * 16 + pixel][q];
                        }
                        for (int q = 0; q < 3 && n > 0; q++) sum[q] /= n;
                        sum[3] = n / 64f;
                        found[layer][i] = sum;
                    }
                }
                return areas[key] = found;
            }

            public void Room(BuiltRoom m, Rectangle to, float[][] image, int width)
            {
                float[][][] tiles = null;
                var plain = m.Picture != null ? new float[] { 120, 190, 200 } : new float[] { 150, 170, 150 };
                if (m.Picture == null)
                    try { tiles = Area(m.Area, m.Room); }
                    catch (Exception e) when (e is IndexOutOfRangeException || e is ArgumentException || e is System.IO.InvalidDataException) { } // a room without ordinary tiles
                if (tiles != null && tiles[0] == null && tiles[1] == null) tiles = null;
                double sx = m.W * 2.0 / to.Width, sy = m.H * 2.0 / to.Height;
                for (int y = 0; y < to.Height; y++)
                    for (int x = 0; x < to.Width; x++)
                    {
                        var sum = new double[3];
                        double all = 0;
                        for (int v = (int)(y * sy); tiles != null && v < Math.Min(m.H * 2, (y + 1) * sy); v++)
                            for (int u = (int)(x * sx); u < Math.Min(m.W * 2, (x + 1) * sx); u++)
                            {
                                double part = (Math.Min(v + 1, (y + 1) * sy) - Math.Max(v, y * sy)) * (Math.Min(u + 1, (x + 1) * sx) - Math.Max(u, x * sx));
                                if (part <= 0) continue;
                                int cell = v / 2 * m.W + u / 2, quarter = v % 2 * 2 + u % 2;
                                float[] under = Quarter(tiles[0], m.Bg2[cell], quarter), over = Quarter(tiles[1], m.Bg1[cell], quarter);
                                for (int q = 0; q < 3; q++) sum[q] += part * (over[q] * over[3] + under[q] * under[3] * (1 - over[3]));
                                all += part;
                            }
                        image[(to.Y + y) * width + to.X + x] = all > 0 ? sum.Select(c => (float)(c / all)).ToArray() : plain;
                    }
            }

            static readonly float[] Nothing = new float[4];
            static float[] Quarter(float[][] tiles, int tile, int quarter)
            {
                if (tiles == null || tiles.Length == 0) return Nothing;
                return tiles[Math.Min(tile, tiles.Length / 4 - 1) * 4 + quarter];
            }
        }
    }
}
