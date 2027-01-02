// Walks through small made-up worlds, to see that "Walk through the world" finds what is wrong with them, and nothing else. No ROM is needed.
// Run from the folder of the build:  PlayTest.exe
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using MinishMaker.Core;

static class PlayTest
{
    static bool ok = true;
    static WorldLayout world;
    static Dictionary<string, Playthrough.RoomFacts> facts;

    static void Say(string what, bool good) { ok &= good; Console.WriteLine((good ? "ok   " : "FAIL ") + what); }

    /// <summary>
    /// A room, drawn: # wall, . ground, ~ water, o hole, C climbable, v ^ < > ledges, G dirt that the mole mitts clear, X a wall that a bomb opens from below,
    /// S the start, W a start in water, and any other letter is a thing from the list, such as "a=bombs" or "b=button|sets=x".
    /// </summary>
    static void Room(string id, int x, int y, string map, params string[] things)
    {
        var rows = map.Split('/');
        var g = new PlayGround(rows[0].Length, rows.Length);
        world.Rooms.Add(new WorldLayout.PlacedRoom { Area = Convert.ToInt32(id.Substring(0, 2), 16), Room = Convert.ToInt32(id.Substring(3), 16), X = x, Y = y, W = g.W, H = g.H });
        facts[id] = new Playthrough.RoomFacts { Ground = g, Drawn = true };
        for (int r = 0; r < g.H; r++)
            for (int c = 0; c < g.W; c++)
            {
                var t = new PlayGround.Tile();
                char k = rows[r][c];
                int way = "^>v<".IndexOf(k);
                if (k == '#' || k == 'X' || k == 'G') { t.Solid = t.Tight = PlayGround.Wall; t.ClearedBy = k == 'X' ? Can.Bombs : k == 'G' ? Can.MoleMitts : 0; }
                else if (k == '~' || k == 'W') t.Does = PlayGround.Does.Water;
                else if (k == 'o') t.Does = PlayGround.Does.Hole;
                else if (k == 'C') { t.Does = PlayGround.Does.Climb; t.Down = 4; }
                else if (way >= 0) { t.Does = PlayGround.Does.Ledge; t.Solid = t.Tight = PlayGround.Wall; t.X = way == 1 ? 1 : way == 3 ? -1 : 0; t.Y = way == 0 ? -1 : way == 2 ? 1 : 0; t.Down = 1 << way; }
                else t.Open = true;
                g.Tiles[r * g.W + c] = t;
                if (k == 'X') g.Walls.Add(new KeyValuePair<Point, Point>(new Point(c, r), new Point(0, 1)));
                if (k == 'S' || k == 'W') { world.StartId = id; world.StartX = c; world.StartY = r; }
                foreach (var thing in things.Where(q => q[0] == k))
                {
                    var parts = thing.Substring(2).Split('|');
                    if (parts[0] == "hat") { world.CapId = id; world.CapX = c; world.CapY = r; }
                    else if (parts[0].StartsWith("chest:")) facts[id].Items.Add(new Playthrough.Item { X = c, Y = r, Chest = true, Id = parts[0].Substring(6), Name = "a chest", Sets = WorldLayout.Settings.Read(parts.Skip(1))["sets"] });
                    else world.Things.Add(new WorldLayout.PlacedThing { Room = id, X = c, Y = r, Name = parts[0], Set = WorldLayout.Settings.Read(parts.Skip(1)) });
                }
            }
    }

    static void New() { world = new WorldLayout(); facts = new Dictionary<string, Playthrough.RoomFacts>(); }
    static void Door(string from, int x, int y, string to, int x2, int y2, bool two = true) { world.Doors.Add(new WorldLayout.Door { From = from, FromX = x, FromY = y, To = to, ToX = x2, ToY = y2, TwoWay = two }); }

    static void Quest(string name, string set) { world.Quests.Add(new WorldLayout.Quest { Name = name, Set = WorldLayout.Settings.Read(set.Split('|')) }); }

    /// <summary>Walks, and compares the problems with what is expected: a few words of each, in any order.</summary>
    static Playthrough Walk(string what, params string[] expected)
    {
        var p = new Playthrough(world, r => facts[r.Id], r => "room " + r.Id, n => n);
        var problems = p.Notes.Where(n => n.Problem).Select(n => n.Text).ToList();
        bool good = problems.Count == expected.Length && expected.All(e => problems.Any(q => e.Split('*').All(q.Contains)));
        Say(what + (good ? "" : "\n     expected: " + string.Join(" / ", expected) + "\n     but got:  " + string.Join(" / ", problems)), good);
        return p;
    }

    static int Main()
    {
        // A made-up game to play in, as in Core/GamePack.cs.
        System.IO.File.WriteAllLines(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, GamePack.ListName), new[] {
            "item|apple|1|Apple|Apples|4|0|An apple.|0|" + new string('1', 256), "item|wood|4|Wood|Wood|0|0|Some wood.|4|" + new string('2', 256), "object|guide|6|3|Someone with a sword|sword" });
        New(); Room("01-00", 0, 0, "#######/#S..dc#/###.###/###p###/#######", "p=person|id=Ann|sells=bombs|price=60|sold=paid", "d=door|when=paid", "c=heart-piece");
        Walk("a gate that opens once Link bought something");

        New(); Room("01-00", 0, 0, "#######/#S...a#/#######", "a=for-sale|sells=bow|price=200");
        Walk("something that costs more than the wallet holds", "bow*Bow for sale*200 rupees*holds 100");

        New(); Room("01-00", 0, 0, "#######/#S.b.a#/#######", "a=for-sale|sells=bow|price=200", "b=wallet");
        Walk("the same with a bigger wallet");

        New(); Room("01-00", 0, 0, "#######/#S...a#/#######", "a=for-sale|sells=bow|wants=wood|count=3");
        Walk("a trade for something that isn't there", "bow*Wood*can't get any");

        New(); Room("01-00", 0, 0, "#######/#Sa.b.#/#######", "a=for-sale|sells=apple|price=5|stock=once", "b=heart-piece");
        Walk("the last one leaves the way free");

        New(); Room("01-00", 0, 0, "#######/#Sa.b.#/#######", "a=for-sale|sells=apple|price=5", "b=heart-piece");
        Walk("a shop that never empties is in the way", "heart-piece*nothing leads there");

        New(); Room("01-00", 0, 0, "########/#S..dc.#/##.#.###/##p#q###/########", "p=person|id=Ann", "q=person|id=Bob", "d=door|when=errand (done)", "c=apple");
        Quest("Errand", "giver=01-00 Ann|wants=apple|ender=01-00 Ann");
        Walk("a quest that asks for what waits behind it", "finish the quest*Apple*can't get any", "apple*waits for*Errand", "Bob*Errand");

        New(); Room("01-00", 0, 0, "########/#Sa.dc.#/##.#.###/##p#q###/########", "a=apple", "p=person|id=Ann", "q=person|id=Bob", "d=door|when=errand (accepted)", "c=heart-piece");
        Quest("Errand", "giver=01-00 Ann|wants=apple|ender=01-00 Bob|item=flippers");
        Quest("Next", "giver=01-00 Bob|when=errand (done)|ender=self|need=errand (done)|item=bow");
        var both = Walk("two quests, one after the other");
        Say("  and their rewards are found", new[] { "flippers", "bow" }.All(g => both.Notes.Any(n => !n.Problem && n.Text.Contains(g))));

        New(); Room("01-00", 0, 0, "#####/#S.p#/#####", "p=person|id=Ann");
        Quest("Never", "giver=01-00 Ann|need=nothing sets this");
        Walk("a quest that waits for a signal that never comes", "finish the quest \"Never\"*signal");

        New(); Room("01-00", 0, 0, "#####/#S.a#/#####", "a=heart-piece");
        Walk("a plain room");

        New(); Room("01-00", 0, 0, "#####/#S#a#/#####", "a=heart-piece");
        Walk("a wall in the way", "heart-piece*nothing leads there");

        New(); Room("01-00", 0, 0, "#####/#...#/#####");
        Walk("no start", "There is no start yet");

        // edges
        New(); Room("01-00", 0, 0, "#####/#S.../#####"); Room("01-01", 5, 0, "#####/..a##/#####", "a=bow"); Room("01-02", 10, 0, "###/#.#/###");
        var p = Walk("rooms side by side", "can't get into room 01-02");
        Say("rooms counted", p.RoomsReached == 2 && p.RoomCount == 3);
        world.Closed.Add(WorldLayout.PairKey(world.Rooms[0], world.Rooms[1]));
        Walk("a closed edge", "can't get into room 01-01*Inside: the bow", "can't get into room 01-02");

        // climbing and the hat
        New(); Room("01-00", 0, 0, "#####/#a..#/##C##/##C##/#S.h#/#####", "a=heart-piece", "h=hat");
        Walk("the hat, then a climb");
        New(); Room("01-00", 0, 0, "#####/#h..#/##C##/##C##/#S..#/#####", "h=hat");
        Walk("the hat at the end of its own climb", "the hat*out of reach too");
        New(); Room("01-00", 0, 0, "###/#a#/" + string.Join("/", Enumerable.Repeat("#C#", 40)) + "/#S#/###", "a=stick");
        Walk("a climb that is longer than his stamina", "a stick*too far for his stamina");

        // things in the way
        New(); Room("01-00", 0, 0, "#######/#S.b#a#/#...G.#/#######", "a=bow", "b=mole-mitts");
        Walk("dirt, with the mitts in reach");
        New(); Room("01-00", 0, 0, "#######/#S..#a#/#...G.#/#######", "a=mole-mitts");
        Walk("dirt, with the mitts behind it", "he needs the mole mitts, and that is out of reach too");
        New(); Room("01-00", 0, 0, "#######/#S..#a#/#...G.#/#######", "a=bow");
        Walk("dirt, without any mitts", "the bow*he needs the mole mitts, and that isn't anywhere");

        // a wall to bomb, with an entrance in it
        New(); Room("01-00", 0, 0, "#####/#.X.#/#...#/#S.b#/#####", "b=chest:bombs"); Room("02-00", 50, 0, "#####/#.a.#/#...#/#####", "a=bow");
        Door("01-00", 2, 1, "02-00", 2, 2);
        Walk("a wall to bomb, and a chest with bombs that opens from below only", "bombs*nothing leads there", "02-00*he needs bombs");
        New(); Room("01-00", 0, 0, "#####/##X##/#.b.#/#S..#/#####", "b=chest:bombs"); Room("02-00", 50, 0, "#####/#.a.#/#...#/#####", "a=bow");
        Door("01-00", 2, 1, "02-00", 2, 2);
        Walk("a wall to bomb behind the chest with the bombs", "can't get into room 02-00: nothing leads there");
        New(); Room("01-00", 0, 0, "#######/##X##b#/#.....#/#S....#/#######", "b=chest:bombs"); Room("02-00", 50, 0, "#####/#.a.#/#...#/#####", "a=bow");
        Door("01-00", 2, 1, "02-00", 2, 2);
        Walk("a wall to bomb");

        // signals
        New(); Room("01-00", 0, 0, "#######/#Sb.da#/#######", "a=bow", "b=button|sets=x", "d=door|when=x");
        Walk("a button that opens a gate");
        New(); Room("01-00", 0, 0, "#######/#S..dab#/#######".Replace("dab#", "db#"), "b=button|sets=x", "d=door|when=x");
        Walk("a button behind its own gate", "the button*signal");
        New(); Room("01-00", 0, 0, "########/#h.Sb.d#/########", "h=hat", "b=switch|sets=x", "d=door|when=x"); Room("02-00", 50, 0, "###/#g#/###", "g=guide");
        Walk("a switch without a sword", "the switch*he needs", "can't get into room 02-00");
        New(); Room("01-00", 0, 0, "#######/#Sp.da#/#######", "a=bow", "p=person|id=Ann|sets=x|item=sword", "d=door|when=x");
        Walk("someone who opens a gate and stands in the way", "the bow*nothing leads there");
        New(); Room("01-00", 0, 0, "#######/#S..da#/#..p..#/#######", "a=bow", "p=person|id=Ann|scene=go", "d=door|when=x");
        Walk("a gate waits for a cutscene that doesn't turn it on", "the bow*it waits for a signal");

        // sword teachers, figurines and minigames
        New(); Room("01-00", 0, 0, "########/#Sw...d#/#...t#a#/########", "w=sword", "t=teacher|id=Ann|sets=x", "d=door|when=x", "a=bow");
        Walk("a gate that opens once Link has learned the spin attack");
        New(); Room("01-00", 0, 0, "########/#h.S.t#/#.....#/#######".Replace("########", "#######"), "h=hat", "t=teacher|id=Ann"); Room("02-00", 50, 0, "###/#g#/###", "g=guide");
        Walk("a teacher, but no sword", "Ann*he needs", "can't get into room 02-00");
        New(); Room("01-00", 0, 0, "#######/#Sw.t.#/#.....#/#######", "w=sword", "t=teacher|id=Ann|skill=dash-attack");
        Walk("a dash attack without boots", "Ann*he needs the Pegasus");
        world.Things.Last().Set["need"] = "none";
        Walk("a teacher who doesn't ask for them");
        New(); Room("01-00", 0, 0, "########/#hgSf.d#/#.p..#a#/########", "h=hat", "g=game|id=Bo|sets=x", "p=game-piece|piece=flag", "f=figurine", "d=door|when=x", "a=bow");
        Walk("a gate that opens once Link wins a game, and a figurine");
        world.Things.First(t => t.Name == "game-piece").Set["piece"] = "enemy"; Room("02-00", 50, 0, "###/#g#/###", "g=guide");
        Walk("a game with an enemy, but no weapon", "Bo*he needs", "the bow*he needs the sword", "can't get into room 02-00");

        // small keys
        New(); Room("01-00", 0, 0, "#########/#Sk.....#/##d###e##/##a###b##/#########", "k=small-key", "d=key-door", "e=key-door", "a=bow", "b=small-key");
        Walk("two locks, one key, and the second key behind one of them", "use up a small key on this gate");
        New(); Room("01-00", 0, 0, "#########/#Sk.....#/##d###e##/##a###b##/#########", "k=small-key", "d=key-door", "e=key-door", "a=bow", "b=bombs");
        Walk("a key too few", "small key, and there is none left");

        // one way
        New(); Room("01-00", 0, 0, "#####/#S.a#/#.v.#/###.#/#...#/#####".Replace("###.#", "#####"), "a=bow");
        Walk("a ledge into a pit", "get stuck in room 01-00, at column 3, row 5");
        New(); Room("01-00", 0, 0, "#####/#S.a#/#.v.#/###.#/#...#/#####", "a=bow");
        Walk("a ledge with a way back up");
        New(); Room("01-00", 0, 0, "#####/#S.a#/#####", "a=bow"); Room("02-00", 50, 0, "###/#.#/###"); Door("01-00", 2, 1, "02-00", 1, 1, false);
        Walk("an entrance of one way into a closed room", "get stuck in room 02-00");
        world.Things.Clear(); Room("03-00", 90, 0, "#####/#...#/#...#/#####"); Door("02-00", 1, 1, "01-00", 1, 1, false);
        Walk("a round trip of one-way entrances", "can't get into room 03-00");

        // water
        New(); Room("01-00", 0, 0, "#######/###~###/#.#W#.#/#..#..#/#a....#/#######", "a=bow");
        Walk("a start in water, and a hop out of it");
        New(); Room("01-00", 0, 0, "########/#S.~~.a#/########", "a=bow");
        Walk("a river, without flippers");
        string lake = new string('~', 70);
        New(); Room("01-00", 0, 0, new string('#', 76) + "/#S." + lake + ".a#/" + new string('#', 76), "a=bow");
        Walk("a lake too wide to swim without flippers", "the bow*he needs the flippers");
        world.Things.Add(new WorldLayout.PlacedThing { Room = "01-00", Name = "flippers", X = 2, Y = 1 });
        Walk("the same lake, with flippers");
        string wall = new string('#', 76), left = "#" + new string('#', 72) + "~~#";
        New(); Room("01-00", 0, 0, wall + "/#S." + lake + "~~#/" + left + "/#.a" + lake + "~~#/" + wall, "a=bow");
        Walk("a lake too wide even with flippers", "the bow*Chill*isn't anywhere");
        string sea = new string('~', 50);
        New(); Room("01-00", 0, 0, new string('#', 57) + "/#S.." + sea + "a.#/" + new string('#', 57), "a=bow");
        Walk("a lake a little too wide", "the bow*he needs the flippers");
        world.Things.Add(new WorldLayout.PlacedThing { Room = "01-00", Name = "breath-seed", X = 2, Y = 1 });
        Walk("the same lake, with a Breath Seed");
        New(); Room("01-00", 0, 0, "##########/#Sgoooo.a#/##########", "a=bow", "g=glider");
        Walk("a glide over holes");
        New(); Room("01-00", 0, 0, "####################/#Sgoooooooooooooo.a#/####################", "a=bow", "g=glider");
        Walk("holes too wide for a glide", "the bow*too far for his stamina");

        // tiny Link
        New(); Room("01-00", 0, 0, "#######/#S...s#/#.....#/#######", "s=shrink"); Room("20-00", 50, 0, "#####/#.a.#/#...#/#####", "a=bow"); Door("01-00", 1, 2, "20-00", 2, 2);
        Walk("a tiny house, and a stump");
        world.Things.RemoveAll(t => t.Name == "shrink");
        Walk("a tiny house without a stump", "can't get into room 20-00");

        // cutscenes, enemies, and rooms that were not touched
        New(); Room("01-00", 0, 0, "#####/#S.p#/#####", "p=spot|scene=trip"); Room("02-00", 50, 0, "#####/#.a.#/#####", "a=bow"); Door("02-00", 1, 1, "01-00", 1, 1);
        world.Doors.Clear(); Door("02-00", 1, 1, "01-00", 1, 1, false);
        var scene = new WorldLayout.Scene { Name = "trip", Room = "01-00" };
        scene.Steps.Add(new WorldLayout.Step { What = "warp", Set = WorldLayout.Settings.Read(new[] { "room=02-00", "x=3", "y=1" }) });
        world.Scenes.Add(scene);
        Walk("a cutscene that takes Link along once, past something he can miss", "get stuck in room 01-00*never gets the bow");
        scene.Set["again"] = "1";
        Walk("a cutscene that takes Link along each time");
        world.Doors.Clear();
        Walk("a cutscene that takes him where he can't leave", "get stuck in room 02-00");
        New(); Room("01-00", 0, 0, "#######/#h.Sda#/#######", "h=hat", "a=bow", "d=door|when=won"); facts["01-00"].Enemies = true; world.SetupOf("01-00")["beaten"] = "won";
        Walk("a gate that opens when the enemies are beaten");
        New(); Room("01-00", 0, 0, "###/#S#/###"); for (int i = 1; i < 4; i++) { Room("01-0" + i, i * 9, 0, "###/#.#/###"); facts["01-0" + i].Drawn = false; }
        p = Walk("rooms that were not touched are one note, and no problem");
        Say("and that note is there", p.Notes.Any(n => n.Text.Contains("3 rooms you haven't changed")));

        // Chill
        string shore = new string('#', 56), river = shore + "/#Sa" + new string('~', 50) + ".b#/" + shore;
        New(); Room("01-00", 0, 0, river, "a=rime-lily", "b=heart-piece");
        Walk("water too wide to swim, with Chill");
        New(); Room("01-00", 0, 0, river, "a=bow", "b=heart-piece");
        Walk("the same without it", "heart-piece");
        // drift stones
        New(); Room("01-00", 0, 0, "#######/#Sab..s/#######", "a=sword", "b=hush-bell", "s=drift-stone"); Room("02-00", 7, 0, "###/..#/###");
        Walk("a drift stone in the way, with Stop and a sword");
        New(); Room("01-00", 0, 0, "#######/#Sa...s/#######", "a=sword", "s=drift-stone"); Room("02-00", 7, 0, "###/..#/###");
        Walk("the same without Stop", "can't get into room 02-00*Stop*isn't anywhere", "drift stone*never gets Stop");
        New(); Room("01-00", 0, 0, "#########/#Sabc.d.#/#..s....#/#########", "a=sword", "b=hush-bell", "c=button|heavy=1|sets=x", "d=door|when=x", "s=drift-stone");
        facts["01-00"].Ground.Tiles[2 * 9 + 6].Solid = PlayGround.Wall;
        Walk("a heavy button that a drift stone holds down");

        // metal things
        New(); Room("01-00", 0, 0, "#########/#Sab.oo../#########", "a=lodestone", "b=metal|w=2"); Room("02-00", 9, 0, "###/..#/###");
        Walk("a slab as a bridge");
        New(); Room("01-00", 0, 0, "#########/#S.b.oo../#########", "b=metal|w=2"); Room("02-00", 9, 0, "###/..#/###");
        Walk("the same without the Magnet", "can't get into room 02-00*the Windcap or the Magnet", "something metal*never gets the Magnet");
        // Chests, items and walls that turn on a signal
        New(); Room("01-00", 0, 0, "#####/#.b.#/#...#/#.S.#/#####", "b=chest:rupee-5|sets=open"); Room("02-00", 50, 0, "######/#S.dc#/######", "d=door|when=open", "c=heart-piece"); Door("01-00", 1, 3, "02-00", 1, 1);
        Walk("a chest that opens a gate in another room");
        New(); Room("01-00", 0, 0, "######/#Sadc#/######", "a=rupee-5|sets=taken", "d=door|when=taken", "c=heart-piece");
        Walk("a gate that opens once Link took something");
        New(); Room("01-00", 0, 0, "######/#S.dc#/#.a###/######", "a=big-chest|item=rupee-50|sets=big", "d=door|when=big", "c=heart-piece");
        Walk("a gate behind a big chest that only opens from below", "big-chest*nothing leads there", "heart-piece*waits for a signal");
        New(); Room("01-00", 0, 0, "##X####/#S.ad.#/#######", "a=bombs", "d=door|when=bombed"); world.SetOpened("01-00", 2, 0, "bombed"); Room("02-00", 50, 0, "###/#c#/###", "c=heart-piece"); Door("01-00", 5, 1, "02-00", 1, 1);
        Walk("a bombed wall that opens a gate");
        New(); Room("01-00", 0, 0, "##X####/#S..d.#/#######", "d=door|when=bombed"); world.SetOpened("01-00", 2, 0, "bombed"); Room("02-00", 50, 0, "###/#c#/###", "c=heart-piece"); Door("01-00", 5, 1, "02-00", 1, 1);
        Walk("the same wall without any bombs", "get to the bombable wall*needs bombs", "02-00*needs bombs");
        New(); Room("01-00", 0, 0, "#########/#Sab.oo../#########", "a=lodestone", "b=metal"); Room("02-00", 9, 0, "###/..#/###");
        Walk("a slab that is too short", "can't get into room 02-00");
        New(); Room("01-00", 0, 0, "#########/#Sab.oo../#b#######", "a=lodestone", "b=metal"); Room("02-00", 9, 0, "###/..#/###");
        Walk("two short ones together");
        New(); Room("01-00", 0, 0, "#######/#Sabdc#/#######", "a=lodestone", "b=button|heavy=1|sets=x", "d=door|when=x", "c=heart-piece"); Room("02-00", 0, 3, "###/#m#/###", "m=metal|shape=block");
        Walk("a heavy button, with the block in another room", "heart-piece*a White Sword", "the button*a White Sword", "room 02-00*nothing leads there");
        New(); Room("01-00", 0, 0, "########/#Smab.d#/#....#c#/########", "a=lodestone", "m=metal|shape=block", "b=button|heavy=1|sets=x", "d=door|when=x", "c=heart-piece");
        Walk("a heavy button that a metal block holds down");
        New(); Room("01-00", 0, 0, "########/#Sab.dc#/########", "a=mirror", "b=button|heavy=1|sets=x", "d=door|when=x", "c=heart-piece");
        Walk("a heavy button that the copy of the Mirror stands on");
        New(); Room("01-00", 0, 0, "########/#Sab...#/#.....c#/########", "a=mirror", "b=block|links=2|sets=x", "c=heart-piece|when=x");
        Walk("a block for two Links, with the Mirror");
        New(); Room("01-00", 0, 0, "########/#Sab...#/#.....c#/########", "a=mirror", "b=block|links=3|sets=x", "c=heart-piece|when=x");
        Walk("and a block for three", "heart-piece*a White Sword", "the block*a White Sword");
        New(); Room("01-00", 0, 0, "#########/#Sa.ooc.#/#...ooo.#/#########", "a=lodestone", "c=metal|shape=chest|item=boomerang");
        Walk("a metal chest across a gap");
        New(); Room("01-00", 0, 0, "#########/#S..~~~~#/#...~~c~#/#########", "c=metal|shape=chest|item=boomerang");
        Walk("one in a lake without the Magnet", "the boomerang*the Magnet", "something metal*never gets the Magnet");
        New(); Room("01-00", 0, 0, "#########/#Sa.p.h.#/#########", "a=lodestone", "p=magnet-tiles|shape=block", "h=heart-piece");
        Walk("a drawn boulder that the Magnet lifts away");
        New(); Room("01-00", 0, 0, "#########/#S..p.h.#/#########", "p=magnet-tiles|shape=block", "h=heart-piece");
        Walk("the same without the Magnet", "heart-piece*the Magnet", "something for the Magnet*never gets the Magnet");
        New(); Room("01-00", 0, 0, "#########/#Sab.oo../#########", "a=lodestone", "b=magnet-tiles|w=2"); Room("02-00", 9, 0, "###/..#/###");
        Walk("a drawn bridge that is moved over a gap");
        New(); Room("01-00", 0, 0, "#########/#Sa.p.h.#/#########", "a=lodestone", "p=sign|magnet=1", "h=heart-piece");
        Walk("a magnetable sign in the way");
        New(); Room("01-00", 0, 0, "#########/#Sa.p.h.#/#########", "a=lodestone", "p=sign", "h=heart-piece");
        Walk("a plain sign in the way", "heart-piece*nothing leads there");
        New(); Room("01-00", 0, 0, "########/#S.ab.d#/#..t.#c#/########", "a=lodestone", "t=torch|magnet=1", "b=button|heavy=1|sets=x", "d=door|when=x", "c=heart-piece");
        Walk("a heavy button that a magnetable torch holds down");
        New(); Room("01-00", 0, 0, "#########/#Sa.ooh.#/#...ooo.#/#########", "a=lodestone", "h=small-key");
        Walk("a key that comes to the Magnet over a gap");
        New(); Room("01-00", 0, 0, "#########/#Sa.ooh.#/#...ooo.#/#########", "a=lodestone", "h=small-key|magnet=0");
        Walk("one that the Magnet leaves alone", "small key*the Windcap");

        // puzzle pieces
        New(); Room("01-00", 0, 0, "########/#S.l.da#/#...r..#/########", "a=bow", "l=lever|sets=x", "r=rule|in1=x|sets=y", "d=door|when=y");
        facts["01-00"].Ground.Tiles[2 * 8 + 5].Solid = PlayGround.Wall; facts["01-00"].Ground.Tiles[2 * 8 + 6].Solid = PlayGround.Wall;
        Walk("a lever, and a rule that passes it on to a gate");
        world.Things.First(t => t.Name == "rule").Set["in2"] = "z";
        Walk("a rule that waits for something else too", "the bow*signal");
        New(); Room("01-00", 0, 0, "#########/#Soooooa#/#########", "a=bow");
        Walk("holes in the way", "the bow*he needs the Windcap");
        world.Things.Add(new WorldLayout.PlacedThing { Room = "01-00", X = 2, Y = 1, Name = "platform", Set = WorldLayout.Settings.Read(new[] { "path=6,1", "w=1", "h=1" }) });
        Walk("a platform over the holes");
        world.Things.Last().Set["when"] = "never";
        Walk("a platform that never moves", "the bow*he needs the Windcap");
        New(); Room("01-00", 0, 0, "#########/#S.ooo.a#/#########", "a=bow");
        world.Things.Add(new WorldLayout.PlacedThing { Room = "01-00", X = 2, Y = 1, Name = "minecart", Set = WorldLayout.Settings.Read(new[] { "path=5,1" }) });
        Walk("a minecart over the holes");
        New(); Room("01-00", 0, 0, "########/#Sbt.da#/########", "a=bow", "b=button|sets=x|heavy=1|hold=1", "t=torch|sets=y", "d=door|when=x");
        Walk("a heavy button without anything heavy, and a torch without a lantern", "button*White Sword", "torch*lantern", "the bow");

        // jumping off edges, and with the glider up onto low ones
        New(); Room("01-00", 0, 0, "#####/#S..#/#CCC#/#CCC#/#.a.#/#####", "a=heart-piece");
        Walk("off a climbable wall without the hat");
        New(); Room("01-00", 0, 0, "#####/#.a.#/#vvv#/#vvv#/#S..#/#...#/#####", "a=bow");
        Walk("up 2 tiles without the glider", "the bow*he needs the Windcap");
        world.Things.Add(new WorldLayout.PlacedThing { Room = "01-00", X = 2, Y = 4, Name = "glider", Set = WorldLayout.Settings.Read(new string[0]) });
        Walk("up 2 tiles with the glider");
        New(); Room("01-00", 0, 0, "#####/#.a.#/#vvv#/#vvv#/#vvv#/#Sg.#/#...#/#####", "a=bow", "g=glider");
        Walk("3 tiles are too high", "the bow");
        New(); Room("01-00", 0, 0, "#####/#.a.#/#vvv#/#~~~#/#~~~#/#Sg.#/#...#/#####", "a=bow", "g=glider");
        Walk("no jump out of water", "the bow");
        New(); Room("01-00", 0, 0, "#######/#....a#/#S.vvv#/#...~~#/#######".Replace("vvv", ">~~"), "a=bow");
        Walk("into water, and back to the shore when he is tired");
        New(); Room("01-00", 0, 0, "#######/#a.S..#/#######/#vvvvv#/#.....#/#######".Replace("#######/#vvvvv#", "#vvvvv#"), "a=bow");
        Walk("down where there is no way back up", "can get stuck*the bow");
        New(); Room("01-00", 0, 0, "#####/#S..#/#vvv#/#vvv#/#vvv#/#vvv#/#vvv#/#vvv#/#vvv#/#vvv#/#vvv#/#.a.#/#####", "a=heart-piece");
        foreach (var y in Enumerable.Range(2, 9)) for (int x = 1; x < 4; x++) facts["01-00"].Ground.Tiles[y * 5 + x].Does = PlayGround.Does.Nothing;
        Walk("a fall that kills him", "heart-piece*he needs the Windcap");

        // gliding against a wall that he climbs
        string gap = "/#ooo#/#ooo#/#ooo#/#ooo#", cliff = "/#CCC#/#CCC#/#CCC#";
        New(); Room("01-00", 0, 0, "#####/#.a.#" + cliff + gap + "/#S..#/#g.h#/#...#/#####", "a=bow", "g=glider", "h=hat");
        Walk("over holes and up the wall behind them");
        New(); Room("01-00", 0, 0, "#####/#ha.#" + cliff + gap + "/#S..#/#g..#/#...#/#####", "a=bow", "g=glider", "h=hat");
        Walk("the same with the hat on top", "the bow", "the hat");
        New(); Room("01-00", 0, 0, "#####/#.a.#" + cliff + cliff + cliff + cliff + gap + gap + "/#S..#/#g.h#/#...#/#####", "a=bow", "g=glider", "h=hat");
        Walk("a long glide leaves too little stamina for a high wall", "the bow*stamina");

        // dungeons
        New(); Room("01-00", 0, 0, "#########/#Sk.....#/##d###b##/##a###c##/#########", "k=big-key", "d=boss-door", "a=bow", "b=wood");
        Walk("a boss door and its big key");
        world.Things.RemoveAll(t => t.Name == "big-key");
        Walk("a boss door without a key", "the bow*he needs the big key, and that isn't anywhere in this dungeon");
        New(); Room("01-00", 0, 0, "######/#Skda#/######", "k=big-key", "d=boss-door", "a=bow"); facts["01-00"].KeyRing = 1000;
        Room("01-01", 6, 0, "#####/#Sb.#/#####".Replace("S", "."), "b=boss-door"); facts["01-01"].KeyRing = 1001; Room("01-02", 20, 0, "###/#c#/###", "c=flippers"); Door("01-00", 1, 1, "01-01", 1, 1); Door("01-01", 3, 1, "01-02", 1, 1);
        Walk("the big key of another dungeon", "can't get into room 01-02*the big key, and that isn't anywhere");
        New(); Room("01-00", 0, 0, "###########/#S.wd..b.a#/###########", "w=sword", "d=door|when=calm", "b=boss|sets=won|calm=calm|item=heart-container", "a=bow");
        Walk("a boss behind a gate that shuts during the fight");
        New(); Room("01-00", 0, 0, "########/#h.S.b.#/########", "h=hat", "b=boss|sets=won"); Room("02-00", 50, 0, "###/#g#/###", "g=guide");
        Walk("a boss without a weapon", "boss*he needs", "can't get into room 02-00");

        // kinstones and wind crests
        New(); Room("01-00", 0, 0, "########/#Sk.pda#/########".Replace("p", "."), "a=bow", "k=kinstone|piece=gold-1", "d=door|when=open");
        world.Things.Add(new WorldLayout.PlacedThing { Room = "01-00", X = 3, Y = 0, Name = "person", Set = WorldLayout.Settings.Read(new[] { "id=Ann", "fuse=gold-1", "fused=open" }) });
        p = Walk("a fusion that opens a gate");
        Say("and the kinstones are counted", p.Notes.Any(n => !n.Problem && n.Text.Contains("1 of the 1 kinstone.")));
        world.Things.RemoveAll(t => t.Name == "kinstone");
        Walk("the same without the piece", "a fusion with*", "the bow*");
        New(); Room("01-00", 0, 0, "########/#Sk.kda#/########", "a=bow", "k=kinstone", "d=door|when=open");
        world.Things.Add(new WorldLayout.PlacedThing { Room = "01-00", X = 3, Y = 0, Name = "person", Set = WorldLayout.Settings.Read(new[] { "id=Bob", "need=2", "sets=open" }) });
        Walk("someone who waits for two kinstones");
        world.Things.Last().Set["need"] = "3";
        Walk("someone who waits for one too many", "takes 3 kinstones, and he finds only 2", "the bow*");
        New(); Room("01-00", 0, 0, "#c#p####/#Sd.ex.#/########", "c=crest|sets=x", "p=person|id=Ann|item=ocarina|sets=y", "d=door|when=x", "e=door|when=y"); Room("02-00", 50, 0, "#####/#...#/#####");
        Door("01-00", 6, 1, "02-00", 1, 1, false);
        Walk("a way out by wind crest");
        world.Things.First(t => t.Name == "person").Set["item"] = "";
        Walk("the same without the ocarina", "get stuck in room 02-00", "wind crest*never gets the ocarina");

        // items of our own and cooking
        New(); Room("01-00", 0, 0, "##########/#S.a.k.d.#/##########", "a=apple", "k=cook-pot|when=lit", "d=door|when=ate"); Room("01-01", 20, 0, "###/#b#/###", "b=button|sets=lit"); Door("01-00", 2, 1, "01-01", 1, 1);
        Room("02-00", 40, 0, "###/#f#/###", "f=heart-piece"); Door("01-00", 8, 1, "02-00", 1, 1);
        world.Items.Add(new WorldLayout.Item { Key = "bag-7", Set = WorldLayout.Settings.Read(new[] { "name=Pie", "hearts=8", "sets=ate" }) });
        world.Recipes.Add(WorldLayout.Settings.Read(new[] { "a=food", "makes=bag-7" }));
        Walk("a gate that opens once Link ate what he cooked");
        world.Recipes[0]["b"] = "material";
        Walk("the same without a material", "*");
        world.Items.Add(new WorldLayout.Item { Key = "bag-8", Set = WorldLayout.Settings.Read(new[] { "name=Nut", "from=octorok" }) });
        world.Things.Add(new WorldLayout.PlacedThing { Room = "01-00", X = 1, Y = 1, Name = "octorok" });
        Walk("a material from an enemy, in a room without enemies", "*");
        facts["01-00"].Enemies = true;
        Walk("and with enemies");
        Say("items and recipes are saved", WorldLayout.Parse(world.ToString()).ToString() == world.ToString() && world.ItemCalled("bag-7") == "Pie" && world.IsFood("bag-7") && !world.IsFood("bag-8"));
        Say("names of items and signals follow", world.FreeItem() == "bag-9" && world.UsesOf("bag-7").Count() == 1);

        // day and night
        New(); Room("01-00", 0, 0, "########/#Sd.ae.#/########", "d=door|when=Night", "e=door|when=x", "a=button|sets=x|there=night");
        Walk("a gate that opens at night, and a button that is only there then");
        world.Time["minutes"] = "0";
        Walk("the same without a night", "*");
        Say("the note about a world without a night", world.Check(r => r.Id).Any(n => n.Key.Contains("no day and night")));
        world.Time["minutes"] = "24"; world.Time["start"] = "21:30";
        var again = WorldLayout.Parse(world.ToString());
        Say("the time is saved", again.DayMinutes == 24 && again.DayStart == 21 * 60 + 30 && again.ToString() == world.ToString() && new WorldLayout().DayMinutes == 24 && new WorldLayout().ToString() == "romods-world|1\n");
        Say("the light of the day", DayLight.Levels(12 * 60)[0] == 32 && DayLight.Levels(0)[0] == 11 && DayLight.Levels(19 * 60)[2] == 20 && DayLight.Power(12 * 60, true) == 0 && DayLight.Power(23 * 60, true) == 12);

        Console.WriteLine(ok ? "All good." : "Something is wrong.");
        return ok ? 0 : 1;
    }
}
