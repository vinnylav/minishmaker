using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using MinishMaker.Core;
using MinishMaker.Core.ChangeTypes;

namespace MinishMaker.UI
{
    /// <summary>
    /// Phases: other drawings of the open room that a signal turns on. They are set up on the Room tab, and the button beside the layers picks
    /// which one shows and is drawn in. Room keeps the tiles, and WorldLayout.Phases the signals.
    /// </summary>
    public partial class MainWindow
    {
        ToolStripDropDownButton phaseButton;

        bool HasPhases { get { return World != null && currentRoom != null && World.Phases.ContainsKey(HereId); } }

        void SetUpPhases()
        {
            phaseButton = new ToolStripDropDownButton("Phase 1") { DisplayStyle = ToolStripItemDisplayStyle.Text, Font = Theme.Bold, Alignment = ToolStripItemAlignment.Right, Visible = false, ToolTipText = "Which phase of this room you see and draw in. The Room tab says what turns each one on." };
            phaseButton.DropDownItems.Add("Phase 1"); // or it would not open
            phaseButton.DropDownOpening += (s, e) =>
            {
                phaseButton.DropDownItems.Clear();
                foreach (int n in World.PhasesOf(HereId))
                {
                    int phase = n;
                    phaseButton.DropDownItems.Add(new ToolStripMenuItem(PhaseName(n), null, (q, a) => TryPlace(() => PickPhase(phase))) { Checked = n == currentRoom.Phase });
                }
                phaseButton.DropDownItems.Add(new ToolStripSeparator());
                phaseButton.DropDownItems.Add("Set up the phases...", null, (q, a) => PickSide(1));
            };
            optionBar.Items.Add(phaseButton);
        }

        string PhaseName(int phase)
        {
            if (phase == 1) return "Phase 1: how it starts";
            var when = World.PhaseOf(HereId, phase)["when"].Trim();
            return "Phase " + phase + ": " + (when == "" ? "no signal yet" : "\"" + when + "\" is on");
        }

        /// <summary>The board knows the phases, so a room with some needs it.</summary>
        void FindPhases()
        {
            if (worldWindow == null && Enumerable.Range(2, WorldLayout.MostPhases - 1).Any(n => Project.Instance.IsChanged(currentArea, currentRoom.Index, PhaseDataChange.TypeOf(n, 2)) || Project.Instance.IsChanged(currentArea, currentRoom.Index, PhaseDataChange.TypeOf(n, 1)))) Board();
            SyncPhase();
        }

        /// <summary>After any change to the world: the phase that shows may be gone now, or have another signal.</summary>
        internal void SyncPhase()
        {
            if (phaseButton == null) return;
            if (currentRoom != null && currentRoom.Phase > 1 && (World == null || World.PhaseOf(HereId, currentRoom.Phase) == null)) PickPhase(1);
            phaseButton.Visible = HasPhases;
            if (HasPhases) phaseButton.Text = "Phase " + currentRoom.Phase;
        }

        /// <summary>Shows a phase of the open room, to draw in it.</summary>
        void PickPhase(int phase)
        {
            if (currentRoom == null) return;
            ShowOwn();
            EndStroke();
            if (grab != null) LetGo();
            currentRoom.ShowPhase(phase);
            PhaseShown();
            statusText.Text = "You see phase " + phase + " of this room, and draw in it.";
        }

        /// <summary>Strokes are turned into tiles in the room's own drawing.</summary>
        internal void FirstPhase() { if (currentRoom != null && currentRoom.Phase > 1) PickPhase(1); }

        void PhaseShown()
        {
            mapLayers = currentRoom.DrawRoom(currentArea, true, true);
            UpdateViewLayer(viewLayer);
            SyncPhase();
            ShowDetails();
        }

        void AddPhase()
        {
            if (currentRoom.GroundIsPicture) throw new InvalidOperationException("This house is one picture, so it can't have other drawings.");
            var there = World.PhasesOf(HereId);
            int phase = there.Max() < WorldLayout.MostPhases ? there.Max() + 1 : Enumerable.Range(2, WorldLayout.MostPhases - 1).FirstOrDefault(n => !there.Contains(n));
            if (phase == 0) throw new InvalidOperationException("A room can have " + WorldLayout.MostPhases + " phases at most.");
            ShowOwn();
            EndStroke();
            if (grab != null) LetGo();
            var id = HereId;
            EditDetails("add phase " + phase, w => w.AddPhase(id, phase));
            histories.Remove(currentArea + "-" + currentRoom.Index + "-" + phase);
            currentRoom.AddPhase(phase);
            PhaseShown();
            statusText.Text = "Phase " + phase + " starts as a copy. Pick its signal, then draw what changes.";
        }

        void RemovePhase(int phase)
        {
            var id = HereId;
            int gone = 0;
            EditDetails("remove phase " + phase, w => gone = w.RemovePhase(id, phase));
            SyncPhase();
            ShowDetails();
            statusText.Text = "Phase " + phase + " is gone" + (gone == 0 ? "" : ", with " + gone + (gone == 1 ? " thing that was" : " things that were") + " only there in it") + ". Ctrl + Z brings it back.";
        }

        /// <summary>For something that can be in one phase only.</summary>
        Field OnlyIn(string label, string all = "In every phase")
        {
            return Field.Pick("phase", label, new[] { new KeyValuePair<string, string>("", all) }.Concat(World.PhasesOf(HereId).Select(n => new KeyValuePair<string, string>(n.ToString(), PhaseName(n)))).ToArray());
        }

        // ---- on the Room tab

        IEnumerable<Field> PhaseFields()
        {
            yield return Field.Note("Phases are other drawings of this same room, such as a valley before and after a flood. A signal turns one on. Chests, exits and neighbors stay the same.");
            if (HasPhases)
            {
                yield return Field.Pick("phase", "You see and draw in", World.PhasesOf(HereId).Select(n => new KeyValuePair<string, string>(n.ToString(), PhaseName(n))).ToArray());
                foreach (int n in World.PhasesOf(HereId).Skip(1))
                {
                    int phase = n;
                    yield return Field.Signal("when:" + n, "Phase " + n + " shows while this signal is on", "Anything that turns on a signal can do it: a boss, a lever, a cutscene, a quest. If more than one phase is on, the highest number shows.");
                    yield return Field.Tick("wait:" + n, "Phase " + n + " waits until Link comes back", "Off: the screen fades out and in, and the room changes while Link stands in it.");
                    yield return Field.Button("Remove phase " + n, () => TryPlace(() => RemovePhase(phase)));
                }
            }
            yield return Field.Button("Add phase " + (World.PhasesOf(HereId).Max() + 1 > WorldLayout.MostPhases ? "" : (World.PhasesOf(HereId).Max() + 1).ToString()), () => TryPlace(AddPhase));
        }

        WorldLayout.Settings PhaseValues()
        {
            var all = World.SetupOf(HereId).Copy();
            all["phase"] = currentRoom.Phase.ToString();
            all["keep"] = WorldDungeons.Keeps(World, HereId) ? "1" : "";
            foreach (int n in World.PhasesOf(HereId).Skip(1))
                foreach (var key in new[] { "when", "wait" }) all[key + ":" + n] = World.PhaseOf(HereId, n)[key];
            return all;
        }

        WorldLayout.Settings RoomValues() { var all = PhaseValues(); EventValues(all); return all; }

        /// <summary>A change on the Room tab. False if it is not about phases.</summary>
        bool ChangePhase(string key, string value)
        {
            var parts = key.Split(':');
            int phase;
            if (key == "phase" && int.TryParse(value, out phase)) { BeginInvoke((Action)(() => TryPlace(() => PickPhase(phase)))); return true; } // later, because this fills the panel anew
            if (parts.Length != 2 || !int.TryParse(parts[1], out phase) || World.PhaseOf(HereId, phase) == null) return false;
            var id = HereId;
            EditDetails("phase " + id + key, w => w.PhaseOf(id, phase)[parts[0]] = value);
            return true;
        }
    }
}
