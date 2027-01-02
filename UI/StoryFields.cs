using System;
using System.Collections.Generic;
using System.Linq;
using MinishMaker.Core;

namespace MinishMaker.UI
{
    /// <summary>What can be filled in for characters, signs, switches, doors, rooms and cutscenes. The keys match tools/hack/story.py.</summary>
    static class StoryFields
    {
        public static readonly KeyValuePair<string, string>[] Items = Field.Pairs(
            "", "Nothing", "rupee-1", "Green rupee (1)", "rupee-5", "Blue rupee (5)", "rupee-20", "Red rupee (20)", "rupee-50", "Big rupee (50)",
            "rupee-100", "Big blue rupee (100)", "rupee-200", "Big red rupee (200)", "small-key", "Small key", "big-key", "Big key", "dungeon-map", "Dungeon map", "compass", "Compass", "heart-piece", "Piece of heart",
            "heart-container", "Heart container", "breath-seed", "Breath Seed (one more section of stamina)", "sword", "Sword", "white-sword-1", "White Sword (1 copy of Link)", "white-sword-2", "White Sword (2 copies)", "four-sword", "Four Sword (3 copies)", "shield", "Shield", "bombs", "Bombs", "bomb-bag", "Bigger bomb bag",
            "bow", "Bow", "quiver", "Bigger quiver", "boomerang", "Boomerang", "gust-jar", "Gust jar", "glider", "Windcap", "lantern", "Lantern",
            "cane", "Wand", "hush-bell", "Stop (holds a drift stone)", "rime-lily", "Chill (freezes water)", "lodestone", "Magnet", "mirror", "Mirror (makes a copy of Link)", "mole-mitts", "Mole mitts", "boots", "Pegasus boots", "flippers", "Flippers", "bracelets", "Power bracelets",
            "bottle", "Empty bottle", "wallet", "Bigger wallet", "ocarina", "Ocarina of Wind", "shells-30", "Mysterious shells (30)").Concat(Pieces("kinstone-", "Kinstone: ")).Concat(Skills("Sword skill: ")).ToArray();

        /// <summary>The kinstone pieces. Two pieces fit only if they have the same name.</summary>
        static KeyValuePair<string, string>[] Pieces(string key, string label)
        {
            return WorldTables.Pieces.Keys.Select(p => new KeyValuePair<string, string>(key + p, label + (label == "" ? char.ToUpper(p[0]) + p.Substring(1) : p).Replace('-', ' '))).ToArray();
        }

        /// <summary>How a kinstone can be hidden.</summary>
        public static readonly KeyValuePair<string, string>[] Hiding = Field.Pairs("", "Lies in the open", "touch", "Only a twinkle, until Link steps on it", "cover", "Under a bush, a rock or a place to dig");

        /// <summary>The shapes of a metal thing. An empty setting is the first one.</summary>
        public static readonly KeyValuePair<string, string>[] Metals = Field.Pairs("slab", "Metal slab", "block", "Metal block", "chest", "Metal chest");
        public static readonly KeyValuePair<string, string>[] PieceShapes = Field.Pairs("flat", "Flat piece to walk on, like a bridge", "block", "Block in the way, like a boulder");
        public static KeyValuePair<string, string> MetalOf(WorldLayout.Settings set) { return Metals.Concat(Metals.Take(1)).First(m => m.Key == set["shape"] || set["shape"] == ""); }

        static KeyValuePair<string, string>[] Skills(string before)
        {
            return Field.Pairs("spin-attack", "Spin attack", "roll-attack", "Roll attack", "dash-attack", "Dash attack", "rock-breaker", "Rock breaker", "sword-beam", "Sword beam",
                "peril-beam", "Peril beam", "great-spin", "Great spin", "down-thrust", "Down thrust", "fast-spin", "Faster spin", "fast-split", "Faster split", "long-spin", "Longer great spin")
                .Select(s => new KeyValuePair<string, string>(s.Key, before + s.Value)).ToArray();
        }

        static readonly KeyValuePair<string, string>[] Music = Field.Pairs(
            "", "The area's own music", "silence", "No music", "hyrule-field", "Hyrule Field", "hyrule-town", "Hyrule Town", "minish-woods", "Minish Woods",
            "minish-village", "Minish Village", "lost-woods", "Lost woods", "castor-wilds", "Castor Wilds", "wind-ruins", "Wind Ruins", "mt-crenel", "Mt. Crenel",
            "crenel-storm", "Mt. Crenel, storm", "royal-valley", "Royal Valley", "cloud-tops", "Cloud Tops", "beanstalk", "Beanstalk", "house", "House",
            "cave", "Cave", "fairy-fountain", "Fairy fountain", "witch", "Witch's hut", "dojo", "Dojo", "festival", "Festival", "hyrule-castle", "Hyrule Castle",
            "dark-castle", "Dark Hyrule Castle", "sanctuary", "Sanctuary", "deepwood", "Dungeon: Deepwood Shrine", "cave-of-flames", "Dungeon: Cave of Flames",
            "fortress", "Dungeon: Fortress of Winds", "droplets", "Dungeon: Temple of Droplets", "palace", "Dungeon: Palace of Winds", "crypt", "Royal Crypt",
            "fight", "Fight", "boss", "Boss", "vaati", "Vaati", "ezlo", "Ezlo", "story", "Story", "title", "Title screen");

        static readonly KeyValuePair<string, string>[] Sounds = Field.Pairs(
            "secret", "Secret found", "big-secret", "Big secret found", "quest-done", "Quest done", "item", "Item found", "button", "Button", "hit", "Hit",
            "jump", "Jump", "splash", "Splash", "rupee", "Rupee", "heart", "Heart", "error", "Not possible", "appear", "Magic", "charge", "Power charging", "stairs", "Stairs");

        static readonly KeyValuePair<string, string>[] Faces = Field.Pairs("down", "Down", "up", "Up", "left", "Left", "right", "Right");
        static readonly KeyValuePair<string, string>[] Speeds = Field.Pairs("slow", "Slow", "normal", "Normal", "fast", "Fast");
        static readonly KeyValuePair<string, string>[] CameraSpeeds = Field.Pairs("slow", "Slow", "normal", "Normal", "fast", "Fast", "instant", "At once");

        public const string AboutSparkle = "Without this, it only sparkles while the Magnet can move it and Link has the Magnet on A, B or L.";
        const string AboutSignals = "A signal is a name you make up, such as \"bridge open\". It is off until something turns it on. The game remembers it, in every room. The signals \"day\", \"night\", \"dusk\" and \"dawn\" are on at that time, and turning one on makes it that time.";
        const string AboutWords = "Long lines fold by themselves. {Link} is the player's name, and {red} and {white} change the color.";

        const string Usual = " Leave it empty for the usual words.";

        static KeyValuePair<string, string>[] Looks { get { return People.All.Select(p => new KeyValuePair<string, string>(p.Id, p.Name)).ToArray(); } }

        static readonly Field When = Field.Signal("when", "Only there while this signal is on", AboutSignals);
        static readonly Field Unless = Field.Signal("unless", "Gone once this signal is on", AboutSignals);
        /// <summary>For anything that can be there only by day or only by night.</summary>
        public static readonly Field There = Field.Pick("there", "There", Field.Pairs("", "Always", "day", "Only by day", "night", "Only by night"), "", "Day is from 6:00 to 19:00. Enemies come and go while Link watches. Anything else changes when he comes back to the room.");
        public const string Opens = "Opening it turns on this signal", Takes = "Taking it turns on this signal";
        static readonly Field Fresh = Field.Tick("fresh", "As new each time Link comes in", "Its signal goes off then.");
        static Field Number(string key, string label, int min, int max, int normal) { var f = Field.Number(key, label, min, max); f.Else = normal.ToString(); return f; }
        public static Field Turns(string label) { return Field.Signal("sets", label, AboutSignals); }

        /// <summary>What a character does with kinstones. What they say about fusing shows once there is a piece to fuse.</summary>
        static IEnumerable<Field> Kinstones(WorldLayout.Settings set)
        {
            yield return Field.Pick("fuse", "Fuses kinstones: the piece that fits", Field.Pairs("", "Doesn't fuse").Concat(Pieces("", "")).ToArray());
            if (set["fuse"] != "")
            {
                yield return Field.Signal("fused", "Fusing turns on this signal", "Give a gate or a big chest the same signal, in any room, and the fusion opens it. " + AboutSignals);
                yield return Field.Text("offer", "Asks for the piece", "Leave this empty for: " + WorldStory.Offer.Replace("\n", " "));
                yield return Field.Text("fits", "Says when the pieces fit", "Leave this empty for: " + WorldStory.Fits.Replace("\n", " "));
                yield return Field.Text("decline", "Says when Link doesn't fuse", "Leave this empty for: " + WorldStory.Decline);
            }
            yield return new Field { Kind = Field.As.Number, Key = "need", Label = "Waits until Link has found this many kinstones", Min = 0, Max = 999,
                Help = "Until then they only talk: no gift, signal or cutscene. {found} in their words is how many Link has found." };
            if (set["need"] != "" && set["need"] != "0") yield return Field.Text("enough", "Says once he has that many", "Leave this empty to say the same as before. {found} is how many Link has found.");
        }

        /// <summary>Whether other fields come or go with this one.</summary>
        public static bool ShowsMore(string key, string was, string now) { return (key == "look" && (was == "window") != (now == "window")) || (key == "fuse" && (was == "") != (now == "")) || (key == "need" && (was == "" || was == "0") != (now == "" || now == "0")); }

        /// <summary>The fields of a thing on the map, or null if it has none.</summary>
        public static List<Field> Of(string name, KeyValuePair<string, string>[] scenes, WorldLayout.Settings set)
        {
            var scene = scenes.Length == 0 ? new Field[0] : new[] { Field.Pick("scene", "Starts the cutscene", Field.Pairs("", "None").Concat(scenes).ToArray()) };
            switch (name)
            {
                case "person":
                    return new[]
                    {
                        new Field { Kind = Field.As.Name, Key = "id", Label = "Name, for cutscenes" },
                        Field.Pick("look", "Look", Looks, People.All[0].Id),
                        Field.Pick("face", "Facing", Faces, "down"),
                        Field.Text("text", "Says", AboutWords),
                        Field.Pick("item", "Gives Link, once", QuestFields.Goods),
                        Field.Text("after", "Says from then on", "What they say after the gift, or once the signal below is on."),
                        Turns("Talking turns on this signal"),
                        Field.Signal("done", "Or says that once this signal is on", AboutSignals),
                    }.Concat(scene).Concat(new[] { There, When, Unless }).Concat(Kinstones(set)).ToList();
                case "teacher":
                    return new[]
                    {
                        new Field { Kind = Field.As.Name, Key = "id", Label = "Name, for cutscenes" },
                        Field.Pick("look", "Look", Looks, People.All[0].Id),
                        Field.Pick("face", "Facing", Faces, "down"),
                        Field.Pick("skill", "Teaches", Skills(""), "spin-attack"),
                        Field.Pick("need", "Link must have first, besides a sword", Field.Pairs("", "What the skill usually needs", "none", "Nothing").Concat(Items.Where(i => i.Key != "" && !i.Key.StartsWith("rupee"))).ToArray(), "",
                            "The dash attack usually needs the boots, the down thrust the Windcap, the great spin and the faster spin the spin attack, and the longer spin the great spin."),
                        Field.Number("show", "Times Link must show the skill (0: none)", 0, 9, "1"),
                        Field.Text("text", "Says before teaching", AboutWords + Usual),
                        Field.Text("practice", "Asks Link to show it", "Explain how to do the skill. Without your own words they do that by themselves."),
                        Field.Text("after", "Says once Link can do it", AboutWords + Usual),
                        Field.Text("notready", "Says while Link isn't ready", "That is without a sword, or without what he must have first." + Usual),
                        Turns("Showing it turns on this signal"),
                    }.Concat(scene).Concat(new[] { There, When, Unless, Field.Note("For the rock breaker, put a pot nearby. The peril beam works when Link has one heart left.") }).ToList();
                case "figurine":
                    return new List<Field>
                    {
                        Field.Number("figure", "Which figurine (0: one Link doesn't have)", 0, WorldStory.LastFigurine, "0", "The numbers are those of the game's own figurine list."),
                        Turns("Taking it turns on this signal"), There, When, Unless,
                        Field.Note("Link takes it once. It opens the game's figurine page, and stays in his collection.")
                    };
                case "gallery":
                    return new List<Field> { Field.Text("text", "Says first", AboutWords), Field.Note("Link looks through all the figurines he has found.") };
                case "figurine-machine":
                    return new List<Field>
                    {
                        Field.Number("price", "Price in mysterious shells", 0, 999, "5"), Field.Text("text", "Asks", AboutWords + Usual),
                        Field.Note("Link gets a figurine that he doesn't have yet. The first 130 can come out.")
                    };
                case "game":
                    return new[]
                    {
                        new Field { Kind = Field.As.Name, Key = "id", Label = "Name, for cutscenes" },
                        Field.Pick("look", "Look", Looks, People.All[0].Id),
                        Field.Pick("face", "Facing", Faces, "down"),
                        Field.Note("When Link says yes, everything under \"Minigame pieces\" in this room appears. He wins by getting all of it in time."),
                        Field.Text("text", "Asks", AboutWords + Usual),
                        Field.Number("price", "Price in rupees", 0, 999, "10"),
                        Field.Number("time", "Seconds (0: no clock)", 0, 250, "30"),
                        Field.Pick("item", "Prize for the first win", QuestFields.Goods),
                        Field.Number("again", "Rupees for each later win", 0, 250, "20", "Without a first prize, the first win gives these too."),
                        Field.Text("after", "Says when Link wins", AboutWords + Usual),
                        Field.Text("lost", "Says when Link loses", AboutWords + Usual),
                        Turns("Winning turns on this signal"),
                    }.Concat(scene.Select(s => Field.Pick(s.Key, "Winning starts the cutscene", s.Choices))).Concat(new[] { There, When, Unless }).ToList();
                case "game-piece":
                    var about = Field.Note("It appears when someone in this room with a minigame starts the game.");
                    switch (set["piece"])
                    {
                        case "flag": return new List<Field> { about, Field.Note("Link gets it by touching it.") };
                        case "puffling": return new List<Field> { about, Field.Note("It runs from Link, a little slower than he does. He gets it by catching up.") };
                        case "enemy":
                            return new List<Field> { about, Field.Pick("enemy", "Which enemy", Thing.All.Where(t => t.Enemy && !t.Lasting).Select(t => new KeyValuePair<string, string>(t.Id, t.Name)).ToArray(), "octorok") };
                        default:
                            return new List<Field>
                            {
                                about, Field.Note("Link hits it with a sword, arrow, boomerang or bomb."), Field.Number("move", "Slides this many tiles to each side", 0, 6, "0"),
                                Field.Pick("face", "Slides", Field.Pairs("down", "Up and down", "right", "Left and right"), "down")
                            };
                    }
                case "for-sale": return QuestFields.Trade(true).Concat(new[] { There, When, Unless }).ToList();
                case "cook-pot":
                    return new List<Field>
                    {
                        Field.Note("Link walks up to it and presses A, puts in up to four of his items, and gets what your recipes say. Make those under Items, Recipes."),
                        Field.Pick("there", "The fire burns", Field.Pairs("", "Always", "day", "Only by day", "night", "Only by night")),
                        Field.Signal("when", "The fire only burns while this signal is on", AboutSignals), Field.Signal("unless", "The fire goes out once this signal is on", AboutSignals),
                        Field.Text("text", "Says when there is no fire", "Leave it empty for the usual words. " + AboutWords)
                    };
                case "sign":
                    return new[] { Field.Text("text", "Reads", AboutWords), Field.Tick("hidden", "No picture (I drew the sign myself)"), Turns("Reading it turns on this signal") }
                        .Concat(scene).Concat(new[] { There, When, Unless }).ToList();
                case "switch":
                    return new List<Field> { Turns("Hitting it turns on this signal"), Field.Note("Link hits it with his sword. Give a gate the same signal, and the switch opens it.") };
                case "button":
                    return new[] { Turns("Standing on it turns on this signal"), Field.Tick("hold", "Only while something is on it"), Field.Tick("heavy", "Link is too light for it", "Then only a block, a statue, a pot or a copy of Link presses it."),
                        Field.Tick("hidden", "No picture (I drew the button myself)"), Fresh }.Concat(scene).Concat(new[] { Field.Note("Blocks, statues, pots and copies of Link press it too.") }).ToList();
                case "door":
                    return new List<Field>
                    {
                        Field.Signal("when", "Opens when this signal is on", AboutSignals), Field.Number("w", "Tiles wide", 1, 8), Field.Number("h", "Tiles high", 1, 8),
                        Field.Note("To open it when all enemies are beaten, name a signal for that under \"This room\".")
                    };
                case "key-door":
                    return new List<Field>
                    {
                        Field.Number("w", "Tiles wide", 1, 8), Field.Number("h", "Tiles high", 1, 8),
                        Field.Note("It opens for good when Link walks into it with a small key. Small keys can lie on the ground, sit in chests or be given by characters. They only work in the dungeon where he found them, which you name in the Room tab.")
                    };
                case "boss-door":
                    return new List<Field>
                    {
                        Field.Number("w", "Tiles wide", 1, 8), Field.Number("h", "Tiles high", 1, 8),
                        Field.Note("Link opens it with A once he has the big key of this dungeon. Put that key on the ground or in a chest, in a room of the same dungeon. Name the dungeon in the Room tab.")
                    };
                case "boss":
                    bool own = set["look"].StartsWith("big-chuchu") || set["look"] == "madderpillar", worm = set["look"].StartsWith("mold");
                    return new[]
                    {
                        Field.Pick("look", "Which boss", Bosses, "octorok"),
                        own ? Field.Note("It keeps its own size and health.") : worm ? Field.Note("It keeps its own size.")
                            : Field.Pick("size", "Size", Field.Pairs("normal", "Normal", "large", "Large", "huge", "Huge"), "large"),
                        own ? null : Field.Pick("health", "Health", Field.Pairs("weak", "Weak", "normal", "Normal", "strong", "Strong", "mighty", "Mighty"), "normal"),
                        Field.Pick("music", "Music in the fight", Field.Pairs("", "Boss music", "0", "The room's own music"), ""),
                        Field.Pick("item", "Leaves behind", Items.Concat(QuestFields.Carried).ToArray()),
                        Turns("Beating it turns on this signal"),
                        Field.Signal("calm", "On, except during the fight", "Give a gate this signal, and it shuts when the fight starts and opens when the boss is beaten."),
                        Field.Note("The boss comes when Link has walked a few steps into the room. Once beaten it stays away."), There, When, Unless
                    }.Where(f => f != null).ToList();
                case "big-chest":
                    return new List<Field> { Field.Pick("item", "Holds", Items.Skip(1).Concat(QuestFields.Carried).ToArray(), "rupee-20"), Turns(Opens), Field.Signal("when", "Appears when this signal is on", AboutSignals) };
                case "spot":
                    return new[] { Field.Note("Link can't see this. It works when he walks over it."), Field.Number("w", "Tiles wide", 1, 63), Field.Number("h", "Tiles high", 1, 63) }
                        .Concat(scene).Concat(new[] { Field.Text("text", "Shows these words", AboutWords), Turns("Turns on this signal"),
                            Field.Tick("again", "Works every time, not just once"), There, Field.Signal("when", "Only works while this signal is on", AboutSignals), Field.Signal("unless", "Stops once this signal is on", AboutSignals) }).ToList();
                case "great-fairy":
                    return new List<Field>
                    {
                        Field.Note("She rises here when Link steps on the marked tiles below her."),
                        Field.Pick("item", "Gives Link, once", Field.Pairs("heal", "Only full health", "bomb-bag", "Bigger bomb bag", "quiver", "Bigger quiver", "wallet", "Bigger wallet"), "heal"),
                        Field.Text("text", "Says first", AboutWords), Field.Text("after", "Says on later visits, after a gift", AboutWords), Field.Text("bye", "Says when she leaves", AboutWords)
                    };
                case "kinstone":
                    return new List<Field>
                    {
                        Field.Pick("piece", "Piece", Pieces("", ""), "green-1", "Enemies and grass can drop green, blue and red ones too. Gold ones are only where you put them."),
                        Field.Pick("hide", "Hidden", Hiding), Turns("Finding it turns on this signal"), There, When, Unless,
                        Field.Note("Link finds it once, and it counts. The Map page of his menu shows how many he has found, and a character can wait for a number of them.")
                    };
                case "light":
                    bool window = set["look"] == "window";
                    return new[]
                    {
                        Field.Pick("look", "Kind", Field.Pairs("lamp", "Glow of a lamp", "small", "Small glow", "window", "Lit window"), "lamp"),
                        Field.Pick("color", "Color", Field.Pairs("warm", "Warm yellow", "white", "White", "blue", "Blue"), "warm"),
                        window ? Field.Number("w", "Tiles wide", 1, 4) : null, window ? Field.Number("h", "Tiles high", 1, 4) : null,
                        Field.Tick("always", "Shines by day too"),
                        Field.Note("It gets brighter as it gets dark. Draw the lamp or window itself with tiles, and put the light on top. Tick \"Time of day\" under Show to see it."),
                        When, Unless
                    }.Where(f => f != null).ToList();
                case "warmth":
                    return new List<Field>
                    {
                        Field.Note("Link can't see this. While he stands in it, it is warmer or colder than in the rest of the room: for a hot spring, a sunny spot, shade or a draft."),
                        Field.Pick("by", "Here it is", Field.Pairs("much-warmer", "Much warmer", "warmer", "Warmer", "colder", "Colder", "much-colder", "Much colder"), "warmer"),
                        Field.Number("w", "Tiles wide", 1, 63), Field.Number("h", "Tiles high", 1, 63),
                        Field.Note("Much warmer or much colder hurts after a while, even in a room with a pleasant temperature. Water, ice, lava and fire need no spot of their own."),
                        There, Field.Signal("when", "Only works while this signal is on", AboutSignals), Field.Signal("unless", "Stops while this signal is on", AboutSignals)
                    };
                case "wardrobe":
                    return new List<Field>
                    {
                        Field.Note("Link opens it from the front, tries on his outfits and keeps the one that he picks, also after saving. Each is his clothes, hat and parachute together. Until he has found his hat, he goes without it in all of them."),
                        Field.Note("It shows every outfit on the Sprites tab: those that come with MinishMaker and your own. It is a tile and a half wide and three high, and its doors are on this tile, so leave the tile below it free."),
                        When, Unless
                    };
                case "crest":
                    return new List<Field>
                    {
                        Field.Note("Link wakes it by reading it. From then on he can play the Ocarina of Wind anywhere but in a dungeon, and fly back here."),
                        new Field { Kind = Field.As.Name, Key = "name", Label = "Name on the travel map", Help = "Leave this empty for the name of its region on the World board." },
                        Field.Text("text", "Reads", "Leave this empty to say that it is awake. " + AboutWords),
                        Turns("Waking it turns on this signal")
                    };
                case "fairy": return new List<Field> { Field.Note("A small fairy. She heals Link when he touches her, and is back when he returns to the room.") };
                case "fairy-fountain": return new List<Field> { Field.Note("Four small fairies. The room plays the fairy fountain music, unless you pick other music under \"This room\".") };
                case "block":
                    return new List<Field>
                    {
                        Field.Note("Link pushes it one tile at a time. It stops at walls, water and holes, and is back in its place when he returns to the room."),
                        Field.Pick("face", "Goes", Field.Pairs("", "Any way", "down", "Only down", "up", "Only up", "left", "Only left", "right", "Only right")),
                        Field.Tick("once", "Only moves once", "With one way to go and a signal, it also stays where it was pushed."), Turns("Pushing it turns on this signal"),
                        Field.Number("w", "Tiles wide", 1, 4), Field.Number("h", "Tiles high", 1, 4),
                        Field.Number("links", "How many Links it takes", 1, 4), Field.Note("For two, Link needs the Mirror, or clone tiles and a White Sword. For more, clone tiles and a better sword."), There, When, Unless
                    };
                case "drift-stone":
                    return new List<Field>
                    {
                        Field.Note("Link can't push it. He uses Stop on it from up to 6 tiles away, and it goes still. Every hit then gathers in it, 5 at most, and when it wakes it flies off the way of the last hit. Using Stop again wakes it early."),
                        Field.Pick("seconds", "Stays still for", Field.Pairs("3", "3 seconds", "5", "5 seconds", "8", "8 seconds", "12", "12 seconds"), "5"),
                        Field.Pick("far", "Each hit sends it", Field.Pairs("1", "1 tile", "2", "2 tiles", "3", "3 tiles", "4", "4 tiles"), "2"),
                        Field.Note("It flies over holes, water and lava, and stops at walls. It hurts enemies, throws levers and switches, breaks pots, and holds floor buttons down. If it falls in, or Link comes back to the room, it is where you put it again."), There, When, Unless
                    };
                case Magnet.Tiles:
                    return new List<Field>
                    {
                        Field.Note("The tiles that are drawn here lift off the map as one piece when Link uses the Magnet. He can put them down somewhere else in the room, and they are back when he returns. Moving this mark does not move the drawing."),
                        Field.Pick("shape", "It is a", PieceShapes, "flat"),
                        Field.Number("w", "Tiles wide", 1, Magnet.MostSide), Field.Number("h", "Tiles high", 1, Magnet.MostSide, "", "Up to " + Magnet.MostTiles + " tiles in all."),
                        Field.Note(set["shape"] == "block" ? "It is in the way, and holds floor buttons down." : "Link walks on it. Over water or a hole it is a bridge."),
                        Field.Note(set["leaves"] == "" ? "Left behind: the ground that is most common around it." : "Left behind: ground tile " + set["leaves"] + "."),
                        Field.Tick(Magnet.Sparkle, "Always sparkles", AboutSparkle), There, When, Unless
                    };
                case "metal":
                    var metal = MetalOf(set).Key;
                    return new[]
                    {
                        Field.Note("Link can't push it. He holds the Magnet's button to lift it from up to 5 tiles away, and moves it with the D-pad while he stands still. It floats over water, holes and lava, and stops at walls. Dropped on an enemy, it hurts."),
                        Field.Note(metal == "slab" ? "Link walks on it. Over water or a hole it is a bridge, if it touches ground or another slab. Away from both it falls in."
                            : metal == "block" ? "It is in the way, and holds floor buttons down. It sinks in water, and he can lift it out again."
                            : "It opens once it stands on dry ground. Put it in a lake and Link has to drag it out first. It stays empty once he has opened it. It holds floor buttons down too."),
                        metal == "chest" ? Field.Pick("item", "Holds", Items.Skip(1).Concat(QuestFields.Carried).ToArray(), "rupee-20") : Field.Number("w", "Tiles wide", 1, 4),
                        metal == "chest" ? Turns(Opens) : Field.Number("h", "Tiles high", 1, 4),
                        Field.Note("What falls into a hole or lava, or is left behind when Link leaves the room, is where you put it again."), Field.Tick(Magnet.Sparkle, "Always sparkles", AboutSparkle), There, When, Unless
                    }.Where(f => f != null).ToList();
                case "lever":
                    return new List<Field> { Turns("Hitting it turns this signal on, and off again"), Fresh, Field.Note("Link hits it with his sword, an arrow or the boomerang."), There, When, Unless };
                case "pull-lever":
                    return new List<Field>
                    {
                        Turns("Pulling it all the way turns on this signal"), Field.Pick("face", "Link pulls it", Faces, "down"), Field.Number("far", "How many tiles", 1, 6),
                        Field.Tick("back", "Turn the signal off again once it has slid back"), Field.Note("Link holds R and walks backwards. It needs open ground on that side.")
                    };
                case "torch":
                    return new List<Field>
                    {
                        Field.Note("Link lights it with the lantern. In a dark room it lights up the ground around it."), Turns("Burning turns on this signal"), Field.Tick("lit", "Burns from the start"),
                        Field.Pick("seconds", "Goes out", Field.Pairs("", "Never", "3", "After 3 seconds", "5", "After 5 seconds", "10", "After 10 seconds", "20", "After 20 seconds", "40", "After 40 seconds")), Fresh, There, When, Unless
                    };
                case "eye":
                    return new List<Field>
                    {
                        Turns("An arrow turns on this signal"), Field.Pick("face", "Looks", Faces, "down", "Link has to shoot it from that side."),
                        Field.Pick("seconds", "Opens again", Field.Pairs("", "Never", "2", "After 2 seconds", "3", "After 3 seconds", "5", "After 5 seconds", "8", "After 8 seconds")),
                        Field.Signal("done", "Stays shut once this signal is on", "For several eyes that Link has to hit in time: join them with a rule, and put the rule's signal here."),
                    };
                case "clone":
                    return new List<Field> { Field.Note("Link charges his sword and walks over the clone tiles to make copies of himself. Put 2 next to each other for one copy, 3 for two and 4 for three. He needs a White Sword or the Four Sword.") , There, When, Unless };
                case "minecart":
                    return new List<Field>
                    {
                        Field.Note("Link rides from here to the other end and back. He hops off past the end, so leave open ground there. It waits where he left it. A room can have four."),
                        Field.Path("The rails", "Click each corner, then the end."), Field.Tick("hidden", "No picture (I drew the rails myself)")
                    };
                case "platform":
                    return new List<Field>
                    {
                        Field.Note("It carries Link over holes and water. Put one end next to the ground."), Field.Path("Where it goes", "Click each stop in turn."),
                        Field.Pick("trip", "Then it", Field.Pairs("back", "Comes back the same way", "around", "Goes straight to the start again", "once", "Stays there"), "back"),
                        Number("w", "Tiles wide", 1, 6, 2), Number("h", "Tiles high", 1, 6, 2), Field.Pick("speed", "Speed", Speeds, "normal"),
                        Field.Pick("wait", "Rests at the ends", Field.Pairs("0", "Not at all", "0.5", "Half a second", "1", "1 second", "2", "2 seconds", "4", "4 seconds"), "1"),
                        Field.Tick("waits", "Only sets off with Link on it"), Field.Signal("when", "Only moves while this signal is on", AboutSignals), Field.Signal("unless", "Stops while this signal is on", AboutSignals)
                    };
                case "rule":
                    return new[]
                    {
                        Field.Note("Link can't see this. It watches signals in this room, and turns on another one."),
                        Field.Pick("rule", "When", Field.Pairs("all", "All of them are on", "any", "Any of them is on", "order", "They go on in this order", "timer", "They are on, for a while", "not", "Not all of them are on"), "all")
                    }.Concat(Enumerable.Range(1, 5).Select(n => Field.Signal("in" + n, "Signal " + n, AboutSignals))).Concat(new[]
                    {
                        Turns("Turns on this signal"), Field.Tick("stays", "It stays on for good"),
                        Field.Pick("seconds", "For a while means", Field.Pairs("3", "3 seconds", "5", "5 seconds", "10", "10 seconds", "15", "15 seconds", "20", "20 seconds", "30", "30 seconds", "60", "A minute"), "10"),
                        Field.Note("In the wrong order they all go off again. After a while they go off too, so Link can try once more.")
                    }).ToList();
                case "shrink": return new List<Field> { Field.Note("A stump that shrinks Link. He hops on and presses R. The same stump makes him big again.") };
            }
            return null;
        }

        /// <summary>The names match Bosses in Core/WorldStory.cs. Most of them are enemies too.</summary>
        static readonly KeyValuePair<string, string>[] Bosses = WorldStory.Bosses.Keys
            .Select(b => new KeyValuePair<string, string>(b, b == "big-chuchu-green" ? "Big green chuchu" : b == "big-chuchu-blue" ? "Big blue chuchu" : b == "madderpillar" ? "Madderpillar"
                : b == "darknut-gold" ? "Golden darknut" : Thing.NameOf(b))).OrderBy(b => b.Value, StringComparer.Ordinal).ToArray();

        /// <summary>The settings of a room. Others is the names of the dungeons that there are.</summary>
        public static IEnumerable<Field> RoomOf(IEnumerable<string> dungeons)
        {
            var name = Field.Signal("dungeon", "Part of the dungeon", "Give all rooms of a dungeon the same name. They share their small keys, big key, map and compass. Leave it empty anywhere else.");
            name.Choices = dungeons.Select(d => new KeyValuePair<string, string>(d, d)).ToArray();
            return Room.Concat(new[] { name });
        }

        static KeyValuePair<string, string>[] Climates(string none)
        {
            return Field.Pairs("", none, "freezing", "Freezing (hurts a lot)", "cold", "Cold (hurts)", "cool", "Cool", "mild", "Pleasant", "warm", "Warm", "hot", "Hot (hurts)", "scorching", "Scorching (hurts a lot)");
        }

        static readonly Field[] Room =
        {
            Field.Pick("music", "Music", Music),
            Field.Pick("light", "Light", Field.Pairs("", "Full daylight", "75", "Dusk", "50", "Dim", "25", "Dark", "0", "Pitch black"), "", "In a dark room there is only a circle of light around Link."),
            Field.Pick("nightmusic", "Music at night", new[] { new KeyValuePair<string, string>("", "The same as by day") }.Concat(Music.Skip(1)).ToArray()),
            Field.Pick("sky", "Light of day and night", Field.Pairs("", "Only if this area is outdoors", "yes", "Always shows here", "no", "Never shows here"), "", "Caves, houses, dungeons and rooms with a light of their own stay the same all day, unless you pick \"Always\"."),
            Field.Pick("climate", "Temperature", Climates("Not set: pleasant, and never hurts"), "", "Water and ice make Link colder, and lava, fire and a lit lantern make him warmer. In the cold and the heat he loses health after a while, unless he eats or carries something that protects him, or warms up or cools down. See Items."),
            Field.Pick("nightclimate", "Temperature at night", Climates("The same, a little colder under the sky")),
            Field.Pick("weather", "Weather", Field.Pairs("", "None", "rain", "Rain", "snow", "Snow", "storm", "Thunderstorm", "heat", "Heat wave"), "", "Rain makes the ground wet and climbing walls slippery, and puts out torches, campfires, cooking pots and the lantern until it stops. A thunderstorm is rain with lightning, which never strikes Link. Snow collects on the ground and makes the room cold, and a heat wave makes it hot: both hurt after a while, as described under Temperature."),
            Field.Tick("weathercomes", "It comes and goes", "A minute or two of it, then a few minutes without. Rooms with this tick share their weather, so it goes on when Link walks from one to the next."),
            Field.Signal("weatherwhen", "Only while this signal is on", AboutSignals),
            Field.Signal("beaten", "Beating every enemy turns on this signal", AboutSignals),
            Field.Tick("keep", "Keep the original room's own characters, enemies and events", "The rooms of the original dungeons do this by themselves until you draw in them: they also keep their own doors, stairs, puzzles and bosses. Untick it to empty one."),
        };

        /// <summary>Day and night, for the whole world.</summary>
        public static readonly Field[] Time =
        {
            Field.Pick("minutes", "A whole day and night takes", Field.Pairs("0", "No night: it is always day", "6", "6 minutes", "12", "12 minutes", "24", "24 minutes (a minute is an hour)", "48", "48 minutes", "72", "72 minutes", "120", "2 hours"), WorldLayout.UsualDay.ToString()),
            Field.Pick("start", "A new game starts at", Enumerable.Range(0, 24).Select(h => new KeyValuePair<string, string>(h.ToString("00") + ":00", h + ":00" + (h == 6 ? " (sunrise)" : h == 7 ? " (morning)" : h == 12 ? " (noon)" : h == 19 ? " (sunset)" : h == 20 ? " (night)" : ""))).ToArray(), "07:00"),
            Field.Note("It gets light from 5:00 to 7:00 and dark from 18:00 to 20:00. The clock stands still in menus, conversations and cutscenes."),
            Field.Note("Link changes the time with the Ocarina of Wind: he plays it on a wind crest or on a note tile and picks dawn, day, dusk or night. It then stays that time until he picks another, or \"Auto\" to let time go on."),
            Field.Note("Characters, enemies and other things have a field \"There\", for only by day or only by night. The signals \"day\", \"night\", \"dusk\" and \"dawn\" work for gates, rules and cutscenes. A room can have its own music at night, in the Room tab."),
        };

        public static readonly KeyValuePair<string, string>[] Steps = Field.Pairs(
            "say", "Say something", "ask", "Ask yes or no", "walk", "Walk somewhere", "face", "Turn", "emote", "Show ! or ?", "jump", "Hop", "clothes", "Change Link's outfit", "show", "Appear", "hide", "Disappear",
            "put", "Move there at once", "camera", "Move the camera", "wait", "Wait", "fade", "Fade the screen", "shake", "Shake the screen", "sound", "Play a sound",
            "music", "Change the music", "item", "Give Link an item", "heal", "Heal Link", "signal", "Turn a signal on or off", "warp", "Send Link to another room");

        static readonly KeyValuePair<string, string>[] Fades = Field.Pairs("black", "To black", "from-black", "Back from black", "white", "To white", "from-white", "Back from white");
        static readonly KeyValuePair<string, string>[] Times = Field.Pairs("0.25", "A quarter second", "0.5", "Half a second", "1", "1 second", "2", "2 seconds", "3", "3 seconds", "5", "5 seconds", "8", "8 seconds");

        /// <summary>The fields of a step. Who has Link and the characters of the room. Words can also come from a narrator.</summary>
        public static List<Field> OfStep(string what, KeyValuePair<string, string>[] who, KeyValuePair<string, string>[] scenes)
        {
            var fields = new List<Field>();
            Action<string> person = label => fields.Add(Field.Pick("who", label, who, "Link"));
            if (WorldStory.CanNarrate(what) && !who.Any(p => WorldLayout.Same(p.Key) == WorldStory.Narrator)) // unless a character has that name
                who = Field.Pairs(WorldStory.Narrator, "Narrator (nobody)").Concat(who).ToArray();
            var place = new Field { Kind = Field.As.Place, Label = "Where to" };
            var together = Field.Tick("together", "Go on with the next step meanwhile");
            switch (what)
            {
                case "say": person("Who"); fields.Add(Field.Text("text", "Words", AboutWords)); break;
                case "ask": person("Who"); fields.Add(Field.Text("text", "Question", AboutWords)); fields.Add(Field.Signal("signal", "Yes turns on this signal, No turns it off", AboutSignals)); break;
                case "walk": person("Who"); fields.Add(place); fields.Add(Field.Pick("speed", "Speed", Speeds, "normal")); fields.Add(together); break;
                case "put": person("Who"); fields.Add(place); break;
                case "face": person("Who"); fields.Add(Field.Pick("face", "Which way", Faces, "down")); break;
                case "emote": person("Who"); fields.Add(Field.Pick("kind", "Mark", Field.Pairs("!", "!", "?", "?"), "!")); break;
                case "jump": person("Who"); break;
                case "show": case "hide": person("Who"); fields.Add(Field.Tick("puff", "In a puff of smoke")); break;
                case "camera": person("Follow (when no place is picked)"); place.Label = "Or look at a place"; fields.Add(place); fields.Add(Field.Pick("speed", "Speed", CameraSpeeds, "normal")); fields.Add(together); break;
                case "wait": fields.Add(Field.Pick("time", "How long", Times, "1")); break;
                case "fade": fields.Add(Field.Pick("to", "How", Fades, "black")); fields.Add(Field.Pick("time", "How long", Times, "1")); break;
                case "shake": fields.Add(Field.Pick("time", "How long", Times, "1")); fields.Add(Field.Number("strength", "How strong", 1, 5)); break;
                case "sound": fields.Add(Field.Pick("sound", "Sound", Sounds, "secret")); break;
                case "music": fields.Add(Field.Pick("music", "Music", Music)); break;
                case "item": fields.Add(Field.Pick("item", "Item", QuestFields.Goods)); fields.Add(Field.Number("amount", "How many (food and materials)", 1, 99)); break;
                case "signal": fields.Add(Field.Signal("signal", "Signal", AboutSignals)); fields.Add(Field.Tick("off", "Turn it off instead of on")); break;
                case "clothes":
                    fields.Add(Outfit("Outfit", "It changes at once, and he keeps it on until something else changes it. To hide the change, fade to black before and back after."));
                    break;
                case "warp": place.Label = "Where to (open any room and click a tile)"; fields.Add(place); fields.Add(Field.Pick("face", "Facing", Faces, "down")); break;
            }
            fields.Add(Field.Signal("when", "Only if this signal is on", AboutSignals));
            fields.Add(Field.Signal("unless", "Skip if this signal is on", AboutSignals));
            return fields;
        }

        /// <summary>The world that is open, for the names of its outfits.</summary>
        public static Func<WorldLayout> World = () => null;

        public static KeyValuePair<string, string>[] OutfitNames(bool keep)
        {
            var all = new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("", "His own") };
            if (keep) all.Add(new KeyValuePair<string, string>("keep", "The one he has on then"));
            var world = World();
            if (world != null) all.AddRange(world.Outfits.Select(o => new KeyValuePair<string, string>(o.Number.ToString(), o.Name)));
            return all.ToArray();
        }

        /// <summary>A list of Link's outfits.</summary>
        public static Field Outfit(string label, string help, bool keep = false) { return Field.Pick("outfit", label, OutfitNames(keep), "", "Clothes, hat and parachute. Make them on the Sprites tab. " + help); }

        public static readonly Field StartFace = Field.Pick("face", "Facing", new[] { new KeyValuePair<string, string>("", "As the game does by itself") }.Concat(Faces).ToArray(), "", "Which way Link looks when a new game starts. On a tile of water he floats that way.");

        public static readonly Field[] Start =
        {
            Field.Pick("start", "Starts", Field.Pairs("", "When a character, sign or spot starts it", "enter", "When Link comes into the room", "game", "When a new game starts, before all else")),
            Field.Tick("again", "Plays every time, not just once"),
            Field.Signal("when", "Only if this signal is on", AboutSignals),
            Field.Signal("unless", "Not once this signal is on", AboutSignals),
        };

        /// <summary>The same for a cutscene that opens a new game.</summary>
        public static IEnumerable<Field> Opening()
        {
            yield return Start[0];
            yield return Field.Note("This is the very first thing in a new game, and never plays again after that. It plays in the room where the game starts.");
            yield return Field.Tick("dark", "Black until a step fades it in", "Nothing shows at first, not even for a moment. Add the step \"Fade\", back from black, when the room should appear.");
        }

        static string Of(IEnumerable<Field> fields, string key, WorldLayout.Settings set) { var f = fields.First(q => q.Key == key); return f.NameOf(set[key]); }

        public static string PlaceText(WorldLayout.Settings s)
        {
            return s["x"] == "" ? "Not picked yet" : (s["room"] == "" ? "" : s["room"] + ", ") + "column " + (int.Parse(s["x"]) + 1) + ", row " + (int.Parse(s["y"]) + 1);
        }

        /// <summary>A step in plain words, for the list.</summary>
        public static string Describe(WorldLayout.Step q)
        {
            var s = q.Set;
            var who = s["who"] == "" ? "Link" : s["who"] == WorldStory.Narrator ? "Narrator" : s["who"];
            var f = OfStep(q.What, Field.Pairs("Link", "Link"), new KeyValuePair<string, string>[0]);
            Func<string, string> of = key => Of(f, key, s).ToLower();
            var words = s["text"].Replace("\n", " ");
            string text;
            switch (q.What)
            {
                case "say": text = who + ": " + (words == "" ? "(no words yet)" : words); break;
                case "ask": text = who + " asks: " + (words == "" ? "(no words yet)" : words); break;
                case "walk": text = who + " walks to " + PlaceText(s); break;
                case "put": text = who + " is suddenly at " + PlaceText(s); break;
                case "face": text = who + " turns " + of("face"); break;
                case "emote": text = who + " " + (s["kind"] == "" ? "!" : s["kind"]); break;
                case "jump": text = who + " hops"; break;
                case "show": text = who + " appears"; break;
                case "hide": text = who + " disappears"; break;
                case "camera": text = "Camera to " + (s["who"] == "" && s["x"] != "" ? PlaceText(s) : who); break;
                case "wait": text = "Wait " + of("time"); break;
                case "fade": text = "Fade " + of("to"); break;
                case "shake": text = "Shake for " + of("time"); break;
                case "sound": text = "Sound: " + of("sound"); break;
                case "music": text = "Music: " + of("music"); break;
                case "item": text = "Link gets: " + of("item"); break;
                case "heal": text = "Link is healed"; break;
                case "signal": text = (s["off"] == "1" ? "Turn off " : "Turn on ") + (s["signal"] == "" ? "(no signal yet)" : s["signal"]); break;
                case "clothes": text = "Link's outfit: " + OutfitNames(false).Where(o => o.Key == s["outfit"]).Select(o => o.Value).DefaultIfEmpty("his own").First(); break;
                case "warp": text = "Link goes to " + PlaceText(s); break;
                default: text = q.What; break;
            }
            if (s["when"] != "") text += "  [if " + s["when"] + "]";
            if (s["unless"] != "") text += "  [unless " + s["unless"] + "]";
            return text;
        }
    }
}
