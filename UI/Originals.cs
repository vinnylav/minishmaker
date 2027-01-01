using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using MinishMaker.Core;

namespace MinishMaker.UI
{
    /// <summary>Something that a room of the original game holds. Our build leaves these out unless they are put back.</summary>
    public class Original
    {
        public int X, Y; // pixels in the room
        public int List, Number; // where the room keeps it
        public int Copy;         // 0 is the one that the room has, and copies count from 1
        public string Slot { get { return Copy == 0 ? Number.ToString() : Number + "+" + Copy; } }
        public ObjectData Data;
        public string Name, Keep; // Keep is the matching entry of Thing.All, if there is one
        public char Kind;         // E enemy, O object, P person

        /// <summary>Where it is in the user's world: its own place, unless it was moved.</summary>
        public Point PlaceIn(WorldLayout world, string room)
        {
            var own = world == null ? null : world.PeekOwn(room, List, Slot);
            return own == null || own["x"] == "" ? new Point(X, Y) : new Point(int.Parse(own["x"]), int.Parse(own["y"]));
        }

        /// <summary>Whether it is in the built game: when it was put back, or when the room keeps everything it had.</summary>
        public bool IsIn(WorldLayout world, string room)
        {
            if (world == null) return false;
            var own = world.PeekOwn(room, List, Slot);
            if (own != null && own["in"] != "") return own["in"] == "1";
            WorldLayout.Settings setup;
            return world.Setups.TryGetValue(room, out setup) && setup["keep"] == "1";
        }

        /// <summary>Whether its mark was hidden. What is in the built game always shows.</summary>
        public bool HiddenIn(WorldLayout world, string room)
        {
            var own = world == null ? null : world.PeekOwn(room, List, Slot);
            return own != null && own["hide"] == "1" && !IsIn(world, room);
        }

        /// <summary>The marks of a room: what it holds, without the hidden ones, and the copies that were made.</summary>
        public static List<Original> Shown(List<Original> all, WorldLayout world, string room)
        {
            var found = all.Where(o => !o.HiddenIn(world, room)).ToList();
            if (world == null) return found;
            foreach (var key in world.Own.Keys.Where(k => k.StartsWith(room + "|") && k.Contains("+")))
            {
                var p = key.Split('|', '+');
                var from = all.FirstOrDefault(o => o.List.ToString() == p[1] && o.Number.ToString() == p[2]);
                if (from == null) continue;
                var copy = (Original)from.MemberwiseClone();
                copy.Copy = int.Parse(p[3]);
                found.Add(copy);
            }
            return found;
        }

        static readonly string[] Objects = {
            "Item on the ground", "Death fx", "Shop item", "Button", "Minish emoticon", "Pot", "Ezlo cap", "Pushed block",
            "Locked door", "Camera target", "", "Link holding item", "Chest spawner", "Unused skull", "Cracking ground", "Special fx",
            "Player clone", "Bush", "Light door", "Railtrack", "Lilypad large", "Chuchu boss particle", "Floating platform", "Gust jar particle",
            "Evil spirit", "House door ext", "Rupee object", "Great fairy", "House sign", "", "Mole mitts particle", "",
            "Smoke particle", "Dirt particle", "Figurine device", "Eye switch", "Pressure plate", "Big barrel", "Barrel inside", "Pushable statue",
            "Parallax room view", "Ambient clouds", "Flame", "Lilypad large falling", "Beanstalk", "Smoke", "Pushable rock", "Hittable lever",
            "", "Frozen flower", "Pullable mushroom", "Bollard", "Warp point", "Figurine shop machine", "Barrel spiderweb", "",
            "Jar portal", "Boss door", "White triangle effect", "Portal mushroom stalks", "Portal falling player", "Minish portal closeup", "Minish village object", "Giant leaf",
            "Fairy", "Ladder up", "Link fire", "Sword particle", "Rotating trapdoor", "Lamp particle", "Giant book ladder", "Heart container",
            "File screen objects", "Chuchu boss start particle", "Background cloud", "Chuchu boss cutscene", "Pushable furniture", "Furniture", "Minish sized entrance", "Archway",
            "Giant rock", "Giant rock2", "Special chest", "", "Pullable lever", "Minecart", "Thought bubble", "Hidden ladder down",
            "Gentari curtain", "Lava platform", "Paper", "Bed cover", "Mask", "House door int", "Whirlwind", "Block on the stairs",
            "Swordsman newsletter", "Ezlo cap flying", "Giant twig", "", "Thunderbolt", "Ladder hole", "Water drop object", "Gleerok particle",
            "Link emptying bottle", "Scene of the original game", "Cutscene misc object", "Crenel bean sprout", "Minecart door", "Object on pillar", "Mineral water source", "Minish sized archway",
            "", "Pushable grave", "Stone tablet", "Lilypad small", "Minish portal stone", "Macro crystal", "Macro leaf", "Bell",
            "Huge decoration", "Shrinking hieroglyphs", "Steam", "Pushable lever", "Huge shoes", "Object on beetle", "Mazaal object", "Pico bloom",
            "Board", "Bench", "Big vortex", "Big pushable lever", "Small ice block", "Big ice block", "Trapdoor", "Octorok boss object",
            "Huge book", "Mazaal boss object", "Cabin furniture", "Double bookshelf", "Book", "Fireplace", "Light ray", "Frozen water element",
            "Water element", "Frozen octorok", "Baker oven", "Lamp", "Wind tribe flag", "Bird", "Graveyard key", "Key stealing takkuri",
            "Guruguru bar", "Hit switch", "Huge acorn", "Vaati2 particle", "Tree hiding portal", "Lightable switch", "Tree thorns", "Fan",
            "Angry statue", "Palace archway", "", "Cloud", "Minish light", "Fireball chain", "Sanctuary stone tablet", "",
            "", "Mulldozer spawn point", "Waterfall opening", "Vaati1 portal", "Four elements", "Elements background", "Floating block", "Vaati3 arm",
            "Metal door", "Jail bars", "Fan wind", "Kinstone spark", "Japanese subtitle", "Vaati3 player object", "Vaati3 death", "Well",
            "Wind tribe teleporter", "Cucco minigame", "Gyorg boss object", "Wind crest", "Lit area", "Title screen object", "Pinwheel", "",
            "Enemy item", "Link animation",
        };
        static readonly string[] Enemies = {
            "Octorok", "Chuchu", "Leever", "Peahat", "Rollobite", "Dark nut", "Hanging seed", "Beetle",
            "Keese", "Door mimic", "Rock chuchu", "Spiny chuchu", "Cucco chick aggr", "Moldorm", "", "Moldworm",
            "Sluggula", "Pesto", "Puffstool", "Chuchu boss", "Like like", "Spear moblin", "Business scrub", "Rupee like",
            "Madderpillar", "Water drop", "Wall master", "Bomb peahat", "Spark", "Chaser", "Spiked beetle", "Sensor blade trap",
            "Helmasaur", "Falling boulder", "Bob-omb", "Wall master 2", "Gleerok", "Vaati eyes macro", "Tektite", "Wizzrobe wind",
            "Wizzrobe fire", "Wizzrobe ice", "Armos", "Eyegore", "Rope", "Small pesto", "Acro bandit", "Blade trap",
            "Keaton", "Crow", "Mulldozer", "Bombarossa", "Wisp", "Spiny beetle", "Mazaal head", "Mazaal macro",
            "Mazaal hand", "Octorok boss", "Flying pot", "Gibdo", "Octorok golden", "Tektite golden", "Rope golden", "Cloud piranha",
            "Scissors beetle", "Cucco aggr", "Stalfos", "Flying skull", "Mazaal bracelet", "Takkuri", "Bow moblin", "Lakitu",
            "Lakitu cloud", "Torch trap", "Vaati reborn enemy", "Vaati projectile", "Ball chain solider", "", "Ghini", "Vaati transfigured",
            "", "Vaati wrath", "Vaati arm", "Dust", "Vaati ball", "Octorok2", "Slime", "Mini slime",
            "Fireball guy", "Mini fireball guy", "Vaati transfigured eye", "Business scrub prologue", "Gyorg female", "Gyorg male", "Curtain", "Vaati wrath eye",
            "Gyorg child", "Gyorg female eye", "Gyorg male eye", "Gyorg female mouth", "", "Tree item", "",
        };
        static readonly string[] People = {
            "", "Gentari", "Festari", "Forest minish", "Postman", "", "Townsperson", "Kid",
            "Guard", "", "Stamp", "Maid", "Marcy", "Wheaton", "Pita", "Minish ezlo",
            "Mailbox", "Beedle", "Brocco", "Sitting person", "Pina", "Guard 1", "Maid 1", "Din",
            "Nayru", "Farore", "Sturgeon", "Tingle siblings", "Stockwell", "Talon", "Malon", "Epona",
            "Milk cart", "Ghost brothers", "Smith", "", "King daltus", "Minister potho", "", "Vaati",
            "Zelda", "Mutoh", "Carpenter", "Castor wilds statue", "Cat", "Mountain minish", "Zelda follower", "Melari",
            "Blade brothers", "Cow", "Goron", "Goron merchant", "Gorman", "Dog", "Syrup", "Rem",
            "Town minish", "Librari", "Percy", "Vaati reborn", "Moblin lady", "Librarians", "Farmers", "Carlov",
            "Dampe", "Dr left", "King gustaf", "Gina", "Simon", "Anju", "Mama", "Emma",
            "Teachers", "Wind tribespeople", "Gregal", "Mayor hagen", "Big goron", "Ezlo", "", "",
            "Clothes rack", "Picolyte bottle", "Small town minish", "Hurdy gurdy man", "Cucco", "Cucco chick", "Fusion menu npc", "Phonograph",
        };
        static readonly Dictionary<int, string> Match = new Dictionary<int, string>
        {
            { 0x030000, "octorok" },
            { 0x030001, "octorok-blue" },
            { 0x030100, "chuchu-green" },
            { 0x030101, "chuchu-red" },
            { 0x030102, "chuchu-blue" },
            { 0x030200, "leever" },
            { 0x030300, "peahat" },
            { 0x030400, "rollobite" },
            { 0x030500, "darknut" },
            { 0x030700, "beetle" },
            { 0x030800, "keese" },
            { 0x030b00, "spiny-chuchu" },
            { 0x031000, "sluggula" },
            { 0x031100, "pesto" },
            { 0x031200, "puffstool" },
            { 0x031400, "like-like" },
            { 0x031500, "moblin-spear" },
            { 0x031e00, "spiked-beetle" },
            { 0x032000, "helmasaur" },
            { 0x032200, "bob-omb" },
            { 0x032600, "tektite" },
            { 0x032700, "wizzrobe" },
            { 0x032c00, "rope" },
            { 0x033100, "crow" },
            { 0x033b00, "gibdo" },
            { 0x034000, "scissors-beetle" },
            { 0x034200, "stalfos" },
            { 0x034600, "moblin-bow" },
            { 0x034e00, "ghini" },
            { 0x060500, "pot" },
            { 0x06055f, "pot-heart" },
            { 0x06055d, "pot-bombs" },
            { 0x06055e, "pot-arrows" },
            { 0x062700, "statue" },
            { 0x060054, "rupee-1" },
            { 0x060055, "rupee-5" },
            { 0x060056, "rupee-20" },
            { 0x060057, "rupee-50" },
            { 0x060063, "heart-piece" },
            { 0x060062, "heart-container" },
        };

        public static List<Original> In(Room room)
        {
            var found = new List<Original>();
            var lists = room.OriginalLists();
            for (int which = 0; which < 3; which++)
                for (int number = 0; number < lists[which].Count; number++)
                {
                    var o = lists[which][number];
                    int type = o.objectType & 15;
                    var names = type == 3 ? Enemies : type == 6 ? Objects : type == 7 ? People : null;
                    if (names == null || o.pixelX >= room.roomSize.X * 16 || o.pixelY >= room.roomSize.Y * 16) continue;
                    if (type == 6 && o.objectId == 0x38) continue; // a pot that shrinks Link has its own orange mark
                    string keep, name = o.objectId < names.Length ? names[o.objectId] : "";
                    Match.TryGetValue(type << 16 | o.objectId << 8 | o.d1item, out keep);
                    if (name == "") name = (type == 3 ? "Unnamed enemy " : type == 6 ? "Unnamed object " : "Unnamed person ") + o.objectId.ToString("X2");
                    if (type == 6 && o.objectId == 0)
                    {
                        name = keep != null ? Thing.NameOf(keep) : MainWindow.Words((ItemType)o.d1item) + " on the ground";
                        name += o.d3 == 7 ? ", buried" : o.d3 == 8 ? ", under water" : "";
                    }
                    found.Add(new Original { List = which, Number = number, Data = o, X = o.pixelX, Y = o.pixelY, Name = name, Keep = keep, Kind = type == 3 ? 'E' : type == 6 ? 'O' : 'P' });
                }
            return found;
        }

        static readonly Color[] Colors = { Color.FromArgb(255, 72, 72), Color.FromArgb(72, 224, 255), Color.FromArgb(120, 255, 96) };

        public Color Color { get { return Colors["EOP".IndexOf(Kind)]; } }

        /// <summary>A circle with a letter: full if it is in your game, hollow if only the original game has it.</summary>
        public void Draw(Graphics g, PointF p, float r, bool isIn)
        {
            var color = Color;
            if (r < 5)
            {
                using (var fill = new SolidBrush(color)) g.FillEllipse(fill, p.X - 2, p.Y - 2, 4, 4);
                return;
            }
            using (var back = new SolidBrush(isIn ? color : Color.FromArgb(150, 0, 0, 0))) g.FillEllipse(back, p.X - r, p.Y - r, r * 2, r * 2);
            using (var pen = new Pen(isIn ? Color.Black : color, 1.5f)) g.DrawEllipse(pen, p.X - r, p.Y - r, r * 2, r * 2);
            using (var ink = new SolidBrush(isIn ? Color.Black : color))
            using (var font = new Font(FontFamily.GenericSansSerif, r * 1.35f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var middle = new StringFormat { FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip, Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(Kind.ToString(), font, ink, new RectangleF(p.X - r - 4, p.Y - r, r * 2 + 8, r * 2 + 1), middle);
        }
    }

    public partial class MainWindow
    {
        ToolStripMenuItem originalsItem;
        List<Original> originals;
        Room originalsOf;

        void SetUpOriginals()
        {
            originalsItem = new ToolStripMenuItem("What the original room has") { CheckOnClick = true, Checked = true };
            originalsItem.CheckedChanged += (s, e) => mapGridBox.Invalidate();
            viewToolStripMenuItem.DropDownItems.Add(new ToolStripSeparator());
            viewToolStripMenuItem.DropDownItems.Add(originalsItem);
            var bring = new ToolStripMenuItem("Bring back hidden marks in this room");
            bring.Click += (s, e) => TryPlace(BringBack);
            viewToolStripMenuItem.DropDownItems.Add(bring);
            viewToolStripMenuItem.DropDownOpening += (s, e) => bring.Enabled = HiddenHere().Count > 0;
            mapGridBox.MouseMove += (s, e) =>
            {
                int at = mapGridBox.HoverIndex;
                if (Linking || placePick != null || e.Button != MouseButtons.None || currentRoom == null || at < 0) return;
                if (ShowsOriginal)
                {
                    var t = HoverTile();
                    var near = t == null || !originalsItem.Checked ? new string[0] : Original.In(originalRoom).Where(o => o.X / 16 == t.Value.X && o.Y / 16 == t.Value.Y).Select(o => o.Name).Distinct().ToArray();
                    if (near.Length > 0) statusText.Text = "In the original game: " + string.Join(", ", near) + ".";
                    else if (statusText.Text.StartsWith("In the original game: ")) statusText.Text = "";
                    return;
                }
                var here = OriginalsAt(new Point(at % currentRoom.roomSize.X, at / currentRoom.roomSize.X));
                if (here.Count > 0) statusText.Text = "In the original game: " + string.Join(", ", here.Select(o => o.Name + (o.IsIn(World, HereId) ? " (in your game too)" : " (not in your game)")).Distinct()) + ". Right-click for more.";
                else if (statusText.Text.StartsWith("In the original game: ")) statusText.Text = "";
            };
        }

        List<Original> Originals()
        {
            if (currentRoom == null || !originalsItem.Checked) return new List<Original>();
            if (originalsOf != currentRoom) { originals = Original.In(currentRoom); originalsOf = currentRoom; }
            return Original.Shown(originals, World, HereId);
        }

        /// <summary>The settings of the marks that were hidden in this room.</summary>
        List<WorldLayout.Settings> HiddenHere()
        {
            return World == null || currentRoom == null ? new List<WorldLayout.Settings>() : World.Own.Where(o => o.Key.StartsWith(HereId + "|") && o.Value["hide"] != "").Select(o => o.Value).ToList();
        }

        void BringBack()
        {
            int count = HiddenHere().Count;
            if (count == 0) return;
            OnMarks(() => EditDetails("bring back " + HereId, w => { foreach (var s in HiddenHere()) s["hide"] = ""; }));
            originalsItem.Checked = true;
            statusText.Text = count + (count == 1 ? " mark is" : " marks are") + " back.";
        }

        List<Original> OriginalsAt(Point tile)
        {
            // Some stand between two tiles, and then either one will do.
            var near = new Rectangle(tile.X * 16 - 4, tile.Y * 16 - 4, 24, 24);
            return Originals().Where(o => near.Contains(PlaceOf(o))).OrderBy(o => TileOf(PlaceOf(o)) == tile ? 0 : 1).ToList();
        }

        static Point TileOf(Point pixel) { return new Point(pixel.X / 16, pixel.Y / 16); }

        string HereId { get { return WorldWindow.IdOf(currentArea, currentRoom.Index); } }

        Point PlaceOf(Original o) { return o.PlaceIn(World, HereId); }
    }

    public partial class WorldWindow
    {
        readonly Dictionary<string, List<Original>> originals = new Dictionary<string, List<Original>>();

        List<Original> OriginalsIn(WorldLayout.PlacedRoom r)
        {
            List<Original> found;
            if (originals.TryGetValue(r.Id, out found)) return found;
            var room = Loaded(r.Area, r.Room);
            return originals[r.Id] = room == null ? new List<Original>() : Original.In(room);
        }

        void DrawOriginals(Graphics g, Func<double, double, PointF> at, double z, bool live)
        {
            if (!live || !showContents.Checked || z < 2) return; // from further away they would hide the rooms
            foreach (var r in world.Rooms.Where(Visible))
            {
                PointF a = at(r.X, r.Y), b = at(r.X + r.W, r.Y + r.H);
                if (b.X < 0 || b.Y < 0 || a.X > board.Width || a.Y > board.Height) continue;
                foreach (var o in main.OriginalOn ? OriginalsIn(r) : Original.Shown(OriginalsIn(r), world, r.Id))
                {
                    var p = main.OriginalOn ? new Point(o.X, o.Y) : o.PlaceIn(world, r.Id);
                    if (p.X < r.W * 16 && p.Y < r.H * 16) o.Draw(g, at(r.X + p.X / 16.0, r.Y + p.Y / 16.0), z >= 8 ? 7 : 3, main.OriginalOn || o.IsIn(world, r.Id));
                }
            }
        }

        /// <summary>The names of what the original game has on a tile of the board.</summary>
        string OriginalNames(Point tile)
        {
            var r = !showContents.Checked || zoom < 2 ? null : world.Rooms.LastOrDefault(q => Visible(q) && q.Bounds.Contains(tile));
            return r == null ? "" : string.Join(", ", Original.Shown(OriginalsIn(r), world, r.Id).Where(o => { var p = o.PlaceIn(world, r.Id); return p.X / 16 == tile.X - r.X && p.Y / 16 == tile.Y - r.Y; })
                .Select(o => o.Name + (o.IsIn(world, r.Id) ? " (in your game too)" : " (not in your game)")).Distinct());
        }
    }
}
