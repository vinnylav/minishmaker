using System;
using System.Drawing;
using System.Windows.Forms;

namespace MinishMaker.UI
{
    public partial class ResizeRoomDialog : Form
    {
        public ResizeRoomDialog(Point roomSize)
        {
            InitializeComponent();
            this.confirmation.DialogResult = DialogResult.OK;
            this.AcceptButton = confirmation;
            this.xDimBox.Text = roomSize.X + "";
            this.yDimBox.Text = roomSize.Y + "";
            this.Shown += (s, e) => { xDimBox.Focus(); xDimBox.SelectAll(); };
        }

        public Point GetDims()
        {
            byte x, y; // an empty box counts as 0, which is refused as too small
            byte.TryParse(this.xDimBox.Text, out x);
            byte.TryParse(this.yDimBox.Text, out y);
            return new Point(x, y);
        }
    }
}
