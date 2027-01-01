using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using MinishMaker.Core;

namespace MinishMaker.UI
{
    /// <summary>"Update app": fetches a newer build, saves, closes, swaps the program and opens the same room again.</summary>
    public partial class MainWindow
    {
        ToolStripMenuItem updateItem, updateFromZipItem, updateReadyItem;
        bool updating;

        void SetUpUpdating()
        {
            updateItem = new ToolStripMenuItem("Update app", null, (s, e) => UpdateApp()) { Visible = Updater.Online };
            updateFromZipItem = new ToolStripMenuItem("Update app from a zip...", null, (s, e) => UpdateFromZip());
            helpToolStripMenuItem.DropDownItems.Add(new ToolStripSeparator());
            helpToolStripMenuItem.DropDownItems.Add(updateItem);
            helpToolStripMenuItem.DropDownItems.Add(updateFromZipItem);
            updateReadyItem = new ToolStripMenuItem("Update ready", null, (s, e) => UpdateApp())
                { Alignment = ToolStripItemAlignment.Right, Visible = false, ToolTipText = "Saves your work, updates and opens this room again" };
            menuStrip.Items.Add(updateReadyItem);
            menuStrip.ShowItemToolTips = true;
            Updater.CleanUp();
            Shown += (s, e) => LookForUpdate();
        }

        /// <summary>Checks once at the start, and says nothing if there is no connection.</summary>
        async void LookForUpdate()
        {
            if (!Updater.Online) return;
            try
            {
                var newest = await Task.Run(() => Updater.Newest());
                if (!IsDisposed) updateReadyItem.Visible = newest.Build > Updater.ThisBuild;
            }
            catch (Exception) { } // Update app says what is wrong when it is asked for
        }

        async void UpdateApp()
        {
            if (updating) return;
            updating = true;
            string zip = null;
            try
            {
                statusText.Text = "Looking for a newer build...";
                var newest = await Task.Run(() => Updater.Newest());
                if (newest.Build <= Updater.ThisBuild)
                {
                    statusText.Text = "You have the newest build.";
                    updateReadyItem.Visible = false;
                    MessageBox.Show(this, "You have the newest build: " + Updater.NameOf(Updater.ThisBuild) + ".", "Update app");
                    return;
                }
                if (!Agree(newest.Build, newest.Notes)) { statusText.Text = "Not updated."; return; }
                var show = new Progress<int>(p => { if (updating) statusText.Text = "Downloading the update: " + p + "%"; });
                zip = await Task.Run(() => Updater.Download(newest, p => ((IProgress<int>)show).Report(p), CancellationToken.None));
                await Task.Run(() => Updater.Prepare(zip));
                if (!IsDisposed) CloseForUpdate();
            }
            catch (Exception e) { UpdateFailed(e); }
            finally
            {
                updating = false;
                if (zip != null) try { File.Delete(zip); } catch (IOException) { }
            }
        }

        void UpdateFromZip()
        {
            if (updating) return;
            var downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            using (var pick = new OpenFileDialog { Filter = "MinishMaker zip|*.zip", Title = "Pick the new " + Updater.ZipName })
            {
                if (Directory.Exists(downloads)) pick.InitialDirectory = downloads;
                if (pick.ShowDialog(this) == DialogResult.OK) UpdateFrom(pick.FileName);
            }
        }

        void UpdateFrom(string zip)
        {
            try
            {
                var build = Updater.Prepare(zip);
                if (Agree(build, "")) CloseForUpdate();
                else Updater.Discard();
            }
            catch (Exception e) { UpdateFailed(e); }
        }

        bool Agree(long build, string notes)
        {
            var mine = Updater.ThisBuild;
            var text = build > mine ? "Update to " + Updater.NameOf(build) + "?"
                : build == mine ? "You already have " + Updater.NameOf(build) + ". Put it in again?"
                : "That is older than what you have. Go back to " + Updater.NameOf(build) + "?";
            return MessageBox.Show(this, text + "\n\n" + (notes == "" ? "" : notes + "\n") + "Your work is saved first. MinishMaker closes, and opens again in the same room.",
                "Update app", MessageBoxButtons.OKCancel) == DialogResult.OK;
        }

        void CloseForUpdate()
        {
            var again = new[] { "--updated" };
            if (Project.Instance != null && Project.Instance.Loaded)
            {
                // Number boxes keep what was typed when they are left. Buttons are skipped: leaving the chest editor's Remove button removes a chest.
                foreach (var open in Application.OpenForms.Cast<Form>().ToList())
                    if (!(open.ActiveControl is ButtonBase)) open.ActiveControl = null;
                SaveQuietly(); // if this fails, nothing closes
                again = new[] { "--updated", Path.Combine(Project.Instance.projectPath, Project.Instance.projectName + ".mmproj"),
                    currentRoom == null ? "-1" : currentArea.ToString(), currentRoom == null ? "-1" : currentRoom.Index.ToString(),
                    OpenWindows() };
            }
            Updater.WhenClosed(again);
            Close();
            if (Visible) // something asked to stay open
            {
                Updater.WhenClosed(null);
                Updater.Discard();
                statusText.Text = "Not updated, because a window stayed open.";
            }
        }

        /// <summary>The names of the windows that are open besides this one.</summary>
        string OpenWindows()
        {
            var names = new[] { worldWindow != null ? "world" : null, WorldShowing ? "worldtab" : null, chestEditor != null ? "chests" : null, metatileEditor != null ? "metatiles" : null,
                tileMaker != null ? "tilemaker" : null, spriteWindow != null ? "sprites" : null, areaEditor != null ? "areas" : null, warpEditor != null ? "warps" : null, worldWindow != null && worldWindow.OpenGroupsWindow != null ? "chestgroups" : null, objectPlacementEditor != null ? "objects" : null,
                stampWindow != null && stampWindow.SavedName != null ? "stamp=" + Uri.EscapeDataString(stampWindow.SavedName) : null };
            return string.Join(",", names.Where(n => n != null));
        }

        void OpenWindows(string[] names)
        {
            if (names.Contains("world")) { if (ownWorldItem.Checked || names.Contains("worldtab")) OpenWorld(); else Board(); }
            if (names.Contains("chestgroups")) { Board(); worldWindow.OpenGroups(); }
            if (names.Contains("chests")) OpenChestEditor();
            if (names.Contains("metatiles")) OpenMetatileEditor();
            if (names.Contains("tilemaker")) OpenTileMaker();
            if (names.Contains("sprites")) OpenSpriteWindow();
            if (names.Contains("areas")) OpenAreaEditor();
            if (names.Contains("warps")) OpenWarpEditor();
            if (names.Contains("objects")) OpenObjectPlacementEditor();
            foreach (var n in names.Where(n => n.StartsWith("stamp=")))
            {
                var stamp = Stamp.Load().FirstOrDefault(s => s.Name == Uri.UnescapeDataString(n.Substring(6)));
                if (stamp != null) OpenStampEditor(stamp, false);
            }
            Activate(); // the update was asked for from this window, so it was in front
        }

        void UpdateFailed(Exception e)
        {
            CrashReport.Write(e);
            Updater.Discard();
            if (IsDisposed) return;
            statusText.Text = "Not updated.";
            MessageBox.Show(this, "The update didn't work, and nothing was changed.\n\n" + e.Message, "Update app", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        /// <summary>Opens what was open before an update: "--updated" project area room, and the open windows with commas between.</summary>
        public void OpenAfterUpdate(string[] args)
        {
            if (args.Length == 0 || (args[0] != "--updated" && args[0] != "--reopened")) return;
            var said = args[0] == "--updated" ? "Updated to " + Updater.NameOf(Updater.ThisBuild) + "." : "Not updated.";
            if (args.Length >= 5 && File.Exists(args[1]))
            {
                project_ = new Project(args[1]);
                if (project_.Loaded)
                {
                    LoadProjectData();
                    EnableEditor(true);
                    int area = int.Parse(args[2]), room = int.Parse(args[3]);
                    if (area >= 0) ChangeRoom(area, room);
                    OpenWindows(args[4].Split(','));
                }
            }
            statusText.Text = said;
        }
    }
}
