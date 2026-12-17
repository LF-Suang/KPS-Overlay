// KPS Overlay 设置编辑器主窗体：三栏自适应布局、全高可缩放预览、可靠实按测试、自由统计排版
using System;
using System.Drawing;
using System.Windows.Forms;

namespace KPSOverlaySettings
{
    partial class MainForm : Form, IMessageFilter
    {
        ConfigStore store;
        readonly string path;
        readonly ToolTip tips = new ToolTip();
        System.Drawing.Icon appIcon;

        bool loading, dirty;
        string currentMode;
        // 顶部与状态
        Label connectionPill, detailLabel, keyTestPill, previewCaption;
        Button undoBtn, quickOverlay;
        Label saveStatus;
        TopTabButton liveTab, historyTab;
        Control liveWorkspace, historyWorkspace;
        Panel historyPage;
        bool mergedOutput;
        readonly bool interactive;
        bool ready, groupOpen, discreteAction;
        readonly System.Windows.Forms.Timer statusTimer = new System.Windows.Forms.Timer();
        int statusChecking;
        int fastProbes;

        // 左侧模板列表与顶部页签
        readonly TopTabButton[] navButtons = new TopTabButton[5];
        readonly Panel[] pages = new Panel[5];
        int activePage;
        readonly Point[] tabPan=new Point[5];
        readonly float?[] tabZoom=new float?[5];

        // 配置页与预览分栏
        SplitContainer mainSplit;
        TableLayoutPanel previewHost, overlayPreviewHost;

        sealed class BufferedCanvas : Panel { public BufferedCanvas() { DoubleBuffered=true; ResizeRedraw=true; } }
        public MainForm(string configPath, bool interactive = false)
        {
            this.interactive = interactive;
            Theme.SetAccent(Theme.DefaultAccent);
            path = configPath;
            try
            {
                store = ConfigStore.Load(path);
            }
            catch (Exception ex)
            {
                store = new ConfigStore { Path = path, Root = new JMap() };
                ConfigStore.Stats(store.Root);
                ConfigStore.Modes(store.Root);
                MessageBox.Show(string.Format(UiText.ConfigReadError, Environment.NewLine, ex.Message),
                    UiText.DialogTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            groupBaseline = savedSig = store.Serialize();

            AutoScaleMode = AutoScaleMode.None;
            try { appIcon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath); Icon = appIcon; } catch { }
            Text = SettingsApplication.Title;
            Font = Theme.Ui;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            KeyPreview = true;
            StartPosition = FormStartPosition.CenterScreen;

            Rectangle work = Screen.FromPoint(Cursor.Position).WorkingArea;
            int initW = Math.Max(Theme.Dpi(1040), Math.Min(Theme.Dpi(1420), work.Width - 48));
            int initH = Math.Max(Theme.Dpi(680), Math.Min(Theme.Dpi(880), work.Height - 48));
            ClientSize = new Size(Math.Min(initW, work.Width - 24), Math.Min(initH, work.Height - 24));
            MinimumSize = new Size(Math.Min(Theme.Dpi(960), work.Width), Math.Min(Theme.Dpi(620), work.Height));
            if (work.Width <= Theme.Dpi(1280)) WindowState = FormWindowState.Maximized;

            TableLayoutPanel root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                BackColor = Theme.Bg
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.Dpi(52)));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.Dpi(34)));
            Controls.Add(root);

            BuildHeader(root);
            BuildWorkspace(root);
            BuildFooter(root);
            liveSyncTimer.Interval = 350;
            liveSyncTimer.Tick += delegate
            {
                liveSyncTimer.Stop();
                if (dirty) Save();
            };

            WireBlurToPreview(this);
            InitializeAppearance();
            LoadCustomColors();
            ColorField.PaletteChanged += OnCustomColorsChanged;
            SwitchPage(0);
            LoadStats();
            ReloadModes(null);
            ready = true;
            UpdateDirty();

            Application.AddMessageFilter(this);
            Deactivate += delegate { ReleaseKeycaps(); CancelCapture(); if (preview != null) preview.ReleaseInput(); };
            FormClosing += OnClosing;

            Shown += delegate
            {
                PollBackendStatusAsync();
                statusTimer.Interval = 2500;
                statusTimer.Tick += delegate
                {
                    if (historyWorkspace.Visible) RefreshHistoryView();
                    RefreshDesktopStatus();
                    PollBackendStatusAsync();
                    if (fastProbes > 0 && --fastProbes == 0) statusTimer.Interval = 2500;
                };
                statusTimer.Start();
                FocusPreview();
            };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ColorField.PaletteChanged -= OnCustomColorsChanged;
                Application.RemoveMessageFilter(this);
                wallpaper.Dispose();
                if(desktopRenderer!=null) desktopRenderer.Dispose();
                desktopTimer.Dispose(); if(desktopFeed!=null) desktopFeed.Dispose(); if(desktopImage!=null) desktopImage.Dispose();
                tips.Dispose();
                statusTimer.Dispose();
                liveSyncTimer.Dispose();
                if (appIcon != null) appIcon.Dispose();
            }
            base.Dispose(disposing);
        }

        // 点击任意空白区域或标签时自动把焦点归还给预览区，并关闭非输入控件的 IME。
        // 注意：面板类容器（Panel / TableLayoutPanel / SectionCard 等）绝不设置
        // ImeMode.Disable，否则其中的 TextBox（默认 Inherit）会继承禁用状态，导致
        // 系统中文输入法无法输入。只有预览区自身显式禁用 IME（见 PreviewPanel）。
        void WireBlurToPreview(Control parent)
        {
            foreach (Control c in parent.Controls)
            {
                if (!(c is TextBoxBase) && !(c is Panel)) c.ImeMode = ImeMode.Disable;
                if (c is Panel || c is Label)
                {
                    if (c != preview)
                    {
                        c.MouseDown += delegate { FocusPreview(); };
                    }
                }
                if (c.HasChildren) WireBlurToPreview(c);
            }
        }

        
        // 拖拽窗口边框/角落缩放时暂停内部复杂布局重算，松手后一次性排布，彻底消除卡顿
        protected override void OnResizeBegin(EventArgs e)
        {
            base.OnResizeBegin(e);
            SuspendLayout();
        }

        protected override void OnResizeEnd(EventArgs e)
        {
            base.OnResizeEnd(e);
            ResumeLayout(true);
            if (preview != null) preview.Invalidate();
        }

        void FocusPreview()
        {
            if (preview != null && preview.CanFocus && !preview.Focused)
            {
                preview.Focus();
            }
            UpdateKeyTestStatus();
        }

        void UpdateKeyTestStatus()
        {
            if (keyTestPill == null) return;
            if (recording >= 0)
            {
                keyTestPill.Text = UiText.CaptureStatus;
                keyTestPill.ForeColor = Theme.AccentDark;
            }
            else if (preview != null && preview.IsLoop)
            {
                keyTestPill.Text = UiText.DemoStatus;
                keyTestPill.ForeColor = Theme.Muted;
            }
            else if (IsEditingTextInput(ActiveControl))
            {
                keyTestPill.Text = UiText.InputStatus;
                keyTestPill.ForeColor = Theme.Warn;
            }
            else
            {
                keyTestPill.Text = preview!=null && preview.UsingLive ? UiText.LiveStatus : UiText.TestStatus;
                keyTestPill.ForeColor = Theme.Ok;
            }
        }

        // ---- 顶部栏 --------------------------------------------------------
        void BuildHeader(TableLayoutPanel root)
        {
            TableLayoutPanel bar = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Margin = Padding.Empty,
                Padding = new Padding(14, 8, 14, 8),
                BackColor = Theme.Card,
                ColumnCount = 3,
                RowCount = 1
            };
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            root.Controls.Add(bar, 0, 0);

            FlowLayoutPanel left = Flow();
            if (appIcon != null)
            {
                Panel logo = new Panel { Width = Theme.Dpi(24), Height = Theme.Dpi(24), Margin = new Padding(0, 4, 8, 0) };
                logo.Paint += delegate(object s, PaintEventArgs e) { e.Graphics.DrawIcon(appIcon, logo.ClientRectangle); };
                left.Controls.Add(logo);
            }
            left.Controls.Add(new Label { Text = UiText.Product, Font = Theme.UiTitle, ForeColor = Theme.Text, AutoSize = true, Margin = new Padding(0, 6, 16, 0) });
            bar.Controls.Add(left, 0, 0);

            FlowLayoutPanel mid = Flow();
            connectionPill = new Label
            {
                Text = UiText.Connecting,
                Font = Theme.UiSmall,
                ForeColor = Theme.Muted,
                BackColor = Theme.Field,
                AutoSize = true,
                Padding = new Padding(10, 5, 10, 5),
                Margin = new Padding(0, 5, 0, 0),
                Cursor = Cursors.Hand
            };
            tips.SetToolTip(connectionPill, UiText.ReconnectHint);
            connectionPill.Click += delegate { TriggerReconnect(); };
            mid.Controls.Add(connectionPill);
            bar.Controls.Add(mid, 1, 0);

            FlowLayoutPanel right = Flow();
            liveTab = new TopTabButton(UiText.LiveConfig); historyTab = new TopTabButton(UiText.History);
            liveTab.Click += delegate { ShowHistory(false); };
            historyTab.Click += delegate { ShowHistory(true); };
            left.Controls.AddRange(new Control[] { liveTab, historyTab });
            saveStatus = new Label { AutoSize=true, ForeColor=Theme.Err, Margin=new Padding(2,8,6,0), Visible=false };
            undoBtn = SoftButton(UiText.Undo); undoBtn.Click += delegate { Undo(); };
            var files=SoftButton(UiText.ConfigMenu);
            var fileMenu=new ContextMenuStrip();
            fileMenu.Items.Add(UiText.ImportConfig,null,ImportConfig);
            fileMenu.Items.Add(UiText.ExportConfig,null,ExportConfig);
            files.Click+=delegate { fileMenu.Show(files,0,files.Height); };
            files.Disposed+=delegate { fileMenu.Dispose(); };
            quickOverlay = SoftButton(UiText.QuickOverlayOff);
            quickOverlay.Click += delegate { ToggleOverlay(); };
            right.Controls.AddRange(new Control[] { saveStatus, undoBtn, files, quickOverlay });
            bar.Controls.Add(right, 2, 0);
        }

        void BuildFooter(TableLayoutPanel root)
        {
            Panel bar = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Card, Padding = new Padding(14, 0, 14, 0) };
            bar.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Theme.Line)) e.Graphics.DrawLine(p, 0, 0, bar.Width, 0);
            };
            detailLabel = new Label
            {
                Dock = DockStyle.Fill,
                Text = UiText.EditorShortcuts,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true,
                Font = Theme.UiSmall,
                ForeColor = Theme.Muted
            };
            bar.Controls.Add(detailLabel);
            root.Controls.Add(bar, 0, 2);
        }

        // ---- 三栏主体工作区 ------------------------------------------------
        void BuildWorkspace(TableLayoutPanel root)
        {
            TableLayoutPanel body = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Margin = Padding.Empty,
                ColumnCount = 2,
                RowCount = 1,
                BackColor = Theme.Bg
            };
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.Dpi(216)));
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var workspace = new Panel { Dock=DockStyle.Fill, Margin=Padding.Empty };
            root.Controls.Add(workspace,0,1); workspace.Controls.Add(body); liveWorkspace=body;
            historyPage = new Panel { Dock=DockStyle.Fill, Padding=new Padding(Theme.Dpi(12)), Visible=false };
            workspace.Controls.Add(historyPage); historyWorkspace=historyPage;
            BuildHistoryPage(historyPage);

            BuildLeftRail(body);

            mainSplit = new SplitContainer
            {
                Size = new Size(Theme.Dpi(1080), Theme.Dpi(720)),
                Dock = DockStyle.Fill,
                Orientation = Orientation.Vertical,
                SplitterWidth = 7,
                BackColor = Theme.Line,
                Panel1MinSize = Theme.Dpi(380),
                Panel2MinSize = Theme.Dpi(300),
                SplitterDistance = Theme.Dpi(560)
            };
            mainSplit.Panel1.BackColor = Theme.Bg;
            mainSplit.Panel2.BackColor = Theme.Bg;
            mainSplit.Panel1.Padding = new Padding(12, 10, 8, 10);
            mainSplit.Panel2.Padding = new Padding(6, 10, 12, 10);
            body.Controls.Add(mainSplit, 1, 0);

            BuildCenterPages(mainSplit.Panel1);
            BuildPreviewPane(mainSplit.Panel2);

            // 初始给中间设置区和右侧预览区合理比例（约 58% / 42%，随窗口宽度自适应）
            Load += delegate
            {
                int avail = mainSplit.Width;
                if (avail > mainSplit.Panel1MinSize + mainSplit.Panel2MinSize)
                {
                    int target = (int)Math.Round(avail * 0.58);
                    target = Math.Max(mainSplit.Panel1MinSize, Math.Min(avail - mainSplit.Panel2MinSize, target));
                    mainSplit.SplitterDistance = target;
                }
            };
        }


        protected override CreateParams CreateParams {
            get { var cp=base.CreateParams; cp.ExStyle |= 0x02000000; return cp; } // WS_EX_COMPOSITED
        }

        // WM_SETREDRAW on a top-level window toggles WS_VISIBLE and its taskbar entry.
        // WS_EX_COMPOSITED already buffers child painting. Batch layout only.
        void WithFrozenRedraw(Action body)
        {
            SuspendLayout();
            try { body(); }
            finally { ResumeLayout(true); Invalidate(true); }
        }

        // Visible is inherited: a hidden parent masks the child's own visibility flag.
        static void SetChildVisible(Control child, bool visible) {
            if (!child.Parent.Visible || child.Visible!=visible) child.Visible=visible;
        }

        internal void ShowHistory(bool show)
        {
            ReleaseKeycaps(); CancelCapture(); if (popup!=null) popup.Close();
            if (Visible && historyWorkspace.Visible==show) return;
            WithFrozenRedraw(delegate {
                SetChildVisible(liveWorkspace,!show); SetChildVisible(historyWorkspace,show);
                liveTab.Active=!show; historyTab.Active=show;
                desktopTimer.Enabled=!show && activePage==4;
                if(show) { preview.ReleaseInput(); RefreshHistoryView(false); }
            });
        }

        void SwitchPage(int index)
        {
            ReleaseKeycaps(); CancelCapture();
            if (popup!=null) popup.Close();
            if (liveWorkspace.Visible && activePage==index) return;
            WithFrozenRedraw(delegate {
                tabPan[activePage]=preview.Pan.Offset; tabZoom[activePage]=preview.ManualZoom;
                activePage=index;
                preview.Pan.Offset=tabPan[index]; preview.ManualZoom=tabZoom[index];
                liveTab.Active=true; historyTab.Active=false;
                mainSplit.Panel2Collapsed=false;
                SetChildVisible(previewHost,index<4); SetChildVisible(overlayPreviewHost,index==4);
                testReset.Visible=index!=3 && !preview.UsingLive;
                preview.ViewFilter=index<=1?PreviewViewFilter.Keys:index==2?PreviewViewFilter.Stats:
                    mergedOutput?PreviewViewFilter.All:PreviewViewFilter.Split;
                desktopTimer.Enabled=index==4;
                if(index==4) desktopCanvas.Invalidate();
                for (int i=0;i<pages.Length;i++) {
                    if (navButtons[i].Active!=(i==index)) navButtons[i].Active=i==index;
                    SetChildVisible(pages[i],i==index);
                }
            });
        }

        // ---- 中间栏：顶部横向分类标签 + 5 个单列设置页 ----------------------
        void BuildCenterPages(Control host)
        {
            TableLayoutPanel wrap = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                BackColor = Theme.Bg
            };
            wrap.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            wrap.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.Dpi(40)));
            wrap.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            host.Controls.Add(wrap);

            FlowLayoutPanel tabBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                WrapContents = false,
                BackColor = Theme.Bg,
                Padding = new Padding(0, 2, 0, 0),
                Margin = Padding.Empty
            };
            tabBar.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Theme.Line)) e.Graphics.DrawLine(p, 0, tabBar.Height - 1, tabBar.Width, tabBar.Height - 1);
            };
            string[] titles = { UiText.BindingsTab, UiText.TrailsTab, UiText.KpsStats, UiText.ObsTab, UiText.OverlayTab };
            for (int i = 0; i < titles.Length; i++)
            {
                int idx = i;
                TopTabButton btn = new TopTabButton(titles[i]);
                btn.Click += delegate { SwitchPage(idx); FocusPreview(); };
                navButtons[i] = btn;
                btn.AutoSize=false; btn.Padding=Padding.Empty; btn.Margin=Padding.Empty;
                tabBar.Controls.Add(btn);
            }
            tabBar.SizeChanged += delegate {
                const TextFormatFlags flags = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
                int padEach = Theme.Dpi(12);
                int normalTotal = 0;
                foreach (var b in navButtons)
                    normalTotal += TextRenderer.MeasureText(b.Text, Theme.UiBold, Size.Empty, flags).Width + padEach;
                bool useCompact = normalTotal > tabBar.ClientSize.Width;
                Font f = useCompact ? Theme.UiSmallBold : Theme.UiBold;
                int[] widths = new int[navButtons.Length];
                int sum = 0;
                for (int i = 0; i < navButtons.Length; i++)
                {
                    navButtons[i].Compact = useCompact;
                    widths[i] = TextRenderer.MeasureText(navButtons[i].Text, f, Size.Empty, flags).Width + Theme.Dpi(10);
                    sum += widths[i];
                }
                int room = tabBar.ClientSize.Width - sum;
                for (int i = 0; i < navButtons.Length; i++)
                {
                    int extra = room >= 0 ? room / navButtons.Length : (room * widths[i]) / Math.Max(1, sum);
                    navButtons[i].Width = Math.Max(Theme.Dpi(44), widths[i] + extra);
                }
            };
            wrap.Controls.Add(tabBar, 0, 0);

            Panel contentHost = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg, Padding = new Padding(0, 10, 0, 0) };
            wrap.Controls.Add(contentHost, 0, 1);

            for (int i = 0; i < pages.Length; i++)
            {
                Panel p = new SettingsPage
                {
                    Dock = DockStyle.Fill,
                    AutoScroll = true,
                    BackColor = Theme.Bg,
                    Padding = new Padding(0, 0, 8, 0),
                    Visible = false
                };
                pages[i] = p;
                contentHost.Controls.Add(p);
            }
            BuildPageKeys(pages[0]);
            BuildPageAppearance(pages[1]);
            BuildPageStats(pages[2]);
            BuildPageObs(pages[3]);
            BuildPageOverlay(pages[4]);

        }

        static void AddCards(Panel page, params Control[] cards)
        {
            for (int i = cards.Length - 1; i >= 0; i--)
                page.Controls.Add(cards[i]);
        }

        // ---- 控件工厂 ------------------------------------------------------
        static FlowLayoutPanel Flow()
        {
            return new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = Padding.Empty };
        }

        Button PrimaryButton(string text)
        {
            Button b = new Button
            {
                Text = text,
                FlatStyle = FlatStyle.Flat,
                BackColor = Theme.Accent,
                ForeColor = Theme.OnAccent,
                Font = Theme.UiBold,
                Cursor = Cursors.Hand,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(10, 4, 10, 4),
                Margin = new Padding(4, 2, 0, 2),
                TabStop = false
            };
            b.FlatAppearance.BorderSize = 0;
            return b;
        }

        Button SoftButton(string text)
        {
            Button b = new Button
            {
                Text = text,
                FlatStyle = FlatStyle.Flat,
                BackColor = Theme.Card,
                ForeColor = Theme.Text,
                Font = Theme.Ui,
                Cursor = Cursors.Hand,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(8, 3, 8, 3),
                Margin = new Padding(4, 2, 0, 2),
                TabStop = false
            };
            b.FlatAppearance.BorderColor = Theme.Line;
            b.FlatAppearance.BorderSize = 1;
            return b;
        }

        Button MiniButton(string text)
        {
            Button b = new Button
            {
                Text = text,
                FlatStyle = FlatStyle.Flat,
                BackColor = Theme.Field,
                ForeColor = Theme.Text,
                Font = Theme.UiSmall,
                Cursor = Cursors.Hand,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(6, 2, 6, 2),
                Margin = new Padding(3, 1, 0, 1),
                TabStop = false
            };
            b.FlatAppearance.BorderColor = Theme.Line;
            b.FlatAppearance.BorderSize = 1;
            return b;
        }

        TextBox MakeText()
        {
            // NoControl：不继承父容器的 IME 状态，始终使用系统输入法，中文可正常输入。
            TextBox t = new TextBox { BorderStyle = BorderStyle.FixedSingle, Font = Theme.UiMono, BackColor = Theme.Field, ImeMode = ImeMode.NoControl };
            t.GotFocus += delegate { UpdateKeyTestStatus(); };
            t.LostFocus += delegate { UpdateKeyTestStatus(); };
            return t;
        }

        sealed class SettingsPage : Panel
        {
            bool pendingLayout;
            int ContentHeight()
            {
                int height=Padding.Vertical;
                foreach(Control child in Controls)
                    if(child.Visible && child.Dock==DockStyle.Top) height+=child.Height;
                return height;
            }
            protected override void OnLayout(LayoutEventArgs e)
            {
                base.OnLayout(e);
                if(!Visible || !IsHandleCreated || pendingLayout || ContentHeight()==AutoScrollMinSize.Height) return;
                // A scrollbar can narrow a card enough to wrap its buttons.
                // Recalculate the scroll range after the child layouts settle.
                pendingLayout=true;
                BeginInvoke((Action)delegate {
                    pendingLayout=false;
                    if(IsDisposed || !Visible) return;
                    AutoScrollMinSize=new Size(0,ContentHeight());
                    PerformLayout();
                });
            }
            public void ScrollWheel(int delta)
            {
                base.OnMouseWheel(new HandledMouseEventArgs(MouseButtons.None,0,0,0,delta));
            }
        }

        // Route by pointer location, not the previously focused editor. WinForms
        // sometimes sends WM_MOUSEWHEEL to the embedded up/down edit control.
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr WindowFromPoint(Point point);
        bool RouteWheel(ref Message msg)
        {
            if(historyTab.Active || ActiveForm!=this) return false;
            var page=pages[activePage] as SettingsPage;
            if(page==null || !page.Visible) return false;
            Control target=Control.FromChildHandle(WindowFromPoint(Cursor.Position));
            if(target==null || (!page.Contains(target) && target!=page)) return false;
            return RoutePageWheel(page,target,(short)(msg.WParam.ToInt64()>>16));
        }

        static bool RoutePageWheel(SettingsPage page,Control target,int delta)
        {
            for(Control c=target;c!=null && c!=page;c=c.Parent) {
                var combo=c as ComboBox;
                if(combo!=null && combo.DroppedDown || c is ListBox && c.ContainsFocus) return false;
                var number=c as StepNumber;
                if(number!=null && number.ContainsFocus) {
                    number.Adjust(delta); return true;
                }
            }
            page.ScrollWheel(delta);
            return true;
        }

        sealed class StepNumber : NumericUpDown
        {
            int remainder;
            protected override void OnMouseWheel(MouseEventArgs e)
            {
                var handled=e as HandledMouseEventArgs;
                if(handled!=null) handled.Handled=true;
                if(ContainsFocus) Adjust(e.Delta);
                else for(Control p=Parent;p!=null;p=p.Parent) {
                    var page=p as SettingsPage;
                    if(page!=null) { page.ScrollWheel(e.Delta); break; }
                }
            }
            protected override void OnLeave(EventArgs e) { remainder=0; base.OnLeave(e); }
            internal void Adjust(int delta)
            {
                remainder+=delta;
                int step=remainder/SystemInformation.MouseWheelScrollDelta;
                remainder%=SystemInformation.MouseWheelScrollDelta;
                if(step!=0) Value=Math.Max(Minimum,Math.Min(Maximum,Value+step*Increment));
            }
        }

        NumericUpDown MakeNum(decimal min, decimal max, int decimals, bool trackConfig=true)
        {
            NumericUpDown n = new StepNumber
            {
                Minimum = min,
                Maximum = max,
                DecimalPlaces = decimals,
                Increment = decimals > 0 ? 0.1m : 1m,
                BorderStyle = BorderStyle.FixedSingle,
                Font = Theme.Ui,
                BackColor = Theme.Field
            };
            if(trackConfig) n.ValueChanged += delegate { if (!loading) { MarkDirty(); RefreshPreview(); } };
            n.GotFocus += delegate { UpdateKeyTestStatus(); };
            n.LostFocus += delegate { UpdateKeyTestStatus(); };
            return n;
        }

        CheckBox MakeCheck(string text)
        {
            return new CheckBox { Text = text, Font = Theme.Ui, ForeColor = Theme.Text, AutoSize = true, TabStop = false };
        }

        ComboBox MakeCombo(params object[] items)
        {
            ComboBox c = new FieldCombo { DropDownStyle = ComboBoxStyle.DropDownList, Font = Theme.Ui, TabStop = false };
            c.Items.AddRange(items);
            return c;
        }

        ColorField MakeColor()
        {
            ColorField c = new ColorField();
            c.ValueChanged += delegate { MarkDirty(); RefreshPreview(); };
            return c;
        }

    }
}
