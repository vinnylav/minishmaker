using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using MinishMaker.Core;

namespace MinishMaker.UI
{
    /// <summary>The Play button: saves, makes a game from the world, and opens it in the user's emulator.</summary>
    public partial class MainWindow
    {
        ToolStripSplitButton playButton;
        ToolStripMenuItem playGod, playTime, playNotes;
        List<string> lastNotes = new List<string>();
        Process playing; // the emulator that Play opened last

        void SetUpPlay()
        {
            playButton = Icons.On(new ToolStripSplitButton("Play") { Font = Theme.Bold }, "play");
            playButton.ButtonClick += (s, e) => PlayOpenRoom();
            Action<string, string, Action> add = (text, tip, act) => playButton.DropDownItems.Add(new ToolStripMenuItem(text, null, (s, e) => act()) { ToolTipText = tip });
            add("Play this room", "Link starts near the middle of what you see, or at the world's start if that is in this room. F5 does the same.", PlayOpenRoom);
            add("Play from the start", "The whole game, with its title screen and the files Link and God. Your saves in it are kept.\nWith \"Play as God\" ticked, it skips those and goes straight to the start.", () => Play(-1, null));
            playButton.DropDownItems.Add(new ToolStripSeparator());
            // The setting keeps its old name, so that a tick from before is still there.
            playGod = new ToolStripMenuItem("Play as God") { CheckOnClick = true, Checked = Theme.Setting("playall") == "1", ToolTipText = "Link has every item and ability, and full hearts, wherever you start to play. It stays ticked until you take it off.\nEvery Play begins anew, and the saves of your whole game stay as they are." };
            playGod.CheckedChanged += (s, e) => { Theme.Keep("playall", playGod.Checked ? "1" : "0"); ShowPlayer(); };
            playButton.DropDownItems.Add(playGod);
            ShowPlayer();
            playTime = new ToolStripMenuItem("Begin at the time of day that shows") { CheckOnClick = true, Checked = Theme.Setting("playtime") != "0", ToolTipText = "For playing one room while \"Time of day\" is ticked under Show" };
            playTime.CheckedChanged += (s, e) => Theme.Keep("playtime", playTime.Checked ? "1" : "0");
            playButton.DropDownItems.Add(playTime);
            playButton.DropDownItems.Add(new ToolStripSeparator());
            playNotes = new ToolStripMenuItem("Notes about this game...", null, (s, e) => ShowPlayNotes()) { Enabled = false, ToolTipText = "What the game you played last could not include, and which rooms touch without a way across" };
            playButton.DropDownItems.Add(playNotes);
            add("Choose the emulator...", "Picks the program that Play opens your game with", () => { try { AskEmulator(); } catch (Exception e) { PlayFailed(e); } });
        }

        /// <summary>The button says who plays, because the tick for it stays on.</summary>
        void ShowPlayer()
        {
            playButton.Text = playGod.Checked ? "Play as God" : "Play";
            playButton.ToolTipText = "Saves your work and opens this room in your emulator (F5)" + (playGod.Checked ? "\nLink has every item. The arrow has a tick to turn that off." : "");
        }

        /// <summary>Plays the room that is open for drawing.</summary>
        public void PlayOpenRoom()
        {
            if (Project.Instance == null || !Project.Instance.Loaded) return;
            if (currentRoom == null) { statusText.Text = "Open a room first: double-click one in the list."; return; }
            Play(currentArea << 8 | currentRoom.Index, null);
        }

        /// <summary>Plays one room, see WorldBuild.KeyOf, or the whole game if it is -1. Without a spot, it picks one.</summary>
        public void Play(int room, Point? spot)
        {
            try
            {
                var emulator = Emulator() ?? AskEmulator();
                if (emulator == null) { statusText.Text = "Not played, because no emulator was picked."; return; }
                Cursor = Cursors.WaitCursor;
                statusText.Text = "Making the game...";
                bottomStatusStrip.Refresh();
                var game = MakeGame(room, spot);
                Open(emulator, WriteGame(game, room < 0 && !playGod.Checked));
                TellPlayed(game, room);
                if (room >= 0 && spot == null && !StartsIn(room)) statusText.Text += " Link is in the middle, because the game's start is not in this room.";
            }
            catch (Exception e) { PlayFailed(e); }
            finally { Cursor = Cursors.Default; }
        }

        WorldFile.Made MakeGame(int room, Point? spot)
        {
            FinishDetails();
            SaveQuietly();
            var folder = Project.Instance.projectPath;
            var world = WorldLayout.Load(folder); // a copy, so nothing here can change the board
            if (room >= 0 && playTime.Checked && PreviewTime >= 0) world.Time["start"] = ClockText(PreviewTime);
            // God goes straight to the start, past the title and the files. Without a start, making the game says so.
            if (room < 0 && playGod.Checked && world.StartRoom != null)
                return WorldFile.Make(folder, world, File.ReadAllBytes(Path.Combine(folder, "baserom.gba")), NameOfKey, WorldBuild.KeyOf(world.StartId), null, true);
            bool starts = StartsIn(world, room);
            if (room >= 0 && spot == null && !starts && currentRoom != null && room == (currentArea << 8 | currentRoom.Index)) spot = MiddleOfView();
            return WorldFile.Make(folder, world, File.ReadAllBytes(Path.Combine(folder, "baserom.gba")), NameOfKey, room, spot, playGod.Checked,
                currentRoom != null && room == (currentArea << 8 | currentRoom.Index) ? currentRoom.Phase : 1);
        }

        static bool StartsIn(WorldLayout world, int room) { return world != null && world.StartRoom != null && WorldBuild.KeyOf(world.StartId) == room; }
        bool StartsIn(int room) { return StartsIn(World, room); }

        static string NameOfKey(int key)
        {
            string name;
            return Project.Instance.roomNames.TryGetValue(Tuple.Create(key >> 8, key & 0xFF), out name) && name.Trim(' ', '-') != "" ? name : "Room " + WorldWindow.IdOf(key >> 8, key & 0xFF);
        }

        Point MiddleOfView()
        {
            var middle = mapGridBox.PointToClient(mapPanel.PointToScreen(new Point(mapPanel.ClientSize.Width / 2, mapPanel.ClientSize.Height / 2)));
            float tile = 16 * mapGridBox.Zoom;
            Func<float, int, int> within = (at, size) => Math.Max(0, Math.Min(size - 1, (int)(at / tile)));
            // A room that is smaller than the window starts in its own middle.
            return new Point(mapGridBox.Width < mapPanel.ClientSize.Width ? currentRoom.roomSize.X / 2 : within(middle.X, currentRoom.roomSize.X),
                mapGridBox.Height < mapPanel.ClientSize.Height ? currentRoom.roomSize.Y / 2 : within(middle.Y, currentRoom.roomSize.Y));
        }

        /// <summary>Writes the game into the Play folder of the project. A game without files to pick has a name of its own, so that saves of the whole game stay.</summary>
        string WriteGame(WorldFile.Made game, bool files)
        {
            CloseLastGame();
            var folder = Path.Combine(Path.GetFullPath(Project.Instance.projectPath), "Play");
            Directory.CreateDirectory(folder);
            var name = files ? "Whole game" : "Room";
            for (int i = 1; ; i++)
            {
                var path = Path.Combine(folder, name + (i == 1 ? "" : " " + i) + ".gba");
                try { File.WriteAllBytes(path, game.Game); }
                catch (IOException) when (File.Exists(path) && i < 9) { continue; } // still open in an emulator
                // Some emulators save their state when they close and go on from it, which would show the room from last time.
                if (!files) try { File.Delete(Path.ChangeExtension(path, ".ss0")); } catch (IOException) { }
                return path;
            }
        }

        /// <summary>Closes the emulator from the last Play, and only that one.</summary>
        void CloseLastGame()
        {
            var last = playing;
            playing = null;
            if (last == null) return;
            try
            {
                if (last.HasExited) return;
                last.CloseMainWindow();
                if (last.WaitForExit(2000)) return;
                last.Kill();
                last.WaitForExit(2000);
            }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
            finally { last.Dispose(); }
        }

        void Open(string emulator, string game)
        {
            var words = "\"" + game + "\"";
            var core = Path.Combine(Path.GetDirectoryName(emulator), "cores", "mgba_libretro.dll");
            if (Path.GetFileNameWithoutExtension(emulator).ToLowerInvariant() == "retroarch" && File.Exists(core)) words = "-L \"" + core + "\" " + words;
            playing = Process.Start(new ProcessStartInfo(emulator, words) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(emulator) });
        }

        void TellPlayed(WorldFile.Made game, int room)
        {
            lastNotes = game.Notes;
            var god = playGod.Checked ? " as God" : "";
            playNotes.Enabled = lastNotes.Count > 0;
            if (room >= 0)
            {
                // The rest of the world matters less now. All of it is under "Notes about this game".
                var here = lastNotes.Where(n => n.StartsWith("The start") || n.Contains("left out") && n.Contains(NameOfKey(room))).ToList();
                statusText.Text = "Playing " + game.Start + god + "." + (here.Count == 0 ? "" : " " + here[0] + (here.Count > 1 ? " More under the arrow beside Play." : ""));
            }
            else statusText.Text = "Playing from the start, " + game.Start + god + "." + (lastNotes.Count == 0 ? "" : " " + lastNotes.Count + (lastNotes.Count == 1 ? " note" : " notes") + " about it under the arrow beside Play.");
        }

        void ShowPlayNotes()
        {
            const int most = 25;
            MessageBox.Show(this, string.Join("\n", lastNotes.Take(most)) + (lastNotes.Count > most ? "\n\nand " + (lastNotes.Count - most) + " more" : ""), "Notes about this game");
        }

        void PlayFailed(Exception e)
        {
            CrashReport.Write(e);
            statusText.Text = "Not played.";
            MessageBox.Show(this, "The game didn't open.\n\n" + e.Message, "Play", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        // ---- the emulator

        /// <summary>The program that was picked, or the one that opens .gba files, or mGBA where it is usually installed.</summary>
        static string Emulator()
        {
            var picked = Theme.Setting("emulator");
            if (File.Exists(picked)) return picked;
            var usual = new[] { Environment.GetEnvironmentVariable("ProgramW6432"), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) }
                .Where(f => !string.IsNullOrEmpty(f)).Select(f => Path.Combine(f, "mGBA", "mGBA.exe"));
            return new[] { OpensFiles(".gba") }.Concat(usual).FirstOrDefault(File.Exists);
        }

        string AskEmulator()
        {
            using (var pick = new OpenFileDialog { Filter = "Programs|*.exe|All files|*.*", Title = "Pick your emulator, such as mGBA.exe" })
            {
                var now = Emulator();
                if (now != null) { pick.InitialDirectory = Path.GetDirectoryName(now); pick.FileName = Path.GetFileName(now); }
                if (pick.ShowDialog(this) != DialogResult.OK) return null;
                Theme.Keep("emulator", pick.FileName);
                statusText.Text = "Play opens your game with " + Path.GetFileNameWithoutExtension(pick.FileName) + ".";
                return pick.FileName;
            }
        }

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
        static extern int AssocQueryString(int flags, int what, string of, string verb, StringBuilder answer, ref int size);

        /// <summary>The program that Windows opens such files with, or null.</summary>
        internal static string OpensFiles(string ending)
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return null;
            const int ignoreUnknown = 0x400, executable = 2;
            int size = 1024;
            var answer = new StringBuilder(size);
            if (AssocQueryString(ignoreUnknown, executable, ending, null, answer, ref size) != 0) return null;
            var program = answer.ToString();
            // Without a program of its own, Windows names the window that asks for one. This editor can't play either.
            var not = new[] { "openwith", "rundll32", "explorer", "minishmaker" };
            return not.Contains(Path.GetFileNameWithoutExtension(program).ToLowerInvariant()) ? null : program;
        }
    }
}
