using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

namespace LiteFence
{
    internal sealed class DragPreviewForm : Form
    {
        private Bitmap _iconBmp;
        private string _label;
        private Win11Palette _palette;
        private Font _font;

        public DragPreviewForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            Opacity = 0.85;
            Size = new Size(80, 80);
            DoubleBuffered = true;
            _font = Win11Draw.CreateUiFont(8.0f, FontStyle.Regular);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE | 0x00000020; // WS_EX_TRANSPARENT
                return cp;
            }
        }

        public void ShowPreview(FenceItemConfig item, Win11Palette palette, Point screenPt)
        {
            _palette = palette;
            _iconBmp = NativeMethods.GetShellIconBitmap(item.Path);
            _label = item.GetDisplayName();
            BackColor = palette.HeaderBack;
            Location = new Point(screenPt.X - Width / 2, screenPt.Y - Height / 2);
            if (!Visible)
            {
                Show();
            }
            NativeMethods.ApplyWin11BoxStyle(Handle, palette.IsDark, palette.AccentColor);
            Invalidate();
        }

        public void MoveTo(Point screenPt)
        {
            Location = new Point(screenPt.X - Width / 2, screenPt.Y - Height / 2);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (_palette == null) return;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            if (_iconBmp != null)
            {
                g.DrawImage(_iconBmp, new Rectangle((Width - 40) / 2, 10, 40, 40));
            }
            if (!string.IsNullOrEmpty(_label))
            {
                Rectangle tr = new Rectangle(4, 54, Width - 8, 22);
                TextRenderer.DrawText(g, _label, _font, tr, _palette.ItemText,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _font != null)
            {
                _font.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal sealed class HotkeyWindow : NativeWindow, IDisposable
    {
        private const int HotkeyId = 0x4C46; // 'LF'
        private readonly Action _onHotkey;
        private bool _registered;

        public HotkeyWindow(Action onHotkey)
        {
            _onHotkey = onHotkey;
            CreateParams cp = new CreateParams();
            cp.Caption = "LiteFenceHotkeySink";
            cp.Parent = new IntPtr(-3); // HWND_MESSAGE
            CreateHandle(cp);
            _registered = NativeMethods.RegisterHotKey(
                Handle,
                HotkeyId,
                NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT,
                (uint)Keys.L);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeMethods.WM_HOTKEY && m.WParam.ToInt32() == HotkeyId)
            {
                if (_onHotkey != null)
                {
                    _onHotkey();
                }
                return;
            }
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            if (Handle != IntPtr.Zero)
            {
                if (_registered)
                {
                    NativeMethods.UnregisterHotKey(Handle, HotkeyId);
                    _registered = false;
                }
                DestroyHandle();
            }
        }
    }

    internal sealed class FenceManager : ApplicationContext
    {
        public AppConfig Config { get; private set; }
        public Win11Palette Palette { get; private set; }

        private readonly List<FenceBoxForm> _boxes = new List<FenceBoxForm>();
        private readonly NotifyIcon _trayIcon;
        private readonly ContextMenuStrip _trayMenu;
        private readonly Font _menuFont;
        private readonly HotkeyWindow _hotkeyWindow;
        private DragPreviewForm _dragPreview;
        private FenceBoxForm _currentCrossTarget;

        public FenceManager()
        {
            Config = ConfigStore.LoadOrCreate();
            Palette = CreateCurrentPalette();
            _menuFont = Win11Draw.CreateUiFont(9.0f, FontStyle.Regular);

            _trayMenu = new ContextMenuStrip();
            _trayMenu.Opening += delegate
            {
                RebuildTrayMenu();
                NativeMethods.ApplyDarkMenuStyle(_trayMenu.Handle, Palette.IsDark);
            };

            _trayIcon = new NotifyIcon();
            _trayIcon.Text = "LiteFence 轻量化桌面整理";
            _trayIcon.ContextMenuStrip = _trayMenu;
            try
            {
                _trayIcon.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch
            {
                _trayIcon.Icon = SystemIcons.Application;
            }
            _trayIcon.MouseClick += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left)
                {
                    ToggleAllBoxesVisible();
                }
            };
            _trayIcon.Visible = !Config.HideTrayIcon;

            _hotkeyWindow = new HotkeyWindow(OnRestoreHotkeyPressed);
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

            if (Config.HideDesktopIconsOnStart)
            {
                NativeMethods.SetDesktopIconsVisible(false);
            }

            CreateInitialBoxForms();
            RebuildTrayMenu();
        }

        private Win11Palette CreateCurrentPalette()
        {
            bool isDark;
            if (Config.ThemeMode == ThemeModeNames.Dark)
            {
                isDark = true;
            }
            else if (Config.ThemeMode == ThemeModeNames.Light)
            {
                isDark = false;
            }
            else
            {
                isDark = NativeMethods.IsSystemDarkMode();
            }
            return Win11Palette.Create(isDark);
        }

        private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (e.Category == UserPreferenceCategory.General || e.Category == UserPreferenceCategory.Color)
            {
                OnSystemThemePossiblyChanged();
            }
        }

        public void OnSystemThemePossiblyChanged()
        {
            if (Config.ThemeMode != ThemeModeNames.System)
            {
                return;
            }
            Win11Palette next = CreateCurrentPalette();
            if (next.IsDark != Palette.IsDark)
            {
                Palette = next;
                ApplyAppearanceToAll();
            }
        }

        private void CreateInitialBoxForms()
        {
            foreach (FenceBoxConfig boxCfg in Config.Boxes)
            {
                FenceBoxForm form = new FenceBoxForm(this, boxCfg, Palette, Config.OpacityPercent);
                _boxes.Add(form);
                if (Config.BoxesVisible)
                {
                    form.Show();
                    NativeMethods.SendToBottom(form.Handle);
                }
            }
            if (!Config.AllowBoxOverlap)
            {
                ResolveAllOverlaps();
            }
        }

        public List<Rectangle> GetOtherBoxBounds(FenceBoxForm exclude)
        {
            List<Rectangle> list = new List<Rectangle>();
            foreach (FenceBoxForm box in _boxes)
            {
                if (box != exclude && box.Visible)
                {
                    list.Add(box.Bounds);
                }
            }
            return list;
        }

        public Rectangle[] GetAllWorkingAreas()
        {
            Screen[] screens = Screen.AllScreens;
            if (screens == null || screens.Length == 0)
            {
                return new Rectangle[] { new Rectangle(0, 0, 1280, 720) };
            }
            Rectangle[] areas = new Rectangle[screens.Length];
            for (int i = 0; i < screens.Length; i++)
            {
                areas[i] = screens[i].WorkingArea;
            }
            return areas;
        }

        public Rectangle ResolveMoveBounds(FenceBoxForm source, Rectangle proposed, int snapDist)
        {
            return BoxBoundsSolver.SnapAndResolveMove(
                proposed,
                source.Bounds,
                GetOtherBoxBounds(source),
                GetAllWorkingAreas(),
                snapDist,
                Config.SnapEdges,
                Config.AllowBoxOverlap);
        }

        public Rectangle ResolveResizeBounds(FenceBoxForm source, Rectangle proposed, int wmszEdge, int minW, int minH, int snapDist)
        {
            return BoxBoundsSolver.SnapAndResolveResize(
                proposed,
                source.Bounds,
                wmszEdge,
                GetOtherBoxBounds(source),
                GetAllWorkingAreas(),
                minW,
                minH,
                snapDist,
                Config.SnapEdges,
                Config.AllowBoxOverlap);
        }

        public Point FindFreeBoxLocation(Size size, FenceBoxForm exclude, int preferredX, int preferredY)
        {
            Screen scr = Screen.FromPoint(new Point(preferredX, preferredY));
            Rectangle wa = scr != null ? scr.WorkingArea : new Rectangle(0, 0, 1280, 720);
            return BoxBoundsSolver.FindFreeLocation(size, GetOtherBoxBounds(exclude), wa, preferredX, preferredY);
        }

        public void ResolveAllOverlaps()
        {
            if (Config.AllowBoxOverlap || _boxes.Count <= 1) return;

            List<Rectangle> placed = new List<Rectangle>();
            bool changed = false;

            for (int i = 0; i < _boxes.Count; i++)
            {
                FenceBoxForm box = _boxes[i];
                if (!box.Visible) continue;

                Rectangle cur = box.Bounds;
                if (BoxBoundsSolver.IntersectsAny(cur, placed))
                {
                    Screen scr = Screen.FromRectangle(cur);
                    Rectangle wa = scr != null ? scr.WorkingArea : new Rectangle(0, 0, 1280, 720);
                    Point freeLoc = BoxBoundsSolver.FindFreeLocation(cur.Size, placed, wa, cur.Left, cur.Top);
                    box.Location = freeLoc;
                    box.BoxConfig.X = freeLoc.X;
                    box.BoxConfig.Y = freeLoc.Y;
                    cur = box.Bounds;
                    changed = true;
                }
                placed.Add(cur);
            }

            if (changed)
            {
                SaveConfig();
            }
        }

        public void SaveConfig()
        {
            ConfigStore.Save(Config);
        }

        public void ApplyAppearanceToAll()
        {
            Palette = CreateCurrentPalette();
            foreach (FenceBoxForm box in _boxes)
            {
                box.ApplyAppearance(Palette, Config.OpacityPercent);
            }
            RebuildTrayMenu();
        }

        public void CreateNewBox()
        {
            Rectangle wa = Screen.PrimaryScreen != null
                ? Screen.PrimaryScreen.WorkingArea
                : new Rectangle(0, 0, 1280, 720);

            int offset = (_boxes.Count % 6) * 28;
            int w = 320;
            int h = 280;
            int x = Math.Max(wa.Left + 24, wa.Left + (wa.Width - w) / 2 + offset);
            int y = Math.Max(wa.Top + 24, wa.Top + (wa.Height - h) / 2 + offset);

            if (!Config.AllowBoxOverlap)
            {
                Point freeLoc = FindFreeBoxLocation(new Size(w, h), null, x, y);
                x = freeLoc.X;
                y = freeLoc.Y;
            }

            FenceBoxConfig cfg = new FenceBoxConfig
            {
                Title = "分类框 " + (Config.Boxes.Count + 1),
                X = x,
                Y = y,
                Width = w,
                Height = h,
                LayoutMode = LayoutModeNames.Grid
            };
            Config.Boxes.Add(cfg);
            Config.BoxesVisible = true;
            SaveConfig();

            FenceBoxForm form = new FenceBoxForm(this, cfg, Palette, Config.OpacityPercent);
            _boxes.Add(form);
            ShowAllBoxes(true);
            form.Show();
            NativeMethods.SendToBottom(form.Handle);
        }

        public void DeleteBox(FenceBoxForm box)
        {
            if (box == null) return;
            if (box.BoxConfig.Items.Count > 0)
            {
                DialogResult res = MessageBox.Show(
                    "“" + box.BoxConfig.Title + "”内还有 " + box.BoxConfig.Items.Count + " 个图标引用（不会删除原始文件）。\n确定删除此收纳框吗？",
                    "LiteFence",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);
                if (res != DialogResult.Yes)
                {
                    return;
                }
            }

            Config.Boxes.Remove(box.BoxConfig);
            _boxes.Remove(box);
            box.Close();
            box.Dispose();
            SaveConfig();
        }

        public void ToggleAllBoxesVisible()
        {
            ShowAllBoxes(!Config.BoxesVisible);
        }

        public void ShowAllBoxes(bool visible)
        {
            Config.BoxesVisible = visible;
            SaveConfig();
            foreach (FenceBoxForm box in _boxes)
            {
                if (visible)
                {
                    if (!box.Visible)
                    {
                        box.Show();
                    }
                    NativeMethods.SendToBottom(box.Handle);
                }
                else
                {
                    box.Hide();
                }
            }
        }

        public void BeginCrossBoxDragPreview(FenceItemConfig item, Point screenPt)
        {
            if (_dragPreview == null || _dragPreview.IsDisposed)
            {
                _dragPreview = new DragPreviewForm();
            }
            _dragPreview.ShowPreview(item, Palette, screenPt);
        }

        public void MoveCrossBoxDragPreview(Point screenPt)
        {
            if (_dragPreview != null && !_dragPreview.IsDisposed)
            {
                _dragPreview.MoveTo(screenPt);
            }
        }

        public void UpdateCrossBoxDrag(FenceBoxForm source, Point screenPt, FenceItemConfig item)
        {
            MoveCrossBoxDragPreview(screenPt);

            FenceBoxForm target = FindTargetBox(source, screenPt);
            if (_currentCrossTarget != null && _currentCrossTarget != target)
            {
                _currentCrossTarget.SetExternalDropHighlight(false, Point.Empty);
            }
            _currentCrossTarget = target;
            if (_currentCrossTarget != null)
            {
                _currentCrossTarget.SetExternalDropHighlight(true, _currentCrossTarget.PointToClient(screenPt));
            }
        }

        public void ClearCrossBoxTargetHighlight(FenceBoxForm source)
        {
            if (_currentCrossTarget != null && _currentCrossTarget != source)
            {
                _currentCrossTarget.SetExternalDropHighlight(false, Point.Empty);
                _currentCrossTarget = null;
            }
        }

        public bool CompleteCrossBoxDrop(FenceBoxForm source, Point screenPt, FenceItemConfig item)
        {
            FenceBoxForm target = FindTargetBox(source, screenPt);
            if (_currentCrossTarget != null)
            {
                _currentCrossTarget.SetExternalDropHighlight(false, Point.Empty);
                _currentCrossTarget = null;
            }
            if (target == null)
            {
                return false;
            }
            target.AcceptExternalItem(item, screenPt);
            return true;
        }

        public void EndCrossBoxDragPreview()
        {
            if (_currentCrossTarget != null)
            {
                _currentCrossTarget.SetExternalDropHighlight(false, Point.Empty);
                _currentCrossTarget = null;
            }
            if (_dragPreview != null && !_dragPreview.IsDisposed)
            {
                _dragPreview.Hide();
            }
        }

        private FenceBoxForm FindTargetBox(FenceBoxForm source, Point screenPt)
        {
            foreach (FenceBoxForm box in _boxes)
            {
                if (box != source && box.Visible && !box.BoxConfig.Collapsed && box.Bounds.Contains(screenPt))
                {
                    return box;
                }
            }
            return null;
        }

        private void RebuildTrayMenu()
        {
            _trayMenu.Items.Clear();
            _trayMenu.Renderer = new Win11MenuRenderer(Palette);
            _trayMenu.Font = _menuFont;
            _trayMenu.ShowImageMargin = true;
            _trayMenu.ShowCheckMargin = false;

            ToolStripMenuItem newBox = new ToolStripMenuItem("新建收纳框");
            newBox.Click += delegate { CreateNewBox(); };
            _trayMenu.Items.Add(newBox);

            ToolStripMenuItem toggleBoxes = new ToolStripMenuItem("显示收纳框");
            toggleBoxes.Checked = Config.BoxesVisible;
            toggleBoxes.Click += delegate { ToggleAllBoxesVisible(); };
            _trayMenu.Items.Add(toggleBoxes);

            bool desktopVisible = NativeMethods.IsDesktopIconsVisible();
            ToolStripMenuItem hideDesktop = new ToolStripMenuItem("隐藏系统原生桌面图标");
            hideDesktop.Checked = !desktopVisible;
            hideDesktop.Click += delegate
            {
                ToggleDesktopIcons();
            };
            _trayMenu.Items.Add(hideDesktop);

            ToolStripMenuItem hideTray = new ToolStripMenuItem("隐藏本软件任务栏图标 (恢复: Ctrl+Alt+L)");
            hideTray.Checked = Config.HideTrayIcon;
            hideTray.Click += delegate
            {
                SetTrayIconHidden(!Config.HideTrayIcon, true);
            };
            _trayMenu.Items.Add(hideTray);

            _trayMenu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem batchLayout = new ToolStripMenuItem("全部框布局模式");
            ToolStripMenuItem allGrid = new ToolStripMenuItem("全部切换为：网格对齐");
            allGrid.Click += delegate
            {
                foreach (FenceBoxForm b in _boxes)
                {
                    if (b.BoxConfig.LayoutMode != LayoutModeNames.Grid) b.ToggleLayoutMode();
                }
            };
            ToolStripMenuItem allFree = new ToolStripMenuItem("全部切换为：自由摆放");
            allFree.Click += delegate
            {
                foreach (FenceBoxForm b in _boxes)
                {
                    if (b.BoxConfig.LayoutMode != LayoutModeNames.Free) b.ToggleLayoutMode();
                }
            };
            batchLayout.DropDownItems.Add(allGrid);
            batchLayout.DropDownItems.Add(allFree);
            _trayMenu.Items.Add(batchLayout);

            ToolStripMenuItem appearanceMenu = new ToolStripMenuItem("外观与主题");

            ToolStripMenuItem themeSys = new ToolStripMenuItem("主题：跟随 Windows 11");
            themeSys.Checked = (Config.ThemeMode == ThemeModeNames.System);
            themeSys.Click += delegate { Config.ThemeMode = ThemeModeNames.System; SaveConfig(); ApplyAppearanceToAll(); };

            ToolStripMenuItem themeDark = new ToolStripMenuItem("主题：深色模式");
            themeDark.Checked = (Config.ThemeMode == ThemeModeNames.Dark);
            themeDark.Click += delegate { Config.ThemeMode = ThemeModeNames.Dark; SaveConfig(); ApplyAppearanceToAll(); };

            ToolStripMenuItem themeLight = new ToolStripMenuItem("主题：浅色模式");
            themeLight.Checked = (Config.ThemeMode == ThemeModeNames.Light);
            themeLight.Click += delegate { Config.ThemeMode = ThemeModeNames.Light; SaveConfig(); ApplyAppearanceToAll(); };

            appearanceMenu.DropDownItems.Add(themeSys);
            appearanceMenu.DropDownItems.Add(themeDark);
            appearanceMenu.DropDownItems.Add(themeLight);
            appearanceMenu.DropDownItems.Add(new ToolStripSeparator());

            PopulateAppearanceOptions(appearanceMenu.DropDownItems);
            _trayMenu.Items.Add(appearanceMenu);

            ToolStripMenuItem autoStart = new ToolStripMenuItem("开机自动启动");
            autoStart.Checked = NativeMethods.IsAutoStartEnabled();
            autoStart.Click += delegate
            {
                bool next = !NativeMethods.IsAutoStartEnabled();
                NativeMethods.SetAutoStartEnabled(next, Application.ExecutablePath);
            };
            _trayMenu.Items.Add(autoStart);

            ToolStripMenuItem openCfgDir = new ToolStripMenuItem("打开配置文件目录");
            openCfgDir.Click += delegate
            {
                try
                {
                    Process.Start("explorer.exe", "/select,\"" + ConfigStore.ConfigFilePath + "\"");
                }
                catch
                {
                }
            };
            _trayMenu.Items.Add(openCfgDir);

            _trayMenu.Items.Add(new ToolStripSeparator());

            if (!desktopVisible)
            {
                ToolStripMenuItem exitRestore = new ToolStripMenuItem("退出并恢复桌面图标");
                exitRestore.Click += delegate
                {
                    NativeMethods.SetDesktopIconsVisible(true);
                    Config.HideDesktopIconsOnStart = false;
                    SaveConfig();
                    ExitGracefully();
                };
                _trayMenu.Items.Add(exitRestore);
            }

            ToolStripMenuItem exitItem = new ToolStripMenuItem("退出");
            exitItem.Click += delegate { ExitGracefully(); };
            _trayMenu.Items.Add(exitItem);
        }

        public void PopulateAppearanceOptions(ToolStripItemCollection items)
        {
            int[] opacities = new int[] { 0, 15, 30, 50, 75, 90, 100 };
            foreach (int op in opacities)
            {
                int val = op;
                string suffix = val == 0 ? " (全透明)" : (val <= 30 ? " (低透明)" : (val == 90 ? " (默认)" : string.Empty));
                ToolStripMenuItem opItem = new ToolStripMenuItem("背景不透明度：" + val + "%" + suffix);
                opItem.Checked = (Config.OpacityPercent == val);
                opItem.Click += delegate
                {
                    Config.OpacityPercent = val;
                    SaveConfig();
                    ApplyAppearanceToAll();
                };
                items.Add(opItem);
            }

            items.Add(new ToolStripSeparator());

            ToolStripMenuItem autoHideItem = new ToolStripMenuItem("鼠标离开时自动隐藏头部");
            autoHideItem.Checked = Config.AutoHideHeader;
            autoHideItem.Click += delegate
            {
                Config.AutoHideHeader = !Config.AutoHideHeader;
                SaveConfig();
                ApplyAppearanceToAll();
            };
            items.Add(autoHideItem);

            items.Add(new ToolStripSeparator());

            ToolStripMenuItem snapItem = new ToolStripMenuItem("边界互相与屏幕边缘吸附");
            snapItem.Checked = Config.SnapEdges;
            snapItem.Click += delegate
            {
                Config.SnapEdges = !Config.SnapEdges;
                SaveConfig();
                RebuildTrayMenu();
            };
            items.Add(snapItem);

            ToolStripMenuItem overlapItem = new ToolStripMenuItem("允许框与框互相叠加");
            overlapItem.Checked = Config.AllowBoxOverlap;
            overlapItem.Click += delegate
            {
                Config.AllowBoxOverlap = !Config.AllowBoxOverlap;
                if (!Config.AllowBoxOverlap)
                {
                    ResolveAllOverlaps();
                }
                SaveConfig();
                RebuildTrayMenu();
            };
            items.Add(overlapItem);
        }

        public void ToggleDesktopIcons()
        {
            bool targetVisible = !NativeMethods.IsDesktopIconsVisible();
            if (NativeMethods.SetDesktopIconsVisible(targetVisible))
            {
                Config.HideDesktopIconsOnStart = !targetVisible;
                SaveConfig();
            }
        }

        public void SetTrayIconHidden(bool hidden, bool showHintIfFirstTime)
        {
            Config.HideTrayIcon = hidden;
            _trayIcon.Visible = !hidden;
            SaveConfig();

            if (hidden && showHintIfFirstTime && !Config.HideTrayIconTipShown)
            {
                Config.HideTrayIconTipShown = true;
                SaveConfig();
                MessageBox.Show(
                    "已隐藏 LiteFence 的任务栏托盘图标。\n\n如需取消隐藏或控制软件，可通过以下任一方式：\n" +
                    "1. 按全局快捷键 Ctrl + Alt + L\n" +
                    "2. 在任意收纳框右上角「···」菜单中取消隐藏\n" +
                    "3. 再次运行 LiteFence.exe 自动唤醒恢复",
                    "LiteFence",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
        }

        public void OnRestoreHotkeyPressed()
        {
            if (Config.HideTrayIcon)
            {
                SetTrayIconHidden(false, false);
                ShowAllBoxes(true);
            }
            else
            {
                ToggleAllBoxesVisible();
            }
        }

        public void WakeUpAndRestore()
        {
            if (Config.HideTrayIcon)
            {
                SetTrayIconHidden(false, false);
            }
            ShowAllBoxes(true);
        }

        public void ExitApp()
        {
            ExitGracefully();
        }

        private void ExitGracefully()
        {
            SaveConfig();
            _trayIcon.Visible = false;
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
            if (_hotkeyWindow != null)
            {
                _hotkeyWindow.Dispose();
            }
            foreach (FenceBoxForm box in _boxes.ToArray())
            {
                box.Close();
                box.Dispose();
            }
            if (_dragPreview != null && !_dragPreview.IsDisposed)
            {
                _dragPreview.Close();
                _dragPreview.Dispose();
            }
            ExitThread();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
                if (_hotkeyWindow != null) _hotkeyWindow.Dispose();
                if (_trayIcon != null) _trayIcon.Dispose();
                if (_trayMenu != null) _trayMenu.Dispose();
                if (_menuFont != null) _menuFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
