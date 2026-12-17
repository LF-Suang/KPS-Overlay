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
            if(open && overlayZoomNum!=null) {
                syncingDesktop=true;
                try { overlayZoomNum.Value=(decimal)Math.Round(100*OverlayForm.ReadZoom(state));
                    desktopLocked=state.Bool("locked",false); }
                finally { syncingDesktop=false; }
            }
            if(windowActions[0]!=null) {
                windowActions[0].Text=open ? UiText.CloseOverlay : UiText.OpenOverlay;
                windowActions[1].Text=state.Bool("locked",false) ? UiText.Unlock : UiText.Lock;
                windowActions[2].Text=state.Bool("topMost",true) && open ? UiText.Unpin : UiText.AlwaysOnTop;
                windowActions[1].Enabled=windowActions[2].Enabled=open;
            }
            quickOverlay.Text = string.Format(UiText.OverlaySwitch, (open ? UiText.On : UiText.Off));
            desktopStatus.Text = open ? string.Format(UiText.OverlayStatus, (state.Bool("locked",false) ? UiText.Locked : UiText.Unlocked), (state.Bool("topMost",true) ? UiText.Pinned : UiText.Unpinned)) : UiText.OverlayOff;
            if (expectedOverlay == open) { Notify(open ? UiText.OverlayOpened : UiText.OverlayClosed); expectedOverlay=null; }
            else if (expectedOverlay.HasValue && --overlayRetries <= 0) { Notify(UiText.OverlayUnchanged); expectedOverlay=null; }
        }
        SectionCard BuildDesktopCard()
        {
            SectionCard card = new SectionCard(UiText.WindowControls);
            string statePath = OverlayForm.StatePath(path);
            desktopStatus = new Label { AutoSize=true, ForeColor=Theme.Text };
            card.AddWide(desktopStatus,0);
            FlowLayoutPanel actions = Flow(); actions.WrapContents=true;
            string[] labels = { UiText.OpenOverlay, UiText.Lock, UiText.AlwaysOnTop };
            int[] messages = { 0x10, 0x801E, 0x801F };
            for (int i = 0; i < labels.Length; i++)
            {
                int msg = messages[i];
                Button btn = SoftButton(labels[i]);
                windowActions[i]=btn;
                btn.Click += delegate {
                    IntPtr hwnd = Native.FindWindow(null, "KPSOverlayDesktop");
                    if (msg == 0x10) { ToggleOverlay(); return; }
                    statusTimer.Interval=350; fastProbes=8;
                    if (hwnd != IntPtr.Zero) Native.PostMessage(hwnd, msg, IntPtr.Zero, IntPtr.Zero);
                    else Notify(UiText.OpenOverlayFirst);
                };
                actions.Controls.Add(btn);
            }
            RefreshDesktopStatus();
            card.AddWide(actions, 0);
            overlayZoomNum = new StepNumber { Minimum = 50, Maximum = 250, Increment = 10,
                Value = (decimal)Math.Round(100 * OverlayForm.ReadZoom(OverlayForm.ReadState(statePath))) };
            overlayZoomNum.ValueChanged += delegate {
                if(syncingDesktop) return;
                SaveAndReloadDesktop(statePath,state=>state.Set("zoom",(double)overlayZoomNum.Value/100));
            };
            card.AddRow(UiText.OverlaySize, overlayZoomNum, "%");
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
                SaveAndReloadDesktop(file,delegate(JMap state){ options.Store(state); state.Set("view","classic"); });
            };
            var metrics = new SectionCard(UiText.StatItems);
            var font=MakeNum(12,26,0,false); font.Value=options.FontSize;
            font.ValueChanged += delegate { options.FontSize=(int)font.Value; save(); };
            var columns=MakeCombo(new string[]{UiText.AutoColumns,UiText.SingleRow,UiText.TwoColumns});
            columns.SelectedIndex=options.Columns;
            columns.SelectedIndexChanged += delegate { options.Columns=columns.SelectedIndex; save(); };
            metrics.AddPair(UiText.FontSize,font,UiText.Arrangement,columns);
            var list=new ListBox { Height=Theme.Dpi(140), IntegralHeight=false, BorderStyle=BorderStyle.FixedSingle,
                BackColor=Theme.Field, ForeColor=Theme.Text, Font=Theme.Ui };
            metrics.AddWide(list,0);
            var ops=Flow(); ops.WrapContents=true;
            var up=SoftButton(UiText.MoveUp); var down=SoftButton(UiText.MoveDown); var remove=SoftButton(UiText.Delete);
            var types=MakeCombo(); types.Width=Theme.Dpi(142);
            foreach(string type in ClassicOptions.Types) types.Items.Add(StatsLook.TypeTitle(type));
            types.SelectedIndex=0;
            var add=PrimaryButton(UiText.Add);
            ops.Controls.AddRange(new Control[]{up,down,remove,InputFrame.Wrap(types),add});
            metrics.AddWide(ops,6);
            var enabled=MakeCheck(UiText.ShowItem);
            var label=MakeText(); label.MaxLength=32;
            metrics.AddWide(enabled);
            metrics.AddRow(UiText.CustomLabel,label,UiText.Optional);
            Action showMetric=delegate {
                int index=list.SelectedIndex;
                var item=index<0 ? null : options.Items[index];
                binding=true;
                up.Enabled=index>0;
                down.Enabled=index>=0 && index+1<options.Items.Count;
                remove.Enabled=enabled.Enabled=label.Enabled=item!=null;
                enabled.Checked=item!=null && item.Bool("enabled",false);
                label.Text=item==null ? "" : item.Str("label","");
                binding=false;
            };
            list.SelectedIndexChanged+=delegate { if(!binding) showMetric(); };
            Action<int> bind=delegate(int index) {
                binding=true;
                list.Items.Clear();
                foreach(var item in options.Items) list.Items.Add(RowCaption(item));
                list.SelectedIndex=Math.Min(index,list.Items.Count-1);
                font.Value=options.FontSize; columns.SelectedIndex=options.Columns;
                showMetric();
            };
            Action editMetric=delegate {
                int index=list.SelectedIndex;
                if(binding || index<0) return;
                var item=options.Items[index];
                item.Set("enabled",enabled.Checked); item.Set("label",label.Text);
                binding=true;
                list.Items[index]=RowCaption(item);
                binding=false;
                save();
            };
            enabled.CheckedChanged+=delegate { editMetric(); };
            label.TextChanged+=delegate { editMetric(); };
            Action<int> moveMetric=delegate(int step) {
                int index=list.SelectedIndex, dest=index+step;
                if(index<0 || dest<0 || dest>=options.Items.Count) return;
                var item=options.Items[index]; options.Items.RemoveAt(index); options.Items.Insert(dest,item);
                bind(dest); save();
            };
            up.Click+=delegate { moveMetric(-1); };
            down.Click+=delegate { moveMetric(1); };
            remove.Click+=delegate {
                int index=list.SelectedIndex;
                if(index<0) return;
                options.Items.RemoveAt(index); bind(index); save();
            };
            add.Click+=delegate {
                int index=types.SelectedIndex;
                if(index<0) return;
                options.Add(index,ClassicOptions.Labels[index],true); bind(options.Items.Count-1); save();
            };
            bind(0); var reset=SoftButton(UiText.ResetArrangement);
            reset.Click+=delegate { var defaults=ClassicOptions.Read(new JMap()); options.Items.Clear(); options.Items.AddRange(defaults.Items);
                options.FontSize=defaults.FontSize; options.Columns=defaults.Columns; bind(0); save(); };
            metrics.AddWide(reset,3);
            var graph=new SectionCard(UiText.GraphAndKeys);
            var seconds=MakeNum(15,600,0,false); seconds.Value=options.Seconds;
            seconds.ValueChanged+=delegate { options.Seconds=(int)seconds.Value; save(); };
            var height=MakeNum(50,140,0,false); height.Value=options.Height;
            height.ValueChanged+=delegate { options.Height=(int)height.Value; save(); };
            graph.AddPair(UiText.GraphDuration,seconds,UiText.GraphPixelHeight,height);
            var shortcuts=Flow(); shortcuts.WrapContents=true;
            foreach(int time in new int[]{30,60,120,300,600}) { int t=time; var b=MiniButton(t<60?UiText.ThirtySeconds:string.Format(UiText.Minutes, (t/60)));
                b.Click+=delegate { seconds.Value=t; }; shortcuts.Controls.Add(b); }
            graph.AddWide(shortcuts,2);
            var keysCard=new SectionCard(UiText.DesktopKeysSettings);
            var counts=new CheckBox { AutoSize=true,Text=UiText.ShowBoxCounts,Checked=options.Counts };
            counts.CheckedChanged+=delegate { options.Counts=counts.Checked; save(); }; keysCard.AddWide(counts,2);
            var barsCard=new SectionCard(UiText.DesktopBarsSettings);
            var bars=MakeNum(60,360,0,false); bars.Value=options.BarHeight;
            bars.ValueChanged+=delegate { options.BarHeight=(int)bars.Value; save(); }; barsCard.AddRow(UiText.TrailHeight,bars,UiText.Pixels);
            var modules=new SectionCard(UiText.OverlayLayout);
            var boxes=new CheckBox[4];
            string[] titles={UiText.TrailsModule,UiText.KeyBoxes,UiText.KpsStatsModule,UiText.KpsGraph};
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
                    var move=MiniButton(step<0?UiText.MoveUp:UiText.MoveDown); move.Enabled=dest>=0 && dest<4;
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
            var alpha=MakeNum(15,100,0,false); alpha.Value=options.Opacity;
            alpha.ValueChanged+=delegate { options.Opacity=(int)alpha.Value; save(); };
            modules.AddPair(UiText.ModuleGap,gap,UiText.Opacity,alpha);
            var skin=DesktopAppearance(options,save);
            barsCard.AllowFolding(false);
            keysCard.AllowFolding(false);
            metrics.AllowFolding(false);
            graph.AllowFolding(false);
            skin.AllowFolding(false);
            visibility=delegate {
                barsCard.SetFolded(!options.Bars);
                keysCard.SetFolded(!options.KeyBoxes);
                metrics.SetFolded(!options.Metrics);
                graph.SetFolded(!options.Graph);
            };
            visibility();
            AddCards(page,modules,barsCard,keysCard,metrics,graph,skin,BuildDesktopCard());
            reloadDesktop=delegate(JMap state) {
                syncingDesktop=true;
                try {
                    options=desktopOptions=ClassicOptions.Read(state);
                    overlayZoomNum.Value=(decimal)Math.Round(100*OverlayForm.ReadZoom(state));
                    flags=new[]{options.Bars,options.KeyBoxes,options.Metrics,options.Graph};
                    bind(Math.Max(0,list.SelectedIndex)); bindModules();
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
            catch (Exception ex) { Notify(string.Format(UiText.OverlaySaveError, ex.Message)); return false; }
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
            var title=new Label { Text=UiText.OverlayPreview, AutoSize=true };
            var summary=new Label { AutoSize=true }; desktopDemoBox=new CheckBox { AutoSize=true, Text=UiText.Simulate, Checked=false };
            header.Controls.Add(title); header.SetFlowBreak(title,true); header.Controls.Add(summary); header.Controls.Add(desktopDemoBox); host.Controls.Add(header,0,0);
            desktopCanvas=new BufferedCanvas { Dock=DockStyle.Fill,Margin=Padding.Empty }; host.Controls.Add(desktopCanvas,0,1);
            var pan=new ViewportPan(desktopCanvas); float viewportZoom=1;
            var reset=MiniButton(UiText.FitWindow); header.Controls.Add(reset);
            reset.Click+=delegate { viewportZoom=1; pan.Offset=Point.Empty; desktopCanvas.Invalidate(); };
            desktopCanvas.MouseWheel+=delegate(object s,MouseEventArgs e) {
                viewportZoom=(float)ClampD(viewportZoom*Math.Pow(1.12,e.Delta/120.0),0.25,4); desktopCanvas.Invalidate();
            };
            desktopDemoBox.CheckedChanged+=delegate { CreateDesktopFeed(); };
            desktopTimer.Tick+=delegate { desktopCanvas.Invalidate(); };
            desktopCanvas.Paint+=delegate(object sender,PaintEventArgs e) {
                if(desktopOptions==null || overlayZoomNum==null) return;
                if(desktopFeed==null) CreateDesktopFeed();
                desktopFeed.Tick();
                int zoom=(int)overlayZoomNum.Value;
                Size size=desktopRenderer.Measure(desktopOptions,"classic",zoom/100f);
                summary.Text=string.Format(UiText.PreviewSummary, size.Width, size.Height, zoom, desktopOptions.Opacity);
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
