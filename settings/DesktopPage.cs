using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace KPSOverlaySettings
{
    partial class MainForm
    {
        ClassicOptions desktopOptions;
        readonly System.Windows.Forms.Timer desktopTimer=new System.Windows.Forms.Timer { Interval=40 };
        OverlayFeed desktopFeed;
        CheckBox desktopDemoBox;
        OverlayRenderer desktopRenderer;
        Panel desktopCanvas;
        bool desktopLocked, syncingDesktop;
        Bitmap desktopImage;


        NumericUpDown overlayZoomNum;
        ComboBox overlayViewBox;
        bool? expectedOverlay;
        int overlayRetries;
        void ToggleOverlay()
        {
            var hwnd=Native.FindWindow(null,"KPSOverlayDesktop"); expectedOverlay=hwnd==IntPtr.Zero;
            overlayRetries=fastProbes=8; statusTimer.Interval=350;
            if(hwnd!=IntPtr.Zero) Native.PostMessage(hwnd,0x10,IntPtr.Zero,IntPtr.Zero);
            else System.Diagnostics.Process.Start(Application.ExecutablePath,"--overlay \""+Path.GetFullPath(path)+"\"");
        }
        readonly Button[] windowActions=new Button[3];
        void RefreshDesktopStatus()
        {
            bool open = Native.FindWindow(null,"KPSOverlayDesktop") != IntPtr.Zero;
            JMap state = open ? OverlayForm.ReadState(OverlayForm.StatePath(path)) : new JMap();
            if(open && overlayViewBox!=null && overlayZoomNum!=null) {
                syncingDesktop=true;
                try { overlayViewBox.SelectedIndex=OverlayForm.ReadView(state); overlayZoomNum.Value=(decimal)Math.Round(100*OverlayForm.ReadZoom(state));
                    desktopLocked=state.Bool("locked",false); }
                finally { syncingDesktop=false; }
            }
            if(windowActions[0]!=null) {
                windowActions[0].Text=open ? "关闭悬浮窗" : "打开悬浮窗";
                windowActions[1].Text=state.Bool("locked",false) ? "解锁位置" : "锁定位置";
                windowActions[2].Text=state.Bool("topMost",true) && open ? "取消置顶" : "始终置顶";
                windowActions[1].Enabled=windowActions[2].Enabled=open;
            }
            quickOverlay.Text = "悬浮窗：" + (open ? "开" : "关");
            desktopStatus.Text = open ? "当前状态：已开启（" + (state.Bool("locked",false) ? "已锁定" : "未锁定")
                + " · " + (state.Bool("topMost",true) ? "置顶" : "未置顶") + "）" : "当前状态：未开启";
            if (expectedOverlay == open) { Notify(open ? "已打开桌面悬浮窗" : "已关闭桌面悬浮窗"); expectedOverlay=null; }
            else if (expectedOverlay.HasValue && --overlayRetries <= 0) { Notify("悬浮窗状态未改变，请重试"); expectedOverlay=null; }
        }
        SectionCard BuildDesktopCard()
        {
            SectionCard card = new SectionCard("窗口控制与大小", "用滚轮缩放。锁定后，点击会传给下方的窗口。");
            string statePath = OverlayForm.StatePath(path);
            desktopStatus = new Label { AutoSize=true, ForeColor=Theme.Text };
            card.AddWide(desktopStatus,0);
            FlowLayoutPanel actions = Flow(); actions.WrapContents=true;
            string[] labels = { "打开悬浮窗", "锁定位置", "始终置顶", "移到屏幕中央" };
            int[] messages = { 0x10, 0x801E, 0x801F, 0x8020 };
            for (int i = 0; i < labels.Length; i++)
            {
                int msg = messages[i];
                Button btn = SoftButton(labels[i]);
                if(i<windowActions.Length) windowActions[i]=btn;
                btn.Click += delegate {
                    IntPtr hwnd = Native.FindWindow(null, "KPSOverlayDesktop");
                    if (msg == 0x10) { ToggleOverlay(); return; }
                    statusTimer.Interval=350; fastProbes=8;
                    if (hwnd != IntPtr.Zero) Native.PostMessage(hwnd, msg, IntPtr.Zero, IntPtr.Zero);
                    else if (msg == 0x8020)
                    {
                        if (SaveDesktopState(statePath, state => { state.Remove("x"); state.Remove("y"); })) Notify("悬浮窗未打开，已恢复默认位置");
                    }
                    else Notify("请先打开桌面悬浮窗");
                };
                actions.Controls.Add(btn);
            }
            RefreshDesktopStatus();
            card.AddWide(actions, 0);
            overlayViewBox = MakeCombo(OverlayForm.ViewLabels);
            overlayViewBox.SelectedIndex = OverlayForm.ReadView(OverlayForm.ReadState(statePath));
            overlayViewBox.SelectedIndexChanged += delegate {
                if(syncingDesktop) return;
                SaveAndReloadDesktop(statePath,state=>state.Set("view",OverlayForm.Views[overlayViewBox.SelectedIndex]));
            };
            card.AddRow("显示内容", overlayViewBox, "");
            overlayZoomNum = new StepNumber { Minimum = 50, Maximum = 250, Increment = 10,
                Value = (decimal)Math.Round(100 * OverlayForm.ReadZoom(OverlayForm.ReadState(statePath))) };
            overlayZoomNum.ValueChanged += delegate {
                if(syncingDesktop) return;
                SaveAndReloadDesktop(statePath,state=>state.Set("zoom",(double)overlayZoomNum.Value/100));
            };
            card.AddRow("悬浮窗大小", overlayZoomNum, "%");
            FlowLayoutPanel presets = Flow(); presets.WrapContents=true;
            foreach (int value in new int[] { 75, 100, 125, 150, 200 })
            {
                int pct = value;
                Button btn = SoftButton(pct + "%");
                btn.Click += delegate { if (overlayZoomNum.Value == pct) { IntPtr h = Native.FindWindow(null, "KPSOverlayDesktop"); if (h != IntPtr.Zero) Native.PostMessage(h, 0x8021, (IntPtr)pct, IntPtr.Zero); } else overlayZoomNum.Value = pct; };
                presets.Controls.Add(btn);
            }
            card.AddWide(presets, 4);
            return card;
        }
        void BuildPageOverlay(Panel page)
        {
            string file = OverlayForm.StatePath(path);
            var initial=OverlayForm.ReadState(file); desktopLocked=initial.Bool("locked",false);
            ClassicOptions options = desktopOptions = ClassicOptions.Read(initial);
            bool binding = false;
            Action save = delegate {
                if(binding) return;
                syncingDesktop=true;
                try { overlayViewBox.SelectedIndex=0; } finally { syncingDesktop=false; }
                SaveAndReloadDesktop(file,delegate(JMap state){ options.Store(state); state.Set("view","classic"); });
            };
            var metrics = new SectionCard("统计项目");
            var font=MakeNum(12,26,0,false); font.Value=options.FontSize;
            font.ValueChanged += delegate { options.FontSize=(int)font.Value; save(); };
            metrics.AddRow("字号",font,"px");
            var columns=MakeCombo(new string[]{"自动（4 项起分两列）","单行横向","两列网格"});
            columns.SelectedIndex=options.Columns;
            columns.SelectedIndexChanged += delegate { options.Columns=columns.SelectedIndex; save(); };
            metrics.AddRow("排版方式",columns,"");
            string[] names={"实时 KPS","本局最高 KPS","平均 KPS","累计按键次数","本局按键次数","当前模式"};
            var checks=new CheckBox[names.Length]; var labels=new TextBox[names.Length];
            Action bind=delegate {
                binding=true;
                for(int i=0;i<names.Length;i++) {
                    var item=options.Items[i]; checks[i].Text=names[Array.IndexOf(ClassicOptions.Types,item.Str("type",""))];
                    checks[i].Checked=item.Bool("enabled",false); labels[i].Text=item.Str("label","");
                }
                font.Value=options.FontSize; columns.SelectedIndex=options.Columns;
                binding=false;
            };
            for(int i=0;i<names.Length;i++) {
                int row=i; var line=Flow(); line.WrapContents=true;
                var enabled=checks[i]=new CheckBox { Width=Theme.Dpi(108),ForeColor=Theme.Text };
                var label=labels[i]=MakeText(); label.Width=Theme.Dpi(110); label.MaxLength=32;
                enabled.CheckedChanged+=delegate { if(!binding) { options.Items[row].Set("enabled",enabled.Checked); save(); } };
                label.TextChanged+=delegate { if(!binding) { options.Items[row].Set("label",label.Text); save(); } };
                line.Controls.Add(enabled); line.Controls.Add(label);
                for(int step=-1;step<=1;step+=2) {
                    int dest=row+step; var btn=MiniButton(step<0?"↑":"↓"); btn.Enabled=dest>=0 && dest<names.Length;
                    btn.Click+=delegate { var item=options.Items[row]; options.Items.RemoveAt(row); options.Items.Insert(dest,item); bind(); save(); };
                    line.Controls.Add(btn);
                }
                metrics.AddWide(line,2);
            }
            bind(); var reset=SoftButton("恢复默认排版");
            reset.Click+=delegate { var defaults=ClassicOptions.Read(new JMap()); options.Items.Clear(); options.Items.AddRange(defaults.Items);
                options.FontSize=defaults.FontSize; options.Columns=defaults.Columns; bind(); save(); };
            metrics.AddWide(reset,3);
            var graph=new SectionCard("曲线与按键框");
            var seconds=MakeNum(15,600,0,false); seconds.Value=options.Seconds;
            seconds.ValueChanged+=delegate { options.Seconds=(int)seconds.Value; save(); };
            graph.AddRow("曲线显示时间",seconds,"秒"); var shortcuts=Flow(); shortcuts.WrapContents=true;
            foreach(int time in new int[]{30,60,120,300,600}) { int t=time; var b=MiniButton(t<60?"30秒":(t/60)+"分钟");
                b.Click+=delegate { seconds.Value=t; }; shortcuts.Controls.Add(b); }
            graph.AddWide(shortcuts,2);
            var height=MakeNum(50,140,0,false); height.Value=options.Height;
            height.ValueChanged+=delegate { options.Height=(int)height.Value; save(); }; graph.AddRow("曲线图高度",height,"px");
            var counts=new CheckBox { AutoSize=true,Text="在按键框内显示每个键的按下次数",Checked=options.Counts };
            counts.CheckedChanged+=delegate { options.Counts=counts.Checked; save(); }; graph.AddWide(counts,2);
            var modules=new SectionCard("悬浮窗布局", "勾选要显示的内容，用上下箭头调整顺序。");
            var presets=Flow(); presets.WrapContents=true; modules.AddWide(presets,2);
            var boxes=new CheckBox[4];
            string[] titles={"按键轨迹","按键框","KPS 统计","KPS 曲线"};
            bool[] flags={options.Bars,options.KeyBoxes,options.Metrics,options.Graph};
            Action visibility=null;
            Action apply=delegate {
                for(int i=0;i<4;i++) flags[Array.IndexOf(ClassicOptions.Modules,options.Order[i])]=boxes[i].Checked;
                options.Bars=flags[0]; options.KeyBoxes=flags[1]; options.Metrics=flags[2]; options.Graph=flags[3];
                visibility(); save();
            };
            Action bindModules=delegate {
                binding=true;
                for(int i=0;i<4;i++) {
                    int id=Array.IndexOf(ClassicOptions.Modules,options.Order[i]);
                    boxes[i].Text=titles[id]; boxes[i].Checked=flags[id];
                }
                binding=false;
            };
            for(int i=0;i<4;i++) {
                int row=i;
                var line=Flow(); line.WrapContents=true;
                var box=boxes[i]=MakeCheck("");
                box.AutoSize=false; box.Width=Theme.Dpi(128); box.Height=Theme.Dpi(28);
                box.CheckedChanged+=delegate { if(!binding) apply(); };
                line.Controls.Add(box);
                foreach(int step in new[]{-1,1}) {
                    int dest=row+step;
                    var move=MiniButton(step<0?"↑ 上移":"↓ 下移"); move.Enabled=dest>=0 && dest<4;
                    move.Click+=delegate {
                        string module=options.Order[row]; options.Order.RemoveAt(row); options.Order.Insert(dest,module);
                        bindModules(); save();
                    };
                    line.Controls.Add(move);
                }
                modules.AddWide(line,1);
            }
            bindModules();
            var gap=MakeNum(0,120,0,false); gap.Value=options.ModuleGap;
            gap.ValueChanged+=delegate { options.ModuleGap=(int)gap.Value; save(); };
            modules.AddRow("模块间距",gap,"px");
            string[] namesPreset={"经典 KPS","按键轨迹","全部显示","仅统计"}; int[] masks={14,3,15,4};
            for(int i=0;i<4;i++) {
                int mask=masks[i]; var b=SoftButton(namesPreset[i]); presets.Controls.Add(b);
                b.Click+=delegate {
                    options.Order.Clear(); options.Order.AddRange(ClassicOptions.Modules);
                    for(int j=0;j<4;j++) flags[j]=(mask&(1<<j))!=0;
                    bindModules(); apply();
                };
            }
            var bars=MakeNum(60,360,0,false); bars.Value=options.BarHeight;
            bars.ValueChanged+=delegate { options.BarHeight=(int)bars.Value; save(); }; modules.AddRow("按键轨迹高度",bars,"px");
            var alpha=MakeNum(15,100,0,false); alpha.Value=options.Opacity;
            alpha.ValueChanged+=delegate { options.Opacity=(int)alpha.Value; save(); }; modules.AddRow("整体不透明度",alpha,"%");
            var skin=DesktopAppearance(options,save);
            visibility=delegate { metrics.Visible=options.Metrics; graph.Visible=options.KeyBoxes || options.Graph;
                counts.Visible=options.KeyBoxes; RowVisible(seconds,options.Graph); shortcuts.Visible=options.Graph;
                RowVisible(height,options.Graph); RowVisible(bars,options.Bars); };
            visibility();
            metrics.AllowFolding(true); graph.AllowFolding(true);
            skin.AllowFolding(false);
            AddCards(page,modules,skin,BuildDesktopCard(),metrics,graph);
            reloadDesktop=delegate(JMap state) {
                syncingDesktop=true;
                try {
                    options=desktopOptions=ClassicOptions.Read(state);
                    overlayViewBox.SelectedIndex=OverlayForm.ReadView(state);
                    overlayZoomNum.Value=(decimal)Math.Round(100*OverlayForm.ReadZoom(state));
                    flags=new[]{options.Bars,options.KeyBoxes,options.Metrics,options.Graph};
                    bind(); bindModules();
                    binding=true;
                    seconds.Value=options.Seconds; height.Value=options.Height; counts.Checked=options.Counts;
                    gap.Value=options.ModuleGap; bars.Value=options.BarHeight; alpha.Value=options.Opacity;
                    reloadSkin(options); visibility();
                } finally { binding=false; syncingDesktop=false; }
            };
        }
        Action<JMap> reloadDesktop;
        void SaveAndReloadDesktop(string file,Action<JMap> change) {
            // Read and diff inside the overlay mutex. Only undo fields this edit touched.
            var previous=new JMap();
            var added=new System.Collections.Generic.List<string>();
            if(!SaveDesktopState(file,delegate(JMap state) {
                var before=state.Clone();
                change(state);
                foreach(string key in before.Order)
                    if(!state.Has(key) || JsonOut.ToText(before.Get(key))!=JsonOut.ToText(state.Get(key)))
                        previous.Set(key,before.Get(key));
                foreach(string key in state.Order) if(!before.Has(key)) added.Add(key);
            })) { reloadDesktop(OverlayForm.ReadState(file)); return; }
            if(previous.Count!=0 || added.Count!=0) {
                if(groupOpen) { groupBaseline=store.Serialize(); groupOpen=false; }
                PushUndo(new UndoEntry { Desktop=delegate(JMap state) {
                    foreach(string key in added) state.Remove(key);
                    foreach(string key in previous.Order) state.Set(key,previous.Get(key));
                } });
                UpdateDirty();
            }
            RefreshDesktopOutput();
        }
        void RefreshDesktopOutput() {
            if(desktopRenderer!=null) desktopRenderer.Invalidate();
            if(desktopCanvas!=null) desktopCanvas.Invalidate();
            if(!interactive) return;
            IntPtr hwnd=Native.FindWindow(null,"KPSOverlayDesktop");
            if(hwnd!=IntPtr.Zero) Native.PostMessage(hwnd,OverlayForm.ReloadMessage,IntPtr.Zero,IntPtr.Zero);
        }
        bool SaveDesktopState(string statePath, Action<JMap> change)
        {
            try { OverlayForm.UpdateState(statePath, change); return true; }
            catch (Exception ex) { Notify("无法保存悬浮窗设置：" + ex.Message); return false; }
        }

        // ---- 右侧：全高可缩放交互预览区 ------------------------------------
        void SyncDesktopPreview()
        {
            if (desktopFeed == null) return;
            desktopFeed.SetPreviewLook(currentMode, BuildModeLook(currentMode), BuildStatsLook());
            desktopCanvas.Invalidate();
        }

        void CreateDesktopFeed()
        {
            if (desktopRenderer!=null) desktopRenderer.Dispose();
            if (desktopFeed != null) desktopFeed.Dispose();
            desktopFeed = new OverlayFeed(path, desktopDemoBox.Checked, currentMode);
            desktopRenderer = new OverlayRenderer(desktopFeed);
            SyncDesktopPreview();
        }

        void BuildDesktopPreview(Panel frame)
        {
            var host=overlayPreviewHost=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=1,RowCount=2 };
            host.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            host.RowStyles.Add(new RowStyle(SizeType.AutoSize)); host.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            frame.Controls.Add(host);
            var header=Flow(); header.WrapContents=true; header.Dock=DockStyle.Fill; header.Padding=new Padding(8);
            var title=new Label { Text="桌面悬浮窗预览", AutoSize=true };
            var summary=new Label { AutoSize=true }; desktopDemoBox=new CheckBox { AutoSize=true, Text="模拟按键", Checked=false };
            header.Controls.Add(title); header.SetFlowBreak(title,true); header.Controls.Add(summary); header.Controls.Add(desktopDemoBox); host.Controls.Add(header,0,0);
            desktopCanvas=new BufferedCanvas { Dock=DockStyle.Fill,Margin=Padding.Empty }; host.Controls.Add(desktopCanvas,0,1);
            var pan=new ViewportPan(desktopCanvas); float viewportZoom=1;
            var reset=MiniButton("适应窗口"); header.Controls.Add(reset);
            reset.Click+=delegate { viewportZoom=1; pan.Offset=Point.Empty; desktopCanvas.Invalidate(); };
            desktopCanvas.MouseWheel+=delegate(object s,MouseEventArgs e) {
                viewportZoom=(float)ClampD(viewportZoom*Math.Pow(1.12,e.Delta/120.0),0.25,4); desktopCanvas.Invalidate();
            };
            desktopDemoBox.CheckedChanged+=delegate { CreateDesktopFeed(); };
            desktopTimer.Tick+=delegate { desktopCanvas.Invalidate(); };
            desktopCanvas.Paint+=delegate(object sender,PaintEventArgs e) {
                if(desktopOptions==null || overlayViewBox==null || overlayZoomNum==null) return;
                if(desktopFeed==null) CreateDesktopFeed();
                desktopFeed.Tick();
                int zoom=(int)overlayZoomNum.Value;
                Size size=desktopRenderer.Measure(desktopOptions,OverlayForm.Views[overlayViewBox.SelectedIndex],zoom/100f);
                summary.Text=size.Width+"×"+size.Height+" · 缩放 "+zoom+"% · 不透明度 "+desktopOptions.Opacity+"%";
                var g=e.Graphics; g.Clear(Color.FromArgb(37,42,52));
                using(var tile=new SolidBrush(Color.FromArgb(48,54,65)))
                    for(int y=0;y<desktopCanvas.Height;y+=24) for(int x=(y/24%2)*24;x<desktopCanvas.Width;x+=48) g.FillRectangle(tile,x,y,24,24);
                float fit=Math.Min(1f,Math.Min((desktopCanvas.Width-12f)/size.Width,(desktopCanvas.Height-12f)/size.Height)); if(fit<=0) return;
                int w=Math.Max(1,(int)(size.Width*fit)), h=Math.Max(1,(int)(size.Height*fit));
                if(desktopImage==null || desktopImage.Width!=w || desktopImage.Height!=h) {
                    if(desktopImage!=null) desktopImage.Dispose(); desktopImage=new Bitmap(w,h); }
                using(var layer=Graphics.FromImage(desktopImage)) { layer.Clear(Color.Transparent); desktopRenderer.Draw(layer,desktopImage.Size,desktopLocked); }
                using(var attr=new System.Drawing.Imaging.ImageAttributes()) {
                    var matrix=new System.Drawing.Imaging.ColorMatrix(); matrix.Matrix33=desktopOptions.Alpha/255f; attr.SetColorMatrix(matrix);
                    int dw=Math.Max(1,(int)(w*viewportZoom)), dh=Math.Max(1,(int)(h*viewportZoom));
                    g.DrawImage(desktopImage,new Rectangle((desktopCanvas.Width-dw)/2+pan.Offset.X,(desktopCanvas.Height-dh)/2+pan.Offset.Y,dw,dh),0,0,w,h,GraphicsUnit.Pixel,attr);
                }
            };
        }
    }
}
