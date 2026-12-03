using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LiteFence
{
    internal sealed class RenamePopupForm : Form
    {
        private readonly TextBox _textBox;
        private readonly Action<string, bool> _onDone;
        private bool _finished;

        public RenamePopupForm(string initialText, Rectangle screenBounds, Font font, Win11Palette palette, HorizontalAlignment align, Action<string, bool> onDone)
        {
            _onDone = onDone;

            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            ControlBox = false;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            Bounds = screenBounds;
            BackColor = palette.MenuBack;
            Padding = new Padding(4, 3, 4, 3);

            _textBox = new TextBox();
            _textBox.BorderStyle = BorderStyle.None;
            _textBox.Dock = DockStyle.Fill;
            _textBox.Font = font;
            _textBox.BackColor = palette.MenuBack;
            _textBox.ForeColor = palette.TitleText;
            _textBox.TextAlign = align;
            _textBox.Text = initialText ?? string.Empty;

            _textBox.KeyDown += delegate(object s, KeyEventArgs ke)
            {
                if (ke.KeyCode == Keys.Enter)
                {
                    ke.SuppressKeyPress = true;
                    Complete(true);
                }
                else if (ke.KeyCode == Keys.Escape)
                {
                    ke.SuppressKeyPress = true;
                    Complete(false);
                }
            };
            Deactivate += delegate { Complete(true); };

            Controls.Add(_textBox);

            Paint += delegate(object s, PaintEventArgs pe)
            {
                using (Pen p = new Pen(palette.AccentColor, 1f))
                {
                    pe.Graphics.DrawRectangle(p, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
                }
            };
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            NativeMethods.ApplyDarkMenuStyle(Handle, BackColor.GetBrightness() < 0.5f);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Activate();
            _textBox.Focus();
            _textBox.SelectAll();
        }

        private void Complete(bool commit)
        {
            if (_finished) return;
            _finished = true;
            string text = _textBox.Text != null ? _textBox.Text.Trim() : string.Empty;
            Close();
            if (_onDone != null)
            {
                _onDone(text, commit);
            }
        }
    }

    internal sealed class FenceBoxForm : Form
    {
        private readonly FenceManager _manager;
        public FenceBoxConfig BoxConfig { get; private set; }

        private Win11Palette _palette;
        private int _opacityPercent;
        private Font _titleFont;
        private Font _itemFont;
        private Font _badgeFont;
        private Font _hintFont;

        private int _scrollY;
        private int _hoveredIndex = -1;
        private int _selectedIndex = -1;

        private bool _hoverModePill;
        private bool _hoverMenuBtn;
        private bool _hoverCollapseBtn;
        private bool _externalDropActive;
        private int _externalDropSlot = -1;

        private bool _isDraggingItem;
        private int _dragItemIndex = -1;
        private Point _dragStartScreen;
        private Point _dragItemOffset;
        private bool _dragStartedMoving;
        private int _internalDropSlot = -1;
        private bool _draggingOutside;

        private RenamePopupForm _renamePopup;
        private bool _menuOpen;
        private int _expandedHeight;

        private readonly Timer _hoverTimer;
        private float _hoverProgress;
        private float _hoverTarget;
        private bool _handleReady;

        private readonly ToolTip _toolTip;
        private int _lastToolTipIndex = -1;

        public FenceBoxForm(FenceManager manager, FenceBoxConfig config, Win11Palette palette, int opacityPercent)
        {
            _manager = manager;
            BoxConfig = config;
            _palette = palette;
            _opacityPercent = opacityPercent;
            _expandedHeight = Math.Max(140, config.Height);

            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            ControlBox = false;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AllowDrop = true;
            KeyPreview = true;
            MinimumSize = new Size(180, 36);

            _toolTip = new ToolTip();
            _toolTip.InitialDelay = 550;
            _toolTip.ReshowDelay = 200;

            _hoverTimer = new Timer();
            _hoverTimer.Interval = 16;
            _hoverTimer.Tick += OnHoverTimerTick;

            RebuildFonts();
            ApplyBoundsFromConfig();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.Style = unchecked((int)0x80000000) | 0x02000000; // WS_POPUP | WS_CLIPCHILDREN
                cp.ExStyle |= NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_LAYERED;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyBoundsFromConfig();
            _handleReady = true;
            NativeMethods.AttachToDesktopOwner(Handle);
            RenderLayered();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            ApplyBoundsFromConfig();
            NativeMethods.SendToBottom(Handle);
            RenderLayered();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible && _handleReady)
            {
                RenderLayered();
            }
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if (_handleReady && Visible)
            {
                ClampScroll();
                RenderLayered();
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // Handled by UpdateLayeredWindow
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            // Handled by UpdateLayeredWindow
        }

        private float DpiScale
        {
            get
            {
                try
                {
                    using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                    {
                        return g.DpiX / 96f;
                    }
                }
                catch
                {
                    return 1.0f;
                }
            }
        }

        private int S(int px)
        {
            return (int)Math.Round(px * DpiScale);
        }

        private int HeaderHeight { get { return S(36); } }
        private int CellWidth { get { return S(86); } }
        private int CellHeight { get { return S(94); } }
        private int IconDrawSize { get { return S(42); } }
        private int ContentPad { get { return S(10); } }

        private void RebuildFonts()
        {
            if (_titleFont != null) _titleFont.Dispose();
            if (_itemFont != null) _itemFont.Dispose();
            if (_badgeFont != null) _badgeFont.Dispose();
            if (_hintFont != null) _hintFont.Dispose();

            _titleFont = Win11Draw.CreateUiFont(9.5f, FontStyle.Bold);
            _itemFont = Win11Draw.CreateUiFont(8.5f, FontStyle.Regular);
            _badgeFont = Win11Draw.CreateUiFont(7.5f, FontStyle.Regular);
            _hintFont = Win11Draw.CreateUiFont(9.0f, FontStyle.Regular);
        }

        public void ApplyAppearance(Win11Palette palette, int opacityPercent)
        {
            _palette = palette;
            _opacityPercent = opacityPercent;
            RequestRender();
        }

        private void ApplyBoundsFromConfig()
        {
            int targetH = BoxConfig.Collapsed ? HeaderHeight : Math.Max(S(130), BoxConfig.Height);
            Bounds = new Rectangle(BoxConfig.X, BoxConfig.Y, Math.Max(S(180), BoxConfig.Width), targetH);
        }

        private bool IsPointerInsideOrActive()
        {
            if (_menuOpen || _renamePopup != null || _isDraggingItem || _externalDropActive)
            {
                return true;
            }
            if (!Visible)
            {
                return false;
            }
            return Bounds.Contains(Cursor.Position);
        }

        private void EnsureHoverTracking()
        {
            bool active = IsPointerInsideOrActive();
            float desired = active ? 1.0f : 0.0f;
            if (Math.Abs(_hoverTarget - desired) > 0.001f)
            {
                _hoverTarget = desired;
            }
            if (Math.Abs(_hoverProgress - _hoverTarget) > 0.001f)
            {
                _hoverTimer.Interval = 16;
                if (!_hoverTimer.Enabled)
                {
                    _hoverTimer.Start();
                }
            }
            else if (active && !_hoverTimer.Enabled)
            {
                _hoverTimer.Interval = 60;
                _hoverTimer.Start();
            }
        }

        private void OnHoverTimerTick(object sender, EventArgs e)
        {
            bool active = IsPointerInsideOrActive();
            _hoverTarget = active ? 1.0f : 0.0f;

            if (Math.Abs(_hoverProgress - _hoverTarget) > 0.001f)
            {
                _hoverTimer.Interval = 16;
                float step = _hoverTarget > _hoverProgress ? 0.095f : 0.075f;
                if (_hoverTarget > _hoverProgress)
                {
                    _hoverProgress = Math.Min(1.0f, _hoverProgress + step);
                }
                else
                {
                    _hoverProgress = Math.Max(0.0f, _hoverProgress - step);
                }
                RenderLayered();
                return;
            }

            if (active)
            {
                _hoverTimer.Interval = 60;
            }
            else
            {
                _hoverTimer.Stop();
                if (_hoverModePill || _hoverMenuBtn || _hoverCollapseBtn || _hoveredIndex != -1)
                {
                    _hoverModePill = false;
                    _hoverMenuBtn = false;
                    _hoverCollapseBtn = false;
                    _hoveredIndex = -1;
                    RenderLayered();
                }
            }
        }

        private static float SmoothStep(float t)
        {
            if (t <= 0f) return 0f;
            if (t >= 1f) return 1f;
            return t * t * (3f - 2f * t);
        }

        private void RequestRender()
        {
            if (_handleReady && Visible)
            {
                RenderLayered();
            }
        }

        public void SetExternalDropHighlight(bool active, Point clientPt)
        {
            _externalDropActive = active;
            _externalDropSlot = active ? GetDropInsertSlot(clientPt) : -1;
            EnsureHoverTracking();
            RequestRender();
        }

        public void AcceptExternalItem(FenceItemConfig item, Point screenPt)
        {
            if (item == null)
            {
                return;
            }
            Point clientPt = PointToClient(screenPt);
            Rectangle content = GetContentRect();

            if (BoxConfig.LayoutMode == LayoutModeNames.Free)
            {
                item.X = ClampFreeX(clientPt.X - content.Left - CellWidth / 2);
                item.Y = ClampFreeY(clientPt.Y - content.Top + _scrollY - CellHeight / 2);
                BoxConfig.Items.Add(item);
            }
            else
            {
                int slot = GetDropInsertSlot(clientPt);
                if (slot < 0 || slot > BoxConfig.Items.Count)
                {
                    BoxConfig.Items.Add(item);
                }
                else
                {
                    BoxConfig.Items.Insert(slot, item);
                }
            }
            _externalDropActive = false;
            _externalDropSlot = -1;
            ClampScroll();
            EnsureHoverTracking();
            RequestRender();
        }

        private Rectangle GetContentRect()
        {
            int pad = ContentPad;
            int top = HeaderHeight + S(6);
            int w = Math.Max(10, ClientSize.Width - pad * 2);
            int h = Math.Max(0, ClientSize.Height - top - S(8));
            return new Rectangle(pad, top, w, h);
        }

        private Rectangle GetCollapseButtonRect()
        {
            int btn = S(24);
            return new Rectangle(ClientSize.Width - S(8) - btn, (HeaderHeight - btn) / 2, btn, btn);
        }

        private Rectangle GetMenuButtonRect()
        {
            int btn = S(24);
            Rectangle col = GetCollapseButtonRect();
            return new Rectangle(col.Left - S(4) - btn, col.Top, btn, btn);
        }

        private Rectangle GetModePillRect()
        {
            int w = S(38);
            int h = S(20);
            Rectangle menu = GetMenuButtonRect();
            return new Rectangle(menu.Left - S(6) - w, (HeaderHeight - h) / 2, w, h);
        }

        private Rectangle GetTitleTextRect()
        {
            int left = BoxConfig.Locked ? S(28) : S(12);
            int right = GetModePillRect().Left - S(6);
            return new Rectangle(left, S(4), Math.Max(30, right - left), HeaderHeight - S(8));
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeMethods.WM_NCHITTEST)
            {
                EnsureHoverTracking();
                base.WndProc(ref m);
                if ((int)m.Result == NativeMethods.HTCLIENT && !BoxConfig.Locked)
                {
                    Point pt = PointToClient(new Point(m.LParam.ToInt32()));
                    int grip = S(6);
                    int w = ClientSize.Width;
                    int h = ClientSize.Height;

                    bool left = pt.X < grip;
                    bool right = pt.X >= w - grip;
                    bool top = pt.Y < grip;
                    bool bottom = pt.Y >= h - grip;

                    if (BoxConfig.Collapsed)
                    {
                        if (left) { m.Result = (IntPtr)NativeMethods.HTLEFT; return; }
                        if (right) { m.Result = (IntPtr)NativeMethods.HTRIGHT; return; }
                    }
                    else
                    {
                        if (top && left) { m.Result = (IntPtr)NativeMethods.HTTOPLEFT; return; }
                        if (top && right) { m.Result = (IntPtr)NativeMethods.HTTOPRIGHT; return; }
                        if (bottom && left) { m.Result = (IntPtr)NativeMethods.HTBOTTOMLEFT; return; }
                        if (bottom && right) { m.Result = (IntPtr)NativeMethods.HTBOTTOMRIGHT; return; }
                        if (left) { m.Result = (IntPtr)NativeMethods.HTLEFT; return; }
                        if (right) { m.Result = (IntPtr)NativeMethods.HTRIGHT; return; }
                        if (top) { m.Result = (IntPtr)NativeMethods.HTTOP; return; }
                        if (bottom) { m.Result = (IntPtr)NativeMethods.HTBOTTOM; return; }
                    }
                }
                return;
            }

            if (m.Msg == NativeMethods.WM_WINDOWPOSCHANGING)
            {
                NativeMethods.WINDOWPOS pos = (NativeMethods.WINDOWPOS)Marshal.PtrToStructure(m.LParam, typeof(NativeMethods.WINDOWPOS));
                if ((pos.flags & NativeMethods.SWP_NOZORDER) == 0 && !_menuOpen && _renamePopup == null)
                {
                    pos.hwndInsertAfter = NativeMethods.HWND_BOTTOM;
                    Marshal.StructureToPtr(pos, m.LParam, true);
                }
            }

            if (m.Msg == NativeMethods.WM_SYSCOMMAND)
            {
                int cmd = m.WParam.ToInt32() & 0xFFF0;
                if (cmd == NativeMethods.SC_MINIMIZE)
                {
                    return;
                }
            }

            if (m.Msg == NativeMethods.WM_MOVING)
            {
                NativeMethods.RECT r = (NativeMethods.RECT)Marshal.PtrToStructure(m.LParam, typeof(NativeMethods.RECT));
                Rectangle proposed = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
                Rectangle resolved = _manager.ResolveMoveBounds(this, proposed, S(10));
                r.Left = resolved.Left;
                r.Top = resolved.Top;
                r.Right = resolved.Right;
                r.Bottom = resolved.Bottom;
                Marshal.StructureToPtr(r, m.LParam, true);
                m.Result = new IntPtr(1);
                return;
            }

            if (m.Msg == NativeMethods.WM_SIZING)
            {
                int edge = m.WParam.ToInt32();
                NativeMethods.RECT r = (NativeMethods.RECT)Marshal.PtrToStructure(m.LParam, typeof(NativeMethods.RECT));
                Rectangle proposed = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
                int minW = S(180);
                int minH = BoxConfig.Collapsed ? HeaderHeight : S(130);
                Rectangle resolved = _manager.ResolveResizeBounds(this, proposed, edge, minW, minH, S(10));
                r.Left = resolved.Left;
                r.Top = resolved.Top;
                r.Right = resolved.Right;
                r.Bottom = resolved.Bottom;
                Marshal.StructureToPtr(r, m.LParam, true);
                m.Result = new IntPtr(1);
                return;
            }

            if (m.Msg == NativeMethods.WM_EXITSIZEMOVE)
            {
                SyncBoundsToConfig();
                _manager.SaveConfig();
                EnsureHoverTracking();
            }

            if (m.Msg == NativeMethods.WM_SETTINGCHANGE)
            {
                _manager.OnSystemThemePossiblyChanged();
            }

            base.WndProc(ref m);
        }

        private void SyncBoundsToConfig()
        {
            BoxConfig.X = Left;
            BoxConfig.Y = Top;
            BoxConfig.Width = Width;
            if (!BoxConfig.Collapsed)
            {
                BoxConfig.Height = Height;
                _expandedHeight = Height;
            }
        }

        private int GetGridColumns()
        {
            Rectangle content = GetContentRect();
            return Math.Max(1, content.Width / CellWidth);
        }

        private int GetGridStartX()
        {
            Rectangle content = GetContentRect();
            int cols = GetGridColumns();
            int totalGridW = cols * CellWidth;
            return content.Left + Math.Max(0, (content.Width - totalGridW) / 2);
        }

        private Rectangle GetItemRect(int index)
        {
            Rectangle content = GetContentRect();
            if (index < 0 || index >= BoxConfig.Items.Count)
            {
                return Rectangle.Empty;
            }

            if (BoxConfig.LayoutMode == LayoutModeNames.Free)
            {
                FenceItemConfig item = BoxConfig.Items[index];
                return new Rectangle(content.Left + item.X, content.Top + item.Y - _scrollY, CellWidth, CellHeight);
            }

            int cols = GetGridColumns();
            int startX = GetGridStartX();
            int row = index / cols;
            int col = index % cols;
            return new Rectangle(startX + col * CellWidth, content.Top + row * CellHeight - _scrollY, CellWidth, CellHeight);
        }

        private int GetTotalContentHeight()
        {
            if (BoxConfig.Items.Count == 0)
            {
                return 0;
            }
            if (BoxConfig.LayoutMode == LayoutModeNames.Free)
            {
                int maxBottom = 0;
                foreach (FenceItemConfig item in BoxConfig.Items)
                {
                    int b = item.Y + CellHeight;
                    if (b > maxBottom) maxBottom = b;
                }
                return maxBottom;
            }

            int cols = GetGridColumns();
            int rows = (BoxConfig.Items.Count + cols - 1) / cols;
            return rows * CellHeight;
        }

        private void ClampScroll()
        {
            Rectangle content = GetContentRect();
            int maxScroll = Math.Max(0, GetTotalContentHeight() - content.Height);
            if (_scrollY < 0) _scrollY = 0;
            if (_scrollY > maxScroll) _scrollY = maxScroll;
        }

        private int HitTestItem(Point clientPt)
        {
            Rectangle content = GetContentRect();
            if (!content.Contains(clientPt))
            {
                return -1;
            }
            for (int i = BoxConfig.Items.Count - 1; i >= 0; i--)
            {
                if (GetItemRect(i).Contains(clientPt))
                {
                    return i;
                }
            }
            return -1;
        }

        private int GetDropInsertSlot(Point clientPt)
        {
            if (BoxConfig.LayoutMode == LayoutModeNames.Free)
            {
                return BoxConfig.Items.Count;
            }
            Rectangle content = GetContentRect();
            int cols = GetGridColumns();
            int startX = GetGridStartX();

            int relY = Math.Max(0, clientPt.Y - content.Top + _scrollY);
            int row = relY / CellHeight;
            int relX = clientPt.X - startX;
            int col = relX <= 0 ? 0 : (relX + CellWidth / 2) / CellWidth;
            if (col > cols) col = cols;

            int idx = row * cols + col;
            if (idx < 0) idx = 0;
            if (idx > BoxConfig.Items.Count) idx = BoxConfig.Items.Count;
            return idx;
        }

        private int ClampFreeX(int x)
        {
            Rectangle content = GetContentRect();
            int maxX = Math.Max(0, content.Width - CellWidth);
            if (x < 0) return 0;
            if (x > maxX) return maxX;
            return x;
        }

        private int ClampFreeY(int y)
        {
            return y < 0 ? 0 : y;
        }

        public void ToggleLayoutMode()
        {
            if (BoxConfig.LayoutMode == LayoutModeNames.Grid)
            {
                Rectangle content = GetContentRect();
                int cols = GetGridColumns();
                int startX = GetGridStartX();
                for (int i = 0; i < BoxConfig.Items.Count; i++)
                {
                    int row = i / cols;
                    int col = i % cols;
                    BoxConfig.Items[i].X = Math.Max(0, (startX - content.Left) + col * CellWidth);
                    BoxConfig.Items[i].Y = row * CellHeight;
                }
                BoxConfig.LayoutMode = LayoutModeNames.Free;
            }
            else
            {
                SortFreeItemsIntoGridOrder();
                BoxConfig.LayoutMode = LayoutModeNames.Grid;
            }
            ClampScroll();
            _manager.SaveConfig();
            RequestRender();
        }

        public void AlignToGridOnce()
        {
            SortFreeItemsIntoGridOrder();
            Rectangle content = GetContentRect();
            int cols = GetGridColumns();
            int startX = GetGridStartX();
            for (int i = 0; i < BoxConfig.Items.Count; i++)
            {
                int row = i / cols;
                int col = i % cols;
                BoxConfig.Items[i].X = Math.Max(0, (startX - content.Left) + col * CellWidth);
                BoxConfig.Items[i].Y = row * CellHeight;
            }
            ClampScroll();
            _manager.SaveConfig();
            RequestRender();
        }

        private void SortFreeItemsIntoGridOrder()
        {
            int rowBand = Math.Max(1, CellHeight / 2);
            BoxConfig.Items.Sort(delegate(FenceItemConfig a, FenceItemConfig b)
            {
                int ra = a.Y / rowBand;
                int rb = b.Y / rowBand;
                if (ra != rb) return ra.CompareTo(rb);
                return a.X.CompareTo(b.X);
            });
        }

        public void ToggleCollapse()
        {
            if (!BoxConfig.Collapsed)
            {
                _expandedHeight = Math.Max(S(140), Height);
                BoxConfig.Height = _expandedHeight;
                BoxConfig.Collapsed = true;
                Height = HeaderHeight;
            }
            else
            {
                BoxConfig.Collapsed = false;
                int expandedH = Math.Max(S(140), _expandedHeight > 0 ? _expandedHeight : BoxConfig.Height);
                if (!_manager.Config.AllowBoxOverlap)
                {
                    Rectangle desired = new Rectangle(Left, Top, Width, expandedH);
                    if (BoxBoundsSolver.IntersectsAny(desired, _manager.GetOtherBoxBounds(this)))
                    {
                        Point freeLoc = _manager.FindFreeBoxLocation(desired.Size, this, Left, Top);
                        Location = freeLoc;
                    }
                }
                Height = expandedH;
                SyncBoundsToConfig();
            }
            _manager.SaveConfig();
            RequestRender();
        }

        public void ToggleLock()
        {
            BoxConfig.Locked = !BoxConfig.Locked;
            _manager.SaveConfig();
            RequestRender();
        }

        private void RenderLayered()
        {
            int w = ClientSize.Width;
            int h = ClientSize.Height;
            if (w <= 0 || h <= 0 || !_handleReady)
            {
                return;
            }

            float hoverT = SmoothStep(_hoverProgress);
            bool autoHide = _manager.Config.AutoHideHeader && !BoxConfig.Collapsed;
            float headerT = autoHide ? hoverT : 1.0f;

            float bgFrac = Math.Max(0f, Math.Min(1f, _opacityPercent / 100f));
            bool isLowOpacity = (_opacityPercent <= 45);
            float cornerRadius = S(10);

            using (Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    g.CompositingMode = CompositingMode.SourceOver;
                    g.Clear(Color.Transparent);

                    RectangleF outerRect = new RectangleF(0.5f, 0.5f, w - 1f, h - 1f);

                    // 1. Box body background (alpha >= 1 keeps window clickable even at 0% full transparency)
                    int bodyAlpha;
                    if (_opacityPercent == 0)
                    {
                        bodyAlpha = Math.Max(1, (int)Math.Round(34f * hoverT));
                    }
                    else
                    {
                        int baseAlpha = Math.Max(2, (int)Math.Round(bgFrac * 242f));
                        int hoverBoost = isLowOpacity ? (int)Math.Round(26f * hoverT) : 0;
                        bodyAlpha = Math.Min(250, baseAlpha + hoverBoost);
                    }

                    using (GraphicsPath bodyPath = Win11Draw.CreateRoundedRect(outerRect, cornerRadius))
                    {
                        using (SolidBrush bodyBrush = new SolidBrush(Win11Draw.WithAlpha(_palette.WindowBack, bodyAlpha)))
                        {
                            g.FillPath(bodyBrush, bodyPath);
                        }

                        // 2. Header strip (clipped inside rounded window top)
                        if (headerT > 0.01f)
                        {
                            Region savedClip = g.Clip;
                            g.SetClip(bodyPath);

                            int targetHeaderAlpha = Math.Max(bodyAlpha, 215);
                            int headerAlpha = (int)Math.Round(targetHeaderAlpha * headerT);
                            using (SolidBrush hb = new SolidBrush(Win11Draw.WithAlpha(_palette.HeaderBack, headerAlpha)))
                            {
                                g.FillRectangle(hb, 0f, 0f, w, HeaderHeight);
                            }

                            if (!BoxConfig.Collapsed)
                            {
                                int divAlpha = (int)Math.Round(190f * headerT);
                                using (Pen divPen = new Pen(Win11Draw.WithAlpha(_palette.HeaderDivider, divAlpha), 1f))
                                {
                                    g.DrawLine(divPen, 0, HeaderHeight - 1, w, HeaderHeight - 1);
                                }
                            }

                            g.Clip = savedClip;
                        }
                    }

                    // 3. Header controls & title (fade smoothly with headerT)
                    if (headerT > 0.01f)
                    {
                        if (BoxConfig.Locked)
                        {
                            DrawLockGlyph(g, new Rectangle(S(10), (HeaderHeight - S(12)) / 2, S(12), S(12)),
                                Win11Draw.WithAlpha(_palette.MutedText, (int)Math.Round(255f * headerT)));
                        }

                        Rectangle titleRect = GetTitleTextRect();
                        DrawStringBox(g, BoxConfig.Title, _titleFont, titleRect,
                            Win11Draw.WithAlpha(_palette.TitleText, (int)Math.Round(255f * headerT)),
                            StringAlignment.Near, StringAlignment.Center, false, false);

                        Rectangle pillRect = GetModePillRect();
                        Color pillColor = _hoverModePill ? _palette.PillHoverBack : _palette.PillBack;
                        using (SolidBrush pb = new SolidBrush(Win11Draw.WithAlpha(pillColor, (int)Math.Round(240f * headerT))))
                        {
                            Win11Draw.FillRoundedRect(g, pb, pillRect, S(4));
                        }
                        string modeLabel = BoxConfig.LayoutMode == LayoutModeNames.Free ? "自由" : "网格";
                        DrawStringBox(g, modeLabel, _badgeFont, pillRect,
                            Win11Draw.WithAlpha(_palette.ItemText, (int)Math.Round(255f * headerT)),
                            StringAlignment.Center, StringAlignment.Center, false, false);

                        Rectangle menuRect = GetMenuButtonRect();
                        if (_hoverMenuBtn)
                        {
                            using (SolidBrush b = new SolidBrush(Win11Draw.WithAlpha(_palette.PillHoverBack, (int)Math.Round(240f * headerT))))
                            {
                                Win11Draw.FillRoundedRect(g, b, menuRect, S(4));
                            }
                        }
                        DrawDotsGlyph(g, menuRect, Win11Draw.WithAlpha(_palette.TitleText, (int)Math.Round(255f * headerT)));

                        Rectangle colRect = GetCollapseButtonRect();
                        if (_hoverCollapseBtn)
                        {
                            using (SolidBrush b = new SolidBrush(Win11Draw.WithAlpha(_palette.PillHoverBack, (int)Math.Round(240f * headerT))))
                            {
                                Win11Draw.FillRoundedRect(g, b, colRect, S(4));
                            }
                        }
                        DrawChevronGlyph(g, colRect, BoxConfig.Collapsed,
                            Win11Draw.WithAlpha(_palette.TitleText, (int)Math.Round(255f * headerT)));
                    }

                    // 4. Content area (icons stay crisp even when background is 0% transparent)
                    if (!BoxConfig.Collapsed)
                    {
                        Rectangle content = GetContentRect();

                        if (_externalDropActive)
                        {
                            using (SolidBrush db = new SolidBrush(_palette.DropHighlight))
                            {
                                RectangleF rf = new RectangleF(content.X + 1, content.Y + 1, content.Width - 2, content.Height - 2);
                                Win11Draw.FillRoundedRect(g, db, rf, S(6));
                            }
                        }

                        Region oldClip = g.Clip;
                        g.SetClip(content);

                        if (BoxConfig.Items.Count == 0)
                        {
                            int hintAlpha = _opacityPercent == 0
                                ? Math.Max(75, (int)Math.Round(220f * hoverT))
                                : 195;
                            Color hintColor = (_opacityPercent < 25)
                                ? Color.FromArgb(hintAlpha, 245, 245, 245)
                                : Win11Draw.WithAlpha(_palette.MutedText, hintAlpha);
                            string hint = "拖入文件或快捷方式\r\n右键可切换网格 / 自由摆放";
                            DrawStringBox(g, hint, _hintFont, content, hintColor,
                                StringAlignment.Center, StringAlignment.Center, true, _opacityPercent < 45);
                        }
                        else
                        {
                            for (int i = 0; i < BoxConfig.Items.Count; i++)
                            {
                                Rectangle r = GetItemRect(i);
                                if (r.Bottom < content.Top || r.Top > content.Bottom)
                                {
                                    continue;
                                }
                                bool isDraggedHidden = _isDraggingItem && _dragStartedMoving && i == _dragItemIndex && _draggingOutside;
                                DrawItem(g, BoxConfig.Items[i], r, i == _hoveredIndex, i == _selectedIndex, isDraggedHidden, bgFrac);
                            }

                            int activeSlot = _externalDropActive ? _externalDropSlot : (_isDraggingItem && _dragStartedMoving && !_draggingOutside ? _internalDropSlot : -1);
                            if (activeSlot >= 0 && BoxConfig.LayoutMode == LayoutModeNames.Grid)
                            {
                                DrawGridInsertionBar(g, activeSlot);
                            }
                        }

                        g.Clip = oldClip;

                        // Slim Win11 scrollbar (visible only when pointer is inside the box)
                        if (hoverT > 0.01f)
                        {
                            int totalH = GetTotalContentHeight();
                            if (totalH > content.Height && content.Height > 0)
                            {
                                int trackH = content.Height;
                                int thumbH = Math.Max(S(24), (int)((double)content.Height / totalH * trackH));
                                int maxScroll = Math.Max(1, totalH - content.Height);
                                int thumbY = content.Top + (int)((double)_scrollY / maxScroll * (trackH - thumbH));
                                RectangleF thumbRect = new RectangleF(w - S(6), thumbY, S(3), thumbH);
                                using (SolidBrush sb = new SolidBrush(Win11Draw.WithAlphaScaled(_palette.ScrollThumb, hoverT)))
                                {
                                    Win11Draw.FillRoundedRect(g, sb, thumbRect, S(2));
                                }
                            }
                        }
                    }

                    // 5. Border & Low-Opacity Hover Highlight Border
                    if (_externalDropActive)
                    {
                        using (Pen dp = new Pen(Win11Draw.WithAlpha(_palette.AccentColor, 240), 1.8f))
                        {
                            Win11Draw.DrawRoundedRect(g, dp, new RectangleF(1f, 1f, w - 2f, h - 2f), cornerRadius);
                        }
                    }
                    else
                    {
                        if (_opacityPercent > 0)
                        {
                            int baseBorderAlpha = Math.Max(22, (int)Math.Round(bgFrac * 185f));
                            using (Pen bp = new Pen(Win11Draw.WithAlpha(_palette.WindowBorder, baseBorderAlpha), 1f))
                            {
                                Win11Draw.DrawRoundedRect(g, bp, outerRect, cornerRadius);
                            }
                        }

                        if (hoverT > 0.01f)
                        {
                            if (isLowOpacity)
                            {
                                using (Pen glowPen = new Pen(Win11Draw.WithAlpha(_palette.AccentColor, (int)Math.Round(55f * hoverT)), 3.2f))
                                {
                                    Win11Draw.DrawRoundedRect(g, glowPen, new RectangleF(1.5f, 1.5f, w - 3f, h - 3f), cornerRadius);
                                }
                                using (Pen hiPen = new Pen(Win11Draw.WithAlpha(_palette.AccentColor, (int)Math.Round(230f * hoverT)), 1.5f))
                                {
                                    Win11Draw.DrawRoundedRect(g, hiPen, new RectangleF(0.8f, 0.8f, w - 1.6f, h - 1.6f), cornerRadius);
                                }
                            }
                            else
                            {
                                using (Pen hiPen = new Pen(Win11Draw.WithAlpha(_palette.AccentColor, (int)Math.Round(95f * hoverT)), 1.0f))
                                {
                                    Win11Draw.DrawRoundedRect(g, hiPen, outerRect, cornerRadius);
                                }
                            }
                        }
                    }
                }

                NativeMethods.UpdateLayeredBitmap(Handle, bmp, Location);
            }
        }

        private void DrawItem(Graphics g, FenceItemConfig item, Rectangle rect, bool hovered, bool selected, bool dimmed, float bgFrac)
        {
            RectangleF card = new RectangleF(rect.X + S(3), rect.Y + S(3), rect.Width - S(6), rect.Height - S(6));
            if (selected)
            {
                using (SolidBrush sb = new SolidBrush(_palette.ItemSelectedFill))
                using (Pen sp = new Pen(_palette.ItemSelectedBorder, 1f))
                {
                    Win11Draw.FillRoundedRect(g, sb, card, S(6));
                    Win11Draw.DrawRoundedRect(g, sp, card, S(6));
                }
            }
            else if (hovered)
            {
                Color hoverFill = bgFrac < 0.25f ? Color.FromArgb(46, 255, 255, 255) : _palette.ItemHoverFill;
                using (SolidBrush hb = new SolidBrush(hoverFill))
                {
                    Win11Draw.FillRoundedRect(g, hb, card, S(6));
                }
            }

            int iconSz = IconDrawSize;
            int iconX = rect.X + (rect.Width - iconSz) / 2;
            int iconY = rect.Y + S(10);

            Bitmap bmp = NativeMethods.GetShellIconBitmap(item.Path);
            if (bmp != null)
            {
                InterpolationMode prevInterp = g.InterpolationMode;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                if (dimmed)
                {
                    ColorMatrix cm = new ColorMatrix();
                    cm.Matrix33 = 0.4f;
                    using (ImageAttributes ia = new ImageAttributes())
                    {
                        ia.SetColorMatrix(cm);
                        g.DrawImage(bmp, new Rectangle(iconX, iconY, iconSz, iconSz), 0, 0, bmp.Width, bmp.Height, GraphicsUnit.Pixel, ia);
                    }
                }
                else
                {
                    g.DrawImage(bmp, new Rectangle(iconX, iconY, iconSz, iconSz));
                }
                g.InterpolationMode = prevInterp;
            }

            Rectangle textRect = new Rectangle(rect.X + S(4), iconY + iconSz + S(4), rect.Width - S(8), rect.Bottom - (iconY + iconSz + S(6)));
            Color txtColor;
            bool needShadow = bgFrac < 0.55f;
            if (bgFrac < 0.25f)
            {
                txtColor = dimmed ? Color.FromArgb(150, 245, 245, 245) : Color.FromArgb(252, 255, 255, 255);
            }
            else
            {
                txtColor = dimmed ? _palette.MutedText : _palette.ItemText;
            }

            DrawStringBox(g, item.GetDisplayName(), _itemFont, textRect, txtColor,
                StringAlignment.Center, StringAlignment.Near, true, needShadow);
        }

        private static void DrawStringBox(Graphics g, string text, Font font, RectangleF rect, Color color,
            StringAlignment hAlign, StringAlignment vAlign, bool multiLine, bool dropShadow)
        {
            if (string.IsNullOrEmpty(text) || rect.Width <= 2 || rect.Height <= 2)
            {
                return;
            }
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = hAlign;
                sf.LineAlignment = vAlign;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                if (!multiLine)
                {
                    sf.FormatFlags = StringFormatFlags.NoWrap;
                }

                if (dropShadow && color.A > 20)
                {
                    bool darkText = color.GetBrightness() < 0.45f;
                    Color shadowColor = darkText
                        ? Color.FromArgb((int)Math.Round(color.A * 0.72), 255, 255, 255)
                        : Color.FromArgb((int)Math.Round(color.A * 0.72), 0, 0, 0);
                    RectangleF shadowRect = new RectangleF(rect.X, rect.Y + 1f, rect.Width, rect.Height);
                    using (SolidBrush sb = new SolidBrush(shadowColor))
                    {
                        g.DrawString(text, font, sb, shadowRect, sf);
                    }
                }

                using (SolidBrush b = new SolidBrush(color))
                {
                    g.DrawString(text, font, b, rect, sf);
                }
            }
        }

        private void DrawGridInsertionBar(Graphics g, int slot)
        {
            Rectangle content = GetContentRect();
            int cols = GetGridColumns();
            int startX = GetGridStartX();
            int row = slot / cols;
            int col = slot % cols;
            int x = startX + col * CellWidth - S(1);
            int y = content.Top + row * CellHeight - _scrollY + S(8);
            RectangleF bar = new RectangleF(x, y, S(3), CellHeight - S(16));
            using (SolidBrush b = new SolidBrush(_palette.AccentColor))
            {
                Win11Draw.FillRoundedRect(g, b, bar, S(2));
            }
        }

        private void DrawChevronGlyph(Graphics g, Rectangle rect, bool collapsed, Color color)
        {
            using (Pen p = new Pen(color, 1.5f))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                float cx = rect.Left + rect.Width / 2f;
                float cy = rect.Top + rect.Height / 2f;
                float d = S(4);
                if (collapsed)
                {
                    g.DrawLines(p, new PointF[] {
                        new PointF(cx - d * 0.5f, cy - d),
                        new PointF(cx + d * 0.6f, cy),
                        new PointF(cx - d * 0.5f, cy + d)
                    });
                }
                else
                {
                    g.DrawLines(p, new PointF[] {
                        new PointF(cx - d, cy - d * 0.4f),
                        new PointF(cx, cy + d * 0.6f),
                        new PointF(cx + d, cy - d * 0.4f)
                    });
                }
            }
        }

        private void DrawDotsGlyph(Graphics g, Rectangle rect, Color color)
        {
            using (SolidBrush b = new SolidBrush(color))
            {
                float r = S(2);
                float cy = rect.Top + rect.Height / 2f - r / 2f;
                float cx = rect.Left + rect.Width / 2f - r / 2f;
                float gap = S(5);
                g.FillEllipse(b, cx - gap, cy, r, r);
                g.FillEllipse(b, cx, cy, r, r);
                g.FillEllipse(b, cx + gap, cy, r, r);
            }
        }

        private void DrawLockGlyph(Graphics g, Rectangle rect, Color color)
        {
            using (Pen p = new Pen(color, 1.3f))
            using (SolidBrush b = new SolidBrush(color))
            {
                float w = rect.Width;
                float h = rect.Height;
                g.DrawArc(p, rect.X + w * 0.22f, rect.Y + h * 0.08f, w * 0.56f, h * 0.5f, 180, 180);
                Win11Draw.FillRoundedRect(g, b, new RectangleF(rect.X + w * 0.12f, rect.Y + h * 0.45f, w * 0.76f, h * 0.5f), 2f);
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            EnsureHoverTracking();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (BoxConfig.Collapsed) return;
            _scrollY -= (e.Delta / 120) * S(36);
            ClampScroll();
            RequestRender();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            EnsureHoverTracking();

            if (_isDraggingItem && _dragItemIndex >= 0 && _dragItemIndex < BoxConfig.Items.Count)
            {
                Point screenPt = PointToScreen(e.Location);
                if (!_dragStartedMoving)
                {
                    if (Math.Abs(screenPt.X - _dragStartScreen.X) > 5 || Math.Abs(screenPt.Y - _dragStartScreen.Y) > 5)
                    {
                        _dragStartedMoving = true;
                        _manager.BeginCrossBoxDragPreview(BoxConfig.Items[_dragItemIndex], screenPt);
                    }
                }

                if (_dragStartedMoving)
                {
                    _draggingOutside = !Bounds.Contains(screenPt);

                    if (_draggingOutside)
                    {
                        _internalDropSlot = -1;
                        _manager.UpdateCrossBoxDrag(this, screenPt, BoxConfig.Items[_dragItemIndex]);
                    }
                    else
                    {
                        _manager.ClearCrossBoxTargetHighlight(this);
                        _manager.MoveCrossBoxDragPreview(screenPt);
                        if (BoxConfig.LayoutMode == LayoutModeNames.Free)
                        {
                            Rectangle content = GetContentRect();
                            FenceItemConfig item = BoxConfig.Items[_dragItemIndex];
                            item.X = ClampFreeX(e.X - content.Left - _dragItemOffset.X);
                            item.Y = ClampFreeY(e.Y - content.Top + _scrollY - _dragItemOffset.Y);
                        }
                        else
                        {
                            _internalDropSlot = GetDropInsertSlot(e.Location);
                        }
                    }
                    RequestRender();
                }
                return;
            }

            bool prevMode = _hoverModePill;
            bool prevMenu = _hoverMenuBtn;
            bool prevCol = _hoverCollapseBtn;
            int prevItem = _hoveredIndex;

            bool headerActive = !_manager.Config.AutoHideHeader || BoxConfig.Collapsed || _hoverProgress > 0.15f;
            _hoverModePill = headerActive && GetModePillRect().Contains(e.Location);
            _hoverMenuBtn = headerActive && GetMenuButtonRect().Contains(e.Location);
            _hoverCollapseBtn = headerActive && GetCollapseButtonRect().Contains(e.Location);

            if (e.Y >= HeaderHeight && !BoxConfig.Collapsed)
            {
                _hoveredIndex = HitTestItem(e.Location);
            }
            else
            {
                _hoveredIndex = -1;
            }

            if (_hoveredIndex != _lastToolTipIndex)
            {
                _lastToolTipIndex = _hoveredIndex;
                if (_hoveredIndex >= 0 && _hoveredIndex < BoxConfig.Items.Count)
                {
                    FenceItemConfig item = BoxConfig.Items[_hoveredIndex];
                    _toolTip.SetToolTip(this, item.GetDisplayName() + "\n" + item.Path);
                }
                else
                {
                    _toolTip.SetToolTip(this, string.Empty);
                }
            }

            if (prevMode != _hoverModePill || prevMenu != _hoverMenuBtn || prevCol != _hoverCollapseBtn || prevItem != _hoveredIndex)
            {
                RequestRender();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            EnsureHoverTracking();

            if (e.Button == MouseButtons.Left)
            {
                if (GetCollapseButtonRect().Contains(e.Location))
                {
                    ToggleCollapse();
                    return;
                }
                if (GetMenuButtonRect().Contains(e.Location))
                {
                    Rectangle mr = GetMenuButtonRect();
                    ShowBoxContextMenu(PointToScreen(new Point(mr.Left, mr.Bottom + 4)));
                    return;
                }
                if (GetModePillRect().Contains(e.Location))
                {
                    ToggleLayoutMode();
                    return;
                }

                if (e.Y < HeaderHeight)
                {
                    _selectedIndex = -1;
                    RequestRender();
                    if (e.Clicks == 2)
                    {
                        ToggleCollapse();
                    }
                    else if (!BoxConfig.Locked && e.Clicks == 1)
                    {
                        NativeMethods.ReleaseCapture();
                        NativeMethods.SendMessage(Handle, NativeMethods.WM_NCLBUTTONDOWN, new IntPtr(NativeMethods.HTCAPTION), IntPtr.Zero);
                        EnsureHoverTracking();
                    }
                    return;
                }

                int hit = HitTestItem(e.Location);
                _selectedIndex = hit;
                RequestRender();

                if (hit >= 0)
                {
                    Rectangle ir = GetItemRect(hit);
                    _isDraggingItem = true;
                    _dragStartedMoving = false;
                    _draggingOutside = false;
                    _dragItemIndex = hit;
                    _dragStartScreen = PointToScreen(e.Location);
                    _dragItemOffset = new Point(e.X - ir.Left, e.Y - ir.Top);
                    _internalDropSlot = -1;
                    Capture = true;
                }
            }
            else if (e.Button == MouseButtons.Right)
            {
                if (e.Y < HeaderHeight)
                {
                    ShowBoxContextMenu(Cursor.Position);
                    return;
                }

                int hit = HitTestItem(e.Location);
                _selectedIndex = hit;
                RequestRender();

                if (hit >= 0)
                {
                    ShowItemContextMenu(hit, Cursor.Position);
                }
                else
                {
                    ShowBoxContextMenu(Cursor.Position);
                }
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_isDraggingItem && e.Button == MouseButtons.Left)
            {
                Capture = false;
                bool moved = _dragStartedMoving;
                int dragIdx = _dragItemIndex;
                Point screenPt = PointToScreen(e.Location);

                _isDraggingItem = false;
                _dragStartedMoving = false;
                _dragItemIndex = -1;
                _manager.EndCrossBoxDragPreview();

                if (moved && dragIdx >= 0 && dragIdx < BoxConfig.Items.Count)
                {
                    if (_draggingOutside)
                    {
                        FenceItemConfig movingItem = BoxConfig.Items[dragIdx];
                        if (_manager.CompleteCrossBoxDrop(this, screenPt, movingItem))
                        {
                            BoxConfig.Items.RemoveAt(dragIdx);
                            _selectedIndex = -1;
                            ClampScroll();
                            _manager.SaveConfig();
                            RequestRender();
                            EnsureHoverTracking();
                            return;
                        }
                    }
                    else if (BoxConfig.LayoutMode == LayoutModeNames.Grid && _internalDropSlot >= 0)
                    {
                        int target = _internalDropSlot;
                        if (target != dragIdx && target != dragIdx + 1)
                        {
                            FenceItemConfig moving = BoxConfig.Items[dragIdx];
                            BoxConfig.Items.RemoveAt(dragIdx);
                            if (target > dragIdx) target--;
                            target = Math.Max(0, Math.Min(BoxConfig.Items.Count, target));
                            BoxConfig.Items.Insert(target, moving);
                            _selectedIndex = target;
                        }
                    }
                    _manager.SaveConfig();
                }
                _internalDropSlot = -1;
                _draggingOutside = false;
                RequestRender();
                EnsureHoverTracking();
            }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button != MouseButtons.Left || e.Y < HeaderHeight) return;

            int hit = HitTestItem(e.Location);
            if (hit >= 0 && hit < BoxConfig.Items.Count)
            {
                LaunchItem(hit, false);
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (_renamePopup != null) return;

            if (e.KeyCode == Keys.F2)
            {
                if (_selectedIndex >= 0 && _selectedIndex < BoxConfig.Items.Count)
                {
                    BeginInlineRename(_selectedIndex);
                }
                else
                {
                    BeginInlineRename(-1);
                }
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Delete && _selectedIndex >= 0 && _selectedIndex < BoxConfig.Items.Count)
            {
                BoxConfig.Items.RemoveAt(_selectedIndex);
                _selectedIndex = -1;
                ClampScroll();
                _manager.SaveConfig();
                RequestRender();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Enter && _selectedIndex >= 0 && _selectedIndex < BoxConfig.Items.Count)
            {
                LaunchItem(_selectedIndex, false);
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Escape)
            {
                _selectedIndex = -1;
                RequestRender();
                e.Handled = true;
            }
        }

        protected override void OnDragEnter(DragEventArgs e)
        {
            base.OnDragEnter(e);
            if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effect = DragDropEffects.Link;
                _externalDropActive = true;
                _externalDropSlot = GetDropInsertSlot(PointToClient(new Point(e.X, e.Y)));
                EnsureHoverTracking();
                RequestRender();
            }
            else
            {
                e.Effect = DragDropEffects.None;
            }
        }

        protected override void OnDragOver(DragEventArgs e)
        {
            base.OnDragOver(e);
            if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effect = DragDropEffects.Link;
                Point pt = PointToClient(new Point(e.X, e.Y));
                int slot = GetDropInsertSlot(pt);
                if (slot != _externalDropSlot)
                {
                    _externalDropSlot = slot;
                    RequestRender();
                }
            }
        }

        protected override void OnDragLeave(EventArgs e)
        {
            base.OnDragLeave(e);
            _externalDropActive = false;
            _externalDropSlot = -1;
            EnsureHoverTracking();
            RequestRender();
        }

        protected override void OnDragDrop(DragEventArgs e)
        {
            base.OnDragDrop(e);
            _externalDropActive = false;
            int dropSlot = _externalDropSlot;
            _externalDropSlot = -1;

            if (e.Data == null || !e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                RequestRender();
                EnsureHoverTracking();
                return;
            }

            string[] paths = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (paths == null || paths.Length == 0)
            {
                RequestRender();
                EnsureHoverTracking();
                return;
            }

            Point clientPt = PointToClient(new Point(e.X, e.Y));
            AddFilePaths(paths, clientPt, dropSlot);
            EnsureHoverTracking();
        }

        public void AddFilePaths(string[] paths, Point clientPt, int insertSlot)
        {
            if (paths == null || paths.Length == 0) return;

            Rectangle content = GetContentRect();
            int added = 0;

            foreach (string rawPath in paths)
            {
                if (string.IsNullOrEmpty(rawPath)) continue;
                bool exists = false;
                foreach (FenceItemConfig existing in BoxConfig.Items)
                {
                    if (string.Equals(existing.Path, rawPath, StringComparison.OrdinalIgnoreCase))
                    {
                        exists = true;
                        break;
                    }
                }
                if (exists) continue;

                FenceItemConfig item = new FenceItemConfig { Path = rawPath };
                if (BoxConfig.LayoutMode == LayoutModeNames.Free)
                {
                    int baseX = clientPt.IsEmpty ? content.Left + S(16) : clientPt.X;
                    int baseY = clientPt.IsEmpty ? content.Top + S(16) : clientPt.Y;
                    item.X = ClampFreeX(baseX - content.Left - CellWidth / 2 + added * S(20));
                    item.Y = ClampFreeY(baseY - content.Top + _scrollY - CellHeight / 2 + added * S(20));
                    BoxConfig.Items.Add(item);
                }
                else
                {
                    if (insertSlot >= 0 && insertSlot <= BoxConfig.Items.Count)
                    {
                        BoxConfig.Items.Insert(insertSlot + added <= BoxConfig.Items.Count ? insertSlot + added : BoxConfig.Items.Count, item);
                    }
                    else
                    {
                        BoxConfig.Items.Add(item);
                    }
                }
                added++;
            }

            if (added > 0)
            {
                ClampScroll();
                _manager.SaveConfig();
            }
            RequestRender();
        }

        private void LaunchItem(int index, bool asAdmin)
        {
            if (index < 0 || index >= BoxConfig.Items.Count) return;
            FenceItemConfig item = BoxConfig.Items[index];

            if (!File.Exists(item.Path) && !Directory.Exists(item.Path))
            {
                DialogResult res = MessageBox.Show(
                    "找不到目标文件或文件夹：\n" + item.Path + "\n\n是否从当前框中移除此引用？",
                    "LiteFence",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);
                if (res == DialogResult.Yes)
                {
                    BoxConfig.Items.RemoveAt(index);
                    _selectedIndex = -1;
                    _manager.SaveConfig();
                    RequestRender();
                }
                return;
            }

            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(item.Path);
                psi.UseShellExecute = true;
                if (asAdmin)
                {
                    psi.Verb = "runas";
                }
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                MessageBox.Show("无法打开项目：\n" + ex.Message, "LiteFence", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void OpenItemLocation(int index)
        {
            if (index < 0 || index >= BoxConfig.Items.Count) return;
            string path = BoxConfig.Items[index].Path;
            try
            {
                if (File.Exists(path) || Directory.Exists(path))
                {
                    Process.Start("explorer.exe", "/select,\"" + path + "\"");
                }
                else
                {
                    string dir = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                    {
                        Process.Start("explorer.exe", "\"" + dir + "\"");
                    }
                }
            }
            catch
            {
            }
        }

        private void BeginInlineRename(int itemIndex)
        {
            if (_renamePopup != null)
            {
                _renamePopup.Close();
                _renamePopup = null;
            }

            Rectangle clientRect;
            string initial;
            Font font;
            HorizontalAlignment align;

            if (itemIndex < 0)
            {
                Rectangle tr = GetTitleTextRect();
                clientRect = new Rectangle(tr.X, tr.Y + 2, Math.Max(90, tr.Width), tr.Height - 2);
                initial = BoxConfig.Title;
                font = _titleFont;
                align = HorizontalAlignment.Left;
            }
            else
            {
                Rectangle ir = GetItemRect(itemIndex);
                int top = ir.Y + S(10) + IconDrawSize + S(3);
                clientRect = new Rectangle(ir.X + S(2), top, ir.Width - S(4), S(24));
                initial = BoxConfig.Items[itemIndex].GetDisplayName();
                font = _itemFont;
                align = HorizontalAlignment.Center;
            }

            Rectangle screenRect = RectangleToScreen(clientRect);
            _hoverProgress = 1.0f;
            _hoverTarget = 1.0f;
            RequestRender();

            _renamePopup = new RenamePopupForm(initial, screenRect, font, _palette, align, delegate(string text, bool commit)
            {
                _renamePopup = null;
                if (commit && !string.IsNullOrEmpty(text))
                {
                    if (itemIndex < 0)
                    {
                        BoxConfig.Title = text;
                    }
                    else if (itemIndex < BoxConfig.Items.Count)
                    {
                        BoxConfig.Items[itemIndex].CustomName = text;
                    }
                    _manager.SaveConfig();
                }
                NativeMethods.SendToBottom(Handle);
                EnsureHoverTracking();
                RequestRender();
            });
            _renamePopup.Show(this);
        }

        private ContextMenuStrip CreateStyledMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Renderer = new Win11MenuRenderer(_palette);
            menu.Font = _itemFont;
            menu.ShowImageMargin = true;
            menu.ShowCheckMargin = false;
            menu.Opened += delegate
            {
                _menuOpen = true;
                EnsureHoverTracking();
                NativeMethods.ApplyDarkMenuStyle(menu.Handle, _palette.IsDark);
            };
            menu.Closed += delegate
            {
                _menuOpen = false;
                NativeMethods.SendToBottom(Handle);
                EnsureHoverTracking();
            };
            return menu;
        }

        private void ShowItemContextMenu(int index, Point screenPt)
        {
            ContextMenuStrip menu = CreateStyledMenu();

            ToolStripMenuItem openItem = new ToolStripMenuItem("打开");
            openItem.Click += delegate { LaunchItem(index, false); };
            menu.Items.Add(openItem);

            ToolStripMenuItem adminItem = new ToolStripMenuItem("以管理员身份运行");
            adminItem.Click += delegate { LaunchItem(index, true); };
            menu.Items.Add(adminItem);

            ToolStripMenuItem locItem = new ToolStripMenuItem("打开文件所在位置");
            locItem.Click += delegate { OpenItemLocation(index); };
            menu.Items.Add(locItem);

            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem renameItem = new ToolStripMenuItem("重命名显示名称 (F2)");
            renameItem.Click += delegate { BeginInlineRename(index); };
            menu.Items.Add(renameItem);

            ToolStripMenuItem removeItem = new ToolStripMenuItem("从框中移除 (不删原文件)");
            removeItem.Click += delegate
            {
                if (index >= 0 && index < BoxConfig.Items.Count)
                {
                    BoxConfig.Items.RemoveAt(index);
                    _selectedIndex = -1;
                    ClampScroll();
                    _manager.SaveConfig();
                    RequestRender();
                }
            };
            menu.Items.Add(removeItem);

            menu.Show(screenPt);
        }

        private void ShowBoxContextMenu(Point screenPt)
        {
            ContextMenuStrip menu = CreateStyledMenu();

            ToolStripMenuItem gridModeItem = new ToolStripMenuItem("网格自动对齐");
            gridModeItem.Checked = (BoxConfig.LayoutMode == LayoutModeNames.Grid);
            gridModeItem.Click += delegate
            {
                if (BoxConfig.LayoutMode != LayoutModeNames.Grid) ToggleLayoutMode();
            };
            menu.Items.Add(gridModeItem);

            ToolStripMenuItem freeModeItem = new ToolStripMenuItem("自由坐标摆放");
            freeModeItem.Checked = (BoxConfig.LayoutMode == LayoutModeNames.Free);
            freeModeItem.Click += delegate
            {
                if (BoxConfig.LayoutMode != LayoutModeNames.Free) ToggleLayoutMode();
            };
            menu.Items.Add(freeModeItem);

            if (BoxConfig.LayoutMode == LayoutModeNames.Free)
            {
                ToolStripMenuItem alignOnce = new ToolStripMenuItem("按网格整理一次");
                alignOnce.Click += delegate { AlignToGridOnce(); };
                menu.Items.Add(alignOnce);
            }

            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem addFilesItem = new ToolStripMenuItem("添加文件 / 快捷方式...");
            addFilesItem.Click += delegate
            {
                using (OpenFileDialog dlg = new OpenFileDialog())
                {
                    dlg.Multiselect = true;
                    dlg.DereferenceLinks = false;
                    dlg.Title = "选择要添加到“" + BoxConfig.Title + "”的文件或快捷方式";
                    if (dlg.ShowDialog() == DialogResult.OK)
                    {
                        AddFilePaths(dlg.FileNames, Point.Empty, -1);
                    }
                }
            };
            menu.Items.Add(addFilesItem);

            ToolStripMenuItem addFolderItem = new ToolStripMenuItem("添加文件夹...");
            addFolderItem.Click += delegate
            {
                using (FolderBrowserDialog dlg = new FolderBrowserDialog())
                {
                    dlg.Description = "选择要添加到“" + BoxConfig.Title + "”的文件夹";
                    if (dlg.ShowDialog() == DialogResult.OK && !string.IsNullOrEmpty(dlg.SelectedPath))
                    {
                        AddFilePaths(new string[] { dlg.SelectedPath }, Point.Empty, -1);
                    }
                }
            };
            menu.Items.Add(addFolderItem);

            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem renameBox = new ToolStripMenuItem("重命名此框");
            renameBox.Click += delegate { BeginInlineRename(-1); };
            menu.Items.Add(renameBox);

            ToolStripMenuItem collapseItem = new ToolStripMenuItem(BoxConfig.Collapsed ? "展开此框" : "收起此框");
            collapseItem.Click += delegate { ToggleCollapse(); };
            menu.Items.Add(collapseItem);

            ToolStripMenuItem lockItem = new ToolStripMenuItem("锁定位置与大小");
            lockItem.Checked = BoxConfig.Locked;
            lockItem.Click += delegate { ToggleLock(); };
            menu.Items.Add(lockItem);

            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem newBoxItem = new ToolStripMenuItem("新建收纳框");
            newBoxItem.Click += delegate { _manager.CreateNewBox(); };
            menu.Items.Add(newBoxItem);

            ToolStripMenuItem deleteBoxItem = new ToolStripMenuItem("删除此框");
            deleteBoxItem.Click += delegate { _manager.DeleteBox(this); };
            menu.Items.Add(deleteBoxItem);

            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem appearanceSub = new ToolStripMenuItem("外观与吸附设置");
            _manager.PopulateAppearanceOptions(appearanceSub.DropDownItems);
            menu.Items.Add(appearanceSub);

            ToolStripMenuItem appControlMenu = new ToolStripMenuItem("软件设置与控制");

            ToolStripMenuItem hideTrayItem = new ToolStripMenuItem(
                _manager.Config.HideTrayIcon
                    ? "取消隐藏本软件任务栏图标 (Ctrl+Alt+L)"
                    : "隐藏本软件任务栏图标 (Ctrl+Alt+L)");
            hideTrayItem.Checked = _manager.Config.HideTrayIcon;
            hideTrayItem.Click += delegate { _manager.SetTrayIconHidden(!_manager.Config.HideTrayIcon, true); };
            appControlMenu.DropDownItems.Add(hideTrayItem);

            bool desktopVisible = NativeMethods.IsDesktopIconsVisible();
            ToolStripMenuItem desktopIconsItem = new ToolStripMenuItem("隐藏系统原生桌面图标");
            desktopIconsItem.Checked = !desktopVisible;
            desktopIconsItem.Click += delegate { _manager.ToggleDesktopIcons(); };
            appControlMenu.DropDownItems.Add(desktopIconsItem);

            ToolStripMenuItem hideAllItem = new ToolStripMenuItem("隐藏所有收纳框");
            hideAllItem.Click += delegate { _manager.ShowAllBoxes(false); };
            appControlMenu.DropDownItems.Add(hideAllItem);

            appControlMenu.DropDownItems.Add(new ToolStripSeparator());

            ToolStripMenuItem exitAppItem = new ToolStripMenuItem("退出 LiteFence");
            exitAppItem.Click += delegate { _manager.ExitApp(); };
            appControlMenu.DropDownItems.Add(exitAppItem);

            menu.Items.Add(appControlMenu);

            menu.Show(screenPt);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_hoverTimer != null)
                {
                    _hoverTimer.Stop();
                    _hoverTimer.Dispose();
                }
                if (_renamePopup != null && !_renamePopup.IsDisposed)
                {
                    _renamePopup.Close();
                    _renamePopup.Dispose();
                }
                if (_titleFont != null) _titleFont.Dispose();
                if (_itemFont != null) _itemFont.Dispose();
                if (_badgeFont != null) _badgeFont.Dispose();
                if (_hintFont != null) _hintFont.Dispose();
                if (_toolTip != null) _toolTip.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
