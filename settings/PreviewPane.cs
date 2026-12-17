using System;
using System.Drawing;
using System.Windows.Forms;

namespace KPSOverlaySettings
{
    partial class MainForm
    {
        PreviewPanel preview;
        Form popup;
        RadioButton realRadio, demoRadio;
        Button testReset;

        void BuildPreviewPane(Control host)
        {
            Panel frame = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Card,
                Padding = new Padding(1)
            };
            frame.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Theme.Line)) e.Graphics.DrawRectangle(p, 0, 0, frame.Width - 1, frame.Height - 1);
            };
            host.Controls.Add(frame);

            TableLayoutPanel grid = previewHost = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                BackColor = Theme.Card
            };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            frame.Controls.Add(grid);
            BuildDesktopPreview(frame);


            // 预览顶部工具条
            FlowLayoutPanel tool = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = true,
                Padding = new Padding(10, 8, 10, 6),
                BackColor = Theme.Card
            };
            realRadio = new RadioButton { Text = UiText.LivePreview, AutoSize = true, Checked = true, Margin = new Padding(0, 5, 8, 0), TabStop = false };
            demoRadio = new RadioButton { Text = UiText.AutoDemo, AutoSize = true, Margin = new Padding(0, 5, 10, 0), TabStop = false };
            realRadio.CheckedChanged += delegate { if (realRadio.Checked) { preview.ToggleLoop(false); FocusPreview(); } };
            demoRadio.CheckedChanged += delegate { if (demoRadio.Checked) { preview.ToggleLoop(true); UpdateKeyTestStatus(); } };

            Button resetCountBtn = testReset = MiniButton(UiText.ResetTest);
            resetCountBtn.Click += delegate { preview.ResetTestCounts(); FocusPreview(); };

            Button fitBtn = MiniButton(UiText.FitWindow);
            Button z100Btn = MiniButton(UiText.ZoomReset);
            Button zMinus = MiniButton(UiText.ZoomOut);
            Button zPlus = MiniButton(UiText.ZoomIn);
            Button popBtn = MiniButton(UiText.PopOut);
            fitBtn.Click += delegate { preview.ResetViewport(); FocusPreview(); };
            z100Btn.Click += delegate { preview.ManualZoom = 1f; FocusPreview(); };
            zMinus.Click += delegate { preview.StepZoom(-0.15f); FocusPreview(); };
            zPlus.Click += delegate { preview.StepZoom(0.15f); FocusPreview(); };
            popBtn.Click += delegate { OpenPreviewPopup(); };

            tool.Controls.AddRange(new Control[] { realRadio, demoRadio, resetCountBtn, fitBtn, z100Btn, zMinus, zPlus, popBtn });
            tool.SetFlowBreak(resetCountBtn,true);
            resetCountBtn.VisibleChanged+=delegate { tool.SetFlowBreak(demoRadio,!resetCountBtn.Visible); };
            grid.Controls.Add(tool, 0, 0);

            preview = new PreviewPanel { Dock = DockStyle.Fill, Margin = Padding.Empty };

            preview.MoveSource=DragOffset;
            preview.DataSourceChanged+=delegate {
                resetCountBtn.Visible=activePage!=3 && !preview.UsingLive;
                UpdateKeyTestStatus();
            };
            preview.Connect(path);
            preview.DimensionsChanged += delegate { UpdatePreviewCaption(); };
            preview.GotFocus += delegate { UpdateKeyTestStatus(); };
            grid.Controls.Add(preview, 0, 1);

            Panel bottom = new Panel { Dock = DockStyle.Fill, Height = Theme.Dpi(46), BackColor = Theme.Card, Padding = new Padding(10, 4, 10, 4) };
            keyTestPill = new Label
            {
                Dock = DockStyle.Top,
                Height = Theme.Dpi(19),
                Font = Theme.UiSmall,
                ForeColor = Theme.Ok,
                Text = UiText.TestHint
            };
            previewCaption = new Label
            {
                Dock = DockStyle.Bottom,
                Height = Theme.Dpi(18),
                Font = Theme.UiSmall,
                ForeColor = Theme.Muted,
                AutoEllipsis = true
            };
            bottom.Controls.Add(keyTestPill);
            bottom.Controls.Add(previewCaption);
            grid.Controls.Add(bottom, 0, 2);
        }

        // ---- 预览与弹窗 ----------------------------------------------------
        ModeLook BuildModeLook(string name)
        {
            if (name == null) return new ModeLook();
            return ModeLook.From(GameRoutes.WithKeys(store.Root,name,editingGame,ModeObj(name)));
        }

        StatsLook BuildStatsLook() { return StatsLook.From(ConfigStore.Stats(store.Root)); }

        void RefreshPreview(bool fast = false, bool flush = true)
        {
            if (loading || preview == null) return;
            if (flush) { FlushMode(); FlushStats(); }
            StatsLook sl = BuildStatsLook();
            ModeLook ml=BuildModeLook(currentMode);
            if(currentMode!=null) ObsScene.Apply(store.Root,ModeObj(currentMode),ml,sl);
            preview.SetLook(currentMode ?? "-", ml, sl);
            SyncDesktopPreview();
            UpdateSizeHint(ml,sl);
            if (!fast || !dirty) UpdateDirty();
            UpdatePreviewCaption();
        }

        void UpdatePreviewCaption()
        {
            if (previewCaption == null || preview == null) return;
            int cw, ch;
            previewCaption.Text = preview.LayoutInfo(preview.Width, preview.Height, out cw, out ch);
        }

        void DragOffset(PreviewPart part, int x, int y)
        {
            if (loading) return;
            loading = true;
            try
            {
                if (part == PreviewPart.Keys) { xNum.Value = ClampNum(xNum, x); yNum.Value = ClampNum(yNum, y); }
                else
                {
                    stXNum.Value = Math.Min(stXNum.Maximum, Math.Max(stXNum.Minimum, x));
                    stYNum.Value = Math.Min(stYNum.Maximum, Math.Max(stYNum.Minimum, y));
                }
            }
            finally { loading = false; }
            SaveCoordinates();
        }

        void AlignStatsCenter()
        {
            if (loading || preview == null) return;
            RefreshPreview(true);
            var l=preview.Geometry;
            DragOffset(PreviewPart.Stats, (int)Math.Round((l.CanvasSize.Width-l.Stats.Width)/2), (int)stYNum.Value);
        }

        void OpenPreviewPopup()
        {
            if (popup != null) { popup.Activate(); return; }
            Form f = popup = new Form
            {
                Text = UiText.PreviewTitle,
                Icon = appIcon,
                StartPosition = FormStartPosition.CenterParent,
                KeyPreview = true,
                BackColor = Color.FromArgb(30, 35, 52)
            };
            Size size = preview.CanvasSize;
            Rectangle work = Screen.FromControl(this).WorkingArea;
            f.ClientSize = new Size(Math.Min(Math.Max(640, size.Width + 60), work.Width - 80),
                Math.Min(Math.Max(480, size.Height + 60), work.Height - 80));
            preview.ResetViewport();
            f.Controls.Add(preview);
            preview.Dock = DockStyle.Fill;
            f.FormClosing += delegate
            {
                popup = null;
                previewHost.Controls.Add(preview, 0, 1);
                preview.Dock = DockStyle.Fill;
                FocusPreview();
            };
            f.Show(this);
            preview.Focus();
        }
    }
}
