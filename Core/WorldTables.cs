// Made by tools/hack/csharp_tables.py in the game's source. Change the Python tables there, not this file.
using System.Collections.Generic;

namespace MinishMaker.Core
{
    /// <summary>What the names in World.txt are in the game.</summary>
    static class WorldTables
    {
        public static readonly Dictionary<string, int> Items = new Dictionary<string, int>
        {
            { "sword", 1 }, { "shield", 13 }, { "bombs", 8 }, { "bow", 9 }, { "boomerang", 11 }, { "gust-jar", 17 }, { "glider", 20 },
            { "lantern", 15 }, { "cane", 18 }, { "mole-mitts", 19 }, { "boots", 21 }, { "flippers", 70 }, { "bracelets", 69 }, { "bottle", 32 },
            { "bomb-bag", 101 }, { "quiver", 102 }, { "wallet", 100 }, { "white-sword-1", 3 }, { "white-sword-2", 4 }, { "four-sword", 6 },
            { "small-key", 83 }, { "big-key", 82 }, { "dungeon-map", 80 }, { "compass", 81 }, { "heart-piece", 99 }, { "heart-container", 98 },
            { "rupee-1", 84 }, { "rupee-5", 85 }, { "rupee-20", 86 }, { "rupee-50", 87 }, { "rupee-100", 88 }, { "rupee-200", 89 }, { "heart", 95 },
            { "arrows-10", 110 }, { "arrows-30", 111 }, { "red-potion", 36 }, { "blue-potion", 37 }, { "milk", 34 }, { "bottled-fairy", 40 },
            { "shells-30", 97 }, { "ocarina", 23 }, { "spin-attack", 72 }, { "roll-attack", 73 }, { "dash-attack", 74 }, { "rock-breaker", 75 },
            { "sword-beam", 76 }, { "peril-beam", 79 }, { "great-spin", 77 }, { "down-thrust", 78 }, { "fast-spin", 115 }, { "fast-split", 116 },
            { "long-spin", 117 }, { "kinstone-green-1", 92 }, { "kinstone-green-2", 92 }, { "kinstone-green-3", 92 }, { "kinstone-blue-1", 92 },
            { "kinstone-blue-2", 92 }, { "kinstone-red-1", 92 }, { "kinstone-red-2", 92 }, { "kinstone-red-3", 92 }, { "kinstone-gold-1", 92 },
            { "kinstone-gold-2", 92 }, { "kinstone-gold-3", 92 }, { "kinstone-gold-4", 92 }, { "kinstone-gold-5", 92 }, { "kinstone-gold-6", 92 },
            { "kinstone-gold-7", 92 },
        };

        public static readonly Dictionary<string, int> Amounts = new Dictionary<string, int>
        {
            { "kinstone-green-1", 115 }, { "kinstone-green-2", 116 }, { "kinstone-green-3", 117 }, { "kinstone-blue-1", 113 },
            { "kinstone-blue-2", 114 }, { "kinstone-red-1", 110 }, { "kinstone-red-2", 111 }, { "kinstone-red-3", 112 }, { "kinstone-gold-1", 101 },
            { "kinstone-gold-2", 102 }, { "kinstone-gold-3", 103 }, { "kinstone-gold-4", 106 }, { "kinstone-gold-5", 107 },
            { "kinstone-gold-6", 108 }, { "kinstone-gold-7", 109 },
        };

        public static readonly Dictionary<string, int> Pieces = new Dictionary<string, int>
        {
            { "green-1", 115 }, { "green-2", 116 }, { "green-3", 117 }, { "blue-1", 113 }, { "blue-2", 114 }, { "red-1", 110 }, { "red-2", 111 },
            { "red-3", 112 }, { "gold-1", 101 }, { "gold-2", 102 }, { "gold-3", 103 }, { "gold-4", 106 }, { "gold-5", 107 }, { "gold-6", 108 },
            { "gold-7", 109 },
        };

        public static readonly Dictionary<string, int> FairyGifts = new Dictionary<string, int>
        {
            { "heal", 0 }, { "bomb-bag", 101 }, { "quiver", 102 }, { "wallet", 100 },
        };

        public static readonly Dictionary<string, int> Music = new Dictionary<string, int>
        {
            { "fairy-fountain", 58 }, { "hyrule-field", 25 }, { "hyrule-town", 32 }, { "minish-woods", 29 }, { "minish-village", 28 },
            { "castor-wilds", 31 }, { "wind-ruins", 59 }, { "mt-crenel", 55 }, { "crenel-storm", 30 }, { "royal-valley", 33 }, { "cloud-tops", 34 },
            { "hyrule-castle", 26 }, { "dark-castle", 35 }, { "house", 20 }, { "festival", 56 }, { "witch", 22 }, { "cave", 52 }, { "deepwood", 37 },
            { "cave-of-flames", 38 }, { "fortress", 39 }, { "droplets", 40 }, { "palace", 41 }, { "crypt", 43 }, { "sanctuary", 44 },
            { "lost-woods", 57 }, { "dojo", 53 }, { "fight", 45 }, { "boss", 46 }, { "vaati", 13 }, { "ezlo", 14 }, { "story", 15 }, { "title", 3 },
            { "beanstalk", 19 }, { "silence", 0 },
        };

        public static readonly Dictionary<string, int> Sounds = new Dictionary<string, int>
        {
            { "secret", 114 }, { "big-secret", 115 }, { "quest-done", 205 }, { "button", 268 }, { "hit", 254 }, { "jump", 124 }, { "splash", 132 },
            { "rupee", 111 }, { "heart", 113 }, { "error", 109 }, { "appear", 244 }, { "stairs", 289 }, { "item", 265 }, { "charge", 463 },
        };

        // the game's number, the form, and 1 if it needs an area to roam in
        public static readonly Dictionary<string, int[]> Enemies = new Dictionary<string, int[]>
        {
            { "octorok", new[] { 0, 0, 0 } }, { "octorok-blue", new[] { 0, 1, 0 } }, { "chuchu-green", new[] { 1, 0, 0 } },
            { "chuchu-red", new[] { 1, 1, 0 } }, { "chuchu-blue", new[] { 1, 2, 0 } }, { "leever", new[] { 2, 0, 1 } },
            { "peahat", new[] { 3, 0, 1 } }, { "rollobite", new[] { 4, 0, 0 } }, { "darknut", new[] { 5, 0, 0 } }, { "beetle", new[] { 7, 0, 0 } },
            { "keese", new[] { 8, 0, 0 } }, { "spiny-chuchu", new[] { 11, 0, 0 } }, { "sluggula", new[] { 16, 0, 0 } },
            { "pesto", new[] { 17, 0, 0 } }, { "puffstool", new[] { 18, 0, 0 } }, { "like-like", new[] { 20, 0, 0 } },
            { "moblin-spear", new[] { 21, 0, 0 } }, { "spiked-beetle", new[] { 30, 0, 0 } }, { "helmasaur", new[] { 32, 0, 0 } },
            { "bob-omb", new[] { 34, 0, 0 } }, { "tektite", new[] { 38, 0, 0 } }, { "wizzrobe", new[] { 39, 0, 1 } }, { "rope", new[] { 44, 0, 0 } },
            { "crow", new[] { 49, 0, 0 } }, { "gibdo", new[] { 59, 0, 0 } }, { "scissors-beetle", new[] { 64, 0, 0 } },
            { "stalfos", new[] { 66, 0, 1 } }, { "moblin-bow", new[] { 70, 0, 1 } }, { "ghini", new[] { 78, 0, 1 } },
            { "rock-chuchu", new[] { 10, 0, 0 } }, { "moldorm", new[] { 13, 0, 0 } }, { "moldworm", new[] { 15, 0, 1 } },
            { "rupee-like-green", new[] { 23, 0, 0 } }, { "rupee-like-blue", new[] { 23, 1, 0 } }, { "rupee-like-red", new[] { 23, 2, 0 } },
            { "bomb-peahat", new[] { 27, 0, 1 } }, { "spark", new[] { 28, 0, 0 } }, { "wizzrobe-fire", new[] { 40, 0, 1 } },
            { "wizzrobe-ice", new[] { 41, 0, 1 } }, { "armos", new[] { 42, 0, 1 } }, { "eyegore", new[] { 43, 0, 0 } },
            { "small-pesto", new[] { 45, 0, 1 } }, { "acro-bandits", new[] { 46, 0, 1 } }, { "keaton", new[] { 48, 0, 1 } },
            { "mulldozer", new[] { 50, 0, 0 } }, { "mulldozer-blue", new[] { 50, 1, 0 } }, { "bombarossa", new[] { 51, 0, 0 } },
            { "wisp-red", new[] { 52, 0, 0 } }, { "wisp-blue", new[] { 52, 1, 0 } }, { "spiny-beetle", new[] { 53, 0, 0 } },
            { "spiny-beetle-rock", new[] { 53, 1, 0 } }, { "flying-pot", new[] { 58, 0, 0 } }, { "octorok-golden", new[] { 60, 0, 1 } },
            { "tektite-golden", new[] { 61, 0, 1 } }, { "rope-golden", new[] { 62, 0, 1 } }, { "cloud-piranha", new[] { 63, 0, 1 } },
            { "flying-skull", new[] { 67, 0, 0 } }, { "takkuri", new[] { 69, 0, 0 } }, { "lakitu", new[] { 71, 0, 0 } },
            { "ball-chain-soldier", new[] { 76, 0, 0 } }, { "slime", new[] { 86, 0, 0 } }, { "fireball-guy", new[] { 88, 0, 0 } },
            { "darknut-red", new[] { 5, 1, 0 } }, { "darknut-black", new[] { 5, 2, 0 } }, { "chaser", new[] { 29, 0, 0 } },
        };

        public static readonly Dictionary<string, int[]> Objects = new Dictionary<string, int[]>
        {
            { "pot", new[] { 5, 0 } }, { "pot-heart", new[] { 5, 95 } }, { "pot-bombs", new[] { 5, 93 } }, { "pot-arrows", new[] { 5, 94 } },
            { "statue", new[] { 39, 0 } }, { "ghost", new[] { 6, 3 } },
        };

        public static readonly Dictionary<string, int> Bag = new Dictionary<string, int>
        {
            { "stick", 0 }, { "apple", 1 }, { "mushroom", 2 }, { "meat", 3 }, { "wood", 4 }, { "stone", 5 }, { "herb", 6 },
        };

        // the ready-made things of the Bag: the name, how many quarters of a heart and seeds of stamina, and the line on the Items page
        public static readonly Dictionary<string, string[]> Ready = new Dictionary<string, string[]>
        {
            { "stick", new[] { "Stick", "0", "0", "" } }, { "apple", new[] { "Apple", "4", "0", "Apple: restores 1 heart." } },
            { "mushroom", new[] { "Mushroom", "2", "8", "Mushroom: half a heart, full stamina." } },
            { "meat", new[] { "Roasted Meat", "12", "0", "Roasted Meat: restores 3 hearts." } },
            { "wood", new[] { "Wood", "0", "0", "Wood: good for building and fires." } },
            { "stone", new[] { "Stone", "0", "0", "Stone: someone will have a use for it." } },
            { "herb", new[] { "Herb", "0", "0", "Herb: a cook would want this." } },
        };

        // and their pictures, 16 digits for each row
        public static readonly Dictionary<string, string> ReadyPictures = new Dictionary<string, string>
        {
           
            { "stick", "0000000000006600000006000006886000006260006877600006276006877600000066766877600000000067877600000000006877600000000006877600000000006877600000000006877600000000006877600000000006877600000000000677600000000000067600000000000000600000000000000000000000000000" },
            { "apple", "00000000000000000000000111111000000000111888810000000011177771000000011117111000000115511441100000155544444441000015E444444431000155E444444333100155444444333210015444444433221001444344433322100014333433322100001333333322210000011331122110000000011001100000" },
            { "mushroom", "00000000000000000000000000000000000066666666000000064444E3336000006444433333260006444EE33322226006443E3332E222600643333222E2226006333322222222600068888888888600000688888888600000006EE99886000000006E9998860000000006998860000000000698886000000000006666000000" },
            { "meat", "000000000000000000000FFF00000000000FF888FF00000000F8999777F000000F899877711F00000F898777111F00000F877771111F00000F777711111F00000F777111111F00000F771111111F000000F1111111EF0000000FF111FFDEF0F000000FFF00FDEFEF00000000000FDEEF00000000000FEDF0000000000000FF00" },
            { "wood", "0000000000000000000000000000000000000000000000000000000000000000006666666666660006117777777999600677777711999986067777777799788606771111779978860677777777998886061177777798888606777777111888600066666666666600000000000000000000000000000000000000000000000000" },
            { "stone", "000000000000000000000000000000000000000000000000000000000000000000000FFFFFF00000000FFDDDDCCFF00000FDDDDDACCCBF0000FDDDCCAACBBF000FDDDCCCCABBBBF00FDDCCCCBBABAAF00FCCCCCBBABAAAF000FCCBBBBBAAAF0000FCBBBBAAAAAF00000FFBBAAAAFF00000000FFFFFF000000000000000000000" },
            { "herb", "0000000111000000000000155410000000000015241000000000015524210000000001542421000000000154222100000000101422111110001151142244333101555331144332211553332213332221013322211111111000112111100000000000101110000000000000111000000000000011100000000000000100000000" },
        };

        public static readonly Dictionary<string, int> ReadyColors = new Dictionary<string, int>
        {
            { "stick", 4 }, { "apple", 0 }, { "mushroom", 4 }, { "meat", 4 }, { "wood", 4 }, { "stone", 4 }, { "herb", 2 },
        };

        // the colors that a picture of an item can have. The first one is see-through
        public static readonly Dictionary<int, string> ItemColors = new Dictionary<int, string> { { 0, "40b088 701810 a02818 d04020 f85010 f8b848 f88810 f8b828 f8e038 f8f860 706060 988888 c0b0b0 e8d8d8 f8f8f8 000000" }, { 2, "108058 187818 20a818 30d018 48f018 c0f890 880890 b038c8 d068e8 d0a0f8 608070 88a098 b0c0c0 d0e8e0 f8f8f8 000000" }, { 4, "40b088 785000 b88018 e8b820 f8e828 f8f890 704810 a07840 d0b088 f8e0b8 686858 909078 c0c0a8 e8e8d0 f8f8f8 000000" } };

        // what one is called, and several
        public static readonly Dictionary<string, string[]> Names = new Dictionary<string, string[]>
        {
            { "sword", new[] { "Sword", "" } }, { "shield", new[] { "Shield", "" } }, { "bombs", new[] { "Bombs", "" } },
            { "bow", new[] { "Bow", "" } }, { "boomerang", new[] { "Boomerang", "" } }, { "gust-jar", new[] { "Gust Jar", "" } },
            { "glider", new[] { "Glider", "" } }, { "lantern", new[] { "Lantern", "" } }, { "cane", new[] { "Cane of Pacci", "" } },
            { "mole-mitts", new[] { "Mole Mitts", "" } }, { "boots", new[] { "Pegasus Boots", "" } }, { "flippers", new[] { "Flippers", "" } },
            { "bracelets", new[] { "Power Bracelets", "" } }, { "bottle", new[] { "Empty Bottle", "" } },
            { "bomb-bag", new[] { "Bigger Bomb Bag", "" } }, { "quiver", new[] { "Bigger Quiver", "" } }, { "wallet", new[] { "Bigger Wallet", "" } },
            { "small-key", new[] { "Small Key", "" } }, { "big-key", new[] { "Big Key", "" } }, { "dungeon-map", new[] { "Dungeon Map", "" } },
            { "compass", new[] { "Compass", "" } }, { "heart-piece", new[] { "Piece of Heart", "" } },
            { "heart-container", new[] { "Heart Container", "" } }, { "rupee-1", new[] { "1 Rupee", "" } }, { "rupee-5", new[] { "5 Rupees", "" } },
            { "rupee-20", new[] { "20 Rupees", "" } }, { "rupee-50", new[] { "50 Rupees", "" } }, { "rupee-100", new[] { "100 Rupees", "" } },
            { "rupee-200", new[] { "200 Rupees", "" } }, { "heart", new[] { "Heart", "" } }, { "arrows-10", new[] { "10 Arrows", "" } },
            { "arrows-30", new[] { "30 Arrows", "" } }, { "red-potion", new[] { "Red Potion", "" } }, { "blue-potion", new[] { "Blue Potion", "" } },
            { "milk", new[] { "Milk", "" } }, { "bottled-fairy", new[] { "Fairy", "" } }, { "ocarina", new[] { "Ocarina of Wind", "" } },
            { "stick", new[] { "Stick", "Sticks" } }, { "apple", new[] { "Apple", "Apples" } }, { "mushroom", new[] { "Mushroom", "Mushrooms" } },
            { "meat", new[] { "Roasted Meat", "Roasted Meat" } }, { "wood", new[] { "Wood", "Wood" } }, { "stone", new[] { "Stone", "Stones" } },
            { "herb", new[] { "Herb", "Herbs" } }, { "shells-30", new[] { "30 Mysterious Shells", "" } },
            { "spin-attack", new[] { "Spin Attack", "" } }, { "roll-attack", new[] { "Roll Attack", "" } },
            { "dash-attack", new[] { "Dash Attack", "" } }, { "rock-breaker", new[] { "Rock Breaker", "" } },
            { "sword-beam", new[] { "Sword Beam", "" } }, { "peril-beam", new[] { "Peril Beam", "" } }, { "great-spin", new[] { "Great Spin", "" } },
            { "down-thrust", new[] { "Down Thrust", "" } }, { "fast-spin", new[] { "Faster Spin", "" } },
            { "fast-split", new[] { "Faster Split", "" } }, { "long-spin", new[] { "Longer Great Spin", "" } },
            { "kinstone-green-1", new[] { "Green Kinstone Piece", "" } }, { "kinstone-green-2", new[] { "Green Kinstone Piece", "" } },
            { "kinstone-green-3", new[] { "Green Kinstone Piece", "" } }, { "kinstone-blue-1", new[] { "Blue Kinstone Piece", "" } },
            { "kinstone-blue-2", new[] { "Blue Kinstone Piece", "" } }, { "kinstone-red-1", new[] { "Red Kinstone Piece", "" } },
            { "kinstone-red-2", new[] { "Red Kinstone Piece", "" } }, { "kinstone-red-3", new[] { "Red Kinstone Piece", "" } },
            { "kinstone-gold-1", new[] { "Gold Kinstone Piece", "" } }, { "kinstone-gold-2", new[] { "Gold Kinstone Piece", "" } },
            { "kinstone-gold-3", new[] { "Gold Kinstone Piece", "" } }, { "kinstone-gold-4", new[] { "Gold Kinstone Piece", "" } },
            { "kinstone-gold-5", new[] { "Gold Kinstone Piece", "" } }, { "kinstone-gold-6", new[] { "Gold Kinstone Piece", "" } },
            { "kinstone-gold-7", new[] { "Gold Kinstone Piece", "" } },
        };

        // what Link needs first, and how a teacher explains it
        public static readonly Dictionary<string, string[]> Skills = new Dictionary<string, string[]>
        {
            { "spin-attack", new[] { "", "Hold the sword button until\nthe blade glows, then let go." } },
            { "roll-attack", new[] { "", "Roll, and swing your sword\nbefore you are back on your feet." } },
            { "dash-attack", new[] { "boots", "Keep your sword at hand, and run\nwith your boots until you race." } },
            { "rock-breaker", new[] { "", "Find a pot, and strike it\nwith your sword." } },
            { "sword-beam", new[] { "", "With all your hearts full,\nswing your sword at the air." } },
            { "peril-beam", new[] { "", "When only one heart is left,\nswing your sword at the air." } },
            { "great-spin", new[] { "spin-attack", "Spin, and keep tapping the\nsword button while you turn." } },
            { "down-thrust", new[] { "glider", "Leap, and press the sword button\nwhile you are in the air." } },
            { "fast-spin", new[] { "spin-attack", "Charge your sword and spin.\nFeel how soon it glows." } }, { "fast-split", new[] { "", "" } },
            { "long-spin", new[] { "great-spin", "Do a great spin, and keep\ntapping for longer than before." } },
        };

        // what people and machines say when their fields are empty
        public static readonly Dictionary<string, string> Words = new Dictionary<string, string>
        {
            { "teach", "Your sword can do more than\nyou think. Let me show you." }, { "teach-not", "You are not ready for this.\nCome back later." },
            { "teach-done", "You have it! Now it is yours." }, { "machine", "A figurine for {n} shells?" },
            { "machine-poor", "You don't have enough shells." }, { "machine-all", "It is empty. You have them all!" },
            { "game", "Do you want to play?" }, { "game-price", "Want to play for {n} rupees?" }, { "game-poor", "You don't have enough rupees." },
            { "game-won", "You did it! Well played!" }, { "game-lost", "Too bad! Better luck next time." },
        };

        public static readonly Dictionary<string, int> Looks = new Dictionary<string, int>
        {
            { "postman", 0 }, { "town-0", 1 }, { "town-1", 2 }, { "town-2", 3 }, { "town-3", 4 }, { "town-4", 5 }, { "town-5", 6 }, { "town-6", 7 },
            { "town-7", 8 }, { "town-8", 9 }, { "town-9", 10 }, { "town-10", 11 }, { "town-11", 12 }, { "town-12", 13 }, { "town-13", 14 },
            { "town-14", 15 }, { "town-15", 16 }, { "town-16", 17 }, { "town-17", 18 }, { "town-18", 19 }, { "town-19", 20 }, { "town-20", 21 },
            { "kid-0", 22 }, { "kid-1", 23 }, { "kid-3", 24 }, { "kid-4", 25 }, { "kid-5", 26 }, { "kid-6", 27 }, { "kid-7", 28 }, { "kid-8", 29 },
            { "guard", 30 }, { "maid", 31 }, { "smith", 32 }, { "talon", 33 }, { "malon", 34 }, { "farmer", 35 }, { "farmer-2", 36 }, { "mutoh", 37 },
            { "pita", 38 }, { "brocco", 39 }, { "pina", 40 }, { "stockwell", 41 }, { "anju", 42 }, { "mama", 43 }, { "mayor", 44 },
            { "minister", 45 }, { "king", 46 }, { "zelda", 47 }, { "din", 48 }, { "nayru", 49 }, { "farore", 50 }, { "tingle", 51 }, { "percy", 52 },
            { "carlov", 53 }, { "dampe", 54 }, { "teacher", 55 }, { "hurdy", 56 }, { "syrup", 57 }, { "swordsman", 58 }, { "gina", 59 },
            { "gregal", 60 }, { "wind-1", 61 }, { "wind-2", 62 }, { "wind-3", 63 }, { "wind-4", 64 }, { "goron", 65 }, { "moblin-lady", 66 },
            { "forest-minish", 67 }, { "gentari", 68 }, { "festari", 69 }, { "mountain-minish", 70 }, { "town-minish", 71 }, { "ezlo", 72 },
            { "cat", 73 }, { "dog", 74 }, { "cow", 75 }, { "cucco", 76 },
        };

        // areas under the sky, see HasSky in src/hackTime.c
        public static readonly HashSet<int> Outdoors = new HashSet<int> { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 13, 17, 18, 21, 24, 26 };
    }
}
