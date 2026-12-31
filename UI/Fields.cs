using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MinishMaker.Core;

namespace MinishMaker.UI
{
    /// <summary>One thing that can be filled in: what it is called, how it is shown and which setting it changes.</summary>
    class Field
    {
        public enum As { Text, Name, Pick, Signal, Tick, Number, Place, Path, Note, Button, Own }

        public string Key = "", Label = "", Help = "", Else = ""; // Else is what an empty setting means
        public As Kind;
        public Action Do; // what a button does
        public int Min = 1, Max = 8, Length = 24; // Length is for names
        public Func<int, Control> Make; // for Own: a control that is made for this width, and tells of its changes itself
        public KeyValuePair<string, string>[] Choices; // the setting and what it is called. For a signal: other names to offer

        public static KeyValuePair<string, string>[] Pairs(params string[] pairs)
        {
            return Enumerable.Range(0, pairs.Length / 2).Select(i => new KeyValuePair<string, string>(pairs[i * 2], pairs[i * 2 + 1])).ToArray();
        }

        public static Field Text(string key, string label, string help = "") { return new Field { Kind = As.Text, Key = key, Label = label, Help = help }; }
        public static Field Pick(string key, string label, KeyValuePair<string, string>[] choices, string empty = "", string help = "") { return new Field { Kind = As.Pick, Key = key, Label = label, Choices = choices, Else = empty, Help = help }; }
        public static Field Signal(string key, string label, string help = "") { return new Field { Kind = As.Signal, Key = key, Label = label, Help = help }; }
        public static Field Tick(string key, string label, string help = "") { return new Field { Kind = As.Tick, Key = key, Label = label, Help = help }; }
        public static Field Number(string key, string label, int min, int max, string empty = "", string help = "") { return new Field { Kind = As.Number, Key = key, Label = label, Min = min, Max = max, Else = empty, Help = help }; }
        public static Field Path(string label, string help) { return new Field { Kind = As.Path, Key = "path", Label = label, Help = help }; }
        public static Field Note(string text) { return new Field { Kind = As.Note, Label = text }; }

        public static Field Button(string text, Action act) { return new Field { Kind = As.Button, Label = text, Do = act }; }

        public string NameOf(string value)
        {
            if (value == "") value = Else;
            var found = Choices.Where(c => c.Key == value).Select(c => c.Value).FirstOrDefault();
            return found ?? value;
        }
    }

    /// <summary>A list of fields under each other. Every change goes straight into the settings.</summary>
    class FieldPanel : Panel
    {
        /// <summary>Called for each change, with the key and the new value.</summary>
        public Action<string, string> Change;
        public Func<IEnumerable<string>> Signals = () => new string[0];
        public Action<Field> PickPlace;
        public Action PickPath;
        public Func<WorldLayout.Settings, string> PlaceText;

        bool filling;
        WorldLayout.Settings shown;
        readonly ToolTip tips = new ToolTip();

        public FieldPanel() { AutoScroll = true; }

        int Room { get { return Math.Max(140, ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 14); } }

        public void Fill(IEnumerable<Field> fields, WorldLayout.Settings set)
        {
            filling = true;
            SuspendLayout();
            AutoScrollPosition = Point.Empty;
            var old = Controls.Cast<Control>().ToList();
            Controls.Clear();
            foreach (var c in old) c.Dispose();
            shown = set;
            int y = 6;
            foreach (var f in fields) y = Add(f, set, y);
            ResumeLayout(true);
            filling = false;
        }

        int Add(Field f, WorldLayout.Settings set, int y)
        {
            const int left = 8;
            var value = set[f.Key];
            if (f.Kind == Field.As.Note)
            {
                var size = TextRenderer.MeasureText(f.Label, Font, new Size(Room, 0), TextFormatFlags.WordBreak);
                Put(new Label { Text = f.Label }, left, y, Room, size.Height + 6);
                return y + size.Height + 12;
            }
            if (f.Kind == Field.As.Button)
            {
                var press = new Button { Text = f.Label };
                // Later, because it may fill this panel anew.
                press.Click += (s, e) => BeginInvoke(f.Do);
                Put(press, left, y, Room, 25);
                return y + 29;
            }
            if (f.Kind == Field.As.Tick)
            {
                var tick = new CheckBox { Text = f.Label, Checked = value == "1" };
                var size = TextRenderer.MeasureText(f.Label, Font, new Size(Room - 22, 0), TextFormatFlags.WordBreak);
                tick.CheckedChanged += (s, e) => Tell(f, tick.Checked ? "1" : "");
                Put(tick, left, y, Room, size.Height + 8, f);
                return y + size.Height + 12;
            }
            if (f.Kind == Field.As.Own)
            {
                var own = f.Make(Room);
                Put(own, left, y, Room, own.Height, f);
                return y + own.Height + 8;
            }
            Put(new Label { Text = f.Label, AutoEllipsis = true }, left, y, Room, 17, f);
            y += 18;
            switch (f.Kind)
            {
                case Field.As.Text:
                    var text = new TextBox { Multiline = true, AcceptsReturn = true, ScrollBars = ScrollBars.Vertical, Text = value.Replace("\n", "\r\n") };
                    text.TextChanged += (s, e) => Tell(f, text.Text.Replace("\r\n", "\n"));
                    text.KeyDown += (s, e) => { if (e.Control && e.KeyCode == Keys.A) { text.SelectAll(); e.SuppressKeyPress = true; } };
                    Put(text, left, y, Room, 66, f);
                    return y + 74;
                case Field.As.Name:
                    // A name counts once it is finished, because cutscenes follow it.
                    var name = new TextBox { Text = value, MaxLength = f.Length };
                    Action done = () => { if (name.Text.Trim() != set[f.Key]) Tell(f, name.Text.Trim()); };
                    name.Leave += (s, e) => done();
                    name.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { done(); e.SuppressKeyPress = true; } };
                    Put(name, left, y, Room, 22, f);
                    break;
                case Field.As.Signal:
                    var signal = new ComboBox { DropDownStyle = ComboBoxStyle.DropDown, MaxLength = 40 };
                    signal.Items.AddRange((f.Choices != null ? f.Choices.Select(c => c.Value) : Signals()).Cast<object>().ToArray());
                    signal.Text = value;
                    signal.TextChanged += (s, e) => Tell(f, signal.Text.Trim());
                    signal.MouseWheel += Still;
                    Put(signal, left, y, Room, 22, f);
                    break;
                case Field.As.Pick:
                    var pick = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, MaxDropDownItems = 16 };
                    var choices = f.Choices.ToList();
                    var now = value == "" ? f.Else : value;
                    if (!choices.Any(c => c.Key == now)) choices.Insert(0, new KeyValuePair<string, string>(now, now == "" ? "Pick one" : now + " (not here)"));
                    pick.Items.AddRange(choices.Select(c => (object)c.Value).ToArray());
                    pick.SelectedIndex = choices.FindIndex(c => c.Key == now);
                    pick.SelectedIndexChanged += (s, e) => { var v = choices[pick.SelectedIndex].Key; Tell(f, v == f.Else ? "" : v); };
                    pick.MouseWheel += Still;
                    Put(pick, left, y, Room, 22, f);
                    break;
                case Field.As.Number:
                    int n;
                    if (!int.TryParse(value == "" ? f.Else : value, out n)) n = f.Min;
                    var number = new NumericUpDown { Minimum = f.Min, Maximum = f.Max, Value = Math.Max(f.Min, Math.Min(f.Max, n)) };
                    number.ValueChanged += (s, e) => Tell(f, ((int)number.Value).ToString());
                    Put(number, left, y, 70, 22, f);
                    break;
                case Field.As.Place:
                    var where = new Label { Text = PlaceText(set), TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
                    var button = new Button { Text = "Pick on the map" };
                    button.Click += (s, e) => PickPlace(f);
                    Put(button, left, y, 112, 25, f);
                    Put(where, left + 118, y, Math.Max(20, Room - 118), 25);
                    y += 3;
                    break;
                case Field.As.Path:
                    int points = WorldLayout.PathOf(value).Count;
                    var draw = new Button { Text = points == 0 ? "Click it on the map" : "Click it anew" };
                    draw.Click += (s, e) => PickPath();
                    Put(draw, left, y, 112, 25, f);
                    Put(new Label { Text = points == 0 ? "No path yet" : points == 1 ? "1 stop" : points + " stops", TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true }, left + 118, y, Math.Max(20, Room - 118), 25);
                    y += 3;
                    break;
            }
            return y + 30;
        }

        /// <summary>Rolling the wheel over a list scrolls the panel, and must not change what is picked.</summary>
        static void Still(object sender, MouseEventArgs e)
        {
            var handled = e as HandledMouseEventArgs;
            if (handled != null && !((ComboBox)sender).DroppedDown) handled.Handled = true;
        }

        void Put(Control c, int x, int y, int w, int h, Field f = null)
        {
            c.SetBounds(x, y, w, h);
            if (w > 120) c.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right;
            if (f != null) { c.Name = f.Key; if (f.Help != "") tips.SetToolTip(c, f.Help); }
            Controls.Add(c);
        }

        void Tell(Field f, string value)
        {
            if (!filling && shown != null) Change(f.Key, value);
        }

        /// <summary>Finishes a name that is still being typed.</summary>
        public void Finish()
        {
            foreach (var box in Controls.OfType<TextBox>().Where(b => !b.Multiline && b.Text.Trim() != shown[b.Name]).ToList()) Change(box.Name, box.Text.Trim());
        }
    }
}
