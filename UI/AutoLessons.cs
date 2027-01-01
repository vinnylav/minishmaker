using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using MinishMaker.Core;

namespace MinishMaker.UI
{
    /// <summary>
    /// A finished patch that "Auto edges" learned from: which tiles are its middle, which are its edge and what is around it.
    /// Kept in AutoEdges.txt in the project folder, one line each.
    /// </summary>
    public class AutoLesson
    {
        public const string FileName = "AutoEdges.txt";
        public const char Outside = '.', Middle = 'o', Edge = '+', Unknown = '?';

        public int Area, Fill, W;
        public int[] Tiles;
        public char[] Kinds;
        public const char Hill = 'h';
        /// <summary>True for a lesson about high ground: its tiles are read as cliffs and levels.</summary>
        public bool IsHill { get { return Kinds.Length > 0 && Kinds[0] == Hill; } }
        /// <summary>What each tile looks like without its colors, so that the lesson only counts in areas that have the same tiles.</summary>
        public Dictionary<int, string> Looks = new Dictionary<int, string>();

        // Drawn by hand: dark grass in South Hyrule Field and the areas that share its tiles.
        static readonly string[] BuiltIn = {
            "learned|FF|110|12|77B,77B,77B,77C,77C,77C,77C,77C,77C,77C,77C,77C,77C,77C,105,116,116,116,116,116,116,108,77C,77C,77C,77C,115,110,110,192,110,110,192,119,108,77C,77C,105,11A,169,110,110,110,110,110,110,138,77C,77C,115,110,110,110,193,110,169,169,110,148,77C,77C,135,110,193,110,110,110,110,110,110,118,77C,77C,145,169,110,169,110,110,162,110,110,138,77C,77C,115,110,110,110,192,110,110,192,110,148,77C,77C,135,110,110,193,110,110,110,169,110,118,77C,77C,155,10A,110,110,110,110,193,110,110,138,77C,77C,77C,155,156,10A,110,110,110,109,156,158,77C,77B,77B,77B,77B,155,156,156,146,158,77B,77B,100,77B,77B,77B,77B,77B,77B,77B,77B,77B,100,100,100|..............++++++++....+oooooo++..++ooooooo+..+oooooooo+..+oooooooo+..+oooooooo+..+oooooooo+..+oooooooo+..++ooooooo+...+++ooo+++.....+++++...............|105:C7B63757,108:E524CE1B,109:4CDB2C30,10A:967CCB7A,110:087462C5,115:C4F94BD4,116:2C1DBB70,118:E3A18DCE,119:DACE9CE8,11A:8EDA4004,135:9BB5D68E,138:14C953F4,145:2784F872,146:8A88467B,148:C033AD5C,155:010360C7,156:5585C755,158:29270F8D,162:BB48A87F,169:AF7B82FD,192:C8E2E2A3,193:4FD9A297"
        };

        public override string ToString()
        {
            return "learned|" + Area.ToString("X2") + "|" + Fill.ToString("X3") + "|" + W + "|" + string.Join(",", Tiles.Select(t => t.ToString("X3"))) + "|" + new string(Kinds)
                + "|" + string.Join(",", Looks.OrderBy(l => l.Key).Select(l => l.Key.ToString("X3") + ":" + l.Value));
        }

        /// <summary>Null if the line is something else, or damaged.</summary>
        public static AutoLesson Parse(string line)
        {
            var p = line.Trim().Split('|');
            if (p.Length < 7 || p[0] != "learned") return null;
            try
            {
                Func<string, int> hex = s => int.Parse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                var l = new AutoLesson { Area = hex(p[1]), Fill = hex(p[2]), W = int.Parse(p[3], CultureInfo.InvariantCulture), Tiles = p[4].Split(',').Select(hex).ToArray(), Kinds = p[5].ToCharArray() };
                foreach (var look in p[6].Split(',')) l.Looks[hex(look.Substring(0, 3))] = look.Substring(4);
                return l.W > 0 && l.Tiles.Length == l.Kinds.Length && l.Tiles.Length % l.W == 0 && l.Tiles.All(t => t >= 0 && t < 0x800) ? l : null;
            }
            catch (Exception) { return null; }
        }

        static string PathOf(string folder) { return Path.Combine(folder, FileName); }

        /// <summary>The lessons of this project, oldest first.</summary>
        public static List<AutoLesson> Own()
        {
            var folder = Project.Instance == null ? null : Project.Instance.projectPath;
            if (folder == null || !File.Exists(PathOf(folder))) return new List<AutoLesson>();
            return File.ReadAllLines(PathOf(folder)).Select(Parse).Where(l => l != null).ToList();
        }

        public static void Save(IEnumerable<AutoLesson> lessons)
        {
            File.WriteAllLines(PathOf(Project.Instance.projectPath), lessons.Select(l => l.ToString()));
            AutoTiles.Forget();
        }

        /// <summary>Every lesson, the most important one first.</summary>
        public static List<AutoLesson> All()
        {
            var all = Own();
            all.Reverse();
            all.AddRange(BuiltIn.Select(Parse).Where(l => l != null));
            return all;
        }

        /// <summary>
        /// Sorts out a box of finished tiles. The ground around the patch is what stands on the rim of the box and hardly ever touches the middle,
        /// and the edge is what touches that ground, also at a corner.
        /// </summary>
        public static AutoLesson From(int[] room, int roomWidth, Rectangle box, int picked, AutoTiles auto, out string problem)
        {
            problem = null;
            int h = room.Length / roomWidth;
            box.Inflate(1, 1);
            box.Intersect(new Rectangle(0, 0, roomWidth, h));
            int w = box.Width;
            var tiles = Enumerable.Range(0, w * box.Height).Select(i => room[(box.Y + i / w) * roomWidth + box.X + i % w]).ToArray();
            if (tiles.Any(t => t < 0 || t >= 0x800)) { problem = "This box has tiles that can't be learned."; return null; }
            Func<int, bool> rim = i => i % w == 0 || i % w == w - 1 || i < w || i >= w * (box.Height - 1);
            var around = Enumerable.Range(0, tiles.Length).Where(rim).GroupBy(i => tiles[i]).OrderByDescending(g => g.Count()).Select(g => g.Key).ToList();
            var inside = Enumerable.Range(0, tiles.Length).Where(i => tiles[i] != around[0]).GroupBy(i => tiles[i]).OrderByDescending(g => g.Count()).Select(g => g.Key).ToList();
            if (inside.Count == 0) { problem = "There is only one kind of ground in this box. Put the box around a finished patch, with some ground around it."; return null; }
            // The tile that is picked, if the patch is made of it, and otherwise the commonest one.
            int fill = picked != around[0] && inside.Contains(picked) && tiles.Count(t => t == picked) * 3 >= tiles.Count(t => t == inside[0]) ? picked : inside[0];
            // A hill: its cliffs tell the levels, so the whole box is the lesson.
            int cliffs = tiles.Count(auto.IsCliff);
            if (cliffs >= 4 && (auto.IsCliff(picked) || auto.IsCliff(fill) || cliffs >= tiles.Count(t => t == fill)))
            {
                var high = auto.High();
                var shape = high == null ? null : auto.HighPatterns(tiles, w);
                Func<int, bool> within = i => i % w > 0 && i % w < w - 1 && i >= w && i < w * (box.Height - 1);
                if (shape == null || Enumerable.Range(0, tiles.Length).Count(i => within(i) && shape[i] != 0 && tiles[i] != auto.Plain) < 6)
                {
                    problem = "No finished hill was found in this box. Put the box around a whole hill, with some ground around it.";
                    return null;
                }
                int cliff = tiles.Where(auto.IsCliff).GroupBy(t => t).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).First().Key;
                return new AutoLesson { Fill = auto.IsCliff(picked) && tiles.Contains(picked) ? picked : cliff, W = w, Tiles = tiles, Kinds = tiles.Select(t => Hill).ToArray() };
            }
            if (fill == auto.Plain) { problem = "This looks like plain ground. Put the box around a finished patch, with some ground around it."; return null; }

            Func<int, IEnumerable<int>> all = i => Near(i, w, box.Height, true);
            var outside = new HashSet<int>(around.Where(t => t != fill).Where(t =>
            {
                var places = Enumerable.Range(0, tiles.Length).Where(i => tiles[i] == t).ToList();
                return places.Count(i => all(i).Any(o => tiles[o] == fill)) * 5 <= places.Count;
            }));
            if (!outside.Contains(around[0])) { problem = "This patch has no edges yet. Draw them first, then put the box around it."; return null; }
            var part = new HashSet<int>(Enumerable.Range(0, tiles.Length).Where(i => tiles[i] == fill));
            var next = new Queue<int>(part);
            while (next.Count > 0)
                foreach (int o in Near(next.Dequeue(), w, box.Height, false))
                    if (!outside.Contains(tiles[o]) && part.Add(o)) next.Enqueue(o);
            var kinds = tiles.Select((t, i) => outside.Contains(t) ? Outside : !part.Contains(i) ? Unknown : all(i).Any(o => !part.Contains(o)) ? Edge : Middle).ToArray();
            // A thin arm with edges only has no middle that would tell where it belongs.
            for (int i = 0; i < kinds.Length; i++) if (kinds[i] == Edge && !all(i).Any(o => kinds[o] == Middle)) kinds[i] = Unknown;
            if (tiles.Where((t, i) => kinds[i] == Edge).All(t => t == fill)) { problem = "This patch has no edges yet. Draw them first, then put the box around it."; return null; }
            if (kinds.Count(k => k == Middle) < 4 || !tiles.Where((t, i) => kinds[i] == Middle).Contains(fill)) { problem = "This patch is too small to learn from. Its middle has to be at least 2 by 2 tiles, without the edges."; return null; }
            return new AutoLesson { Fill = fill, W = w, Tiles = tiles, Kinds = kinds };
        }

        static IEnumerable<int> Near(int i, int w, int h, bool corners)
        {
            for (int y = -1; y <= 1; y++)
                for (int x = -1; x <= 1; x++)
                    if ((x != 0 || y != 0) && (corners || x == 0 || y == 0) && i % w + x >= 0 && i % w + x < w && i / w + y >= 0 && i / w + y < h) yield return i + y * w + x;
        }
    }

    public partial class MainWindow
    {
        /// <summary>"Teach Auto brush": the selected patch shows Auto edges how its ground should look.</summary>
        void LearnFromSelection()
        {
            if (!NeedSelection()) return;
            if (!HasLayer(2)) { statusText.Text = "This room has no bottom layer to learn from."; return; }
            int w = SeenRoom.roomSize.X;
            var tiles = Enumerable.Range(0, w * SeenRoom.roomSize.Y).Select(i => SeenRoom.GetTileData(2, i * 2)).ToArray();
            var was = Cursor;
            Cursor = System.Windows.Forms.Cursors.WaitCursor;
            try
            {
                string problem;
                var auto = AutoTiles.For(currentArea, currentRoom);
                var lesson = AutoLesson.From(tiles, w, selection, selectedLayer == 2 ? selectedTileData : -1, auto, out problem);
                if (lesson == null) { statusText.Text = problem; return; }
                lesson.Area = currentArea;
                auto.Describe(lesson);
                var own = AutoLesson.Own();
                own.Add(lesson);
                AutoLesson.Save(own);
                var family = AutoTiles.For(currentArea, currentRoom).Of(lesson.Fill);
                if (family == null)
                {
                    own.Remove(lesson);
                    AutoLesson.Save(own);
                    statusText.Text = "This patch can't be learned: the Auto brush knows no ground like it in this area.";
                    return;
                }
                // Ready to try it out.
                ShowOwn();
                selectedLayer = 2;
                selectedTileData = lesson.Fill;
                autoButton.Checked = true;
                wallHeight = 0; // a hill is drawn with the wall that the lesson shows
                TellAuto();
                statusText.Text = lesson.IsHill ? "Learned. Draw a hill with this tile now, and its cliffs and wall look like that one. Teach > \"Forget the last lesson\" takes it back."
                    : "Learned. Draw with this tile now, and its edges look like that patch. Teach > \"Forget the last lesson\" takes it back.";
            }
            finally { Cursor = was; }
        }

        void ForgetLastLesson()
        {
            var own = AutoLesson.Own();
            if (own.Count == 0) { statusText.Text = "Nothing was learned in this project yet."; return; }
            own.RemoveAt(own.Count - 1);
            AutoLesson.Save(own);
            statusText.Text = "Forgotten. What is drawn stays. " + (own.Count == 0 ? "No lessons are left." : own.Count + (own.Count == 1 ? " lesson is left." : " lessons are left."));
        }

        void StartTeaching()
        {
            selectButton.Checked = true;
            statusText.Text = "Drag a box around a finished patch, with some ground around it. Then press \"Teach Auto brush\" above.";
        }
    }
}
