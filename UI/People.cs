using System.Collections.Generic;
using System.Linq;

namespace MinishMaker.UI
{
    /// <summary>The characters of the game that can stand in a room with words of their own. The ids match tools/hack/looks.py.</summary>
    public static class People
    {
        public class Look { public string Id, Name, Group; }

        static IEnumerable<Look> Make(string group, params string[] pairs)
        {
            for (int i = 0; i < pairs.Length; i += 2) yield return new Look { Id = pairs[i], Name = pairs[i + 1], Group = group };
        }

        public static readonly List<Look> All = Make("Townsfolk",
                "postman", "Mail carrier",
                "town-0", "Bald old man",
                "town-1", "Old man, white hair",
                "town-2", "Old woman, bun",
                "town-3", "Old woman, white hair",
                "town-4", "Man, moustache",
                "town-5", "Man, sandy hair",
                "town-6", "Woman, blonde, hair up",
                "town-7", "Woman, brown bun",
                "town-8", "Young man, blond",
                "town-9", "Young man, brown hair",
                "town-10", "Woman, long blonde hair",
                "town-11", "Woman, long brown hair",
                "town-12", "Woman, white cap",
                "town-13", "Man, glasses",
                "town-14", "Woman, wavy hair",
                "town-15", "Person with very big hair",
                "town-16", "Man, headband",
                "town-17", "Man, topknot",
                "town-18", "Man, dark cap",
                "town-19", "Person with a mouse on the hat",
                "town-20", "Teenager, brown hair")
            .Concat(Make("Children",
                "kid-0", "Child, brown hair",
                "kid-1", "Child, dark blue hair",
                "kid-3", "Child, blue cap",
                "kid-4", "Child, ponytail",
                "kid-5", "Child, pigtails",
                "kid-6", "Child, big head",
                "kid-7", "Child, blond",
                "kid-8", "Child, orange hair"))
            .Concat(Make("Workers and shopkeepers",
                "smith", "Blacksmith",
                "talon", "Rancher",
                "malon", "Ranch girl",
                "farmer", "Farmer, straw hat",
                "farmer-2", "Farmer, orange hat",
                "mutoh", "Master carpenter",
                "pita", "Baker",
                "brocco", "Cook",
                "pina", "Greengrocer",
                "stockwell", "Shopkeeper",
                "anju", "Cucco keeper",
                "mama", "Cafe owner",
                "carlov", "Figurine maker",
                "teacher", "Teacher"))
            .Concat(Make("Castle and nobles",
                "guard", "Guard",
                "maid", "Maid",
                "mayor", "Mayor",
                "minister", "Minister",
                "king", "King",
                "zelda", "Princess",
                "din", "Traveler in red",
                "nayru", "Traveler in blue",
                "farore", "Traveler in green",
                "swordsman", "Ghostly sword master"))
            .Concat(Make("Minish and Wind Tribe",
                "gregal", "Sick wind tribe elder",
                "wind-1", "Wind Tribe, red hat",
                "wind-2", "Wind Tribe, red hair",
                "wind-3", "Wind Tribe, bald",
                "wind-4", "Wind Tribe, blue hood",
                "forest-minish", "Forest Minish",
                "gentari", "Minish elder",
                "festari", "Minish priest",
                "mountain-minish", "Mountain Minish",
                "town-minish", "Town Minish",
                "ezlo", "Ezlo as a Minish"))
            .Concat(Make("Odd folk and ghosts",
                "tingle", "Tingle",
                "percy", "Poet",
                "dampe", "Gravekeeper",
                "hurdy", "Hurdy-gurdy player",
                "syrup", "Witch at the cauldron",
                "gina", "Ghost with a bow",
                "goron", "Goron",
                "moblin-lady", "Moblin lady"))
            .Concat(Make("Animals",
                "cat", "Cat",
                "dog", "Dog",
                "cow", "Cow",
                "cucco", "Cucco"))
            .ToList();

        // The character's number in the game and its form, and the look here.
        static readonly Dictionary<int, string> Numbers = new Dictionary<int, string>
        {
            { 0x0400, "postman" }, { 0x0600, "town-0" }, { 0x0601, "town-1" }, { 0x0602, "town-2" }, { 0x0603, "town-3" }, { 0x0604, "town-4" },
            { 0x0605, "town-5" }, { 0x0606, "town-6" }, { 0x0607, "town-7" }, { 0x0608, "town-8" }, { 0x0609, "town-9" }, { 0x060A, "town-10" },
            { 0x060B, "town-11" }, { 0x060C, "town-12" }, { 0x060D, "town-13" }, { 0x060E, "town-14" }, { 0x060F, "town-15" }, { 0x0610, "town-16" },
            { 0x0611, "town-17" }, { 0x0612, "town-18" }, { 0x0613, "town-19" }, { 0x0614, "town-20" }, { 0x0700, "kid-0" }, { 0x0701, "kid-1" },
            { 0x0703, "kid-3" }, { 0x0704, "kid-4" }, { 0x0705, "kid-5" }, { 0x0706, "kid-6" }, { 0x0707, "kid-7" }, { 0x0708, "kid-8" },
            { 0x0800, "guard" }, { 0x0B00, "maid" }, { 0x2200, "smith" }, { 0x1D00, "talon" }, { 0x1E00, "malon" }, { 0x3E00, "farmer" },
            { 0x3E01, "farmer-2" }, { 0x2900, "mutoh" }, { 0x0E00, "pita" }, { 0x1200, "brocco" }, { 0x1400, "pina" }, { 0x1C00, "stockwell" },
            { 0x4500, "anju" }, { 0x4600, "mama" }, { 0x4B00, "mayor" }, { 0x2500, "minister" }, { 0x2400, "king" }, { 0x2800, "zelda" },
            { 0x1700, "din" }, { 0x1800, "nayru" }, { 0x1900, "farore" }, { 0x1B00, "tingle" }, { 0x3A00, "percy" }, { 0x3F00, "carlov" },
            { 0x4000, "dampe" }, { 0x4800, "teacher" }, { 0x5300, "hurdy" }, { 0x3600, "syrup" }, { 0x3000, "swordsman" }, { 0x4300, "gina" },
            { 0x4A00, "gregal" }, { 0x4900, "wind-1" }, { 0x4901, "wind-2" }, { 0x4902, "wind-3" }, { 0x4903, "wind-4" }, { 0x3200, "goron" },
            { 0x3C00, "moblin-lady" }, { 0x0300, "forest-minish" }, { 0x0100, "gentari" }, { 0x0200, "festari" }, { 0x2D00, "mountain-minish" }, { 0x3800, "town-minish" },
            { 0x0F00, "ezlo" }, { 0x2C00, "cat" }, { 0x3500, "dog" }, { 0x3100, "cow" }, { 0x5400, "cucco" },
        };

        /// <summary>The look of a character of the original game, or null if it isn't one of ours.</summary>
        public static string LookOf(int id, int form)
        {
            string look;
            return Numbers.TryGetValue(id << 8 | form, out look) || Numbers.TryGetValue(id << 8, out look) ? look : null;
        }

        public static Look Find(string id) { return All.FirstOrDefault(p => p.Id == id) ?? All[0]; }
    }
}
