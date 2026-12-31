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
            "rupee-100", "Big blue rupee (100)", "rupee-200", "Big red rupee (200)", "small-key", "Small key", "heart-piece", "Piece of heart",
            "heart-container", "Heart container", "sword", "Sword", "shield", "Shield", "bombs", "Bombs", "bomb-bag", "Bigger bomb bag",
            "bow", "Bow", "quiver", "Bigger quiver", "boomerang", "Boomerang", "gust-jar", "Gust jar", "glider", "Glider", "lantern", "Lantern",
            "cane", "Cane of Pacci", "mole-mitts", "Mole mitts", "boots", "Pegasus boots", "flippers", "Flippers", "bracelets", "Power bracelets",
            "bottle", "Empty bottle", "wallet", "Bigger wallet", "ocarina", "Ocarina of Wind").Concat(Pieces("kinstone-", "Kinstone: ")).ToArray();

        /// <summary>The kinstone pieces. Two pieces fit only if they have the same name.</summary>
        static KeyValuePair<string, string>[] Pieces(string key, string label)
        {
            return WorldTables.Pieces.Keys.Select(p => new KeyValuePair<string, string>(key + p, label + (label == "" ? char.ToUpper(p[0]) + p.Substring(1) : p).Replace('-', ' '))).ToArray();
        }

        /// <summary>How a kinstone can be hidden.</summary>
        public static readonly KeyValuePair<string, string>[] Hiding = Field.Pairs("", "Lies in the open", "touch", "Only a twinkle, until Link steps on it", "cover", "Under a bush, a rock or a place to dig");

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

        const string AboutSignals = "A signal is a name you make up, such as \"bridge open\". It is off until something turns it on. The game remembers it, in every room.";
        const string AboutWords = "Long lines fold by themselves. {Link} is the player's name, and {red} and {white} change the color.";

        static readonly Field When = Field.Signal("when", "Only there while this signal is on", AboutSignals);
        static readonly Field Unless = Field.Signal("unless", "Gone once this signal is on", AboutSignals);
        static Field Turns(string label) { return Field.Signal("sets", label, AboutSignals); }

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
        public static bool ShowsMore(string key, string was, string now) { return (key == "fuse" && (was == "") != (now == "")) || (key == "need" && (was == "" || was == "0") != (now == "" || now == "0")); }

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
                        Field.Pick("look", "Look", People.All.Select(p => new KeyValuePair<string, string>(p.Id, p.Name)).ToArray(), People.All[0].Id),
                        Field.Pick("face", "Facing", Faces, "down"),
                        Field.Text("text", "Says", AboutWords),
                        Field.Pick("item", "Gives Link, once", QuestFields.Goods),
                        Field.Text("after", "Says from then on", "What they say after the gift, or once the signal below is on."),
                        Turns("Talking turns on this signal"),
                        Field.Signal("done", "Or says that once this signal is on", AboutSignals),
                    }.Concat(scene).Concat(new[] { When, Unless }).Concat(Kinstones(set)).ToList();
                case "for-sale": return QuestFields.Trade(true).Concat(new[] { When, Unless }).ToList();
                case "sign":
                    return new[] { Field.Text("text", "Reads", AboutWords), Field.Tick("hidden", "No picture (I drew the sign myself)"), Turns("Reading it turns on this signal") }
                        .Concat(scene).Concat(new[] { When, Unless }).ToList();
                case "switch":
                    return new List<Field> { Turns("Hitting it turns on this signal"), Field.Note("Link hits it with his sword. Give a gate the same signal, and the switch opens it.") };
                case "button":
                    return new[] { Turns("Standing on it turns on this signal"), Field.Tick("hold", "Only while Link stands on it") }.Concat(scene).ToList();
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
                        Field.Note("It opens for good when Link walks into it with a small key. Small keys can lie on the ground, sit in chests or be given by characters.")
                    };
                case "big-chest":
                    return new List<Field> { Field.Pick("item", "Holds", Items.Skip(1).ToArray(), "rupee-20"), Field.Signal("when", "Appears when this signal is on", AboutSignals) };
                case "spot":
                    return new[] { Field.Note("Link can't see this. It works when he walks over it."), Field.Number("w", "Tiles wide", 1, 63), Field.Number("h", "Tiles high", 1, 63) }
                        .Concat(scene).Concat(new[] { Field.Text("text", "Shows these words", AboutWords), Turns("Turns on this signal"),
                            Field.Tick("again", "Works every time, not just once"), Field.Signal("when", "Only works while this signal is on", AboutSignals), Field.Signal("unless", "Stops once this signal is on", AboutSignals) }).ToList();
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
                        Field.Pick("hide", "Hidden", Hiding), When, Unless,
                        Field.Note("Link finds it once, and it counts. The Map page of his menu shows how many he has found, and a character can wait for a number of them.")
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
                case "shrink": return new List<Field> { Field.Note("A stump that shrinks Link. He hops on and presses R. The same stump makes him big again.") };
            }
            return null;
        }

        public static readonly Field[] Room =
        {
            Field.Pick("music", "Music", Music),
            Field.Pick("light", "Light", Field.Pairs("", "Full daylight", "75", "Dusk", "50", "Dim", "25", "Dark", "0", "Pitch black"), "", "In a dark room there is only a circle of light around Link."),
            Field.Signal("beaten", "Beating every enemy turns on this signal", AboutSignals),
            Field.Tick("keep", "Keep the original room's own characters, enemies and events"),
        };

        public static readonly KeyValuePair<string, string>[] Steps = Field.Pairs(
            "say", "Say something", "ask", "Ask yes or no", "walk", "Walk somewhere", "face", "Turn", "emote", "Show ! or ?", "jump", "Hop", "show", "Appear", "hide", "Disappear",
            "put", "Move there at once", "camera", "Move the camera", "wait", "Wait", "fade", "Fade the screen", "shake", "Shake the screen", "sound", "Play a sound",
            "music", "Change the music", "item", "Give Link an item", "heal", "Heal Link", "signal", "Turn a signal on or off", "warp", "Send Link to another room");

        static readonly KeyValuePair<string, string>[] Fades = Field.Pairs("black", "To black", "from-black", "Back from black", "white", "To white", "from-white", "Back from white");
        static readonly KeyValuePair<string, string>[] Times = Field.Pairs("0.25", "A quarter second", "0.5", "Half a second", "1", "1 second", "2", "2 seconds", "3", "3 seconds", "5", "5 seconds", "8", "8 seconds");

        /// <summary>The fields of a step. Who has Link and the characters of the room.</summary>
        public static List<Field> OfStep(string what, KeyValuePair<string, string>[] who, KeyValuePair<string, string>[] scenes)
        {
            var fields = new List<Field>();
            Action<string> person = label => fields.Add(Field.Pick("who", label, who, "Link"));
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
                case "warp": place.Label = "Where to (open any room and click a tile)"; fields.Add(place); fields.Add(Field.Pick("face", "Facing", Faces, "down")); break;
            }
            fields.Add(Field.Signal("when", "Only if this signal is on", AboutSignals));
            fields.Add(Field.Signal("unless", "Skip if this signal is on", AboutSignals));
            return fields;
        }

        public static readonly Field[] Start =
        {
            Field.Pick("start", "Starts", Field.Pairs("", "When a character, sign or spot starts it", "enter", "When Link comes into the room")),
            Field.Tick("again", "Plays every time, not just once"),
            Field.Signal("when", "Only if this signal is on", AboutSignals),
            Field.Signal("unless", "Not once this signal is on", AboutSignals),
        };

        static string Of(IEnumerable<Field> fields, string key, WorldLayout.Settings set) { var f = fields.First(q => q.Key == key); return f.NameOf(set[key]); }

        public static string PlaceText(WorldLayout.Settings s)
        {
            return s["x"] == "" ? "Not picked yet" : (s["room"] == "" ? "" : s["room"] + ", ") + "column " + (int.Parse(s["x"]) + 1) + ", row " + (int.Parse(s["y"]) + 1);
        }

        /// <summary>A step in plain words, for the list.</summary>
        public static string Describe(WorldLayout.Step q)
        {
            var s = q.Set;
            var who = s["who"] == "" ? "Link" : s["who"];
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
                case "warp": text = "Link goes to " + PlaceText(s); break;
                default: text = q.What; break;
            }
            if (s["when"] != "") text += "  [if " + s["when"] + "]";
            if (s["unless"] != "") text += "  [unless " + s["unless"] + "]";
            return text;
        }
    }
}
