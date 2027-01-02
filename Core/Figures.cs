using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;

namespace MinishMaker.Core
{
    /// <summary>Someone who moves, such as an enemy: frames that are put together from pieces, and the movements that show them one after the other.</summary>
    public class Figure
    {
        public class Colors { public string Name; public int At, Rows; }
        /// <summary>A frame within a step, moved by X and Y. A head is one of its own on some bodies.</summary>
        public struct Part { public int Frame, X, Y; }
        public class Step { public int Time; public bool FlipX, FlipY; public Part[] Parts; } // the front part first
        public class Move { public string Name; public List<Step> Steps; public int Back; }

        public string Key, Group, Name, Note, Block;
        public int Number, Frames, Tile, Table, Count;
        public List<Colors> Sets = new List<Colors>();
        public List<Move> Moves = new List<Move>();
        public int Picked;              // which colors it is shown in
        internal Sprite[] Made;         // its frames, read from the game when they are first needed
        internal Rectangle Box;         // what all frames need, around the point where the figure stands
        internal byte[] MadeFrom;
    }

    /// <summary>
    /// Link, the enemies and the characters in the Sprites tab. play-base.txt says where they are, and tools/hack/figures.py in the game's source makes
    /// that list and puts changed ones into a normal build, so change both. Frames can share their little pictures of 8 by 8, so the world keeps
    /// what is drawn by those: tiles|BLOCK|FIRST|PIXELS, 64 digits for each, one after the other.
    /// </summary>
    public static class Figures
    {
        public static readonly List<Figure> All = new List<Figure>();
        static readonly Dictionary<string, int[]> blocks = new Dictionary<string, int[]>(); // where it is, and how many tiles
        static readonly Dictionary<string, string> first = new Dictionary<string, string>(); // tiles that the original game has different, by BLOCK|TILE
        static int lists, always;
        const int Rom = 0x8000000;
        static readonly int[,][] Sizes =
        {
            { new[] { 1, 1 }, new[] { 2, 2 }, new[] { 4, 4 }, new[] { 8, 8 } },
            { new[] { 2, 1 }, new[] { 4, 1 }, new[] { 4, 2 }, new[] { 8, 4 } },
            { new[] { 1, 2 }, new[] { 1, 4 }, new[] { 2, 4 }, new[] { 4, 8 } }
        };

        static int Hex(string s) { return int.Parse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture) - Rom; }
        static int Number(string s) { return int.Parse(s, CultureInfo.InvariantCulture); }

        /// <summary>Where the first tile of a block is.</summary>
        internal static int Start(string block) { return blocks[block][0]; }

        /// <summary>A line of play-base.txt that begins with "block", "lists", "figure", "move" or "originaltiles".</summary>
        internal static void Read(string[] p)
        {
            if (p[0] == "originaltiles")
            {
                for (int i = 0; i + 64 <= p[3].Length; i += 64) first[p[1] + "|" + (Number(p[2]) + i / 64)] = p[3].Substring(i, 64);
                return;
            }
            if (p[0] == "block") blocks[p[1]] = new[] { Hex(p[2]), Number(p[3]) };
            else if (p[0] == "lists") { lists = Hex(p[1]); always = Hex(p[2]); }
            else if (p[0] == "figure")
                All.Add(new Figure
                {
                    Key = p[1], Group = p[2], Name = p[3], Number = Number(p[4]), Frames = Number(p[5]), Block = p[6], Tile = Number(p[7]), Table = p[8] == "0" ? 0 : Hex(p[8]), Count = Number(p[9]), Note = p[11],
                    Sets = p[10].Split(';').Select(c => c.Split('=', ',')).Select(c => new Figure.Colors { Name = c[0], At = Hex(c[1]), Rows = Number(c[2]) }).ToList()
                });
            else
                All[All.Count - 1].Moves.Add(new Figure.Move
                {
                    Name = p[1], Back = Number(p[3]),
                    Steps = p[2].Split(';').Select(s => s.Split(new[] { ',' }, 3)).Select(s => new Figure.Step
                    {
                        Time = Number(s[0]), FlipX = (Number(s[1]) & 1) != 0, FlipY = (Number(s[1]) & 2) != 0,
                        Parts = s[2] == "" ? new Figure.Part[0] : s[2].Split(',').Select(q => q.Split(':').Select(Number).ToArray()).Select(q => new Figure.Part { Frame = q[0], X = q.Length > 1 ? q[1] : 0, Y = q.Length > 1 ? q[2] : 0 }).ToArray()
                    }).ToList()
                });
        }

        // ---- frames

        /// <summary>The frames of a figure, all in boxes of one size, so that they stay in place when they are shown one after the other.</summary>
        public static Sprite[] Frames(Figure f, byte[] game)
        {
            if (f.Made != null && f.MadeFrom == game) return f.Made;
            int own = lists + WorldBuild32(game, lists + f.Number * 4), tiles = blocks[f.Block][1];
            var all = new List<int[][]>();
            for (int n = 0; n < f.Frames; n++)
            {
                int p = lists + WorldBuild32(game, own + n * 4), from = f.Tile, count = f.Count;
                if (f.Table != 0) { from = game[f.Table + n * 4 + 2] | game[f.Table + n * 4 + 3] << 8; count = game[f.Table + n * 4]; }
                var pieces = new List<int[]>();
                for (int i = 0; i < game[p]; i++)
                {
                    int q = p + 1 + i * 5, shape = game[q + 2], tile = game[q + 3] | game[q + 4] << 8;
                    if (shape >> 6 == 3) continue;
                    var size = Sizes[shape >> 6, shape >> 4 & 3];
                    int first = tile & 0x3FF;
                    if (first + size[0] * size[1] > count || from + first + size[0] * size[1] > tiles) continue; // that is a picture of something else
                    // x, y, tiles across, tiles down, first tile, flips, and its row of colors: 16 and more for one of those that are always there
                    pieces.Add(new[] { (sbyte)game[q], (sbyte)game[q + 1], size[0], size[1], from + first, shape >> 2 & 3, (shape & 1) * 16 + (tile >> 12) });
                }
                all.Add(pieces.ToArray());
            }
            var flat = all.SelectMany(a => a).ToList();
            var box = flat.Count == 0 ? new Rectangle(0, 0, 8, 8) : Rectangle.FromLTRB(flat.Min(p => p[0]), flat.Min(p => p[1]), flat.Max(p => p[0] + p[2] * 8), flat.Max(p => p[1] + p[3] * 8));
            f.Box = new Rectangle(box.X, box.Y, box.Width + 7 & ~7, box.Height + 7 & ~7);
            f.MadeFrom = game;
            return f.Made = all.Select((p, n) => new Sprite { Figure = f, Frame = n, Key = f.Key + "-frame-" + n, Name = "Frame " + n, Kind = "frame", Item = "", W = f.Box.Width, H = f.Box.Height, Pieces = p }).ToArray();
        }

        static int WorldBuild32(byte[] b, int at) { return (int)BitConverter.ToUInt32(b, at); }

        /// <summary>A sheet with the frames of a movement, or of the whole figure with null.</summary>
        public static SpriteSheet Sheet(Figure f, Figure.Move move, byte[] game)
        {
            var frames = Frames(f, game);
            var shown = (move == null ? Enumerable.Range(0, frames.Length) : move.Steps.SelectMany(s => s.Parts).Select(p => p.Frame).Distinct()).Where(n => n < frames.Length && frames[n].Pieces.Length > 0).ToList();
            var sheet = new SpriteSheet { Key = f.Key + (move == null ? "" : "-" + (f.Moves.IndexOf(move) + 1)), Name = f.Name, Note = f.Note, Figure = f };
            int across = Math.Max(1, Math.Min(shown.Count, 256 / f.Box.Width));
            foreach (int n in shown)
            {
                var s = frames[n].On(sheet);
                s.X = sheet.Sprites.Count % across * s.W;
                s.Y = sheet.Sprites.Count / across * s.H;
                sheet.Sprites.Add(s);
            }
            sheet.W = across * f.Box.Width;
            sheet.H = Math.Max(1, (shown.Count + across - 1) / across) * f.Box.Height;
            return sheet;
        }

        /// <summary>Goes over the places that a frame has for each pixel, the front one first: the pixel, its tile, the place in it, and its row of colors.</summary>
        static void Each(Sprite s, Action<int, int, int, int> act)
        {
            foreach (var p in s.Pieces)
                for (int y = 0; y < p[3] * 8; y++)
                    for (int x = 0; x < p[2] * 8; x++)
                    {
                        int tx = (p[5] & 1) != 0 ? p[2] * 8 - 1 - x : x, ty = (p[5] & 2) != 0 ? p[3] * 8 - 1 - y : y;
                        act((p[1] - s.Figure.Box.Y + y) * s.W + p[0] - s.Figure.Box.X + x, p[4] + ty / 8 * p[2] + tx / 8, ty % 8 * 8 + tx % 8, p[6]);
                    }
        }

        static string Original(string block, int tile, byte[] game)
        {
            int at = blocks[block][0] + tile * 32;
            var c = new char[64];
            for (int i = 0; i < 64; i++) c[i] = "0123456789ABCDEF"[i % 2 == 0 ? game[at + i / 2] & 15 : game[at + i / 2] >> 4];
            return new string(c);
        }

        /// <summary>The outfit of Link that is shown and drawn on, or null.</summary>
        static Outfit Worn(string block, WorldLayout world) { return block == "link" ? Outfits.On(world) : null; }

        static string Tile(string block, int tile, WorldLayout world, byte[] game)
        {
            string t;
            var worn = Worn(block, world);
            return worn != null && worn.Tiles.TryGetValue(tile, out t) ? t : Plain(block, tile, world, game);
        }

        /// <summary>A tile without an outfit.</summary>
        static string Plain(string block, int tile, WorldLayout world, byte[] game)
        {
            SortedDictionary<int, string> own;
            string t;
            return world != null && world.Tiles.TryGetValue(block, out own) && own.TryGetValue(tile, out t) ? t : Original(block, tile, game);
        }

        /// <summary>The pixels of a frame, and for each the row of colors that it has. A row of 255 has no place for a pixel.</summary>
        internal static string Pixels(Sprite s, WorldLayout world, byte[] game, out byte[] rows)
        {
            var px = Enumerable.Repeat('0', s.W * s.H).ToArray();
            var of = Enumerable.Repeat((byte)255, px.Length).ToArray();
            var read = new Dictionary<int, string>();
            Each(s, (i, tile, dot, row) =>
            {
                if (px[i] != '0') return;
                string t;
                if (!read.TryGetValue(tile, out t)) read[tile] = t = Tile(s.Figure.Block, tile, world, game);
                if (t[dot] != '0' || of[i] == 255) { px[i] = t[dot]; of[i] = (byte)row; }
            });
            rows = of;
            return new string(px);
        }

        static IEnumerable<int> TilesOf(Sprite s) { return s.Pieces.SelectMany(p => Enumerable.Range(p[4], p[2] * p[3])).Distinct(); }

        internal static bool Changed(Sprite s, WorldLayout world)
        {
            SortedDictionary<int, string> own;
            var worn = Worn(s.Figure.Block, world);
            if (worn != null) return TilesOf(s).Any(worn.Tiles.ContainsKey);
            return world.Tiles.TryGetValue(s.Figure.Block, out own) && own.Count > 0 && TilesOf(s).Any(own.ContainsKey);
        }

        /// <summary>See Sprites.Restore.</summary>
        internal static void Restore(Sprite s, bool original, WorldLayout world, byte[] game)
        {
            var block = s.Figure.Block;
            var worn = Worn(block, world);
            foreach (int t in TilesOf(s))
            {
                string was;
                if (worn != null) { worn.Tiles.Remove(t); continue; }
                SortedDictionary<int, string> own;
                if (!world.Tiles.TryGetValue(block, out own)) world.Tiles[block] = own = new SortedDictionary<int, string>();
                if (original && first.TryGetValue(block + "|" + t, out was)) own[t] = was; else own.Remove(t);
            }
        }

        /// <summary>How many other frames of the figure show some of the same little pictures.</summary>
        public static int Sharing(Sprite s)
        {
            var mine = new HashSet<int>(TilesOf(s));
            return s.Figure.Made.Count(q => q.Frame != s.Frame && TilesOf(q).Any(mine.Contains));
        }

        /// <summary>
        /// Draws on frames. Only pixels that differ from what the world shows now are written, each into the front piece that shows something there, so one
        /// frame doesn't take back what another one changed. Gives how many pixels two frames wanted differently. Null puts the original back.
        /// </summary>
        internal static int Set(IEnumerable<KeyValuePair<Sprite, string>> frames, WorldLayout world, byte[] game)
        {
            var was = frames.Select(f => { byte[] rows; return new { Frame = f.Key, Now = f.Value, Was = Pixels(f.Key, world, game, out rows) }; }).ToList();
            var drawn = new Dictionary<string, char[]>();
            var wanted = new Dictionary<string, char>();
            int clash = 0;
            foreach (var f in was)
            {
                var block = f.Frame.Figure.Block;
                SortedDictionary<int, string> own;
                if (f.Now == null)
                {
                    var off = Worn(block, world);
                    if (off != null) foreach (int t in TilesOf(f.Frame)) off.Tiles.Remove(t);
                    else if (world.Tiles.TryGetValue(block, out own)) foreach (int t in TilesOf(f.Frame)) own.Remove(t);
                    continue;
                }
                var done = new bool[f.Now.Length];
                var places = new Dictionary<int, int[]>(); // where a pixel goes that has nothing yet: into the front piece
                Action<int, int, char> put = (tile, dot, c) =>
                {
                    var key = block + "|" + tile;
                    char[] t;
                    if (!drawn.TryGetValue(key, out t)) drawn[key] = t = Tile(block, tile, world, game).ToCharArray();
                    char before;
                    if (wanted.TryGetValue(key + "|" + dot, out before) && before != c) clash++;
                    wanted[key + "|" + dot] = c;
                    t[dot] = c;
                };
                var now = new Dictionary<int, string>();
                Each(f.Frame, (i, tile, dot, row) =>
                {
                    if (f.Now[i] == f.Was[i]) return;
                    if (f.Now[i] == '0') { put(tile, dot, '0'); return; } // nothing behind it may show
                    if (done[i]) return;
                    string t;
                    if (!now.TryGetValue(tile, out t)) now[tile] = t = Tile(block, tile, world, game);
                    if (f.Was[i] == '0' || t[dot] != '0') { done[i] = true; put(tile, dot, f.Now[i]); }
                });
            }
            foreach (var d in drawn)
            {
                var at = d.Key.Split('|');
                int tile = Number(at[1]);
                var t = new string(d.Value);
                var worn = Worn(at[0], world);
                if (worn != null)
                {
                    if (t == Plain(at[0], tile, world, game)) worn.Tiles.Remove(tile); else worn.Tiles[tile] = t;
                    continue;
                }
                SortedDictionary<int, string> own;
                if (!world.Tiles.TryGetValue(at[0], out own)) world.Tiles[at[0]] = own = new SortedDictionary<int, string>();
                if (t == Original(at[0], tile, game)) own.Remove(tile); else own[tile] = t;
            }
            return clash;
        }

        /// <summary>The colors of each row that the frames of a figure use.</summary>
        internal static Color[] Row(Figure f, int row, WorldLayout world, byte[] game)
        {
            var worn = row == 0 ? Worn(f.Block, world) : null;
            if (worn != null && worn.Colors != null) return Outfits.ColorsOf(worn, game);
            var set = f.Sets[Math.Min(f.Picked, f.Sets.Count - 1)];
            return Sprites.ColorsAt(row >= 16 ? always + Math.Min(5, row - 16) * 32 : set.At + (row < set.Rows ? row : 0) * 32, game);
        }

        // ---- movements

        /// <summary>A step of a movement, enlarged, with the point where the figure stands at the same place in every step.</summary>
        public static Bitmap Picture(Figure f, Figure.Move move, int step, WorldLayout world, byte[] game, Func<Sprite, string> drawing, int times, out Point corner)
        {
            var frames = Frames(f, game);
            var s = move.Steps[step];
            var area = Area(f, move);
            corner = area.Location;
            var to = new int[area.Width * area.Height];
            foreach (var part in s.Parts.Reverse().Where(p => p.Frame < frames.Length)) // the front one last
            {
                var frame = frames[part.Frame];
                byte[] rows;
                var px = Pixels(frame, world, game, out rows);
                px = (drawing == null ? null : drawing(frame)) ?? px;
                var colors = new Dictionary<int, Color[]>();
                for (int i = 0; i < px.Length; i++)
                {
                    if (px[i] == '0') continue;
                    int x = i % frame.W + f.Box.X + part.X, y = i / frame.W + f.Box.Y + part.Y;
                    if (s.FlipX) x = -1 - x;
                    if (s.FlipY) y = -1 - y;
                    if (!area.Contains(x, y)) continue;
                    Color[] c;
                    if (!colors.TryGetValue(rows[i], out c)) colors[rows[i]] = c = Row(f, rows[i], world, game);
                    to[(y - area.Y) * area.Width + x - area.X] = c[Convert.ToInt32(px[i].ToString(), 16)].ToArgb();
                }
            }
            return Sprites.Made(to, area.Width, area.Height, times);
        }

        static Rectangle Area(Figure f, Figure.Move move)
        {
            var area = Rectangle.Empty;
            foreach (var s in move.Steps)
                foreach (var p in s.Parts.Where(p => p.Frame < f.Made.Length))
                    foreach (var q in f.Made[p.Frame].Pieces)
                    {
                        int w = q[2] * 8, h = q[3] * 8, x = q[0] + p.X, y = q[1] + p.Y;
                        var r = new Rectangle(s.FlipX ? -x - w : x, s.FlipY ? -y - h : y, w, h);
                        area = area.IsEmpty ? r : Rectangle.Union(area, r);
                    }
            return area.IsEmpty ? new Rectangle(0, 0, 8, 8) : area;
        }

        // ---- the world

        /// <summary>The lines for World.txt. Tiles that follow each other are one line.</summary>
        internal static IEnumerable<string> Lines(WorldLayout world)
        {
            foreach (var block in world.Tiles)
            {
                var row = new List<string>();
                int first = 0;
                foreach (var t in block.Value)
                {
                    if (row.Count > 0 && t.Key != first + row.Count) { yield return "tiles|" + block.Key + "|" + first + "|" + string.Concat(row); row.Clear(); }
                    if (row.Count == 0) first = t.Key;
                    row.Add(t.Value);
                }
                if (row.Count > 0) yield return "tiles|" + block.Key + "|" + first + "|" + string.Concat(row);
            }
        }

        internal static void Parse(string[] p, WorldLayout world)
        {
            SortedDictionary<int, string> own;
            if (!world.Tiles.TryGetValue(p[1], out own)) world.Tiles[p[1]] = own = new SortedDictionary<int, string>();
            int first = Number(p[2]);
            for (int i = 0; i + 64 <= p[3].Length; i += 64) own[first + i / 64] = p[3].Substring(i, 64).ToUpperInvariant();
        }

        /// <summary>Puts what was drawn into a game made from the ready-made one.</summary>
        internal static void PutAll(WorldLayout world, byte[] game, List<string> notes)
        {
            foreach (var block in world.Tiles)
            {
                int[] at;
                int left = 0;
                if (!blocks.TryGetValue(block.Key, out at)) at = new[] { 0, 0 };
                foreach (var t in block.Value)
                {
                    if (t.Key < 0 || t.Key >= at[1] || t.Value.Any(c => !Uri.IsHexDigit(c))) { left++; continue; }
                    for (int i = 0; i < 32; i++) game[at[0] + t.Key * 32 + i] = (byte)(Convert.ToInt32(t.Value[i * 2 + 1].ToString(), 16) << 4 | Convert.ToInt32(t.Value[i * 2].ToString(), 16));
                }
                if (left > 0) notes.Add(left + " changed pieces of the sprites (\"" + block.Key + "\") don't fit this game, so they were left out.");
            }
        }
    }
}
