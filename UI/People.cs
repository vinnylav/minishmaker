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

        public static Look Find(string id) { return All.FirstOrDefault(p => p.Id == id) ?? All[0]; }
    }
}
