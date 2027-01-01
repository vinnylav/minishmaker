using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MinishMaker.Core;
using MinishMaker.Core.ChangeTypes;

namespace MinishMaker.UI
{
    /// <summary>
    /// Edit > "Combine Tiles": the rooms of one area get the tiles of another, as far as the game has room for them (see MixedTiles).
    /// The same command takes them apart again.
    /// </summary>
    public partial class MainWindow
    {
        const int MineArea = 0x10, GleerokArea = 0x51, FairyArea = 0x29, ShrineArea = 0x48;
        const string AddedTiles = "Added from the other room";

        /// <summary>One entry of the menu: which rooms get other tiles, and how to call them.</summary>
        class MixChoice
        {
            public string Title, Tip, Done, Note, Button;
            /// <summary>The areas that get tiles. MixedTiles knows from where, and whether it is for one room only.</summary>
            public int[] Areas;
        }

        static readonly MixChoice[] MixChoices =
        {
            new MixChoice
            {
                Title = "Mine And Gleerok", Areas = new[] { MineArea, GleerokArea }, Done = "The Mine and Gleerok now have each other's tiles.",
                Tip = "Gives the Mine (10) and the Gleerok room (51) each other's tiles, as many as the game can show.\nWhat is drawn there keeps its look. Click again to take them apart.",
                Note = "Nothing is added yet: the Mine and Gleerok still have only their own tiles.", Button = "Combine Mine and Gleerok tiles"
            },
            new MixChoice
            {
                Title = "Crenel Bombs And Deepwood Shrine", Areas = new[] { FairyArea }, Done = "Crenel Bombs now has Deepwood Shrine's tiles too, with the floor in Crenel Bombs' color.",
                Tip = "Gives the Crenel Bombs fountain (29-02) the tiles of Deepwood Shrine (48), as many as the game can show.\nWhat is drawn there keeps its look, and Deepwood Shrine stays as it is. Click again to take them apart.",
                Note = "Nothing is added yet: Crenel Bombs still has only its own tiles.", Button = "Add Deepwood Shrine's tiles"
            },
        };

        static string AreaName(int area) { return area == MineArea ? "the Mine" : area == GleerokArea ? "the Gleerok room" : area == ShrineArea ? "Deepwood Shrine" : "Crenel Bombs"; }

        ToolStripMenuItem mixMenuItem;

        void SetUpMix()
        {
            mixMenuItem = new ToolStripMenuItem("Combine Tiles");
            foreach (var choice in MixChoices) mixMenuItem.DropDownItems.Add(new ToolStripMenuItem(choice.Title, null, (s, e) => ToggleMix(choice)) { ToolTipText = choice.Tip, Tag = choice });
            editToolStripMenuItem.DropDownItems.Add(mixMenuItem);
            editToolStripMenuItem.DropDownOpening += (s, e) =>
            {
                mixMenuItem.Enabled = Project.Instance != null && MapManager.Instance != null;
                foreach (ToolStripMenuItem item in mixMenuItem.DropDownItems) item.Checked = mixMenuItem.Enabled && Mixed((MixChoice)item.Tag);
            };
        }

        static bool Mixed(MixChoice choice) { return choice.Areas.Any(a => MapManager.Instance.MixOf(a) != null); }

        /// <summary>The choice that gives this room other tiles, or null.</summary>
        static MixChoice ChoiceFor(int area, Room room)
        {
            return room == null || MixedTiles.PartnerOf(area, room.Index) < 0 ? null : MixChoices.FirstOrDefault(c => c.Areas.Contains(area));
        }

        void ToggleMix(MixChoice choice)
        {
            if (Project.Instance == null || MapManager.Instance == null) return;
            ShowOwn();
            EndStroke();
            if (Mixed(choice))
            {
                int used = choice.Areas.Sum(a => AddedInUse(a, false));
                if (used > 0 && MessageBox.Show(used + (used == 1 ? " place uses" : " places use") + " a tile from the other room. Taking the tiles apart puts plain ground there, and that can't be undone with Ctrl + Z. Go on?",
                    "Take the tiles apart", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
                Unmix(choice);
                statusText.Text = choice.Areas.Length > 1 ? "The Mine and Gleerok have their own tiles again." : "Crenel Bombs has only its own tiles again.";
                return;
            }
            var was = Cursor;
            Cursor = Cursors.WaitCursor;
            List<string> report;
            try { report = Mix(choice); }
            catch (InvalidOperationException ex) { Notify(ex.Message + " Nothing was changed.", "Combine tiles"); return; }
            finally { Cursor = was; }
            statusText.Text = choice.Done + " In the tile list, Find > \"" + AddedTiles + "\" shows the new ones.";
            Notify(choice.Done + " Find > \"" + AddedTiles + "\" above the tile list shows the new ones.\n\n"
                + (report.Count == 0 ? "Everything fit." : "The game can't show all of them at once. Left out:\n" + string.Join("\n", report)), "Combine tiles");
        }

        /// <summary>Combines the tiles of a choice, and says what did not fit.</summary>
        List<string> Mix(MixChoice choice)
        {
            var made = new List<MixedTiles>();
            foreach (int area in choice.Areas)
            {
                int room = MixedTiles.OnlyRoomOf(area);
                made.Add(MixedTiles.Make(area, Room.Unmixed(area, Math.Max(0, room)), Room.Unmixed(MixedTiles.PartnerOf(area), 0), DrawnIn(area)));
            }
            foreach (var m in made) SetMix(m.Area, m);
            MixChanged(choice);
            return made.SelectMany(m => m.Report.Select(r => (made.Count > 1 ? "In " + AreaName(m.Area) + ": " : "") + r)).ToList();
        }

        void Unmix(MixChoice choice)
        {
            foreach (int area in choice.Areas) { AddedInUse(area, true); SetMix(area, null); }
            MixChanged(choice);
        }

        static void SetMix(int area, MixedTiles mix)
        {
            MapManager.Instance.SetMix(area, mix);
            Project.Instance.AddPendingChange(new MixedTilesChange(area));
        }

        /// <summary>The rooms of an area that can have mixed tiles.</summary>
        static IEnumerable<Room> LoadedRooms(int area)
        {
            foreach (var room in MapManager.Instance.MapAreas.Where(a => a.Index == area).SelectMany(a => a.Rooms).Where(r => MixedTiles.PartnerOf(area, r.Index) >= 0))
            {
                if (!room.Loaded) room.LoadRoom(area);
                yield return room;
            }
        }

        /// <summary>Every room of an area, once for each of its phases, with that phase in front.</summary>
        static IEnumerable<Room> AllDrawings(int area)
        {
            foreach (var room in LoadedRooms(area))
                for (int phase = 1; phase <= WorldLayout.MostPhases; phase++)
                    if (phase == 1 || Project.Instance.IsChanged(area, room.Index, PhaseDataChange.TypeOf(phase, 1)) || Project.Instance.IsChanged(area, room.Index, PhaseDataChange.TypeOf(phase, 2)))
                        using (room.InPhase(phase)) yield return room;
        }

        /// <summary>The tiles in use in an area's rooms as they are now, by layer.</summary>
        static HashSet<int>[] DrawnIn(int area)
        {
            var found = new[] { new HashSet<int>(), new HashSet<int>() };
            foreach (var room in AllDrawings(area))
                for (int layer = 1; layer <= 2; layer++)
                    if (layer == 1 ? room.Bg1Exists : room.Bg2Exists)
                        for (int i = 0; i < room.roomSize.X * room.roomSize.Y; i++) found[layer - 1].Add(room.GetTileData(layer, i * 2));
            return found;
        }

        /// <summary>Counts the places that use a tile from the other area, and on request puts the room's commonest own ground there.</summary>
        static int AddedInUse(int area, bool replace)
        {
            var mix = MapManager.Instance.MixOf(area);
            int count = 0;
            if (mix == null) return 0;
            foreach (var room in AllDrawings(area))
                for (int layer = 1; layer <= 2; layer++)
                {
                    if (!(layer == 1 ? room.Bg1Exists : room.Bg2Exists)) continue;
                    var tiles = Enumerable.Range(0, room.roomSize.X * room.roomSize.Y).Select(i => room.GetTileData(layer, i * 2)).ToArray();
                    Func<int, bool> added = t => t >= 0 && t < MixedTiles.Tiles && mix.Origin[layer - 1][t] != 0;
                    int here = tiles.Count(added);
                    count += here;
                    if (!replace || here == 0) continue;
                    int ground = layer == 1 ? 0 : tiles.Where(t => !added(t)).GroupBy(t => t).OrderByDescending(g => g.Count()).Select(g => g.Key).DefaultIfEmpty(PlainGround(mix)).First();
                    for (int i = 0; i < tiles.Length; i++) if (added(tiles[i])) room.SetTileData(layer, i * 2, ground);
                    Project.Instance.AddPendingChange(room.DrawingChange(layer));
                }
            return count;
        }

        static int PlainGround(MixedTiles mix) { return Enumerable.Range(1, MixedTiles.Tiles - 1).First(t => mix.Origin[1][t] == 0 && mix.Types[1][t] < 0x3B4); }

        /// <summary>Everything that keeps pictures of tiles draws them again.</summary>
        void MixChanged(MixChoice choice)
        {
            AutoTiles.Forget();
            foreach (int area in choice.Areas)
                foreach (var key in histories.Keys.Where(k => k.StartsWith(area + "-")).ToList()) histories.Remove(key); // old steps may use tiles that are gone
            if (worldWindow != null) worldWindow.TilesChanged(choice.Areas);
            StopPasting();
            if (currentRoom == null || !choice.Areas.Contains(currentArea) || MixedTiles.PartnerOf(currentArea, currentRoom.Index) < 0) { if (currentRoom != null) FindNeighbors(true); return; }
            bool world = WorldShowing;
            ChangeRoom(currentArea, currentRoom.Index);
            if (world) ShowWorld(true);
        }

        /// <summary>
        /// A wall or lava on the top layer does not stop Link by itself, so its ground tile goes under it.
        /// Where the top layer is the floor, as in the Gleerok room, an added bottom tile gets a see-through one over it.
        /// </summary>
        IEnumerable<Stroke.Cell> WithGround(IEnumerable<Stroke.Cell> cells)
        {
            var mix = currentRoom.Mix;
            var all = cells.ToList();
            if (mix == null) return all;
            var given = new HashSet<int>(all.Where(c => c.Layer == 2).Select(c => c.At));
            all.AddRange(all.Where(c => c.Layer == 1 && c.New > 0 && c.New < MixedTiles.Tiles && mix.Under[c.New] != 0 && !given.Contains(c.At))
                .Select(c => new Stroke.Cell { Layer = 2, At = c.At, New = mix.Under[c.New] }).ToList());
            given = new HashSet<int>(all.Where(c => c.Layer == 1).Select(c => c.At));
            all.AddRange(all.Where(c => c.Layer == 2 && c.New > 0 && c.New < MixedTiles.Tiles && mix.Over[c.New] != 0 && !given.Contains(c.At))
                .Select(c => new Stroke.Cell { Layer = 1, At = c.At, New = mix.Over[c.New] }).ToList());
            return all;
        }

        static bool IsAdded(MixedTiles mix, int layer, int tile) { return tile > 0 && tile < MixedTiles.Tiles && mix.Origin[layer - 1][tile] > 0 && mix.Origin[layer - 1][tile] < 0x2000; }

        // ---- Find > "Added from the other room"

        Panel addedNote;
        Label addedText;
        Button addedButton;
        bool listsAdded; // the lists show only the added tiles now

        bool OnlyAdded { get { return pickerFind != null && (string)pickerFind.SelectedItem == AddedTiles && currentRoom != null && currentRoom.Mix != null; } }

        /// <summary>A note above the tile lists. It says what they show, or offers to combine the two rooms.</summary>
        void SetUpAddedNote()
        {
            addedText = new Label { Dock = DockStyle.Fill, Padding = new Padding(6, 4, 6, 4) };
            addedButton = new Button { Dock = DockStyle.Bottom, Height = 28 };
            addedButton.Click += (s, e) => { if (OnlyAdded) pickerFind.SelectedIndex = 0; else { var choice = ChoiceFor(currentArea, currentRoom); if (choice != null) ToggleMix(choice); } };
            addedNote = new Panel { Dock = DockStyle.Top, Visible = false };
            addedNote.Controls.Add(addedText);
            addedNote.Controls.Add(addedButton);
            tilePanel.Controls.Add(addedNote);
            tilePanel.Controls.SetChildIndex(addedNote, 1); // under the bar with Find
            tilePanel.SizeChanged += (s, e) => { if (addedNote.Visible) SizeAddedNote(); };
        }

        void ShowAddedNote()
        {
            if (addedNote == null) return;
            bool on = pickerFind.SelectedItem as string == AddedTiles && currentRoom != null && pickerBar.Visible;
            if (on)
            {
                var mix = currentRoom.Mix;
                var choice = ChoiceFor(currentArea, currentRoom);
                if (mix != null)
                {
                    Func<int, int> count = layer => Enumerable.Range(1, MixedTiles.Tiles - 1).Count(t => IsAdded(mix, layer, t));
                    addedText.Text = "Only the tiles from " + AreaName(mix.From) + " are listed: " + count(1) + " in Top Tiles and " + count(2) + " in Bottom Tiles.";
                    addedButton.Text = "Show all tiles";
                }
                else if (choice != null)
                {
                    addedText.Text = choice.Note;
                    addedButton.Text = choice.Button;
                }
                else addedText.Text = "Only the Mine (10), the Gleerok room (51) and Crenel Bombs (29-02) can have tiles from another room. Open one of them to see the added ones.";
                addedButton.Visible = mix != null || choice != null;
                SizeAddedNote();
            }
            addedNote.Visible = on;
        }

        void SizeAddedNote()
        {
            int wide = Math.Max(60, tilePanel.ClientSize.Width - 12);
            int text = TextRenderer.MeasureText(addedText.Text, addedText.Font, new Size(wide, 0), TextFormatFlags.WordBreak).Height + 12;
            addedNote.Height = text + (ChoiceFor(currentArea, currentRoom) != null ? addedButton.Height : 0);
        }
    }

    public partial class WorldWindow
    {
        /// <summary>These areas have other tiles now, so their rooms are drawn again.</summary>
        internal void TilesChanged(params int[] areas)
        {
            foreach (var id in pictures.Keys.Where(k => areas.Contains(Convert.ToInt32(k.Substring(0, 2), 16))).ToList()) pictures.Remove(id);
            ForgetTints();
            ForgetOriginals();
            WalkIsOld();
            shrinks.Clear();
            walls.Clear();
            RefreshRooms();
        }
    }
}
