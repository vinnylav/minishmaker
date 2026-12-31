using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace MinishMaker.Core
{
    /// <summary>
    /// Copies of a project, as zips with a time for a name in its Backups folder. A copy has all of the user's own work, also what isn't saved
    /// yet, and never the ROM, a game, or pictures.
    /// </summary>
    public static class Backups
    {
        public const string FolderName = "Backups";
        const string NameFormat = "yyyy-MM-dd HH-mm-ss";
        const int KeepNewest = 24; // two hours of work

        public class Backup { public string Path; public DateTime Made; public long Size; }

        static bool Belongs(string name)
        {
            var parts = name.Split('/');
            if (parts.Any(p => p == "" || p == "." || p == ".." || p.IndexOfAny(new[] { ':', '\\' }) >= 0)) return false;
            if (parts.Length > 1) return parts[0] == "Areas";
            return new[] { ".txt", ".event", ".mmproj" }.Contains(Path.GetExtension(name).ToLowerInvariant());
        }

        /// <summary>The user's files as they are on disk, by their place in the project.</summary>
        static IEnumerable<FileInfo> Files(string project)
        {
            var areas = new DirectoryInfo(Path.Combine(project, "Areas"));
            return new DirectoryInfo(project).GetFiles().Where(f => Belongs(f.Name)).Concat(areas.Exists ? areas.GetFiles("*", SearchOption.AllDirectories) : new FileInfo[0]);
        }

        static string NameOf(string project, FileInfo f)
        {
            var root = new DirectoryInfo(project).FullName.TrimEnd('/', '\\');
            return f.FullName.Substring(root.Length + 1).Replace('\\', '/');
        }

        /// <summary>Changes when a file does, without reading any.</summary>
        public static string StampOf(string project)
        {
            return string.Join("|", Files(project).Select(f => NameOf(project, f) + "," + f.Length + "," + f.LastWriteTimeUtc.Ticks).OrderBy(n => n, StringComparer.Ordinal));
        }

        /// <summary>Everything a backup holds: the files, with what isn't saved yet in place of the old ones.</summary>
        public static Dictionary<string, byte[]> Collect(string project, IEnumerable<KeyValuePair<string, byte[]>> unsaved)
        {
            var all = Files(project).ToDictionary(f => NameOf(project, f), f => File.ReadAllBytes(f.FullName));
            foreach (var u in unsaved) all[u.Key] = u.Value;
            return all;
        }

        /// <summary>Newest first.</summary>
        public static List<Backup> List(string project)
        {
            var folder = new DirectoryInfo(Path.Combine(project, FolderName));
            var found = new List<Backup>();
            if (!folder.Exists) return found;
            foreach (var f in folder.GetFiles("*.zip"))
            {
                DateTime made;
                if (DateTime.TryParseExact(Path.GetFileNameWithoutExtension(f.Name), NameFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out made))
                    found.Add(new Backup { Path = f.FullName, Made = made, Size = f.Length });
            }
            return found.OrderByDescending(b => b.Made).ToList();
        }

        /// <summary>Makes a backup, unless the newest one already holds the same. Returns true if it made one.</summary>
        public static bool Make(string project, Dictionary<string, byte[]> files, DateTime now)
        {
            var newest = List(project).FirstOrDefault();
            if (newest != null && Holds(newest.Path, files)) return false;
            var folder = Path.Combine(project, FolderName);
            Directory.CreateDirectory(folder);
            string path;
            while (File.Exists(path = Path.Combine(folder, now.ToString(NameFormat, CultureInfo.InvariantCulture) + ".zip"))) now = now.AddSeconds(1);
            // Under another name until it is complete, so that a crash can't leave half a backup in the list.
            var part = path + ".new";
            using (var file = File.Create(part))
            using (var zip = new ZipArchive(file, ZipArchiveMode.Create))
                foreach (var f in files.OrderBy(f => f.Key, StringComparer.Ordinal))
                    using (var to = zip.CreateEntry(f.Key).Open()) to.Write(f.Value, 0, f.Value.Length);
            File.Move(part, path);
            Thin(project, now);
            return true;
        }

        static bool Holds(string zip, Dictionary<string, byte[]> files)
        {
            try
            {
                var old = Read(zip);
                return old.Count == files.Count && old.All(o => files.ContainsKey(o.Key) && files[o.Key].SequenceEqual(o.Value));
            }
            catch (InvalidDataException) { return false; } // it is damaged, so it holds nothing
        }

        public static Dictionary<string, byte[]> Read(string zip)
        {
            var files = new Dictionary<string, byte[]>();
            using (var z = ZipFile.OpenRead(zip))
                foreach (var e in z.Entries)
                {
                    if (!Belongs(e.FullName)) throw new InvalidDataException("\"" + e.FullName + "\" doesn't belong in a backup.");
                    using (var from = e.Open())
                    using (var to = new MemoryStream()) { from.CopyTo(to); files[e.FullName] = to.ToArray(); }
                }
            return files;
        }

        /// <summary>Keeps the newest ones, then one for each hour of two days, then one for each day of a month.</summary>
        static void Thin(string project, DateTime now)
        {
            var hours = new HashSet<DateTime>();
            var days = new HashSet<DateTime>();
            int n = 0;
            foreach (var b in List(project))
            {
                bool hour = hours.Add(b.Made.Date.AddHours(b.Made.Hour)) && now - b.Made < TimeSpan.FromDays(2);
                bool day = days.Add(b.Made.Date) && now - b.Made < TimeSpan.FromDays(30);
                if (n++ < KeepNewest || hour || day) continue;
                try { File.Delete(b.Path); }
                catch (IOException) { } // next time
                catch (UnauthorizedAccessException) { }
            }
        }

        /// <summary>
        /// Puts the project back as it was in a backup. What it holds now must be given too, and be in a backup of its own already:
        /// files that are only in there did not exist yet, so they go.
        /// </summary>
        public static void Restore(string project, string zip, Dictionary<string, byte[]> now)
        {
            var files = Read(zip); // all of it, before anything changes
            if (files.Count == 0) throw new InvalidDataException("That backup is empty.");
            foreach (var f in files)
            {
                var path = Path.Combine(project, f.Key.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                if (!File.Exists(path) || !File.ReadAllBytes(path).SequenceEqual(f.Value)) File.WriteAllBytes(path, f.Value);
            }
            foreach (var name in now.Keys.Where(k => !files.ContainsKey(k) && !k.EndsWith(".mmproj")))
                File.Delete(Path.Combine(project, name.Replace('/', Path.DirectorySeparatorChar)));
        }
    }
}
