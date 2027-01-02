using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using MinishMaker.Core;

namespace MinishMaker.UI
{
    /// <summary>"Magnetable": what Link can move with the Magnet. It is ticked on things, and a selection or a stamp can become a piece that lifts off the map.</summary>
    public partial class MainWindow
    {
        const string AboutMagnet = "Link moves it with the Magnet. It sparkles while he has the Magnet on A, B or L.";

        /// <summary>The ticks of a thing that the panel fills in from its own settings.</summary>
        static IEnumerable<Field> MagnetFields(string name)
        {
            if (Magnet.IsMade(name)) yield break; // it has its own
            if (Magnet.CanMove(name)) yield return Field.Tick(Magnet.Moved, "Magnetable", AboutMagnet + (name == "sign" ? " A sign without a picture stays where it is." : ""));
            if (Magnet.CanSparkle(name)) yield return Field.Tick(Magnet.Sparkle, "Always sparkles", StoryFields.AboutSparkle);
        }

        /// <summary>The same for the other things, where the usual ones are ticked from the start.</summary>
        static void AddMagnet(MapMark mark, string name, WorldLayout.Settings set)
        {
            mark.Fields.AddRange(MagnetFields(name));
            mark.Values[Magnet.Moved] = Magnet.Moves(name, set) ? "1" : "";
            mark.Values[Magnet.Sparkle] = set[Magnet.Sparkle];
        }

        // ---- a selection

        List<WorldLayout.PlacedThing> ThingsIn(Rectangle box)
        {
            return World == null ? new List<WorldLayout.PlacedThing>() : World.Things.Where(t => t.Room == HereId && box.Contains(t.X, t.Y)).ToList();
        }

        void AskMagnet()
        {
            if (ShowsOriginal) { statusText.Text = "This is the original map. F6 goes back to yours."; return; }
            if (!NeedSelection()) return;
            Board();
            MagnetMenu().Show(MousePosition);
        }

        ContextMenuStrip MagnetMenu()
        {
            var menu = new ContextMenuStrip();
            Func<string, Action, ToolStripItem> add = (text, act) => menu.Items.Add(text, null, (s, e) => TryPlace(act));
            var box = selection;
            var things = ThingsIn(box).Where(t => Magnet.CanMove(t.Name) && !Magnet.IsMade(t.Name)).ToList();
            var shine = ThingsIn(box).Where(t => Magnet.CanSparkle(t.Name)).ToList();
            Func<List<WorldLayout.PlacedThing>, string> count = l => l.Count == 1 ? Thing.NameOf(l[0]) : l.Count + " things in it";
            if (things.Any(t => !Magnet.Moves(t.Name, t.Set))) add("Magnetable: " + count(things), () => TickThings(things, Magnet.Moved, true));
            if (things.Any(t => Magnet.Moves(t.Name, t.Set))) add("Not magnetable: " + count(things), () => TickThings(things, Magnet.Moved, false));
            if (shine.Any(t => t.Set[Magnet.Sparkle] != "1")) add("Always sparkles: " + count(shine), () => TickThings(shine, Magnet.Sparkle, true));
            if (shine.Any(t => t.Set[Magnet.Sparkle] == "1")) add("Doesn't always sparkle: " + count(shine), () => TickThings(shine, Magnet.Sparkle, false));
            if (menu.Items.Count > 0) menu.Items.Add(new ToolStripSeparator());
            foreach (var shape in StoryFields.PieceShapes)
            {
                var way = shape;
                add("The drawn tiles: a " + char.ToLower(way.Value[0]) + way.Value.Substring(1), () =>
                {
                    string no = MakePiece(box, way.Key, "");
                    statusText.Text = no ?? "Link can lift these " + box.Width + " by " + box.Height + " tiles with the Magnet now. \"Place things\" shows the piece and its settings.";
                });
            }
            return menu;
        }

        void TickThings(List<WorldLayout.PlacedThing> things, string key, bool on)
        {
            OnMarks(() => EditDetails("magnet " + strokes++, w => { foreach (var t in things) t.Set[key] = key == Magnet.Moved ? Magnet.SettingFor(t.Name, on) : on ? "1" : ""; }));
            statusText.Text = (things.Count == 1 ? Thing.NameOf(things[0]) : things.Count + " things") + (key == Magnet.Moved ? (on ? ": magnetable now." : ": no longer magnetable.") : on ? ": always sparkling now." : ": no longer always sparkling.");
        }

        /// <summary>Puts a piece for the Magnet over drawn tiles. Says what is wrong if that can't be.</summary>
        string MakePiece(Rectangle box, string shape, string leaves)
        {
            string large = Magnet.TooLarge(box.Width, box.Height);
            if (large != null) return large;
            if (currentRoom.GroundIsPicture) return "This room is one large picture, so nothing can be lifted off it.";
            if (box.X < 0 || box.Y < 0 || box.Right > currentRoom.roomSize.X || box.Bottom > currentRoom.roomSize.Y) return "A piece for the Magnet has to be inside the room with all its tiles.";
            var board = Board();
            var over = World.Things.FirstOrDefault(t => t.Room == HereId && t.Name == Magnet.Tiles && WorldWindow.AreaOf(t).IntersectsWith(box) && t.Set["phase"] == "");
            if (over != null && WorldWindow.AreaOf(over) != box) return "Another piece for the Magnet is already there. Remove that one first.";
            var there = World.Things.LastOrDefault(t => t.Room == HereId && t.X == box.X && t.Y == box.Y);
            if (there != null && there != over) return Thing.NameOf(there) + " is on the first tile of the piece, at the top left. Move it first.";
            board.PutStory(currentArea, currentRoom.Index, box.Location, Magnet.Tiles, s =>
            {
                s["shape"] = shape;
                s["w"] = box.Width.ToString(CultureInfo.InvariantCulture);
                s["h"] = box.Height.ToString(CultureInfo.InvariantCulture);
                s["leaves"] = leaves;
            });
            mapGridBox.Invalidate();
            return null;
        }

        // ---- a stamp

        /// <summary>For each stroke that placed a magnetable stamp, how many steps the World board had then. Undo takes both back together.</summary>
        readonly Dictionary<Stroke, int> magnetSteps = new Dictionary<Stroke, int>();

        void AskStampMagnet()
        {
            var stamp = PickedStamp;
            if (stamp == null) { statusText.Text = "Pick a stamp in the list first."; return; }
            if (gameStamps) { statusText.Text = "This one belongs to the game's list. Right-click it and pick \"Copy to my stamps\" to have your own."; return; }
            var menu = new ContextMenuStrip();
            foreach (var shape in new[] { new KeyValuePair<string, string>("", "Not magnetable") }.Concat(StoryFields.PieceShapes))
            {
                var way = shape;
                ((ToolStripMenuItem)menu.Items.Add(way.Key == "" ? way.Value : "Magnetable: a " + char.ToLower(way.Value[0]) + way.Value.Substring(1), null, (s, e) => TryPlace(() => SetStampMagnet(way.Key)))).Checked = stamp.Magnet == way.Key;
            }
            menu.Show(MousePosition);
        }

        void SetStampMagnet(string shape)
        {
            var stamp = PickedStamp;
            string large = shape == "" ? null : Magnet.TooLarge(stamp.W, stamp.H);
            if (large != null) { statusText.Text = large; return; }
            var all = Stamp.Load();
            foreach (var s in all.Where(s => s.Name == stamp.Name)) s.Magnet = shape;
            if (!TryStamps(() => Stamp.Save(all))) return;
            FillStamps(stamp.Name);
            statusText.Text = shape == "" ? "\"" + stamp.Name + "\" is a plain stamp again. What you already placed with it stays magnetable."
                : "From now on, \"" + stamp.Name + "\" can be lifted with the Magnet wherever you place it. What you already placed with it stays as it is.";
        }

        /// <summary>The ground tile that is everywhere under a piece, or nothing if there are several.</summary>
        string GroundUnder(Rectangle box)
        {
            if (!HasLayer(2)) return "";
            box.Intersect(new Rectangle(0, 0, currentRoom.roomSize.X, currentRoom.roomSize.Y));
            var tiles = PointsOf(box).Select(p => currentRoom.GetTileData(2, (p.Y * currentRoom.roomSize.X + p.X) * 2)).Distinct().ToList();
            return tiles.Count == 1 && tiles[0] >= 0 && tiles[0] <= 0x7FE ? tiles[0].ToString(CultureInfo.InvariantCulture) : "";
        }

        /// <summary>A magnetable stamp was placed.</summary>
        void PlacedMagnet(Rectangle box, string shape, string leaves)
        {
            string no = null;
            try { no = MakePiece(box, shape, leaves); }
            catch (InvalidOperationException e) { no = e.Message; }
            var undo = HistoryNow().Undo;
            if (no == null && undo.Count > 0) magnetSteps[undo.Peek()] = worldWindow.UndoSteps;
            statusText.Text = no == null ? "Placed, and the Magnet can lift it. Click again for another, or right-click to stop. Ctrl + Z takes it back." : "Placed, but the Magnet can't lift it. " + no;
        }

        /// <summary>Undo or redo of a drawing takes the piece along that came with it, if nothing else changed on the World board since.</summary>
        void StepMagnet(Stroke stroke, bool redo)
        {
            int steps;
            if (worldWindow != null && magnetSteps.TryGetValue(stroke, out steps) && worldWindow.UndoSteps == (redo ? steps - 1 : steps)) worldWindow.StepBack(redo);
        }
    }
}
