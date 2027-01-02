using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using MinishMaker.Core;

namespace MinishMaker.UI
{
    /// <summary>
    /// The sprite editor: pick a sheet, click a picture on it and draw on it with the colors it has in the game. It is the Sprites tab, and again in the
    /// larger window. What is drawn goes straight into the world, so undo, saving, backups and Play take it along. See Core/Sprites.cs.
    /// </summary>
    class SpritePanel : Panel
    {
        enum Tool { Draw, Fill, Erase }

        /// <summary>A panel that is drawn by hand without flicker.</summary>
        class Screen : Panel
        {
            public Screen() { DoubleBuffered = true; ResizeRedraw = true; }
        }

        const int Edge = 6;
        readonly MainWindow main;
        readonly bool large;
        readonly Dictionary<Tool, ToolStripButton> tools = new Dictionary<Tool, ToolStripButton>();
        readonly ComboBox sheetBox = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top, MaxDropDownItems = 20 };
        readonly Screen sheetView = new Screen { AutoScroll = true }, canvas = new Screen { AutoScroll = true, Dock = DockStyle.Fill, Cursor = Cursors.Cross }, swatches = new Screen { Dock = DockStyle.Bottom };
        readonly Label title = new Label { Dock = DockStyle.Top, Height = 20, AutoEllipsis = true }, note = new Label { Dock = DockStyle.Bottom, Height = 34 };
        readonly ComboBox kindBox = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top }, moveBox = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top, MaxDropDownItems = 30 };
        readonly Screen stage = new Screen { Dock = DockStyle.Right }; // where a movement plays
        readonly ToolStripButton play;
        readonly ToolStripDropDownButton colorsButton, outfitButton;
        readonly ComboBox outfitBox = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top, MaxDropDownItems = 20 };
        readonly Timer timer = new Timer { Interval = 15 };
        readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        const string Others = "Buttons, menus and items", AllFrames = "All frames";
        readonly ToolStripDropDownButton back;
        readonly ToolStripMenuItem savePicked, openPicked;
        readonly ToolTip tips = new ToolTip();

        byte[] game;
        string problem = "";     // why there is nothing to draw on
        SpriteSheet sheet;
        Sprite sprite;
        Bitmap sheetPicture;
        Color[] colors = new Color[0];
        byte[] rows;             // for a frame, the row of colors of each pixel, and 255 where it has no place for one
        int row;                 // the row that the swatches show
        Figure.Move move;        // the movement that is picked, or null for all frames
        int step;
        long due;
        Bitmap still;            // the step that is on the stage
        int stillStep = -1;
        char[] dots = new char[0];
        Tool tool = Tool.Draw;
        int color = 1, zoom;     // zoom 0 fits the picture into the panel
        bool stroke, changed, filling;
        Point last;

        public SpritePanel(MainWindow main, bool large)
        {
            this.main = main;
            this.large = large;
            var top = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Dock = DockStyle.Top };
            var file = new ToolStripDropDownButton("PNG") { DisplayStyle = ToolStripItemDisplayStyle.Text, ToolTipText = "For drawing in another program, such as Aseprite" };
            Action<string, string, Action> add = (text, tip, act) => file.DropDownItems.Add(new ToolStripMenuItem(text, null, (s, e) => Try(act)) { ToolTipText = tip });
            add("Save this sheet...", "All pictures of the sheet in one PNG, at their real size", () => SaveFile(false));
            add("Save the picked picture...", "Only the one that you are drawing on", () => SaveFile(true));
            savePicked = (ToolStripMenuItem)file.DropDownItems[1];
            file.DropDownItems.Add(new ToolStripSeparator());
            add("Open a PNG or an Aseprite file...", "A whole sheet, laid out as it is here, or one picture. Each pixel takes the nearest color that the game has for it, but the layers of the title screen take the colors of the file.", OpenFile);
            top.Items.Add(file);
            var aseprite = new ToolStripDropDownButton("Aseprite") { DisplayStyle = ToolStripItemDisplayStyle.Text, ToolTipText = "Draws in Aseprite. Each time you save there, it changes here too." };
            Action<string, string, Action> addTo = (text, tip, act) => aseprite.DropDownItems.Add(new ToolStripMenuItem(text, null, (s, e) => Try(act)) { ToolTipText = tip });
            addTo("Open this sheet in Aseprite", "All pictures that you see above. Save it there with Ctrl + S and it changes here.", () => OpenAseprite(false));
            addTo("Open the picked picture in Aseprite", "Only the one that you are drawing on", () => OpenAseprite(true));
            openPicked = (ToolStripMenuItem)aseprite.DropDownItems[1];
            aseprite.DropDownItems.Add(new ToolStripSeparator());
            addTo("Use a file of my own...", "An Aseprite file or a PNG from any folder. It is taken now and each time you save it, and it opens the next time.", UseOwnFile);
            addTo("Where is Aseprite...", "Picks the program, if the wrong one opens or none was found", () => main.AskAseprite());
            top.Items.Add(aseprite);
            if (!large) Button(top, "Larger", "Opens this in a window of its own, with more room to draw", main.OpenSpriteWindow).Alignment = ToolStripItemAlignment.Right;

            play = Button(top, "Play", "Plays the movement as the game does, with what you have drawn", () => { play.Checked = !play.Checked; Roll(); });
            play.Checked = true;
            colorsButton = new ToolStripDropDownButton("Colors") { DisplayStyle = ToolStripItemDisplayStyle.Text, ToolTipText = "The game shows some of them in several colors. This only changes what you see here." };
            top.Items.Add(colorsButton);
            outfitButton = new ToolStripDropDownButton("Outfit") { DisplayStyle = ToolStripItemDisplayStyle.Text, ToolTipText = "Link's outfits: clothes, hat and parachute" };
            outfitButton.DropDownOpening += (s, e) => FillOutfitMenu();
            outfitButton.DropDownItems.Add("-"); // or it would not open the first time
            top.Items.Add(outfitButton);

            var bar = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Dock = DockStyle.Top };
            tools[Tool.Draw] = Button(bar, "Draw", "Draws with the picked color. Right-click picks up the color under the mouse.", () => Pick(Tool.Draw));
            tools[Tool.Fill] = Button(bar, "Fill", "Fills everything of one color that touches", () => Pick(Tool.Fill));
            tools[Tool.Erase] = Button(bar, "Erase", "Makes pixels see-through", () => Pick(Tool.Erase));
            Button(bar, "Mirror", "Turns the picture around, left to right", Mirror);
            bar.Items.Add(new ToolStripSeparator());
            Button(bar, "-", "Smaller", () => Zoom(-1));
            Button(bar, "+", "Larger", () => Zoom(1));
            back = new ToolStripDropDownButton("Original") { DisplayStyle = ToolStripItemDisplayStyle.Text, ToolTipText = "Puts a picture or the whole sheet back", Alignment = ToolStripItemAlignment.Right };
            back.DropDownOpening += (s, e) => FillBackMenu();
            back.DropDownItems.Add("-"); // or it would not open the first time
            bar.Items.Add(back);

            var draw = new Panel { Dock = DockStyle.Fill };
            draw.Controls.Add(canvas);
            draw.Controls.Add(swatches);
            draw.Controls.Add(note);
            draw.Controls.Add(bar);
            draw.Controls.Add(title);
            sheetView.Dock = large ? DockStyle.Left : DockStyle.Top;
            sheetView.Size = new Size(430, 180);
            Controls.Add(draw);
            Controls.Add(new Splitter { Dock = sheetView.Dock, Height = 5, Width = 5, MinSize = 60, MinExtra = 220 });
            var upper = new Panel { Dock = sheetView.Dock, Size = sheetView.Size };
            sheetView.Dock = DockStyle.Fill;
            stage.Width = large ? 150 : 104;
            if (large) { stage.Dock = DockStyle.Bottom; stage.Height = 190; }
            upper.Controls.Add(sheetView);
            upper.Controls.Add(stage);
            Controls.Add(upper);
            Controls.Add(moveBox);
            Controls.Add(outfitBox);
            Controls.Add(sheetBox);
            Controls.Add(kindBox);
            Controls.Add(top);

            if (Sprites.Sheets.Count > 0) kindBox.Items.Add(Others);
            kindBox.Items.AddRange(Figures.All.Select(f => (object)f.Group).Distinct().ToArray());
            kindBox.SelectedIndexChanged += (s, e) => { if (!filling && kindBox.SelectedIndex >= 0) ShowKind((string)kindBox.SelectedItem); };
            sheetBox.SelectedIndexChanged += (s, e) =>
            {
                if (filling || sheetBox.SelectedIndex < 0) return;
                var of = Of(Kind);
                if (of == null) ShowSheet(Sprites.Sheets[sheetBox.SelectedIndex], null); else ShowFigure(of[sheetBox.SelectedIndex], null);
            };
            moveBox.SelectedIndexChanged += (s, e) => { if (!filling && moveBox.SelectedIndex >= 0 && sheet != null && sheet.Figure != null) ShowFigure(sheet.Figure, moveBox.SelectedIndex == 0 ? null : sheet.Figure.Moves[moveBox.SelectedIndex - 1]); };
            outfitBox.SelectedIndexChanged += (s, e) =>
            {
                if (filling || outfitBox.SelectedIndex < 0) return;
                if (outfitBox.SelectedIndex == outfitBox.Items.Count - 1) BeginInvoke((Action)(() => NewOutfit(null))); // later, because it asks for a name
                else ShowOutfit(outfitBox.SelectedIndex == 0 ? 0 : main.SpriteWorld.Outfits[outfitBox.SelectedIndex - 1].Number);
            };
            stage.Paint += (s, e) => Safe(() => PaintStage(e.Graphics));
            timer.Tick += (s, e) => Safe(Tick);
            VisibleChanged += (s, e) => Roll();
            sheetView.Paint += (s, e) => Safe(() => PaintSheet(e.Graphics));
            sheetView.MouseDown += (s, e) => { var at = SpriteAt(e.Location); if (at != null) ShowSheet(sheet, at); };
            sheetView.MouseMove += (s, e) => { var at = SpriteAt(e.Location); var name = at == null ? "" : at.Name; if (tips.GetToolTip(sheetView) != name) tips.SetToolTip(sheetView, name); sheetView.Cursor = at == null ? Cursors.Default : Cursors.Hand; };
            sheetView.Resize += (s, e) => FitSheet();
            canvas.Paint += (s, e) => Safe(() => PaintCanvas(e.Graphics));
            canvas.MouseDown += (s, e) => Press(e.Button, DotAt(e.Location));
            canvas.MouseMove += (s, e) => { if (stroke && (e.Button & MouseButtons.Left) != 0) Line(DotAt(e.Location)); };
            canvas.MouseUp += (s, e) => Release();
            canvas.Resize += (s, e) => FitCanvas();
            swatches.Paint += (s, e) => Safe(() => PaintSwatches(e.Graphics));
            swatches.MouseDown += (s, e) => PickColor(e.Location);
            swatches.MouseDoubleClick += (s, e) => { int c = SwatchAt(e.Location); if (c > 0 && (Outfits.Shown != 0 && HasOutfits || Sprites.HasOwnColors(sprite))) AskColor(c); };
            swatches.Resize += (s, e) => FitSwatches();
            Pick(Tool.Draw);
        }

        // ---- small helpers

        static ToolStripButton Button(ToolStrip bar, string text, string tip, Action act)
        {
            var b = new ToolStripButton(text) { DisplayStyle = ToolStripItemDisplayStyle.Text, ToolTipText = tip };
            b.Click += (s, e) => act();
            bar.Items.Add(b);
            return b;
        }

        static void Safe(Action draw)
        {
            try { draw(); }
            catch (Exception e) { CrashReport.Write(e); }
        }

        void Try(Action act)
        {
            try { act(); }
            catch (Exception e)
            {
                CrashReport.Write(e);
                MessageBox.Show(FindForm(), "That didn't work.\n\n" + e.Message, "Sprites", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        static int Value(char c) { return Sprites.Value(c); }
        static char Digit(int n) { return Sprites.Digit(n); }

        void Pick(Tool t)
        {
            tool = t;
            foreach (var b in tools) b.Value.Checked = b.Key == t;
            swatches.Invalidate();
        }

        // ---- what is shown

        /// <summary>Shows what the world has now. The first time it reads the game.</summary>
        public void ShowNow()
        {
            if (stroke) return;
            if (game == null)
            {
                problem = "";
                if (Sprites.Sheets.Count == 0) problem = "The sprite sheets come with the game that Play starts from. Put play-base.bps and play-base.txt next to MinishMaker.exe.";
                else
                    try { game = WorldFile.Ready(File.ReadAllBytes(Path.Combine(Project.Instance.projectPath, "baserom.gba"))); }
                    catch (Exception e) { problem = e.Message; }
            }
            if (game == null || main.SpriteWorld == null) { note.Text = problem; foreach (var c in Controls.OfType<Control>()) c.Enabled = !(c is ComboBox); return; }
            if (Outfits.Shown != 0 && Worn == null) Outfits.Shown = 0; // such as after undo
            if (sheet != null && sheet.Figure != null && sheet.Figure.MadeFrom != game) { ShowFigure(sheet.Figure, move); return; }
            ShowSheet(sheet ?? Sprites.Sheets[0], sprite);
        }

        string Kind { get { return sheet == null || sheet.Figure == null ? Others : sheet.Figure.Group; } }

        /// <summary>The figures of a kind by name, or null for the sheets that are not of a figure.</summary>
        static List<Figure> Of(string kind)
        {
            var of = Figures.All.Where(f => f.Group == kind).ToList();
            return of.Count == 0 ? null : kind == "Link" ? of : of.OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        void ShowKind(string kind)
        {
            var of = Of(kind);
            if (of == null) ShowSheet(Sprites.Sheets[0], null); else ShowFigure(of[0], null);
        }

        /// <summary>Shows the frames of a movement, or all frames with null.</summary>
        public void ShowFigure(Figure f, Figure.Move picked)
        {
            if (game == null) return;
            var s = Figures.Sheet(f, picked, game);
            if (s.Sprites.Count == 0) { main.Tell("\"" + f.Name + "\" has no frames to draw on."); return; }
            move = picked;
            step = 0;
            due = 0;
            bool same = sheet != null && sheet.Figure == f && sprite != null;
            ShowSheet(s, same ? s.Sprites.FirstOrDefault(q => q.Frame == sprite.Frame) : null);
        }

        /// <summary>Another project can have another game.</summary>
        public void Forget() { game = null; Outfits.Shown = 0; stroke = false; timer.Stop(); }

        public void ShowSheet(SpriteSheet s, Sprite pick)
        {
            var world = main.SpriteWorld;
            if (game == null || world == null) return;
            if (sheet != s) { sheet = s; zoom = 0; sheetView.AutoScrollPosition = Point.Empty; }
            pick = pick ?? s.Sprites[0];
            bool other = sprite != pick;
            if (other) { sprite = pick; zoom = 0; }
            if (sheetPicture != null) sheetPicture.Dispose();
            sheetPicture = null; // FitSheet draws it
            if (sheet.Figure == null) move = null;
            dots = Sprites.Pixels(sprite, world, game, out rows).ToCharArray();
            if (rows == null || !rows.Contains((byte)row)) row = rows == null ? 0 : rows.Where(r => r != 255).GroupBy(r => r).OrderByDescending(g => g.Count()).Select(g => (int)g.Key).FirstOrDefault();
            colors = Sprites.ColorsOf(sprite, row, world, game);
            color = Math.Min(color, colors.Length - 1);
            filling = true;
            FillLists();
            filling = false;
            bool own = Sprites.Changed(sprite, world);
            title.Text = sprite.Name + " (" + sprite.W + " x " + sprite.H + ")" + (own ? ", changed" : "");
            int others = sprite.Figure == null ? 0 : Figures.Sharing(sprite);
            note.Text = (others == 0 ? "" : others == 1 ? "Part of this drawing is in 1 other frame too, and changes there. " : "Parts of this drawing are in " + others + " other frames too, and change there. ") + sheet.Note;
            tips.SetToolTip(note, note.Text);
            openPicked.Text = "Open \"" + sprite.Name + "\" in Aseprite";
            savePicked.Text = "Save \"" + sprite.Name + "\"...";
            FitSheet();
            FitCanvas();
            FitSwatches();
            if (other) canvas.AutoScrollPosition = Middle();
            stillStep = -1;
            stage.Invalidate();
            Roll();
        }

        void FillLists()
        {
            kindBox.SelectedItem = Kind;
            var of = Of(Kind);
            var names = of == null ? Sprites.Sheets.Select(s => s.Name).ToList() : of.Select(f => f.Name).ToList();
            if (!sheetBox.Items.Cast<string>().SequenceEqual(names)) { sheetBox.Items.Clear(); sheetBox.Items.AddRange(names.ToArray<object>()); }
            sheetBox.SelectedIndex = of == null ? Sprites.Sheets.IndexOf(sheet) : of.IndexOf(sheet.Figure);
            var f0 = sheet.Figure;
            bool moves = f0 != null && f0.Moves.Count > 0;
            moveBox.Visible = moves;
            stage.Visible = move != null;
            play.Visible = move != null;
            colorsButton.Visible = f0 != null && f0.Sets.Count > 1 && Outfits.Shown == 0;
            outfitBox.Visible = outfitButton.Visible = HasOutfits;
            if (HasOutfits)
            {
                var fits = new[] { "Outfit: his own" }.Concat(main.SpriteWorld.Outfits.Select(o => "Outfit: " + o.Name)).Concat(new[] { "New outfit..." }).ToList();
                if (!outfitBox.Items.Cast<string>().SequenceEqual(fits)) { outfitBox.Items.Clear(); outfitBox.Items.AddRange(fits.ToArray<object>()); }
                outfitBox.SelectedIndex = main.SpriteWorld.Outfits.FindIndex(o => o.Number == Outfits.Shown) + 1;
            }
            if (moves)
            {
                names = new[] { AllFrames }.Concat(f0.Moves.Select(m => m.Name)).ToList();
                if (!moveBox.Items.Cast<string>().SequenceEqual(names)) { moveBox.Items.Clear(); moveBox.Items.AddRange(names.ToArray<object>()); }
                moveBox.SelectedIndex = move == null ? 0 : f0.Moves.IndexOf(move) + 1;
            }
            if (f0 == null) return;
            colorsButton.DropDownItems.Clear();
            for (int i = 0; i < f0.Sets.Count; i++)
            {
                int n = i;
                colorsButton.DropDownItems.Add(new ToolStripMenuItem(f0.Sets[i].Name, null, (s, e) => { f0.Picked = n; ShowSheet(sheet, sprite); }) { Checked = f0.Picked == n });
            }
        }

        // ---- Link's outfits, see Core/Outfits.cs

        /// <summary>An outfit is his clothes, his hat and the parachute that it becomes.</summary>
        bool HasOutfits { get { return sheet != null && (sheet.Figure != null ? sheet.Figure.Block == "link" : sheet.Sprites.Count > 0 && Outfits.IsHat(sheet.Sprites[0])); } }

        Outfit Worn { get { return main.SpriteWorld == null ? null : Outfits.Find(main.SpriteWorld, Outfits.Shown); } }

        public void ShowOutfit(int number)
        {
            Outfits.Shown = number;
            main.ShowSprites();
            ShowSheet(sheet, sprite);
        }

        /// <summary>Opens a picture of Link, to make outfits.</summary>
        public void ShowOutfits()
        {
            ShowNow();
            if (!HasOutfits) ShowPart("link-2", "Swimming");
        }

        /// <summary>A figure of Link, and the movement whose name begins with this, or his parachute.</summary>
        void ShowPart(string key, string move)
        {
            var f = Figures.All.FirstOrDefault(q => q.Key == key);
            if (f != null) { ShowFigure(f, f.Moves.FirstOrDefault(m => move != "" && m.Name.StartsWith(move))); return; }
            var s = Sprites.Sheets.FirstOrDefault(q => q.Key == key);
            if (s != null) ShowSheet(s, null);
        }

        static SpriteSheet Chute { get { return Sprites.Sheets.FirstOrDefault(q => q.Sprites.Count > 0 && Outfits.IsHat(q.Sprites[0])); } }

        void FillOutfitMenu()
        {
            var items = outfitButton.DropDownItems;
            items.Clear();
            var o = Worn;
            Action<string, string, bool, Action> add = (text, tip, on, act) => items.Add(new ToolStripMenuItem(text, null, (s, e) => Try(act)) { ToolTipText = tip, Enabled = on });
            add("New outfit...", "It begins as a copy of what Link has on in the game", true, () => NewOutfit(null));
            add("Copy this outfit...", "", o != null, () => NewOutfit(Worn));
            add("Rename...", "", o != null, () =>
            {
                var name = main.AskName("Rename outfit", o.Name);
                if (!string.IsNullOrWhiteSpace(name)) main.EditSprites("outfit name", w => Outfits.Find(w, o.Number).Name = name.Trim());
            });
            if (o != null && Outfits.IsReady(o)) add("As it came", "Takes back your changes to this outfit, which every world has", Outfits.IsChanged(o), () => main.EditSprites("outfit as it came", w => Outfits.Remove(w, o.Number)));
            else add("Delete", "Cutscenes that put it on give Link his own outfit instead", o != null, () => { main.EditSprites("outfit gone", w => Outfits.Remove(w, o.Number)); main.Tell("\"" + o.Name + "\" is gone. Undo brings it back."); });
            items.Add(new ToolStripSeparator());
            add("Color of the cloth...", "One color for the clothes, the hat and the parachute, with its darker and paler shades", o != null, AskCloth);
            add("Change the picked color...", "You can also double-click a color below", o != null && color > 0, () => AskColor(color));
            add("Without the hat", "Link goes bare-headed. The hat only comes out when he glides.", o != null, () => main.EditSprites("outfit hat", w => { var t = Outfits.Find(w, o.Number); t.Bare = !t.Bare; }));
            if (o != null) ((ToolStripMenuItem)items[items.Count - 1]).Checked = o.Bare;
            add("Link's own colors", "Takes back all colors of this outfit. What is drawn stays.", o != null && o.Colors != null, () => main.EditSprites("outfit colors", w => Outfits.Find(w, o.Number).Colors = null));
            items.Add(new ToolStripSeparator());
            add("Show swimming", "Every frame of Link in the water, on one sheet", true, () => ShowPart("link-2", "Swimming"));
            add("Show walking", "", true, () => ShowPart("link-1", ""));
            add("Show walking without the hat", "", true, () => ShowPart("link-4", ""));
            add("Show the parachute", "The hat that Link glides under", Chute != null, () => ShowSheet(Chute, null));
        }

        void NewOutfit(Outfit like)
        {
            var world = main.SpriteWorld;
            var name = main.AskName("New outfit", like == null ? "Outfit " + (world.Outfits.Count + 1) : like.Name + " 2");
            if (string.IsNullOrWhiteSpace(name)) { ShowSheet(sheet, sprite); return; } // the list goes back to what is shown
            if (world.Outfits.Count >= 255) { main.Tell("There is no room for more outfits."); ShowSheet(sheet, sprite); return; }
            MakeOutfit(name.Trim(), like);
        }

        public void MakeOutfit(string name, Outfit like)
        {
            main.EditSprites("new outfit", w => Outfits.Shown = Outfits.Add(w, name, like).Number);
            main.Tell("You now draw \"" + name + "\". A wardrobe, a cutscene, the start or the hat can put it on.");
        }

        static readonly ColorDialog picker = new ColorDialog { FullOpen = true };

        void AskColor(int c)
        {
            picker.Color = colors[c];
            if (picker.ShowDialog(FindForm()) == DialogResult.OK) Recolor(c, picker.Color);
        }

        public void Recolor(int c, Color to)
        {
            var s = sprite;
            if (Sprites.HasOwnColors(s)) main.EditSprites("color of " + s.Key, w => Sprites.SetColor(s, c, to, w, game));
            else Dye(new KeyValuePair<int, Color>(c, to));
        }

        void AskCloth()
        {
            picker.Color = colors[5];
            if (picker.ShowDialog(FindForm()) == DialogResult.OK) Dye(Outfits.Cloth(picker.Color));
        }

        /// <summary>Changes colors of the outfit that is shown.</summary>
        public void Dye(params KeyValuePair<int, Color>[] to)
        {
            int number = Outfits.Shown, own = Figures.All.First(f => f.Group == "Link").Sets[0].At;
            if (number == 0) return;
            main.EditSprites("outfit colors", w => Outfits.Dye(Outfits.Find(w, number), own, game, to));
        }

        // ---- playing a movement

        void Roll()
        {
            bool on = play.Checked && move != null && move.Steps.Count > 1 && Visible && game != null;
            if (on == timer.Enabled) return;
            if (on) { due = clock.ElapsedMilliseconds + Hold; timer.Start(); } else timer.Stop();
        }

        /// <summary>How long the step stays, in thousandths of a second. The game counts sixtieths, and the long waits are made shorter here.</summary>
        long Hold { get { return Math.Max(1, Math.Min(90, move.Steps[step].Time)) * 1000L / 60; } }

        void Tick()
        {
            if (move == null || stroke) return;
            long now = clock.ElapsedMilliseconds;
            if (now < due) return;
            if (now > due + 1000) due = now; // after a pause it doesn't hurry to catch up
            while (due <= now)
            {
                step = step + 1 < move.Steps.Count ? step + 1 : Math.Min(move.Back, move.Steps.Count - 1);
                due += Hold;
            }
            stage.Invalidate();
        }

        void PaintStage(Graphics g)
        {
            if (move == null || game == null || main.SpriteWorld == null) return;
            step = Math.Min(step, move.Steps.Count - 1);
            if (still == null || stillStep != step)
            {
                if (still != null) still.Dispose();
                Point corner;
                using (var one = Figures.Picture(sheet.Figure, move, step, main.SpriteWorld, game, null, 1, out corner))
                    still = Figures.Picture(sheet.Figure, move, step, main.SpriteWorld, game, null, Math.Max(1, Math.Min(4, Math.Min((stage.Width - 8) / one.Width, (stage.Height - 8) / one.Height))), out corner);
                stillStep = step;
            }
            using (var b = new SolidBrush(Theme.Field)) g.FillRectangle(b, stage.ClientRectangle);
            g.DrawImageUnscaled(still, (stage.Width - still.Width) / 2, (stage.Height - still.Height) / 2);
        }

        void FitSheet()
        {
            if (sheet == null) return;
            int s = SheetZoom;
            if (main.SpriteWorld != null && game != null && (sheetPicture == null || sheetPicture.Width != sheet.W * s))
            {
                if (sheetPicture != null) sheetPicture.Dispose();
                sheetPicture = Sprites.Picture(sheet, main.SpriteWorld, game, s);
            }
            sheetView.AutoScrollMinSize = new Size(sheet.W * s + 2 * Edge, sheet.H * s + 2 * Edge);
            sheetView.Invalidate();
        }

        /// <summary>Long strips scroll, and small sheets are shown larger.</summary>
        int SheetZoom { get { if (sheet.Figure != null) return sheet.H * sheet.W > 250000 || sheet.W > 200 && !large ? 1 : 2; return Math.Max(sheet.W > 300 && !large ? 1 : 2, Math.Min(large ? 4 : 3, (sheetView.Width - 2 * Edge - SystemInformation.VerticalScrollBarWidth) / sheet.W)); } }

        int Dot
        {
            get
            {
                if (zoom > 0) return zoom;
                int fits = Math.Min((canvas.Width - 2 * Edge) / sprite.W, (canvas.Height - 2 * Edge) / sprite.H);
                return Math.Max(4, Math.Min(32, fits));
            }
        }

        void Zoom(int way)
        {
            if (sprite == null) return;
            zoom = Math.Max(2, Math.Min(40, Dot + way * Math.Max(1, Dot / 4)));
            FitCanvas();
        }

        void FitCanvas()
        {
            if (sprite == null) return;
            canvas.AutoScrollMinSize = new Size(sprite.W * Dot + 2 * Edge, sprite.H * Dot + 2 * Edge);
            canvas.Invalidate();
        }

        /// <summary>Where the canvas scrolls to, so that the drawn part of a frame is in view.</summary>
        Point Middle()
        {
            var at = rows == null ? new List<int>() : Enumerable.Range(0, rows.Length).Where(i => rows[i] != 255).ToList();
            if (at.Count == 0) return Point.Empty;
            int x = at.Min(i => i % sprite.W) + at.Max(i => i % sprite.W) + 1, y = at[0] / sprite.W + at[at.Count - 1] / sprite.W + 1;
            return new Point(Math.Max(0, Edge + x * Dot / 2 - canvas.ClientSize.Width / 2), Math.Max(0, Edge + y * Dot / 2 - canvas.ClientSize.Height / 2));
        }

        void FitSwatches()
        {
            if (sprite == null) return;
            int high = Swatch * ((colors.Length + Across - 1) / Across) + 8;
            if (swatches.Height != high) swatches.Height = high;
            swatches.Invalidate();
        }

        int Across { get { return colors.Length <= 16 ? 8 : Math.Max(16, (swatches.Width - 2 * Edge) / 14); } }
        int Swatch { get { return colors.Length > 16 ? 14 : Math.Max(16, Math.Min(30, (swatches.Width - 2 * Edge) / 8)); } }

        // ---- drawing

        Sprite SpriteAt(Point p)
        {
            if (sheet == null) return null;
            int s = SheetZoom;
            p -= new Size(Edge + sheetView.AutoScrollPosition.X, Edge + sheetView.AutoScrollPosition.Y);
            if (p.X < 0 || p.Y < 0) return null;
            return sheet.Sprites.FirstOrDefault(q => q.Place.Contains(p.X / s, p.Y / s));
        }

        Point DotAt(Point p)
        {
            if (sprite == null) return new Point(-1, -1);
            p -= new Size(Edge + canvas.AutoScrollPosition.X, Edge + canvas.AutoScrollPosition.Y);
            return new Point((int)Math.Floor(p.X / (double)Dot), (int)Math.Floor(p.Y / (double)Dot));
        }

        bool Inside(Point p) { return sprite != null && p.X >= 0 && p.Y >= 0 && p.X < sprite.W && p.Y < sprite.H && (rows == null || rows[p.Y * sprite.W + p.X] != 255); }

        /// <summary>Some pieces of a frame have colors of their own. The swatches show those of the piece under the mouse.</summary>
        void Follow(Point p)
        {
            if (rows == null || rows[p.Y * sprite.W + p.X] == row) return;
            row = rows[p.Y * sprite.W + p.X];
            colors = Sprites.ColorsOf(sprite, row, main.SpriteWorld, game);
            FitSwatches();
        }

        void Press(MouseButtons button, Point p)
        {
            if (!Inside(p) || stroke) return;
            canvas.Focus();
            Follow(p);
            if (button == MouseButtons.Right)
            {
                int n = Value(dots[p.Y * sprite.W + p.X]);
                if (n > 0) color = n;
                Pick(n == 0 ? Tool.Erase : Tool.Draw);
                return;
            }
            if (button != MouseButtons.Left) return;
            changed = false;
            if (tool == Tool.Fill) { Fill(p); if (changed) Store(new string(dots)); return; }
            stroke = true;
            last = p;
            Line(p);
        }

        void Release()
        {
            if (!stroke) return;
            stroke = false;
            if (changed) Store(new string(dots));
        }

        void Put(Point p)
        {
            char c = Digit(tool == Tool.Erase ? 0 : color);
            if (!Inside(p) || dots[p.Y * sprite.W + p.X] == c) return;
            dots[p.Y * sprite.W + p.X] = c;
            changed = true;
        }

        void Line(Point to)
        {
            int steps = Math.Max(1, Math.Max(Math.Abs(to.X - last.X), Math.Abs(to.Y - last.Y)));
            for (int i = 0; i <= steps; i++) Put(new Point(last.X + (int)Math.Round((to.X - last.X) * i / (double)steps), last.Y + (int)Math.Round((to.Y - last.Y) * i / (double)steps)));
            last = to;
            canvas.Invalidate();
        }

        void Fill(Point p)
        {
            char old = dots[p.Y * sprite.W + p.X];
            if (old == Digit(color)) return;
            var next = new Stack<Point>(new[] { p });
            while (next.Count > 0)
            {
                p = next.Pop();
                if (!Inside(p) || dots[p.Y * sprite.W + p.X] != old) continue;
                Put(p);
                foreach (var d in new[] { new Size(1, 0), new Size(-1, 0), new Size(0, 1), new Size(0, -1) }) next.Push(p + d);
            }
        }

        void Mirror()
        {
            if (sprite == null) return;
            Store(new string(Enumerable.Range(0, dots.Length).Select(i => dots[i / sprite.W * sprite.W + sprite.W - 1 - i % sprite.W]).ToArray()));
        }

        /// <summary>Puts the picture into the world, or the original with null.</summary>
        /// <summary>What can go back: the picture or the sheet, to the original game or to how it came with MinishMaker.</summary>
        void FillBackMenu()
        {
            back.DropDownItems.Clear();
            if (sprite == null || main.SpriteWorld == null) return;
            bool worn = Outfits.Shown != 0 && HasOutfits;
            Action<string, string, bool, bool, bool> add = (text, tip, whole, original, on) =>
                back.DropDownItems.Add(new ToolStripMenuItem(text, null, (s, e) => PutBack(whole, original)) { ToolTipText = tip, Enabled = on });
            var name = "\"" + sprite.Name.Replace("&", "&&") + "\"";
            const string sheetWords = "This whole sheet";
            if (worn)
            {
                add(name + " as on Link's own outfit", "Takes away what is drawn here for this outfit", false, false, Sprites.Changed(sprite, main.SpriteWorld));
                add(sheetWords + " as on Link's own outfit", "Takes away everything that you see above for this outfit. Its colors stay.", true, false, sheet.Sprites.Any(s => Sprites.Changed(s, main.SpriteWorld)));
                return;
            }
            int ours = sheet.Sprites.Count(Sprites.IsAdded);
            const string game = "As it is in your ROM of the original game, without your drawings and without those that came with MinishMaker.";
            if (Sprites.IsAdded(sprite)) add(name + " is not in the original game", "MinishMaker added it, so it can only go back to how it came. That is below.", false, true, false);
            else add(name + " as in the original game", game, false, true, Differs(new[] { sprite }, true));
            if (ours == sheet.Sprites.Count) add("Nothing on this sheet is in the original game", "MinishMaker added all of it, so it can only go back to how it came. That is below.", true, true, false);
            else add(sheetWords + " as in the original game" + (ours == 0 ? "" : " (added ones: as they came)"),
                game + (ours == 0 ? "" : " " + (ours == 1 ? "One picture here was" : ours + " pictures here were") + " added and have no original, so they go back to how they came with MinishMaker."), true, true, Differs(sheet.Sprites, true));
            back.DropDownItems.Add(new ToolStripSeparator());
            add(name + " as it came with MinishMaker", "Takes away only what is changed in your project", false, false, Differs(new[] { sprite }, false));
            add(sheetWords + " as it came with MinishMaker", "Takes away only what is changed in your project, for every picture that you see above", true, false, Differs(sheet.Sprites, false));
        }

        /// <summary>Whether putting these back would change anything.</summary>
        bool Differs(IEnumerable<Sprite> pictures, bool original)
        {
            var world = WorldLayout.Parse(main.SpriteWorld.ToString());
            var before = world.ToString();
            Sprites.Restore(pictures, original, world, game);
            return world.ToString() != before;
        }

        internal void PutBack(bool whole, bool original)
        {
            if (sprite == null || game == null) return;
            var pictures = whole ? sheet.Sprites.ToList() : new List<Sprite> { sprite };
            bool worn = Outfits.Shown != 0 && HasOutfits;
            int ours = original ? pictures.Count(Sprites.IsAdded) : 0;
            Try(() => main.EditSprites("sprites put back", w => Sprites.Restore(pictures, original, w, game)));
            main.Tell((whole ? "\"" + sheet.Name + "\"" : "\"" + sprite.Name + "\"") + (worn ? " looks as on Link's own outfit again." : original ? " looks as in the original game again." : " is as it came with MinishMaker again.")
                + (ours == 0 ? "" : " " + (ours == 1 ? "One picture that was added is" : ours + " pictures that were added are") + " as they came.") + " Undo takes this back.");
        }

        void Store(string pixels)
        {
            var s = sprite;
            Try(() => main.EditSprites("sprite " + s.Key, w => Sprites.Set(s, w, pixels, game)));
        }

        // ---- PNG files

        void SaveFile(bool one)
        {
            if (sprite == null) return;
            using (var f = new SaveFileDialog { Title = "Save as PNG", Filter = "PNG picture|*.png", FileName = (one ? sprite.Key : sheet.Key) + ".png" })
                if (f.ShowDialog(FindForm()) == DialogResult.OK) Save(f.FileName, one);
        }

        public void Save(string path, bool one)
        {
            using (var b = one ? Sprites.Picture(sprite, new string(dots), main.SpriteWorld, game) : Sprites.Picture(sheet, main.SpriteWorld, game)) b.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            main.Tell("Saved " + Path.GetFileName(path) + ". Keep its size when you draw on it, and open it again here.");
        }

        void OpenFile()
        {
            if (sprite == null) return;
            using (var f = new OpenFileDialog { Title = "Open a picture", Filter = "Pictures|*.png;*.aseprite;*.ase;*.bmp;*.gif" })
                if (f.ShowDialog(FindForm()) == DialogResult.OK) Take(f.FileName);
        }

        void OpenAseprite(bool one)
        {
            if (sprite != null && game != null) main.OpenInAseprite(sheet, sprite, one, game);
        }

        void UseOwnFile()
        {
            if (sprite == null || game == null) return;
            using (var f = new OpenFileDialog { Title = "Which file is this sheet or picture?", Filter = "Aseprite files and PNGs|*.aseprite;*.ase;*.png" })
                if (f.ShowDialog(FindForm()) == DialogResult.OK) main.UseForAseprite(f.FileName, sheet, sprite, game);
        }

        /// <summary>How many pictures a file would change.</summary>
        internal int Changes(Bitmap b, SpriteSheet sheet, Sprite sprite, byte[] game)
        {
            int outside;
            string joined;
            var found = Sprites.FromFile(b, sheet, sprite, main.SpriteWorld, game, out outside, out joined);
            return found == null ? 1 : found.Count;
        }

        internal bool Drawing { get { return stroke; } }

        public void Take(string path)
        {
            bool special;
            int layers;
            using (var b = MainWindow.ReadPicture(path, out special, out layers)) main.Tell(Take(b, sheet, sprite, game, s => true));
        }

        /// <summary>Takes pictures from a file with this sheet, or with the picked picture alone, and says what came of it. With "only", just some of them.</summary>
        internal string Take(Bitmap b, SpriteSheet sheet, Sprite sprite, byte[] game, Func<Sprite, bool> only)
        {
            Dictionary<Sprite, string> found;
            int outside, clash = 0;
            string joined;
            found = Sprites.FromFile(b, sheet, sprite, main.SpriteWorld, game, out outside, out joined);
            if (found == null)
                throw new InvalidOperationException("The size of this picture doesn't fit. The sheet \"" + sheet.Name + "\" is " + sheet.W + " x " + sheet.H + " pixels" + (sprite == null ? "" : ", and \"" + sprite.Name + "\" is " + sprite.W + " x " + sprite.H) + "." + (sheet.Figure == null || sheet.Figure.Moves.Count == 0 ? "" : " If you saved the frames of one movement, pick that movement first."));
            foreach (var s in found.Keys.Where(s => !only(s)).ToList()) found.Remove(s);
            if (found.Count > 0) main.EditSprites("sprites from a file", w => clash = Sprites.SetAll(found, w, game));
            return found.Count == 0 ? "Nothing looks different in this file." : (found.Count == 1 ? "\"" + found.Keys.First().Name + "\" was" : found.Count + " pictures were") + " taken from the file. Undo puts everything back." + (clash == 0 ? "" : " Frames that share a drawing had it different in " + clash + " pixels; the last frame won.")
                + (outside == 0 ? "" : " " + outside + " pixels were left out, because the game has no room there (the darker parts of a frame).") + joined + (found.Keys.Any(WholePictures.Is) ? " " + WholePictures.Crowded(main.SpriteWorld, game) : "");
        }

        // ---- painting

        static void Checks(Graphics g, Rectangle r, int size)
        {
            using (var b = new SolidBrush(Theme.Field)) g.FillRectangle(b, r);
            using (var b = new SolidBrush(Theme.Hover))
                for (int y = 0; y * size < r.Height; y++)
                    for (int x = y % 2; x * size < r.Width; x += 2)
                        g.FillRectangle(b, Rectangle.Intersect(r, new Rectangle(r.X + x * size, r.Y + y * size, size, size)));
        }

        static void Frame(Graphics g, Rectangle r)
        {
            using (var p = new Pen(Color.Black, 3)) g.DrawRectangle(p, r);
            using (var p = new Pen(Color.White, 1)) g.DrawRectangle(p, r);
        }

        void PaintSheet(Graphics g)
        {
            if (sheetPicture == null) return;
            int s = SheetZoom;
            g.TranslateTransform(sheetView.AutoScrollPosition.X + Edge, sheetView.AutoScrollPosition.Y + Edge);
            Checks(g, new Rectangle(0, 0, sheet.W * s, sheet.H * s), 8 * s);
            g.DrawImageUnscaled(sheetPicture, 0, 0);
            var world = main.SpriteWorld;
            if (world != null)
                using (var b = new SolidBrush(Theme.On))
                    foreach (var q in sheet.Sprites.Where(q => Sprites.Changed(q, world))) g.FillRectangle(b, q.X * s, q.Y * s, 5, 5); // a corner says that it is changed
            Frame(g, new Rectangle(sprite.X * s, sprite.Y * s, sprite.W * s - 1, sprite.H * s - 1));
        }

        void PaintCanvas(Graphics g)
        {
            if (sprite == null) return;
            int d = Dot;
            g.TranslateTransform(canvas.AutoScrollPosition.X + Edge, canvas.AutoScrollPosition.Y + Edge);
            Checks(g, new Rectangle(0, 0, sprite.W * d, sprite.H * d), Math.Max(2, d / 2));
            using (var b = Sprites.Picture(sprite, new string(dots), main.SpriteWorld, game, d)) g.DrawImageUnscaled(b, 0, 0);
            if (rows != null)
                using (var b = new SolidBrush(Color.FromArgb(190, Theme.Panel))) // no room for pixels here
                    for (int i = 0; i < rows.Length; i++) if (rows[i] == 255) g.FillRectangle(b, i % sprite.W * d, i / sprite.W * d, d, d);
            if (d < 5) return;
            using (var thin = new Pen(Color.FromArgb(60, 128, 128, 128)))
            using (var eight = new Pen(Color.FromArgb(150, 128, 128, 128)))
            {
                for (int x = 0; x <= sprite.W; x++) g.DrawLine(x % 8 == 0 ? eight : thin, x * d, 0, x * d, sprite.H * d);
                for (int y = 0; y <= sprite.H; y++) g.DrawLine(y % 8 == 0 ? eight : thin, 0, y * d, sprite.W * d, y * d);
            }
        }

        Rectangle Place(int c) { return new Rectangle(Edge + c % Across * Swatch, 4 + c / Across * Swatch, Swatch - 2, Swatch - 2); }

        void PaintSwatches(Graphics g)
        {
            for (int c = 0; c < colors.Length; c++)
            {
                if (c == 0) Checks(g, Place(c), Swatch / 2);
                else using (var b = new SolidBrush(colors[c])) g.FillRectangle(b, Place(c));
            }
            if (sprite == null) return;
            var at = Place(tool == Tool.Erase ? 0 : color);
            Frame(g, new Rectangle(at.X + 1, at.Y + 1, at.Width - 3, at.Height - 3));
        }

        void PickColor(Point p)
        {
            int c = SwatchAt(p);
            if (c < 0) return;
            if (c > 0) color = c;
            Pick(c == 0 ? Tool.Erase : tool == Tool.Erase ? Tool.Draw : tool);
        }

        int SwatchAt(Point p) { return Enumerable.Range(0, colors.Length).Where(i => Place(i).Contains(p)).DefaultIfEmpty(-1).First(); }

        protected override void Dispose(bool all)
        {
            if (all) { timer.Dispose(); if (still != null) still.Dispose(); if (sheetPicture != null) sheetPicture.Dispose(); }
            base.Dispose(all);
        }
    }

    /// <summary>The sprite editor in a window of its own.</summary>
    class SpriteWindow : Form
    {
        public readonly SpritePanel Panel;
        readonly MainWindow main;

        public SpriteWindow(MainWindow main)
        {
            this.main = main;
            Text = "Sprites";
            ClientSize = new Size(1000, 620);
            MinimumSize = new Size(640, 420);
            StartPosition = FormStartPosition.CenterParent;
            Font = Theme.Plain;
            Panel = new SpritePanel(main, true) { Dock = DockStyle.Fill };
            Controls.Add(Panel);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keys)
        {
            switch (keys)
            {
                case Keys.Control | Keys.Z: main.StepSprites(false); return true;
                case Keys.Control | Keys.Y: case Keys.Control | Keys.Shift | Keys.Z: main.StepSprites(true); return true;
                case Keys.F5: main.PlayOpenRoom(); return true;
            }
            return base.ProcessCmdKey(ref msg, keys);
        }
    }

    public partial class MainWindow
    {
        const int SpritePage = 5;
        SpritePanel spritePanel;
        SpriteWindow spriteWindow;
        int spriteStrokes; // each stroke is undone by itself

        internal WorldLayout SpriteWorld { get { return World; } }
        internal void Tell(string words) { statusText.Text = words; }

        TabPage SetUpSprites()
        {
            var page = new TabPage("Sprites") { UseVisualStyleBackColor = true };
            StoryFields.World = () => World;
            spritePanel = new SpritePanel(this, false) { Dock = DockStyle.Fill };
            page.Controls.Add(spritePanel);
            return page;
        }

        internal void OpenSpriteWindow()
        {
            if (currentRoom == null) { statusText.Text = "Open a room first: double-click one in the list."; return; }
            if (spriteWindow != null) { spriteWindow.Activate(); return; }
            Board();
            spriteWindow = new SpriteWindow(this);
            spriteWindow.FormClosed += (s, e) => spriteWindow = null;
            WindowPlaces.Remember(spriteWindow, "sprites");
            spriteWindow.Show(this);
            spriteWindow.Panel.ShowNow();
        }

        internal void EditSprites(string name, Action<WorldLayout> act)
        {
            EditDetails(name + " " + spriteStrokes++, act);
            ShowSprites();
        }

        internal void StepSprites(bool forth) { Board().StepBack(forth); }

        /// <summary>After a change to the world, also by undo.</summary>
        internal void ShowSprites()
        {
            if (World == null || currentRoom == null) return;
            if (placeButton.Checked && detailTabs.SelectedIndex == SpritePage) spritePanel.ShowNow();
            if (spriteWindow != null) spriteWindow.Panel.ShowNow();
        }
    }
}
