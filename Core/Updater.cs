using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Threading;
using System.Windows.Forms;

namespace MinishMaker.Core
{
    /// <summary>
    /// Replaces the program with a newer build. The new files are fetched, checked and unpacked while the program is
    /// open. They are swapped in after every window has closed, and then the program starts again.
    /// A running .exe or .dll can't be overwritten on Windows, but it can be moved, so the old files are moved aside.
    /// </summary>
    public static class Updater
    {
        /// <summary>The GitHub repository whose releases hold new builds, as "owner/name".</summary>
        public const string Repository = "vinnylav/minishmaker";

        public const string ZipName = "MinishMaker-World.zip";
        const string VersionFile = "version.txt", NewFolder = "update-new", OldFolder = "update-old", ExeName = "MinishMaker.exe";
        const long MostBytes = 200L * 1024 * 1024;

        /// <summary>Written by the program while it runs. An update never replaces them.</summary>
        static readonly string[] Yours = { "tile-panel.txt", "window-places.txt", "look.txt", "crash-report.txt", "settings.cfg" };

        public class Release
        {
            public long Build;
            public string Url, Sha256, Notes = "";
        }

        static string site = Repository == "" ? null : "https://github.com/" + Repository + "/releases/";
        static string folder = AppDomain.CurrentDomain.BaseDirectory;
        static string[] startAgainWith;
        static bool ready;

        public static bool Online { get { return site != null; } }

        /// <summary>This build's number: the UTC time it was made, as yyyyMMddHHmm. 0 if unknown.</summary>
        public static long ThisBuild
        {
            get
            {
                try { return ReadBuild(File.ReadAllText(Path.Combine(folder, VersionFile))); }
                catch (IOException) { return 0; }
                catch (UnauthorizedAccessException) { return 0; }
            }
        }

        static long ReadBuild(string text)
        {
            long build;
            return long.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out build) ? build : 0;
        }

        /// <summary>The build's date in the person's own time zone.</summary>
        public static string NameOf(long build)
        {
            DateTime made;
            if (!DateTime.TryParseExact(build.ToString(CultureInfo.InvariantCulture), "yyyyMMddHHmm", CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal, out made))
                return "an unnumbered build";
            return "the build of " + made.ToString("d MMMM yyyy, HH:mm");
        }

        /// <summary>Asks GitHub for the newest build. Slow, so not for the window's own thread.</summary>
        public static Release Newest()
        {
            using (var web = Web())
                return ReadRelease(web.DownloadString(site + "latest/download/latest.txt"));
        }

        static WebClient Web()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; // GitHub accepts nothing older
            return new WebClient { Encoding = System.Text.Encoding.UTF8 };
        }

        /// <summary>latest.txt has "build=", "tag=" and "sha256=" lines and any number of "note=" lines.</summary>
        static Release ReadRelease(string text)
        {
            var r = new Release();
            string tag = null;
            foreach (var line in text.Split('\n').Select(l => l.Trim()))
            {
                var at = line.IndexOf('=');
                if (at < 0) continue;
                var value = line.Substring(at + 1).Trim();
                switch (line.Substring(0, at))
                {
                    case "build": r.Build = ReadBuild(value); break;
                    case "tag": tag = value; break;
                    case "sha256": r.Sha256 = value.ToLowerInvariant(); break;
                    case "note": r.Notes += "- " + value + "\n"; break;
                }
            }
            if (r.Build == 0 || string.IsNullOrEmpty(tag) || r.Sha256 == null || r.Sha256.Length != 64)
                throw new InvalidDataException("The list of builds could not be read.");
            r.Url = site + "download/" + Uri.EscapeDataString(tag) + "/" + ZipName;
            return r;
        }

        /// <summary>Downloads a build to a temporary file and checks that it arrived whole.</summary>
        public static string Download(Release release, Action<int> percent, CancellationToken stop)
        {
            var path = Path.Combine(Path.GetTempPath(), "MinishMaker-" + Guid.NewGuid().ToString("N") + ".zip");
            try
            {
                using (var web = Web())
                using (var from = web.OpenRead(release.Url))
                using (var to = File.Create(path))
                {
                    long size, done = 0;
                    long.TryParse(web.ResponseHeaders[HttpResponseHeader.ContentLength], out size);
                    var buffer = new byte[65536];
                    int n;
                    while ((n = from.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        stop.ThrowIfCancellationRequested();
                        to.Write(buffer, 0, n);
                        done += n;
                        if (done > MostBytes) throw new InvalidDataException("The download is far too large.");
                        if (size > 0) percent((int)(done * 100 / size));
                    }
                }
                using (var sha = SHA256.Create())
                using (var file = File.OpenRead(path))
                    if (BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "").ToLowerInvariant() != release.Sha256)
                        throw new InvalidDataException("The download did not arrive whole. Try again.");
                return path;
            }
            catch
            {
                Quietly(() => File.Delete(path));
                throw;
            }
        }

        /// <summary>Unpacks a zip next to the program, ready to swap in. Returns its build number. Changes nothing in use.</summary>
        public static long Prepare(string zipPath)
        {
            ready = false;
            var target = Path.Combine(folder, NewFolder);
            if (Directory.Exists(target)) Directory.Delete(target, true);
            try
            {
                using (var zip = ZipFile.OpenRead(zipPath))
                {
                    var files = zip.Entries.Where(e => !e.FullName.EndsWith("/") && !e.FullName.EndsWith("\\")).ToList();
                    var exes = files.Where(e => Slashes(e).Split('/').Last().Equals(ExeName, StringComparison.OrdinalIgnoreCase)).ToList();
                    if (exes.Count != 1) throw new InvalidDataException("That zip is not a MinishMaker build.");
                    var top = Slashes(exes[0]).Substring(0, Slashes(exes[0]).Length - ExeName.Length);
                    if (files.Sum(e => e.Length) > MostBytes) throw new InvalidDataException("That zip is far too large.");
                    var root = Path.GetFullPath(target + Path.DirectorySeparatorChar);
                    foreach (var e in files)
                    {
                        var name = Slashes(e);
                        if (!name.StartsWith(top, StringComparison.Ordinal)) continue;
                        name = name.Substring(top.Length);
                        if (Yours.Contains(name.ToLowerInvariant())) continue;
                        var path = Path.GetFullPath(Path.Combine(target, name.Replace('/', Path.DirectorySeparatorChar)));
                        if (!path.StartsWith(root, StringComparison.Ordinal)) throw new InvalidDataException("That zip has a file outside its own folder.");
                        Directory.CreateDirectory(Path.GetDirectoryName(path));
                        e.ExtractToFile(path);
                    }
                }
                var version = Path.Combine(target, VersionFile);
                var build = File.Exists(version) ? ReadBuild(File.ReadAllText(version)) : 0;
                if (build == 0) throw new InvalidDataException("That zip has no build number, so it is from before MinishMaker could update itself.");
                ready = true;
                return build;
            }
            catch
            {
                Discard();
                throw;
            }
        }

        static string Slashes(ZipArchiveEntry e) { return e.FullName.Replace('\\', '/'); }

        /// <summary>Forgets a build that was unpacked but is not wanted.</summary>
        public static void Discard()
        {
            ready = false;
            Quietly(() => { var p = Path.Combine(folder, NewFolder); if (Directory.Exists(p)) Directory.Delete(p, true); });
        }

        /// <summary>Swaps the prepared build in once the program's windows have closed, and starts it with these arguments.</summary>
        public static void WhenClosed(params string[] arguments) { startAgainWith = arguments; }

        /// <summary>Called when the last window has closed.</summary>
        public static void Finish()
        {
            if (!ready || startAgainWith == null) return;
            var arguments = startAgainWith;
            try { Swap(); }
            catch (Exception e)
            {
                CrashReport.Write(e);
                MessageBox.Show("The update could not be put in place, so the version you had opens again. Your work is saved.\n\n" + e.Message,
                    "MinishMaker", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                arguments = new[] { "--reopened" }.Concat(arguments.Skip(1)).ToArray();
            }
            try
            {
                Process.Start(new ProcessStartInfo(Path.Combine(folder, ExeName), string.Join(" ", arguments.Select(a => "\"" + a + "\"")))
                    { WorkingDirectory = folder });
            }
            catch (Win32Exception e)
            {
                CrashReport.Write(e);
                MessageBox.Show("Your work is saved, but MinishMaker could not open itself again. Please open it as usual.\n\n" + e.Message, "MinishMaker");
            }
        }

        /// <summary>Moves the old files aside and the new ones in. If any move fails, everything goes back.</summary>
        static void Swap()
        {
            string from = Path.Combine(folder, NewFolder), old = Path.Combine(folder, OldFolder, DateTime.UtcNow.Ticks.ToString());
            var undo = new Stack<Action>();
            try
            {
                foreach (var source in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
                {
                    var name = source.Substring(from.Length + 1);
                    string target = Path.Combine(folder, name), aside = Path.Combine(old, name);
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    if (File.Exists(target))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(aside));
                        Move(target, aside);
                        undo.Push(() => Move(aside, target));
                    }
                    Move(source, target);
                    undo.Push(() => File.Delete(target));
                }
            }
            catch
            {
                while (undo.Count > 0) undo.Pop()();
                Discard();
                throw;
            }
            Discard();
        }

        /// <summary>A virus scanner can hold a new file for a moment, so a failed move is tried again.</summary>
        static void Move(string from, string to)
        {
            for (int tries = 0; ; tries++)
            {
                try { File.Move(from, to); return; }
                catch (IOException) { if (tries == 10) throw; }
                catch (UnauthorizedAccessException) { if (tries == 10) throw; }
                Thread.Sleep(200);
            }
        }

        /// <summary>Removes what the last update moved aside. The old program may still be closing, so it is tried for a while.</summary>
        public static void CleanUp()
        {
            var old = Path.Combine(folder, OldFolder);
            if (!Directory.Exists(old)) return;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                for (int i = 0; i < 20 && Directory.Exists(old); i++)
                {
                    Quietly(() => Directory.Delete(old, true));
                    Thread.Sleep(500);
                }
            });
        }

        static void Quietly(Action act)
        {
            try { act(); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
