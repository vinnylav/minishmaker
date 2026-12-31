using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using MinishMaker.Core;

namespace MinishMaker.UI
{
    /// <summary>
    /// Stamps of the original game. This is only a list of where the pieces are: their tiles come from the ROM of the project.
    /// To add one, find its box on the original map (F6) and add a line.
    /// </summary>
    static class ReadyStamps
    {
        // kind | name | area | room (both hex) | column | row | width | height
        static readonly string[] Places =
        {
            "Houses|Link's house|03|01|39|20|8|5",
            "Houses|Link's house and garden|03|01|34|20|14|12",
            "Houses|Ranch house|03|05|19|35|9|6",
            "Houses|Farm shed|03|04|2|1|4|5",
            "Houses|Percy's house|03|09|7|0|4|6",
            "Houses|Yellow town house|02|00|39|33|5|5",
            "Houses|Red town house|02|00|35|42|5|6",
            "Houses|Blue town house|02|00|41|49|5|6",
            "Houses|Purple town house|02|00|1|32|5|5",
            "Houses|Domed town house|02|00|7|17|5|6",
            "Houses|Stone town house|02|00|2|5|5|7",
            "Houses|Wooden town house|02|00|17|52|5|5",
            "Houses|Watermill|02|00|6|41|8|6",
            "Houses|Mushroom house|00|00|42|1|4|5",
            "Houses|Red lake house|0B|00|16|0|4|4",
            "Houses|House on the water|0B|00|40|51|4|7",
            "Houses|Graveyard house|09|00|24|22|4|5",
            "Houses|Red mushroom house|01|00|16|30|4|5",
            "Houses|Teal mushroom house|01|00|20|25|5|5",
            "Houses|Blue mushroom house|01|00|24|28|5|5",
            "Houses|Barrel house|01|00|50|24|11|17",
            "Cave mouths|Field cave|03|06|15|18|3|2",
            "Cave mouths|Ranch cave|03|05|13|26|3|2",
            "Cave mouths|Swamp cave|04|00|25|25|3|2",
            "Cave mouths|Crenel cave|06|04|24|12|3|2",
            "Cave mouths|Crenel cliff cave|06|02|28|10|3|2",
            "Cave mouths|Crenel mine entrance|06|02|3|2|7|6",
            "Cave mouths|Crenel stone door|06|02|13|18|3|3",
            "Cave mouths|Veil Falls cave|0A|00|9|11|3|2",
            "Cave mouths|Cave way out|26|00|4|26|3|3",
            "Cave mouths|Bone doorway|10|00|6|2|3|3",
            "Bridges and stairs|Field bridge|03|01|10|5|5|3",
            "Bridges and stairs|Wide field bridge|03|01|8|37|9|3",
            "Bridges and stairs|Small field bridge|03|07|4|24|4|3",
            "Bridges and stairs|Tall field bridge|03|07|21|13|3|8",
            "Bridges and stairs|Woods bridge|00|00|42|22|10|2",
            "Bridges and stairs|Town bridge|02|00|11|14|7|2",
            "Bridges and stairs|Wide town bridge|02|00|26|52|11|5",
            "Bridges and stairs|Town steps|02|00|6|31|3|2",
            "Bridges and stairs|Lake bridge|0B|00|10|13|3|7",
            "Bridges and stairs|Swamp bridge, going up|04|00|28|13|7|8",
            "Bridges and stairs|Swamp bridge, going down|04|00|40|13|7|7",
            "Bridges and stairs|Ruins stairs|05|00|6|6|3|3",
            "Bridges and stairs|Crenel ladder|06|04|9|16|3|2",
            "Bridges and stairs|Veil Falls ladder|0A|00|2|43|3|2",
            "Bridges and stairs|Mine stairs|10|00|35|9|2|2",
            "Trees|Field tree|03|06|54|15|4|4",
            "Trees|Field tree with a door|03|07|2|53|4|4",
            "Trees|Row of field trees|03|06|24|29|10|4",
            "Trees|Dead field tree|03|08|11|4|4|4",
            "Trees|Haystack|03|05|14|32|2|2",
            "Trees|Woods pine|00|00|16|4|4|4",
            "Trees|Round woods tree|00|00|10|4|4|4",
            "Trees|Woods tree with a door|00|00|31|25|4|4",
            "Trees|Fallen logs|00|00|8|38|8|2",
            "Trees|Town tree|02|00|25|3|4|4",
            "Trees|Flowering bush|02|00|27|8|2|2",
            "Trees|Lake pine|0B|00|38|3|4|4",
            "Trees|Round lake tree|0B|00|8|38|4|4",
            "Trees|Lake tree with a door|0B|00|14|40|4|4",
            "Trees|Crenel dead tree|06|04|31|21|3|3",
            "Trees|Valley dead tree|09|00|2|18|4|5",
            "Landmarks|Ranch gate|03|05|15|41|6|3",
            "Landmarks|Farm field|03|04|2|12|11|11",
            "Landmarks|Castle gate|03|06|29|2|5|6",
            "Landmarks|Castle tower in the water|03|06|21|3|2|6",
            "Landmarks|Field waterfall|03|06|11|27|3|4",
            "Landmarks|Stump|03|05|16|1|3|3",
            "Landmarks|Woods shrine|00|00|24|33|9|10",
            "Landmarks|Woods pond|00|00|6|19|7|4",
            "Landmarks|Town gate|02|00|27|16|9|8",
            "Landmarks|Town fountain|02|00|19|24|6|4",
            "Landmarks|Well|02|00|46|38|5|5",
            "Landmarks|Market stall|02|00|27|30|4|4",
            "Landmarks|Outdoor tables|02|00|19|43|4|4",
            "Landmarks|Garden fountain|07|00|12|1|5|7",
            "Landmarks|Flower bed|07|00|19|4|3|4",
            "Landmarks|Long flower bed|07|00|26|21|3|8",
            "Landmarks|Round garden bush|07|00|23|19|3|3",
            "Landmarks|Bush garden|07|00|42|15|6|8",
            "Landmarks|Castle door|07|00|28|0|7|5",
            "Landmarks|Cloud tower|08|00|23|10|15|13",
            "Landmarks|Gravestone|09|00|7|10|3|4",
            "Landmarks|Open grave|09|00|4|7|3|3",
            "Landmarks|Royal tomb|09|00|11|0|8|8",
            "Landmarks|Graveyard gate|09|00|13|20|4|4",
            "Landmarks|Ruined pillar|05|00|5|21|2|5",
            "Landmarks|Small waterfall|0A|00|14|49|3|4",
            "Landmarks|Mine cart|10|00|8|13|4|3",
            "Landmarks|Mine workbench|10|00|24|18|5|4",
        };

        /// <summary>Houses, cave mouths and so on, in the order of the list.</summary>
        public static readonly string[] Kinds = Places.Select(p => p.Split('|')[0]).Distinct().ToArray();

        static List<Stamp> all;
        static ROM of;

        /// <summary>All of them. The first time, this reads the rooms that they are in.</summary>
        public static List<Stamp> All()
        {
            if (all != null && of == ROM.Instance) return all;
            var found = new List<Stamp>();
            foreach (var room in Places.Select(p => p.Split('|')).GroupBy(p => p[2] + p[3]))
            {
                Func<string, int> hex = s => int.Parse(s, NumberStyles.HexNumber);
                int area = hex(room.First()[2]);
                try
                {
                    var from = Room.Original(area, hex(room.First()[3]));
                    foreach (var p in room)
                    {
                        var n = p.Skip(4).Select(int.Parse).ToArray();
                        var stamp = Stamp.Cut(from, area, new Rectangle(n[0], n[1], n[2], n[3]), new[] { 1, 2 });
                        if (stamp == null) continue;
                        stamp.Name = p[1];
                        stamp.Kind = p[0];
                        found.Add(stamp);
                    }
                }
                catch (Exception e) { CrashReport.Write(e); } // a ROM without this room; the others still work
            }
            var order = Places.Select(p => p.Split('|')[1]).ToList();
            of = ROM.Instance;
            return all = found.OrderBy(s => order.IndexOf(s.Name)).ToList();
        }
    }
}
