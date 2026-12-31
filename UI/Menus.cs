using System;
using System.Drawing;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

namespace MinishMaker.UI
{
    /// <summary>
    /// Keeps drop-down menus inside their window. A menu on a button at the right edge opens to the left,
    /// and so does a submenu that has no room on the right. Otherwise Windows may put it on the next monitor.
    /// </summary>
    static class Menus
    {
        static readonly ConditionalWeakTable<object, object> kept = new ConditionalWeakTable<object, object>();

        /// <summary>Looks after every menu of a bar, also the ones that are added later. Doing it twice does no harm.</summary>
        public static void KeepInside(ToolStrip strip)
        {
            object done;
            if (kept.TryGetValue(strip, out done)) return;
            kept.Add(strip, "");
            foreach (var item in strip.Items.OfType<ToolStripDropDownItem>().ToList()) Keep(item);
            strip.ItemAdded += (s, e) => { var item = e.Item as ToolStripDropDownItem; if (item != null) Keep(item); };
        }

        static void Keep(ToolStripDropDownItem item)
        {
            object done;
            if (kept.TryGetValue(item, out done)) return;
            kept.Add(item, "");
            item.DropDownOpening += (s, e) =>
            {
                try
                {
                    Aim(item);
                    foreach (var sub in item.DropDownItems.OfType<ToolStripDropDownItem>().ToList()) Keep(sub);
                }
                catch (Exception) { } // a menu that opens the usual way is better than none
            };
            item.DropDownOpened += (s, e) => { try { Pull(item); } catch (Exception) { } };
        }

        /// <summary>The window that a menu item belongs to, through the menus that it is in.</summary>
        static Form FormOf(ToolStripItem item)
        {
            for (int i = 0; i < 16 && item != null; i++)
            {
                var menu = item.Owner as ToolStripDropDown;
                if (menu == null) return item.Owner == null ? null : item.Owner.FindForm();
                if (menu.OwnerItem == null)
                {
                    var popup = menu as ContextMenuStrip;
                    return popup == null || popup.SourceControl == null ? null : popup.SourceControl.FindForm();
                }
                item = menu.OwnerItem;
            }
            return null;
        }

        /// <summary>Which way a menu opens so that it stays in its window, given where its button is and how wide it will be.</summary>
        internal static ToolStripDropDownDirection Way(Rectangle button, int width, Rectangle window, bool onBar)
        {
            if (onBar) return button.Left + width > window.Right && button.Right - width >= window.Left ? ToolStripDropDownDirection.BelowLeft : ToolStripDropDownDirection.BelowRight;
            return button.Right + width > window.Right && button.Left - width >= window.Left ? ToolStripDropDownDirection.Left : ToolStripDropDownDirection.Right;
        }

        /// <summary>The part of the screen that a menu of this item may cover: its window, as far as that is on its monitor.</summary>
        static Rectangle Room(ToolStripDropDownItem item)
        {
            var form = FormOf(item);
            if (item.Owner == null || form == null || !item.HasDropDownItems) return Rectangle.Empty;
            var window = form.RectangleToScreen(form.ClientRectangle);
            window.Intersect(Screen.FromControl(form).WorkingArea);
            return window;
        }

        /// <summary>A bar that lies flat opens its menus below it. A bar that stands, like a menu, opens them beside it.</summary>
        static bool OnBar(ToolStrip owner) { return !(owner is ToolStripDropDown) && owner.Orientation == Orientation.Horizontal; }

        static void Aim(ToolStripDropDownItem item)
        {
            var window = Room(item);
            if (window.Width <= 0) return;
            var button = item.Owner.RectangleToScreen(item.Bounds);
            int width = item.DropDown.GetPreferredSize(Size.Empty).Width;
            item.DropDownDirection = Way(button, width, window, OnBar(item.Owner));
        }

        /// <summary>Where the left side of an open menu belongs, if it is past the right side of the window.</summary>
        internal static int Left(Rectangle menu, Rectangle button, Rectangle window, bool onBar)
        {
            if (menu.Right <= window.Right) return menu.Left;
            int left = onBar ? button.Right - menu.Width : button.Left - menu.Width;
            if (left < window.Left) left = window.Right - menu.Width; // no room on that side either: as far in as it goes
            return Math.Max(window.Left, left);
        }

        /// <summary>The last word, once the menu is open: if it still sticks out on the right, it is moved in.</summary>
        static void Pull(ToolStripDropDownItem item)
        {
            var window = Room(item);
            if (window.Width <= 0 || !item.DropDown.Visible) return;
            var menu = item.DropDown.Bounds;
            int left = Left(menu, item.Owner.RectangleToScreen(item.Bounds), window, OnBar(item.Owner));
            if (left != menu.Left) item.DropDown.Left = left;
        }
    }
}
