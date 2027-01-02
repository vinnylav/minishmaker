using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace MinishMaker.Core
{
    /// <summary>
    /// Characters, signs, switches, gates, fairies, room settings and cutscenes as the rows that src/hackWorld.c in the game's source reads.
    /// It does the same as tools/hack/story.py there, so change both.
    /// </summary>
    partial class WorldStory
    {
        public static readonly Dictionary<string, int> Kinds = new Dictionary<string, int>
        {
            { "person", 1 }, { "sign", 2 }, { "switch", 3 }, { "button", 4 }, { "door", 5 }, { "key-door", 5 }, { "boss-door", 5 }, { "big-chest", 6 }, { "spot", 7 },
            { "fairy", 8 }, { "fairy-fountain", 8 }, { "great-fairy", 9 }, { "shrink", 10 }, { "for-sale", 40 }, { "cook-pot", 42 }, { "wardrobe", 43 },
            { "kinstone", 50 }, { "crest", 53 }, { "light", 70 }, { "warmth", 71 }, // and 51 and 52, which people bring along
            { "teacher", 60 }, { "figurine", 61 }, { "gallery", 62 }, { "figurine-machine", 63 }, { "game", 64 }, { "game-piece", 65 },
            { "block", 11 }, { "lever", 12 }, { "pull-lever", 13 }, { "torch", 14 }, { "eye", 15 }, { "clone", 16 }, { "minecart", 17 }, { "platform", 18 }, { "rule", 19 }, { "boss", 20 }, { "drift-stone", 21 }, { "metal", 22 }, { Magnet.Tiles, 23 },
        };
        /// <summary>These have a look, and cutscenes can name them.</summary>
        public static readonly string[] People = { "person", "teacher", "game" };
        /// <summary>Who speaks the words that nobody in the room says.</summary>
        public const string Narrator = "narrator";
        public static bool CanNarrate(string step) { return step == "say" || step == "ask"; }
        public const int LastFigurine = 130, MaxPieces = 16; // in one room
        static readonly string[] StepNames = { "end", "wait", "say", "ask", "camera", "walk", "face", "show", "hide", "emote", "jump", "sound", "music", "fade", "shake",
            "item", "signal", "warp", "heal", "put", "fairy-rise", "fairy-gone", "clothes" };
        static readonly string[] Speaks = { "say", "ask", "camera", "walk", "face", "show", "hide", "emote", "jump", "put" };
        static readonly Dictionary<string, int>
            Directions = new Dictionary<string, int> { { "up", 0 }, { "right", 1 }, { "down", 2 }, { "left", 3 } },
            Speeds = new Dictionary<string, int> { { "slow", 0xC0 }, { "normal", 0x140 }, { "fast", 0x240 } },
            CameraSpeeds = new Dictionary<string, int> { { "slow", 1 }, { "normal", 2 }, { "fast", 4 }, { "instant", 255 } },
            Pieces = new Dictionary<string, int> { { "target", 0 }, { "flag", 1 }, { "puffling", 2 }, { "enemy", 3 } }, // and 4 for an enemy that needs an area to roam in
            Fades = new Dictionary<string, int> { { "black", 0 }, { "white", 1 }, { "from-black", 2 }, { "from-white", 3 } },
            Rules = new Dictionary<string, int> { { "all", 0 }, { "any", 1 }, { "order", 2 }, { "not", 3 }, { "timer", 4 } },
            Metals = new Dictionary<string, int> { { "slab", 0 }, { "block", 1 }, { "chest", 2 } },
            PieceShapes = new Dictionary<string, int> { { "flat", 0 }, { "block", 1 } },
            BossSizes = new Dictionary<string, int> { { "normal", 0 }, { "large", 1 }, { "huge", 2 } },
            BossHealth = new Dictionary<string, int> { { "weak", 6 }, { "normal", 12 }, { "strong", 24 }, { "mighty", 48 } }, // in fours
            Trips = new Dictionary<string, int> { { "back", 0 }, { "around", 1 }, { "once", 2 } },
            PlatformSpeeds = new Dictionary<string, int> { { "slow", 0 }, { "normal", 1 }, { "fast", 2 } },
            Colours = new Dictionary<string, int> { { "white", 0 }, { "red", 1 }, { "green", 2 }, { "blue", 3 }, { "yellow", 4 } };
        // The bosses: an enemy, its form, and what it keeps of its own: 1 its size, 2 its health. The names must match StoryFields.cs, and tools/hack/story.py in the game source.
        public static readonly Dictionary<string, int[]> Bosses = new Dictionary<string, int[]>
        {
            { "octorok", new[] { 0x00, 0, 0 } }, { "octorok-blue", new[] { 0x00, 1, 0 } }, { "chuchu-green", new[] { 0x01, 0, 0 } }, { "chuchu-red", new[] { 0x01, 1, 0 } }, { "chuchu-blue", new[] { 0x01, 2, 0 } },
            { "leever", new[] { 0x02, 0, 0 } }, { "peahat", new[] { 0x03, 0, 0 } }, { "rollobite", new[] { 0x04, 0, 0 } }, { "darknut", new[] { 0x05, 0, 0 } }, { "darknut-red", new[] { 0x05, 1, 0 } }, { "darknut-gold", new[] { 0x05, 2, 0 } },
            { "darknut-black", new[] { 0x05, 3, 0 } }, { "beetle", new[] { 0x07, 0, 0 } }, { "keese", new[] { 0x08, 0, 0 } }, { "moldorm", new[] { 0x0D, 0, 1 } }, { "moldworm", new[] { 0x0F, 0, 1 } }, { "big-chuchu-green", new[] { 0x13, 0, 3 } },
            { "big-chuchu-blue", new[] { 0x13, 4, 3 } }, { "like-like", new[] { 0x14, 0, 0 } }, { "moblin-spear", new[] { 0x15, 0, 0 } }, { "madderpillar", new[] { 0x18, 0, 3 } }, { "spiked-beetle", new[] { 0x1E, 0, 0 } },
            { "helmasaur", new[] { 0x20, 0, 0 } }, { "tektite", new[] { 0x26, 0, 0 } }, { "wizzrobe", new[] { 0x27, 0, 0 } }, { "wizzrobe-fire", new[] { 0x28, 0, 0 } }, { "wizzrobe-ice", new[] { 0x29, 0, 0 } }, { "rope", new[] { 0x2C, 0, 0 } },
            { "keaton", new[] { 0x30, 0, 0 } }, { "mulldozer", new[] { 0x32, 0, 0 } }, { "gibdo", new[] { 0x3B, 0, 0 } }, { "scissors-beetle", new[] { 0x40, 0, 0 } }, { "stalfos", new[] { 0x42, 0, 0 } }, { "moblin-bow", new[] { 0x46, 0, 0 } },
            { "ball-chain-soldier", new[] { 0x4C, 0, 0 } }, { "ghini", new[] { 0x4E, 0, 0 } }, { "slime", new[] { 0x56, 0, 0 } },
        };
        public const int Dungeons = 7; // the game remembers keys for this many of ours
        static readonly Dictionary<string, int> Hidden = new Dictionary<string, int> { { "", 0 }, { "touch", 1 }, { "cover", 2 } };
        const int Fuser = 51, Collector = 52, MostKinstones = 1000;
        const int Line = 36;     // letters that fit in a line of the message box
        const int Signals = 620; // how many numbers there are for signals; the ones after it are for the Map page

        public readonly List<int[]> Things = new List<int[]>(), Scenes = new List<int[]>(), Steps = new List<int[]>(), Rooms = new List<int[]>(), Originals = new List<int[]>();
        public readonly List<byte[]> Texts = new List<byte[]>();
        readonly Dictionary<string, int> signals = new Dictionary<string, int>(), known = new Dictionary<string, int>();
        readonly Dictionary<int[], int[]> chests = new Dictionary<int[], int[]>(); // the row of a big chest, and the chest itself
        readonly Dictionary<string, int> people = new Dictionary<string, int>();
        readonly List<WorldLayout.Scene> scenes = new List<WorldLayout.Scene>();
        readonly HashSet<int> kinstones = new HashSet<int>();
        readonly WorldBuild world;

        public WorldStory(WorldBuild world)
        {
            this.world = world;
            CompileItems();
            CompileRecipes();
            CompileThings();
            CompileQuests();
            CompileScenes();
            CompileRooms();
            CompileOriginals();
        }

        void Note(string where, string text) { world.Notes.Add(where + ": " + text + "."); }
        static int Number(string v, int normal) { double d; return double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? (int)d : normal; }
        static int Look(Dictionary<string, int> table, string key, int normal) { int v; return table.TryGetValue(key, out v) ? v : normal; }
        static string Or(string v, string normal) { return v != "" ? v : normal; }
        static int Clamp(int v, int low, int high) { return Math.Max(low, Math.Min(high, v)); }

        /// <summary>Lights: the picture, the color, and how large a window is in tiles.</summary>
        public static int LightLook(WorldLayout.Settings o) { return o["look"] == "small" ? 1 : o["look"] == "window" ? 2 : 0; }
        public static int LightColor(WorldLayout.Settings o) { return o["color"] == "white" ? 1 : o["color"] == "blue" ? 2 : 0; }
        public static int[] LightSize(WorldLayout.Settings o)
        {
            bool window = LightLook(o) == 2;
            return new[] { window ? Clamp(Number(o["w"], 1), 1, 4) : 1, window ? Clamp(Number(o["h"], 1), 1, 4) : 1 };
        }
        // Hot and cold, see src/hackClimate.c in the game's source: how warm a room can be, and what a marked place does, as 8 and so many degrees.
        public static readonly Dictionary<string, int>
            Climates = new Dictionary<string, int> { { "freezing", 1 }, { "cold", 2 }, { "cool", 3 }, { "mild", 4 }, { "warm", 5 }, { "hot", 6 }, { "scorching", 7 } },
            Warmths = new Dictionary<string, int> { { "much-colder", 4 }, { "colder", 6 }, { "warmer", 10 }, { "much-warmer", 12 } };
        // Rain, snow, heat waves and thunderstorms, see include/hackWeather.h in the game's source. 16 more is weather that comes and goes.
        public static readonly Dictionary<string, int> Weathers = new Dictionary<string, int> { { "rain", 1 }, { "snow", 2 }, { "heat", 3 }, { "storm", 4 } };
        static int WeatherOf(WorldLayout.Settings o) { int kind = Look(Weathers, o["weather"], 0); return kind != 0 && o["weathercomes"] == "1" ? kind | 16 : kind; }

        /// <summary>How warm a room is at most, or at least, in the degrees of src/hackClimate.c, weather included.</summary>
        public static int Degrees(WorldLayout.Settings o, string climate)
        {
            int weather = o["weather"] == "snow" ? -4 : o["weather"] == "heat" ? 4 : 0;
            return Clamp((o[climate] == "" ? 0 : Look(Climates, o[climate], 4) * 2 - 8) + weather, -6, 6);
        }
        public const int MostLights = 24; // in a room

        static uint Crc(byte[] data) { return Bps.Crc(data, data.Length); }

        internal int SignalCount { get { return signals.Count; } }
        internal const int MostSignals = Signals - 10;

        /// <summary>A number for a name. It comes from the name itself, so that saves still fit after the world changes.</summary>
        int Signal(string name)
        {
            if (name == "") return 0;
            name = name.Trim().ToLowerInvariant();
            int n;
            if (world.Layout.HasTime && WorldLayout.Times.TryGetValue(name, out n)) return 0xC000 | n << 10;
            if (!signals.TryGetValue(name, out n))
            {
                n = (int)(Crc(Encoding.UTF8.GetBytes(name)) % Signals) + 1;
                while (signals.ContainsValue(n)) n = n % Signals + 1;
                if (signals.Count >= MostSignals) throw new InvalidOperationException("There are too many signals and gifts to remember.");
                signals[name] = n;
            }
            return 0xC000 | n;
        }

        /// <summary>The signal, but only on at that time of day.</summary>
        int AtTime(int when, string time)
        {
            if (!world.Layout.HasTime || time != "day" && time != "night" || (when >> 10 & 7) != 0) return when;
            return (when == 0 ? 0xC000 : when) | WorldLayout.Times[time] << 10;
        }

        /// <summary>A number for a kinstone that is found once, from its place, like a signal.</summary>
        int Kinstone(string place)
        {
            if (kinstones.Count == MostKinstones) throw new InvalidOperationException("There are more than " + MostKinstones + " kinstones to find in the world.");
            int n = (int)(Crc(Encoding.UTF8.GetBytes(place)) % 1023) + 1;
            while (!kinstones.Add(n)) n = n % 1023 + 1;
            return 0xE000 | n;
        }

        int Text(string text, bool question = false)
        {
            if (text.Trim() == "") return 0;
            return NumberOf(Encode(text, question));
        }

        int NumberOf(byte[] data)
        {
            var key = Convert.ToBase64String(data);
            int n;
            if (known.TryGetValue(key, out n)) return n;
            Texts.Add(data);
            return known[key] = 0x7000 + Texts.Count - 1;
        }

        /// <summary>The bytes of a message. Long lines are folded. {Link} is the file's name, and {red}, {white} and so on change the color.</summary>
        static byte[] Encode(string text, bool question, int wide = Line, bool page = false)
        {
            var plain = new StringBuilder();
            foreach (char c in text)
                switch (c)
                {
                    case '\u2019': case '\u2018': plain.Append('\''); break;
                    case '\u201c': case '\u201d': plain.Append('"'); break;
                    case '\u2014': case '\u2013': plain.Append('-'); break;
                    case '\u2026': plain.Append("..."); break;
                    case '\\': plain.Append('/'); break;
                    case '\t': plain.Append(' '); break;
                    default: plain.Append(c); break;
                }
            var lines = new List<string>();
            foreach (var part in plain.ToString().Split('\n'))
            {
                string line = "";
                int width = 0;
                foreach (var word in Regex.Split(part.Trim(), " +"))
                {
                    int n = Regex.Replace(word, @"\{\w+\}", m => m.Value.ToLowerInvariant() == "{link}" ? "XXXXXX" : "").Length;
                    if (line != "" && width + 1 + n > wide) { lines.Add(line); line = ""; width = 0; }
                    width = line != "" ? width + 1 + n : n;
                    line = line != "" ? line + " " + word : word;
                }
                lines.Add(line);
            }
            while (lines.Count > 0 && lines[lines.Count - 1] == "") lines.RemoveAt(lines.Count - 1);
            var o = new Bytes();
            for (int i = 0; i < lines.Count; i++)
            {
                if (i > 0) o.U8(10);
                foreach (var piece in Regex.Split(lines[i], @"(\{\w+\})"))
                {
                    var name = piece.Length > 1 && piece[0] == '{' ? piece.Substring(1, piece.Length - 2).ToLowerInvariant() : "";
                    if (name == "link") { o.U8(6); if (!page) o.U8(0); } // one byte on a page of the menu, see CopyPage in src/hackQuests.c
                    else if (name == "found" && !page) o.U8(6, 1); // how many kinstones Link has found
                    else if (Colours.ContainsKey(name)) o.U8(2, Colours[name]);
                    else foreach (char c in piece) o.U8(c >= 32 && c < 127 || c >= 0xA1 && c <= 0xFF ? c : '?');
                }
            }
            if (question)
            {
                o.U8(10, 5, 0xFF);
                o.Raw(Encoding.ASCII.GetBytes("Yes  "));
                o.U8(5, 0xFF);
                o.Raw(Encoding.ASCII.GetBytes("No"));
            }
            o.U8(0);
            return o.ToArray();
        }

        /// <summary>The places that a minecart or platform goes through, as pairs of bytes in the table of texts. Rails turn corners, and platforms go anywhere.</summary>
        int Path(string where, int key, int x, int y, string path, bool rails, int w, int h)
        {
            var points = new List<int[]> { new[] { x, y } };
            foreach (var p in WorldLayout.PathOf(path))
            {
                var last = points[points.Count - 1];
                if (!Inside(key, p.X, p.Y) || !Inside(key, p.X + w - 1, p.Y + h - 1)) { Note(where, "a part of its path is outside the room and is left out"); continue; }
                if (p.X == last[0] && p.Y == last[1]) continue;
                if (rails && p.X != last[0] && p.Y != last[1]) points.Add(new[] { p.X, last[1] });
                points.Add(new[] { p.X, p.Y });
            }
            if (rails) // points on a straight line are not needed
                points = points.Where((p, i) => i == 0 || i == points.Count - 1 || !(points[i - 1][0] == p[0] && p[0] == points[i + 1][0] || points[i - 1][1] == p[1] && p[1] == points[i + 1][1])).ToList();
            return points.Count < 2 ? 0 : NumberOf(points.Take(60).SelectMany(p => p).Select(v => (byte)(v + 1)).Concat(new byte[1]).ToArray());
        }

        int Item(string where, string name)
        {
            if (name == "" || name == "none") return 0;
            int id;
            if (WorldTables.Items.TryGetValue(name, out id)) return id;
            Note(where, "the game doesn't know the item " + name);
            return 0;
        }

        /// <summary>What goes with an item: which piece a kinstone is.</summary>
        public static int Amount(string item) { return Look(WorldTables.Amounts, item, 0); }

        bool Inside(int key, int x, int y)
        {
            BuiltRoom m;
            return world.Rooms.TryGetValue(key, out m) && x >= 0 && y >= 0 && x < m.W && y < m.H;
        }

        void CompileThings()
        {
            // First who is where, so that cutscenes can name people and people can name cutscenes.
            var rows = new List<WorldLayout.PlacedThing>();
            foreach (var t in world.Layout.Things.Where(t => Kinds.ContainsKey(t.Name)))
            {
                int key = WorldBuild.KeyOf(t.Room);
                var where = world.At(key, t.X, t.Y);
                if (!Inside(key, t.X, t.Y)) { Note(where, "the " + t.Name + " is left out, because it is outside the rooms"); continue; }
                if (People.Contains(t.Name) && !WorldTables.Looks.ContainsKey(Or(t.Set["look"], "postman"))) { Note(where, "the game doesn't know the look " + t.Set["look"] + ", so it is left out"); continue; }
                rows.Add(t);
                if (t.Set["id"] != "") people[key + " " + t.Set["id"].ToLowerInvariant()] = rows.Count;
            }
            if (rows.Count + rows.Count(t => t.Name == "pull-lever") > WorldFile.MaxThings) throw new InvalidOperationException("There are more than " + WorldFile.MaxThings + " characters, signs, switches and gates in the world.");
            var numbers = new Dictionary<string, int>();
            foreach (var s in world.Layout.Scenes)
            {
                if (!world.Rooms.ContainsKey(WorldBuild.KeyOf(s.Room))) Note("Cutscene " + s.Name, "left out, because its room is not in the game");
                else if (s.Steps.Count == 0) Note("Cutscene " + s.Name, "left out, because it has no steps");
                else
                {
                    scenes.Add(s);
                    numbers[s.Name.ToLowerInvariant()] = scenes.Count;
                }
            }
            var looks = new Dictionary<int, HashSet<int>>();
            Dictionary<int, string> hosts = new Dictionary<int, string>(), pieces = new Dictionary<int, string>();
            var pieceCount = new Dictionary<int, int>();
            var carts = new Dictionary<int, int>();
            var latches = new List<int[]>();
            foreach (var t in rows)
            {
                int key = WorldBuild.KeyOf(t.Room), x = t.X, y = t.Y, kind = Kinds[t.Name], look = 0, amount, w = 1, h = 1, once = 0, scene = 0, a = 0, b = 0, done = 0; // a and b are for the kinds that need more
                var o = t.Set;
                var place = t.Room + ":" + x + "," + y;
                var where = world.At(key, x, y);
                int text = Text(o["text"]), after = Text(o["after"]);
                int sets = Signal(o["sets"]), when = AtTime(Signal(o["when"]), o["there"]), unless = Signal(o["unless"]);
                int[] gift = t.Name == "great-fairy" ? new[] { 0, 0 } : BagOrItem(where, o["item"]);
                int item = gift[0], px = x * 16 + 8, py = y * 16 + 8;
                int[] chest = null;
                amount = gift[1];
                if (o["scene"] != "" && !numbers.TryGetValue(o["scene"].ToLowerInvariant(), out scene)) Note(where, "the cutscene " + o["scene"] + " is not there");
                switch (t.Name)
                {
                    case "person":
                    case "teacher":
                    case "game":
                        look = WorldTables.Looks[Or(o["look"], "postman")];
                        if (!looks.ContainsKey(key)) looks[key] = new HashSet<int>();
                        looks[key].Add(look);
                        if (item != 0 && t.Name == "person") once = Signal("gift@" + place);
                        break;
                    case "sign":
                        look = o["hidden"] == "1" ? 1 : 0;
                        if (item != 0) once = Signal("gift@" + place);
                        break;
                    case "switch":
                    case "button":
                        look = o["hold"] == "1" ? 1 : 0;
                        if (sets == 0) { Note(where, "this switch sets no signal, so nothing happens with it"); sets = Signal("button@" + place); }
                        break;
                    case "door":
                        if (when == 0) { Note(where, "no signal opens this gate, so it stays shut"); when = Signal("never@" + place); }
                        break;
                }
                if (t.Name == "door" || t.Name == "key-door" || t.Name == "boss-door")
                {
                    w = Clamp(Number(o["w"], 1), 1, 8);
                    h = Clamp(Number(o["h"], 1), 1, 8);
                    px = x * 16 + w * 8;
                    py = y * 16 + h * 8;
                }
                switch (t.Name)
                {
                    case "key-door":
                    case "boss-door":
                        once = Signal("lock@" + place);
                        a = t.Name == "boss-door" ? 1 : 0;
                        break;
                    case "big-chest":
                        var m = world.Rooms[key];
                        chest = m.Chests.FirstOrDefault(c => c[4] == (x | y << 6));
                        if (chest == null) m.Chests.Add(chest = new[] { 3, 0, item != 0 ? item : WorldTables.Items["rupee-20"], amount, x | y << 6, 0 });
                        break; // its flag is picked later
                    case "spot":
                        w = Clamp(Number(o["w"], 1), 1, 63);
                        h = Clamp(Number(o["h"], 1), 1, 63);
                        px = x * 16 + w * 8;
                        py = y * 16 + h * 8;
                        if (o["again"] != "1" && (text != 0 || sets != 0 || scene != 0)) once = Signal("spot@" + place);
                        break;
                    case "fairy":
                    case "fairy-fountain":
                        amount = t.Name == "fairy-fountain" ? 4 : 1;
                        if (amount == 4 && world.Layout.SetupOf(t.Room)["music"] == "") world.Layout.SetupOf(t.Room)["music"] = "fairy-fountain";
                        break;
                    case "teacher":
                        var skill = Or(o["skill"], "spin-attack");
                        if (!WorldTables.Skills.ContainsKey(skill)) { Note(where, "the game doesn't know the sword technique " + skill + ", so it teaches the spin attack"); skill = "spin-attack"; }
                        item = Item(where, skill);
                        b = Item(where, Or(o["need"], WorldTables.Skills[skill][0]));
                        var practice = Or(o["practice"], WorldTables.Skills[skill][1]);
                        amount = WorldTables.Skills[skill][1] != "" && practice.Trim() != "" ? Clamp(Number(o["show"], 1), 0, 9) : 0;
                        text = Text(Or(o["text"], WorldTables.Words["teach"]));
                        after = Text(Or(o["after"], WorldTables.Words["teach-done"]));
                        a = Text(Or(o["notready"], WorldTables.Words["teach-not"]));
                        done = Text(practice);
                        once = Signal("trained@" + place);
                        break;
                    case "figurine":
                        a = Clamp(Number(o["figure"], 0), 0, LastFigurine);
                        once = Signal("figurine@" + place);
                        break;
                    case "figurine-machine":
                        a = Clamp(Number(o["price"], 5), 0, 999);
                        text = Text(Or(o["text"], WorldTables.Words["machine"].Replace("{n}", a.ToString())), true);
                        after = Text(WorldTables.Words["machine-poor"]);
                        b = Text(WorldTables.Words["machine-all"]);
                        break;
                    case "game":
                        if (hosts.ContainsKey(key)) Note(where, "there is already someone with a game in this room, and they share all the pieces");
                        hosts[key] = where;
                        a = Clamp(Number(o["price"], 10), 0, 999);
                        amount = Clamp(Number(o["time"], 30), 0, 250);
                        h = Clamp(Number(o["again"], 20), 0, 250);
                        text = Text(Or(o["text"], WorldTables.Words[a != 0 ? "game-price" : "game"].Replace("{n}", a.ToString())), true);
                        after = Text(Or(o["after"], WorldTables.Words["game-won"]));
                        b = Text(Or(o["lost"], WorldTables.Words["game-lost"]));
                        done = Text(WorldTables.Words["game-poor"]);
                        once = Signal("prize@" + place);
                        break;
                    case "game-piece":
                        if (!pieces.ContainsKey(key)) { pieces[key] = where; pieceCount[key] = 0; }
                        pieceCount[key]++;
                        look = Look(Pieces, o["piece"], 0);
                        w = look == 0 ? Clamp(Number(o["move"], 0), 0, 6) : 0;
                        if (look != Pieces["enemy"]) break;
                        var enemy = Or(o["enemy"], "octorok");
                        if (!WorldTables.Enemies.ContainsKey(enemy)) { Note(where, "the game doesn't know the enemy " + enemy + ", so it is an octorok"); enemy = "octorok"; }
                        amount = WorldTables.Enemies[enemy][0];
                        w = WorldTables.Enemies[enemy][1];
                        look += WorldTables.Enemies[enemy][2];
                        break;
                    case "great-fairy":
                        scene = GreatFairy(t, where);
                        w = 3;
                        h = 2;
                        py = (y + 3) * 16 + 16;
                        kind = Kinds["spot"];
                        break;
                    case "kinstone":
                        look = Look(Hidden, o["hide"], 0);
                        item = Look(WorldTables.Pieces, o["piece"], WorldTables.Pieces["green-1"]);
                        once = Kinstone(place);
                        break;
                    case "light":
                        look = LightLook(o);
                        item = LightColor(o);
                        amount = o["always"] == "1" ? 1 : 0;
                        var size = LightSize(o);
                        w = size[0];
                        h = size[1];
                        px = x * 16 + w * 8;
                        py = y * 16 + h * 8;
                        break;
                    case "warmth":
                        item = Look(Warmths, o["by"], Warmths["warmer"]);
                        w = Clamp(Number(o["w"], 1), 1, 63);
                        h = Clamp(Number(o["h"], 1), 1, 63);
                        px = x * 16 + w * 8;
                        py = y * 16 + h * 8;
                        break;
                    case "cook-pot":
                        text = Text(Or(o["text"], "The fire is out."));
                        break;
                    case "crest":
                        var named = Or(o["name"], Or(world.RegionOf(key), "Wind crest"));
                        text = Text(named);
                        after = Text(Or(o["text"], "{green}" + named + "{white} is awake.\nPlay the ocarina to fly back here."));
                        once = Signal("crest@" + place);
                        a = px; // PlaceCrests finds open ground
                        b = py + 32;
                        break;
                }
                var deal = Trade(where, t.Name, o);
                if (t.Name == "for-sale")
                {
                    item = deal[1];
                    amount = 0;
                    if (deal[0] == 0) kind = 0;
                }
                int gone = deal[0] != 0 && o["stock"] == "once" ? Signal("sold@" + place) : 0;
                if (done == 0) done = Signal(o["done"]);
                if (done == 0) done = sets != 0 ? sets : once != 0 ? once : gone;
                int facing = Look(Directions, o["face"], 2), seconds = Clamp(Number(o["seconds"], 0), 0, 250), fresh = o["fresh"] == "1" ? 1 : 0;
                switch (t.Name)
                {
                    case "button":
                        a = (o["heavy"] == "1" ? 1 : 0) | (o["hidden"] == "1" ? 2 : 0);
                        b = fresh;
                        break;
                    case "block":
                        look = o["once"] == "1" ? 1 : 0;
                        facing = Look(Directions, o["face"], 4);
                        w = Clamp(Number(o["w"], 1), 1, 4);
                        h = Clamp(Number(o["h"], 1), 1, 4);
                        px = x * 16 + w * 8;
                        py = y * 16 + h * 8;
                        amount = Clamp(Number(o["links"], 1), 1, 4);
                        break;
                    case "drift-stone":
                        a = Clamp(seconds == 0 ? 5 : seconds, 2, 30);
                        amount = Clamp(Number(o["far"], 2), 1, 4);
                        break;
                    case "metal":
                        look = Look(Metals, o["shape"], 0);
                        if (look == Metals["chest"])
                        {
                            once = done = Signal("metal@" + place);
                            if (item == 0) { item = WorldTables.Items["rupee-20"]; amount = 0; }
                        }
                        else
                        {
                            w = Clamp(Number(o["w"], 1), 1, 4);
                            h = Clamp(Number(o["h"], 1), 1, 4);
                            item = 0;
                        }
                        px = x * 16 + w * 8;
                        py = y * 16 + h * 8;
                        break;
                    case Magnet.Tiles:
                        look = Look(PieceShapes, o["shape"], 0);
                        item = 0;
                        w = Clamp(Number(o["w"], 1), 1, Magnet.MostSide);
                        h = Clamp(Number(o["h"], 1), 1, Magnet.MostSide);
                        px = x * 16 + w * 8;
                        py = y * 16 + h * 8;
                        a = Clamp(Number(o["leaves"], -1), -1, 0x7FE) + 1;
                        b = 0;
                        if (w * h > Magnet.MostTiles || !Inside(key, x + w - 1, y + h - 1)) { Note(where, "the Magnet can't lift a piece that large (up to " + Magnet.MostTiles + " tiles), so it stays part of the map"); kind = 0; }
                        break;
                    case "lever":
                    case "pull-lever":
                    case "torch":
                    case "eye":
                        b = fresh;
                        if (sets == 0)
                        {
                            if (t.Name != "torch") Note(where, "it sets no signal, so nothing happens with it");
                            sets = Signal(t.Name + "@" + place);
                            if (o["done"] == "") done = sets;
                        }
                        if (t.Name == "pull-lever")
                        {
                            amount = Clamp(Number(o["far"], 2), 1, 6) * 16;
                            if (o["back"] != "1") // the game's own goes off when it has slid back, so a rule remembers it
                            {
                                int latch = Signal("pulled@" + place);
                                latches.Add(new[] { key >> 8, key & 0xFF, Kinds["rule"], 0, px, py, latch, 0, sets, 0, 0, 0, 0, 0, 1, 1, 1, 1, 0, 0, 0 });
                                sets = done = latch;
                            }
                        }
                        else if (t.Name == "torch") { look = o["lit"] == "1" ? 1 : 0; amount = seconds; }
                        else if (t.Name == "eye") { amount = Math.Min(8, seconds); done = Signal(o["done"]); }
                        break;
                    case "minecart":
                        look = o["hidden"] == "1" ? 1 : 0;
                        carts.TryGetValue(key, out amount);
                        carts[key] = amount + 1;
                        a = Path(where, key, x, y, o["path"], true, 1, 1);
                        if (a == 0) { Note(where, "the minecart has no path to ride along, so it is left out"); kind = 0; }
                        else if (amount > 3) { Note(where, "a room can have four minecarts, so this one is left out"); kind = 0; }
                        break;
                    case "platform":
                        w = Clamp(Number(o["w"], 2), 1, 6);
                        h = Clamp(Number(o["h"], 2), 1, 6);
                        px = x * 16 + w * 8;
                        py = y * 16 + h * 8;
                        a = Path(where, key, x, y, o["path"], false, w, h);
                        if (a == 0) a = NumberOf(new byte[] { (byte)(x + 1), (byte)(y + 1), 0 });
                        double wait;
                        if (!double.TryParse(Or(o["wait"], "1"), NumberStyles.Float, CultureInfo.InvariantCulture, out wait)) wait = 1;
                        b = Clamp((int)(Math.Max(0, Math.Min(10, wait)) * 60), 0, 600);
                        look = Look(Trips, o["trip"], 0);
                        amount = Look(PlatformSpeeds, o["speed"], 1);
                        facing = o["waits"] == "1" ? 1 : 0;
                        break;
                    case "boss":
                        int[] boss;
                        if (!Bosses.TryGetValue(o["look"], out boss)) boss = Bosses["octorok"];
                        look = boss[0];
                        a = Signal(o["calm"]);
                        b = boss[1] | ((boss[2] & 1) != 0 ? 0 : Look(BossSizes, o["size"], 1)) << 8;
                        w = (boss[2] & 2) != 0 ? 0 : Look(BossHealth, o["health"], 12);
                        facing = o["music"] != "0" ? 1 : 0;
                        if (sets == 0) sets = Signal("beaten@" + place);
                        once = item != 0 ? Signal("reward@" + place) : 0;
                        done = sets;
                        break;
                    case "rule":
                        when = Signal(o["in1"]);
                        unless = Signal(o["in2"]);
                        a = Signal(o["in3"]);
                        b = Signal(o["in4"]);
                        done = Signal(o["in5"]);
                        look = Look(Rules, o["rule"], 0);
                        facing = o["stays"] == "1" ? 1 : 0;
                        amount = seconds == 0 ? 10 : seconds;
                        if (sets == 0 || when + unless + a + b + done == 0) { Note(where, "the rule needs a signal to look at and one to set, so it is left out"); kind = 0; }
                        break;
                }
                if (deal[0] != 0) { a = deal[0]; b = gone; }
                var row = new[] { key >> 8, key & 0xFF, kind, look, px, py, when, unless, sets, text, after, done, once, item, amount, facing, w, h, scene, a, b };
                Things.Add(row);
                if (chest != null) chests[row] = chest;
            }
            foreach (var p in pieces)
            {
                if (!hosts.ContainsKey(p.Key)) Note(p.Value, "nobody in this room has a game, so its pieces never show");
                if (pieceCount[p.Key] > MaxPieces) Note(p.Value, "there are " + pieceCount[p.Key] + " pieces for the game; past " + MaxPieces + " some may not show");
            }
            foreach (var q in hosts.Where(q => !pieces.ContainsKey(q.Key))) Note(q.Value, "the game has no pieces, so Link wins at once");
            Things.AddRange(latches);
            CompileExtras(rows);
            foreach (var k in looks.Where(k => k.Value.Count > WorldLayout.MaxLooks))
                Note(world.NameOf(k.Key), k.Value.Count + " different characters share this room; past " + WorldLayout.MaxLooks + " some may not show");
        }

        /// <summary>What some people do besides talking has a row of its own after all others, and says whose it is.</summary>
        void CompileExtras(List<WorldLayout.PlacedThing> rows)
        {
            int placed = rows.Count(t => t.Name == "kinstone");
            for (int n = 0; n < rows.Count; n++)
            {
                var t = rows[n];
                var o = t.Set;
                if (t.Name != "person") continue;
                int key = WorldBuild.KeyOf(t.Room), px = t.X * 16 + 8, py = t.Y * 16 + 8, piece, need = Number(o, "need", 0, 999, 0);
                if (WorldTables.Pieces.TryGetValue(o["fuse"], out piece))
                {
                    int fused = Signal(Or(o["fused"], "fused@" + t.Room + ":" + t.X + "," + t.Y)), offer = Text(Or(o["offer"], Offer)), decline = Text(Or(o["decline"], Decline)), who = Text(Or(o["id"], "Friend"));
                    Things.Add(new[] { key >> 8, key & 0xFF, Fuser, 0, px, py, 0, 0, fused, offer, decline, who, 0, piece, 0, 2, 1, 1, 0, n, Text(Or(o["fits"], Fits)) });
                }
                if (need > 0)
                {
                    if (need > placed) Note(world.At(key, t.X, t.Y), "wants " + need + " kinstones, but only " + placed + " are placed in the world");
                    Things.Add(new[] { key >> 8, key & 0xFF, Collector, 0, px, py, 0, 0, 0, Text(o["enough"]), 0, 0, 0, 0, 0, 2, 1, 1, 0, n, need });
                }
            }
            if (Things.Count > WorldFile.MaxThings) throw new InvalidOperationException("There are more than " + WorldFile.MaxThings + " characters, signs, switches and gates in the world.");
        }

        public const string Offer = "Do you have a Kinstone Piece\nthat fits mine?", Decline = "Come back if you find one that fits.", Fits = "They fit! I'm sure that something\ngood came of it.";

        /// <summary>Link lands before a wind crest, or as near as there is open ground.</summary>
        public void PlaceCrests(Func<int, int, int, System.Drawing.Point?> open)
        {
            foreach (var row in Things.Where(r => r[2] == Kinds["crest"]))
            {
                int key = row[0] << 8 | row[1], x = row[4] / 16, y = row[5] / 16;
                var spot = open(key, x, y + 2) ?? open(key, x, y);
                if (spot == null) Note(world.NameOf(key), "there is no open ground near the wind crest at column " + (x + 1) + ", row " + (y + 1) + ", so Link lands on it");
                var land = spot ?? new System.Drawing.Point(x, y);
                row[19] = land.X * 16 + 8;
                row[20] = land.Y * 16 + 8;
            }
        }

        /// <summary>A big chest remembers with its own flag, which it has once all chests are known.</summary>
        public void FinishChests() { foreach (var c in chests) c.Key[12] = c.Value[1]; }

        const int Taken = 72; // not a thing to place, only which flag turns on which signal. See THING_TAKEN in include/hackWorld.h of the game's source

        /// <summary>Chests, bombed walls and items that turn on a signal, once they all have their flags.</summary>
        public void FinishTaken(IEnumerable<Tuple<int, System.Drawing.Point, int, string>> rows)
        {
            foreach (var r in rows)
            {
                int sets = Signal(r.Item4);
                if (sets != 0 && r.Item3 != 0) Things.Add(new[] { r.Item1 >> 8, r.Item1 & 0xFF, Taken, 0, r.Item2.X * 16 + 8, r.Item2.Y * 16 + 8, 0, 0, sets, 0, 0, 0, r.Item3, 0, 0, 2, 1, 1, 0, 0, 0 });
            }
            if (Things.Count > WorldFile.MaxThings) throw new InvalidOperationException("There are more than " + WorldFile.MaxThings + " characters, signs, switches, gates, and chests or items with a signal in the world.");
        }

        const int Tag = 24, TagMoves = 1, TagSparkles = 2, TagStays = 4; // nor is this: what stands there can be moved with the Magnet, or always sparkles

        /// <summary>What the Magnet moves or leaves alone although it is of another kind, and what always sparkles. After everything else, in the order of tools/hack/minishmaker.py.</summary>
        public void FinishTags()
        {
            var count = new Dictionary<int, int>();
            Action<int, int, int, int, int, WorldLayout.Settings> add = (key, x, y, w, h, o) =>
            {
                int look = (o[Magnet.Moved] == "1" ? TagMoves : o[Magnet.Moved] == "0" ? TagStays : 0) | (o[Magnet.Sparkle] == "1" ? TagSparkles : 0), n;
                if (look == 0 || x < 0 || y < 0 || !Inside(key, x >> 4, y >> 4)) return;
                count.TryGetValue(key, out n);
                count[key] = ++n;
                if (n == Magnet.MostTags + 1) Note(world.NameOf(key), "more than " + Magnet.MostTags + " things are ticked for the Magnet or to sparkle, so the rest are not");
                if (n <= Magnet.MostTags) Things.Add(new[] { key >> 8, key & 0xFF, Tag, look, x, y, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2, w, h, 0, 0, 0 });
            };
            foreach (var t in world.Layout.Things)
            {
                int w = Clamp(Number(t.Set["w"], 1), 1, 6), h = Clamp(Number(t.Set["h"], 1), 1, 6);
                add(WorldBuild.KeyOf(t.Room), t.X * 16 + w * 8, t.Y * 16 + h * 8, w, h, t.Set);
            }
            foreach (var s in InOrder(world.Layout.Own).Where(s => s.Value["in"] == "1" && (s.Value[Magnet.Moved] != "" || s.Value[Magnet.Sparkle] != "")))
            {
                var e = Which(s.Key);
                if (!world.Rooms.ContainsKey(e[0])) continue;
                var b = world.OriginalEntity(e[0], e[1], e[2]);
                add(e[0], Number(s.Value["x"], b[8] | b[9] << 8), Number(s.Value["y"], b[10] | b[11] << 8), 1, 1, s.Value);
            }
            if (Things.Count > WorldFile.MaxThings) throw new InvalidOperationException("There are more than " + WorldFile.MaxThings + " characters, signs, switches, gates, and things that are ticked in the world.");
        }

        static WorldLayout.Step Step(string what, params string[] set)
        {
            var s = new WorldLayout.Step { What = what };
            for (int i = 0; i < set.Length; i += 2) s.Set[set[i]] = set[i + 1];
            return s;
        }

        int GreatFairy(WorldLayout.PlacedThing t, string where)
        {
            var o = t.Set;
            var gift = Or(o["item"], "heal");
            if (!WorldTables.FairyGifts.ContainsKey(gift)) { Note(where, "a great fairy can't give " + gift + ", so she heals"); gift = "heal"; }
            string given = "fairy@" + t.Room + ":" + t.X + "," + t.Y, x = (t.X * 16 + 8).ToString(), hello = Or(o["text"], "Welcome, traveler.\nLet me ease your weary heart.");
            var s = new WorldLayout.Scene { Name = "great fairy", Room = t.Room };
            s.Set["again"] = "1";
            s.Steps.Add(Step("walk", "who", "Link", "px", x, "py", ((t.Y + 4) * 16 + 8).ToString(), "speed", "normal"));
            s.Steps.Add(Step("face", "who", "Link", "face", "up"));
            s.Steps.Add(Step("fairy-rise", "px", x, "py", (t.Y * 16 + 8).ToString()));
            if (gift != "heal")
            {
                s.Steps.Add(Step("say", "text", hello, "unless", given));
                s.Steps.Add(Step("say", "text", Or(o["after"], "You are back. Rest here a while."), "when", given));
                s.Steps.Add(Step("item", "item", gift, "unless", given));
                s.Steps.Add(Step("signal", "signal", given));
            }
            else s.Steps.Add(Step("say", "text", hello));
            s.Steps.Add(Step("fade", "to", "white", "time", "0.5"));
            s.Steps.Add(Step("heal"));
            s.Steps.Add(Step("fairy-gone"));
            s.Steps.Add(Step("fade", "to", "from-white", "time", "0.5"));
            s.Steps.Add(Step("say", "text", Or(o["bye"], "May the wind be kind to you.")));
            scenes.Add(s);
            return scenes.Count;
        }

        int Who(int key, string name, string where, bool narrates)
        {
            if (name == "" || name.ToLowerInvariant() == "link") return 0;
            int n;
            if (people.TryGetValue(key + " " + name.ToLowerInvariant(), out n)) return n;
            if (narrates && WorldLayout.Same(name) == Narrator) return 0xFFFF;
            Note(where, "nobody in this room is called " + name);
            return 0xFFFF;
        }

        void CompileScenes()
        {
            if (scenes.Count > 255) throw new InvalidOperationException("There are more than 255 cutscenes in the world.");
            foreach (var s in scenes)
            {
                int key = WorldBuild.KeyOf(s.Room);
                var where = "Cutscene " + s.Name;
                bool opens = s.Set["start"] == "game";
                int seen = s.Set["again"] == "1" && !opens ? 0 : Signal("scene@" + s.Room + ":" + s.Name);
                if (opens && world.StartRoom != null && key != world.StartRoom.Key) // none is picked while only counting chest groups
                {
                    // Trying out another room is no reason to speak up.
                    if (world.Layout.StartId != s.Room) Note(where, "it opens a new game, but the game starts in another room");
                    opens = false;
                }
                Scenes.Add(new[] { key >> 8, key & 0xFF, opens ? 2 : s.Set["start"] == "enter" ? 1 : 0, opens && s.Set["dark"] == "1" ? 1 : 0, Signal(s.Set["when"]), Signal(s.Set["unless"]), seen, Steps.Count });
                foreach (var step in s.Steps)
                {
                    int op = Array.IndexOf(StepNames, step.What);
                    if (op < 0) { Note(where, "the game doesn't know the step " + step.What); continue; }
                    var row = CompileStep(key, step.What, step.Set, where);
                    if (row != null) Steps.Add(new[] { op }.Concat(row).Concat(new[] { Signal(step.Set["when"]), Signal(step.Set["unless"]) }).ToArray());
                }
                Steps.Add(new int[8]);
            }
            if (Steps.Count > 0xFFFF) throw new InvalidOperationException("The cutscenes have too many steps together.");
        }

        /// <summary>d, who, a, b and c of a step, or null to leave it out.</summary>
        int[] CompileStep(int key, string what, WorldLayout.Settings p, string where)
        {
            int d = 0, who = 0, a = 0, b = 0, c = 0;
            double seconds;
            if (!double.TryParse(Or(p["time"], "1"), NumberStyles.Float, CultureInfo.InvariantCulture, out seconds)) seconds = 1;
            int time = (int)(Math.Max(-600, Math.Min(600, seconds)) * 60);
            bool placed = p["x"] != "";
            if (p["px"] != "") { a = Number(p["px"], 0); b = Number(p["py"], 0); }
            else if (placed) { a = Number(p["x"], 0) * 16 + 8; b = Number(p["y"], 0) * 16 + 8; }
            if (Speaks.Contains(what)) who = what == "camera" && placed && p["who"] == "" ? 0xFFFF : Who(key, p["who"], where, CanNarrate(what));
            switch (what)
            {
                case "wait": a = Clamp(time, 1, 3600); break;
                case "say":
                case "ask":
                    a = Text(p["text"], what == "ask");
                    b = Signal(p["signal"]);
                    if (a == 0) return null;
                    break;
                case "camera": c = Look(CameraSpeeds, p["speed"], 2); d = p["together"] == "1" ? 1 : 0; break;
                case "walk":
                    if (!placed && p["px"] == "") { Note(where, "a walk step has no place to go to"); return null; }
                    c = Look(Speeds, p["speed"], 0x140);
                    d = p["together"] == "1" ? 1 : 0;
                    break;
                case "face": d = Look(Directions, p["face"], 2); break;
                case "show":
                case "hide": d = p["puff"] == "1" ? 1 : 0; break;
                case "emote": d = p["kind"] == "?" ? 1 : 0; break;
                case "sound": a = WorldTables.Sounds[Or(p["sound"], "secret")]; break;
                case "music":
                    a = p["music"] == "silence" ? 0xFFFF : Look(WorldTables.Music, p["music"], 0);
                    break;
                case "fade": d = Look(Fades, p["to"], 0); a = Clamp(256 / Math.Max(time, 4), 1, 64); break;
                case "shake": a = Clamp(time, 1, 600); d = Number(p["strength"], 1); break;
                case "item":
                    var given = BagOrItem(where, p["item"], Number(p, "amount", 1, 99, 1));
                    a = given[0];
                    if (a == 0) return null;
                    b = given[1];
                    break;
                case "clothes": a = Outfits.Number(world.Layout, p["outfit"]); break;
                case "signal":
                    a = Signal(p["signal"]);
                    d = p["off"] == "1" ? 1 : 0;
                    if (a == 0) return null;
                    break;
                case "warp":
                    if (!Regex.IsMatch(p["room"], "^[0-9A-Fa-f]+-[0-9A-Fa-f]+$")) { Note(where, "a step sends Link away, but not where to"); return null; }
                    int to = WorldBuild.KeyOf(p["room"]);
                    if (!Inside(to, Number(p["x"], 0), Number(p["y"], 0))) { Note(where, "the room that a step sends Link to is not in the game"); return null; }
                    c = b;
                    b = a;
                    a = to;
                    d = Look(Directions, p["face"], 2);
                    break;
            }
            return new[] { d, who, a, b, c };
        }

        /// <summary>The number of each room's dungeon. It comes from the name, like that of a signal.</summary>
        Dictionary<string, int> NumberDungeons()
        {
            var names = world.Layout.Setups.Where(s => s.Value["dungeon"].Trim() != "" && world.Rooms.ContainsKey(WorldBuild.KeyOf(s.Key)))
                .ToDictionary(s => s.Key, s => s.Value["dungeon"].Trim().ToLowerInvariant());
            var taken = new Dictionary<string, int>();
            foreach (var n in names.Values.Distinct().OrderBy(n => string.Concat(Encoding.UTF8.GetBytes(n).Select(b => b.ToString("x2"))), StringComparer.Ordinal))
            {
                if (taken.Count == Dungeons)
                {
                    world.Notes.Add("The game can have " + Dungeons + " dungeons, so \"" + n + "\" shares its keys with the other rooms");
                    continue;
                }
                int at = (int)(Crc(Encoding.UTF8.GetBytes(n)) % Dungeons);
                while (taken.ContainsValue(at)) at = (at + 1) % Dungeons;
                taken[n] = at;
            }
            return names.Where(n => taken.ContainsKey(n.Value)).ToDictionary(n => n.Key, n => 8 + taken[n.Value]);
        }

        void CompileRooms()
        {
            var dungeons = NumberDungeons();
            int dungeon;
            var setups = world.Layout.Setups.Where(s => s.Value.Any).ToDictionary(s => s.Key, s => s.Value);
            foreach (var kept in world.Rooms.Values.Where(r => r.Keep).Select(r => WorldBuild.IdOf(r.Key)))
                if (!setups.ContainsKey(kept)) setups[kept] = new WorldLayout.Settings();
            foreach (var s in setups.OrderBy(s => WorldBuild.KeyOf(s.Key)))
            {
                BuiltRoom m;
                int key = WorldBuild.KeyOf(s.Key);
                if (!world.Rooms.TryGetValue(key, out m)) continue;
                var o = s.Value;
                Rooms.Add(new[] { m.Area, m.Room, Look(WorldTables.Music, o["music"], 0xFF), m.Keep ? m.OwnChests ? 2 : 1 : 0,
                    o["light"] == "" || o["light"] == "100" ? 0xFFFF : Number(o["light"], 100) * 256 / 100, Signal(o["beaten"]), dungeons.TryGetValue(s.Key, out dungeon) ? dungeon : 0,
                    o["sky"] == "yes" ? 1 : o["sky"] == "no" ? 2 : 0, Look(WorldTables.Music, o["nightmusic"], 0xFF),
                    Look(Climates, o["climate"], 0) | Look(Climates, o["nightclimate"], 0) << 4,
                    WeatherOf(o), 0, WeatherOf(o) != 0 ? Signal(o["weatherwhen"]) : 0 });
            }
            foreach (var p in world.Rooms.Values.OrderBy(m => m.Key).SelectMany(m => m.Phases)) p.When = Signal(p.Signal);
        }

        // An entity of an original room: its list, its number and which copy of it, from "03-01|0|7+2".
        static int[] Which(string key)
        {
            var p = key.Split('|', '+');
            return new[] { WorldBuild.KeyOf(p[0]), int.Parse(p[1]), int.Parse(p[2]), p.Length > 3 ? int.Parse(p[3]) : 0 };
        }

        readonly Dictionary<string, int[]> copies = new Dictionary<string, int[]>();

        void CompileOriginals()
        {
            foreach (var s in InOrder(world.Layout.Own))
            {
                var e = Which(s.Key);
                var o = s.Value;
                if (!world.Rooms.ContainsKey(e[0]) || o["in"] == "") continue; // or only its mark is hidden
                bool inside = o["in"] == "1";
                int x = Number(o["x"], 0xFFFF), y = Number(o["y"], 0xFFFF);
                if (inside && x != 0xFFFF && !Inside(e[0], x / 16, y / 16))
                {
                    Note(world.NameOf(e[0]), "something of the original room was moved outside it, so it is left out");
                    inside = false;
                }
                if (e[3] != 0 && !inside) continue;
                var row = new[] { e[0] >> 8, e[0] & 0xFF, e[1], e[2], e[3] != 0 ? 2 : inside ? 1 : 0, Number(o["camera"], -1) < 0 ? 0 : o["camera"] == "0" ? 0xFF : Math.Min(254, Number(o["camera"], 0)), x, y };
                Originals.Add(row);
                if (e[3] != 0) copies[s.Key] = row;
            }
        }

        static IEnumerable<KeyValuePair<string, WorldLayout.Settings>> InOrder(IEnumerable<KeyValuePair<string, WorldLayout.Settings>> own)
        {
            return own.OrderBy(s => string.Concat(Which(s.Key).Select(n => n.ToString("D8"))));
        }

        /// <summary>The items on the ground of the original rooms that turn on a signal: room, place, flag and signal.</summary>
        public IEnumerable<Tuple<int, System.Drawing.Point, int, string>> TakenOriginals()
        {
            foreach (var s in InOrder(world.Layout.Own).Where(s => s.Value["in"] == "1" && s.Value["sets"] != ""))
            {
                var e = Which(s.Key);
                if (!world.Rooms.ContainsKey(e[0])) continue;
                var b = world.OriginalEntity(e[0], e[1], e[2]);
                if ((b[0] & 15) != 6 || b[2] != 0 || b[14] == 0) continue;
                int flag = copies.ContainsKey(s.Key) ? copies[s.Key][5] : b[15] == 0 && e[3] == 0 ? b[14] : 0;
                if (flag != 0) yield return Tuple.Create(e[0], new System.Drawing.Point(Number(s.Value["x"], b[8] | b[9] << 8) >> 4, Number(s.Value["y"], b[10] | b[11] << 8) >> 4), flag, s.Value["sets"]);
            }
        }

        /// <summary>Originals that lie on the ground have a flag, so that they are taken once. A copy gets one of its own.</summary>
        public void FlagItems()
        {
            var found = new List<string>();
            foreach (var s in world.Layout.Own)
            {
                var e = Which(s.Key);
                if (!world.Rooms.ContainsKey(e[0]) || s.Value["in"] != "1") continue;
                var b = world.OriginalEntity(e[0], e[1], e[2]);
                if ((b[0] & 15) != 6 || b[2] != 0 || b[14] == 0) continue;
                if (copies.ContainsKey(s.Key)) found.Add(s.Key);
                world.Groups.Take(e[0], b[14], (b[8] | b[9] << 8) >> 4, (b[10] | b[11] << 8) >> 4, e[3] != 0 ? null : ChestGroups.Item);
            }
            foreach (var key in found) copies[key][5] = Math.Max(0, world.Groups.Free(Which(key)[0], copies[key][6] >> 4, copies[key][7] >> 4, ChestGroups.Item));
        }
    }
}
