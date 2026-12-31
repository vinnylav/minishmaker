using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MinishMaker.Core;

namespace MinishMaker.UI
{
    /// <summary>
    /// The list of everything that can be placed, in the Things tab while nothing on the map is picked. Pick something and click the map.
    /// The menu of a tile (see PlaceMenu) has the same things: add a new kind in both.
    /// </summary>
    public partial class MainWindow
    {
        class Offer
        {
            public string Group, Name;
            public Action<Point> Put;
            public bool Once; // it is done after one click
        }

        TreeView thingTree;
        TextBox thingFind;
        Panel thingListPanel;
        Button allThings;
        List<Offer> offers;
        Action<Point> armed; // what the next click on the map places

        void SetUpThingList(Control page)
        {
            thingListPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(8, 4, 8, 4) };
            thingTree = new TreeView { Dock = DockStyle.Fill, HideSelection = false, ItemHeight = 24, FullRowSelect = true, ShowLines = false };
            thingFind = new TextBox { Dock = DockStyle.Top };
            thingFind.TextChanged += (s, e) => FillThingTree();
            thingTree.AfterSelect += (s, e) => Arm(e.Node.Tag as Offer);
            thingListPanel.Controls.Add(thingTree);
            thingListPanel.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 6 });
            thingListPanel.Controls.Add(thingFind);
            thingListPanel.Controls.Add(new Label { Text = "Pick a thing, then click the map. Type to find one:", Dock = DockStyle.Top, Height = 24, TextAlign = ContentAlignment.MiddleLeft });
            allThings = new Button { Text = "All things", Dock = DockStyle.Top, Height = 28 };
            allThings.Click += (s, e) => { FinishDetails(); detailTile = null; ShowDetails(); };
            page.Controls.Add(allThings);
            page.Controls.Add(thingListPanel);
            thingListPanel.BringToFront(); // laid out last
            offers = Offers().ToList();
            offered = ItemsNow();
            FillThingTree();
            placeButton.CheckedChanged += (s, e) => { if (!placeButton.Checked) Arm(null); };
        }

        IEnumerable<Offer> Offers()
        {
            foreach (var g in ChestItems)
                foreach (var i in g.Value) { var item = i; yield return new Offer { Group = "Chest with something in it", Name = Words(i), Put = t => PutChest(t, item) }; }
            foreach (var p in People.All) { var look = p; yield return new Offer { Group = "Characters: " + p.Group, Name = p.Name, Put = t => PutStory(t, "person", s => s["look"] = look.Id) }; }
            foreach (var q in Thing.Story.Where(q => q.Group != ""))
                foreach (var w in Thing.Ways(q))
                {
                    var id = q.Id;
                    var way = w;
                    yield return new Offer
                    {
                        Group = Thing.StoryGroups[q.Group],
                        Name = way.Key, Put = t => PutStory(t, id, way.Value)
                    };
                }
            foreach (var q in Thing.Pieces) { var piece = q; yield return new Offer { Group = "Minigame pieces", Name = q.Value, Put = t => PutStory(t, "game-piece", s => s["piece"] = piece.Key) }; }
            yield return new Offer { Group = "Shops", Name = "Character who sells or trades", Put = t => PutStory(t, "person", s => { s["look"] = "stockwell"; if (!WorldLayout.Trades(s)) { s["sells"] = QuestFields.First; s["price"] = "10"; } }) };
            foreach (var q in Thing.All)
            {
                var thing = q;
                yield return new Offer
                {
                    Group = (q.Enemy ? "Enemies: " : "Objects: ") + q.Group, Name = q.Name,
                    Put = t => { Board().PutThing(currentArea, currentRoom.Index, t, thing); statusText.Text = thing.Name + " placed."; }
                };
            }
            const string ways = "Entrances, the start and cutscenes";
            yield return new Offer { Group = ways, Name = "Entrance or teleport", Once = true, Put = t => { Board(); BeginLink(t, false); } };
            yield return new Offer { Group = ways, Name = "Beam ring", Once = true, Put = t => { Board(); BeginLink(t, true); } };
            yield return new Offer { Group = ways, Name = "Where the game starts", Once = true, Put = t => { Board().StartAt(currentArea, currentRoom.Index, t); statusText.Text = "The game starts here now."; } };
            yield return new Offer { Group = ways, Name = "The hat", Once = true, Put = t => { Board().CapAt(currentArea, currentRoom.Index, t); statusText.Text = "The hat is here. Link starts without it."; } };
            yield return new Offer { Group = ways, Name = "A cutscene that starts here", Once = true, Put = t => NewScene(t) };
        }

        string offered; // the items that the list was made with

        static string ItemsNow() { var w = Thing.World(); return w == null ? "" : string.Join("\n", w.Items.Select(i => i.Key + " " + i.Name)); }

        /// <summary>The list has the items of this world too, so it follows them.</summary>
        void RefreshOffers()
        {
            if (offered == ItemsNow()) return;
            offered = ItemsNow();
            offers = Offers().ToList();
            FillThingTree();
        }

        void FillThingTree()
        {
            var words = thingFind.Text.Trim();
            Arm(null);
            thingTree.BeginUpdate();
            thingTree.Nodes.Clear();
            foreach (var g in offers.Where(o => (o.Group + " " + o.Name).IndexOf(words, StringComparison.OrdinalIgnoreCase) >= 0).GroupBy(o => o.Group))
                thingTree.Nodes.Add(new TreeNode(g.Key, g.Select(o => new TreeNode(o.Name) { Tag = o }).ToArray()));
            if (words != "") thingTree.ExpandAll();
            if (thingTree.Nodes.Count > 0) thingTree.Nodes[0].EnsureVisible();
            thingTree.EndUpdate();
        }

        /// <summary>From now on a click on the map places this. With null, a click opens the menu again.</summary>
        void Arm(Offer offer)
        {
            if (offer == null)
            {
                if (armed == null) return;
                armed = null;
                thingTree.SelectedNode = null;
                statusText.Text = placeButton.Checked ? "Click a tile to place something there, or drag something to move it." : "Drawing is on.";
                return;
            }
            armed = t =>
            {
                offer.Put(t);
                if (offer.Once) Arm(null);
            };
            statusText.Text = "Click the map to place it: " + offer.Name + ". Esc stops.";
        }

        void ShowThingList(bool show)
        {
            thingListPanel.Visible = show;
            detailTitle.Visible = thingFields.Visible = allThings.Visible = !show;
        }
    }
}
