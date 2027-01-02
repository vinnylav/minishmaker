using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using System.Drawing;
using MinishMaker.Core;
using MinishMaker.Utilities;
using MinishMaker.Core.ChangeTypes;
using MinishMaker.Properties;


namespace MinishMaker.UI
{
    public partial class MainWindow : Form
    {
        private Project project_;

        private MapManager mapManager_;
        private NewProjectWindow newProjectWindow = null;
        private ChestEditorWindow chestEditor = null;
        private MetaTileEditor metatileEditor = null;
        private AreaEditorWindow areaEditor = null;
        private WarpEditorWindow warpEditor = null;
        private ObjectPlacementEditorWindow objectPlacementEditor = null;
        private RenameDialog renameWindow = null;
        private WorldWindow worldWindow = null;
        private ToolStripMenuItem worldMenuItem, fillRoomMenuItem, cleanPinkMenuItem;

        private Bitmap[] mapLayers;
        private Bitmap[] tileMaps;

        public static Room currentRoom = null;
        public static int currentArea = -1;
        private int selectedTileData = -1;
        private int selectedLayer = 2; //start with bg2
        private Point lastTilePos;
        private ViewLayer viewLayer = ViewLayer.Both;

        struct RepointData
        {
            public int areaIndex;
            public int roomIndex;
            public DataType type;
            public int start;
            public int size;


            public RepointData(int areaIndex, int roomIndex, DataType type, int start, int size)
            {
                this.areaIndex = areaIndex;
                this.roomIndex = roomIndex;
                this.type = type;
                this.start = start;
                this.size = size;
            }
        }


        public enum ViewLayer
        {
            Both,
            Top,
            Bottom
        }

        public MainWindow()
        {
            Theme.Start();
            InitializeComponent();
            worldMenuItem = new ToolStripMenuItem("World", null, (s, e) => OpenWorld()) { ShortcutKeys = Keys.Control | Keys.W };
            windowToolStripMenuItem.DropDownItems.Add(worldMenuItem);
            fillRoomMenuItem = new ToolStripMenuItem("Fill Room With Selected Ground Tile", null, (s, e) => FillRoom());
            editToolStripMenuItem.DropDownItems.Add(fillRoomMenuItem);
            cleanPinkMenuItem = new ToolStripMenuItem("Clean Up Pink Tiles In This Room", null, (s, e) => CleanPink())
            {
                ToolTipText = "Replaces every tile that shows pink in this room, the ones whose colors it does not load, with the ground around it. Ctrl + Z takes it back."
            };
            editToolStripMenuItem.DropDownItems.Add(cleanPinkMenuItem);
            SetUpMix();
            SetUpPlacing();
            SetUpZoom();
            SetUpPaint();
            SetUpDetails();
            SetUpTilePanel();
            SetUpPicker();
            SetUpTileMaker();
            SetUpUpdating();
            SetUpBackups();
            SetUpShell();
            SetUpNewRooms();
            WindowPlaces.Remember(this, "main");
            EnableEditor(false);
            UpdateWindowTitle();
            /*
			var exeFolder = System.IO.Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().GetName().CodeBase).Substring(6);
			if(File.Exists(exeFolder+"/Settings.cfg"))
			{
				var settings = File.ReadLines(exeFolder+"/Settings.cfg").ToList();
				project_ = new Project();

				var romFile = settings.Single(x=>x.Contains("romFile")).Split('=')[1];
				var projectFolder = settings.Single(x=>x.Contains("projectFolder")).Split('=')[1];

				mapGridBox.Image = new Bitmap(1,1); //reset some things on loading a rom
				bottomTileGridBox.Image = new Bitmap(1,1);
				topTileGridBox.Image = new Bitmap(1, 1);
				currentRoom = null;
				currentArea = -1;
				selectedTileData = -1;
				selectedLayer = 2; 
				pendingRomChanges = new List<Change>();
				project_.LoadProject();
				LoadMaps();

				var pName = new DirectoryInfo(projectFolder).Name;
				statusText.Text = "Opened last project: "+pName;
			}
            */
        }

        private void UpdateWindowTitle()
        {
#if DEBUG
            this.Text = $"{ProductName} {AssemblyInfo.GetGitTag()} DEBUG-{AssemblyInfo.GetGitHash()}";
#else
            this.Text = $"{ProductName} {AssemblyInfo.GetGitTag()}";
#endif
        }

        #region MenuBarButtons

        private void NewProjectToolStripMenuItem_Click(object sender, EventArgs e)
        {
            NewProject();
        }

        private void OpenProjectToolStripMenuItem_Click(object sender, EventArgs e)
        {
            OpenProject();
        }

        private void saveProjectToolStripMenuItem_Click(object sender, EventArgs e)
        {
            SaveAllChanges();
        }

        private void BuildProjectToolStripMenuItem_Click(object sender, EventArgs e)
        {
            BuildProject();
        }

        private void ExitButtonClick(object sender, EventArgs e)
        {
            Close();
        }
        private void resizeRoomToolStripMenuItem_Click(object sender, EventArgs e)
        {
            ResizeRoom();
        }

        private void topLayerToolStripMenuItem_Click(object sender, EventArgs e)
        {
            UpdateViewLayer(ViewLayer.Top);
        }

        private void bottomLayerToolStripMenuItem_Click(object sender, EventArgs e)
        {
            UpdateViewLayer(ViewLayer.Bottom);
        }

        private void bothLayersToolStripMenuItem_Click(object sender, EventArgs e)
        {
            UpdateViewLayer(ViewLayer.Both);
        }

        private void chestEditorStripMenuItem_Click(object sender, EventArgs e)
        {
            OpenChestEditor();
        }

        private void metatileEditorToolStripMenuItem_Click(object sender, EventArgs e)
        {
            OpenMetatileEditor();
        }

        private void areaEditorToolStripMenuItem_Click(object sender, EventArgs e)
        {
            OpenAreaEditor();
        }

        private void warpEditorToolStripMenuItem_Click(object sender, EventArgs e)
        {
            OpenWarpEditor();
        }

        private void objectPlacementEditorToolStripMenuItem_Click(object sender, EventArgs e)
        {
            OpenObjectPlacementEditor();
        }

        private void documentationToolStripMenuItem_Click(object sender, EventArgs e)
        {
            try
            {
                System.Diagnostics.Process.Start("https://docs.minishmaker.com/minish-maker/minish-maker");
            }
            catch (Exception exception)
            {
                Console.WriteLine(exception);
            }
        }

        private void AboutButtonClick(object sender, EventArgs e)
        {
            Form aboutWindow = new AboutDialog();
            aboutWindow.Show();
        }
        #endregion

        #region ToolStripButtons

        private void newToolStripButton_Click(object sender, EventArgs e)
        {
            NewProject();
        }

        private void openToolStripButton_Click(object sender, EventArgs e)
        {
            OpenProject();
        }

        private void saveToolStripButton_Click(object sender, EventArgs e)
        {
            SaveAllChanges();
        }
        private void buildToolStripButton_Click(object sender, EventArgs e)
        {
            BuildProject();
        }

        // Seperator

        private void chestToolStripButton_Click(object sender, EventArgs e)
        {
            OpenChestEditor();
        }

        private void metatileToolStripButton_Click(object sender, EventArgs e)
        {
            OpenMetatileEditor();
        }

        private void areaToolStripButton_Click(object sender, EventArgs e)
        {
            OpenAreaEditor();
        }

        private void objectToolStripButton_Click(object sender, EventArgs e)
        {
            OpenObjectPlacementEditor();
        }

        private void warpToolStripButton_Click(object sender, EventArgs e)
        {
            OpenWarpEditor();
        }

        #endregion

        #region OtherInteractions

        // Other interactions
        private void tileTabControl_SelectedIndexChanged(object sender, EventArgs e)
        {
            selectedLayer = tileTabControl.SelectedIndex + 1;
            // The list of a layer that the map hides: show the layer too, so that what is drawn with its tiles can be seen.
            if (currentRoom != null && viewLayer == (selectedLayer == 1 ? ViewLayer.Bottom : ViewLayer.Top)) UpdateViewLayer(ViewLayer.Both);
        }

        private void MainWindow_DragDrop(object sender, DragEventArgs e)
        {

        }
        #endregion

        #region ProjectManagement

        private void NewProject()
        {
            if (newProjectWindow != null)
                return;

            newProjectWindow = new NewProjectWindow();
            newProjectWindow.FormClosed += OnNewProjectWindowClosed;
            newProjectWindow.Show();
            /*
            OpenFileDialog ofd = new OpenFileDialog
            {
                Filter = "GBA ROMs|*.gba|All Files|*.*",
                Title = "Select Base TMC ROM"
            };

            if (ofd.ShowDialog() != DialogResult.OK)
            {
                return;
            }

            try
            {
                ROM_ = new ROM(ofd.FileName);
            }
            catch (Exception e)
            {
                Console.WriteLine(e);
                throw;
            }

            if (ROM.Instance.version.Equals(RegionVersion.None))
            {
                MessageBox.Show("Invalid TMC ROM. Please Open a valid ROM.", "Incorrect ROM", MessageBoxButtons.OK);
                statusText.Text = "Unable to determine ROM.";
                return;
            }

            CommonOpenFileDialog fbd = new CommonOpenFileDialog()
            {

                IsFolderPicker = true,
                Title = "Select a project root folder"
            };

            if (fbd.ShowDialog() != CommonFileDialogResult.Ok)
            {
                return;
            }

            if (project_ == null)
            {
                project_ = new Project();
            }

            project_.sourcePath = ROM.Instance.path;
            var st = "Loaded: " + ROM.Instance.path;

            if (project_.projectPath != null)
            {

                project_.LoadProject();//load first as rooms or areas could be added at some point
                mapGridBox.Image = new Bitmap(1, 1); //reset some things on loading a rom
                bottomTileGridBox.Image = new Bitmap(1, 1);
                topTileGridBox.Image = new Bitmap(1, 1);
                currentRoom = null;
                currentArea = -1;
                selectedTileData = -1;
                selectedLayer = 2;
                pendingRomChanges = new List<Change>();
                LoadMaps();
            }
            else
            {
                st += ", also select a project folder.";
            }

            statusText.Text = st;*/
        }

        private void OnNewProjectWindowClosed(object sender, FormClosedEventArgs e)
        {
            if (newProjectWindow.project != null)
            {
                if (renameWindow != null)
                    renameWindow.Close();

                if (worldWindow != null) // it belongs to the project that was open before
                    worldWindow.Close();

                project_ = newProjectWindow.project;
                if (project_.Loaded)
                {
                    LoadProjectData();
                    EnableEditor(true);
                    statusText.Text = "Created new project: " + project_.projectPath + "/" + project_.projectName + ".mmproj";
                }
                else
                    statusText.Text = "Could not load project.";
            }
            else
                statusText.Text = "Project creation aborted.";
            newProjectWindow = null;
        }

        private void OpenProject()
        {
            OpenFileDialog ofd = new OpenFileDialog
            {
                Filter = "Minish Maker Project|*.mmproj|All Files|*.*",
                Title = "Select Project File"
            };

            if (ofd.ShowDialog() != DialogResult.OK)
            {
                return;
            }

            if (renameWindow != null)
                renameWindow.Close();

            if (chestEditor != null)
                chestEditor.Close();

            if (areaEditor != null)
                areaEditor.Close();

            if (metatileEditor != null)
                metatileEditor.Close();

            if (objectPlacementEditor != null)
                objectPlacementEditor.Close();

            if (warpEditor != null)
                warpEditor.Close();

            if (worldWindow != null)
            {
                worldWindow.Close();
                if (worldWindow != null) // kept open to save first
                    return;
            }

            project_ = new Project(ofd.FileName);

            if (project_.Loaded)
            {
                LoadProjectData();
                EnableEditor(true);
                statusText.Text = "Loaded: " + ofd.FileName;
            }
            else
            {
                statusText.Text = "Project load failed.";
            }
        }

        private void LoadProjectData()
        {
            if (tileMaker != null) tileMaker.Dispose();
            tileMaker = null;
            if (spriteWindow != null) spriteWindow.Close();
            if (spritePanel != null) spritePanel.Forget();
            ForgetAseprite();
            if (stampWindow != null) stampWindow.Close(); // it still saves to the project that it belongs to
            mapGridBox.Image = new Bitmap(1, 1); //reset some things on loading a rom
            bottomTileGridBox.Image = new Bitmap(1, 1);
            topTileGridBox.Image = new Bitmap(1, 1);
            currentRoom = null;
            currentArea = -1;
            ShowOwn();
            selectedTileData = -1;
            selectedLayer = 2;
            LoadMaps();
            FindNeighbors(true);
            StampsForRoom();
            roomTab.Text = "Room";
            ShowWorld(false);
        }

        private void EnableEditor(bool enabled)
        {
            // Enable or disable all components
            saveProjectToolStripMenuItem.Enabled = enabled;
            buildProjectToolStripMenuItem.Enabled = enabled;

            resizeRoomToolStripMenuItem.Enabled = enabled;
            fillRoomMenuItem.Enabled = cleanPinkMenuItem.Enabled = enabled;
            worldMenuItem.Enabled = enabled;

            viewToolStripMenuItem.Enabled = enabled;

            chestEditorStripMenuItem.Enabled = enabled;
            metatileEditorToolStripMenuItem.Enabled = enabled;
            areaEditorToolStripMenuItem.Enabled = enabled;
            objectPlacementEditorToolStripMenuItem.Enabled = enabled;
            warpEditorToolStripMenuItem.Enabled = enabled;

            saveToolStripButton.Enabled = enabled;
            buildToolStripButton.Enabled = enabled;

            chestToolStripButton.Enabled = enabled;
            metatileToolStripButton.Enabled = enabled;
            areaToolStripButton.Enabled = enabled;
            objectPlacementToolStripButton.Enabled = enabled;
            warpToolStripButton.Enabled = enabled;
            ShellEnabled(enabled);
            newRoomButton.Enabled = enabled;
            BackupsEnabled(enabled);
        }

        private void BuildProject()
        {
            if (Project.Instance == null)
            {
                MessageBox.Show("No project loaded!");
                return;
            }
            // TODO check for pending changes before building, and prompt user
            SaveAllChanges();
            if (project_.BuildProject())
            {
                MessageBox.Show("Build Completed!");
                statusText.Text = "Build Completed. Output file: " + project_.projectPath + "\\" + project_.projectName + ".gba";
            }
            else
            {
                MessageBox.Show("There was a problem building the project.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                statusText.Text = "Failed to build project.";
            }
            // TODO check for build completing correctly, probably needs deeper integration with ColorzCore

        }

        #endregion

        private void LoadMaps()
        {
            mapManager_ = new MapManager();

            roomTreeView.Nodes.Clear();
            // Set up room list
            roomTreeView.BeginUpdate();
            int subsection = 0;

            foreach (MapManager.Area area in mapManager_.MapAreas)
            {
                var areaName = "Area " + StringUtil.AsStringHex2(area.Index);
                var areaKey = new Tuple<int, int>(area.Index, -1);

                if (Project.Instance.roomNames.ContainsKey(areaKey))
                {
                    areaName = Project.Instance.roomNames[areaKey];
                }

                var areaNode = roomTreeView.Nodes.Add(areaName);
                areaNode.Name = StringUtil.AsStringHex(area.Index, 1);

                foreach (Room room in area.Rooms)
                {
                    var roomName = "Room " + StringUtil.AsStringHex2(room.Index);
                    var roomKey = new Tuple<int, int>(area.Index, room.Index);

                    if (Project.Instance.roomNames.ContainsKey(roomKey))
                    {
                        roomName = Project.Instance.roomNames[roomKey];
                    }

                    var roomNode = areaNode.Nodes.Add(roomName);
                    roomNode.Name = StringUtil.AsStringHex(room.Index, 1);
                }

                subsection++;
            }

            roomTreeView.EndUpdate();
        }

        private void OpenChestEditor()
        {
            if (chestEditorStripMenuItem.Checked)
            {
                chestEditor.Focus();
                return; // dont open a second one
            }

            chestEditor = new ChestEditorWindow();

            if (currentRoom != null)
            {
                var chestData = currentRoom.GetChestData();
                chestEditor.SetData(chestData);
            }
            chestEditor.FormClosed += new FormClosedEventHandler(OnChestEditorClose);
            chestEditorStripMenuItem.Checked = true;
            WindowPlaces.Remember(chestEditor, "chests");
            chestEditor.Show();
        }

        private void OnChestEditorClose(object sender, FormClosedEventArgs e)
        {
            chestEditor = null;
            chestEditorStripMenuItem.Checked = false;
            HighlightChest(-1, -1);
        }

        private void OnRenameWindowClose(object sender, FormClosedEventArgs e)
        {
            renameWindow = null;
        }

        private void OpenMetatileEditor()
        {
            if (metatileEditorToolStripMenuItem.Checked)
            {
                metatileEditor.Focus();
                return; // dont open a second one
            }

            metatileEditor = new MetaTileEditor();

            if (currentRoom != null)
            {
                metatileEditor.currentArea = currentArea;
                metatileEditor.RedrawTiles(currentRoom);
            }

            metatileEditor.FormClosed += new FormClosedEventHandler(OnMetaTileEditorClose);
            metatileEditor.Changed = area =>
            {
                var editor = metatileEditor;
                metatileEditor = null; // it is up to date itself, and would lose the picked tile
                try { TilesEdited(area); }
                finally { metatileEditor = editor; }
            };
            metatileEditorToolStripMenuItem.Checked = true;
            WindowPlaces.Remember(metatileEditor, "metatiles");
            metatileEditor.Show();
        }

        private void OnMetaTileEditorClose(object sender, FormClosedEventArgs e)
        {
            metatileEditor = null;
            metatileEditorToolStripMenuItem.Checked = false;
        }

        private void OpenAreaEditor()
        {
            if (areaEditorToolStripMenuItem.Checked)
            {
                areaEditor.Focus();
                return;
            }

            areaEditor = new AreaEditorWindow();

            if (currentRoom != null)
            {
                areaEditor.LoadArea(currentArea);
            }

            areaEditor.FormClosed += new FormClosedEventHandler(OnAreaEditorClose);
            areaEditorToolStripMenuItem.Checked = true;
            WindowPlaces.Remember(areaEditor, "areas");
            areaEditor.Show();
        }

        private void OnAreaEditorClose(object sender, FormClosedEventArgs e)
        {
            areaEditor = null;
            areaEditorToolStripMenuItem.Checked = false;
        }

        private void OpenWarpEditor()
        {
            if (warpEditorToolStripMenuItem.Checked)
            {
                warpEditor.Focus();
                return; // dont open a second one
            }

            warpEditor = new WarpEditorWindow();
            warpEditor.FormClosed += new FormClosedEventHandler(OnWarpEditorClose);
            warpEditorToolStripMenuItem.Checked = true;
            WindowPlaces.Remember(warpEditor, "warps");
            warpEditor.Show();
        }

        private void OnWarpEditorClose(object sender, FormClosedEventArgs e)
        {
            warpEditor = null;
            warpEditorToolStripMenuItem.Checked = false;
            HighlightWarp(-1, -1);
        }

        private void OpenObjectPlacementEditor()
        {
            if (objectPlacementEditorToolStripMenuItem.Checked)
            {
                objectPlacementEditor.Focus();
                return; // dont open a second one
            }

            objectPlacementEditor = new ObjectPlacementEditorWindow();
            objectPlacementEditor.FormClosed += new FormClosedEventHandler(OnObjectPlacementEditorClose);
            objectPlacementEditorToolStripMenuItem.Checked = true;
            WindowPlaces.Remember(objectPlacementEditor, "objects");
            objectPlacementEditor.Show();
        }

        private void OnObjectPlacementEditorClose(object sender, FormClosedEventArgs e)
        {
            objectPlacementEditor = null;
            objectPlacementEditorToolStripMenuItem.Checked = false;
            HighlightListObject(-1, -1);
        }

        private void roomTreeView_NodeMouseDoubleClick(object sender, TreeNodeMouseClickEventArgs e)
        {
            if (e.Node.Parent != null)
            {
                Console.WriteLine(e.Node.Parent.Name + " " + e.Node.Name);
                int areaIndex = Convert.ToInt32(e.Node.Parent.Name, 16);
                int roomIndex = Convert.ToInt32(e.Node.Name, 16);
                statusRoomIdText.Text = "Room Id:" + roomIndex.Hex().PadLeft(2, '0'); ;
                statusAreaIdText.Text = "Area Id:" + areaIndex.Hex().PadLeft(2, '0'); ;
                ChangeRoom(areaIndex, roomIndex);
            }
        }

        private void roomTreeView_NodeMouseClick(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right)
            {
                Point ClickPoint = new Point(e.X, e.Y);
                TreeNode ClickNode = roomTreeView.GetNodeAt(ClickPoint);
                if (ClickNode == null) return;
                roomTreeView.SelectedNode = ClickNode;
                // Convert from Tree coordinates to Screen coordinates    
                Point ScreenPoint = roomTreeView.PointToScreen(ClickPoint);
                // Convert from Screen coordinates to Form coordinates    
                Point FormPoint = this.PointToClient(ScreenPoint);
                // Show context menu   
                nodeContextMenu.Show(ScreenPoint);
            }
        }

        private void RoomRenameContext(TreeNode node)
        {
            if (renameWindow == null)
            {
                renameWindow = new RenameDialog();
                renameWindow.FormClosed += new FormClosedEventHandler(OnRenameWindowClose);
                renameWindow.Show();
            }

            var room = -1;
            var area = -1;
            var areaName = "";
            var roomName = "";
            if (node.Parent != null)
            {
                area = Convert.ToInt32(node.Parent.Name, 16);
                room = Convert.ToInt32(node.Name, 16);
                areaName = node.Parent.Text;
                roomName = node.Text;
            }
            else
            {
                area = Convert.ToInt32(node.Name, 16);
                areaName = node.Text;
            }

            renameWindow.SetTarget(area, room, areaName, roomName);
        }

        public void ChangeNodeName(string areaNodeName, string newAreaName, string roomNodeName, string newRoomName)
        {
            TreeNode parentNode = null;
            foreach (TreeNode node in roomTreeView.Nodes)
            {
                if (node.Name == areaNodeName)
                {
                    parentNode = node;
                    node.Text = newAreaName;
                    break;
                }
            }

            if (newRoomName == "")
                return;

            foreach (TreeNode node in parentNode.Nodes)
            {
                if (node.Name == roomNodeName)
                {
                    node.Text = newRoomName;
                    break;
                }
            }

        }
        public Bitmap OverlayImage(Bitmap baseImage, Bitmap overlay)
        {
            Bitmap finalImage = new Bitmap(baseImage.Width, baseImage.Height);

            using (Graphics g = Graphics.FromImage(finalImage))
            {
                //set background color
                g.Clear(Color.Black);

                g.DrawImage(baseImage, new Rectangle(0, 0, baseImage.Width, baseImage.Height));
                g.DrawImage(overlay, new Rectangle(0, 0, baseImage.Width, baseImage.Height));
            }
            //Draw the final image in the gridBox
            return finalImage;
        }

        private Room FindRoom(int areaIndex, int roomIndex)
        {
            int foundIndex = 0;

            for (int i = 0; i < mapManager_.MapAreas.Count; i++)
            {
                if (mapManager_.MapAreas[i].Index == areaIndex)
                {
                    foundIndex = i;
                    break;
                }
                if (i == mapManager_.MapAreas.Count - 1)
                {
                    throw new Exception("Could not find any area with index: " + areaIndex.Hex());
                }
            }

            var area = mapManager_.MapAreas[foundIndex];
            for (int j = 0; j < area.Rooms.Count(); j++)
            {
                if (area.Rooms[j].Index == roomIndex)
                {
                    foundIndex = j;
                    break;
                }
                if (j == area.Rooms.Count - 1)
                {
                    throw new Exception("Could not find any room with index: " + roomIndex.Hex() + " in area: " + areaIndex.Hex());
                }
            }

            return area.Rooms[foundIndex];
        }

        private void SaveAllChanges()
        {
            if (Project.Instance == null)
                return;

            SaveQuietly();

            MessageBox.Show("Project Saved");
        }

        public void SaveQuietly()
        {
            NumberChests();
            if (worldWindow != null)
                worldWindow.SaveIfChanged();
            Project.Instance.StartSave();
            Project.Instance.Save();
            Project.Instance.EndSave();

            Project.Instance.CreateProjectFile();
        }

        public WorldWindow OpenWorld()
        {
            if (Project.Instance == null || !Project.Instance.Loaded)
                return null;
            if (worldWindow == null) MakeWorld();
            if (ownWorldItem.Checked) worldWindow.Activate(); else ShowWorld(true);
            return worldWindow;
        }

        /// <summary>Covers the whole room with the tile picked in the bottom layer, and empties the top layer.</summary>
        private void FillRoom()
        {
            if (currentRoom == null)
                return;
            if (bottomTileGridBox.SelectedIndex < 0 || selectedLayer != 2)
            {
                Notify("Pick a ground tile in the bottom layer first.", "Fill Room");
                return;
            }
            if (MessageBox.Show("Replace everything drawn in this room?", "Fill Room", MessageBoxButtons.OKCancel) == DialogResult.OK)
                FillRoomWith(bottomTileGridBox.SelectedIndex);
        }

        public void FillRoomWith(int tile)
        {
            ShowOwn();
            EndStroke();
            BeginStroke();
            for (int i = 0; i < currentRoom.roomSize.X * currentRoom.roomSize.Y; i++)
            {
                if (currentRoom.Bg2Exists)
                    currentRoom.SetTileData(2, i * 2, tile);
                if (currentRoom.Bg1Exists)
                    currentRoom.SetTileData(1, i * 2, 0);
            }
            if (currentRoom.Bg2Exists)
                Project.Instance.AddPendingChange(currentRoom.DrawingChange(2));
            if (currentRoom.Bg1Exists)
                Project.Instance.AddPendingChange(currentRoom.DrawingChange(1));
            mapLayers = currentRoom.DrawRoom(currentArea, true, true);
            UpdateViewLayer(viewLayer);
            EndStroke();
        }

        public void HighlightChest(int tileX, int tileY)
        {
            mapGridBox.chestHighlightPoint = new Point(tileX, tileY);
            mapGridBox.Invalidate();
        }

        public void HighlightListObject(int pixelX, int pixelY)
        {
            mapGridBox.listObjectHighlightPoint = new Point(pixelX, pixelY);
            mapGridBox.Invalidate();
        }

        public void HighlightWarp(int pixelX, int pixelY)
        {
            mapGridBox.warpHighlightPoint = new Point(pixelX, pixelY);
            mapGridBox.Invalidate();
        }

        private void UpdateViewLayer(ViewLayer layer)
        {
            if (currentRoom == null)
                return;

            switch (layer)
            {
                case ViewLayer.Both:
                    mapGridBox.Image = OverlayImage(SeenLayers[1], SeenLayers[0]);
                    viewLayer = ViewLayer.Both;
                    break;
                case ViewLayer.Top:
                    mapGridBox.Image = SeenLayers[0];
                    viewLayer = ViewLayer.Top; // before the list, which would bring back both layers
                    tileTabControl.SelectedIndex = 0;
                    selectedTileData = topTileGridBox.SelectedIndex;
                    break;
                case ViewLayer.Bottom:
                    mapGridBox.Image = SeenLayers[1];
                    viewLayer = ViewLayer.Bottom; // before the list, which would bring back both layers
                    tileTabControl.SelectedIndex = 1;
                    selectedTileData = bottomTileGridBox.SelectedIndex;
                    break;
            }
            SyncLayers();
            if (neighbors.Count > 0) mapPanel.Invalidate();
        }

        private void discardRoomChangesToolStripMenuItem_Click(object sender, EventArgs e)
        {
            //TODO
        }

        #region MapInteraction
        /// <summary>Picks up a tile of the map to draw with.</summary>
        void TakeTile(int at)
        {
            var tsTileWidth = tileMaps[0].Width / 16;
            selectedTileData = SeenRoom.GetTileData(selectedLayer, at * 2);//*2 as each tile is 2 bytes
            mapGridBox.SelectedIndex = at;
            var newX = selectedTileData % tsTileWidth;
            var newY = (selectedTileData - newX) / tsTileWidth;
            // bad practice, entire map selection functions could do with refactor like the tile selection
            if (selectedLayer == 2)
            {
                bottomTileGridBox.SelectedIndex = selectedTileData;
            }
            else
            {
                topTileGridBox.SelectedIndex = selectedTileData;
            }
        }

        private void mapGridBox_MouseDown(object sender, MouseEventArgs e)
        {
            if (currentRoom == null)
                return;

            if (RoughOn && !moveSketchButton.Checked)
            {
                TryPlace(() => PressRough(mapGridBox, e));
                return;
            }

            if (ShowsOriginal)
            {
                if (!PressSketch(e)) PressOriginal(e.Button);
                return;
            }

            if (PressSketch(e) || PlaceClick(e) || SelectClick(e.Button))
                return;

            if (HoverTile() == null) // the mouse is not on a tile
                return;

            lastTilePos = mapGridBox.GetIndexPoint(mapGridBox.HoverIndex);

            if (e.Button == MouseButtons.Right)
            {
                TakeTile(mapGridBox.HoverIndex);
            }
            else if (e.Button == MouseButtons.Left)
            {
                if (selectedTileData == -1 && !climbButton.Checked) //no selected tile, nothing to paste
                {
                    statusText.Text = "Pick a tile first: click one in the tile list, or right-click one on the map.";
                    return;
                }
                if (mapGridBox.HoverIndex < 0)
                    return;

                StartPaint(new Point(mapGridBox.HoverIndex % currentRoom.roomSize.X, mapGridBox.HoverIndex / currentRoom.roomSize.X));
            }
        }

        private void mapGridBox_MouseMove(object sender, MouseEventArgs e)
        {
            if (currentRoom == null)
                return;

            if (DragSketch(e))
                return;

            var xspot = mapGridBox.HoverIndex % SeenRoom.roomSize.X;
            var yspot = mapGridBox.HoverIndex / SeenRoom.roomSize.X;
            statusXposText.Text = "X:" + xspot.Hex().PadLeft(2, '0');
            statusYposText.Text = "Y:" + yspot.Hex().PadLeft(2, '0');

            if (e.Button == MouseButtons.Left && !RoughOn && !placeClick && mapGridBox.HoverIndex >= 0)
            {
                var currentPos = mapGridBox.GetIndexPoint(mapGridBox.HoverIndex);

                if (!lastTilePos.Equals(currentPos))
                {
                    if (SelectDrag(new Point(xspot, yspot)))
                    {
                        lastTilePos = currentPos;
                        return;
                    }

                    if (ShowsOriginal)
                        return;

                    if (selectedTileData == -1 && !climbButton.Checked) //no selected tile, nothing to paste
                        return;

                    lastTilePos = currentPos;
                    mapGridBox.SelectedIndex = mapGridBox.HoverIndex;

                    DragPaint(new Point(xspot, yspot));
                }
            }
        }
        #endregion

        #region TilesetInteraction	  
        private void bottomTileGridBox_MouseDown(object sender, MouseEventArgs e)
        {
            if (currentRoom == null)
                return;

            if (bottomTileGridBox.HoverIndex < 0) return; // a gap in the list
            bottomTileGridBox.SelectedIndex = bottomTileGridBox.HoverIndex;
            selectedLayer = 2;
            selectedTileData = bottomTileGridBox.SelectedIndex;
        }

        private void topTileGridBox_MouseDown(object sender, MouseEventArgs e)
        {
            if (currentRoom == null)
                return;

            if (topTileGridBox.HoverIndex < 0) return; // a gap in the list
            topTileGridBox.SelectedIndex = topTileGridBox.HoverIndex;
            selectedLayer = 1;
            selectedTileData = topTileGridBox.SelectedIndex;
        }
        #endregion

        public void Notify(string info, string title)
        {
            MessageBox.Show(info, title, MessageBoxButtons.OK);
        }

        private void RenameToolStripMenuItem_Click(object sender, EventArgs e)
        {
            var node = roomTreeView.SelectedNode;
            RoomRenameContext(node);
        }

        public void ChangeRoom(int areaId, int roomId)
        {
            statusRoomIdText.Text = "Room Id:" + roomId.Hex().PadLeft(2, '0');
            statusAreaIdText.Text = "Area Id:" + areaId.Hex().PadLeft(2, '0');

            FinishDetails();
            var isDifferentArea = currentArea != areaId;
            var room = FindRoom(areaId, roomId);
            if (room != currentRoom) room.ShowPhase(1);

            try
            {
                mapLayers = room.DrawRoom(areaId, true, true);
            }
            catch (PaletteException exception)
            {
                Notify(exception.Message, "Invalid Room");
                statusText.Text = "Room load aborted.";
                return;
            }

            currentArea = areaId;
            currentRoom = room;
            NameRoomTab();
            FindPhases();
            ShowWorld(false);

            selectedTileData = -1;
            viewLayer = ViewLayer.Both; // a newly opened room shows both layers
            SyncLayers();
            tileTabControl.SelectedIndex = 1; // Reset to bg2

            //0= bg1 (treetops and such)
            //1= bg2 (flooring)
            LoadOriginal();
            mapGridBox.Image = OverlayImage(SeenLayers[1], SeenLayers[0]);
            tileMaps = room.DrawTilesetImages(16, currentArea);
            FindNeighbors(true);
            NewTileLists();
            StampsForRoom();
            SyncTools(); // what the tools can draw depends on the room

            mapGridBox.Selectable = true;
            mapGridBox.SelectedIndex = -1;
            bottomTileGridBox.Selectable = true;
            topTileGridBox.Selectable = true;

            if (chestEditor != null)
            {
                var chestData = currentRoom.GetChestData();
                chestEditor.SetData(chestData);
            }

            if (metatileEditor != null)
            {
                metatileEditor.currentArea = currentArea;
                metatileEditor.RedrawTiles(currentRoom);
            }

            if (tileMaker != null)
            {
                if (currentRoom.GroundIsPicture) tileMaker.Enabled = false;
                else { tileMaker.Enabled = true; tileMaker.ShowRoom(currentArea, currentRoom); }
            }

            if (areaEditor != null && isDifferentArea)//still in the same area? dont reload
            {
                areaEditor.LoadArea(areaId);
            }

            /*if(enemyPlacementEditor != null)
            {
            	enemyPlacementEditor.LoadData();
            }*/

            if (warpEditor != null)
            {
                warpEditor.LoadData();
            }

            if (objectPlacementEditor != null)
            {
                objectPlacementEditor.LoadData();
            }
            if (currentRoom.GroundIsPicture) statusText.Text = "This house is one picture, so nothing can be drawn in it. Things can still be placed.";
            ShowDetailPanel();
        }

        public bool RoomExists(int areaId, int roomId)
        {
            try
            {
                FindRoom(areaId, roomId);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private void ResizeRoom()
        {
            if (currentRoom == null)
                return;

            using (var dimPrompt = new ResizeRoomDialog(currentRoom.roomSize))
            {
                if (dimPrompt.ShowDialog() != DialogResult.OK)
                {
                    return;
                }

                var dimensions = dimPrompt.GetDims();

                if (dimensions.X == currentRoom.roomSize.X && dimensions.Y == currentRoom.roomSize.Y)// no changes
                    return;

                //if above minimum
                if (dimensions.X < 15 || dimensions.Y < 10)
                {
                    Notify("Make sure the room is at least 15 by 10.", "Invalid room size");
                    return;
                }

                if (dimensions.X > 63 || dimensions.Y > 63)
                {
                    Notify("Make sure the room is at most 63 by 63.", "Invalid room size");
                    return;
                }

                ShowOwn();
                currentRoom.ResizeRoom(currentArea, dimensions.X, dimensions.Y);
                mapLayers = currentRoom.DrawRoom(currentArea, true, true);
                UpdateViewLayer(viewLayer);
                FindNeighbors(false);
            }
        }
    }
}
