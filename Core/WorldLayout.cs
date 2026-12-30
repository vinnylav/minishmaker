using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace MinishMaker.Core
{
    /// <summary>
    /// How the rooms of a project fit together: where each one sits, which region it belongs to and which
    /// touching edges are closed. All positions are in tiles. Saved as World.txt in the project folder.
    /// </summary>
    public class WorldLayout
    {
        public const string FileName = "World.txt";

        public class PlacedRoom
        {
            public int Area, Room, X, Y, W, H;
            public string Region = "";
            string id;
            public string Id { get { return id ?? (id = Area.ToString("X2") + "-" + Room.ToString("X2")); } }
            public Rectangle Bounds { get { return new Rectangle(X, Y, W, H); } }
        }

        public class Region
        {
            public string Name;
            public Color Color;
        }

        public class Marker
        {
            public int X, Y;
            public string Text;
        }

        /// <summary>A spot that takes Link somewhere else, such as a cave mouth. Positions are tiles inside each room.</summary>
        public class Door
        {
            public string From, To;
            public int FromX, FromY, ToX, ToY;
            public bool TwoWay = true;
            public bool Ring; // a beam ring: Link stands still in it and a beam of light carries him over
        }

        /// <summary>An enemy or object in a room. The name is an id from Things.cs.</summary>
        public class PlacedThing
        {
            public string Room, Name;
            public int X, Y; // tiles inside the room
        }

        /// <summary>A stretch where two rooms touch. Side is seen from A: E means B is to the right, S means B is below.</summary>
        public class Joint
        {
            public PlacedRoom A, B;
            public char Side;
            public int From, To; // along the edge, in world tiles; To is not included
            public bool Closed;
            public int Length { get { return To - From; } }
            public Point Start { get { return Side == 'E' ? new Point(B.X, From) : new Point(From, B.Y); } }
            public Point End { get { return Side == 'E' ? new Point(B.X, To) : new Point(To, B.Y); } }
        }

        public List<PlacedRoom> Rooms = new List<PlacedRoom>();
        public List<Region> Regions = new List<Region>();
        public List<Marker> Markers = new List<Marker>();
        public List<Door> Doors = new List<Door>();
        public List<PlacedThing> Things = new List<PlacedThing>();
        /// <summary>The walls that Link can climb, as tiles inside each room.</summary>
        public Dictionary<string, HashSet<Point>> Climb = new Dictionary<string, HashSet<Point>>();
        /// <summary>Strokes that are not tiles yet, in world tiles: R road, W water, C cliff, G ground.</summary>
        public Dictionary<Point, char> Rough = new Dictionary<Point, char>();
        /// <summary>The tile that an area uses for a stroke. The key is the area and the stroke, such as 06R.</summary>
        public SortedDictionary<string, int> RoughTiles = new SortedDictionary<string, int>(StringComparer.Ordinal);
        public int Fills; // how many times strokes were turned into tiles, so that undo knows when to put rooms back
        public HashSet<string> Closed = new HashSet<string>();
        public string StartId = "";
        public int StartX, StartY;
        public string CapId = ""; // where the cap lies that unlocks climbing and the menu; empty if Link starts with it
        public int CapX, CapY;
        public string SketchPath = "";
        public double SketchX, SketchY, SketchTilesPerPixel = 1;
        public int SketchOpacity = 40;

        public PlacedRoom Find(string id) { return Rooms.FirstOrDefault(r => r.Id == id); }
        public PlacedRoom StartRoom { get { return Find(StartId); } }
        public PlacedRoom CapRoom { get { return Find(CapId); } }

        public static string PairKey(PlacedRoom a, PlacedRoom b)
        {
            return string.CompareOrdinal(a.Id, b.Id) < 0 ? a.Id + " " + b.Id : b.Id + " " + a.Id;
        }

        public List<Joint> Joints()
        {
            var found = new List<Joint>();
            foreach (var a in Rooms)
            {
                foreach (var b in Rooms)
                {
                    if (a == b) continue;
                    var j = new Joint { A = a, B = b };
                    if (a.X + a.W == b.X)
                    {
                        j.Side = 'E';
                        j.From = Math.Max(a.Y, b.Y);
                        j.To = Math.Min(a.Y + a.H, b.Y + b.H);
                    }
                    else if (a.Y + a.H == b.Y)
                    {
                        j.Side = 'S';
                        j.From = Math.Max(a.X, b.X);
                        j.To = Math.Min(a.X + a.W, b.X + b.W);
                    }
                    else continue;
                    if (j.To <= j.From) continue;
                    j.Closed = Closed.Contains(PairKey(a, b));
                    found.Add(j);
                }
            }
            return found;
        }

        /// <summary>What is worth fixing, as a message and the room it is about (or null).</summary>
        public List<KeyValuePair<string, PlacedRoom>> Check(Func<PlacedRoom, string> name)
        {
            var notes = new List<KeyValuePair<string, PlacedRoom>>();
            Action<string, PlacedRoom> add = (s, r) => notes.Add(new KeyValuePair<string, PlacedRoom>(s, r));
            if (Rooms.Count == 0) return notes;
            for (int i = 0; i < Rooms.Count; i++)
            {
                for (int k = i + 1; k < Rooms.Count; k++)
                {
                    PlacedRoom a = Rooms[i], b = Rooms[k];
                    if (a.Bounds.IntersectsWith(b.Bounds))
                    {
                        add(name(a) + " and " + name(b) + " overlap.", b);
                        continue;
                    }
                    int gapX = Math.Max(a.X, b.X) - Math.Min(a.X + a.W, b.X + b.W);
                    int gapY = Math.Max(a.Y, b.Y) - Math.Min(a.Y + a.H, b.Y + b.H);
                    if ((gapX > 0 && gapX <= 3 && gapY < 0) || (gapY > 0 && gapY <= 3 && gapX < 0))
                        add("There is a small gap between " + name(a) + " and " + name(b) + ", so they do not connect.", b);
                }
            }
            var start = StartRoom;
            if (start == null)
            {
                add("No start yet. Right-click a room and choose \"Start the game here\".", null);
                return notes;
            }
            var joints = Joints().Where(j => !j.Closed).ToList();
            var seen = new HashSet<PlacedRoom> { start };
            var next = new Queue<PlacedRoom>(seen);
            while (next.Count > 0)
            {
                var r = next.Dequeue();
                foreach (var j in joints.Where(j => j.A == r || j.B == r))
                {
                    var other = j.A == r ? j.B : j.A;
                    if (seen.Add(other)) next.Enqueue(other);
                }
                foreach (var d in Doors)
                {
                    var other = d.From == r.Id ? Find(d.To) : d.TwoWay && d.To == r.Id ? Find(d.From) : null;
                    if (other != null && seen.Add(other)) next.Enqueue(other);
                }
            }
            var used = new HashSet<string>();
            for (int i = 0; i < Doors.Count; i++)
            {
                var d = Doors[i];
                PlacedRoom a = Find(d.From), b = Find(d.To);
                if (a == null || b == null) continue;
                if (d.FromX >= a.W || d.FromY >= a.H || d.ToX >= b.W || d.ToY >= b.H)
                    add("Entrance " + (i + 1) + " is outside its room. Drag it back in.", d.FromX >= a.W || d.FromY >= a.H ? a : b);
                bool twice = !used.Add(d.From + " " + d.FromX + " " + d.FromY);
                if (d.TwoWay && !used.Add(d.To + " " + d.ToX + " " + d.ToY)) twice = true;
                if (twice) add("Entrance " + (i + 1) + " shares a tile with another entrance.", a);
            }
            if (CapRoom != null && (CapX >= CapRoom.W || CapY >= CapRoom.H))
                add("The hat is outside its room. Put it somewhere else.", CapRoom);
            foreach (var r in Rooms.Where(r => !seen.Contains(r)))
                add(name(r) + " can't be reached from the start.", r);
            return notes;
        }

        /// <summary>Strokes as rows of tiles that are the same.</summary>
        public static List<KeyValuePair<char, Rectangle>> Runs(Dictionary<Point, char> strokes)
        {
            var runs = new List<KeyValuePair<char, Rectangle>>();
            foreach (var t in strokes.OrderBy(t => t.Key.Y).ThenBy(t => t.Key.X))
            {
                if (runs.Count > 0)
                {
                    var last = runs[runs.Count - 1];
                    if (last.Key == t.Value && last.Value.Y == t.Key.Y && last.Value.Right == t.Key.X)
                    {
                        runs[runs.Count - 1] = new KeyValuePair<char, Rectangle>(last.Key, new Rectangle(last.Value.X, last.Value.Y, last.Value.Width + 1, 1));
                        continue;
                    }
                }
                runs.Add(new KeyValuePair<char, Rectangle>(t.Value, new Rectangle(t.Key, new Size(1, 1))));
            }
            return runs;
        }

        static string Clean(string s) { return (s ?? "").Replace("\r", " ").Replace("\n", " ").Replace("|", "/").Trim(); }

        public override string ToString()
        {
            var c = CultureInfo.InvariantCulture;
            var sb = new StringBuilder("romods-world|1\n");
            foreach (var r in Regions)
                sb.Append("region|" + (r.Color.ToArgb() & 0xFFFFFF).ToString("X6") + "|" + Clean(r.Name) + "\n");
            foreach (var r in Rooms)
                sb.Append(string.Format(c, "room|{0}|{1}|{2}|{3}|{4}|{5}\n", r.Id, r.X, r.Y, r.W, r.H, Clean(r.Region)));
            foreach (var k in Closed.OrderBy(k => k, StringComparer.Ordinal))
                sb.Append("closed|" + k.Replace(' ', '|') + "\n");
            foreach (var d in Doors)
                sb.Append(string.Format(c, "door|{0}|{1}|{2}|{3}|{4}|{5}|{6}{7}\n", d.From, d.FromX, d.FromY, d.To, d.ToX, d.ToY, d.TwoWay ? 2 : 1, d.Ring ? "|ring" : ""));
            foreach (var m in Markers)
                sb.Append(string.Format(c, "marker|{0}|{1}|{2}\n", m.X, m.Y, Clean(m.Text)));
            if (StartRoom != null)
                sb.Append(string.Format(c, "start|{0}|{1}|{2}\n", StartId, StartX, StartY));
            if (CapRoom != null)
                sb.Append(string.Format(c, "cap|{0}|{1}|{2}\n", CapId, CapX, CapY));
            foreach (var t in Things)
                sb.Append(string.Format(c, "thing|{0}|{1}|{2}|{3}\n", t.Room, t.Name, t.X, t.Y));
            foreach (var room in Climb.OrderBy(r => r.Key, StringComparer.Ordinal))
                foreach (var t in room.Value.OrderBy(t => t.Y).ThenBy(t => t.X))
                {
                    if (room.Value.Contains(new Point(t.X - 1, t.Y))) continue;
                    int n = 1;
                    while (room.Value.Contains(new Point(t.X + n, t.Y))) n++;
                    sb.Append(string.Format(c, "climb|{0}|{1}|{2}|{3}\n", room.Key, t.X, t.Y, n));
                }
            foreach (var r in Runs(Rough))
                sb.Append(string.Format(c, "rough|{0}|{1}|{2}|{3}\n", r.Key, r.Value.X, r.Value.Y, r.Value.Width));
            foreach (var t in RoughTiles)
                sb.Append(string.Format(c, "roughtile|{0}|{1}\n", t.Key, t.Value));
            if (Fills > 0) sb.Append(string.Format(c, "fills|{0}\n", Fills));
            if (SketchPath != "")
                sb.Append(string.Format(c, "sketch|{0:R}|{1:R}|{2:R}|{3}|{4}\n", SketchX, SketchY, SketchTilesPerPixel, SketchOpacity, Clean(SketchPath)));
            return sb.ToString();
        }

        public static WorldLayout Parse(string text)
        {
            var c = CultureInfo.InvariantCulture;
            var w = new WorldLayout();
            var lines = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length == 0 || lines[0] != "romods-world|1")
                throw new FormatException("This is not a world layout file.");
            foreach (var line in lines.Skip(1))
            {
                var p = line.Split('|');
                switch (p[0])
                {
                    case "region":
                        w.Regions.Add(new Region { Color = Color.FromArgb(255, Color.FromArgb(int.Parse(p[1], NumberStyles.HexNumber, c))), Name = p[2] });
                        break;
                    case "room":
                        var id = p[1].Split('-');
                        w.Rooms.Add(new PlacedRoom
                        {
                            Area = int.Parse(id[0], NumberStyles.HexNumber, c), Room = int.Parse(id[1], NumberStyles.HexNumber, c),
                            X = int.Parse(p[2], c), Y = int.Parse(p[3], c), W = int.Parse(p[4], c), H = int.Parse(p[5], c), Region = p[6]
                        });
                        break;
                    case "closed":
                        w.Closed.Add(p[1] + " " + p[2]);
                        break;
                    case "door":
                        w.Doors.Add(new Door
                        {
                            From = p[1], FromX = int.Parse(p[2], c), FromY = int.Parse(p[3], c),
                            To = p[4], ToX = int.Parse(p[5], c), ToY = int.Parse(p[6], c), TwoWay = p[7] == "2",
                            Ring = p.Length > 8 && p[8] == "ring"
                        });
                        break;
                    case "marker":
                        w.Markers.Add(new Marker { X = int.Parse(p[1], c), Y = int.Parse(p[2], c), Text = p[3] });
                        break;
                    case "start":
                        w.StartId = p[1]; w.StartX = int.Parse(p[2], c); w.StartY = int.Parse(p[3], c);
                        break;
                    case "thing":
                        w.Things.Add(new PlacedThing { Room = p[1], Name = p[2], X = int.Parse(p[3], c), Y = int.Parse(p[4], c) });
                        break;
                    case "climb":
                        HashSet<Point> tiles;
                        if (!w.Climb.TryGetValue(p[1], out tiles)) w.Climb[p[1]] = tiles = new HashSet<Point>();
                        for (int i = 0; i < int.Parse(p[4], c); i++) tiles.Add(new Point(int.Parse(p[2], c) + i, int.Parse(p[3], c)));
                        break;
                    case "rough":
                        for (int i = 0; i < int.Parse(p[4], c); i++) w.Rough[new Point(int.Parse(p[2], c) + i, int.Parse(p[3], c))] = p[1][0];
                        break;
                    case "roughtile":
                        w.RoughTiles[p[1]] = int.Parse(p[2], c);
                        break;
                    case "fills":
                        w.Fills = int.Parse(p[1], c);
                        break;
                    case "cap":
                        w.CapId = p[1]; w.CapX = int.Parse(p[2], c); w.CapY = int.Parse(p[3], c);
                        break;
                    case "sketch":
                        w.SketchX = double.Parse(p[1], c); w.SketchY = double.Parse(p[2], c);
                        w.SketchTilesPerPixel = double.Parse(p[3], c); w.SketchOpacity = int.Parse(p[4], c); w.SketchPath = p[5];
                        break;
                }
            }
            return w;
        }

        public static WorldLayout Load(string projectPath)
        {
            var path = Path.Combine(projectPath, FileName);
            return File.Exists(path) ? Parse(File.ReadAllText(path)) : new WorldLayout();
        }

        public void Save(string projectPath)
        {
            // Write beside the old file first, so that a crash can't leave half a layout.
            var path = Path.Combine(projectPath, FileName);
            File.WriteAllText(path + ".new", ToString());
            if (File.Exists(path)) File.Delete(path);
            File.Move(path + ".new", path);
        }
    }
}
