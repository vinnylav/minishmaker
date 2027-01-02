using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MinishMaker.Core;
using MinishMaker.Core.ChangeTypes;

namespace MinishMaker.UI
{
    /// <summary>Every mark on the drawing map: what it is, and how to change, move or remove it. A right-click on a mark opens its menu.</summary>
    public partial class MainWindow
    {
        class MapMark
        {
            public string Key;  // tells the marks of one tile apart
            public string Name; // starts with a capital, such as "The chest"
            public string Text; // on the map, while it is dragged
            public Color Color;
            public List<Field> Fields = new List<Field>();
            public WorldLayout.Settings Values = new WorldLayout.Settings();
            public Action<string, string> Change = (key, value) => { };
            public Action<Point> Move; // null if it can't be moved
            public string Also = ""; // what else the move did, to say so
            public Action<Point> Duplicate; // null if there can be only one
            public Action Remove;
            public string RemoveText = "Remove it";
            public List<KeyValuePair<string, Action>> More = new List<KeyValuePair<string, Action>>();
            public void Add(string text, Action act) { More.Add(new KeyValuePair<string, Action>(text, act)); }
        }

        bool marksLast;  // the newest change was to a mark and not to the drawing, so Undo is about that
        string pickHome; // the room to go back to after a place was picked in another one

        /// <summary>The marks on a tile, with the one that is drawn on top first.</summary>
        List<MapMark> MarksAt(Point t)
        {
            var found = new List<MapMark>();
            int area = currentArea, room = currentRoom.Index;
            var board = worldWindow; // while it is closed, only the room's own marks show
            if (board != null)
            {
                if (board.HasCap(area, room, t))
                {
                    var hat = new MapMark
                    {
                        Key = "cap", Name = "The hat", Text = "H", Color = Color.LimeGreen, Move = to => board.CapAt(area, room, to),
                        Remove = board.TakeCap, RemoveText = "Take it away (Link starts with it)",
                        Fields = { Field.Note("Link finds his hat here, and can climb from then on."), StoryFields.Outfit("Link's outfit from then on", "", true), OutfitButton() },
                        Change = (key, value) => EditDetails("outfit with the hat", w => w.CapOutfit = value)
                    };
                    hat.Values["outfit"] = World.CapOutfit;
                    found.Add(hat);
                }
                if (board.HasStart(area, room, t))
                {
                    var start = new MapMark
                    {
                        Key = "start", Name = "The start", Text = "S", Color = Color.DeepSkyBlue, Move = to => board.StartAt(area, room, to),
                        Fields = { Field.Note("A new game starts here."), StoryFields.StartFace, StoryFields.Outfit("Link's outfit", "He has it on from the very first moment."), OutfitButton() },
                        Change = (key, value) => EditDetails("start " + key, w => { if (key == "outfit") w.StartOutfit = value; else w.StartFace = value; }),
                        More = { new KeyValuePair<string, Action>("Cutscene that opens the game", OpeningScene) }
                    };
                    start.Values["face"] = World.StartFace;
                    start.Values["outfit"] = World.StartOutfit;
                    found.Add(start);
                }
                foreach (var l in Enumerable.Reverse(board.LinksAt(area, room, t))) found.Add(LinkMark(l));
                var thing = board.ThingAt(area, room, t);
                if (thing != null) found.Add(ThingMark(thing, t));
            }
            if (ChestAt(t) >= 0) found.Add(ChestMark(t));
            foreach (var o in OriginalsAt(t)) found.Add(OriginalMark(o, t));
            var wall = BombWalls.At(currentRoom, t);
            if (wall != null) found.Add(WallMark(wall, t));
            return found;
        }

        // ---- the kinds of marks

        MapMark LinkMark(WorldWindow.LinkEnd l)
        {
            var end = worldWindow.OtherEnd(l);
            var mark = new MapMark
            {
                Key = "link:" + l.Name + (l.Far ? ":far" : ""), Name = char.ToUpper(l.Name[0]) + l.Name.Substring(1), Text = l.Name.Split(' ').Last(),
                Color = l.Door.Ring ? Color.Gold : Color.White, Move = to => worldWindow.MoveLink(l, to), Remove = () => worldWindow.RemoveLink(l),
                Fields =
                {
                    Field.Note((l.Far ? "Its other end is in " : "It leads to ") + worldWindow.RoomName(end) + ", column " + (end.X + 1) + ", row " + (end.Y + 1) + "."),
                    Field.Tick("both", "Works both ways")
                }
            };
            mark.Values["both"] = l.Door.TwoWay ? "1" : "";
            if (HasPhases)
            {
                int phase = l.Far ? l.Door.ToPhase : l.Door.Phase;
                mark.Fields.Add(OnlyIn("Only in one phase of the room", "By the ground: in every phase where this tile is open"));
                mark.Values["phase"] = phase == 0 ? "" : phase.ToString();
            }
            mark.Change = (key, value) =>
            {
                if (key == "phase") EditDetails("phase of " + l.Name + l.Far, w => { int n; int.TryParse(value, out n); if (l.Far) l.Door.ToPhase = n; else l.Door.Phase = n; });
                else if (l.Door.TwoWay != (value == "1")) worldWindow.FlipLink(l);
            };
            mark.Add("Go to the other end", () => { ChangeRoom(end.Area, end.Room); ShowTile(end.X, end.Y); });
            mark.Add("Move the other end...", () => PickTile("Open the room where the other end goes, and click the tile. Esc cancels.", true, (area, room, to) =>
            {
                var now = worldWindow.LinksAt(currentArea, currentRoom.Index, l.Far ? new Point(l.Door.ToX, l.Door.ToY) : new Point(l.Door.FromX, l.Door.FromY)).FirstOrDefault(q => q.Name == l.Name && q.Far == l.Far);
                if (now != null) OnMarks(() => worldWindow.MoveOtherEnd(now, area, room, to));
            }));
            return mark;
        }

        MapMark ThingMark(WorldLayout.PlacedThing thing, Point t)
        {
            int area = currentArea, room = currentRoom.Index;
            var board = worldWindow;
            var mark = new MapMark
            {
                Key = "thing", Name = thing.Set["id"] != "" ? thing.Set["id"] : Thing.NameOf(thing), Text = Thing.Short(thing), Color = Thing.ColorOf(thing.Name),
                Remove = () => board.RemoveThing(thing),
                Move = to =>
                {
                    // A gate or a spot can be held by any of its tiles.
                    to = new Point(Math.Max(0, to.X + thing.X - t.X), Math.Max(0, to.Y + thing.Y - t.Y));
                    var there = board.ThingAt(area, room, to);
                    if (there != null && there != thing) throw new InvalidOperationException("Something else is already on that tile.");
                    board.MoveThing(thing, to);
                }
            };
            if (!GamePack.Objects.ContainsKey(thing.Name)) // there is one of each
                mark.Duplicate = to =>
                {
                    if (board.ThingAt(area, room, to) != null) throw new InvalidOperationException("Something else is already on that tile.");
                    if (!Thing.IsStory(thing.Name)) { board.PutThing(area, room, to, Thing.Find(thing.Name), thing.Set["there"], thing.Set["phase"], thing.Set); return; }
                    // A character gets a new name, because cutscenes call them by it.
                    board.PutStory(area, room, to, thing.Name, s =>
                    {
                        foreach (var key in thing.Set.Keys.Where(k => k != "id")) s[key] = thing.Set[key];
                        WorldLayout.ShiftPath(s, to.X - thing.X, to.Y - thing.Y);
                    });
                };
            var kind = Thing.All.FirstOrDefault(q => q.Id == thing.Name);
            if (Thing.IsStory(thing.Name) || kind == null) return mark; // the panel fills these in by itself, see ShowDetails
            mark.Fields.Add(Field.Pick("kind", kind.Enemy ? "Which enemy" : "Which object", KindsOf(kind.Enemy)));
            mark.Values["kind"] = thing.Name;
            mark.Fields.Add(StoryFields.There);
            mark.Values["there"] = thing.Set["there"];
            if (HasPhases)
            {
                mark.Fields.Add(OnlyIn("Only in one phase of the room"));
                mark.Values["phase"] = thing.Set["phase"];
            }
            bool once = WorldTables.Items.ContainsKey(thing.Name); // food and the like come back, so those have no signal
            if (once)
            {
                mark.Fields.Add(StoryFields.Turns(StoryFields.Takes));
                mark.Values["sets"] = thing.Set["sets"];
            }
            if (ItemSpots.CanBe(thing.Name))
            {
                mark.Fields.AddRange(SpotFields(thing.Set));
                mark.Values[ItemSpots.Never] = thing.Set[ItemSpots.Never];
            }
            AddMagnet(mark, thing.Name, thing.Set);
            mark.Change = (key, value) => { if (key == Magnet.Moved) EditDetails(key + " " + thing.X + "," + thing.Y, w => thing.Set[key] = Magnet.SettingFor(thing.Name, value == "1")); else if (key == ItemSpots.Never || key == "sets" || key == Magnet.Sparkle) EditDetails(key + " " + thing.X + "," + thing.Y, w => thing.Set[key] = value); else board.PutThing(area, room, new Point(thing.X, thing.Y), Thing.Find(key == "kind" ? value : thing.Name), key == "there" ? value : thing.Set["there"], key == "phase" ? value : thing.Set["phase"]); };
            return mark;
        }

        static KeyValuePair<string, string>[] KindsOf(bool enemy)
        {
            return Thing.All.Where(q => q.Enemy == enemy).Select(q => new KeyValuePair<string, string>(q.Id, q.Name)).ToArray();
        }

        MapMark ChestMark(Point t)
        {
            var holds = (ItemType)currentRoom.GetChestData()[ChestAt(t)].itemId;
            var items = ChestItems.SelectMany(g => g.Value).Select(i => new KeyValuePair<string, string>(i.ToString(), Words(i))).ToList();
            if (!items.Any(i => i.Key == holds.ToString())) items.Insert(0, new KeyValuePair<string, string>(holds.ToString(), Words(holds)));
            var mark = new MapMark
            {
                Key = "chest", Name = "The chest", Text = "C", Color = Color.SaddleBrown, Move = to => MoveChest(t, to), Remove = () => RemoveChest(t),
                Duplicate = to => { if (ChestAt(to) >= 0) throw new InvalidOperationException("There is already a chest on that tile."); PutChest(to, holds); },
                Fields = { Field.Pick("item", "Holds", items.ToArray()), StoryFields.Turns(StoryFields.Opens) }
            };
            mark.Values["item"] = holds.ToString();
            mark.Values["sets"] = SignalAt(t.X, t.Y);
            int place = t.Y << 6 | t.X;
            if (ChestsInGame)
            {
                mark.Fields.AddRange(SpotFields(ChestNumbers.NumberAt(HereId, place)));
                mark.Values[ItemSpots.Never] = ChestNumbers.NeverAt(HereId, place) ? "1" : "";
            }
            mark.Change = (key, value) =>
            {
                if (key == "sets")
                {
                    if (!ChestsInGame) ChestsChanged(); // the chests of the original room are only in the game once something about them was changed
                    SetSignalAt(t.X, t.Y, value);
                    return;
                }
                if (key != ItemSpots.Never) { PutChest(t, (ItemType)Enum.Parse(typeof(ItemType), value)); return; }
                MatchChests();
                ChestNumbers.SetNever(HereId, place, value == "1");
                Board().Touch();
            };
            return mark;
        }

        MapMark OriginalMark(Original o, Point t)
        {
            int area = currentArea, room = currentRoom.Index;
            var id = HereId;
            var at = PlaceOf(o);
            bool isIn = o.IsIn(World, id), moved = at != new Point(o.X, o.Y);
            var name = "original " + id + o.List + "." + o.Slot;
            bool copy = o.Copy > 0;
            Action<string, Action<WorldLayout.Settings>> edit = (what, act) => { EditDetails(name + what, w => act(w.OwnOf(id, o.List, o.Slot))); if (worldWindow != null) ShowDetails(); };
            Action<bool> put = on => { edit(on ? "in" : "out", s => { s["in"] = on ? "1" : "0"; s["hide"] = ""; }); statusText.Text = o.Name + (on ? " is in your game now." : " is not in your game now."); };
            var mark = new MapMark { Key = "original:" + o.List + ":" + o.Slot, Name = o.Name, Text = o.Kind.ToString(), Color = o.Color };
            mark.Move = to =>
            {
                // It keeps its place within the tile. Moving something means that it should be there.
                int x = at.X + (to.X - t.X) * 16, y = at.Y + (to.Y - t.Y) * 16;
                x = Math.Max(0, Math.Min(currentRoom.roomSize.X * 16 - 1, x));
                y = Math.Max(0, Math.Min(currentRoom.roomSize.Y * 16 - 1, y));
                mark.Also = isIn ? "" : " It is in your game now.";
                edit("move" + x + "," + y, s => { s["x"] = x.ToString(); s["y"] = y.ToString(); s["in"] = "1"; });
            };
            mark.Duplicate = to =>
            {
                int number = Enumerable.Range(1, 999).First(n => World == null || World.PeekOwn(id, o.List, o.Number + "+" + n) == null);
                if (World != null && World.Own.Keys.Count(k => k.StartsWith(id + "|") && k.Contains("+")) >= MaxCopies) throw new InvalidOperationException("A room can have " + MaxCopies + " copies of original things at most.");
                EditDetails(name + "copy" + number, w =>
                {
                    var s = w.OwnOf(id, o.List, o.Number + "+" + number);
                    s["in"] = "1";
                    s["x"] = Math.Max(0, Math.Min(currentRoom.roomSize.X * 16 - 1, at.X + (to.X - t.X) * 16)).ToString();
                    s["y"] = Math.Max(0, Math.Min(currentRoom.roomSize.Y * 16 - 1, at.Y + (to.Y - t.Y) * 16)).ToString();
                });
            };
            mark.Values["in"] = isIn ? "1" : "";
            mark.Fields.Add(Field.Note(copy ? "This is a copy of something from the original game." : "This is from the original game. " + (isIn ? "A filled circle is in your game." : "A hollow circle is not in your game.")));
            if (!copy) mark.Fields.Add(Field.Tick("in", "In my game"));
            mark.Fields.AddRange(AboutFields(o, isIn));
            var set = World == null ? null : World.PeekOwn(id, o.List, o.Slot);
            mark.Values["camera"] = set == null ? "" : set["camera"];
            if (o.Kind == 'P')
            {
                mark.Fields.Add(Field.Note("Characters keep their original words and habits, and some only show up at a certain point of the original story."));
                var look = People.LookOf(o.Data.objectId, o.Data.d1item);
                if (look != null)
                    mark.Add("Give them my own words", () =>
                    {
                        var place = Inside(at);
                        Free(place);
                        Board().PutStory(area, room, place, "person", s => s["look"] = look);
                        worldWindow.LeaveOut(id, o);
                        ShowMark("thing", place);
                        statusText.Text = "This one is yours now. Write what they say in the panel beside the map.";
                    });
            }
            else
            {
                mark.Fields.Add(Field.Pick("kind", "Change it into", new[] { new KeyValuePair<string, string>("", "Leave it as it is") }.Concat(KindsOf(o.Kind == 'E')).ToArray()));
                if (o.Kind == 'O') mark.Fields.Add(Field.Note("Some objects only work together with others of their room, or at a certain point of the original story."));
            }
            if (isIn && o.Kind == 'O' && o.Data.objectId == 0 && o.Data.flag2 != 0) // an item that Link takes once
            {
                var now = World == null ? null : World.PeekOwn(id, o.List, o.Slot);
                if (o.Data.flag2 < 0x100) // else it isn't the room that remembers it
                {
                    mark.Fields.Add(StoryFields.Turns(StoryFields.Takes));
                    mark.Values["sets"] = now == null ? "" : now["sets"];
                }
                mark.Fields.AddRange(SpotFields(now == null ? new WorldLayout.Settings() : now));
                mark.Values[ItemSpots.Never] = now == null ? "" : now[ItemSpots.Never];
            }
            if (isIn && o.Kind == 'O')
            {
                var now = set ?? new WorldLayout.Settings();
                bool usual = Magnet.OriginalIsUsual(o.Data.objectId, o.Data.d1item);
                if (Magnet.OriginalCanMove(o.Data.objectId))
                {
                    mark.Fields.Add(Field.Tick(Magnet.Moved, "Magnetable", AboutMagnet));
                    mark.Values[Magnet.Moved] = now[Magnet.Moved] == "1" || (usual && now[Magnet.Moved] != "0") ? "1" : "";
                }
                mark.Fields.Add(Field.Tick(Magnet.Sparkle, "Always sparkles", StoryFields.AboutSparkle));
                mark.Values[Magnet.Sparkle] = now[Magnet.Sparkle];
            }
            mark.Change = (key, value) =>
            {
                if (key == Magnet.Moved) { edit(key, s => s[key] = (value == "1") == Magnet.OriginalIsUsual(o.Data.objectId, o.Data.d1item) ? "" : value == "1" ? "1" : "0"); return; }
                if (key == Magnet.Sparkle) { edit(key, s => s[key] = value); return; }
                if (key == ItemSpots.Never || key == "sets") { edit(key, s => s[key] = value); return; }
                if (key == "in") { put(value == "1"); return; }
                if (key == "camera") { edit("camera", s => s["camera"] = value); return; }
                if (value == "") return;
                var place = Inside(at);
                Free(place);
                Board().PutThing(area, room, place, Thing.Find(value));
                worldWindow.LeaveOut(id, o);
                ShowMark("thing", place);
            };
            if (moved && !copy) mark.Add("Put it back where it was", () => edit("back", s => s["x"] = s["y"] = ""));
            if (copy) mark.Remove = () => { EditDetails(name + "gone", w => w.Own.Remove(id + "|" + o.List + "|" + o.Slot)); ShowDetails(); statusText.Text = "The copy is gone."; };
            else if (isIn) { mark.Remove = () => put(false); mark.RemoveText = "Take it out of my game"; }
            else
            {
                mark.More.Insert(0, new KeyValuePair<string, Action>("Put it in my game", () => put(true)));
                mark.Add("Hide this mark", () => { edit("hide", s => s["hide"] = "1"); statusText.Text = o.Name + ": mark hidden. View > \"Bring back hidden marks in this room\" shows it again."; });
            }
            return mark;
        }

        const int MaxCopies = 20; // in one room

        Point Inside(Point pixel) { return new Point(Math.Min(pixel.X / 16, currentRoom.roomSize.X - 1), Math.Min(pixel.Y / 16, currentRoom.roomSize.Y - 1)); }

        /// <summary>Something of the original game turns into a thing of its own, which must not push another one away.</summary>
        void Free(Point t)
        {
            if (Board().ThingAt(currentArea, currentRoom.Index, t) != null) throw new InvalidOperationException("Something else is already on that tile. Move one of them first.");
        }

        MapMark WallMark(BombWalls.Wall wall, Point t)
        {
            var looks = BombWalls.Looks(currentRoom);
            int now = currentRoom.GetTileData(wall.Layer, (wall.Y * currentRoom.roomSize.X + wall.X) * 2);
            var mark = new MapMark
            {
                Key = "wall", Name = "Bombable wall", Text = "X", Color = Color.FromArgb(255, 72, 72),
                Move = to => MoveWall(wall, new Point(to.X + wall.X - t.X, to.Y + wall.Y - t.Y)),
                Duplicate = to => MoveWall(wall, new Point(to.X + wall.X - t.X, to.Y + wall.Y - t.Y), true), Remove = () => MoveWall(wall, null), RemoveText = "Make it a plain wall",
                Fields = { Field.Note("Link opens this wall with a bomb. It is drawn with tiles, so Undo brings it back while \"Place things\" is off."), StoryFields.Turns("Bombing it turns on this signal") }
            };
            mark.Values["sets"] = SignalAt(wall.X, wall.Y);
            mark.Change = (key, value) => SetSignalAt(wall.X, wall.Y, value);
            if (wall.Layer == 2 && looks.Contains(now))
            {
                mark.Fields.Add(Field.Pick("look", "Look", looks.Select((c, i) => new KeyValuePair<string, string>(c.ToString(), "Look " + (i + 1))).ToArray()));
                mark.Values["look"] = now.ToString();
                mark.Change = (key, value) => { if (key == "sets") SetSignalAt(wall.X, wall.Y, value); else PutWall(new Point(wall.X, wall.Y), int.Parse(value)); };
                mark.Add("Hide an entrance behind it", () => { Board(); BeginLink(new Point(wall.X, wall.Y), false); });
            }
            return mark;
        }

        /// <summary>Moves the six tiles of a bombable wall. The wall beside it fills the gap. Without a place, the wall just goes, and a copy leaves it standing.</summary>
        void MoveWall(BombWalls.Wall wall, Point? to, bool copy = false)
        {
            int w = currentRoom.roomSize.X, h = currentRoom.roomSize.Y;
            var across = new Size(wall.Front.Y != 0 ? 1 : 0, wall.Front.Y != 0 ? 0 : 1);
            Func<Point, bool> fits = p => p.X >= 0 && p.Y >= 0 && p.X < w && p.Y < h;
            Func<Point, int, int, Point> at = (middle, side, deep) => new Point(middle.X + across.Width * side - wall.Front.X * deep, middle.Y + across.Height * side - wall.Front.Y * deep);
            var from = new Point(wall.X, wall.Y);
            var cells = new[] { 0, 1 }.SelectMany(deep => new[] { -1, 0, 1 }.Select(side => new Point(side, deep))).ToList();
            if (to != null && !cells.All(c => fits(at(to.Value, c.X, c.Y)))) throw new InvalidOperationException("The wall doesn't fit there. It is three tiles wide and two deep.");
            Func<Point, int> read = p => currentRoom.GetTileData(wall.Layer, (p.Y * w + p.X) * 2);
            int beside = fits(at(from, -2, 0)) && fits(at(from, -2, 1)) ? -2 : 2;
            var tiles = cells.Select(c => read(at(from, c.X, c.Y))).ToList();
            var plain = cells.Select(c => fits(at(from, beside, c.Y)) ? read(at(from, beside, c.Y)) : read(at(from, c.X, c.Y))).ToList();
            EndStroke();
            BeginStroke();
            Action<Point, List<int>> write = (middle, with) =>
            {
                for (int i = 0; i < cells.Count; i++) { var p = at(middle, cells[i].X, cells[i].Y); currentRoom.SetTileData(wall.Layer, (p.Y * w + p.X) * 2, with[i]); }
            };
            if (!copy) write(from, plain);
            if (to != null) write(to.Value, tiles);
            WallDrawn(wall.Layer);
            if (!copy) MoveSignal(from, to);
        }

        // ---- the signals of chests and bombable walls, which the World board keeps by their tile

        string SignalAt(int x, int y) { return World == null ? "" : World.OpenedAt(HereId, x, y); }

        void SetSignalAt(int x, int y, string signal) { EditDetails("opened " + HereId + " " + x + "," + y, w => w.SetOpened(HereId, x, y, signal)); }

        /// <summary>A chest or wall that moves takes its signal along, and without a place the signal goes too.</summary>
        void MoveSignal(Point from, Point? to)
        {
            var signal = SignalAt(from.X, from.Y);
            if (signal == "" || to == from) return;
            EditDetails("move signal " + from + to, w =>
            {
                w.SetOpened(HereId, from.X, from.Y, "");
                if (to != null) w.SetOpened(HereId, to.Value.X, to.Value.Y, signal);
            });
        }

        // ---- the menu of a right-click

        /// <summary>The menu of the marks on a tile, or null if there are none.</summary>
        public ContextMenuStrip MarkMenu(Point t)
        {
            var marks = MarksAt(t);
            if (marks.Count == 0) return null;
            var menu = new ContextMenuStrip();
            foreach (var m in marks)
            {
                var to = menu.Items;
                if (marks.Count > 1) { var sub = new ToolStripMenuItem(m.Name); menu.Items.Add(sub); to = sub.DropDownItems; }
                else { menu.Items.Add(new ToolStripMenuItem(m.Name) { Enabled = false }); menu.Items.Add(new ToolStripSeparator()); }
                AddMark(to, m, t);
            }
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Draw with the tile below it", null, (s, e) => TryPlace(() => TakeTile(t.Y * currentRoom.roomSize.X + t.X)));
            menu.Items.Add("Put something else here...", null, (s, e) => TryPlace(() => PlaceMenu(t).Show(MousePosition)));
            return menu;
        }

        void AddMark(ToolStripItemCollection to, MapMark mark, Point t)
        {
            Action<string, Action> add = (text, act) => to.Add(text, null, (s, e) => TryPlace(() => OnMarks(act)));
            add("Properties", () => ShowMark(mark.Key, t));
            if (mark.Move != null) add("Move it...", () => MoveMark(mark, t));
            if (mark.Duplicate != null) add("Duplicate it...", () => DuplicateMark(mark, t));
            foreach (var m in mark.More) add(m.Key, m.Value);
            if (mark.Remove != null) add(mark.RemoveText, mark.Remove);
        }

        /// <summary>Does something with a mark, and sees whether Undo has to take it back on the World board.</summary>
        void OnMarks(Action act)
        {
            var was = worldWindow == null ? 0 : worldWindow.UndoSteps;
            act();
            if (worldWindow != null && worldWindow.UndoSteps != was) marksLast = true;
        }

        void MoveMark(MapMark mark, Point t)
        {
            PickTile(mark.Name + ": click where it goes. Esc cancels.", false, (area, room, to) =>
            {
                var now = MarksAt(t).FirstOrDefault(m => m.Key == mark.Key); // an undo may have read the board anew since
                if (now != null) OnMarks(() => Moved(now, to));
            });
        }

        void DuplicateMark(MapMark mark, Point t)
        {
            PickTile(mark.Name + ": click where the copy goes. Esc cancels.", false, (area, room, to) =>
            {
                var now = MarksAt(t).FirstOrDefault(m => m.Key == mark.Key);
                if (now == null) return;
                OnMarks(() => now.Duplicate(to));
                mapGridBox.SelectedIndex = to.Y * currentRoom.roomSize.X + to.X;
                var kind = mark.Key.Split(':', '+')[0];
                var made = MarksAt(to).LastOrDefault(m => m.Key.Split(':', '+')[0] == kind && (kind != "original" || m.Key.Contains("+")));
                if (placeButton.Checked && made != null) ShowMark(made.Key, to);
                statusText.Text = mark.Name + " copied to column " + (to.X + 1) + ", row " + (to.Y + 1) + ".";
            });
        }

        /// <summary>Moves a mark, and keeps its properties in view.</summary>
        void Moved(MapMark mark, Point to)
        {
            mark.Move(to);
            mapGridBox.SelectedIndex = to.Y * currentRoom.roomSize.X + to.X;
            if (placeButton.Checked) ShowMark(mark.Key, to);
            statusText.Text = mark.Name + " moved to column " + (to.X + 1) + ", row " + (to.Y + 1) + "." + mark.Also;
        }

        /// <summary>Waits for a click on the map. Away means that it may be in another room.</summary>
        void PickTile(string say, bool away, Action<int, int, Point> then)
        {
            var home = HereId;
            pickHome = home;
            statusText.Text = say;
            placePick = (area, room, t) =>
            {
                if (!away && WorldWindow.IdOf(area, room) != home) { statusText.Text = "That is another room. Click a tile in " + home + ", or press Esc."; return; }
                GoHome(home);
                placePick = null;
                then(area, room, t);
                if (away) { statusText.Text = "Column " + (t.X + 1) + ", row " + (t.Y + 1) + " in " + WorldWindow.IdOf(area, room) + " picked."; ShowDetails(); }
            };
            mapGridBox.Invalidate();
        }

        // ---- its properties

        MapMark DetailMark
        {
            get { return detailTile == null || currentRoom == null || detailRoom != HereId ? null : MarksAt(detailTile.Value).FirstOrDefault(m => m.Key == detailKey); }
        }

        /// <summary>Shows the properties of a mark in the panel beside the map.</summary>
        void ShowMark(string key, Point t)
        {
            FinishDetails();
            Board();
            if (detailRoom != HereId) { detailRoom = HereId; sceneName = null; stepAt = 0; }
            detailTile = t;
            detailKey = key;
            if (!placeButton.Checked) placeButton.Checked = true;
            detailTabs.SelectedIndex = 0;
            ShowDetails();
        }

        /// <summary>The buttons below the fields: what the menu of the mark has.</summary>
        IEnumerable<Field> ButtonsOf(MapMark mark, Point t)
        {
            if (mark.Move != null) yield return Field.Button("Move it...", () => MoveMark(mark, t));
            if (mark.Duplicate != null) yield return Field.Button("Duplicate it...", () => DuplicateMark(mark, t));
            foreach (var m in mark.More) yield return Field.Button(m.Key, m.Value);
            if (mark.Remove != null) yield return Field.Button(mark.RemoveText, mark.Remove);
        }
    }

    public partial class WorldWindow
    {
        /// <summary>Something outside the board changed that is saved with it.</summary>
        public void Touch() { dirty = true; }

        public int UndoSteps { get { return undo.Count; } }

        public string RoomName(Spot s) { return NameOf(new WorldLayout.PlacedRoom { Area = s.Area, Room = s.Room }); }

        public void MoveOtherEnd(LinkEnd l, int area, int room, Point t)
        {
            var id = PlaceRoom(area, room).Id;
            var d = l.Door;
            if (l.Far ? d.To == id && d.ToX == t.X && d.ToY == t.Y : d.From == id && d.FromX == t.X && d.FromY == t.Y) throw new InvalidOperationException("Both ends can't be on the same tile.");
            Remember();
            if (l.Far) { d.From = id; d.FromX = t.X; d.FromY = t.Y; }
            else { d.To = id; d.ToX = t.X; d.ToY = t.Y; }
            Changed();
        }

        /// <summary>Leaves out something of the original room, as part of the change before it: something else took its place.</summary>
        public void LeaveOut(string room, Original o)
        {
            if (o.Copy > 0) world.Own.Remove(room + "|" + o.List + "|" + o.Slot);
            else world.OwnOf(room, o.List, o.Slot)["in"] = "0";
            Changed();
        }
    }
}
