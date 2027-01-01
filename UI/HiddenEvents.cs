using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using MinishMaker.Core;

namespace MinishMaker.UI
{
    /// <summary>
    /// What happens by itself in a room of the original game: events that have no place on the map, scenes, and what turns the camera.
    /// They are entities like all others, so an own| line of World.txt takes them out or puts them in.
    /// </summary>
    static class HiddenEvents
    {
        const int ObjectType = 6, PersonType = 7, EventType = 9, GreatFairy = 0x1B;

        /// <summary>How far down the room the Great Fairy of the original game draws the camera, in tiles.</summary>
        public const double FairyRows = 10.5;

        /// <summary>By their number in the game, which starts at 1.</summary>
        static readonly string[] Names =
        {
            "", "Rays of light", "Background of a tiny path", "A portal that makes Link tiny", "Caves to dig open", "A bridge that comes and goes", "A special way out",
            "Minish Village loads its pictures", "Background of a tiny path", "Background below the rafters", "Ezlo gives a hint", "A fight against several enemies", "The rolling barrel",
            "Something appears when a tile changes", "Something appears later", "A small event of this room", "The weather changes", "Something happens once several things are done",
            "Hyrule Town loads its pictures", "The signs of the houses", "Steam", "Ice, water and light of the temple", "Characters and things that come later", "An item that falls down",
            "Shadows of clouds", "Background of the palace", "Holes to fall into", "Background picture", "Rain", "Moving background", "Something happens when Link walks to a place",
            "Rails that turn", "Something that stays where it was pushed", "Tiny entrances", "Light in the dark", "The light changes", "A wall to bomb", "Flames to light", "Furniture to push",
            "Inside an Armos", "Enemies keep apart", "An unused event", "Cut grass and broken things stay that way", "Angry statues", "Stairs of clouds", "The foot of the waterfall",
            "A secret: a sound, and something opens", "Background of Vaati", "A puzzle with floor tiles", "The Goron's shop", "Vaati appears", "The bell of the town", "Inside Vaati's arm",
            "The camera turns to a place once something happens", "A sound that repeats", "The fight against Vaati begins", "Floating platforms", "Words when Link comes in"
        };
        const int CameraEvent = 53;

        public static string NameOf(ObjectData o) { return o.objectId > 0 && o.objectId < Names.Length ? Names[o.objectId] : "Unnamed event " + o.objectId.ToString("X2"); }

        static int TypeOf(ObjectData o) { return o.objectType & 15; }

        /// <summary>The events of a room that have no mark on the map.</summary>
        public static List<Original> In(Room room)
        {
            var found = new List<Original>();
            var lists = room.OriginalLists();
            for (int which = 0; which < 3; which++)
                for (int number = 0; number < lists[which].Count; number++)
                    if (TypeOf(lists[which][number]) == EventType)
                        found.Add(new Original { List = which, Number = number, Data = lists[which][number], Name = NameOf(lists[which][number]), Kind = 'V' });
            return found;
        }

        /// <summary>Whether this is a Great Fairy, who draws the camera to herself when Link comes near.</summary>
        public static bool IsFairy(ObjectData o) { return TypeOf(o) == ObjectType && o.objectId == GreatFairy; }

        /// <summary>Whether this follows a script of the original game.</summary>
        public static bool RunsScene(ObjectData o) { return (TypeOf(o) == ObjectType || TypeOf(o) == PersonType) && (o.objectSub & 0xF0) == 0x40; }

        public static bool TurnsCamera(ObjectData o)
        {
            return IsFairy(o) || TypeOf(o) == EventType && o.objectId == CameraEvent || RunsScene(o) && ScriptTurnsCamera(o.flag1 | o.flag2 << 16);
        }

        /// <summary>What someone should know before they put this in their game, or "".</summary>
        public static string About(ObjectData o)
        {
            if (IsFairy(o)) return "She can't be seen until her scene begins, but the camera goes to her when Link is near the top of the room.";
            if (!RunsScene(o)) return "";
            return "It runs a scene of the original game" + (ScriptTurnsCamera(o.flag1 | o.flag2 << 16) ? ", which also turns the camera." : ". That can stop Link, or make him walk and talk.");
        }

        /// <summary>Whether one of the original's own things says what the room does, and so belongs in the list of events too.</summary>
        public static bool ActsAlone(ObjectData o) { return TypeOf(o) == ObjectType && (RunsScene(o) || IsFairy(o)); }

        /// <summary>The scene that this runs, or null.</summary>
        public static OriginalScene SceneOf(ObjectData o) { return RunsScene(o) ? OriginalScene.Of(o.flag1 | o.flag2 << 16) : null; }

        static bool ScriptTurnsCamera(int script) { return OriginalScene.Of(script).TurnsCamera; }

        const int FairySignal = 0; // what the room has to remember before a Great Fairy rises

        /// <summary>Whether two things of a room only work together.</summary>
        public static bool GoTogether(ObjectData a, ObjectData b)
        {
            OriginalScene one = SceneOf(a), other = SceneOf(b);
            if (one != null && other != null) return one.GoesWith(other);
            if (IsFairy(b)) return one != null && one.Sets.Contains(FairySignal);
            return IsFairy(a) && other != null && other.Sets.Contains(FairySignal);
        }

        /// <summary>What objects do whose name doesn't say it.</summary>
        static readonly Dictionary<int, string> Does = new Dictionary<int, string>
        {
            { 0x03, "Link steps on it, and something in the room happens." }, { 0x08, "It opens with a small key, or once the room is solved." }, { 0x0C, "A chest appears here once something in the room is done." },
            { 0x09, "The camera can turn to this place." }, { 0x0E, "It breaks when Link stands on it for a while." }, { 0x12, "A door of light that opens later." }, { 0x13, "A piece of the rails for the mine cart." },
            { 0x14, "Link can ride on it over the water, moved by the Gust Jar." }, { 0x16, "It carries Link along a path." }, { 0x19, "The door of a house, seen from outside." }, { 0x1B, "She waits under the water, and rises once her scene begins." },
            { 0x23, "An eye that Link hits with an arrow, and something in the room happens." }, { 0x24, "Something in the room happens while enough weight is on it." }, { 0x27, "Link can push it." }, { 0x2C, "It grows once its kinstone is fused." },
            { 0x2E, "Link can push it." }, { 0x2F, "Link hits it, and something in the room changes." }, { 0x32, "Link pulls it with the Gust Jar, to fly across." }, { 0x34, "It takes Link to another warp point of the dungeon." },
            { 0x38, "Ezlo makes Link tiny here." }, { 0x39, "It opens with the big key." }, { 0x44, "It turns over when Link steps on it." }, { 0x54, "Link pulls it, and something in the room happens." }, { 0x55, "Link rides in it along the rails." },
            { 0x77, "Link can ride on it while he is tiny." }, { 0x84, "It melts when it gets hot." }, { 0x85, "It melts when it gets hot." }, { 0x86, "A trapdoor that opens later." }, { 0x93, "It can be lit." },
            { 0x99, "It shows up at a certain point of the story." }, { 0xA1, "Something in the room happens when Link hits it." }, { 0xA5, "It can be lit, and something in the room happens." }, { 0xA7, "It blows Link away." }, { 0xB0, "Water falls here until something opens it." },
            { 0xBB, "Link can fly here with the ocarina once he has found it." }, { 0xBC, "It brightens what is around it in a dark room." }
        };

        public static string WhatItDoes(ObjectData o) { string found; return TypeOf(o) == ObjectType && Does.TryGetValue(o.objectId, out found) ? found : ""; }
    }

    public partial class MainWindow
    {
        const string EventKey = "event:";
        List<Original> events;
        Room eventsOf;

        /// <summary>The events of this room, then the things that act alone although they have a mark.</summary>
        List<Original> EventsHere()
        {
            if (eventsOf != currentRoom)
            {
                events = HiddenEvents.In(currentRoom).Concat(Original.In(currentRoom).Where(o => HiddenEvents.ActsAlone(o.Data))).OrderBy(o => HiddenEvents.TurnsCamera(o.Data) ? 0 : 1).ToList();
                eventsOf = currentRoom;
            }
            return events;
        }

        static string EventKeyOf(Original o) { return EventKey + o.List + ":" + o.Number; }

        /// <summary>The part of the Room tab about what the original room does by itself.</summary>
        IEnumerable<Field> EventFields()
        {
            var all = EventsHere();
            if (all.Count == 0) { yield return Field.Note("The original room has no hidden events."); yield break; }
            yield return Field.Note("Hidden events of the original room. A tick means that it happens in your game. Some only happen at a certain point of the original story.");
            foreach (var same in all.GroupBy(o => o.Name))
            {
                int n = 0;
                foreach (var o in same)
                {
                    n++;
                    bool camera = HiddenEvents.TurnsCamera(o.Data) && o.Data.objectId != 53;
                    yield return Field.Tick(EventKeyOf(o), o.Name + (same.Count() > 1 ? " " + n : "") + (camera ? " (turns the camera)" : ""), HiddenEvents.About(o.Data));
                    var q = o;
                    if (HiddenEvents.ActsAlone(o.Data)) yield return Field.Button("Show it and what it does", () => GoToOriginal(q));
                }
            }
        }

        void EventValues(WorldLayout.Settings all)
        {
            foreach (var o in EventsHere()) all[EventKeyOf(o)] = o.IsIn(World, HereId) ? "1" : "";
        }

        /// <summary>A change on the Room tab. False if it is not about an event.</summary>
        bool ChangeEvent(string key, string value)
        {
            if (!key.StartsWith(EventKey)) return false;
            var o = EventsHere().First(q => EventKeyOf(q) == key);
            var id = HereId;
            EditDetails("event " + id + key, w => w.OwnOf(id, o.List, o.Slot)["in"] = value == "1" ? "1" : "0");
            statusText.Text = o.Name + (value == "1" ? " is in your game now." : " is not in your game now.");
            return true;
        }

        /// <summary>The fields of an original thing that turns the camera or runs a scene.</summary>
        IEnumerable<Field> AboutFields(Original o, bool isIn)
        {
            var picture = OriginalPicture.Of(o.Data, currentRoom.palettes);
            if (picture != null) yield return new Field { Kind = Field.As.Own, Key = "looks", Help = "What it looks like in the game, twice as large", Make = wide => PictureBoxOf(picture, wide) };
            var does = HiddenEvents.WhatItDoes(o.Data);
            if (does != "") yield return Field.Note(does);
            var others = Original.In(currentRoom).Where(q => (q.List != o.List || q.Number != o.Number) && HiddenEvents.GoTogether(o.Data, q.Data)).ToList();
            if (others.Count > 0)
            {
                yield return Field.Note("It only works together with:");
                foreach (var other in others)
                {
                    var q = other;
                    yield return Field.Button(q.Name + (q.IsIn(World, HereId) == isIn ? "" : isIn ? " (not in your game)" : " (in your game)"), () => GoToOriginal(q));
                }
            }
            var scene = HiddenEvents.SceneOf(o.Data);
            if (scene != null && scene.Steps.Count > 0)
            {
                var steps = scene.Steps;
                yield return Field.Note("What happens in its scene:");
                yield return new Field { Kind = Field.As.Own, Key = "steps", Make = wide => StepsBox(steps) };
            }
            var about = HiddenEvents.About(o.Data);
            if (about != "") yield return Field.Note(about);
            if (!isIn || !HiddenEvents.IsFairy(o.Data)) yield break;
            yield return new Field
            {
                Kind = Field.As.Number, Key = "camera", Label = "Camera goes to her in the top rows (0: never)", Min = 0, Max = 63, Else = Math.Ceiling(HiddenEvents.FairyRows).ToString(),
                Help = "When Link is in this many rows at the top of the room, the camera looks at her and not at him. The dashed line on the map shows where that begins."
            };
        }

        static Control PictureBoxOf(Bitmap picture, int wide)
        {
            int times = picture.Width * 2 <= wide && picture.Height <= 64 ? 2 : 1;
            var box = new Panel { Height = Math.Min(picture.Height * times, 160) + 8 };
            box.Paint += (s, e) =>
            {
                e.Graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
                e.Graphics.PixelOffsetMode = PixelOffsetMode.Half;
                e.Graphics.DrawImage(picture, new Rectangle(0, 4, picture.Width * times, picture.Height * times));
            };
            return box;
        }

        static Control StepsBox(List<string> steps)
        {
            int n = 0;
            var lines = steps.Select(s => s == "Or:" || s == "And more." ? s : ++n + ". " + s);
            return new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Height = Math.Min(280, 40 + steps.Count * 24), Text = string.Join("\r\n", lines) };
        }

        /// <summary>Shows another original thing of this room, and its properties.</summary>
        void GoToOriginal(Original o)
        {
            if (!originalsItem.Checked) originalsItem.Checked = true;
            if (o.HiddenIn(World, HereId)) EditDetails("show " + HereId + o.List + "." + o.Slot, w => w.OwnOf(HereId, o.List, o.Slot)["hide"] = "");
            var t = Inside(PlaceOf(o));
            ShowTile(t.X, t.Y);
            ShowMark("original:" + o.List + ":" + o.Slot, t);
        }

        /// <summary>A dashed line where the camera leaves Link.</summary>
        void DrawCameraLines(Graphics g)
        {
            foreach (var o in Originals().Where(q => HiddenEvents.IsFairy(q.Data) && q.IsIn(World, HereId)))
            {
                var set = World.PeekOwn(HereId, o.List, o.Slot);
                int rows;
                int y = set != null && int.TryParse(set["camera"], out rows) ? rows * 16 : (int)(HiddenEvents.FairyRows * 16);
                if (y <= 0) continue;
                y = Math.Min(y, currentRoom.roomSize.Y * 16 - 1);
                int w = currentRoom.roomSize.X * 16;
                using (var back = new Pen(Color.Black, 3)) g.DrawLine(back, 0, y, w, y);
                using (var line = new Pen(Color.Yellow, 1.5f) { DashStyle = DashStyle.Dash }) g.DrawLine(line, 0, y, w, y);
                const string words = "Camera leaves Link above this line";
                using (var font = new Font(FontFamily.GenericSansSerif, 9, FontStyle.Bold, GraphicsUnit.Pixel))
                {
                    var size = g.MeasureString(words, font);
                    using (var fill = new SolidBrush(Color.FromArgb(200, 0, 0, 0))) g.FillRectangle(fill, 2, y + 3, size.Width, size.Height);
                    g.DrawString(words, font, Brushes.Yellow, 2, y + 3);
                }
            }
        }
    }
}
