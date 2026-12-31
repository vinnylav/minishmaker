using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using MinishMaker.Core;

namespace MinishMaker.UI
{
    /// <summary>Automatic backups: every few minutes, if anything changed. File > Backups lists them and goes back to one.</summary>
    public partial class MainWindow
    {
        const int FirstBackup = 20 * 1000, NextBackup = 5 * 60 * 1000, TryAgain = 10 * 1000;
        readonly Timer backupTimer = new Timer { Interval = FirstBackup };
        ToolStripMenuItem backupsItem;
        string backedUp = ""; // what the project was like at the last backup

        void SetUpBackups()
        {
            backupsItem = new ToolStripMenuItem("Backups...", null, (s, e) => ShowBackups()) { Enabled = false, ToolTipText = "Copies of your project from every few minutes. Go back to one if something went wrong." };
            fileToolStripMenuItem.DropDownItems.Insert(fileToolStripMenuItem.DropDownItems.IndexOf(buildProjectToolStripMenuItem) + 1, backupsItem);
            backupTimer.Tick += (s, e) => BackUpSoon();
            FormClosed += (s, e) => backupTimer.Dispose();
        }

        /// <summary>A project was opened or closed.</summary>
        void BackupsEnabled(bool enabled)
        {
            backupsItem.Enabled = enabled;
            backedUp = "";
            backupTimer.Stop();
            backupTimer.Interval = FirstBackup;
            if (enabled) backupTimer.Start();
        }

        void BackUpSoon()
        {
            if (MouseButtons != MouseButtons.None) { backupTimer.Interval = TryAgain; return; } // not in the middle of a stroke
            backupTimer.Interval = NextBackup;
            try { BackUp(); }
            catch (Exception e)
            {
                CrashReport.Write(e);
                statusText.Text = "The automatic backup didn't work: " + e.Message;
            }
        }

        /// <summary>Makes a backup if anything changed since the last one. Nothing is saved or changed in the project itself.</summary>
        bool BackUp()
        {
            var p = Project.Instance;
            if (p == null || !p.Loaded) return false;
            var world = worldWindow == null ? null : worldWindow.Layout_.ToString();
            var now = p.projectPath + "\n" + p.Edits + "\n" + world + "\n" + p.FileText() + "\n" + Backups.StampOf(p.projectPath);
            if (now == backedUp) return false;
            bool made = Backups.Make(p.projectPath, Everything(), DateTime.Now);
            backedUp = now;
            return made;
        }

        /// <summary>The whole project as it is now, with everything that isn't saved yet.</summary>
        Dictionary<string, byte[]> Everything()
        {
            var p = Project.Instance;
            var unsaved = p.Unsaved().ToList();
            if (worldWindow != null) unsaved.Add(new KeyValuePair<string, byte[]>(WorldLayout.FileName, Encoding.UTF8.GetBytes(worldWindow.Layout_.ToString())));
            return Backups.Collect(p.projectPath, unsaved);
        }

        void GoBackTo(Backups.Backup backup)
        {
            var p = Project.Instance;
            var file = Path.Combine(p.projectPath, p.projectName + ".mmproj");
            int area = currentRoom == null ? -1 : currentArea, room = currentRoom == null ? -1 : currentRoom.Index;
            bool board = WorldShowing;
            FinishDetails();
            var now = Everything();
            Backups.Make(p.projectPath, now, DateTime.Now); // if this fails, nothing changes
            Backups.Restore(p.projectPath, backup.Path, now);
            foreach (var f in new Form[] { renameWindow, chestEditor, areaEditor, metatileEditor, objectPlacementEditor, warpEditor }) if (f != null) f.Close();
            if (worldWindow != null) worldWindow.CloseWithoutSaving();
            AutoTiles.Forget();
            histories.Clear();
            project_ = new Project(file);
            LoadProjectData();
            EnableEditor(true);
            if (area >= 0) ChangeRoom(area, room);
            if (board) OpenWorld();
            statusText.Text = "Your project is as it was " + When(backup.Made) + ".";
        }

        static string When(DateTime t)
        {
            int days = (int)(DateTime.Today - t.Date).TotalDays;
            return (days == 0 ? "today" : days == 1 ? "yesterday" : t.ToString("dddd, d MMMM")) + " at " + t.ToShortTimeString();
        }

        void ShowBackups()
        {
            var folder = Path.Combine(Project.Instance.projectPath, Backups.FolderName);
            using (var f = new Form { Text = "Backups", ClientSize = new Size(460, 400), MinimumSize = new Size(420, 260), StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false, ShowIcon = false, Font = Theme.Plain })
            {
                var say = new Label { Dock = DockStyle.Top, Height = 62, Padding = new Padding(10, 10, 10, 4), Text = "MinishMaker copies your project every 5 minutes while it changes, with what you haven't saved yet. It never copies the ROM. Going back to a copy backs up what you have now first." };
                var list = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false };
                var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 44, Padding = new Padding(6, 6, 6, 6), WrapContents = false };
                Func<string, Button> button = text => { var b = new Button { Text = text, AutoSize = true, Height = 28 }; bar.Controls.Add(b); return b; };
                Button back = button("Go back to this one"), make = button("Back up now"), open = button("Open the folder");
                var found = new List<Backups.Backup>();
                Action fill = () =>
                {
                    found = Backups.List(Project.Instance.projectPath);
                    list.Items.Clear();
                    foreach (var b in found) { var when = When(b.Made); list.Items.Add(char.ToUpper(when[0]) + when.Substring(1) + "     " + Math.Max(1, b.Size / 1024) + " KB"); }
                    back.Enabled = false;
                };
                Action<Action> attempt = act =>
                {
                    try { act(); }
                    catch (Exception e) { CrashReport.Write(e); MessageBox.Show(f, e.Message, "Backups", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                };
                list.SelectedIndexChanged += (s, e) => back.Enabled = list.SelectedIndex >= 0;
                back.Click += (s, e) => attempt(() =>
                {
                    var b = found[list.SelectedIndex];
                    if (MessageBox.Show(f, "Go back to how your project was " + When(b.Made) + "?\n\nWhat you have now is backed up first, so you can come back to it.", "Backups", MessageBoxButtons.OKCancel) != DialogResult.OK) return;
                    GoBackTo(b);
                    f.Close();
                });
                make.Click += (s, e) => attempt(() => { FinishDetails(); if (!BackUp()) say.Text = "Nothing changed since the newest backup."; fill(); });
                open.Click += (s, e) => attempt(() => { Directory.CreateDirectory(folder); Process.Start(folder); });
                f.Controls.AddRange(new Control[] { list, bar, say });
                fill();
                f.ShowDialog(this);
            }
        }
    }
}
