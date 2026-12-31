// Makes, thins and restores backups of a made-up project. Run from the folder of the build:  BackupTest.exe <empty folder>. Works on Windows and mono.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using MinishMaker.Core;

static class BackupTest
{
    static bool ok = true;
    static string dir;
    static void Say(string what, bool good) { ok &= good; Console.WriteLine((good ? "ok   " : "FAIL ") + what); }
    static void Write(string name, string text) { var p = Path.Combine(dir, name); Directory.CreateDirectory(Path.GetDirectoryName(p)); File.WriteAllText(p, text); }
    static string Text(string name) { var p = Path.Combine(dir, name); return File.Exists(p) ? File.ReadAllText(p) : null; }
    static Dictionary<string, byte[]> Now(params string[] unsaved)
    {
        return Backups.Collect(dir, unsaved.Select(u => new KeyValuePair<string, byte[]>(u.Split('=')[0], Encoding.UTF8.GetBytes(u.Split('=')[1]))));
    }

    static int Main(string[] args)
    {
        dir = Path.GetFullPath(args[0]);
        Write("baserom.gba", "the ROM"); Write("test.gba", "a build"); Write("sketch.png", "a picture"); Write("Play/Room.gba", "a game");
        Write("test.mmproj", "names"); Write("Main.event", "main"); Write("World.txt", "world 1"); Write("Stamps.txt", "stamps"); Write("AutoEdges.txt", "lessons");
        Write("Areas/Area 03/Room 06/bg1DataDat.bin", "room 1");
        var t = new DateTime(2026, 12, 30, 9, 0, 0);

        Say("the first backup", Backups.Make(dir, Now(), t));
        var first = Backups.List(dir)[0];
        var names = Backups.Read(first.Path).Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray();
        Say("it holds the user's work only: " + string.Join(", ", names), names.SequenceEqual(new[] { "Areas/Area 03/Room 06/bg1DataDat.bin", "AutoEdges.txt", "Main.event", "Stamps.txt", "World.txt", "test.mmproj" }));
        Say("no second one without a change", !Backups.Make(dir, Now(), t.AddMinutes(5)));
        var stamp = Backups.StampOf(dir);
        Say("the stamp stays without a change", stamp == Backups.StampOf(dir));

        // Not saved yet: it is in the backup, and the project stays as it is.
        Say("a change that isn't saved", Backups.Make(dir, Now("World.txt=world 2", "Areas/Area 03/Room 07/bg1DataDat.bin=new room"), t.AddMinutes(10)));
        var second = Backups.List(dir)[0];
        Say("is in the backup", Encoding.UTF8.GetString(Backups.Read(second.Path)["World.txt"]) == "world 2" && Text("World.txt") == "world 1" && Text("Areas/Area 03/Room 07/bg1DataDat.bin") == null);

        Backups.Restore(dir, second.Path, Now());
        Say("going to it brings that back", Text("World.txt") == "world 2" && Text("Areas/Area 03/Room 07/bg1DataDat.bin") == "new room");
        Write("Areas/Area 03/Room 06/bg1DataDat.bin", "room 3");
        File.Delete(Path.Combine(dir, "Stamps.txt"));
        Say("the stamp sees a change", stamp != Backups.StampOf(dir));
        Backups.Make(dir, Now(), t.AddMinutes(15));
        Backups.Restore(dir, first.Path, Now());
        Say("going back to the first one", Text("World.txt") == "world 1" && Text("Areas/Area 03/Room 06/bg1DataDat.bin") == "room 1" && Text("Stamps.txt") == "stamps");
        Say("takes away what did not exist then", Text("Areas/Area 03/Room 07/bg1DataDat.bin") == null);
        Say("and leaves everything else", Text("baserom.gba") == "the ROM" && Text("sketch.png") == "a picture" && Text("Play/Room.gba") == "a game" && Text("test.gba") == "a build" && Backups.List(dir).Count == 3);
        Backups.Restore(dir, Backups.List(dir)[0].Path, Now());
        Say("and forward again", Text("Areas/Area 03/Room 06/bg1DataDat.bin") == "room 3" && Text("Stamps.txt") == null);

        // A zip from elsewhere can't write outside the project, and a damaged one changes nothing.
        var bad = Path.Combine(dir, "bad.zip");
        using (var z = ZipFile.Open(bad, ZipArchiveMode.Create)) { using (var w = new StreamWriter(z.CreateEntry("World.txt").Open())) w.Write("bad"); using (var w = new StreamWriter(z.CreateEntry("Areas/../../outside.txt").Open())) w.Write("bad"); }
        bool refused = false;
        try { Backups.Restore(dir, bad, Now()); } catch (InvalidDataException) { refused = true; }
        Say("a zip with a place outside the project is refused", refused && Text("World.txt") != "bad");
        File.WriteAllText(bad, "not a zip");
        refused = false;
        try { Backups.Restore(dir, bad, Now()); } catch (InvalidDataException) { refused = true; }
        Say("so is a damaged one", refused && Text("World.txt") != "bad");

        // Three days of work, one backup every 15 minutes.
        for (int i = 1; i <= 288; i++) { Write("World.txt", "later " + i); Backups.Make(dir, Now(), t.AddDays(1).AddMinutes(15 * i)); }
        var left = Backups.List(dir);
        var last = left[0].Made;
        Say(left.Count + " are left of 291", left.Count > 40 && left.Count < 90);
        Say("the newest 24 are all there", Enumerable.Range(0, 24).All(i => left[i].Made == last.AddMinutes(-15 * i)));
        Say("one for each hour of two days", Enumerable.Range(0, 47).All(h => left.Any(b => b.Made.Date.AddHours(b.Made.Hour) == last.Date.AddHours(last.Hour - h))));
        Say("and one for each day", left.Select(b => b.Made.Date).Distinct().Count() == 5);
        Say("no half backups", Directory.GetFiles(Path.Combine(dir, Backups.FolderName)).All(f => f.EndsWith(".zip")));
        Console.WriteLine(ok ? "All good." : "Something is wrong.");
        return ok ? 0 : 1;
    }
}
