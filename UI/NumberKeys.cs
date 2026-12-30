using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Forms;

namespace MinishMaker.UI
{
    /// <summary>Lets the up and down keys change the number in a box: by 1, or with Shift by 10 (16 in boxes that count in hex).</summary>
    public class NumberKeys : IMessageFilter
    {
        class Rule
        {
            public int Min, Max;
            public bool Decimal;
        }

        static readonly Dictionary<string, Rule> rules = new Dictionary<string, Rule>();

        static void Add(int max, string names) { foreach (var n in names.Split(' ')) rules[n] = new Rule { Max = max }; }

        static NumberKeys()
        {
            rules["xDimBox"] = new Rule { Min = 15, Max = 63, Decimal = true };
            rules["yDimBox"] = new Rule { Min = 10, Max = 63, Decimal = true };
            rules["itemAmount"] = new Rule { Max = 255, Decimal = true };
            Add(0xF, "tLPalette tRPalette bLPalette bRPalette");
            Add(0xFF, "entityType entityId unknown areaNameId areaSongId destArea destRoom exitHeight warpShape objectIdValue objectTypeValue unknownBox data1Box data2Box data3Box data4Box data5Box");
            Add(0x3F, "xPosition yPosition");
            Add(1395, "mTType");
            Add(0x7FFF, "mapX mapY");
            Add(0xFFFF, "warpX warpY destX destY soundId posXBox posYBox flag1Box flag2Box");
        }

        public bool PreFilterMessage(ref Message m)
        {
            const int KeyDownMessage = 0x100;
            if (m.Msg != KeyDownMessage) return false;
            var key = (Keys)(int)(m.WParam.ToInt64() & 0xFFFF);
            if (key != Keys.Up && key != Keys.Down) return false;
            var mods = Control.ModifierKeys;
            if ((mods & (Keys.Control | Keys.Alt)) != 0) return false;
            return Step(Control.FromHandle(m.HWnd) as TextBox, key == Keys.Up ? 1 : -1, (mods & Keys.Shift) != 0);
        }

        /// <summary>True if this box takes numbers, so that the key is used up.</summary>
        public static bool Step(TextBox box, int way, bool big)
        {
            Rule rule;
            if (box == null || !box.Enabled || box.ReadOnly || !rules.TryGetValue(box.Name, out rule)) return false;
            string text = box.Text.Trim(), prefix = "";
            if (!rule.Decimal && text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) { prefix = text.Substring(0, 2); text = text.Substring(2); }
            int value;
            bool number = int.TryParse(text, rule.Decimal ? NumberStyles.None : NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value);
            if (!number && text != "") return true;
            value = number ? value + way * (big ? rule.Decimal ? 10 : 16 : 1) : rule.Min;
            value = Math.Max(rule.Min, Math.Min(rule.Max, value));
            string now = prefix + (rule.Decimal ? value.ToString(CultureInfo.InvariantCulture) : value.ToString("X").PadLeft(Math.Min(text.Length, 4), '0'));
            if (now != box.Text) box.Text = now;
            box.SelectAll(); // so that typing replaces it
            return true;
        }
    }
}
