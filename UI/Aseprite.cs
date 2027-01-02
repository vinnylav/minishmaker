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
    /// "Aseprite" on the Sprites tab: puts a sheet or one picture into the project's Aseprite folder as an .aseprite file, opens it there, and takes the
    /// drawing back each time it is saved. Layers stay in that file, and it is opened again the next time. files.txt in the folder keeps
    /// NAME|what was taken last|a file somewhere else that is used for it.
    /// </summary>
    partial class MainWindow
    {
        /// <summary>A picture that was opened in Aseprite, with what has to be as it was then to read it right.</summary>
        class AsepriteFile
        {
            public string Name, Path;
            public SpriteSheet Sheet;
            public Sprite Picked;
            public byte[] Game;
            public int Outfit, Colors;       // the outfit, and which colors of the figure it was saved in
            public Color[,] Last;            // the picture that the world has taken already
            public DateTime Since;
            public readonly Dictionary<string, string> Known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), Seen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); // stamps of its files
            public Process Flatten;          // Aseprite putting the layers together
            public string Flat, From;
            public int Tries;
            public int W { get { return Picked == null ? Sheet.W : Picked.W; } }
            public int H { get { return Picked == null ? Sheet.H : Picked.H; } }
        }

        readonly List<AsepriteFile> asepriteFiles = new List<AsepriteFile>(); // the one opened last is the last
        readonly Timer asepriteTimer = new Timer { Interval = 600 };
        bool asepriteSetUp;
        Func<string, DialogResult> askLayers; // for tests

        /// <summary>Another project has other pictures.</summary>
        void ForgetAseprite()
        {
            asepriteTimer.Stop();
            asepriteFiles.Clear();
        }

        internal string AsepriteFolder { get { return Path.Combine(Project.Instance.projectPath, "Aseprite"); } }

        AsepriteFile NewAsepriteFile(SpriteSheet sheet, Sprite picked, bool one, byte[] game)
        {
            var figure = sheet.Figure;
            int colors = figure == null ? 0 : figure.Picked;
            var name = (one ? picked.Key : sheet.Key + (figure != null && sheet.Key != figure.Key ? "-move" : "")) + (Outfits.Shown == 0 ? "" : "-outfit-" + Outfits.Shown) + (colors == 0 ? "" : "-colors-" + (colors + 1));
            foreach (var c in Path.GetInvalidFileNameChars().Concat("|")) name = name.Replace(c, '-');
            var f = new AsepriteFile { Name = name, Sheet = sheet, Picked = one ? picked : null, Game = game, Outfit = Outfits.Shown, Colors = colors };
            var own = Note(name)[1];
            f.Path = own != "" && File.Exists(own) ? own : new[] { ".aseprite", ".ase" }.Select(e => Path.Combine(AsepriteFolder, name + e)).FirstOrDefault(File.Exists) ?? Path.Combine(AsepriteFolder, name + ".aseprite");
            return f;
        }

        internal void OpenInAseprite(SpriteSheet sheet, Sprite picked, bool one, byte[] game)
        {
            var program = Aseprite.Find() ?? AskAseprite();
            if (program == null) { Tell("Not opened, because Aseprite was not picked."); return; }
            TakeFromAseprite(); // what was saved a moment ago is not in the world yet
            Directory.CreateDirectory(AsepriteFolder);
            var f = NewAsepriteFile(sheet, picked, one, game);
            var title = one ? picked.Name : sheet.Name;
            var words = "";
            bool take = false;
            Bitmap seen = null;
            try
            {
                if (File.Exists(f.Path))
                {
                    int layers;
                    seen = ReadLayers(program, f.Path, out layers);
                    if (seen == null || !Fits(f, seen) || spritePanel.Changes(seen, sheet, f.Picked, game) > 0)
                    {
                        // The two are different. In a file made here, without layers and with nothing new in it, there is nothing to lose.
                        var usual = Path.Combine(AsepriteFolder, f.Name + ".aseprite");
                        bool ours = string.Equals(f.Path, usual, StringComparison.OrdinalIgnoreCase) && Note(f.Name)[0] == HashOf(f.Path);
                        if (seen == null || !Fits(f, seen) || layers > 1 || !ours)
                        {
                            var answer = seen == null || !Fits(f, seen) ? DialogResult.No : AskLayers(title, Path.GetFileName(f.Path), layers);
                            if (answer == DialogResult.Cancel) { Tell("Not opened."); return; }
                            take = answer == DialogResult.Yes;
                            if (!take)
                            {
                                f.Path = usual; // a file under another name stays as it is
                                if (File.Exists(usual))
                                {
                                    var old = Path.Combine(AsepriteFolder, f.Name + " before " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss") + ".aseprite");
                                    File.Move(usual, old);
                                    words = " The file from before is \"" + Path.GetFileName(old) + "\" now.";
                                }
                            }
                        }
                        if (!take) { if (seen != null) seen.Dispose(); seen = null; }
                    }
                }
                if (seen == null)
                {
                    using (var now = one ? Sprites.Picture(picked, Sprites.Pixels(picked, World, game), World, game) : Sprites.Picture(sheet, World, game))
                    {
                        File.WriteAllBytes(f.Path, AseFile.Write(now, PaletteOf(f), title));
                        f.Last = Dots(now);
                    }
                }
                else if (take) { f.Last = new Color[0, 0]; TakeAseprite(f, seen, f.Path); }
                else f.Last = Dots(seen);
            }
            finally { if (seen != null) seen.Dispose(); }
            Follow(f);
            using (Process.Start(new ProcessStartInfo(program, "\"" + f.Path + "\"") { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(program) })) { }
            Tell("Opened \"" + title + "\" in Aseprite. Each time you save it there, it changes here too, and your layers stay in \"" + Path.GetFileName(f.Path) + "\"." + words);
        }

        /// <summary>Uses a file of the user's own for this sheet or picture, from any folder: takes it now, and again each time it is saved.</summary>
        internal void UseForAseprite(string path, SpriteSheet sheet, Sprite picked, byte[] game)
        {
            TakeFromAseprite();
            int layers;
            using (var seen = ReadLayers(Aseprite.Find(), path, out layers))
            {
                bool one = seen != null && !(seen.Width == sheet.W && seen.Height == sheet.H) && seen.Width == picked.W && seen.Height == picked.H;
                var f = NewAsepriteFile(sheet, picked, one, game);
                if (seen == null || !Fits(f, seen))
                    throw new InvalidOperationException("The sheet \"" + sheet.Name + "\" is " + sheet.W + " x " + sheet.H + " pixels, and \"" + picked.Name + "\" is " + picked.W + " x " + picked.H + ". The file must have one of these sizes" + (seen == null ? "." : ", but it is " + seen.Width + " x " + seen.Height + "."));
                f.Path = Path.GetFullPath(path);
                f.Last = new Color[0, 0];
                TakeAseprite(f, seen, f.Path);
                Directory.CreateDirectory(AsepriteFolder);
                Follow(f);
                Tell("\"" + Path.GetFileName(path) + "\" belongs to \"" + (one ? picked.Name : sheet.Name) + "\" now. Each time you save it, it changes here too. Undo takes the drawing back.");
            }
        }

        DialogResult AskLayers(string title, string file, int layers)
        {
            var words = "\"" + file + "\"" + (layers > 1 ? ", with its " + layers + " layers," : "") + " looks different from \"" + title + "\" here in MinishMaker.\n\n"
                + "Yes: use the Aseprite file. It opens, and its drawing comes here. Undo takes that back.\n"
                + "No: use what MinishMaker has. A new file without layers opens, and the old one is kept.";
            return askLayers != null ? askLayers(words) : MessageBox.Show(this, words, "Open in Aseprite", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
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

        /// <summary>All colors that the pictures have in the game, for Aseprite's palette.</summary>
        IEnumerable<Color> PaletteOf(AsepriteFile f)
        {
            foreach (var s in f.Picked == null ? f.Sheet.Sprites : new List<Sprite> { f.Picked })
            {
                byte[] rows;
                Sprites.Pixels(s, World, f.Game, out rows);
                foreach (int row in rows == null ? new[] { 0 } : rows.Where(r => r != 255).Distinct().Select(r => (int)r).OrderBy(r => r).ToArray())
                    foreach (var c in Sprites.ColorsOf(s, row, World, f.Game).Skip(1)) yield return c;
            }
        }

        static bool Fits(AsepriteFile f, Bitmap b) { return b.Width == f.W && b.Height == f.H; }

        void Follow(AsepriteFile f)
        {
            // A PNG or a file with layers beside it was how this began, so those work too.
            foreach (var path in new[] { f.Path }.Concat(new[] { ".aseprite", ".ase", ".png" }.Select(e => Path.Combine(AsepriteFolder, f.Name + e)))) f.Known[path] = StampOfFile(path);
            f.Since = DateTime.UtcNow;
            asepriteFiles.RemoveAll(q => q.Name == f.Name);
            asepriteFiles.Add(f);
            Remember(f);
            if (!asepriteSetUp) { asepriteSetUp = true; asepriteTimer.Tick += (s, e) => TakeFromAseprite(); }
            asepriteTimer.Start();
        }

        // ---- files.txt

        string NotesFile { get { return Path.Combine(AsepriteFolder, "files.txt"); } }

        /// <summary>What was taken last, and a file somewhere else or "".</summary>
        string[] Note(string name)
        {
            var line = File.Exists(NotesFile) ? File.ReadAllLines(NotesFile).Select(l => l.Split('|')).FirstOrDefault(p => p.Length == 3 && p[0] == name) : null;
            return line == null ? new[] { "", "" } : new[] { line[1], line[2] };
        }

        void Remember(AsepriteFile f)
        {
            var lines = File.Exists(NotesFile) ? File.ReadAllLines(NotesFile).Where(l => !l.StartsWith(f.Name + "|", StringComparison.Ordinal)).ToList() : new List<string>();
            var usual = Path.Combine(AsepriteFolder, f.Name + ".aseprite");
            lines.Add(f.Name + "|" + HashOf(f.Path) + "|" + (string.Equals(f.Path, usual, StringComparison.OrdinalIgnoreCase) ? "" : f.Path));
            File.WriteAllLines(NotesFile, lines);
        }

        static string HashOf(string path)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "");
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

        /// <summary>A PNG or an Aseprite file, read at once, so that the file isn't kept from Aseprite.</summary>
        internal static Bitmap ReadPicture(string path, out bool special, out int layers)
        {
            special = false;
            layers = 1;
            var bytes = File.ReadAllBytes(path);
            if (AseFile.Is(bytes))
            {
                var ase = AseFile.Read(bytes);
                special = ase.Special;
                layers = ase.Layers;
                return ase.Picture;
            }
            using (var s = new MemoryStream(bytes))
            using (var b = new Bitmap(s)) return new Bitmap(b);
        }

        /// <summary>As Aseprite shows it, and null if it can't be read. Waits for Aseprite where its help is needed.</summary>
        Bitmap ReadLayers(string program, string path, out int layers)
        {
            bool special;
            layers = 1;
            Bitmap b;
            try { b = ReadPicture(path, out special, out layers); }
            catch (InvalidDataException) { return null; }
            catch (ArgumentException) { return null; }
            if (!special || program == null) return b;
            var flat = FlatName();
            try
            {
                Cursor = Cursors.WaitCursor;
                using (var p = Aseprite.Flatten(program, path, flat))
                    if (!p.WaitForExit(15000)) p.Kill();
                    else if (File.Exists(flat))
                    {
                        int one;
                        var exact = ReadPicture(flat, out special, out one);
                        b.Dispose();
                        return exact;
                    }
            }
            catch (System.ComponentModel.Win32Exception) { }
            catch (ArgumentException) { }
            catch (IOException) { }
            finally { Cursor = Cursors.Default; Delete(flat); }
            return b;
        }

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
            try { AdoptNewFiles(); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            foreach (var f in asepriteFiles.ToList())
            {
                try { CheckAseprite(f); }
                catch (Exception e)
                {
                    // It is still being written, or an antivirus program reads it.
                    if ((e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is InvalidDataException) && f.Tries++ < 10) continue;
                    CrashReport.Write(e);
                    f.Tries = 0;
                    Settle(f);
                    Tell("\"" + Path.GetFileName(f.From ?? f.Path) + "\" from Aseprite was not taken. " + e.Message);
                }
            }
        }

        static void Settle(AsepriteFile f) { foreach (var path in f.Known.Keys.ToList()) f.Known[path] = StampOfFile(path); }

        /// <summary>"Save as" with another name in the Aseprite folder: a new file of the same size belongs to what was opened last.</summary>
        void AdoptNewFiles()
        {
            if (!Directory.Exists(AsepriteFolder)) return;
            foreach (var path in Directory.GetFiles(AsepriteFolder))
            {
                var end = Path.GetExtension(path).ToLowerInvariant();
                if (end != ".aseprite" && end != ".ase" || path.Contains(" before ") || asepriteFiles.Any(f => f.Known.ContainsKey(path))) continue;
                var written = File.GetLastWriteTimeUtc(path);
                var start = new byte[12];
                using (var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) if (s.Read(start, 0, 12) < 12) continue;
                int w = start[8] | start[9] << 8, h = start[10] | start[11] << 8;
                var fits = asepriteFiles.Where(f => f.W == w && f.H == h && written > f.Since).ToList();
                var name = Path.GetFileNameWithoutExtension(path);
                var to = fits.LastOrDefault(f => name.StartsWith(f.Name, StringComparison.OrdinalIgnoreCase)) ?? fits.LastOrDefault();
                if (to != null) to.Known[path] = "new";
            }
        }

        void CheckAseprite(AsepriteFile f)
        {
            if (f.Flatten != null)
            {
                if (!f.Flatten.HasExited) return;
                f.Flatten.Dispose();
                f.Flatten = null;
                try { TakeFile(f, File.Exists(f.Flat) ? f.Flat : f.From); } // without Aseprite's help, nearly right is better than nothing
                finally { Delete(f.Flat); }
                return;
            }
            foreach (var path in f.Known.Keys.ToList())
            {
                var stamp = StampOfFile(path);
                string seen;
                if (stamp == "" || stamp == f.Known[path]) continue;
                if (!f.Seen.TryGetValue(path, out seen) || seen != stamp) { f.Seen[path] = stamp; continue; } // wait until it stays the same
                f.From = path;
                bool special;
                int layers;
                using (var b = ReadPicture(path, out special, out layers))
                {
                    f.Known[path] = stamp;
                    f.Tries = 0;
                    var program = special ? Aseprite.Find() : null;
                    if (program != null)
                    {
                        f.Flat = FlatName();
                        try { f.Flatten = Aseprite.Flatten(program, path, f.Flat); return; }
                        catch (System.ComponentModel.Win32Exception) { }
                    }
                    TakeAseprite(f, b, path);
                }
                return;
            }
        }

        void TakeFile(AsepriteFile f, string path)
        {
            bool special;
            int layers;
            using (var b = ReadPicture(path, out special, out layers)) TakeAseprite(f, b, f.From);
        }

        void TakeAseprite(AsepriteFile f, Bitmap b, string path)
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
            if (!path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) && asepriteFiles.Contains(f)) { f.Path = path; Remember(f); } // the next time it opens with its layers
            ShowSprites();
            Tell("From \"" + Path.GetFileName(path) + "\": " + said);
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
