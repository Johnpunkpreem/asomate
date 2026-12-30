using System;
using System.Drawing;
using System.Windows.Forms;

namespace Asomate
{
    /// <summary>Boton sobre el video: cuatro esquinas hacia fuera (agrandar) o hacia dentro (volver).</summary>
    sealed class ExpandButton : Control
    {
        readonly ToolTip tip = new ToolTip();
        bool expanded;
        bool hot;

        public ExpandButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            Font = new Font("Segoe UI", 12f);
            int side = Font.Height + 14;
            Size = new Size(side, side);
            Cursor = Cursors.Hand;
            // La ventana del video nunca es la activa.
            tip.ShowAlways = true;
        }

        public void SetExpanded(bool value)
        {
            if (AccessibleName != null && value == expanded) return;
            expanded = value;
            string text = Texts.Get(value ? "full_exit" : "full_enter");
            AccessibleName = text;
            tip.SetToolTip(this, text);
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            hot = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hot = false;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(hot ? Color.FromArgb(0xFF, 0xA7, 0x26) : Color.FromArgb(0x20, 0x20, 0x20));
            int near = Width / 4, far = Width - near - 1, arm = Width / 6;
            using (Pen pen = new Pen(hot ? Color.Black : Color.White, Math.Max(2, Width / 16)))
            {
                foreach (int x in new[] { near, far })
                {
                    foreach (int y in new[] { near, far })
                    {
                        int inX = x == near ? arm : -arm, inY = y == near ? arm : -arm;
                        // El vertice queda en la esquina de fuera, o en la de dentro.
                        Point corner = expanded ? new Point(x + inX, y + inY) : new Point(x, y);
                        Point sideX = expanded ? new Point(x, y + inY) : new Point(x + inX, y);
                        Point sideY = expanded ? new Point(x + inX, y) : new Point(x, y + inY);
                        e.Graphics.DrawLines(pen, new[] { sideX, corner, sideY });
                    }
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) tip.Dispose();
            base.Dispose(disposing);
        }
    }
}
