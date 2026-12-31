// Item spots keep their numbers: when they are moved, copied, removed, saved and undone, and in worlds from before there were any.
// Needs no ROM. SpotTest.exe <empty folder>
using System; using System.Collections.Generic; using System.IO; using System.Linq; using MinishMaker.Core;
static class SpotTest
{
    static int bad;
    static void Say(string what, bool ok) { if (!ok) bad++; Console.WriteLine((ok ? "ok   " : "FAIL ") + what); }
    static ChestData Chest(int x, int y, byte flag = 0, byte type = 2, ushort more = 0) { return new ChestData(type, flag, 1, 0, (ushort)(y << 6 | x), more); }
    static int At(int x, int y) { return y << 6 | x; }

    static int Main(string[] a)
    {
        var folder = a[0];
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, WorldLayout.FileName);
        File.WriteAllText(file, string.Join("\n", "romods-world|1", "room|03-01|0|0|40|40|x",
            "thing|03-01|bow|3|4", "thing|03-01|octorok|5|5", "thing|03-01|person|6|6|id=Ann|item=glider|sells=apple", "thing|03-01|person|7|6|id=Bob",
            "thing|03-01|great-fairy|9|9|item=heal", "thing|03-01|apple|2|2", "thing|03-01|kinstone|8|8", "own|03-01|1|4+1|in=1", "own|03-01|1|4|in=1",
            "scene|S|03-01", "step|item|item=bow", "step|wait|time=1", "quest|Q|item=shield|start=apple") + "\n");
        var w = WorldLayout.Load(folder);
        var spots = w.ToString();
        Func<string, string[]> of = name => w.Things.Where(t => t.Name == name).Select(t => t.Set["spot"] + "/" + t.Set["spot2"]).ToArray();
        Say("an old world gets numbers: " + string.Join(" ", w.Things.Select(t => t.Name + " " + t.Set["spot"] + "/" + t.Set["spot2"])),
            of("bow")[0] == "1/" && of("person")[0] == "2/3" && of("person")[1] == "/" && of("kinstone")[0] == "4/" && of("octorok")[0] == "/" && of("great-fairy")[0] == "/" && of("apple")[0] == "/");
        Say("so do quests, cutscenes and copies of originals", w.Quests[0].Set["spot"] == "5" && w.Quests[0].Set["spot2"] == "6" && w.Scenes[0].Steps[0].Set["spot"] == "7" && w.Scenes[0].Steps[1].Set["spot"] == ""
            && w.Own["03-01|1|4+1"]["spot"] == "8" && w.Own["03-01|1|4"]["spot"] == "" && w.NextSpot == 9);
        Say("it knows that the file doesn't have them yet", w.NewSpots);
        Say("reading the same file again gives the same", WorldLayout.Load(folder).ToString() == spots);
        w.Things.First(t => t.Name == "bow").Set["noshuffle"] = "1";
        w.Save(folder);
        w = WorldLayout.Load(folder);
        Say("saved and read again", !w.NewSpots && w.NextSpot == 9 && of("bow")[0] == "1/" && w.Things[0].Set["noshuffle"] == "1");

        var kin = w.Things.First(t => t.Name == "kinstone");
        kin.X = 20;
        w.Things.Add(new WorldLayout.PlacedThing { Room = "03-01", Name = "kinstone", X = 8, Y = 8, Set = kin.Set.Copy() }); // a copy
        w.Things.Insert(0, new WorldLayout.PlacedThing { Room = "03-01", Name = "shield", X = 1, Y = 1 });
        w.Things.Remove(w.Things.First(t => t.Set["id"] == "Ann"));
        w.Save(folder);
        w = WorldLayout.Load(folder);
        Say("the moved one keeps its number, the copy and a new one get others", of("kinstone")[0] == "4/" && of("kinstone")[1] == "10/" && of("shield")[0] == "9/" && of("bow")[0] == "1/");
        w.Things.RemoveAll(t => t.Name == "kinstone");
        w.Save(folder);
        w = WorldLayout.Load(folder);
        w.Things.Add(new WorldLayout.PlacedThing { Room = "03-01", Name = "bow", X = 8, Y = 8 });
        w.Save(folder);
        w = WorldLayout.Load(folder);
        Say("a removed number isn't used again", of("bow")[1] == "11/");

        // A room with two drawings: the same thing on the same tile is one spot, and stays it when both move.
        Func<int, WorldLayout.PlacedThing> chest = x => new WorldLayout.PlacedThing { Room = "03-01", Name = "big-chest", X = x, Y = 30 };
        w.Things.AddRange(new[] { chest(10), chest(10), chest(11) });
        w.Save(folder);
        w = WorldLayout.Load(folder);
        var big = of("big-chest");
        Say("one number in all drawings of a room: " + string.Join(" ", big), big[0] == big[1] && big[2] != big[0]);
        foreach (var t in w.Things.Where(t => t.X == 10)) t.X = 12;
        w.Save(folder);
        w = WorldLayout.Load(folder);
        Say("also after both moved", of("big-chest").SequenceEqual(big));

        // Chests. 40 and 41 are the numbers of the original room's own chests.
        var original = new List<byte> { 0, 40, 41 };
        var c = new ChestSpots(folder);
        c.Match(3, 1, new[] { Chest(1, 1), Chest(2, 2, 41, 3, 56), Chest(3, 3), Chest(0, 0, 0, 7), new ChestData(), Chest(9, 9) }, original);
        int one = c.NumberAt("03-01", At(1, 1)), old = c.NumberAt("03-01", At(2, 2)), three = c.NumberAt("03-01", At(3, 3));
        Say("chests get numbers: " + one.ToString("X") + " " + old.ToString("X") + " " + three.ToString("X"), one == 0x20000001 && three == 0x20000002 && old == (0x40000000 | 3 << 16 | 1 << 10 | 3 << 8 | 2) && c.NumberAt("03-01", At(9, 9)) == 0);
        c.SetNever("03-01", At(1, 1), true);
        c.Move("03-01", At(1, 1), At(5, 6));
        c.Match(3, 1, new[] { Chest(2, 2, 41), Chest(5, 6), Chest(1, 1) }, original);
        Say("a moved chest keeps its number and its mark", c.NumberAt("03-01", At(5, 6)) == one && c.NeverAt("03-01", At(5, 6)) && !c.NeverAt("03-01", At(1, 1)) && c.NumberAt("03-01", At(1, 1)) == 0x20000003);
        c.Match(4, 0, new[] { Chest(5, 6) }, new List<byte>());
        c.Save();
        c = new ChestSpots(folder);
        Say("chests saved and read again", c.NumberAt("03-01", At(5, 6)) == one && c.NeverAt("03-01", At(5, 6)) && c.NumberAt("04-00", At(5, 6)) == 0x20000004 && c.NumberAt("03-01", At(3, 3)) == 0);
        c.Match(4, 0, new ChestData[0], new List<byte>());
        c.Match(4, 0, new[] { Chest(5, 6) }, new List<byte>());
        Say("a removed chest's number isn't used again", c.NumberAt("04-00", At(5, 6)) == 0x20000005);
        Console.WriteLine(bad + " failures");
        return bad;
    }
}
