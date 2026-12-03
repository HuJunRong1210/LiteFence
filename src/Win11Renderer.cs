using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace LiteFence
{
    public sealed class Win11Palette
    {
        public bool IsDark { get; private set; }
        public Color WindowBack { get; private set; }
        public Color HeaderBack { get; private set; }
        public Color WindowBorder { get; private set; }
        public Color HeaderDivider { get; private set; }
        public Color TitleText { get; private set; }
        public Color ItemText { get; private set; }
        public Color MutedText { get; private set; }
        public Color AccentColor { get; private set; }
        public Color ItemHoverFill { get; private set; }
        public Color ItemSelectedFill { get; private set; }
        public Color ItemSelectedBorder { get; private set; }
        public Color PillBack { get; private set; }
        public Color PillHoverBack { get; private set; }
        public Color ScrollThumb { get; private set; }
        public Color DropHighlight { get; private set; }

        public Color MenuBack { get; private set; }
        public Color MenuBorder { get; private set; }
        public Color MenuItemHover { get; private set; }
        public Color MenuSeparator { get; private set; }

        public static Win11Palette Create(bool isDark)
        {
            Win11Palette p = new Win11Palette();
            p.IsDark = isDark;
            if (isDark)
            {
                p.WindowBack = Color.FromArgb(32, 32, 32);
                p.HeaderBack = Color.FromArgb(42, 42, 42);
                p.WindowBorder = Color.FromArgb(64, 64, 64);
                p.HeaderDivider = Color.FromArgb(54, 54, 54);
                p.TitleText = Color.FromArgb(245, 245, 245);
                p.ItemText = Color.FromArgb(238, 238, 238);
                p.MutedText = Color.FromArgb(158, 158, 158);
                p.AccentColor = Color.FromArgb(96, 205, 255);
                p.ItemHoverFill = Color.FromArgb(26, 255, 255, 255);
                p.ItemSelectedFill = Color.FromArgb(46, 96, 205, 255);
                p.ItemSelectedBorder = Color.FromArgb(160, 96, 205, 255);
                p.PillBack = Color.FromArgb(56, 56, 56);
                p.PillHoverBack = Color.FromArgb(72, 72, 72);
                p.ScrollThumb = Color.FromArgb(120, 255, 255, 255);
                p.DropHighlight = Color.FromArgb(50, 96, 205, 255);

                p.MenuBack = Color.FromArgb(44, 44, 44);
                p.MenuBorder = Color.FromArgb(68, 68, 68);
                p.MenuItemHover = Color.FromArgb(62, 62, 62);
                p.MenuSeparator = Color.FromArgb(66, 66, 66);
            }
            else
            {
                p.WindowBack = Color.FromArgb(245, 246, 248);
                p.HeaderBack = Color.FromArgb(234, 237, 241);
                p.WindowBorder = Color.FromArgb(212, 215, 220);
                p.HeaderDivider = Color.FromArgb(220, 223, 228);
                p.TitleText = Color.FromArgb(26, 26, 26);
                p.ItemText = Color.FromArgb(30, 30, 30);
                p.MutedText = Color.FromArgb(110, 114, 120);
                p.AccentColor = Color.FromArgb(0, 103, 192);
                p.ItemHoverFill = Color.FromArgb(16, 0, 0, 0);
                p.ItemSelectedFill = Color.FromArgb(28, 0, 103, 192);
                p.ItemSelectedBorder = Color.FromArgb(150, 0, 103, 192);
                p.PillBack = Color.FromArgb(222, 226, 232);
                p.PillHoverBack = Color.FromArgb(206, 211, 219);
                p.ScrollThumb = Color.FromArgb(110, 0, 0, 0);
                p.DropHighlight = Color.FromArgb(36, 0, 103, 192);

                p.MenuBack = Color.FromArgb(249, 249, 249);
                p.MenuBorder = Color.FromArgb(216, 216, 216);
                p.MenuItemHover = Color.FromArgb(232, 235, 240);
                p.MenuSeparator = Color.FromArgb(225, 225, 225);
            }
            return p;
        }
    }

    internal static class Win11Draw
    {
        public static GraphicsPath CreateRoundedRect(RectangleF bounds, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            if (radius <= 0.1f)
            {
                path.AddRectangle(bounds);
                return path;
            }
            float d = radius * 2f;
            if (d > bounds.Width) d = bounds.Width;
            if (d > bounds.Height) d = bounds.Height;
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void FillRoundedRect(Graphics g, Brush brush, RectangleF bounds, float radius)
        {
            using (GraphicsPath path = CreateRoundedRect(bounds, radius))
            {
                g.FillPath(brush, path);
            }
        }

        public static void DrawRoundedRect(Graphics g, Pen pen, RectangleF bounds, float radius)
        {
            using (GraphicsPath path = CreateRoundedRect(bounds, radius))
            {
                g.DrawPath(pen, path);
            }
        }

        public static Color WithAlpha(Color color, int alpha)
        {
            if (alpha < 0) alpha = 0;
            if (alpha > 255) alpha = 255;
            return Color.FromArgb(alpha, color.R, color.G, color.B);
        }

        public static Color WithAlphaScaled(Color color, float factor)
        {
            if (factor <= 0f) return Color.FromArgb(0, color.R, color.G, color.B);
            if (factor >= 1f) return color;
            int a = (int)Math.Round(color.A * factor);
            return Color.FromArgb(a, color.R, color.G, color.B);
        }

        public static Font CreateUiFont(float size, FontStyle style)
        {
            string[] candidates = new string[] { "Segoe UI Variable Text", "Microsoft YaHei UI", "Segoe UI" };
            foreach (string name in candidates)
            {
                try
                {
                    using (FontFamily ff = new FontFamily(name))
                    {
                        if (ff.IsStyleAvailable(style))
                        {
                            return new Font(ff, size, style, GraphicsUnit.Point);
                        }
                    }
                }
                catch
                {
                }
            }
            return new Font(SystemFonts.MessageBoxFont.FontFamily, size, style, GraphicsUnit.Point);
        }
    }

    internal sealed class Win11MenuColorTable : ProfessionalColorTable
    {
        private readonly Win11Palette _palette;

        public Win11MenuColorTable(Win11Palette palette)
        {
            _palette = palette;
        }

        public override Color ToolStripDropDownBackground { get { return _palette.MenuBack; } }
        public override Color MenuBorder { get { return _palette.MenuBorder; } }
        public override Color MenuItemBorder { get { return Color.Transparent; } }
        public override Color MenuItemSelected { get { return _palette.MenuItemHover; } }
        public override Color MenuItemSelectedGradientBegin { get { return _palette.MenuItemHover; } }
        public override Color MenuItemSelectedGradientEnd { get { return _palette.MenuItemHover; } }
        public override Color ImageMarginGradientBegin { get { return _palette.MenuBack; } }
        public override Color ImageMarginGradientMiddle { get { return _palette.MenuBack; } }
        public override Color ImageMarginGradientEnd { get { return _palette.MenuBack; } }
        public override Color SeparatorDark { get { return _palette.MenuSeparator; } }
        public override Color SeparatorLight { get { return _palette.MenuSeparator; } }
        public override Color CheckBackground { get { return _palette.ItemSelectedFill; } }
        public override Color CheckSelectedBackground { get { return _palette.ItemSelectedFill; } }
        public override Color CheckPressedBackground { get { return _palette.ItemSelectedFill; } }
    }

    internal sealed class Win11MenuRenderer : ToolStripProfessionalRenderer
    {
        private readonly Win11Palette _palette;

        public Win11MenuRenderer(Win11Palette palette)
            : base(new Win11MenuColorTable(palette))
        {
            _palette = palette;
            RoundedEdges = true;
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using (SolidBrush b = new SolidBrush(_palette.MenuBack))
            {
                e.Graphics.FillRectangle(b, e.AffectedBounds);
            }
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            if (e.Item.Selected && e.Item.Enabled)
            {
                RectangleF rect = new RectangleF(4, 2, e.Item.Width - 8, e.Item.Height - 4);
                using (SolidBrush b = new SolidBrush(_palette.MenuItemHover))
                {
                    Win11Draw.FillRoundedRect(e.Graphics, b, rect, 5f);
                }
            }
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? _palette.ItemText : _palette.MutedText;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = e.ImageRectangle;
            using (Pen pen = new Pen(_palette.AccentColor, 1.8f))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                PointF p1 = new PointF(r.Left + r.Width * 0.22f, r.Top + r.Height * 0.52f);
                PointF p2 = new PointF(r.Left + r.Width * 0.44f, r.Top + r.Height * 0.74f);
                PointF p3 = new PointF(r.Left + r.Width * 0.80f, r.Top + r.Height * 0.28f);
                e.Graphics.DrawLines(pen, new PointF[] { p1, p2, p3 });
            }
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            using (Pen p = new Pen(_palette.MenuSeparator))
            {
                e.Graphics.DrawLine(p, 8, y, e.Item.Width - 8, y);
            }
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using (Pen p = new Pen(_palette.MenuBorder))
            {
                Rectangle r = new Rectangle(0, 0, e.AffectedBounds.Width - 1, e.AffectedBounds.Height - 1);
                e.Graphics.DrawRectangle(p, r);
            }
        }
    }
}
