using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace MinishMaker.Core
{
    /// <summary>
    /// The original dungeons. A room of one that nobody redrew stays what it was: with its enemies, puzzles, keys, doors and boss. The tick "Keep the
    /// original room's own characters..." turns that off ("keep=0"), and keeps them in any other room too ("keep=1"). tools/hack/dungeons.py in the
    /// game's source does the same, so change both.
    /// </summary>
    static class WorldDungeons
    {
        static readonly HashSet<int> Areas = new HashSet<int> { 0x18, 0x48, 0x49, 0x4A, 0x50, 0x51, 0x58, 0x59, 0x5A, 0x60, 0x68, 0x70, 0x71, 0x88, 0x89, 0x8A, 0x8B, 0x8C, 0x8D };
        const int Near = 24, Edge = 3; // how far an entrance can be from the exit that it stands for: from a spot, in pixels, and from an edge, in tiles

        public static bool IsDungeon(int area) { return Areas.Contains(area); }

        /// <summary>Whether a room keeps its original characters without being told to.</summary>
        public static bool ByItself(WorldLayout world, string room)
        {
            return IsDungeon(WorldBuild.KeyOf(room) >> 8) && !world.IsDrawn(room) && !world.Phases.ContainsKey(room);
        }

        /// <summary>Whether a room keeps its original characters, enemies and events.</summary>
        public static bool Keeps(WorldLayout world, string room)
        {
            WorldLayout.Settings setup;
            var said = world.Setups.TryGetValue(room, out setup) ? setup["keep"] : "";
            return said == "1" || said == "" && ByItself(world, room);
        }

        /// <summary>The setting for the tick: only what differs from what the room does by itself is written down.</summary>
        public static string Setting(WorldLayout world, string room, bool keep) { return keep == ByItself(world, room) ? "" : keep ? "1" : "0"; }

        /// <summary>Whether the entrance on this tile of a room is where this exit is: a spot, or a half of an edge (two bits for each: up, right, down, left).</summary>
        static bool IsNear(BuiltRoom m, int x, int y, int[] t)
        {
            if ((t[0] & 1) != 0) return Math.Abs(x * 16 + 8 - t[1]) <= Near && Math.Abs(y * 16 + 8 - t[2]) <= Near;
            var far = new[] { y, m.W - 1 - x, m.H - 1 - y, x };
            for (int side = 0; side < 4; side++)
            {
                int along = side % 2 == 1 ? y * 2 - m.H : x * 2 - m.W, half = along >= 0 ? 1 : 0;
                if (far[side] <= Edge && (t[5] >> side * 2 & 3) != 0 && ((t[5] >> side * 2 + half & 1) != 0 || Math.Abs(along) <= 2)) return true;
            }
            return false;
        }

        static BuiltRoom Whole(Dictionary<int, BuiltRoom> rooms, int key) { BuiltRoom m; return rooms.TryGetValue(key, out m) && m.Whole ? m : null; }

        /// <summary>Whether the original exit here already does what an entrance would.</summary>
        public static bool Covers(Dictionary<int, BuiltRoom> rooms, int key, int x, int y, int to)
        {
            var m = Whole(rooms, key);
            return m != null && Whole(rooms, to) != null && m.Exits.Any(t => (t[6] << 8 | t[7]) == to && IsNear(m, x, y, t));
        }

        /// <summary>Whether two rooms lie next to each other as they do in the original. Link then crosses over the original way, and the view slides.</summary>
        public static bool SideBySide(BuiltRoom a, BuiltRoom b, int dx, int dy)
        {
            return a.Whole && b.Whole && a.Area == b.Area && b.Place.X - a.Place.X == dx * 16 && b.Place.Y - a.Place.Y == dy * 16;
        }

        /// <summary>Leaves out the original exits that another entrance took the place of, and those that would put Link into something that was drawn.</summary>
        public static void FinishExits(WorldBuild build, Func<int, int, int, bool> open)
        {
            var ends = build.Layout.Doors.SelectMany(d =>
            {
                int a = WorldBuild.KeyOf(d.From), b = WorldBuild.KeyOf(d.To);
                var one = new { Key = a, X = d.FromX, Y = d.FromY, To = b };
                return d.TwoWay ? new[] { one, new { Key = b, X = d.ToX, Y = d.ToY, To = a } } : new[] { one };
            }).Where(e => build.Rooms.ContainsKey(e.To)).ToList();
            foreach (var m in build.Rooms.Values.Where(r => r.Whole))
            {
                var mine = ends.Where(e => e.Key == m.Key && !Covers(build.Rooms, e.Key, e.X, e.Y, e.To)).ToList();
                m.Exits.RemoveAll(t =>
                {
                    int to = t[6] << 8 | t[7];
                    if (mine.Any(e => IsNear(m, e.X, e.Y, t))) return true;
                    if (build.Rooms[to].Whole || open(to, t[3] >> 4, t[4] >> 4)) return false;
                    build.Notes.Add(build.NameOf(m.Key) + ": an original exit is left out, because something is in the way where it comes out in " + build.NameOf(to) + ".");
                    return true;
                });
            }
        }
    }
}
