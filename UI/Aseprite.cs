using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Registry = Microsoft.Win32.Registry;
using MinishMaker.Core;

namespace MinishMaker.UI
{
    /// <summary>
    /// "Aseprite" on the Sprites tab: puts a sheet or one picture into the project's Aseprite folder, opens it there, and takes the drawing back each time
    /// it is saved. A layered file with the same name next to the PNG works too; Aseprite itself makes a PNG of it.
    /// </summary>
    partial class MainWindow
    {
        /// <summary>A picture that was opened in Aseprite, with what has to be as it was then to read it right.</summary>
        class AsepriteFile
        {
            public string Png;
            public SpriteSheet Sheet;
            public Sprite Picked;
            public byte[] Game;
            public int Outfit, Colors;       // the outfit, and which colors of the figure it was saved in
            public Color[,] Last;            // the picture that the world has taken already
            public readonly Dictionary<string, string> Known = new Dictionary<string, string>(), Seen = new Dictionary<string, string>(); // stamps of its files
            public Process Flatten;          // Aseprite making a PNG of the layered file
            public string Flat;
            public int Tries;
            public IEnumerable<string> Layered { get { return new[] { ".aseprite", ".ase" }.Select(e => Path.ChangeExtension(Png, e)); } }
        }

        readonly List<AsepriteFile> asepriteFiles = new List<AsepriteFile>();
        readonly Timer asepriteTimer = new Timer { Interval = 600 };
        bool asepriteSetUp;

        /// <summary>Another project has other pictures.</summary>
        void ForgetAseprite()
        {
            asepriteTimer.Stop();
            asepriteFiles.Clear();
        }

        internal string AsepriteFolder { get { return Path.Combine(Project.Instance.projectPath, "Aseprite"); } }

        internal void OpenInAseprite(SpriteSheet sheet, Sprite picked, bool one, byte[] game)
        {
            var program = Aseprite.Find() ?? AskAseprite();
            if (program == null) { Tell("Not opened, because Aseprite was not picked."); return; }
            TakeFromAseprite(); // what was saved a moment ago is not in the world yet

            var figure = sheet.Figure;
            int colors = figure == null ? 0 : figure.Picked;
            var name = (one ? picked.Key : sheet.Key + (figure != null && sheet.Key != figure.Key ? "-move" : "")) + (Outfits.Shown == 0 ? "" : "-outfit-" + Outfits.Shown) + (colors == 0 ? "" : "-colors-" + (colors + 1));
            foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '-');
            var file = new AsepriteFile { Png = Path.Combine(AsepriteFolder, name + ".png"), Sheet = sheet, Picked = one ? picked : null, Game = game, Outfit = Outfits.Shown, Colors = colors };
            Directory.CreateDirectory(AsepriteFolder);

            var words = "";
            var open = file.Png;
            using (var now = one ? Sprites.Picture(picked, Sprites.Pixels(picked, World, game), World, game) : Sprites.Picture(sheet, World, game))
            {
                file.Last = Dots(now);
                bool followed = asepriteFiles.Any(f => f.Png == file.Png);
                if (File.Exists(file.Png) && !followed && !Same(ReadDots(file.Png), file.Last))
                {
                    // It may have been saved while MinishMaker was closed, so it is kept.
                    var old = Path.Combine(AsepriteFolder, name + " before " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss") + ".png");
                    File.Move(file.Png, old);
                    words = " The file from last time looked different and is now \"" + Path.GetFileName(old) + "\".";
                }
                now.Save(file.Png, System.Drawing.Imaging.ImageFormat.Png);
                var layered = file.Layered.Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
                if (layered != null)
                {
                    bool same = false;
                    var flat = FlatName();
                    try
                    {
                        Cursor = Cursors.WaitCursor;
                        using (var p = Aseprite.Flatten(program, layered, flat))
                            if (p.WaitForExit(15000)) same = File.Exists(flat) && Same(ReadDots(flat), file.Last);
                            else p.Kill();
                    }
                    finally { Cursor = Cursors.Default; Delete(flat); }
                    if (same) open = layered;
                    else words += " Your file with layers, \"" + Path.GetFileName(layered) + "\", looks different from what MinishMaker has, so the PNG was opened.";
                }
            }
            foreach (var path in new[] { file.Png }.Concat(file.Layered)) file.Known[path] = StampOfFile(path);
            asepriteFiles.RemoveAll(f => f.Png == file.Png);
            asepriteFiles.Add(file);
            if (!asepriteSetUp) { asepriteSetUp = true; asepriteTimer.Tick += (s, e) => TakeFromAseprite(); }
            asepriteTimer.Start();
            using (Process.Start(new ProcessStartInfo(program, "\"" + open + "\"") { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(program) })) { }
            Tell("Opened \"" + (one ? picked.Name : sheet.Name) + "\" in Aseprite. Each time you save it there, it changes here too." + words);
        }

        internal string AskAseprite()
        {
            using (var pick = new OpenFileDialog { Filter = "Programs|*.exe|All files|*.*", Title = "Where is Aseprite? Pick Aseprite.exe" })
            {
                var now = Aseprite.Find();
                if (now != null) { pick.InitialDirectory = Path.GetDirectoryName(now); pick.FileName = Path.GetFileName(now); }
                if (pick.ShowDialog(this) != DialogResult.OK) return null;
                Theme.Keep("aseprite", pick.FileName);
                Tell("Sprites open in " + Path.GetFileNameWithoutExtension(pick.FileName) + " now.");
                return pick.FileName;
            }
        }

        // ---- taking the drawing back

        static string StampOfFile(string path)
        {
            var f = new FileInfo(path);
            return f.Exists && f.Length > 0 ? f.LastWriteTimeUtc.Ticks + "," + f.Length : "";
        }

        static string FlatName() { return Path.Combine(Path.GetTempPath(), "minishmaker-" + Guid.NewGuid().ToString("N") + ".png"); }

        static void Delete(string path)
        {
            try { File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        static Color[,] Dots(Bitmap b)
        {
            var px = Sprites.Read(b);
            var dots = new Color[b.Width, b.Height];
            for (int i = 0; i < px.Length; i++) { var c = Color.FromArgb(px[i]); dots[i % b.Width, i / b.Width] = c.A < 128 ? Color.Empty : Color.FromArgb(c.R, c.G, c.B); }
            return dots;
        }

        /// <summary>Reads it at once, so that the file isn't kept from Aseprite.</summary>
        static Bitmap ReadPicture(string path)
        {
            using (var s = new MemoryStream(File.ReadAllBytes(path)))
            using (var b = new Bitmap(s)) return new Bitmap(b);
        }

        static Color[,] ReadDots(string path)
        {
            try { using (var b = ReadPicture(path)) return Dots(b); }
            catch (ArgumentException) { return null; } // not a picture
        }

        static bool Same(Color[,] a, Color[,] b) { return a != null && SameSize(a, b) && Same(a, b, 0, 0, a.GetLength(0), a.GetLength(1)); }
        static bool SameSize(Color[,] a, Color[,] b) { return a.GetLength(0) == b.GetLength(0) && a.GetLength(1) == b.GetLength(1); }

        static bool Same(Color[,] a, Color[,] b, int left, int top, int w, int h)
        {
            for (int y = top; y < top + h; y++)
                for (int x = left; x < left + w; x++)
                    if (a[x, y] != b[x, y]) return false;
            return true;
        }

        /// <summary>True while something else goes on that a changed picture would disturb.</summary>
        bool AsepriteWaits
        {
            get { return currentRoom == null || World == null || spritePanel.Drawing || spriteWindow != null && spriteWindow.Panel.Drawing || Application.OpenForms.Cast<Form>().Any(f => f.Modal); }
        }

        void TakeFromAseprite()
        {
            if (asepriteFiles.Count == 0 || AsepriteWaits) return;
            foreach (var f in asepriteFiles.ToList())
            {
                try { CheckAseprite(f); }
                catch (Exception e)
                {
                    // It is still being written, or an antivirus program reads it.
                    if ((e is IOException || e is UnauthorizedAccessException || e is ArgumentException) && f.Tries++ < 10) continue;
                    CrashReport.Write(e);
                    f.Tries = 0;
                    Settle(f);
                    Tell("\"" + Path.GetFileName(f.Png) + "\" from Aseprite was not taken. " + e.Message);
                }
            }
        }

        static void Settle(AsepriteFile f) { foreach (var path in f.Known.Keys.ToList()) f.Known[path] = StampOfFile(path); }

        void CheckAseprite(AsepriteFile f)
        {
            if (f.Flatten != null)
            {
                if (!f.Flatten.HasExited) return;
                f.Flatten.Dispose();
                f.Flatten = null;
                try
                {
                    if (File.Exists(f.Flat)) using (var b = ReadPicture(f.Flat)) TakeAseprite(f, b);
                    else Tell("Aseprite made no PNG of the file with layers. Save it as \"" + Path.GetFileName(f.Png) + "\" and it is taken.");
                }
                finally { Delete(f.Flat); }
                return;
            }
            foreach (var path in f.Known.Keys.ToList())
            {
                var stamp = StampOfFile(path);
                string seen;
                if (stamp == "" || stamp == f.Known[path]) continue;
                if (!f.Seen.TryGetValue(path, out seen) || seen != stamp) { f.Seen[path] = stamp; continue; } // wait until it stays the same
                if (path == f.Png) { using (var b = ReadPicture(path)) { f.Known[path] = stamp; f.Tries = 0; TakeAseprite(f, b); } }
                else
                {
                    f.Known[path] = stamp;
                    var program = Aseprite.Find();
                    if (program == null) continue;
                    f.Flat = FlatName();
                    f.Flatten = Aseprite.Flatten(program, path, f.Flat);
                }
                return;
            }
        }

        void TakeAseprite(AsepriteFile f, Bitmap b)
        {
            var dots = Dots(b);
            var last = f.Last;
            // Only what was drawn in Aseprite since the last time, so that it doesn't take back what was done here meanwhile.
            Func<Sprite, bool> only = s => !SameSize(dots, last) || !Same(dots, last, f.Picked == null ? s.X : 0, f.Picked == null ? s.Y : 0, s.W, s.H);
            int outfit = Outfits.Shown, colors = f.Sheet.Figure == null ? 0 : f.Sheet.Figure.Picked;
            if (f.Outfit != 0 && Outfits.Find(World, f.Outfit) == null) { Tell("The outfit that you drew in Aseprite is not there any more, so nothing was taken."); return; }
            string said;
            try
            {
                Outfits.Shown = f.Outfit;
                if (f.Sheet.Figure != null) f.Sheet.Figure.Picked = f.Colors;
                said = spritePanel.Take(b, f.Sheet, f.Picked, f.Game, only);
                f.Last = dots;
            }
            finally
            {
                Outfits.Shown = outfit;
                if (f.Sheet.Figure != null) f.Sheet.Figure.Picked = colors;
            }
            ShowSprites();
            Tell("From Aseprite: " + said);
        }
    }

    /// <summary>Where Aseprite is, and what it does without its window.</summary>
    static class Aseprite
    {
        /// <summary>The program that was picked, or the one that opens .aseprite files, or the one from its installer or from Steam.</summary>
        public static string Find()
        {
            var picked = Theme.Setting("aseprite");
            if (File.Exists(picked)) return picked;
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return null;
            var opens = MainWindow.OpensFiles(".aseprite");
            if (opens != null && !Path.GetFileNameWithoutExtension(opens).Equals("aseprite", StringComparison.OrdinalIgnoreCase)) opens = null; // such as a viewer
            var usual = new[] { Environment.GetEnvironmentVariable("ProgramW6432"), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) }
                .Where(f => !string.IsNullOrEmpty(f)).ToList();
            var steam = new[] { Read(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath"), Read(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath") }
                .Concat(usual.Select(f => Path.Combine(f, "Steam"))).Where(f => !string.IsNullOrEmpty(f));
            return new[] { opens }.Concat(usual.Select(f => Path.Combine(f, "Aseprite", "Aseprite.exe"))).Concat(steam.SelectMany(InSteam)).FirstOrDefault(File.Exists);
        }

        static string Read(string key, string name)
        {
            try { return Registry.GetValue(key, name, null) as string; }
            catch (System.Security.SecurityException) { return null; }
            catch (IOException) { return null; }
        }

        /// <summary>Where it can be in Steam's folders. Steam keeps a list of those on other drives.</summary>
        public static IEnumerable<string> InSteam(string steam)
        {
            var folders = new List<string> { steam };
            try
            {
                var list = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
                if (File.Exists(list))
                    folders.AddRange(Regex.Matches(File.ReadAllText(list), "\"(?:path|\\d+)\"[ \\t]+\"([^\"]+)\"").Cast<Match>().Select(m => m.Groups[1].Value.Replace(@"\\", @"\")).Where(p => p.IndexOfAny(Path.GetInvalidPathChars()) < 0));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return folders.Select(f => Path.Combine(f, "steamapps", "common", "Aseprite", "Aseprite.exe"));
        }

        /// <summary>Lets Aseprite make a PNG of a file with layers, without opening its window.</summary>
        public static Process Flatten(string program, string file, string png)
        {
            return Process.Start(new ProcessStartInfo(program, "-b \"" + file + "\" --save-as \"" + png + "\"") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(program) });
        }
    }
}
