using System;
using System.Collections.Generic;
using System.Linq;

namespace MinishMaker.Core
{
    /// <summary>What the Magnet can move, and what sparkles. The same rules as Describe in src/hackPull.c of the game's source.</summary>
    public static class Magnet
    {
        /// <summary>The settings of a thing: "1" if the Magnet moves it and "0" if it leaves it alone, and "1" if it always sparkles.</summary>
        public const string Moved = "magnet", Sparkle = "sparkle";
        public const string Tiles = "magnet-tiles"; // a piece of the drawing that lifts off
        public const int MostTags = 24;  // in a room
        public const int MostSide = 6, MostTiles = 30; // of a piece of the drawing

        static readonly HashSet<string> Always = new HashSet<string> { "metal", Tiles };
        // The Gust Jar pulled these in the original game.
        static readonly HashSet<string> Usual = new HashSet<string> { "pot", "pot-heart", "pot-bombs", "pot-arrows", "rupee-1", "rupee-5", "rupee-20", "rupee-50", "rupee-100", "rupee-200", "small-key", "big-key", "dungeon-map", "compass" };
        static readonly HashSet<string> Solid = new HashSet<string> { "sign", "cook-pot", "torch", "block", "lever", "drift-stone", "statue" };
        static readonly HashSet<string> Unseen = new HashSet<string> { "spot", "rule", "warmth", "light", "door", "key-door", "boss-door", "game-piece", "minecart", "platform", "boss", "person", "teacher", "game", "great-fairy", "fairy", "fairy-fountain" };

        /// <summary>It is made for the Magnet, so there is nothing to tick.</summary>
        public static bool IsMade(string name) { return Always.Contains(name); }
        public static bool IsUsual(string name) { return Usual.Contains(name) || (WorldLayout.ItemNumber(name) != 0 && !WorldTables.Items.ContainsKey(name)); }
        public static bool CanMove(string name) { return IsMade(name) || IsUsual(name) || Solid.Contains(name) || WorldTables.Items.ContainsKey(name); }
        /// <summary>Whether it stands in the way, and doesn't fly to Link.</summary>
        public static bool IsSolid(string name) { return Solid.Contains(name); }
        public static bool CanSparkle(string name) { return !Unseen.Contains(name) && !WorldTables.Enemies.ContainsKey(name); }
        public static bool Moves(string name, WorldLayout.Settings set)
        {
            return IsMade(name) || (CanMove(name) && (set[Moved] == "1" || (IsUsual(name) && set[Moved] != "0")) && !(name == "sign" && set["hidden"] == "1"));
        }

        /// <summary>What the setting is for a tick, which is left out where it says what is so anyway.</summary>
        public static string SettingFor(string name, bool on) { return on == IsUsual(name) ? "" : on ? "1" : "0"; }

        // Things of the original rooms, by their number in the game.
        const int Pot = 5, Statue = 39, GroundItem = 0;
        public static bool OriginalIsUsual(int id, int type) { return id == Pot || (id == GroundItem && (type == 0x3F || (type >= 0x50 && type <= 0x59) || (type >= 0x5C && type <= 0x5F))); }
        public static bool OriginalCanMove(int id) { return id == Pot || id == Statue || id == GroundItem; }

        /// <summary>Why a piece of this size can't lift off, or null.</summary>
        public static string TooLarge(int w, int h)
        {
            return w <= MostSide && h <= MostSide && w * h <= MostTiles ? null
                : "The Magnet lifts pieces of up to " + MostSide + " tiles wide and high, and " + MostTiles + " tiles in all. This one is " + w + " by " + h + ".";
        }
    }
}
