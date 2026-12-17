using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace KPSOverlaySettings
{
    sealed class ClassicOptions
    {
        internal static readonly string[] Types = { "kps", "peak", "avg", "total", "session", "mode", "elapsed", "hold", "lastHold", "text" };
        internal static readonly string[] Labels = { UiText.ShortKps, UiText.ShortMax, UiText.ShortAvg, UiText.ShortTotal, UiText.Session, UiText.Mode,
            UiText.ShortTime, UiText.ShortHold, UiText.ShortTap, UiText.TextDefault };
        internal int Seconds, Height, FontSize, Columns;
        internal bool Graph, Counts, Bars, KeyBoxes, Metrics;
        internal int BarHeight, Opacity, BgOpacity, ModuleGap;
        internal static readonly Color DefaultSurface=Color.FromArgb(14,18,30);
        internal int Backdrop;
        internal string Picture;
        internal bool OuterBorder;
        internal Color Surface;
        internal readonly ModuleStyle[] Styles=new ModuleStyle[4];
        internal static readonly string[] Modules={"bars","keys","metrics","graph"};
        internal readonly System.Collections.Generic.List<string> Order=new System.Collections.Generic.List<string>();
        internal byte Alpha { get { return (byte)Math.Round(Opacity * 2.55); } }
        internal readonly System.Collections.Generic.List<JMap> Items = new System.Collections.Generic.List<JMap>();
        static int Number(JMap s, string key, int min, int max, int def) {
            double v = s.Num(key, def);
            return double.IsNaN(v) ? def : (int)Math.Max(min, Math.Min(max,v));
        }
        internal static ClassicOptions Read(JMap s) {
            var o = new ClassicOptions { Seconds=Number(s,"graphSeconds",15,600,300), Height=Number(s,"graphHeight",50,140,76),
                FontSize=Number(s,"metricFontSize",12,26,16), Columns=Number(s,"metricColumns",0,2,0),
                Bars=s.Bool("showBars",false), KeyBoxes=s.Bool("showKeyBoxes",true), Metrics=s.Bool("showMetrics",true),
                BarHeight=Number(s,"barHeight",60,360,160), Opacity=Number(s,"opacity",15,100,100), BgOpacity=Number(s,"bgOpacity",0,100,85),
                Graph=s.Bool("showGraph",true), Counts=s.Bool("showKeyCounts",true) };
            o.Backdrop=Number(s,"backgroundMode",0,2,1); o.Picture=s.Str("backgroundImage","");
            o.Surface=ColorUtil.Parse(s.Get("backgroundColor"),DefaultSurface);
            o.OuterBorder=s.Bool("outerBorder",o.Backdrop==1);
            var styles=s.Get("moduleStyles") as JMap ?? new JMap();
            for(int i=0;i<Modules.Length;i++) o.Styles[i]=ModuleStyle.Read(Modules[i],styles.Get(Modules[i]) as JMap);
            o.ModuleGap=Number(s,"moduleGap",0,120,6);
            foreach(object value in s.Get("moduleOrder") as object[] ?? new object[0]) {
                string name=value as string;
                if(Array.IndexOf(Modules,name)>=0 && !o.Order.Contains(name)) o.Order.Add(name);
            }
            foreach(string name in Modules) if(!o.Order.Contains(name)) o.Order.Add(name);
            var items=s.Get("classicItems") as object[];
            if(items==null) {
                for(int index=0;index<6;index++) o.Add(index,Labels[index],index<4);
                return o;
            }
            foreach (object raw in items) {
                JMap item = raw as JMap;
                int i = item == null ? -1 : Array.IndexOf(Types,item.Str("type",""));
                if (i < 0) continue;
                o.Add(i,item.Str("label",Labels[i]),item.Bool("enabled",i<4 || i>=6));
            }
            return o;
        }
        internal void Add(int i,string label,bool enabled) {
            var item = new JMap(); item.Set("type",Types[i]); item.Set("label",label); item.Set("enabled",enabled); Items.Add(item);
        }
        internal void Store(JMap s) {
            s.Set("backgroundMode",Backdrop); s.Set("backgroundImage",Picture);
            s.Set("backgroundColor",ColorUtil.Hex(Surface)); s.Set("outerBorder",OuterBorder);
            var styles=new JMap();
            for(int i=0;i<Modules.Length;i++) styles.Set(Modules[i],Styles[i].Store());
            s.Set("moduleStyles",styles);
            s.Set("moduleOrder",Order.ToArray()); s.Set("moduleGap",ModuleGap);
            s.Set("showBars",Bars); s.Set("showKeyBoxes",KeyBoxes); s.Set("showMetrics",Metrics);
            s.Set("barHeight",BarHeight); s.Set("opacity",Opacity); s.Set("bgOpacity",BgOpacity);
            s.Set("graphSeconds",Seconds); s.Set("graphHeight",Height); s.Set("metricFontSize",FontSize); s.Set("metricColumns",Columns);
            s.Set("showGraph",Graph); s.Set("showKeyCounts",Counts); s.Set("classicItems",Items.ToArray());
        }
    }

    sealed class OverlayRenderer : IDisposable
    {
        readonly OverlayFeed feed;
        readonly BackgroundPicture picture=new BackgroundPicture();
        public void Dispose() { picture.Dispose(); }
        ClassicOptions classic;
        string viewMode;
        internal OverlayRenderer(OverlayFeed feed) { this.feed=feed; }
        internal void Invalidate() { layout=null; }
        ModeLook measuredMode;
        StatsLook measuredStats;
        PreviewRenderer.Layout layout;

        internal Size Measure(ClassicOptions options,string view,float zoom)
        {
            classic=options; if(viewMode!=view) Invalidate(); viewMode=view;
            if (viewMode == "classic") {
                ArrangeModules();
                return new Size((int)Math.Round(ClassicWidth * zoom), (int)Math.Round(ClassicHeight * zoom));
            }
            if (layout == null || measuredMode != feed.Mode || measuredStats != feed.Stats)
            {
                measuredMode = feed.Mode; measuredStats = feed.Stats;
                var filter=viewMode=="keys" ? PreviewViewFilter.Keys :
                    viewMode=="stats" ? PreviewViewFilter.Stats : PreviewViewFilter.All;
                layout=PreviewRenderer.MeasureSource(measuredMode,measuredStats,filter,true);
                if (filter==PreviewViewFilter.All) {
                    layout.CanvasSize=layout.NaturalSize;
                    layout.Keys.X=(layout.CanvasSize.Width-layout.Keys.Width)/2;
                    layout.Keys.Y=0;
                    layout.Stats.X=(layout.CanvasSize.Width-layout.Stats.Width)/2;
                    layout.Stats.Y=layout.CanvasSize.Height-layout.Stats.Height;
                }
            }
            Size canvas = layout.CanvasSize;
            return new Size(Math.Max(1, (int)Math.Round(canvas.Width * zoom)), Math.Max(1, (int)Math.Round(canvas.Height * zoom)));
        }
        int MetricCount { get { return !classic.Metrics ? 0 : classic.Items.FindAll(i => i.Bool("enabled",false)).Count; } }
        int ColumnCount { get { int n=MetricCount; return classic.Columns==2 || (classic.Columns==0 && n>=4) ? Math.Min(2,Math.Max(1,n)) : Math.Max(1,n); } }
        int RowHeight { get { return classic.FontSize + 13; } }
        int BarY, KeyY, MetricY, GraphY, ClassicHeight;
        bool Empty { get { return !classic.Bars && !classic.KeyBoxes && MetricCount==0 && !classic.Graph; } }
        internal int ModuleTop(string name)
        {
            switch(name) {
                case "bars": return BarY;
                case "keys": return KeyY;
                case "metrics": return MetricY;
                default: return GraphY;
            }
        }
        void ArrangeModules()
        {
            int y=9, columns=ColumnCount;
            foreach(string name in classic.Order) {
                int h;
                switch(name) {
                    case "bars": h=classic.Bars?classic.BarHeight:0; break;
                    case "keys": h=classic.KeyBoxes?51:0; break;
                    case "metrics": h=(MetricCount+columns-1)/columns*RowHeight; break;
                    default: h=classic.Graph?classic.Height:0; break;
                }
                if(h==0) continue;
                if(y>9) y+=classic.ModuleGap;
                switch(name) {
                    case "bars": BarY=y; break;
                    case "keys": KeyY=y; break;
                    case "metrics": MetricY=y; break;
                    case "graph": GraphY=y; break;
                }
                y+=h;
            }
            ClassicHeight=Empty?36:y+9;
        }
        string MetricValue(string type) {
            switch(type) {
                case "kps": return feed.State.LiveKps.ToString();
                case "peak": return feed.State.Peak.ToString();
                case "avg": return feed.State.LiveAverage.ToString("F1",System.Globalization.CultureInfo.InvariantCulture);
                case "total": return feed.State.LiveTotal ?? "0";
                case "session": return feed.State.LiveSession.ToString();
                case "mode": return (feed.GameLabel ?? "").ToUpperInvariant();
                case "elapsed": return feed.State.ElapsedText;
                case "hold": return feed.State.AvgHoldMs+"ms";
                case "lastHold": return feed.State.LastHoldMs+"ms";
                default: return "";
            }
        }
        static int TextUnits(string s) { int n=0; foreach(char c in s) n+=c<128?1:2; return n; }
        int ClassicWidth { get {
            int columns=ColumnCount, cell=0;
            foreach(var item in classic.Items) if(classic.Metrics && item.Bool("enabled",false)) {
                string type=item.Str("type","");
                int units=type=="text" ? TextUnits(item.Str("label","")) :
                    (classic.Styles[2].Labels?TextUnits(item.Str("label","")):0)+Math.Max(6,TextUnits(MetricValue(type)));
                cell=Math.Max(cell,24+(int)Math.Ceiling(units*classic.FontSize*.61));
            }
            return Math.Max(Math.Max(260,classic.KeyBoxes || classic.Bars ? 18+58*feed.Mode.Keys.Length : 0),20+cell*columns);
        } }
        static void Plate(Graphics g, RectangleF box, int radius, Color fill, Color edge)
        {
            using (var path = PreviewRenderer.Round(box,radius))
            using (var brush = new SolidBrush(fill))
            using (var pen = new Pen(edge)) { g.FillPath(brush,path); g.DrawPath(pen,path); }
        }
        void DrawBackdrop(Graphics g,int w,int h)
        {
            var bounds=new RectangleF(1,1,w-2,h-2);
            if(classic.Backdrop==2 && picture.SetSource(classic.Picture)) {
                var img=picture.Cover(new Size(w,h),classic.BgOpacity);
                if(img!=null) {
                    var saved=g.Save();
                    using(var clip=PreviewRenderer.Round(bounds,12)) g.SetClip(clip,CombineMode.Intersect);
                    g.DrawImage(img,0,0,w,h); g.Restore(saved);
                }
            } else if(classic.Backdrop!=0) {
                Plate(g,bounds,12,Color.FromArgb((int)Math.Round(classic.BgOpacity*2.55),classic.Surface),Color.Transparent);
            }
            if(classic.OuterBorder) Plate(g,bounds,12,Color.Transparent,Color.FromArgb(classic.Backdrop==0?105:classic.BgOpacity,255,255,255));
        }

        static void DrawModule(Graphics g,RectangleF rect,ModuleStyle style)
        {
            if(style.Plate || style.Border)
                Plate(g,rect,6,style.Plate?(style.Fill??Color.FromArgb(205,11,16,27)):Color.Transparent,
                    style.Border?(style.Edge??Color.FromArgb(100,154,180,210)):Color.Transparent);
        }

        void DrawClassic(Graphics g, Size size,bool locked)
        {
            int w = ClassicWidth, n = feed.Mode.Keys.Length;
            g.ScaleTransform(size.Width/(float)w,size.Height/(float)ClassicHeight);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if(Empty && locked) return;
            DrawBackdrop(g,w,ClassicHeight);
            var bars=classic.Styles[0]; var keys=classic.Styles[1]; var metrics=classic.Styles[2]; var graph=classic.Styles[3];
            if(classic.Bars) DrawModule(g,new RectangleF(9,BarY,w-18,classic.BarHeight),bars);
            if(MetricCount>0) DrawModule(g,new RectangleF(9,MetricY,w-18,((MetricCount+ColumnCount-1)/ColumnCount)*RowHeight),metrics);
            using (var key = new Font("Segoe UI",16,FontStyle.Bold,GraphicsUnit.Pixel))
            using (var mono = new Font("Consolas",12,GraphicsUnit.Pixel))
            using (var metric = new Font("Consolas",classic.FontSize,FontStyle.Bold,GraphicsUnit.Pixel))
            using (var center = new StringFormat { Alignment=StringAlignment.Center, LineAlignment=StringAlignment.Center,
                FormatFlags=StringFormatFlags.NoWrap, Trimming=StringTrimming.EllipsisCharacter })
            using (var ink = new SolidBrush(Color.White))
            {
                if(Empty) { if(!locked) g.DrawString(UiText.EmptyOverlay,mono,ink,new RectangleF(0,0,w,ClassicHeight),center); return; }
                if(classic.KeyBoxes || classic.Bars) {
                    var lanes=PreviewRenderer.Measure(feed.Mode,feed.Stats);
                    float span=n==0?1:lanes.LaneX[n-1]+lanes.LaneW[n-1]-lanes.Pad;
                    for(int i=0;i<n;i++) {
                        lanes.LaneX[i]=10+(lanes.LaneX[i]-lanes.Pad)*(w-20)/span;
                        lanes.LaneW[i]*=(w-20)/span;
                    }
                    if(classic.Bars) {
                        lanes.BarH=classic.BarHeight; var saved=g.Save(); g.TranslateTransform(0,BarY);
                        PreviewRenderer.DrawBars(g,lanes,feed.Mode,feed.State,feed.Clock,false,bars.Data); g.Restore(saved);
                    }
                    for (int i=0;classic.KeyBoxes && i<n;i++) {
                        float pitch=lanes.LaneW[i], x=lanes.LaneX[i];
                        Color accent = PreviewRenderer.LaneColor(feed.Mode.Style(i),"color",feed.Mode.Bar);
                        Color lit = PreviewRenderer.LaneColor(feed.Mode.Style(i),"pressedColor",feed.Mode.HasPressed ? feed.Mode.Pressed : accent);
                        lit=keys.Data??lit;
                        int strength=(int)(100*feed.Brightness(i));
                        Color fill=Theme.Blend(keys.Fill??Color.FromArgb(29,36,52),lit,strength);
                        var rect=new RectangleF(x,KeyY,pitch,51);
                        Plate(g,rect,feed.Mode.Gap==0?0:6,keys.Plate?fill:Color.Transparent,
                            keys.Border?(keys.Edge??accent):Color.Transparent);
                        ink.Color=!keys.Plate && strength>0?lit:keys.Ink??(keys.Plate?ColorUtil.TextOn(fill):Color.White);
                        if(keys.Labels) g.DrawString(feed.Mode.Keys[i],key,ink,new RectangleF(x,KeyY+(classic.Counts?2:0),pitch,classic.Counts?27:51),center);
                        if(classic.Counts) g.DrawString(feed.State.Counts[i].ToString(),mono,ink,
                            new RectangleF(x,KeyY+(keys.Labels?28:0),pitch,keys.Labels?18:51),center);
                    }
                }
                int index=0, cols=ColumnCount;
                float cw=(w-20f)/cols;
                foreach(var item in classic.Items) {
                    if (!classic.Metrics || !item.Bool("enabled",false)) continue;
                    string type=item.Str("type","");
                    var box=new RectangleF(14+(index%cols)*cw,MetricY+(index/cols)*RowHeight,cw-9,RowHeight);
                    center.Alignment=StringAlignment.Near; ink.Color=metrics.Ink??Color.LightGray;
                    bool showLabel=metrics.Labels && type!="text";
                    if(showLabel) g.DrawString(item.Str("label",""),metric,ink,box,center);
                    center.Alignment=showLabel?StringAlignment.Far:StringAlignment.Center;
                    ink.Color=metrics.Data??(type=="kps" ? feed.Stats.ResolveKpsColor(feed.State.LiveKps) ?? Color.White : Color.White);
                    g.DrawString(type=="text" ? item.Str("label","") : MetricValue(type),metric,ink,box,center);
                    index++;
                }
                if (!classic.Graph) return;
                int gy=GraphY, seconds=classic.Seconds;
                DrawModule(g,new RectangleF(9,gy,w-18,classic.Height),graph);
                int cap=Math.Max(1,feed.WindowPeak(seconds));
                float left=graph.Labels?54:17,right=w-17,top=gy+9,bottom=gy+classic.Height-10;
                if(graph.Grid) using (var grid = new Pen(Color.FromArgb(40,158,183,210)))
                    for(int i=0;i<3;i++) { float y=top+(bottom-top)*i/2; g.DrawLine(grid,left,y,right,y); }
                if(graph.Labels) { ink.Color=graph.Ink??Color.Silver; g.DrawString(cap.ToString(),mono,ink,13,gy+2); g.DrawString(seconds%60==0 ? (seconds/60)+"m" : seconds+"s",mono,ink,13,bottom-8); }
                var points = new PointF[seconds];
                for(int i=0;i<points.Length;i++) points[i]=new PointF(left+(right-left)*i/(seconds-1),bottom-(bottom-top)*feed.SampleWindow(i,seconds)/cap);
                Color line=graph.Data??Color.FromArgb(99,184,255);
                using(var area=new GraphicsPath())
                using(var wash=new LinearGradientBrush(new PointF(0,top),new PointF(0,bottom),Color.FromArgb(135,line),Color.FromArgb(18,line)))
                using(var pen=new Pen(line,2)) {
                    area.AddLines(points); area.AddLine(right,bottom,left,bottom); area.CloseFigure();
                    g.FillPath(wash,area); g.DrawLines(pen,points);
                }
            }
        }
        internal void Draw(Graphics g,Size size,bool locked)
        {
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                if (!locked && viewMode != "classic") {
                    g.Clear(Color.FromArgb(classic.BgOpacity*64/85,14,18,32));
                    using (var pen = new Pen(Color.FromArgb(classic.BgOpacity*125/85,255,255,255)) { DashStyle = DashStyle.Dash })
                        g.DrawRectangle(pen,0,0,size.Width-1,size.Height-1);
                }
                if (viewMode == "classic") DrawClassic(g,size,locked);
                else if (viewMode == "stats")
                {
                    g.ScaleTransform(size.Width / layout.Stats.Width, size.Height / layout.Stats.Height);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    PreviewRenderer.PreviewStats(g, layout.Stats, measuredStats, feed.State, feed.GameLabel, measuredMode);
                }
                else PreviewRenderer.DrawFrame(g, new RectangleF(0, 0, size.Width, size.Height), layout, measuredMode, measuredStats,
                    feed.State, feed.Clock, PreviewPart.None, PreviewPart.None, false, feed.GameLabel,
                    viewMode == "keys" ? PreviewViewFilter.Keys : PreviewViewFilter.All, true);
        }
    }

    sealed class OverlayForm : Form
    {
        readonly OverlayFeed feed;
        readonly Timer timer = new Timer { Interval = 16 };
        readonly ContextMenuStrip menu = new ContextMenuStrip();
        readonly string statePath, configPath;
        readonly Surface surface = new Surface();
        bool locked, dirty = true, dragging;
        float zoom = 1.0f;
        string viewMode = "classic";
        ClassicOptions classic;
        internal const int ReloadMessage = 0x8023;
        internal const int ViewMessage = 0x8022;
        internal static readonly string[] Views = { "classic", "keys", "stats", "all" };
        internal static readonly string[] ViewLabels = { UiText.CustomLayout, UiText.KeysOnly, UiText.StatsOnly, UiText.KeysAndStats };
        internal static int ReadView(JMap state) { return Math.Max(0, Array.IndexOf(Views, state.Str("view", "classic"))); }
        internal static string StatePath(string config) { return Path.Combine(Path.GetDirectoryName(Path.GetFullPath(config)), "overlay.json"); }
        internal static JMap ReadState(string path)
        {
            if (File.Exists(path)) try
            {
                return ConfigStore.ConvertValue(new JavaScriptSerializer().DeserializeObject(File.ReadAllText(path))) as JMap ?? new JMap();
            }
            catch (Exception e) { Trace.WriteLine(e); }
            return new JMap();
        }
        internal static void UpdateState(string path, Action<JMap> edit)
        {
            using (var gate = new System.Threading.Mutex(false, @"Local\KPSOverlayState")) {
                try { gate.WaitOne(); } catch (System.Threading.AbandonedMutexException) { }
                string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try {
                    var state = ReadState(path);
                    edit(state);
                    File.WriteAllText(temp,JsonOut.ToText(state));
                    if (File.Exists(path)) File.Replace(temp,path,null); else File.Move(temp,path);
                } finally { try { if (File.Exists(temp)) File.Delete(temp); } finally { gate.ReleaseMutex(); } }
            }
        }
        internal static float ReadZoom(JMap s)
        {
            double z = s.Num("zoom", 1);
            return double.IsNaN(z) ? 1 : (float)Math.Min(2.5, Math.Max(.5, z));
        }
        Point dragCursor, dragOrigin;
        readonly OverlayRenderer renderer;
        readonly bool captureSnapshot;
        readonly bool needsBottomMigration;
        public OverlayForm(string path, bool captureSnapshot = false)
        {
            this.captureSnapshot = captureSnapshot;
            configPath = Path.GetFullPath(path);
            statePath = StatePath(configPath);
            Text = "KPSOverlayDesktop";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            TopMost = true;
            JMap s = ReadState(statePath);
            classic = ClassicOptions.Read(s);
            zoom = ReadZoom(s);
            locked = s.Bool("locked", false);
            TopMost = s.Bool("topMost", true);
            feed = new OverlayFeed(configPath);
            viewMode = Views[ReadView(s)];
            renderer = new OverlayRenderer(feed);
            Size = FrameSize();
            int savedTop = (int)s.Num("y", area.Top + (area.Height - Height) / 2);
            int savedBottom = (int)s.Num("bottom", savedTop + Height);
            needsBottomMigration = !s.Has("bottom");
            Location = new Point((int)s.Num("x", area.Left + (area.Width - Width) / 2),
                                 savedBottom - Height);
            ClampToScreen();
            for (int i = 0; i < Views.Length; i++)
            {
                int index = i;
                ToolStripMenuItem item = new ToolStripMenuItem(ViewLabels[i], null, delegate { SetView(index); });
                menu.Items.Add(item);
                menu.Opening += delegate { item.Checked = viewMode == Views[index]; };
            }
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(UiText.ResetPosition, null, delegate { CenterOverlay(); });
            menu.Items.Add(UiText.ResetZoom, null, delegate { SetZoom(1); });
            menu.Items.Add(UiText.LockThrough, null, delegate { ToggleLock(); });
            ToolStripMenuItem top = new ToolStripMenuItem(UiText.AlwaysOnTop, null, delegate { ToggleTop(); });
            menu.Items.Add(top);
            menu.Opening += delegate { top.Checked = TopMost; };
            menu.Items.Add(UiText.OpenEditor, null, delegate {
                Process.Start(Application.ExecutablePath, "\"" + configPath + "\"");
            });
            menu.Items.Add(UiText.CloseOverlay, null, delegate { Close(); });
            menu.Closed += delegate { PostMessage(Handle,0,IntPtr.Zero,IntPtr.Zero); };
            timer.Tick += delegate { RefreshFrame(); };
        }

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams p = base.CreateParams;
                p.ExStyle |= 0x00080000 | 0x00000080 | 0x08000000;
                if (TopMost) p.ExStyle |= 8;
                if (locked) p.ExStyle |= 0x20;
                return p;
            }
        }
        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            RefreshFrame();
            if (needsBottomMigration && !captureSnapshot) SaveState();
            timer.Start();
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x21) { m.Result = (IntPtr)3; return; } // MA_NOACTIVATE, but deliver the click
            if (m.Msg == 0x801E) { ToggleLock(); return; }
            if (m.Msg == 0x801F) { ToggleTop(); return; }
            if (m.Msg == 0x8020) { CenterOverlay(); return; }
            if (m.Msg == 0x8021) { SetZoom(m.WParam.ToInt32() / 100f); return; }
            if (m.Msg == ViewMessage) { SetView(m.WParam.ToInt32()); return; }
            if (m.Msg == ReloadMessage) {
                JMap s = ReadState(statePath);
                viewMode = Views[ReadView(s)]; zoom = ReadZoom(s); classic = ClassicOptions.Read(s);
                renderer.Invalidate(); dirty = true; RefreshFrame(); ClampToScreen(); return;
            }
            base.WndProc(ref m);
        }
        void ClampToScreen()
        {
            Bounds = ResizeFromBottom(Bounds, Size, Screen.FromRectangle(Bounds).WorkingArea);
        }

        internal static Rectangle ResizeFromBottom(Rectangle bounds, Size size, Rectangle area)
        {
            int left = bounds.Left + (bounds.Width - size.Width) / 2;
            int top = bounds.Bottom - size.Height;
            return new Rectangle(Math.Max(area.Left, Math.Min(left, area.Right - size.Width)),
                                 Math.Max(area.Top, Math.Min(top, area.Bottom - size.Height)),
                                 size.Width, size.Height);
        }
        void CenterOverlay()
        {
            if (locked) { locked = false; UpdateStyles(); }
            Capture = false;
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(area.Left + (area.Width - Width) / 2, area.Top + (area.Height - Height) / 2);
            dirty = true; RefreshFrame(); SaveState();
        }
        void SetView(int index)
        {
            if (index < 0 || index >= Views.Length) return;
            viewMode = Views[index];
            renderer.Invalidate();
            dirty = true; RefreshFrame(); SaveState();
        }
        void SetZoom(float value)
        {
            zoom = Math.Max(.5f, Math.Min(2.5f, value));
            dirty = true; RefreshFrame(); ClampToScreen(); SaveState();
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (!locked && e.Delta != 0) SetZoom(zoom + Math.Sign(e.Delta) * .1f);
        }
        void ToggleLock()
        {
            locked = !locked;
            Capture = false;
            UpdateStyles();
            dirty = true;
            SaveState();
        }
        void ToggleTop() { TopMost = !TopMost; SaveState(); }
        void SaveState()
        {
            try
            {
                UpdateState(statePath, delegate(JMap s) {
                    ClassicOptions.Read(s).Store(s);
                    s.Set("x",Left); s.Set("y",Top); s.Set("bottom",Bottom);
                    s.Set("locked",locked); s.Set("topMost",TopMost); s.Set("zoom",zoom); s.Set("view",viewMode);
                });
            }
            catch (IOException e) { Trace.WriteLine(e); }
            catch (UnauthorizedAccessException e) { Trace.WriteLine(e); }
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!locked && e.Button == MouseButtons.Left)
            {
                dragCursor = Cursor.Position; dragOrigin = Location; dragging = true; Capture = true;
            }
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragging) { Point cur = Cursor.Position; Location = new Point(dragOrigin.X + cur.X - dragCursor.X, dragOrigin.Y + cur.Y - dragCursor.Y); }
        }
        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (dragging && !Capture) { dragging = false; ClampToScreen(); SaveState(); }
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left && dragging) { dragging = false; Capture = false; ClampToScreen(); SaveState(); }
            if (!locked && e.Button == MouseButtons.Right) { menu.Show(Cursor.Position); SetForegroundWindow(menu.Handle); }
        }
        Size FrameSize() { return renderer.Measure(classic,viewMode,zoom); }
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd,int msg,IntPtr wp,IntPtr lp);
        void RefreshFrame()
        {
            if (!feed.Tick() && !dirty) return;
            dirty = false;
            Size size = FrameSize();
            if (Size != size)
            {
                Rectangle previous = Bounds;
                Bounds = ResizeFromBottom(previous, size, Screen.FromRectangle(previous).WorkingArea);
                if (dragging) dragOrigin.Offset(Left - previous.Left, Top - previous.Top);
            }
            surface.Resize(size);
            using (Graphics g = Graphics.FromImage(surface.Image))
            {
                g.Clear(Color.Transparent);
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                renderer.Draw(g,size,locked);
            }
            surface.Present(Handle, Location,classic.Alpha);
        }
        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            // Capture the actual premultiplied frame, even on a non-interactive desktop.
            if (captureSnapshot && surface.Image != null)
                surface.Image.Save(Path.Combine(Path.GetTempPath(), "KPSOverlay-classic-v2.png"), ImageFormat.Png);
            base.OnFormClosed(e);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) { timer.Dispose(); if (feed != null) feed.Dispose(); menu.Dispose(); surface.Dispose(); renderer.Dispose(); }
            base.Dispose(disposing);
        }

        // GDI+ draws straight into the selected top-down DIB; no GetHbitmap conversion
        // or per-frame GDI handle allocation, and ULW_ALPHA sees premultiplied BGRA.
        sealed class Surface : IDisposable
        {
            [StructLayout(LayoutKind.Sequential)] struct Header
            {
                public uint cb; public int width, height; public ushort planes, bits;
                public uint compression, bytes; public int xppm, yppm; public uint used, important;
            }
            [StructLayout(LayoutKind.Sequential, Pack = 1)] struct Blend { public byte op, flags, alpha, format; }
            [DllImport("gdi32", SetLastError = true)] static extern IntPtr CreateCompatibleDC(IntPtr dc);
            [DllImport("gdi32", SetLastError = true)] static extern IntPtr CreateDIBSection(IntPtr dc, ref Header info, uint usage, out IntPtr data, IntPtr section, uint offset);
            [DllImport("gdi32")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
            [DllImport("gdi32")] static extern bool DeleteObject(IntPtr obj);
            [DllImport("gdi32")] static extern bool DeleteDC(IntPtr dc);
            [DllImport("user32", SetLastError = true)] static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr screen, ref Point dest, ref Size size, IntPtr dc, ref Point src, uint key, ref Blend blend, uint flags);
            IntPtr dc, dib, old;
            public Bitmap Image { get; private set; }
            public void Resize(Size size)
            {
                if (Image != null && Image.Size == size) return;
                Dispose();
                Header info = new Header { cb = (uint)Marshal.SizeOf(typeof(Header)), width = size.Width, height = -size.Height, planes = 1, bits = 32 };
                IntPtr pixels;
                dc = CreateCompatibleDC(IntPtr.Zero);
                if (dc == IntPtr.Zero) throw new Win32Exception();
                dib = CreateDIBSection(dc, ref info, 0, out pixels, IntPtr.Zero, 0);
                if (dib == IntPtr.Zero) throw new Win32Exception();
                old = SelectObject(dc, dib);
                if (old == IntPtr.Zero) throw new Win32Exception();
                Image = new Bitmap(size.Width, size.Height, size.Width * 4, PixelFormat.Format32bppPArgb, pixels);
            }
            public void Present(IntPtr hwnd, Point dest,byte alpha)
            {
                Point src = Point.Empty; Size size = Image.Size; Blend b = new Blend { alpha = alpha, format = 1 };
                if (!UpdateLayeredWindow(hwnd, IntPtr.Zero, ref dest, ref size, dc, ref src, 0, ref b, 2)) throw new Win32Exception();
            }
            public void Dispose()
            {
                if (Image != null) { Image.Dispose(); Image = null; }
                if (old != IntPtr.Zero) SelectObject(dc, old);
                if (dib != IntPtr.Zero) DeleteObject(dib);
                if (dc != IntPtr.Zero) DeleteDC(dc);
                old = dib = dc = IntPtr.Zero;
            }
        }
    }
}
