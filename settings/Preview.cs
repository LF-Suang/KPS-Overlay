// KPS Overlay 实时预览状态、布局计算、GDI+ 渲染与交互画布
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace KPSOverlaySettings
{
    sealed class ModeLook
    {
        public string[] Keys = new string[0];
        public double Width = 35, Gap = 4, Scale = 1, Height = 300, Speed = 450, Fade = 70;
        public double X, Y, CanvasWidth, CanvasHeight;
        public int SourceWidth, SourceHeight, StatsWidth, StatsHeight;
        public string Align = "center";
        public bool Counter = true;
        public Color Bar = Color.FromArgb(97, 216, 243), Border, Key, Pressed, Font, PressedFont;
        public bool HasBorder, HasKey, HasPressed, HasFont, HasPressedFont;
        public bool Visible = true;
        public bool Boxes = true, Labels = true, Bars = true, Down, BarFade = false;
        public string BoxMode = "always"; // always | pressed | off
        public string LabelMode = "always"; // always | pressed | off
        public double BarRadius = 2, KeyRadius = 4, Ratio = 0.8, KeyHeight, FontSize;
        public string Family = "Segoe UI";
        public object[] Styles = new object[0];
        public double? Outline;

        public JMap Style(int i) { return i >= 0 && i < Styles.Length ? Styles[i] as JMap : null; }
        public bool HasKeys { get { return Keys.Length > 0 && (Boxes || Labels || Counter || Bars); } }

        public static ModeLook From(JMap m)
        {
            if (m == null) return new ModeLook { Visible = false };
            ModeLook look = new ModeLook();
            object[] keys = m.Get("keys") as object[] ?? new object[0];
            look.Keys = Array.ConvertAll(keys, delegate(object key) { return Convert.ToString(key, CultureInfo.InvariantCulture); });
            look.Visible = m.Bool("visible", true);
            look.SourceWidth = (int)PreviewPanel.Clamp(m.Num("obsKeysWidth",0),0,16384);
            look.SourceHeight = (int)PreviewPanel.Clamp(m.Num("obsKeysHeight",0),0,16384);
            look.StatsWidth=(int)PreviewPanel.Clamp(m.Num("obsStatsWidth",0),0,16384);
            look.StatsHeight=(int)PreviewPanel.Clamp(m.Num("obsStatsHeight",0),0,16384);
            look.X = m.Num("x", 0); look.Y = m.Num("y", 0);
            look.Width = m.Num("width", 35); look.Gap = m.Num("gap", 4);
            look.Scale = m.Num("scale", 1); look.Height = m.Num("height", 300);
            look.Speed = m.Num("speed", 450); look.Fade = m.Num("fade", 70);
            look.Align = m.Str("align", "center"); look.Counter = m.Bool("counter", true);
            look.Bar = ColorUtil.Parse(m.Get("color"), look.Bar);
            look.HasBorder = m.Str("borderColor", "").Length != 0; look.Border = ColorUtil.Parse(m.Get("borderColor"), Color.White);
            look.HasKey = m.Str("keyColor", "").Length != 0; look.Key = ColorUtil.Parse(m.Get("keyColor"), Color.Transparent);
            look.HasPressed = m.Str("pressedColor", "").Length != 0; look.Pressed = ColorUtil.Parse(m.Get("pressedColor"), look.Bar);
            look.HasFont = m.Str("fontColor", "").Length != 0; look.Font = ColorUtil.Parse(m.Get("fontColor"), Color.White);
            look.HasPressedFont = m.Str("pressedFontColor", "").Length != 0; look.PressedFont = ColorUtil.Parse(m.Get("pressedFontColor"), Color.White);
            look.LoadExtras(m);
            return look;
        }

        public void LoadExtras(JMap m)
        {
            string bm = m.Str("keyBoxMode", "");
            if (bm == "pressed") BoxMode = "pressed";
            else if (bm == "none" || bm == "off" || !m.Bool("showKeys", true)) BoxMode = "off";
            else BoxMode = "always";
            Boxes = BoxMode != "off";
            string lm = m.Str("labelMode", "");
            if (lm == "pressed") LabelMode = "pressed";
            else if (lm == "none" || lm == "off" || !m.Bool("showLabels", true)) LabelMode = "off";
            else LabelMode = "always";
            Labels = LabelMode != "off";
            Bars = m.Bool("showBars", true);
            Down = m.Str("barDirection", "up") == "down";
            BarRadius = Math.Max(0, m.Num("barRadius", 2));
            KeyRadius = Math.Max(0, m.Num("keyRadius", 4));
            Ratio = PreviewPanel.Clamp(m.Num("barWidthRatio", 0.8), 0.2, 1);
            BarFade = m.Bool("barFade", false);
            KeyHeight = m.Num("keyHeight", 0);
            FontSize = m.Num("fontSize", 0);
            Family = m.Str("fontFamily", "").Trim();
            if (Family.Length == 0) Family = "Segoe UI";
            Styles = m.Get("keyStyles") as object[] ?? new object[0];
            SetOutline(m.Get("outline"));
        }

        public void SetOutline(object value)
        {
            double scale = Math.Max(0.25, Scale);
            if (value is bool) Outline = (bool)value ? Math.Max(1, 1.2 * scale) / scale : 0;
            else if (value is double || value is int || value is long || value is decimal)
            {
                double w = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                Outline = w >= 0 && !double.IsInfinity(w) ? (double?)w : null;
            }
            else Outline = null;
        }
    }

    sealed class StatsLook
    {
        public double Width = 280, Height = 36, FontScale = 1, Gap = 8, X, Y;
        public bool Visible = true, Bg, ShowGraph, ShowKeyBoxes;
        public int GraphSeconds = 300, GraphHeight = 56;
        public int BoxHeight { get { return ShowKeyBoxes ? 40 : 0; } }
        public double ItemGap = 18, StrokeWidth = 2.5;
        public string Align = "center", Family = "", Weight = "bold", Layout = "row";
        public Color Stroke = Color.FromArgb(217, 0, 0, 0);
        public Color Color = Color.White, Accent = Theme.DefaultAccent, BgColor = Color.FromArgb(14, 18, 36);
        public bool HasAccent, HasBg;
        public bool KpsColorEnabled;
        public List<JMap> KpsColors = new List<JMap>();

        public Color? ResolveKpsColor(int kps)
        {
            if (!KpsColorEnabled || KpsColors == null || KpsColors.Count == 0) return null;
            double bestMin = double.NegativeInfinity;
            Color? best = null;
            foreach (JMap t in KpsColors)
            {
                if (t == null) continue;
                string cs = t.Str("color", "");
                if (cs.Length == 0) continue;
                double m = t.Num("min", 0);
                if (kps >= m && m >= bestMin && kps <= t.Num("max", double.PositiveInfinity))
                {
                    bestMin = m;
                    best = ColorUtil.Parse(cs, Color);
                }
            }
            return best;
        }

        internal static List<JMap> DefaultTiers()
        {
            var rows=new List<JMap>();
            int[] starts={0,15,23,30};
            string[] colors={"#FFFFFF","#61D8F3","#FBBF24","#F87171"};
            for(int i=0;i<starts.Length;i++) {
                var row=new JMap(); row.Set("min",starts[i]);
                if(i+1<starts.Length) row.Set("max",starts[i+1]-1);
                row.Set("color",colors[i]); rows.Add(row);
            }
            return rows;
        }

        public static List<JMap> ReadKpsColors(JMap s)
        {
            List<JMap> list = new List<JMap>();
            if(!s.Has("kpsColors")) return DefaultTiers();
            object[] raw = s.Get("kpsColors") as object[];
            if (raw != null) foreach (object o in raw) if (o is JMap) list.Add((JMap)o);
            return list;
        }

        public static readonly string[] Types = { "kps", "peak", "total", "session", "avg", "mode", "text", "elapsed", "hold", "lastHold" };
        public static string TypeTitle(string t)
        {
            switch (t)
            {
                case "kps": return UiText.LiveKps;
                case "peak": return UiText.PeakKps;
                case "total": return UiText.TotalCount;
                case "session": return UiText.SessionCount;
                case "elapsed": return UiText.Elapsed;
                case "hold": return UiText.AverageHold;
                case "lastHold": return UiText.LastHold;
                case "avg": return UiText.AverageKps;
                case "mode": return UiText.CurrentMode;
                case "text": return UiText.CustomText;
                default: return t;
            }
        }

        public List<JMap> Items = ReadItems(new JMap());

        public static JMap NewItem(string type)
        {
            JMap i = new JMap();
            i.Set("type", type);
            string defLabel = type == "peak" ? UiText.ShortMax
                : type == "elapsed" ? UiText.ShortTime : type == "lastHold" ? UiText.ShortTap
                : type == "total" ? ""
                : type == "mode" ? ""
                : type == "text" ? UiText.TextDefault
                : type.ToUpperInvariant();
            i.Set("label", defLabel);
            i.Set("enabled", true);
            return i;
        }

        public static List<JMap> ReadItems(JMap s)
        {
            List<JMap> rows = new List<JMap>();
            object[] raw = s.Get("items") as object[];
            if (raw != null)
            {
                foreach (object o in raw) if (o is JMap) rows.Add((JMap)o);
            }
            else
            {
                foreach (string type in new string[] { "kps", "peak", "total" })
                {
                    JMap row = NewItem(type);
                    row.Set("enabled", type == "peak" ? s.Bool("showPeak", true) : type != "total" || s.Bool("showTotal", true));
                    rows.Add(row);
                }
            }
            return rows;
        }

        public static StatsLook From(JMap s)
        {
            StatsLook l = new StatsLook();
            l.Items = ReadItems(s);
            l.ShowGraph = s.Bool("showGraph", false); l.ShowKeyBoxes = s.Bool("showKeyBoxes", false);
            l.GraphSeconds = (int)Math.Round(PreviewPanel.Clamp(s.Num("graphSeconds",300),15,600));
            l.GraphHeight = (int)Math.Round(PreviewPanel.Clamp(s.Num("graphHeight",56),28,200));
            l.Visible = s.Bool("visible", true);
            l.Layout = s.Str("layout", "row") == "column" ? "column" : "row";
            l.Gap = s.Num("gap", 8);
            l.X = s.Num("x", 0);
            l.Y = s.Num("y", 0);
            l.Width = s.Num("width", 280);
            l.Height = s.Num("height", 36);
            l.FontScale = s.Num("fontScale", 1);
            l.Align = s.Str("align", "center");
            l.ItemGap = Math.Max(0, s.Num("itemGap", l.Layout == "column" ? 8 : 18));
            l.Family = s.Str("fontFamily", "");
            l.Weight = s.Str("fontWeight", "bold");
            l.StrokeWidth = PreviewPanel.Clamp(s.Num("strokeWidth", 2.5), 0, 6);
            l.Stroke = ColorUtil.Parse(s.Get("strokeColor"), l.Stroke);
            l.HasAccent = !string.IsNullOrEmpty(s.Get("accent") as string);
            l.Accent = ColorUtil.Parse(s.Get("accent"), Theme.DefaultAccent);
            l.Color = ColorUtil.Parse(s.Get("color"), Color.White);
            l.Bg = s.Bool("bg", false);
            l.HasBg = !string.IsNullOrEmpty(s.Get("bgColor") as string);
            l.BgColor = ColorUtil.Parse(s.Get("bgColor"), l.BgColor);
            l.KpsColors = ReadKpsColors(s);
            l.KpsColorEnabled = s.Bool("kpsColorEnabled", true);
            return l;
        }
    }

    sealed class PreviewState
    {
        internal sealed class Stroke { public int Lane; public double Start; public double? End; }
        internal readonly List<Stroke> Bars = new List<Stroke>();
        readonly Queue<double> hits = new Queue<double>();
        internal readonly Stroke[] Held;
        internal readonly long[] Counts;
        internal int Total, Peak;
        // The backend sends the lifetime total as a decimal string to retain precision.
        internal string LiveTotal;
        internal long LiveSession;
        internal int LiveKps;
        internal double LiveAverage;
        internal long ElapsedMs, AvgHoldMs, LastHoldMs;
        internal string ElapsedText {
            get {
                long seconds=ElapsedMs/1000;
                return (seconds>=3600 ? (seconds/3600)+":" : "")+(seconds/60%60).ToString("00")+":"+(seconds%60).ToString("00");
            }
        }
        long holdTotal, releases;
        // Timestamped buckets keep silence at zero, even when the animation timer is idle.
        readonly int[] seconds=new int[600], peaks=new int[600];
        internal int Sample(int i,int length)
        {
            int second=(int)Clock-length+1+i;
            if(second<0) return 0;
            int slot=second%seconds.Length;
            return seconds[slot]==second ? peaks[slot] : 0;
        }
        internal Func<int,int,int> GraphSample;
        public double Clock;
        double? firstHit;
        int beat;
        double nextBeat;

        public double Average(double now)
        {
            if (LiveTotal != null) return LiveAverage;
            return firstHit.HasValue && now > firstHit.Value
                ? Math.Round(Total / (now - firstHit.Value), 1, MidpointRounding.AwayFromZero)
                : 0;
        }

        internal int Kps { get { return LiveTotal == null ? hits.Count : LiveKps; } }

        public PreviewState(int lanes, double now)
        {
            Held = new Stroke[lanes];
            Counts = new long[lanes];
            nextBeat = now;
        }

        void Expire(double now) { while (hits.Count > 0 && now - hits.Peek() >= 1) hits.Dequeue(); }

        public void Edge(int i, bool down, double now)
        {
            if (i < 0 || i >= Held.Length) return;
            Clock = now;
            if (down && Held[i] == null)
            {
                Stroke b = new Stroke { Lane = i, Start = now };
                Bars.Add(b);
                Held[i] = b;
                if (!firstHit.HasValue) firstHit = now;
                Counts[i]++;
                Total++;
                Expire(now);
                hits.Enqueue(now);
                Peak = Math.Max(Peak, Kps);
                int sec=(int)now, slot=sec%seconds.Length;
                peaks[slot]=seconds[slot]==sec?Math.Max(peaks[slot],Kps):Kps;
                seconds[slot]=sec;
            }
            else if (!down && Held[i] != null)
            {
                LastHoldMs=(long)Math.Round(1000*Math.Max(0,now-Held[i].Start));
                holdTotal+=LastHoldMs; AvgHoldMs=holdTotal/++releases;
                Held[i].End = now;
                Held[i] = null;
            }
        }

        public void Advance(double now, bool demo, double lifetime)
        {
            if (demo && Held.Length > 0)
            {
                if (now - nextBeat > 2)
                {
                    for (int i = 0; i < Held.Length; i++) Edge(i, false, now);
                    nextBeat = now;
                    beat = 0;
                }
                while (nextBeat <= now)
                {
                    bool down = (beat & 1) == 0;
                    int step = beat / 2;
                    Edge(step % Held.Length, down, nextBeat);
                    nextBeat += down ? (step % 3 == 1 ? 0.40 : 0.08) : 0.11;
                    beat = beat == int.MaxValue ? 0 : beat + 1;
                }
            }
            Clock = now;
            if(LiveTotal==null && firstHit.HasValue) ElapsedMs=(long)((now-firstHit.Value)*1000);
            Expire(now);
            for (int i = Bars.Count - 1; i >= 0; i--)
                if (Bars[i].End.HasValue && now - Bars[i].End.Value > lifetime) Bars.RemoveAt(i);
        }
    }

    enum PreviewPart { None, Keys, Stats }
    enum PreviewViewFilter { All, Keys, Stats, Split }

    // Screen-space pan, deliberately independent of config and rendering geometry.
    sealed class ViewportPan
    {
        public Point Offset;
        public ViewportPan(Control canvas,Func<Point,bool> canPan=null)
        {
            Point anchor=Point.Empty, origin=Point.Empty; bool dragging=false;
            canvas.MouseDown += delegate(object s,MouseEventArgs e) {
                if(e.Button!=MouseButtons.Left || (canPan!=null && !canPan(e.Location))) return;
                canvas.Focus(); anchor=e.Location; origin=Offset; dragging=true; canvas.Capture=true;
            };
            canvas.MouseMove += delegate(object s,MouseEventArgs e) {
                if(!dragging) return;
                Offset=new Point(origin.X+e.X-anchor.X,origin.Y+e.Y-anchor.Y); canvas.Invalidate();
            };
            canvas.MouseUp += delegate(object s,MouseEventArgs e) { if(e.Button==MouseButtons.Left) { dragging=false; canvas.Capture=false; } };
            canvas.MouseCaptureChanged += delegate { if(!canvas.Capture) dragging=false; };
        }
    }

    sealed class PreviewPanel : Panel
    {
        readonly Timer timer;
        ModeLook look = new ModeLook();
        StatsLook stats = new StatsLook();
        string modeName = "4k";
        public event EventHandler DimensionsChanged;
        internal readonly ViewportPan Pan;
        public event EventHandler HoveredPartChanged;

        readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        PreviewState state = new PreviewState(0, 0);
        double Now { get { return clock.Elapsed.TotalSeconds; } }
        bool loop;
        float? manualZoom; // null = 自动适应整个画布
        PreviewViewFilter viewFilter = PreviewViewFilter.All;

        PreviewPart hover, selected, moving;
        Point dragStart;
        PointF dragPosition;
        float dragScale;
        internal Action<PreviewPart,int,int> MoveSource;
        bool CanMove { get { return MoveSource!=null && viewFilter==PreviewViewFilter.All; } }
        bool usingLive;
        internal bool UsingLive { get { return usingLive; } }
        internal event EventHandler DataSourceChanged;

        OverlayFeed live;
        readonly Timer sampleTimer=new Timer { Interval=50 };
        public void Connect(string path)
        {
            live=new OverlayFeed(path);
            int last=-1;
            sampleTimer.Tick+=delegate {
                bool moved=live.Tick();
                bool available=!loop && viewFilter!=PreviewViewFilter.Keys && live.ModeName==modeName
                    && live.State.LiveTotal!=null && live.State.Held.Length==look.Keys.Length;
                for(int i=0;available && i<look.Keys.Length;i++) available=live.Mode.Keys[i]==look.Keys[i];
                if(available!=usingLive) {
                    usingLive=available; Invalidate();
                    if(DataSourceChanged!=null) DataSourceChanged(this,EventArgs.Empty);
                }
                if(!Visible || loop || viewFilter==PreviewViewFilter.Keys) return;
                int second=(int)Now;
                if(second!=last) {
                    last=second;
                    if(!timer.Enabled) state.Advance(Now,false,0);
                    moved|=stats.ShowGraph || state.Total>0;
                }
                if(moved) Invalidate();
            };
            sampleTimer.Start();
        }

        public PreviewPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Color.FromArgb(30, 35, 52);
            Pan=new ViewportPan(this,delegate(Point p) { return !CanMove || HitCanvas(p)==PreviewPart.None; });
            TabStop = true;
            ImeMode = ImeMode.Disable;
            SetStyle(ControlStyles.Selectable, true);
            timer = new Timer { Interval = 16 };
            timer.Tick += delegate
            {
                state.Advance(Now, loop, Geometry.BarH / (Math.Max(40, look.Speed) * Math.Max(0.25, look.Scale)) + 0.12);
                timer.Enabled = loop || state.Bars.Count != 0 || state.Kps != 0;
                Invalidate();
            };
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.DisableIme(Handle);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) {
                timer.Dispose(); sampleTimer.Dispose();
                if(live!=null) live.Dispose();
            }
            base.Dispose(disposing);
        }

        internal int PreviewTotal { get { return state.Total; } }
        public PreviewPart HoveredPart { get { return hover; } }
        public void ResetViewport() { Pan.Offset=Point.Empty; ManualZoom=null; }
        public bool IsLoop { get { return loop; } }

        public float? ManualZoom
        {
            get { return manualZoom; }
            set { manualZoom = value.HasValue ? (float?)Clamp(value.Value, 0.25, 4) : null; Invalidate(); if (DimensionsChanged != null) DimensionsChanged(this, EventArgs.Empty); }
        }

        public bool OneToOne
        {
            get { return manualZoom.HasValue && Math.Abs(manualZoom.Value - 1f) < 0.01f; }
            set { ManualZoom = value ? (float?)1f : null; }
        }

        public PreviewViewFilter ViewFilter
        {
            get { return viewFilter; }
            set {
                viewFilter = value;
                selected = hover = PreviewPart.None;
                Invalidate();
                if (DimensionsChanged!=null) DimensionsChanged(this, EventArgs.Empty);
            }
        }

        public void StepZoom(float delta)
        {
            float current = CurrentZoom;
            ManualZoom = (float)Math.Round(Clamp(current + delta, 0.25, 4), 2);
        }

        public float CurrentZoom
        {
            get
            {
                RectangleF b = CanvasBounds;
                return CanvasSize.Width > 0 ? b.Width / CanvasSize.Width : 1f;
            }
        }

        void ResetInput(int lanes) { state = new PreviewState(lanes, Now); timer.Enabled = loop; Invalidate(); }
        public void ToggleLoop(bool on) { if (loop != on) { loop = on; ResetInput(look.Keys.Length); } }
        public void ResetTestCounts() { ResetInput(look.Keys.Length); }

        public void ReleaseInput()
        {
            if (!loop) for (int i = 0; i < state.Held.Length; i++) state.Edge(i, false, Now);
        }

        public bool Input(int vk, bool down)
        {
            if (loop) return false;
            for (int i = 0; i < look.Keys.Length; i++)
            {
                if (KeyNames.VkFor(look.Keys[i]) == vk)
                {
                    state.Edge(i, down, Now);
                    timer.Enabled = true;
                    Invalidate();
                    return true;
                }
            }
            return false;
        }

        public void SetLook(string name, ModeLook m, StatsLook s)
        {
            bool changed = modeName != name || look.Keys.Length != m.Keys.Length;
            for (int i = 0; !changed && i < m.Keys.Length; i++) changed = look.Keys[i] != m.Keys[i];
            if (changed) ResetInput(m.Keys.Length);
            modeName = name;
            look = m;
            stats = s;
            if (state.Total > 0) timer.Enabled = true;
            Invalidate();
            if (DimensionsChanged != null) DimensionsChanged(this, EventArgs.Empty);
        }

        public PreviewRenderer.Layout Geometry { get { return PreviewRenderer.MeasureSource(look, stats, viewFilter); } }
        public Size CanvasSize { get { return Geometry.CanvasSize; } }

        public RectangleF CanvasBounds
        {
            get
            {
                RectangleF area = Width <= 32 || Height <= 42
                    ? (RectangleF)ClientRectangle
                    : new RectangleF(16f, 26f, Width - 32f, Height - 42f);
                var layout=Geometry; var canvas=layout.CanvasSize;
                RectangleF content=new RectangleF(Point.Empty,canvas);
                float z=manualZoom ?? Math.Min(1.5f,Math.Min(area.Width/content.Width,area.Height/content.Height));
                return new RectangleF(area.X+(area.Width-content.Width*z)/2-content.X*z+Pan.Offset.X,
                    area.Y+(area.Height-content.Height*z)/2-content.Y*z+Pan.Offset.Y,canvas.Width*z,canvas.Height*z);
            }
        }

        public PointF ClientToCanvas(PointF p)
        {
            RectangleF b = CanvasBounds;
            float z = b.Width / Math.Max(1, CanvasSize.Width);
            return z > 0 ? new PointF((p.X - b.X) / z, (p.Y - b.Y) / z) : PointF.Empty;
        }

        public PreviewPart HitCanvas(PointF p)
        {
            if (viewFilter==PreviewViewFilter.Split || !look.Visible || !CanvasBounds.Contains(p)) return PreviewPart.None;
            PointF q = ClientToCanvas(p);
            PreviewRenderer.Layout l = Geometry;
            if (viewFilter != PreviewViewFilter.Keys && stats.Visible && l.Stats.Contains(q)) return PreviewPart.Stats;
            if (viewFilter != PreviewViewFilter.Stats && look.HasKeys && l.Keys.Contains(q)) return PreviewPart.Keys;
            return PreviewPart.None;
        }

        void Hover(PreviewPart part)
        {
            if (hover == part) return;
            hover = part;
            Cursor = part == PreviewPart.None ? Cursors.Default : Cursors.SizeAll;
            Invalidate();
            if (HoveredPartChanged != null) HoveredPartChanged(this, EventArgs.Empty);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (e.Delta != 0) StepZoom(e.Delta > 0 ? 0.1f : -0.1f);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            selected=HitCanvas(e.Location); Invalidate();
            if(CanMove && selected!=PreviewPart.None) {
                moving=selected; dragStart=e.Location; dragScale=Math.Max(.001f,CurrentZoom);
                dragPosition=(selected==PreviewPart.Keys?Geometry.Keys:Geometry.Stats).Location;
                Capture=true;
            }
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if(moving!=PreviewPart.None && CanMove && Capture && e.Button==MouseButtons.Left) {
                int x=(int)Math.Round(dragPosition.X+(e.X-dragStart.X)/dragScale);
                int y=(int)Math.Round(dragPosition.Y+(e.Y-dragStart.Y)/dragScale);
                var current=(moving==PreviewPart.Keys?Geometry.Keys:Geometry.Stats).Location;
                if(x!=current.X || y!=current.Y) MoveSource(moving,x,y);
            } else if(!Capture) Hover(HitCanvas(e.Location));
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            if(!Capture) moving=PreviewPart.None;
            base.OnMouseCaptureChanged(e);
        }
        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e); Hover(PreviewPart.None);
        }

        public string LayoutInfo(double cw, double ch, out int canvasW, out int canvasH)
        {
            PreviewRenderer.Layout l = Geometry;
            canvasW = l.CanvasSize.Width;
            canvasH = l.CanvasSize.Height;
            if(viewFilter==PreviewViewFilter.Split)
                return string.Format(UiText.SplitPreview, modeName.ToUpperInvariant());
            int pct = (int)Math.Round(CurrentZoom * 100);
            string source=viewFilter==PreviewViewFilter.All?UiText.CombinedSource:viewFilter==PreviewViewFilter.Keys?UiText.KeysSource:UiText.StatsSource;
            return string.Format(UiText.PreviewDimensions, modeName.ToUpperInvariant(), source, canvasW, canvasH, pct);
        }

        public static double Clamp(double v, double lo, double hi)
        {
            return v < lo ? lo : (v > hi ? hi : v);
        }

        void DrawStandalone(Graphics g, Rectangle tile, PreviewViewFilter filter, PreviewState data, double time)
        {
            var layout=PreviewRenderer.MeasureSource(look,stats,filter);
            var size=layout.CanvasSize;
            int header=Theme.Dpi(30);
            var area=new Rectangle(tile.Left,tile.Top+header,tile.Width,tile.Height-header);
            if(area.Height<8 || area.Width<8) return;
            string title=filter==PreviewViewFilter.Keys?UiText.KeysSource:UiText.StatsSource;
            var strip=new Rectangle(tile.Left+Theme.Dpi(10),tile.Top,tile.Width-Theme.Dpi(20),header);
            TextRenderer.DrawText(g,title,Theme.UiBold,strip,Theme.Text,TextFormatFlags.Left|TextFormatFlags.VerticalCenter);
            TextRenderer.DrawText(g,string.Format(UiText.SourceSize, size.Width, size.Height),Theme.UiSmall,strip,Theme.Muted,TextFormatFlags.Right|TextFormatFlags.VerticalCenter);
            var saved=g.Save();
            try {
                g.SetClip(area,CombineMode.Intersect);
                using(var bg=new SolidBrush(Color.FromArgb(32,37,53))) g.FillRectangle(bg,area);
                var fit=Math.Min(1.5f,Math.Min((area.Width-6f)/size.Width,(area.Height-6f)/size.Height));
                float z=manualZoom??fit;
                var frame=new RectangleF(area.Left+(area.Width-size.Width*z)/2+Pan.Offset.X,
                    area.Top+(area.Height-size.Height*z)/2+Pan.Offset.Y,size.Width*z,size.Height*z);
                using(var bg=new SolidBrush(Color.FromArgb(17,21,34))) g.FillRectangle(bg,frame);
                PreviewRenderer.DrawFrame(g,frame,layout,look,stats,data,time,PreviewPart.None,PreviewPart.None,true,modeName,filter);
                if(!look.Visible || (filter==PreviewViewFilter.Keys?!look.HasKeys:!stats.Visible))
                    TextRenderer.DrawText(g,UiText.HiddenSource,Theme.UiSmall,area,Color.LightGray,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
            } finally { g.Restore(saved); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            if (Width < 4 || Height < 4) return;

            bool useLive=usingLive && !loop && live!=null && live.ModeName==modeName && live.State.Held.Length==look.Keys.Length;
            if(viewFilter==PreviewViewFilter.Split) {
                g.Clear(Theme.Card);
                int gap=Theme.Dpi(8), top=(int)Math.Round((Height-gap)*.59);
                DrawStandalone(g,new Rectangle(0,0,Width,top),PreviewViewFilter.Keys,useLive?live.State:state,useLive?live.Clock:Now);
                using(var b=new SolidBrush(Theme.Line)) g.FillRectangle(b,0,top,Width,gap);
                DrawStandalone(g,new Rectangle(0,top+gap,Width,Height-top-gap),PreviewViewFilter.Stats,useLive?live.State:state,useLive?live.Clock:Now);
                return;
            }
            Color stageBg = Color.FromArgb(30, 35, 52);
            g.Clear(stageBg);

            // 细微背景网格，帮助区分透明区域与 OBS 边框
            using (Pen grid = new Pen(Color.FromArgb(40, 46, 68), 1))
            {
                for (int x = 0; x < Width; x += 24) g.DrawLine(grid, x, 0, x, Height);
                for (int y = 0; y < Height; y += 24) g.DrawLine(grid, 0, y, Width, y);
            }

            RectangleF bounds = CanvasBounds;
            using (Brush ink = new SolidBrush(Color.FromArgb(18, 22, 36)))
                g.FillRectangle(ink, bounds);

            PreviewRenderer.DrawFrame(g, bounds, Geometry, look, stats, useLive?live.State:state, useLive?live.Clock:Now, hover, selected, true, modeName, viewFilter);

            string tag = viewFilter==PreviewViewFilter.All?UiText.DragPreview:UiText.ZoomHint;
            if (selected != PreviewPart.None && viewFilter==PreviewViewFilter.All) {
                var sr=selected==PreviewPart.Keys?Geometry.Keys:Geometry.Stats;
                tag=string.Format(UiText.PreviewPosition, (selected==PreviewPart.Keys?UiText.TrailsModule:UiText.KpsStatsModule), sr.X, sr.Y);
            }
            TextRenderer.DrawText(g, tag, Theme.UiSmall, new Point(10, 6), Color.FromArgb(186, 196, 224), stageBg);
        }
    }

    static class PreviewRenderer
    {
        public sealed class Layout
        {
            public Size CanvasSize, NaturalSize;
            public RectangleF Keys, Stats;
            internal float Col, Gap, Pad, KeyY, BarH, CountH, MaxKeyH;
            internal float[] LaneX, LaneW, LaneH, LaneFont;
        }

        // Scene offsets apply only to the merged OBS source. Independent sources
        // use the same anchors as index.html and view.js.
        public static Layout MeasureSource(ModeLook m, StatsLook st, PreviewViewFilter filter, bool desktop=false)
        {
            Layout l=Measure(m,st,desktop);
            if(filter==PreviewViewFilter.Split) {
                var keysOnly=MeasureSource(m,st,PreviewViewFilter.Keys);
                var statsOnly=MeasureSource(m,st,PreviewViewFilter.Stats);
                l.Keys=keysOnly.Keys; l.Stats=statsOnly.Stats;
                l.CanvasSize=new Size(Math.Max(keysOnly.CanvasSize.Width,statsOnly.CanvasSize.Width),keysOnly.CanvasSize.Height+statsOnly.CanvasSize.Height);
                return l;
            }
            if (filter==PreviewViewFilter.All) return l;
            bool keys=filter==PreviewViewFilter.Keys;
            var part=keys ? l.Keys : l.Stats;
            int w=desktop?0:keys?m.SourceWidth:m.StatsWidth;
            if(w<=0) w=(int)Math.Ceiling(part.Width);
            int h=desktop?0:keys?m.SourceHeight:m.StatsHeight;
            if(h<=0) h=(int)Math.Ceiling(part.Height);
            l.CanvasSize=new Size(Math.Max(1,w),Math.Max(1,h));
            float align=keys && m.Align=="left" ? 0 : keys && m.Align=="right" ? 1 : .5f;
            part.X=(w-part.Width)*align;
            part.Y=h-part.Height;
            l.Keys=keys ? part : RectangleF.Empty;
            l.Stats=keys ? RectangleF.Empty : part;
            return l;
        }

        public static Layout Measure(ModeLook m, StatsLook st, bool desktop=false)
        {
            double scale = Math.Max(0.25, m.Scale);
            double col = Math.Max(8, m.Width) * scale;
            double gap = Math.Max(0, m.Gap) * scale;
            double pad = 6 * scale;
            double up = m.Bars && (m.Boxes || m.Labels || m.Counter) ? Math.Ceiling(3 * scale) : 0;
            double count = 0, maxH = 0, x = pad;
            int n = m.Keys.Length;
            float[] xs = new float[n], ws = new float[n], hs = new float[n], fonts = new float[n];
            for (int i = 0; i < n; i++)
            {
                JMap s = m.Style(i);
                double w = Math.Max(8, s == null ? m.Width : s.Num("width", m.Width)) * scale;
                double h = m.KeyHeight > 0 ? m.KeyHeight * scale : w;
                double f = m.FontSize > 0 ? m.FontSize * scale : PreviewPanel.Clamp(w * 0.46, 9, 22);
                xs[i] = (float)x; ws[i] = (float)w; hs[i] = (float)h; fonts[i] = (float)f;
                x += w + gap;
                if (m.Boxes || m.Labels) maxH = Math.Max(maxH, h);
                if (m.Counter) count = Math.Max(count, Math.Ceiling(Math.Max(8, Math.Floor(f * 0.6 + 0.5)) + 10 * scale));
            }
            double kw = Math.Ceiling(x - (n > 0 ? gap : 0) + pad);
            double kh = Math.Ceiling(m.Bars ? Math.Max(maxH + up + 40 + count, Math.Max(40, m.Height) * scale) : maxH + count);
            double fs = PreviewPanel.Clamp(st.FontScale, 0.5, 3);
            double sw = Math.Max(120, st.Width) * fs;
            double sh = (Math.Max(24, st.Height) + st.BoxHeight + (st.ShowGraph ? st.GraphHeight : 0)) * fs;
            double bars = m.Bars ? kh - maxH - up - count : 0;
            if (!m.HasKeys || (!desktop && !m.Visible)) kw = kh = 0;
            if (!desktop && (!st.Visible || !m.Visible)) sw = sh = 0;
            double sg = kh > 0 && sh > 0 ? Math.Max(0, st.Gap) : 0;
            double stack = kh + sg + sh;
            Size natural = new Size(Math.Max(1, (int)Math.Ceiling(Math.Max(kw, sw))), Math.Max(1, (int)Math.Ceiling(stack)));
            Size viewport = new Size(
                m.CanvasWidth > 0 ? (int)Math.Ceiling(m.CanvasWidth) : natural.Width,
                m.CanvasHeight > 0 ? (int)Math.Ceiling(m.CanvasHeight) : natural.Height);
            return new Layout
            {
                CanvasSize = viewport,
                NaturalSize = natural,
                Keys = new RectangleF((float)m.X, (float)m.Y, (float)kw, (float)kh),
                Stats = new RectangleF((float)st.X, (float)st.Y, (float)sw, (float)sh),
                Col = (float)col, Gap = (float)gap, Pad = (float)pad,
                KeyY = (float)(bars + up), BarH = (float)bars, CountH = (float)count, MaxKeyH = (float)maxH,
                LaneX = xs, LaneW = ws, LaneH = hs, LaneFont = fonts
            };
        }

        public static RectangleF Frame(RectangleF area, Size canvas, float? manualZoom)
        {
            float fit = Math.Max(0.05f, Math.Min(area.Width / Math.Max(1, canvas.Width), area.Height / Math.Max(1, canvas.Height)));
            float z = manualZoom.HasValue ? manualZoom.Value : Math.Min(1.5f, fit);
            float w = canvas.Width * z, h = canvas.Height * z;
            return new RectangleF(area.X + (float)Math.Floor((area.Width - w) / 2), area.Y + (float)Math.Floor((area.Height - h) / 2), w, h);
        }

        public static void Draw(Graphics g, RectangleF area, ModeLook m, StatsLook st, string modeName, PreviewState state, double clock)
        {
            Layout l = Measure(m, st);
            DrawFrame(g, Frame(area, l.CanvasSize, null), l, m, st, state, clock, PreviewPart.None, PreviewPart.None, false, modeName, PreviewViewFilter.All);
        }

        static void Border(Graphics g, RectangleF r, Color color, float width, bool dashed)
        {
            using (Pen pen = new Pen(color, width))
            {
                if (dashed) pen.DashStyle = DashStyle.Dash;
                float d = width / 2f;
                g.DrawRectangle(pen, r.X + d, r.Y + d, Math.Max(0, r.Width - width), Math.Max(0, r.Height - width));
            }
        }

        public static void DrawFrame(Graphics g, RectangleF frame, Layout l, ModeLook m, StatsLook st,
            PreviewState state, double clock, PreviewPart hover, PreviewPart selected, bool guides, string modeName, PreviewViewFilter filter, bool desktop=false)
        {
            if (frame.Width <= 0 || frame.Height <= 0) return;
            float z = frame.Width / Math.Max(1, l.CanvasSize.Width);
            GraphicsState outer = g.Save();
            try
            {
                g.SetClip(frame, CombineMode.Intersect);
                GraphicsState logical = g.Save();
                try
                {
                    if (desktop || m.Visible)
                    {
                        g.TranslateTransform(frame.X, frame.Y);
                        g.ScaleTransform(z, z);
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        if (filter != PreviewViewFilter.Stats && m.HasKeys)
                        {
                            GraphicsState layer = g.Save();
                            try
                            {
                                g.SetClip(l.Keys, CombineMode.Intersect);
                                g.TranslateTransform(l.Keys.X, l.Keys.Y);
                                DrawKeys(g, l, m, state, clock);
                            }
                            finally { g.Restore(layer); }
                        }
                        if (filter != PreviewViewFilter.Keys && (desktop || st.Visible))
                        {
                            g.SetClip(l.Stats, CombineMode.Intersect);
                            PreviewStats(g, l.Stats, st, state, modeName, m);
                        }
                    }
                }
                finally { g.Restore(logical); }

                if (guides)
                {
                    Border(g, frame, Color.FromArgb(140, 128, 124, 255), 1.5f, false);
                    PreviewPart active = selected != PreviewPart.None ? selected : hover;
                    RectangleF r = active == PreviewPart.Keys ? l.Keys : l.Stats;
                    if (m.Visible && active != PreviewPart.None && r.Width > 0 && r.Height > 0)
                    {
                        RectangleF screenRect = new RectangleF(frame.X + r.X * z, frame.Y + r.Y * z, r.Width * z, r.Height * z);
                        bool pinned = selected != PreviewPart.None;
                        Border(g, screenRect, pinned ? Color.FromArgb(245, 97, 216, 243) : Color.FromArgb(200, 140, 190, 255), pinned ? 2f : 1.5f, !pinned);
                        if (pinned)
                        {
                            string dim = string.Format(UiText.AreaSize, (active == PreviewPart.Keys ? UiText.KeysArea : UiText.StatsArea), (int)Math.Round(r.Width), (int)Math.Round(r.Height));
                            Size sz = TextRenderer.MeasureText(dim, Theme.UiSmall);
                            float bx = Math.Max(frame.X + 4, Math.Min(frame.Right - sz.Width - 10, screenRect.X));
                            float by = screenRect.Y - sz.Height - 6;
                            if (by < frame.Y + 4) by = screenRect.Bottom + 4;
                            Rectangle badge = new Rectangle((int)bx, (int)by, sz.Width + 8, sz.Height + 4);
                            using (SolidBrush bg = new SolidBrush(Color.FromArgb(220, 20, 26, 44)))
                            using (Pen bp = new Pen(Color.FromArgb(200, 97, 216, 243), 1f))
                            {
                                g.FillRectangle(bg, badge);
                                g.DrawRectangle(bp, badge);
                            }
                            TextRenderer.DrawText(g, dim, Theme.UiSmall, new Point(badge.X + 4, badge.Y + 2), Color.FromArgb(230, 245, 255));
                        }
                    }
                }
            }
            finally { g.Restore(outer); }
        }

        internal static void DrawBars(Graphics g, Layout l, ModeLook m, PreviewState state, double clock, bool down, Color? overrideColor=null)
        {
            int n = m.Keys.Length;
            float scale = (float)Math.Max(.25,m.Scale);
            float barTop = down ? l.Keys.Height - l.BarH : 0;
            double speed = Math.Max(40, m.Speed) * Math.Max(0.25, m.Scale);
            foreach (PreviewState.Stroke b in state.Bars)
            {
                int i = b.Lane;
                if (i < 0 || i >= n) continue;
                float near = b.End.HasValue ? (float)(Math.Max(0, clock - b.End.Value) * speed) : 0;
                float far = Math.Max(near + 1, (float)(Math.Max(0, clock - b.Start) * speed));
                if (near >= l.BarH) continue;
                float w = l.LaneW[i] * (float)m.Ratio;
                float edge = Math.Min(far, l.BarH);
                float y = down ? barTop + near : l.BarH - edge;
                bool seamless = m.Gap <= 0.001;
                float rx = seamless ? l.LaneX[i] - 0.4f : l.LaneX[i] + (l.LaneW[i] - w) / 2;
                float rw = seamless ? l.LaneW[i] + 0.8f : w;
                RectangleF rect = new RectangleF(rx, y, rw, edge - near);
                Color c = overrideColor??LaneColor(m.Style(i), "color", m.Bar);
                float fade = (float)Math.Min(Math.Max(0, m.Fade) * scale, far - near);
                float br = seamless ? 0f : (float)m.BarRadius * scale;
                using (GraphicsPath path = Round(rect, br))
                {
                    SmoothingMode prevSm = g.SmoothingMode;
                    if (seamless) g.SmoothingMode = SmoothingMode.None;
                    try
                    {
                        if (m.BarFade && fade > 0.001f && far - fade < edge)
                        {
                            float a = Math.Min(1, (far - edge) / fade);
                            float t = Math.Min(1, (edge - (far - fade)) / Math.Max(0.001f, edge - near));
                            Color tip = Color.FromArgb((int)(a * c.A), c);
                            PointF p = new PointF(rect.X, down ? rect.Bottom : rect.Top);
                            PointF q = new PointF(rect.X, down ? rect.Top : rect.Bottom);
                            using (LinearGradientBrush brush = new LinearGradientBrush(p, q, tip, c))
                            {
                                if (t > 0 && t < 1)
                                    brush.InterpolationColors = new ColorBlend(3) { Colors = new Color[] { tip, c, c }, Positions = new float[] { 0, t, 1 } };
                                g.FillPath(brush, path);
                            }
                        }
                        else using (Brush brush = new SolidBrush(c)) g.FillPath(brush, path);
                    }
                    finally { g.SmoothingMode = prevSm; }
                }
            }

        }

        static void DrawKeys(Graphics g, Layout l, ModeLook m, PreviewState state, double clock)
        {
            int n = m.Keys.Length;
            float scale = (float)Math.Max(0.25, m.Scale);
            if (m.Bars) DrawBars(g,l,m,state,clock,m.Down);
            using (StringFormat center = (StringFormat)StringFormat.GenericTypographic.Clone())
            using (SolidBrush brush = new SolidBrush(Color.White))
            {
                center.Alignment = StringAlignment.Center;
                center.LineAlignment = StringAlignment.Center;
                bool seamlessKeys = m.Gap <= 0.001;
                for (int i = 0; i < n; i++)
                {
                    float keyW = l.LaneW[i], keyH = l.LaneH[i], fs = l.LaneFont[i], scaleD = keyW / 35;
                    float x = l.LaneX[i], y = m.Down ? l.CountH + l.MaxKeyH - keyH : l.KeyY;
                    bool down = i < state.Held.Length && state.Held[i] != null;
                    JMap s = m.Style(i);
                    Color accent = LaneColor(s, "color", m.Bar);
                    RectangleF box = new RectangleF(x, y, keyW, keyH);
                    float r = seamlessKeys ? 0f : (float)m.KeyRadius * scale;
                    bool showIdleBox = m.BoxMode == "always";
                    bool showNowBox = showIdleBox || (m.BoxMode == "pressed" && down);
                    if (showNowBox)
                    {
                        using (GraphicsPath path = Round(box, r))
                        {
                            if (showIdleBox)
                            {
                                brush.Color = LaneColor(s, "keyColor", m.HasKey ? m.Key : Color.Transparent);
                                if (brush.Color.A > 0) g.FillPath(brush, path);
                            }
                            if (down)
                            {
                                brush.Color = LaneColor(s, "pressedColor", m.HasPressed ? m.Pressed : accent);
                                g.FillPath(brush, path);
                            }
                        }
                    }
                    float ow = m.Outline.HasValue ? (float)(m.Outline.Value * Math.Max(0.25, m.Scale))
                        : down ? Math.Max(1.5f, 2 * scaleD) : Math.Max(1, 1.2f * scaleD);
                    if (showNowBox && ow > 0 && ow < Math.Min(keyW, keyH))
                    {
                        box.Inflate(-ow / 2, -ow / 2);
                        using (GraphicsPath path = Round(box, Math.Max(0, r - ow / 2)))
                        using (Pen pen = new Pen(LaneColor(s, "borderColor",
                            m.HasBorder ? m.Border : down ? ColorUtil.Alpha(accent, 242) : Color.FromArgb(107, 255, 255, 255)), ow))
                            g.DrawPath(pen, path);
                    }
                    string text = s == null ? DisplayKey(m.Keys[i]) : s.Str("label", DisplayKey(m.Keys[i]));
                    bool special = text == "␣" || text == "," || text == "." || text == ";";
                    brush.Color = down
                        ? LaneColor(s, "pressedFontColor", m.HasPressedFont ? m.PressedFont : Color.White)
                        : LaneColor(s, "fontColor", m.HasFont ? m.Font : special ? ColorUtil.Alpha(accent, 242) : Color.FromArgb(209, 255, 255, 255));
                    bool showNowLabel = m.LabelMode == "always" || (m.LabelMode == "pressed" && down);
                    if (showNowLabel)
                    {
                        using (Font label = new Font(m.Family, fs, FontStyle.Bold, GraphicsUnit.Pixel))
                        {
                            GraphicsState saved = g.Save();
                            try
                            {
                                float sx = Math.Min(1, keyW / Math.Max(1, g.MeasureString(text, label, PointF.Empty, center).Width));
                                g.TranslateTransform(x + keyW / 2, y + keyH / 2 + 0.5f);
                                g.ScaleTransform(sx, 1);
                                g.DrawString(text, label, brush, PointF.Empty, center);
                            }
                            finally { g.Restore(saved); }
                        }
                    }
                    if (m.Counter)
                    {
                        using (Font counter = new Font(m.Family, Math.Max(8, (float)Math.Floor(fs * 0.6 + 0.5)), FontStyle.Regular, GraphicsUnit.Pixel))
                        {
                            brush.Color = down ? ColorUtil.Alpha(accent, 242) : Color.FromArgb(128, 255, 255, 255);
                            long cnt = i < state.Counts.Length ? state.Counts[i] : 0;
                            g.DrawString(FormatCount(cnt), counter, brush,
                                new PointF(x + keyW / 2, (m.Down ? 0 : l.Keys.Height - l.CountH) + l.CountH / 2), center);
                        }
                    }
                }
            }
        }

        internal static Color LaneColor(JMap s, string key, Color fallback)
        {
            return s == null ? fallback : ColorUtil.Parse(s.Get(key), fallback);
        }

        static string FormatCount(long n)
        {
            double divisor = n >= 1e9 ? 1e9 : n >= 1e6 ? 1e6 : n >= 1e4 ? 1e3 : 1;
            if (divisor == 1) return n.ToString(CultureInfo.InvariantCulture);
            return (n / divisor).ToString(n >= (divisor == 1e3 ? 100 : 10) * divisor ? "F0" : divisor == 1e3 ? "F1" : "F2", CultureInfo.InvariantCulture)
                + (divisor == 1e9 ? "B" : divisor == 1e6 ? "M" : "k");
        }

        static string FormatThousands(string s)
        {
            return Regex.IsMatch(s, @"^\d+$") ? Regex.Replace(s, @"\B(?=(\d{3})+(?!\d))", ",") : s;
        }

        internal static GraphicsPath Round(RectangleF r, float radius)
        {
            GraphicsPath p = new GraphicsPath();
            float d = Math.Min(Math.Min(r.Width, r.Height), 2 * radius);
            if (d <= 0) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        sealed class StatPart
        {
            public string Type, Value, Prefix, Suffix;
            public float Width;
            readonly List<KeyValuePair<string,float>> runs = new List<KeyValuePair<string,float>>();
            void Append(string text, Func<string,float> measure, float digit)
            {
                foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(text, "[0-9]|[^0-9]+"))
                {
                    float w = measure(m.Value), cell = m.Value[0] >= '0' && m.Value[0] <= '9' ? digit : w;
                    runs.Add(new KeyValuePair<string,float>(m.Value, Width + (cell-w)/2)); Width += cell;
                }
            }
            public void Layout(Func<string,float> measure, float digit)
            {
                Append(Prefix, measure, digit);
                float min = Type == "hold" || Type == "lastHold" ? 3*digit+measure("ms") : Type == "avg" ? 3*digit + measure(".") : Type == "peak" || Type == "kps" ? 2*digit : 0;
                if (min > 0) {
                    float w = 0;
                    foreach (char c in Value) w += c >= '0' && c <= '9' ? digit : measure(c.ToString());
                    Width += Math.Max(0,min-w);
                }
                Append(Value, measure, digit); Append(Suffix, measure, digit);
            }
            public void Draw(GraphicsPath ink, Font f, StringFormat fmt, float x)
            {
                foreach (var run in runs) ink.AddString(run.Key, f.FontFamily, (int)f.Style, f.Size, new PointF(x+run.Value,0), fmt);
            }
        }

        public static void PreviewStats(Graphics g, RectangleF r, StatsLook st, PreviewState state, string modeName, ModeLook mode)
        {
            float scale = (float)PreviewPanel.Clamp(st.FontScale, 0.5, 3);
            if (st.Bg)
            {
                using (GraphicsPath p = Round(r, 10 * scale))
                using (Brush bg = st.HasBg ? (Brush)new SolidBrush(st.BgColor) :
                    new LinearGradientBrush(r.Location, new PointF(r.Right, r.Bottom),
                        Color.FromArgb(184, 18, 22, 44), Color.FromArgb(184, 10, 13, 28)))
                    g.FillPath(bg, p);
                RectangleF inner = r;
                inner.Inflate(-0.5f, -0.5f);
                using (GraphicsPath p = Round(inner, 10 * scale))
                using (Pen pen = new Pen(ColorUtil.Alpha(st.HasAccent ? st.Accent : Color.White, 89)))
                    g.DrawPath(pen, p);
            }

            if (st.ShowKeyBoxes) {
                float h = st.BoxHeight*scale, step = Math.Min(44*scale,(r.Width-8*scale)/Math.Max(1,mode.Keys.Length));
                using (Font font = new Font("Segoe UI",12*scale,FontStyle.Bold,GraphicsUnit.Pixel))
                using (Font small = new Font("Segoe UI",10*scale,GraphicsUnit.Pixel))
                for (int i=0;i<mode.Keys.Length;i++) {
                    float x = r.X+(r.Width-step*mode.Keys.Length)/2+step*i;
                    bool held = i<state.Held.Length && state.Held[i]!=null;
                    RectangleF box = new RectangleF(x+step*.04f,r.Y+3*scale,step*.92f,h-6*scale);
                    using (GraphicsPath path = Round(box,4*scale))
                    using (Brush fill = new SolidBrush(held ? mode.Bar : Color.FromArgb(230,32,38,55))) g.FillPath(fill,path);
                    JMap style=mode.Style(i);
                    string label=DisplayKey(mode.Keys[i]);
                    if (style!=null) label=style.Str("label",label);
                    if (mode.Counter) box.Height*=.55f;
                    Gfx.Text(g,label,font,Color.White,box,StringAlignment.Center,StringAlignment.Center);
                    if (mode.Counter && i<state.Counts.Length) {
                        box.Y+=box.Height*.83f;
                        Gfx.Text(g,state.Counts[i].ToString(),small,Color.White,box,StringAlignment.Center,StringAlignment.Center);
                    }
                }
                r.Y+=h; r.Height-=h;
            }
            if (st.ShowGraph) {
                float h=st.GraphHeight*scale;
                DrawStatsGraph(g,new RectangleF(r.X,r.Bottom-h,r.Width,h),st,state,scale);
                r.Height-=h;
            }
            var parts = new List<StatPart>();
            List<Color> colors = new List<Color>();
            foreach (JMap row in st.Items)
            {
                if (!row.Bool("enabled", true)) continue;
                string type = row.Str("type", ""), label = row.Str("label", type == "elapsed" ? UiText.ShortTime : type == "hold" ? UiText.ShortHold : type == "lastHold" ? UiText.ShortTap : ""), v;
                switch (type)
                {
                    case "kps": v = state.Kps.ToString(CultureInfo.InvariantCulture); break;
                    case "peak": v = state.Peak.ToString(CultureInfo.InvariantCulture); break;
                    case "total": v = state.LiveTotal ?? state.Total.ToString(CultureInfo.InvariantCulture); break;
                    case "session": v = (state.LiveTotal == null ? state.Total : state.LiveSession).ToString(CultureInfo.InvariantCulture); break;
                    case "elapsed": v=state.ElapsedText; break;
                    case "hold": v=state.AvgHoldMs+"ms"; break;
                    case "lastHold": v=state.LastHoldMs+"ms"; break;
                    case "avg": v = state.Average(state.Clock).ToString("F1", CultureInfo.InvariantCulture); break;
                    case "mode": v = (modeName ?? "").ToUpperInvariant(); break;
                    case "text": v = ""; break;
                    default: continue;
                }
                if (type != "text" && type != "mode" && type != "avg" && row.Bool("thousands", false))
                    v = FormatThousands(v);
                if (v.Length == 0 && label.Length == 0) continue;
                bool suffix = row.Str("labelPos", "prefix") == "suffix";
                parts.Add(new StatPart { Type = type, Value = v,
                    Prefix = !suffix && v.Length > 0 && label.Length > 0 ? label + " " : "",
                    Suffix = v.Length == 0 ? label : suffix && label.Length > 0 ? " " + label : "" });
                Color? tierCol = type == "kps" ? st.ResolveKpsColor(state.Kps) : null;
                colors.Add(tierCol.HasValue ? tierCol.Value : ColorUtil.Parse(row.Get("color"), type == "kps" && st.HasAccent ? st.Accent : st.Color));
            }
            if (parts.Count == 0) return;

            using (GraphicsPath ink = new GraphicsPath())
            using (StringFormat fmt = (StringFormat)StringFormat.GenericTypographic.Clone())
            using (Pen edge = new Pen(st.Stroke, Math.Max(0.01f, (float)st.StrokeWidth * scale)))
            using (SolidBrush brush = new SolidBrush(st.Color))
            using (Font f = new Font(string.IsNullOrWhiteSpace(st.Family) ? "Segoe UI" : st.Family,
                18 * scale, st.Weight == "normal" ? FontStyle.Regular : FontStyle.Bold, GraphicsUnit.Pixel))
            {
                fmt.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
                Func<string,float> measure = t => g.MeasureString(t, f, PointF.Empty, fmt).Width;
                float digit = 0;
                for (int d=0; d<10; d++) digit = Math.Max(digit,measure(d.ToString()));
                foreach (var part in parts) part.Layout(measure,digit);
                edge.LineJoin = LineJoin.Round;
                float pad = 6 * scale;
                float align = st.Align == "left" ? 0 : st.Align == "right" ? 1 : 0.5f;

                if (st.Layout == "column")
                {
                    float lineH = f.GetHeight(g);
                    float rowGap = (float)st.ItemGap * scale;
                    float totalH = parts.Count * lineH + Math.Max(0, parts.Count - 1) * rowGap;
                    float[] widths = new float[parts.Count];
                    float maxW = 1;
                    for (int i = 0; i < parts.Count; i++)
                    {
                        widths[i] = parts[i].Width;
                        if (widths[i] > maxW) maxW = widths[i];
                    }
                    float fitC = Math.Min(1f, Math.Min((r.Width - 2 * pad) / maxW, (r.Height - 2 * pad) / Math.Max(1, totalH)));
                    float startY = r.Y + (r.Height - totalH * fitC) / 2;
                    for (int i = 0; i < parts.Count; i++)
                    {
                        GraphicsState saved = g.Save();
                        try
                        {
                            float rx = r.X + pad + align * (r.Width - 2 * pad - widths[i] * fitC);
                            float ry = startY + i * (lineH + rowGap) * fitC;
                            g.TranslateTransform(rx, ry);
                            g.ScaleTransform(fitC, fitC);
                            ink.Reset();
                            parts[i].Draw(ink,f,fmt,0);
                            brush.Color = colors[i];
                            if (st.StrokeWidth > 0) g.DrawPath(edge, ink);
                            g.FillPath(brush, ink);
                        }
                        finally { g.Restore(saved); }
                    }
                }
                else
                {
                    float x = 0, gap = (float)st.ItemGap * scale;
                    foreach (var part in parts) x += part.Width + gap;
                    GraphicsState saved = g.Save();
                    try
                    {
                        float fit = Math.Min(1, (r.Width - 2 * pad) / Math.Max(1, x - gap));
                        g.TranslateTransform(r.X + pad + align * (r.Width - 2 * pad - (x - gap) * fit), r.Y + (r.Height - f.GetHeight(g)) / 2);
                        g.ScaleTransform(fit, 1);
                        x = 0;
                        for (int i = 0; i < parts.Count; i++)
                        {
                            ink.Reset();
                            parts[i].Draw(ink,f,fmt,x);
                            brush.Color = colors[i];
                            if (st.StrokeWidth > 0) g.DrawPath(edge, ink);
                            g.FillPath(brush, ink);
                            x += parts[i].Width + gap;
                        }
                    }
                    finally { g.Restore(saved); }
                }
            }
        }

        static void DrawStatsGraph(Graphics g, RectangleF r, StatsLook st, PreviewState state, float scale)
        {
            int n=st.GraphSeconds, max=1;
            PointF[] points=new PointF[n];
            float left=r.Left+35*scale, right=r.Right-5*scale, top=r.Top+4*scale, bottom=r.Bottom-5*scale;
            for (int i=0;i<n;i++) {
                int sample=state.GraphSample!=null ? state.GraphSample(i,n) : state.Sample(i,n);
                points[i]=new PointF(left+(right-left)*i/(n-1),sample); max=Math.Max(max,sample);
            }
            for (int i=0;i<n;i++) points[i].Y=bottom-(bottom-top)*points[i].Y/max;
            Color accent=st.HasAccent ? st.Accent : Color.FromArgb(97,216,243);
            using (Brush bg=new SolidBrush(Color.FromArgb(210,14,18,36))) g.FillRectangle(bg,r);
            using (Pen grid=new Pen(Color.FromArgb(45,Color.White),scale))
                for(int i=0;i<3;i++) g.DrawLine(grid,left,top+(bottom-top)*i/2,right,top+(bottom-top)*i/2);
            using (GraphicsPath area=new GraphicsPath())
            using (Brush wash=new LinearGradientBrush(r,Color.FromArgb(100,accent),Color.FromArgb(10,accent),90f))
            using (Pen pen=new Pen(accent,2*scale)) {
                area.AddLines(points); area.AddLine(right,bottom,left,bottom); area.CloseFigure();
                g.FillPath(wash,area); g.DrawLines(pen,points);
            }
            using (Font font=new Font("Segoe UI",10*scale,GraphicsUnit.Pixel)) {
                g.DrawString(max.ToString(),font,Brushes.White,r.Left+2*scale,r.Top);
                g.DrawString(n>=120 && n%60==0 ? n/60+"m" : n+"s",font,Brushes.White,r.Left+2*scale,r.Bottom-font.GetHeight(g));
            }
        }

        static string DisplayKey(string k)
        {
            if (k == "Space" || k == " " || k == "SPACE") return "␣";
            if (k == null) return "?";
            return k.ToUpperInvariant();
        }
    }
}
