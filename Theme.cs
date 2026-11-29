using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace DfuGuide
{
    internal static class Theme
    {
        internal static readonly Color Canvas = Color.FromArgb(11, 16, 29);
        internal static readonly Color Rail = Color.FromArgb(15, 21, 38);
        internal static readonly Color Card = Color.FromArgb(20, 29, 51);
        internal static readonly Color Selected = Color.FromArgb(32, 48, 89);
        internal static readonly Color Border = Color.FromArgb(47, 63, 98);
        internal static readonly Color Ink = Color.FromArgb(244, 247, 255);
        internal static readonly Color Muted = Color.FromArgb(170, 185, 217);
        internal static readonly Color Blue = Color.FromArgb(147, 179, 255);
        internal static readonly Color Primary = Color.FromArgb(81, 111, 241);
        internal static readonly Color Cyan = Color.FromArgb(105, 216, 255);
        internal static readonly Color Mint = Color.FromArgb(111, 229, 190);
        internal static readonly Color Amber = Color.FromArgb(255, 199, 120);

        internal static GraphicsPath Round(RectangleF bounds, float radius)
        {
            var p = new GraphicsPath();
            radius = Math.Min(radius, Math.Min(bounds.Width, bounds.Height) / 2f);
            if (radius <= 0)
            {
                p.AddRectangle(bounds);
                return p;
            }

            float d = radius * 2;
            p.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            p.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            p.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            p.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        internal static float Dpi(Graphics graphics) { return graphics.DpiX / 96f; }
    }

    internal sealed class CardPanel : Panel
    {
        private readonly Color first, second, outline;
        private readonly int radius;

        internal CardPanel(Color first, Color second, Color outline, int radius)
        {
            this.first = first;
            this.second = second;
            this.outline = outline;
            this.radius = radius;
            BackColor = Color.Transparent;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width < 2 || Height < 2) return;
            var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var shape = Theme.Round(bounds, radius * Theme.Dpi(e.Graphics)))
            using (var fill = new LinearGradientBrush(bounds, first, second, 14f))
            using (var border = new Pen(outline))
            {
                e.Graphics.FillPath(fill, shape);
                e.Graphics.DrawPath(border, shape);
            }
            base.OnPaint(e);
        }
    }

    internal sealed class CountdownDial : Control
    {
        private readonly Font numberFont = new Font("Segoe UI", 42, FontStyle.Bold);
        private readonly Font captionFont = new Font("Segoe UI", 8, FontStyle.Bold);
        private string caption = "";
        private double remaining;
        private bool timed;

        internal CountdownDial()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            AccessibleRole = AccessibleRole.StaticText;
            TabStop = false;
        }

        internal void SetFrame(string number, string label, double fraction, bool running)
        {
            if (Text == number && caption == label && remaining == fraction && timed == running) return;
            Text = number;
            caption = label;
            remaining = fraction;
            timed = running;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            float scale = Theme.Dpi(g);
            float midX = Width / 2f, midY = Height / 2f;
            float radius = Math.Min(84 * scale, Math.Min(midX, midY) - 13 * scale);
            if (radius <= 0) return;
            var ring = new RectangleF(midX - radius, midY - radius, radius * 2, radius * 2);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var background = new SolidBrush(Color.FromArgb(20, 32, 57)))
                g.FillEllipse(background, ring);
            using (var marks = new Pen(Color.FromArgb(102, Theme.Blue), scale))
            {
                for (int i = 0; i < 36; i++)
                {
                    double angle = i * Math.PI / 18;
                    float dx = (float)Math.Cos(angle), dy = (float)Math.Sin(angle);
                    float from = radius + (i % 3 == 0 ? 7 : 9) * scale;
                    float to = radius + 12 * scale;
                    g.DrawLine(marks, midX + dx * from, midY + dy * from, midX + dx * to, midY + dy * to);
                }
            }
            using (var idle = new Pen(Color.FromArgb(62, Theme.Blue), 5 * scale))
                g.DrawEllipse(idle, ring);
            using (var arc = new Pen(Theme.Cyan, 5 * scale))
            {
                arc.StartCap = arc.EndCap = LineCap.Round;
                g.DrawArc(arc, ring, -90, timed ? Math.Max(2, (float)remaining * 360) : 42);
            }

            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            using (var numberInk = new SolidBrush(Theme.Ink))
            using (var captionInk = new SolidBrush(Theme.Cyan))
            using (var centered = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.DrawString(Text, numberFont, numberInk, new PointF(midX, midY - 9 * scale), centered);
                g.DrawString(caption, captionFont, captionInk, new PointF(midX, midY + 38 * scale), centered);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                numberFont.Dispose();
                captionFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal sealed class GuideButton : Button
    {
        internal bool IsPrimary { get; set; }
        internal bool IsNavigation { get; set; }
        internal bool IsCurrent { get; set; }
        internal int Symbol { get; set; }
        private bool hover, pressed;

        internal GuideButton()
        {
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            UseVisualStyleBackColor = false;
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.AllPaintingInWmPaint | ControlStyles.Opaque, true);
            Cursor = Cursors.Hand;
            Font = new Font("Segoe UI Semibold", 10f);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            using (var background = new SolidBrush(BackColor))
                g.FillRectangle(background, ClientRectangle);
            if (Width < 4 || Height < 4) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float scale = Theme.Dpi(e.Graphics);
            var bounds = new Rectangle(1, 1, Width - 3, Height - 3);
            Color fill = IsPrimary ? Theme.Primary : Theme.Card;
            Color border = IsPrimary ? fill : Theme.Border;
            Color ink = IsPrimary ? Color.White : Theme.Ink;
            if (IsNavigation)
            {
                fill = IsCurrent ? Theme.Selected : (Enabled && hover ? Theme.Card : BackColor);
                border = IsCurrent || (Enabled && hover) ? Theme.Border : fill;
                ink = IsCurrent ? Theme.Ink : Theme.Muted;
            }
            else if (!Enabled)
            {
                fill = BackColor;
                ink = Theme.Muted;
                border = Theme.Border;
            }
            else if (hover) fill = ControlPaint.Light(fill, 0.10f);
            if (pressed && Enabled) fill = ControlPaint.Dark(fill, 0.12f);

            bool primary = IsPrimary && Enabled;
            Color end = hover ? Color.FromArgb(74, 139, 245) : Color.FromArgb(69, 105, 219);
            if (pressed) end = ControlPaint.Dark(end, 0.12f);
            using (var path = Theme.Round(bounds, bounds.Height / 2f))
            using (Brush brush = primary ? (Brush)new LinearGradientBrush(bounds, fill, end, 6f) : new SolidBrush(fill))
            using (var pen = new Pen(Focused ? Theme.Cyan : border))
            {
                g.FillPath(brush, path);
                g.DrawPath(pen, path);
            }

            TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix |
                TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine;
            if (IsNavigation)
            {
                DrawDevice(g, scale, IsCurrent ? Theme.Cyan : ink, Symbol);
                int left = (int)(46 * scale);
                TextRenderer.DrawText(g, Text, Font, new Rectangle(left, 0, Width - left - 28, Height),
                    ink, flags | TextFormatFlags.Left);
                if (IsCurrent)
                {
                    using (var marker = new SolidBrush(Theme.Cyan))
                        g.FillEllipse(marker, Width - 23 * scale, Height / 2f - 3 * scale, 6 * scale, 6 * scale);
                }
            }
            else
            {
                Rectangle text = bounds;
                if (primary)
                {
                    text.Width -= (int)(18 * scale);
                    float x = Width - 27 * scale, y = Height / 2f;
                    using (var arrow = new Pen(Color.White, 1.5f * scale))
                    {
                        arrow.StartCap = arrow.EndCap = LineCap.Round;
                        g.DrawLine(arrow, x - 7 * scale, y, x + 4 * scale, y);
                        g.DrawLines(arrow, new[] { new PointF(x, y - 4 * scale), new PointF(x + 4 * scale, y), new PointF(x, y + 4 * scale) });
                    }
                }
                TextRenderer.DrawText(g, Text, Font, text, ink, flags | TextFormatFlags.HorizontalCenter);
            }
        }

        private void DrawDevice(Graphics g, float scale, Color color, int symbol)
        {
            GraphicsState state = g.Save();
            g.TranslateTransform(14 * scale, Height / 2f - 9 * scale);
            g.ScaleTransform(scale, scale);
            using (var pen = new Pen(color, 1.45f))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                if (symbol == 3)
                {
                    g.DrawRectangle(pen, 0, 2, 20, 12);
                    g.DrawLine(pen, 7, 17, 13, 17);
                    g.DrawLine(pen, 10, 14, 10, 17);
                }
                else
                {
                    int width = symbol == 1 ? 15 : 11;
                    int x = (20 - width) / 2;
                    int y = symbol == 2 ? 2 : 0;
                    using (var outline = Theme.Round(new Rectangle(x, y, width, 18 - y), 2.5f))
                        g.DrawPath(pen, outline);
                    g.DrawLine(pen, 9, 15, 11, 15);
                }
            }
            g.Restore(state);
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { pressed = e.Button == MouseButtons.Left; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
    }
}
