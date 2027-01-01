using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using MinishMaker.Core;
using MinishMaker.Properties;

namespace MinishMaker.UI
{
    /// <summary>
    /// "Reanalyze" in the options of the Auto brush, and in the Edit menu: looks at the whole room as a rough drawing and puts its edges right
    /// with Auto edges as it is today, in one step that Ctrl + Z takes back. Each room remembers which Auto edges it was last reanalyzed with:
    /// its number (AutoTiles.Generation), the release and build of the app, and when. That is kept in AutoTiles.txt in the project folder.
    /// </summary>
    public partial class MainWindow
    {
        const string ReanalyzedFile = "AutoTiles.txt";
        ToolStripDropDownButton reanalyzeList;
        ToolStripMenuItem reanalyzeOption, redoAllOption, reanalyzedLabel;
        ToolStripMenuItem reanalyzeMenuItem, redoAllMenuItem;
        Dictionary<string, string[]> reanalyzed; // by room: the number of Auto edges, the release, the build, and when, as UTC times yyyyMMddHHmm
        string reanalyzedFor;

        void SetUpReanalyze()
        {
            string tip = "Looks at the whole room as a rough drawing: where the water is, where the paths run, where the ground is high, where trees stand, and in a cave where the floors and walls are.\nEdges and pieces of trees that are missing or do not fit are drawn as Auto edges draws them today. The shapes stay, and so do bridges, houses and whatever else you placed.\nCtrl + Z takes it back in one step.";
            string all = "The stronger Reanalyze: every edge, tree and cave wall that Auto edges can draw is picked again, also where what is there already fits.\nUse it to bring a room that was drawn with older auto tiles up to today's. Hand-picked edge pieces are lost; bridges, houses and the middles of things stay.\nCtrl + Z takes it back in one step.";
            reanalyzeList = new ToolStripDropDownButton("Reanalyze") { DisplayStyle = ToolStripItemDisplayStyle.Text, ToolTipText = "Goes over the whole room at once and puts right what the Auto brush can draw: edges, trees and cave walls. Your shapes stay." };
            reanalyzeList.DropDownItems.Add(reanalyzeOption = new ToolStripMenuItem("Fix only what doesn't fit", null, (s, e) => Reanalyze(false)) { ToolTipText = tip });
            reanalyzeList.DropDownItems.Add(redoAllOption = new ToolStripMenuItem("Redo it all: every edge, tree and cave wall", null, (s, e) => Reanalyze(true)) { ToolTipText = all });
            reanalyzeList.DropDownItems.Add(new ToolStripSeparator());
            reanalyzeList.DropDownItems.Add(reanalyzedLabel = new ToolStripMenuItem("") { Enabled = false });
            optionBar.Items.Add(reanalyzeList);
            autoOptions.Add(reanalyzeList);
            reanalyzeMenuItem = new ToolStripMenuItem("Reanalyze This Room With Auto Edges", null, (s, e) => Reanalyze(false)) { ToolTipText = tip };
            editToolStripMenuItem.DropDownItems.Add(reanalyzeMenuItem);
            redoAllMenuItem = new ToolStripMenuItem("Redo All Auto Edges In This Room", null, (s, e) => Reanalyze(true)) { ToolTipText = all };
            editToolStripMenuItem.DropDownItems.Add(redoAllMenuItem);
            editToolStripMenuItem.DropDownOpening += (s, e) => reanalyzeMenuItem.Enabled = redoAllMenuItem.Enabled = currentRoom != null && !ShowsOriginal && HasLayer(2);
        }

        void ShowReanalyzed(ToolStripButton tool)
        {
            reanalyzeOption.Enabled = redoAllOption.Enabled = currentRoom != null && !ShowsOriginal && HasLayer(2);
            if (tool != autoButton || currentRoom == null) return;
            var last = LastReanalyzed();
            string now = "auto tiles " + AutoTiles.Generation + ", " + BuildName(AssemblyInfo.GetGitTag(), Updater.ThisBuild.ToString(CultureInfo.InvariantCulture));
            if (last == null)
            {
                reanalyzedLabel.Text = "This room was not reanalyzed yet";
                reanalyzedLabel.ToolTipText = "This room was never reanalyzed. This app has " + now + ".";
                return;
            }
            bool newer = last[0] != AutoTiles.Generation.ToString(CultureInfo.InvariantCulture);
            reanalyzedLabel.Text = "Last: auto tiles " + last[0] + ", " + BuildName(last[1], last[2]) + (newer ? ". Newer now: " + AutoTiles.Generation : "");
            reanalyzedLabel.ToolTipText = "This room was last reanalyzed on " + LocalTime(last[3]) + " with auto tiles " + last[0] + ", in " + BuildName(last[1], last[2]) + ".\nThis app has " + now + "."
                + (newer ? "\nAuto edges picks tiles differently since then, so reanalyzing again may change more." : "");
        }

        /// <summary>A build as it is told to the user: the release, and when it was built, in local time.</summary>
        static string BuildName(string release, string build)
        {
            string when = LocalTime(build);
            return (string.IsNullOrEmpty(release) ? "MinishMaker" : release) + (when == null ? "" : " of " + when);
        }

        static string LocalTime(string utc)
        {
            DateTime time;
            if (!DateTime.TryParseExact(utc, "yyyyMMddHHmm", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out time)) return null;
            return time.ToLocalTime().ToString("MMMM d, h:mm tt", CultureInfo.InvariantCulture);
        }

        string ReanalyzedKey() { return currentArea.ToString("X2") + "-" + currentRoom.Index.ToString("X2") + "-" + currentRoom.Phase; }

        Dictionary<string, string[]> AllReanalyzed()
        {
            string folder = Project.Instance == null ? null : Project.Instance.projectPath;
            if (reanalyzed != null && reanalyzedFor == folder) return reanalyzed;
            reanalyzed = new Dictionary<string, string[]>();
            reanalyzedFor = folder;
            try
            {
                if (folder != null && File.Exists(Path.Combine(folder, ReanalyzedFile)))
                    foreach (var line in File.ReadAllLines(Path.Combine(folder, ReanalyzedFile)))
                    {
                        var parts = line.Split(' ');
                        if (parts.Length == 5) reanalyzed[parts[0]] = parts.Skip(1).ToArray();
                    }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return reanalyzed;
        }

        /// <summary>What the open room was last reanalyzed with, or null.</summary>
        string[] LastReanalyzed()
        {
            string[] last;
            return currentRoom != null && AllReanalyzed().TryGetValue(ReanalyzedKey(), out last) ? last : null;
        }

        void KeepReanalyzed()
        {
            var all = AllReanalyzed();
            string tag = (AssemblyInfo.GetGitTag() ?? "").Replace(' ', '_');
            all[ReanalyzedKey()] = new[] { AutoTiles.Generation.ToString(CultureInfo.InvariantCulture), tag.Length == 0 ? "-" : tag, Updater.ThisBuild.ToString(CultureInfo.InvariantCulture), DateTime.UtcNow.ToString("yyyyMMddHHmm", CultureInfo.InvariantCulture) };
            try { if (reanalyzedFor != null) File.WriteAllLines(Path.Combine(reanalyzedFor, ReanalyzedFile), all.OrderBy(a => a.Key).Select(a => a.Key + " " + string.Join(" ", a.Value))); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        void Reanalyze(bool all)
        {
            if (currentRoom == null) return;
            if (ShowsOriginal) { statusText.Text = "This is the original. Go back to your own map to reanalyze it."; return; }
            if (!HasLayer(2)) { statusText.Text = "The ground of this room is one picture, so it has no tiles to look at."; return; }
            var was = Cursor;
            Cursor = Cursors.WaitCursor; // the first time in an area, it reads all of its rooms
            var told = new List<AutoTiles.Redone>();
            int count;
            try
            {
                EndStroke();
                BeginStroke();
                int w = currentRoom.roomSize.X;
                int[] tiles = LayerNow(2), top = HasLayer(1) && !currentRoom.TopIsPicture ? LayerNow(1) : null, up;
                var now = AutoTiles.RedoRoom(currentArea, currentRoom, top, tiles, w, told, out up, all);
                var cells = new List<Stroke.Cell>();
                for (int i = 0; i < now.Length; i++)
                {
                    if (up != null && up[i] != top[i]) cells.Add(new Stroke.Cell { Layer = 1, At = i, New = up[i] });
                    if (now[i] != tiles[i]) cells.Add(new Stroke.Cell { Layer = 2, At = i, New = now[i] });
                }
                count = Change(cells);
                EndStroke();
                KeepReanalyzed();
            }
            finally { Cursor = was; }
            var kept = told.Where(t => t.Kept != null).Select(t => t.Name.ToLower() + " (" + t.Kept + ")").ToList();
            var looked = told.Where(t => t.Kept == null).ToList();
            string with = "auto tiles " + AutoTiles.Generation;
            statusText.Text = (told.Count == 0 ? "Reanalyzed: nothing in this room is drawn by Auto edges, so nothing changed."
                : count == 0 ? (all ? "Redid it all with " + with + ": nothing came out differently. Looked at " : "Reanalyzed with " + with + ": every edge already fits. Looked at ") + string.Join(", ", looked.Select(t => t.Name.ToLower()).Distinct()) + "."
                : (all ? "Redid it all with " : "Reanalyzed with ") + with + ": " + count + (count == 1 ? " tile" : " tiles") + " changed (" + string.Join(", ", looked.Where(t => t.Changed > 0).Select(t => t.Name.ToLower() + " " + t.Changed)) + "). Ctrl + Z takes it back.")
                + (kept.Count == 0 ? "" : " Left as it is: " + string.Join(", ", kept) + ".");
            SyncTools();
        }

        /// <summary>For tests: the last line of the Reanalyze list.</summary>
        internal string ReanalyzedText { get { return reanalyzedLabel.Text + "|" + reanalyzedLabel.ToolTipText; } }
    }
}
