using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace MinishMaker.UI
{
    /// <summary>The Climbable brush. The marks are kept with the World board, and undo treats them as a third layer.</summary>
    public partial class MainWindow
    {
        const int ClimbLayer = 3;
        ToolStripButton climbButton;
        bool unmark; // this stroke takes marks away

        void SetUpClimb()
        {
            climbButton = new ToolStripButton("Climbable")
            {
                CheckOnClick = true, DisplayStyle = ToolStripItemDisplayStyle.Text,
                ToolTipText = "Paint over a wall so that Link can climb it. It turns green, and its picture stays the same.\nIn the game Link turns to the wall, whichever way it faces.\nStart on a green tile to take marks away. The brush size works here too."
            };
            climbButton.CheckedChanged += (s, e) =>
            {
                if (climbButton.Checked)
                {
                    placeButton.Checked = bucketButton.Checked = selectButton.Checked = false;
                    StopPasting();
                    collisionButton.Checked = collisionItems[2].Checked = true;
                    if (currentRoom != null) Board();
                    statusText.Text = "Paint over a wall, up to the ground above it. Start on a mark to take marks away.";
                }
                else statusText.Text = "Drawing is on.";
                mapGridBox.Invalidate();
            };
            foreach (var other in new[] { placeButton, bucketButton, selectButton })
            {
                var button = other;
                button.CheckedChanged += (s, e) => { if (button.Checked) climbButton.Checked = false; };
            }
            toolStrip.Items.Insert(toolStrip.Items.IndexOf(selectButton), climbButton);
        }

        void StartClimbing(Point tile)
        {
            if (!climbButton.Checked) return;
            Board().PlaceRoom(currentArea, currentRoom.Index);
            unmark = ClimbHere().Contains(tile);
        }

        ICollection<Point> ClimbHere()
        {
            return worldWindow == null || currentRoom == null ? new Point[0] : worldWindow.ClimbIn(currentArea, currentRoom.Index);
        }

        /// <summary>The tile at a place, or for the climb layer, 1 if it is marked.</summary>
        int TileNow(int layer, int at)
        {
            if (layer != ClimbLayer) return currentRoom.GetTileData(layer, at * 2);
            int w = currentRoom.roomSize.X;
            return ClimbHere().Contains(new Point(at % w, at / w)) ? 1 : 0;
        }
    }

    public partial class WorldWindow
    {
        public ICollection<Point> ClimbIn(int area, int room)
        {
            HashSet<Point> tiles;
            return world.Climb.TryGetValue(IdOf(area, room), out tiles) ? tiles : (ICollection<Point>)new Point[0];
        }

        public void MarkClimb(int area, int room, IEnumerable<KeyValuePair<Point, bool>> marks)
        {
            Remember();
            string id = IdOf(area, room);
            HashSet<Point> tiles;
            if (!world.Climb.TryGetValue(id, out tiles)) world.Climb[id] = tiles = new HashSet<Point>();
            foreach (var m in marks) if (m.Value) tiles.Add(m.Key); else tiles.Remove(m.Key);
            if (tiles.Count == 0) world.Climb.Remove(id);
            ForgetTints();
            Changed();
        }
    }
}
