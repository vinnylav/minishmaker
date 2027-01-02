using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace MinishMaker.UI
{
    /// <summary>The enemies and objects that our build can put in a room. The ids match tools/hack/things.py.</summary>
    public class Thing
    {
        public string Id, Name, Group;
        public bool Enemy;
        public bool Lasting { get { return Group == Hazards; } } // Link can't beat it, see HackIsFoe in the game's source
        const string Hazards = "Hazards (nothing beats them)";

        public const int MaxEnemies = 12, MaxObjects = 30, MaxStory = 24; // in one room

        static IEnumerable<Thing> Make(bool enemy, string group, params string[] pairs)
        {
            for (int i = 0; i < pairs.Length; i += 2)
                yield return new Thing { Id = pairs[i], Name = pairs[i + 1], Group = group, Enemy = enemy };
        }

        static readonly List<Thing> Ready = Make(true, "Easy",
                "octorok", "Octorok", "octorok-blue", "Blue octorok", "chuchu-green", "Green chuchu", "chuchu-red", "Red chuchu", "chuchu-blue", "Blue chuchu",
                "keese", "Keese", "crow", "Crow", "rope", "Rope", "beetle", "Beetle", "sluggula", "Sluggula", "leever", "Leever", "tektite", "Tektite",
                "slime", "Slime")
            .Concat(Make(true, "Tricky",
                "peahat", "Peahat", "rollobite", "Rollobite", "pesto", "Pesto", "puffstool", "Puffstool", "spiny-chuchu", "Spiny chuchu",
                "spiked-beetle", "Spiked beetle", "helmasaur", "Helmasaur", "bob-omb", "Bob-omb", "like-like", "Like Like",
                "rock-chuchu", "Rock chuchu", "moldorm", "Moldorm", "moldworm", "Moldworm", "small-pesto", "Small pesto", "bomb-peahat", "Peahat with bombs",
                "spiny-beetle", "Spiny beetle under a bush", "spiny-beetle-rock", "Spiny beetle under a rock", "bombarossa", "Bombarossa (blows up)",
                "mulldozer", "Mulldozer", "mulldozer-blue", "Blue mulldozer", "cloud-piranha", "Cloud piranha", "flying-pot", "Pot that flies at Link",
                "flying-skull", "Skull that flies at Link", "lakitu", "Lakitu", "takkuri", "Takkuri (steals rupees)", "acro-bandits", "Acro-bandits",
                "rupee-like-green", "Rupee Like, green", "rupee-like-blue", "Rupee Like, blue", "rupee-like-red", "Rupee Like, red", "fireball-guy", "Fireball guy"))
            .Concat(Make(true, "Strong",
                "moblin-spear", "Moblin with a spear", "moblin-bow", "Moblin with a bow", "stalfos", "Stalfos", "gibdo", "Gibdo", "ghini", "Ghini",
                "wizzrobe", "Wizzrobe", "scissors-beetle", "Scissors beetle", "darknut", "Darknut",
                "wizzrobe-fire", "Fire wizzrobe", "wizzrobe-ice", "Ice wizzrobe", "armos", "Armos", "eyegore", "Eyegore (shoot its eye)", "keaton", "Keaton",
                "octorok-golden", "Golden octorok", "tektite-golden", "Golden tektite", "rope-golden", "Golden rope", "ball-chain-soldier", "Soldier with a ball and chain",
                "darknut-red", "Red darknut", "darknut-black", "Black darknut"))
            .Concat(Make(true, Hazards, "spark", "Spark", "chaser", "Spiked block that charges", "wisp-red", "Red wisp", "wisp-blue", "Blue wisp"))
            .Concat(Make(false, "Pots and blocks",
                "pot", "Pot", "pot-heart", "Pot with a heart", "pot-bombs", "Pot with bombs", "pot-arrows", "Pot with arrows", "statue", "Statue"))
            .Concat(Make(false, "Lying on the ground (once)",
                "rupee-1", "Green rupee", "rupee-5", "Blue rupee", "rupee-20", "Red rupee", "rupee-50", "Big rupee (50)",
                "rupee-100", "Big blue rupee (100)", "rupee-200", "Big red rupee (200)",
                "heart-piece", "Piece of heart", "heart-container", "Heart container", "breath-seed", "Breath Seed (one more section of stamina)"))
            .Concat(Make(false, "Keys, maps and compasses (once)",
                "small-key", "Small key", "big-key", "Big key", "dungeon-map", "Dungeon map", "compass", "Compass"))
            .Concat(Make(false, "Gear on the ground (once)",
                "sword", "Sword", "white-sword-1", "White Sword (1 copy of Link)", "white-sword-2", "White Sword (2 copies)", "four-sword", "Four Sword (3 copies)", "shield", "Shield", "bombs", "Bombs", "bow", "Bow", "boomerang", "Boomerang", "gust-jar", "Gust jar", "glider", "Windcap",
                "lantern", "Lantern", "cane", "Wand", "hush-bell", "Stop (holds a drift stone)", "rime-lily", "Chill (freezes water)", "lodestone", "Magnet", "mirror", "Mirror (makes a copy of Link)", "mole-mitts", "Mole mitts", "boots", "Pegasus boots", "flippers", "Flippers",
                "bracelets", "Power bracelets", "bottle", "Empty bottle", "bomb-bag", "Bigger bomb bag", "quiver", "Bigger quiver", "wallet", "Bigger wallet", "ocarina", "Ocarina of Wind"))
            .Concat(Core.GamePack.Bag.Keys.Select(k => new Thing { Id = k, Name = Core.GamePack.Ready[k][0].Substring(0, 1) + Core.GamePack.Ready[k][0].Substring(1).ToLowerInvariant(), Group = "Weapons, food and materials" }))
            .Concat(Core.GamePack.Objects.Select(o => new Thing { Id = o.Key, Name = o.Value, Group = "People and quests" }))
            .ToList();

        /// <summary>The world that is open, for the items that were made in it.</summary>
        public static Func<Core.WorldLayout> World = () => null;
        const string BagGroup = "Weapons, food and materials", OwnGroup = "My items";

        static Thing FromBag(Core.WorldLayout.Item i) { return new Thing { Id = i.Key, Name = i.Name, Group = i.Own ? OwnGroup : BagGroup }; }

        /// <summary>Everything without settings of its own, with the items of this world, and called as they are here.</summary>
        public static List<Thing> All
        {
            get
            {
                var w = World();
                if (w == null || w.Items.Count == 0) return Ready;
                return Ready.Select(t => { var i = w.ItemOf(t.Id); return i == null ? t : FromBag(i); }).Concat(w.Items.Where(i => i.Own && Core.WorldLayout.ItemNumber(i.Key) != 0).Select(FromBag)).ToList();
            }
        }

        /// <summary>Things with settings of their own, see StoryFields. Characters are apart, because there are so many looks.</summary>
        public static readonly List<Thing> Story = Make(false, "a sign, switch or gate",
                "sign", "Sign", "switch", "Switch to hit", "button", "Floor button", "door", "Gate that a signal opens", "key-door", "Gate with a keyhole",
                "big-chest", "Big chest", "spot", "Hidden spot that starts something")
            .Concat(Make(false, "a puzzle piece",
                "block", "Block to push", "lever", "Lever to hit", "pull-lever", "Lever to pull", "torch", "Torch", "eye", "Eye switch", "clone", "Clone tile",
                "drift-stone", "Drift stone (for Stop)", "metal", "Metal thing (for the Magnet)", Core.Magnet.Tiles, "Piece of the drawing (for the Magnet)", "minecart", "Minecart with rails", "platform", "Moving platform", "rule", "Rule that joins signals"))
            .Concat(Make(false, "a boss or boss door", "boss", "Boss", "boss-door", "Boss door (needs the big key)"))
            .Concat(Make(false, "a fairy or shrink spot", "fairy", "Fairy", "fairy-fountain", "Fairy fountain (four fairies)", "great-fairy", "Great Fairy", "shrink", "Stump that shrinks Link"))
            .Concat(Make(false, "a kinstone or wind crest", "kinstone", "Kinstone", "crest", "Wind crest"))
            .Concat(Make(false, "a sword teacher, figurine or minigame", "teacher", "Sword teacher", "figurine", "Figurine to find", "figurine-machine", "Figurine machine (takes shells)",
                "gallery", "Shelf with the figurines", "game", "Someone with a minigame"))
            .Concat(Make(false, "a light", "light", "Light that shines at night"))
            .Concat(Make(false, "a warm or cold spot", "warmth", "Warm or cold spot"))
            .Concat(Make(false, "something for sale", "for-sale", "Something for sale"))
            .Concat(Make(false, "a cooking pot", "cook-pot", "Cooking pot"))
            .Concat(Make(false, "a wardrobe", "wardrobe", "Wardrobe with Link's outfits"))
            .Concat(Make(false, "", "person", "Character", "game-piece", "Minigame piece"))
            .ToList();

        /// <summary>The groups of Story as they are called in the list of things.</summary>
        public static readonly Dictionary<string, string> StoryGroups = new Dictionary<string, string>
        {
            { "a sign, switch or gate", "Signs, switches and gates" }, { "a puzzle piece", "Puzzle pieces" }, { "a boss or boss door", "Bosses and boss doors" }, { "a fairy or shrink spot", "Fairies and shrink spots" },
            { "a sword teacher, figurine or minigame", "Sword teachers, figurines and minigames" }, { "something for sale", "Shops" }, { "a cooking pot", "Cooking" }, { "a wardrobe", "Outfits" },
            { "a light", "Lights" }, { "a warm or cold spot", "Hot and cold" },
            { "a kinstone or wind crest", "Kinstones and wind crests" },
        };

        /// <summary>The kinds of "game-piece", with what goes into its settings.</summary>
        public static readonly KeyValuePair<string, string>[] Pieces = Field.Pairs("target", "Target to hit", "flag", "Flag to touch", "puffling", "Puffling to catch", "enemy", "Enemy to beat");

        static readonly Dictionary<string, string> Marks = new Dictionary<string, string>
        {
            { "sign", "Si" }, { "switch", "Sw" }, { "button", "Bt" }, { "door", "Ga" }, { "key-door", "Ke" }, { "big-chest", "BC" }, { "spot", "..." },
            { "fairy", "Fa" }, { "fairy-fountain", "FF" }, { "great-fairy", "GF" }, { "shrink", "Sh" }, { "kinstone", "Ki" }, { "crest", "WC" }, { "for-sale", "$" }, { "cook-pot", "Po" }, { "wardrobe", "Wa" },
            { "teacher", "Te" }, { "figurine", "Fi" }, { "figurine-machine", "FM" }, { "gallery", "Fs" }, { "game", "Mg" }, { "game-piece", "Mp" },
            { "target", "Ta" }, { "flag", "Fl" }, { "puffling", "Pu" }, { "enemy", "En" },
            { "block", "Bl" }, { "lever", "Le" }, { "pull-lever", "Pl" }, { "torch", "To" }, { "eye", "Ey" }, { "clone", "Cl" }, { "minecart", "Mc" }, { "platform", "Pf" }, { "rule", "Ru" }, { "drift-stone", "Ds" }, { "metal", "Me" }, { Core.Magnet.Tiles, "Ma" }, { "boss", "Bo" }, { "boss-door", "BD" }, { "light", "Li" }, { "warmth", "HC" },
        };

        /// <summary>The same for a thing that is on the map. A character has the first letters of the name.</summary>
        public static string Short(Core.WorldLayout.PlacedThing t)
        {
            var id = t.Set["id"];
            if (t.Name == "game-piece") return Short(PieceOf(t).Key);
            return id == "" ? Short(t.Name) : id.Length > 1 ? id.Substring(0, 2) : id;
        }

        /// <summary>What the lists and menus offer of these: a kinstone comes in three ways. The last part is what it is hidden by.</summary>
        public static IEnumerable<KeyValuePair<string, Action<Core.WorldLayout.Settings>>> Ways(Thing t)
        {
            if (t.Id == "metal") return StoryFields.Metals.Select(m => new KeyValuePair<string, Action<Core.WorldLayout.Settings>>(m.Value + " (for the Magnet)", s => s["shape"] = m.Key));
            if (t.Id == Core.Magnet.Tiles) return StoryFields.PieceShapes.Select(m => new KeyValuePair<string, Action<Core.WorldLayout.Settings>>("Drawn " + char.ToLower(m.Value[0]) + m.Value.Substring(1) + " (for the Magnet)", s => s["shape"] = m.Key));
            if (t.Id != "kinstone") return new[] { new KeyValuePair<string, Action<Core.WorldLayout.Settings>>(t.Name, null) };
            return StoryFields.Hiding.Select(h => new KeyValuePair<string, Action<Core.WorldLayout.Settings>>("Kinstone: " + char.ToLower(h.Value[0]) + h.Value.Substring(1), s => s["hide"] = h.Key));
        }
        static KeyValuePair<string, string> PieceOf(Core.WorldLayout.PlacedThing t) { return Pieces.Concat(Pieces.Take(1)).First(p => p.Key == t.Set["piece"] || t.Set["piece"] == ""); }

        public static string NameOf(Core.WorldLayout.PlacedThing t) { return t.Name == "game-piece" ? PieceOf(t).Value : t.Name == "metal" ? StoryFields.MetalOf(t.Set).Value : NameOf(t.Name); }

        public static bool IsStory(string id) { return Story.Any(t => t.Id == id); }

        public static Thing Find(string id)
        {
            var w = World();
            var i = w == null ? null : w.ItemOf(id);
            if (i != null) return FromBag(i);
            return Ready.FirstOrDefault(t => t.Id == id) ?? (Core.WorldLayout.ItemNumber(id) != 0 ? new Thing { Id = id, Name = "Item that was removed", Group = OwnGroup } : null);
        }
        public static string NameOf(string id) { var t = Find(id) ?? Story.FirstOrDefault(q => q.Id == id); return t == null ? id : t.Name; }
        public static Color ColorOf(string id) { var t = Find(id); return t != null && t.Enemy || id == "boss" ? Color.Firebrick : IsStory(id) ? Core.WorldStory.People.Contains(id) ? Color.DarkOrange : Color.Teal : Color.MediumPurple; }

        /// <summary>Two letters for the map, such as "Oc" for an octorok.</summary>
        public static string Short(string id)
        {
            string mark;
            if (Marks.TryGetValue(id, out mark)) return mark;
            var words = NameOf(id).Split(' ');
            return words.Length > 1 && char.IsLetter(words[1][0]) ? "" + words[0][0] + char.ToLower(words[1][0]) : words[0].Length > 1 ? words[0].Substring(0, 2) : words[0];
        }
    }

    public partial class WorldWindow
    {
        public Core.WorldLayout.PlacedThing ThingAt(int area, int room, Point t)
        {
            var id = IdOf(area, room);
            return world.Things.LastOrDefault(q => q.Room == id && q.X == t.X && q.Y == t.Y)
                ?? world.Things.LastOrDefault(q => q.Room == id && q.Name != "great-fairy" && AreaOf(q).Contains(t));
        }

        public void PutThing(int area, int room, Point t, Thing thing, string there = "", string phase = "", Core.WorldLayout.Settings like = null)
        {
            var r = PlaceRoom(area, room);
            var old = world.Things.LastOrDefault(q => q.Room == r.Id && q.X == t.X && q.Y == t.Y);
            int same = world.Things.Count(q => q.Room == r.Id && q != old && Thing.Find(q.Name) != null && Thing.Find(q.Name).Enemy == thing.Enemy);
            int most = thing.Enemy ? Thing.MaxEnemies : Thing.MaxObjects;
            if (same >= most)
                throw new InvalidOperationException("A room can have " + most + (thing.Enemy ? " enemies" : " objects") + " at most.");
            Remember();
            world.Things.Remove(old);
            if (Core.GamePack.Objects.ContainsKey(thing.Id)) world.Things.RemoveAll(q => q.Name == thing.Id); // there is only one of each: a new spot moves it
            var put = new Core.WorldLayout.PlacedThing { Room = r.Id, Name = thing.Id, X = t.X, Y = t.Y };
            put.Set["there"] = there;
            put.Set["phase"] = phase;
            var ticks = like ?? (old == null ? put.Set : old.Set); // what was ticked for the Magnet
            if (Core.Magnet.CanSparkle(thing.Id)) put.Set[Core.Magnet.Sparkle] = ticks[Core.Magnet.Sparkle];
            if (Core.Magnet.CanMove(thing.Id)) put.Set[Core.Magnet.Moved] = ticks[Core.Magnet.Moved];
            if (old != null && Core.ItemSpots.CanBe(old.Name) && Core.ItemSpots.CanBe(thing.Id)) // it stays the same item spot, with something else in it
                foreach (var k in new[] { Core.ItemSpots.Number, Core.ItemSpots.Never }) put.Set[k] = old.Set[k];
            if (old != null && Core.WorldTables.Items.ContainsKey(old.Name) && Core.WorldTables.Items.ContainsKey(thing.Id)) put.Set["sets"] = old.Set["sets"];
            world.Things.Add(put);
            Changed();
        }

        public void RemoveThing(Core.WorldLayout.PlacedThing thing) { Remember(); world.Things.Remove(thing); Changed(); }

        /// <summary>The entrance end nearest to a shrink spot in its own room: most likely the tiny door that Link uses after shrinking.</summary>
        Core.WorldLayout.Door NearestDoor(Core.WorldLayout.PlacedRoom r, PointF tile, out bool far)
        {
            Core.WorldLayout.Door best = null;
            double least = double.MaxValue;
            far = false;
            foreach (var d in world.Doors)
                foreach (var end in new[] { false, true })
                {
                    if ((end ? d.To : d.From) != r.Id) continue;
                    double x = r.X + (end ? d.ToX : d.FromX) + .5 - tile.X, y = r.Y + (end ? d.ToY : d.FromY) + .5 - tile.Y;
                    if (x * x + y * y >= least) continue;
                    least = x * x + y * y;
                    best = d;
                    far = end;
                }
            return best;
        }

        void DrawThings(Graphics g, Func<double, double, PointF> at, double z)
        {
            if (z < 3) return; // too small to tell apart
            foreach (var q in world.Things)
            {
                var r = world.Find(q.Room);
                if (r == null || !Visible(r)) continue;
                var p = at(r.X + q.X + .5, r.Y + q.Y + .5);
                float d = Math.Min(6, (float)z / 2);
                using (var fill = new SolidBrush(Thing.ColorOf(q.Name))) g.FillRectangle(fill, p.X - d, p.Y - d, 2 * d, 2 * d);
                g.DrawRectangle(Pens.Black, p.X - d, p.Y - d, 2 * d, 2 * d);
            }
        }
    }
}
