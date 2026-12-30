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

        public const int MaxEnemies = 12, MaxObjects = 30; // in one room

        static IEnumerable<Thing> Make(bool enemy, string group, params string[] pairs)
        {
            for (int i = 0; i < pairs.Length; i += 2)
                yield return new Thing { Id = pairs[i], Name = pairs[i + 1], Group = group, Enemy = enemy };
        }

        public static readonly List<Thing> All = Make(true, "Easy",
                "octorok", "Octorok", "octorok-blue", "Blue octorok", "chuchu-green", "Green chuchu", "chuchu-red", "Red chuchu", "chuchu-blue", "Blue chuchu",
                "keese", "Keese", "crow", "Crow", "rope", "Rope", "beetle", "Beetle", "sluggula", "Sluggula", "leever", "Leever", "tektite", "Tektite")
            .Concat(Make(true, "Tricky",
                "peahat", "Peahat", "rollobite", "Rollobite", "pesto", "Pesto", "puffstool", "Puffstool", "spiny-chuchu", "Spiny chuchu",
                "spiked-beetle", "Spiked beetle", "helmasaur", "Helmasaur", "bob-omb", "Bob-omb", "like-like", "Like Like"))
            .Concat(Make(true, "Strong",
                "moblin-spear", "Moblin with a spear", "moblin-bow", "Moblin with a bow", "stalfos", "Stalfos", "gibdo", "Gibdo", "ghini", "Ghini",
                "wizzrobe", "Wizzrobe", "scissors-beetle", "Scissors beetle", "darknut", "Darknut"))
            .Concat(Make(false, "Pots and blocks",
                "pot", "Pot", "pot-heart", "Pot with a heart", "pot-bombs", "Pot with bombs", "pot-arrows", "Pot with arrows", "statue", "Statue"))
            .Concat(Make(false, "Lying on the ground (once)",
                "rupee-1", "Green rupee", "rupee-5", "Blue rupee", "rupee-20", "Red rupee", "rupee-50", "Big rupee (50)",
                "heart-piece", "Piece of heart", "heart-container", "Heart container"))
            .Concat(Make(false, "Weapons, food and materials",
                "stick", "Stick", "apple", "Apple", "mushroom", "Mushroom", "meat", "Roasted meat", "wood", "Wood", "stone", "Stone", "herb", "Herb"))
            .Concat(Make(false, "People and quests",
                "ghost", "Ghost who wants a last fight"))
            .ToList();

        public static Thing Find(string id) { return All.FirstOrDefault(t => t.Id == id); }
        public static string NameOf(string id) { var t = Find(id); return t == null ? id : t.Name; }
        public static Color ColorOf(string id) { var t = Find(id); return t != null && t.Enemy ? Color.Firebrick : Color.MediumPurple; }

        /// <summary>Two letters for the map, such as "Oc" for an octorok.</summary>
        public static string Short(string id)
        {
            var words = NameOf(id).Split(' ');
            return words.Length > 1 && char.IsLetter(words[1][0]) ? "" + words[0][0] + char.ToLower(words[1][0]) : words[0].Substring(0, 2);
        }
    }

    public partial class WorldWindow
    {
        public Core.WorldLayout.PlacedThing ThingAt(int area, int room, Point t)
        {
            var id = IdOf(area, room);
            return world.Things.LastOrDefault(q => q.Room == id && q.X == t.X && q.Y == t.Y);
        }

        public void PutThing(int area, int room, Point t, Thing thing)
        {
            var r = PlaceRoom(area, room);
            var old = ThingAt(area, room, t);
            int same = world.Things.Count(q => q.Room == r.Id && q != old && Thing.Find(q.Name) != null && Thing.Find(q.Name).Enemy == thing.Enemy);
            int most = thing.Enemy ? Thing.MaxEnemies : Thing.MaxObjects;
            if (same >= most)
                throw new InvalidOperationException("A room can have " + most + (thing.Enemy ? " enemies" : " objects") + " at most.");
            Remember();
            world.Things.Remove(old);
            if (thing.Id == "ghost") world.Things.RemoveAll(q => q.Name == "ghost"); // there is only one: a new spot moves him
            world.Things.Add(new Core.WorldLayout.PlacedThing { Room = r.Id, Name = thing.Id, X = t.X, Y = t.Y });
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
