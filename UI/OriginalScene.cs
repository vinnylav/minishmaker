using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using MinishMaker.Core;

namespace MinishMaker.UI
{
    /// <summary>
    /// Tells in plain words what a scene of the original game does. A scene is a script in the ROM: a list of commands for one character or object.
    /// Commands that only prepare things, such as the speed of a walk, are left out.
    /// </summary>
    public class OriginalScene
    {
        /// <summary>The steps in the order they lie in, and "or" where the scene can go two ways.</summary>
        public readonly List<string> Steps = new List<string>();
        /// <summary>The signals that this scene gives to others of the room, and those that it waits for.</summary>
        public int Gives, Needs;
        public readonly HashSet<int> Sets = new HashSet<int>(), Looks = new HashSet<int>(); // the same with what the room remembers
        public bool TurnsCamera;

        const int Start = 0x08000000, Texts = 0x109214, MostSteps = 60;
        const int CheckMessage = 0x0807F970, WaitSplash = 0x0808747C;

        static readonly Dictionary<int, OriginalScene> known = new Dictionary<int, OriginalScene>();
        static string rom; // whose scenes these are

        public static OriginalScene Of(int script)
        {
            if (rom != ROM.Instance.path) { known.Clear(); rom = ROM.Instance.path; }
            OriginalScene found;
            if (known.TryGetValue(script, out found)) return found;
            return known[script] = new OriginalScene(script);
        }

        static byte[] Rom { get { return ROM.Instance.romData; } }
        static int U16(int at) { return BitConverter.ToUInt16(Rom, at - Start); }
        static int I32(int at) { return BitConverter.ToInt32(Rom, at - Start); }
        static bool Inside(int at) { return at >= Start && at - Start + 12 <= Rom.Length; }

        OriginalScene(int script) { Follow(script, ""); }

        /// <summary>Whether the two wait for each other, and so only work together.</summary>
        public bool GoesWith(OriginalScene other)
        {
            return (Gives & other.Needs) != 0 || (Needs & other.Gives) != 0 || Sets.Overlaps(other.Looks) || Looks.Overlaps(other.Sets);
        }

        void Say(string who, string text)
        {
            text = (who == "" ? "" : who + ": ") + char.ToUpper(text[0]) + text.Substring(1);
            if (Steps.Count == 0 || Steps[Steps.Count - 1] != text) Steps.Add(text);
        }

        void Follow(int script, string who)
        {
            // All commands that can be reached, then in the order of the ROM, because that is how they were written.
            var ways = new HashSet<int>(); // where a jump goes
            var seen = new SortedSet<int>();
            var todo = new Stack<int>();
            todo.Push(script);
            while (todo.Count > 0)
                for (int at = todo.Pop(); Inside(at) && seen.Count < 4000 && seen.Add(at);)
                {
                    int word = U16(at), size = word >> 10, command = word & 0x3FF;
                    if (word == 0xFFFF || size == 0) break;
                    var to = new List<int>();
                    if (command >= 3 && command <= 5) to.Add(at + 2 + (short)U16(at + 2));
                    if (command == 6) for (int i = 1; i < size; i++) to.Add(at + i * 2 + (short)U16(at + i * 2));
                    if (command >= 7 && command <= 9) to.Add(I32(at + 2));
                    if (command == 10) for (int i = 1; i + 1 < size; i += 2) to.Add(I32(at + i * 2));
                    foreach (var t in to) { todo.Push(t); if (t > at) ways.Add(t); }
                    if (command == 3 || command == 7) break;
                    at += size * 2;
                }

            string asks = "";
            int wait = 0;
            bool open = true; // whether the command before this one leads here
            foreach (var at in seen.Where(q => q >= script).Concat(seen.Where(q => q < script)).ToList()) // parts that several scenes share can lie before it
            {
                int word = U16(at), size = word >> 10, c = word & 0x3FF;
                if (word == 0xFFFF || size == 0) { open = false; continue; }
                if (!open && ways.Contains(at) && Steps.Count > 0 && Steps.Count < MostSteps) Steps.Add("Or:");
                open = c != 3 && c != 7;
                int a = size > 1 ? U16(at + 2) : 0, number = (short)a;
                if (c != 0x31 && c != 0) { if (wait >= 60) Count(who, "waits " + Math.Round(wait / 60.0, 1).ToString(System.Globalization.CultureInfo.InvariantCulture) + " seconds"); wait = 0; }
                switch (c)
                {
                    case 4: case 5: case 8: case 9: if (asks != "") Count(who, asks); asks = ""; break;
                    case 0x0B: if (size > 2 && (I32(at + 2) & ~1) == WaitSplash) asks = "waits until something splashes into the water"; break;
                    case 0x0C: if (size > 4 && (I32(at + 2) & ~1) == CheckMessage) asks = "goes on by what Link answered"; break;
                    case 0x0E: Needs |= I32(at + 2); break;
                    case 0x0F: case 0x10: asks = "looks whether Link has the " + ItemName(a); break;
                    case 0x12: case 0x13: case 0x14: asks = "looks whether something has happened in the story"; break;
                    case 0x15: Looks.Add(a); break;
                    case 0x16: case 0x17: asks = "looks whether Link is at a certain place"; break;
                    case 0x18: asks = "waits until Link talks to it"; break;
                    case 0x1A: asks = "looks whether Link has " + I32At(at, size) + " rupees"; break;
                    case 0x1C: asks = "goes on by what Link answered"; break;
                    case 0x1D: asks = "looks whether a kinstone was fused"; break;
                    case 0x1E: Count(who, "Link pays for what is for sale"); break;
                    case 0x24: asks = "looks whether Link is tiny"; break;
                    case 0x28: Gives |= I32(at + 2); Count(who, "gives a signal to the other parts of the scene"); break;
                    case 0x2A: case 0x2B: case 0x2D: Count(who, "the game remembers that this happened"); break;
                    case 0x2F: Sets.Add(a); Count(who, "gives a signal to others in the room"); break;
                    case 0x31: wait += a; break;
                    case 0x32: case 0x33: Needs |= I32(at + 2); Count(who, "waits for a signal from another part of the scene"); break;
                    case 0x35: Count(who, "waits until Link comes in"); break;
                    case 0x3E: Count(who, "the picture comes back"); break;
                    case 0x3F: Count(who, "the picture fades away"); break;
                    case 0x44: Count(who, "Link can move again"); break;
                    case 0x45: Count(who, "Link can't move"); break;
                    case 0x47: if (size > 2 && who == "") { Count(who, "Link plays his part"); Follow(I32(at + 2), "Link"); } break;
                    case 0x52: Count(who, "once Link talks to it, says " + Text(a, 0)); break;
                    case 0x5A: case 0x5B: case 0x5C: Count(who, "says " + Text(a, 0)); break;
                    case 0x5D: for (int i = 1; i < size; i++) Count(who, "says " + (size > 2 ? "one of these: " : "") + Text(U16(at + i * 2), 0)); break;
                    case 0x5F: Count(who, "Ezlo says " + Text(a, 0)); break;
                    case 0x57: Count(who, "waits for a fused kinstone"); break;
                    case 0x63: Count(who, "looks at Link"); break;
                    case 0x6D: Count(who, "walks ahead"); break;
                    case 0x6E: Count(who, "walks up"); break;
                    case 0x6F: Count(who, "walks to the right"); break;
                    case 0x70: Count(who, "walks down"); break;
                    case 0x71: Count(who, "walks to the left"); break;
                    case 0x72: case 0x73: Count(who, size > 2 ? "goes to column " + (a / 16 + 1) + ", row " + (U16(at + 4) / 16 + 1) : "goes to another place"); break;
                    case 0x75: case 0x77: Count(who, "goes to another place"); break;
                    case 0x76: Count(who, "goes to Link"); break;
                    case 0x7C: Count(who, "other music plays"); break;
                    case 0x7E: Count(who, "the music stops"); break;
                    case 0x7F: if (number != 0) Count(who, number > 0 ? "Link gets " + number + " rupees" : "Link loses " + -number + " rupees"); break;
                    case 0x80: Count(who, number > 0 ? "Link is healed" : "Link is hurt"); break;
                    case 0x81: Count(who, "Link gets one more heart"); break;
                    case 0x82: case 0x86: Count(who, "Link gets the " + ItemName(a)); break;
                    case 0x83: Count(who, "Link gets a kinstone"); break;
                    case 0x87: TurnsCamera = true; Count(who, "the camera turns to it"); break;
                    case 0x88: Count(who, "the camera goes back to Link"); break;
                    case 0x8A: Count(who, "the ground shakes"); break;
                }
            }
        }

        static int I32At(int at, int size) { return size > 2 ? I32(at + 2) : U16(at + 2); }

        void Count(string who, string text)
        {
            if (Steps.Count < MostSteps) Say(who, text);
            else if (Steps.Count == MostSteps) Steps.Add("And more.");
        }

        static string ItemName(int item) { return Enum.IsDefined(typeof(ItemType), (ItemType)item) ? MainWindow.Words((ItemType)item).ToLower() : "item " + item.ToString("X2"); }

        /// <summary>A text of the game in quotes. What Link can answer follows, with the words that each answer leads to.</summary>
        static string Text(int number, int deep)
        {
            try
            {
                int all = I32(Start + Texts + 4), bank = all + I32(all + (number >> 8) * 4), at = bank + I32(bank + (number & 255) * 4);
                var said = new StringBuilder();
                var answers = new StringBuilder();
                string leads = null; // what the answer that is being read leads to
                var choices = new List<string>();
                Action end = () => { if (leads != null && answers.ToString().Trim() != "") choices.Add("\"" + answers.ToString().Trim() + "\"" + leads); answers.Clear(); leads = null; };
                for (int n = 0; n < 1200; n++)
                {
                    int c = Rom[at++ - Start];
                    var to = leads == null ? said : answers;
                    if (c == 0) break;
                    switch (c)
                    {
                        case 1: case 2: case 9: case 12: case 15: at++; break;
                        case 3: case 7: at += 2; break;
                        case 4: if (Rom[at++ - Start] == 0x10) at++; break;
                        case 5:
                            int to1 = Rom[at++ - Start];
                            end();
                            if (to1 == 255) break;
                            int to2 = Rom[at++ - Start];
                            leads = deep < 1 && (to1 << 8 | to2) != 0 ? " (then: " + Text(to1 << 8 | to2, deep + 1) + ")" : "";
                            break;
                        case 6: to.Append(Rom[at++ - Start] == 0 ? "Link" : "..."); break;
                        case 8: case 11: break;
                        case 10: case 13: to.Append(' '); break;
                        default:
                            if (c < 32) break;
                            to.Append(c == 0x5C ? '\'' : c == 0x85 ? '\u2026' : c == 0x91 ? '\u2018' : c == 0x92 ? '\u2019' : c == 0x93 ? '\u201C' : c == 0x94 ? '\u201D' : c < 127 || c >= 0xA1 ? (char)c : ' ');
                            break;
                    }
                }
                end();
                return "\"" + System.Text.RegularExpressions.Regex.Replace(said.ToString(), " +", " ").Trim() + "\"" + (choices.Count == 0 ? "" : ". Link can answer " + string.Join(", ", choices));
            }
            catch (ArgumentException) { return "something"; }
            catch (IndexOutOfRangeException) { return "something"; }
        }
    }
}
