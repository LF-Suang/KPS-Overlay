using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace KPSOverlaySettings
{
    partial class MainForm
    {
        static readonly Color HistoryBorder=Color.FromArgb(223,229,244), Lavender=Color.FromArgb(200,197,255), Track=Color.FromArgb(231,238,254);
        static readonly string[] Presets={"week","last","month","all","range"};
        const string LifetimeTip="每日记录包含所有绑定键的按下次数。游戏累计次数只在 tosu 确认正在游玩或允许离线计数时增加，且包含启用每日记录前的次数。";
        DailyHistory history=new DailyHistory();
        KeyValuePair<DateTime,long>[] historyRows=new KeyValuePair<DateTime,long>[0];
        string preset="week", historyError;
        DateTime historyToday=DateTime.Today;
        bool historyLoaded;
        string lastStatsPath;
        DateTime lastStatsWriteUtc;
        long lastStatsLength, rangePeak;
        int peakIndex, hoverDay=-1;
        readonly Label[] values=new Label[4];
        Label peakNote, lifetimeNote, spanNote, peakBadge, detailCount;
        DateTimePicker startPicker,endPicker;
        FlowLayoutPanel dates;
        TableLayoutPanel historyLayout;
        BufferedCanvas chart;
        TableLayoutPanel tiles;
        ListView details;
        readonly Button[] pills=new Button[Presets.Length];
        static int D(int n) { return Theme.Dpi(n); }

        static Panel Card(int accent) {
            var card=new BufferedCanvas { Dock=DockStyle.Fill, Padding=new Padding(D(16),D(8),D(16),D(8)), Margin=new Padding(D(3)), BackColor=Theme.Bg };
            card.Paint+=delegate(object s,PaintEventArgs e) {
                Gfx.FillRound(e.Graphics,new Rectangle(0,0,card.Width-1,card.Height-1),D(16),Color.White,HistoryBorder,1);
                if(accent>=0) Gfx.FillRound(e.Graphics,new Rectangle(D(6),D(18),D(3),card.Height-D(36)),D(2),accent==0?Theme.Accent:Lavender,null,0);
            };
            return card;
        }
        static Label Caption(string text, Font font, Color color, DockStyle dock, int height) {
            return new Label { Text=text, Font=font, ForeColor=color, BackColor=Color.White, Dock=dock, Height=D(height), TextAlign=ContentAlignment.MiddleLeft, AutoEllipsis=true };
        }
        static DateTimePicker Picker(string name) {
            return new DateTimePicker { AccessibleName=name, Format=DateTimePickerFormat.Custom, CustomFormat="yyyy-MM-dd", Width=D(124) };
        }
        void BuildHistoryPage(Panel page) {
            var layout=historyLayout=new TableLayoutPanel { Dock=DockStyle.Fill, ColumnCount=1, RowCount=5, Margin=Padding.Empty };
            page.Controls.Add(layout);
            foreach(int h in new[]{46,0,96,270}) layout.RowStyles.Add(new RowStyle(SizeType.Absolute,D(h)));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            var toolbar=new Panel { Dock=DockStyle.Fill, Margin=new Padding(D(3),0,D(3),0) };
            layout.Controls.Add(toolbar,0,0);
            var track=Flow(); track.Padding=new Padding(D(4));
            track.Paint+=delegate(object s,PaintEventArgs e){ Gfx.FillRound(e.Graphics,track.ClientRectangle,D(18),Track,null,0); };
            toolbar.Controls.Add(track);
            string[] names={"本周","上周","本月","全部时间","自定义范围"};
            for(int i=0;i<names.Length;i++) {
                string key=Presets[i]; var b=pills[i]=new Button { Text=names[i], AccessibleName=names[i], AutoSize=false, Size=new Size(D(22+names[i].Length*15),D(30)), Margin=Padding.Empty, FlatStyle=FlatStyle.Flat, BackColor=Track, Cursor=Cursors.Hand };
                b.FlatAppearance.BorderSize=0;
                b.Paint+=delegate(object s,PaintEventArgs e){
                    bool active=preset==key; e.Graphics.Clear(Track);
                    if(active) Gfx.FillRound(e.Graphics,new Rectangle(0,0,b.Width-1,b.Height-1),D(15),Color.White,HistoryBorder,1);
                    Gfx.Text(e.Graphics,b.Text,active?Theme.UiBold:Theme.Ui,active?Theme.Accent:Theme.Muted,b.ClientRectangle,StringAlignment.Center,StringAlignment.Center);
                    if(b.Focused) ControlPaint.DrawFocusRectangle(e.Graphics,Rectangle.Inflate(b.ClientRectangle,-5,-4));
                };
                b.Click+=delegate { SelectPreset(key); }; track.Controls.Add(b);
            }
            var actions=Flow(); actions.Dock=DockStyle.Right; toolbar.Controls.Add(actions);
            var refresh=SoftButton("刷新"); refresh.Click+=delegate { RefreshHistoryView(true); };
            var export=SoftButton("导出 CSV"); export.Click+=delegate { ExportHistory(); };
            actions.Controls.AddRange(new Control[]{refresh,export});
            dates=Flow(); dates.Visible=false; layout.Controls.Add(dates,0,1);
            startPicker=Picker("开始日期"); endPicker=Picker("结束日期"); startPicker.Value=historyToday.AddDays(-6);
            dates.Controls.AddRange(new Control[]{new Label{Text="开始",AutoSize=true,Margin=new Padding(6,6,4,0)},startPicker,new Label{Text="— 结束",AutoSize=true,Margin=new Padding(4,6,4,0)},endPicker});
            startPicker.ValueChanged+=delegate { if(endPicker.Value.Date<startPicker.Value.Date) endPicker.Value=startPicker.Value; UpdateHistoryRange(); };
            endPicker.ValueChanged+=delegate { if(startPicker.Value.Date>endPicker.Value.Date) startPicker.Value=endPicker.Value; UpdateHistoryRange(); };

            tiles=new TableLayoutPanel { Dock=DockStyle.Fill, ColumnCount=4, Margin=Padding.Empty };
            tiles.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            layout.Controls.Add(tiles,0,2);
            string[] titles={"所选时段总次数","平均每天按键次数","单日最多按键次数","每日记录合计"};
            for(int i=0;i<4;i++) {
                tiles.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,25));
                var tile=Card(i); tiles.Controls.Add(tile,i,0);
                values[i]=Caption("",Theme.UiTitle,Theme.Text,DockStyle.Fill,30); tile.Controls.Add(values[i]);
                var note=Caption("",Theme.UiSmall,Theme.Muted,DockStyle.Bottom,20); tile.Controls.Add(note);
                var title=Caption(titles[i],Theme.Ui,Theme.Muted,DockStyle.Top,22); tile.Controls.Add(title);
                if(i==2) peakNote=note;
                if(i==3) { lifetimeNote=note; foreach(Control c in tile.Controls) tips.SetToolTip(c,LifetimeTip); }
            }
            var trend=Card(-1); layout.Controls.Add(trend,0,3);
            chart=new BufferedCanvas { Dock=DockStyle.Fill, BackColor=Color.White }; trend.Controls.Add(chart);
            var header=new Panel { Dock=DockStyle.Top, Height=D(30),BackColor=Color.White }; trend.Controls.Add(CaptionSpan()); trend.Controls.Add(header);
            header.Controls.Add(Caption("按键趋势",Theme.UiSection,Theme.Text,DockStyle.Fill,30));
            peakBadge=Caption("",Theme.UiBold,Theme.Accent,DockStyle.Right,30); header.Controls.Add(peakBadge);
            peakBadge.Paint+=delegate(object s,PaintEventArgs e){ Gfx.FillRound(e.Graphics,peakBadge.ClientRectangle,D(14),Theme.AccentSoft,null,0); Gfx.Text(e.Graphics,peakBadge.Text,peakBadge.Font,Theme.Accent,peakBadge.ClientRectangle,StringAlignment.Center,StringAlignment.Center); };
            chart.Paint+=delegate(object s,PaintEventArgs e){ PaintTrend(e.Graphics,chart.ClientRectangle,historyRows,rangePeak,peakIndex,hoverDay,historyError); };
            chart.MouseMove+=delegate(object s,MouseEventArgs e){ var p=Plot(chart.ClientRectangle); SetHover(historyRows.Length>0 && p.Width>0 && e.X>=p.Left && e.X<=p.Right && e.Y>=p.Top && e.Y<=p.Bottom ? (int)Math.Round((double)(e.X-p.Left)*(historyRows.Length-1)/p.Width) : -1); };
            chart.MouseLeave+=delegate { SetHover(-1); };
            var listCard=Card(-1); layout.Controls.Add(listCard,0,4);
            details=new ListView { Dock=DockStyle.Fill, View=View.Details, BorderStyle=BorderStyle.None, HeaderStyle=ColumnHeaderStyle.Nonclickable, OwnerDraw=true, FullRowSelect=true };
            listCard.Controls.Add(details); details.Columns.Add("日期"); details.Columns.Add("占最高单日的比例"); details.Columns.Add("按下总数",100,HorizontalAlignment.Right);
            details.Resize+=delegate { ResizeDetailColumns(); };
            details.DrawColumnHeader+=delegate(object s,DrawListViewColumnHeaderEventArgs e){ using(var b=new SolidBrush(Theme.Field)) e.Graphics.FillRectangle(b,e.Bounds); Gfx.Text(e.Graphics,e.Header.Text,Theme.UiSmall,Theme.Muted,Rectangle.Inflate(e.Bounds,-6,0),e.ColumnIndex==2?StringAlignment.Far:StringAlignment.Near,StringAlignment.Center); };
            details.DrawSubItem+=DrawDetail;
            var listHead=new Panel { Dock=DockStyle.Top,Height=D(34),BackColor=Color.White }; listCard.Controls.Add(listHead);
            listHead.Controls.Add(Caption("每日明细",Theme.UiSection,Theme.Text,DockStyle.Fill,34));
            detailCount=Caption("",Theme.Ui,Theme.Muted,DockStyle.Right,34); detailCount.Width=D(180); detailCount.TextAlign=ContentAlignment.MiddleRight; listHead.Controls.Add(detailCount);
            // Preserve a usable list at smaller window heights.
            layout.Resize+=delegate { UpdateTrendHeight(); };
        }
        Label CaptionSpan() { return spanNote=Caption("",Theme.UiSmall,Theme.Muted,DockStyle.Top,22); }
        void DrawDetail(object sender,DrawListViewSubItemEventArgs e) {
            var r=Rectangle.Inflate(e.Bounds,-6,0); var g=e.Graphics;
            if(e.Item.Selected) using(var b=new SolidBrush(Theme.AccentSoft)) g.FillRectangle(b,e.Bounds);
            if(e.ColumnIndex==1) {
                if(historyRows.Length==1 || rangePeak<=0) return;
                var bar=new Rectangle(r.Left,r.Top+r.Height/2-D(3),Math.Max(1,r.Width),D(6));
                Gfx.FillRound(g,bar,D(3),Theme.Field,null,0); bar.Width=Math.Max(1,(int)(bar.Width*((long)e.Item.Tag/(double)rangePeak))); Gfx.FillRound(g,bar,D(3),Theme.Accent,null,0);
            } else Gfx.Text(g,e.SubItem.Text,e.ColumnIndex==2?Theme.UiBold:Theme.Ui,Theme.Text,r,e.ColumnIndex==2?StringAlignment.Far:StringAlignment.Near,StringAlignment.Center);
            using(var pen=new Pen(HistoryBorder)) g.DrawLine(pen,e.Bounds.Left,r.Bottom-1,e.Bounds.Right,r.Bottom-1);
        }
        void SelectPreset(string key) {
            if (preset==key) return;
            WithFrozenRedraw(delegate {
                bool range=key=="range";
                historyLayout.SuspendLayout();
                try {
                    if ((preset=="range")!=range) {
                        dates.Visible=range;
                        historyLayout.RowStyles[1].Height=range?D(36):0;
                    }
                    preset=key;
                } finally { historyLayout.ResumeLayout(true); }
                foreach(var b in pills) b.Invalidate();
                UpdateHistoryRange();
            });
        }
        void RefreshHistoryView(bool force=false) {
            var file=new FileInfo(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)),"stats.json"));
            DateTime today=DateTime.Today, writeUtc=DateTime.MinValue;
            long length=-1; // missing is cacheable, but distinct from an empty file
            string error=null;
            try {
                if (file.Exists) { writeUtc=file.LastWriteTimeUtc; length=file.Length; }
                if (!force && historyLoaded && historyToday==today && lastStatsPath==file.FullName &&
                    lastStatsWriteUtc==writeUtc && lastStatsLength==length) return;
                using(var stream=new FileStream(file.FullName,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
                using(var reader=new StreamReader(stream)) history=DailyHistory.Parse(reader.ReadToEnd());
            }
            catch(FileNotFoundException) { history=new DailyHistory(); length=-1; writeUtc=DateTime.MinValue; }
            catch(Exception ex) { history=new DailyHistory(); error=ex.Message; }
            historyToday=today;
            historyError=error==null?null:"无法读取历史统计，请刷新重试。";
            tips.SetToolTip(spanNote,error);
            UpdateHistoryRange();
            lastStatsPath=file.FullName; lastStatsWriteUtc=writeUtc; lastStatsLength=length;
            historyLoaded=error==null;
        }
        void ResizeDetailColumns() {
            int w=Math.Max(3,details.ClientSize.Width-SystemInformation.VerticalScrollBarWidth-2);
            bool single=historyRows.Length==1;
            int date=single?w/2:w/4, bar=single?0:w/2;
            details.Columns[0].Width=date; details.Columns[1].Width=bar; details.Columns[2].Width=w-date-bar;
        }
        void UpdateTrendHeight() {
            bool single=historyRows.Length==1;
            tiles.Visible=chart.Parent.Visible=!single;
            historyLayout.RowStyles[2].Height=single?0:D(96);
            historyLayout.RowStyles[3].Height=single?0:Math.Min(D(280),Math.Max(D(150),historyLayout.Height-D(290)-(preset=="range"?D(36):0)));
        }
        void UpdateHistoryRange() {
            historyRows=history.Range(historyToday,preset,startPicker.Value,endPicker.Value);
            var recorded=DailyHistory.Details(historyRows).ToArray(); rangePeak=recorded.Select(r=>r.Value).DefaultIfEmpty().Max(); peakIndex=Array.FindIndex(historyRows,r=>r.Value==rangePeak);
            decimal sum=recorded.Sum(r=>(decimal)r.Value), dailySum=history.Days.Values.Sum(n=>(decimal)n);
            values[0].Text=sum.ToString("N0"); values[1].Text=(historyRows.Length==0?0:sum/historyRows.Length).ToString("N1"); values[2].Text=rangePeak.ToString("N0"); values[3].Text=dailySum.ToString("N0");
            peakNote.Text=rangePeak==0?"—":DailyHistory.DateKey(historyRows[peakIndex].Key); lifetimeNote.Text=dailySum==history.Lifetime?"":"游戏累计次数："+history.Lifetime.ToString("N0");
            spanNote.Text=historyRows.Length==0?"—":DailyHistory.DateKey(historyRows[0].Key)+" — "+DailyHistory.DateKey(historyRows[historyRows.Length-1].Key);
            peakBadge.Text=rangePeak==0?"峰值 —":String.Format("峰值 {0:N0} · {1:MM-dd}",rangePeak,historyRows[peakIndex].Key); peakBadge.Width=TextRenderer.MeasureText(peakBadge.Text,peakBadge.Font).Width+D(24);
            detailCount.Text="共 "+recorded.Length+" 天有记录";
            var rows=historyRows.Length==1?historyRows:recorded;
            details.BeginUpdate(); try { details.Items.Clear(); foreach(var r in rows) details.Items.Add(new ListViewItem(new[]{DailyHistory.DateKey(r.Key),"",r.Value.ToString("N0")}){Tag=r.Value}); } finally { details.EndUpdate(); }
            UpdateTrendHeight(); ResizeDetailColumns(); hoverDay=-1; chart.Invalidate();
        }
        void ExportHistory() {
            using(var dlg=new SaveFileDialog { Filter="CSV 文件 (*.csv)|*.csv", FileName="KPSOverlay-history-"+historyToday.ToString("yyyyMMdd")+".csv" }) {
                if(dlg.ShowDialog(this)!=DialogResult.OK) return;
                try { DailyHistory.Export(dlg.FileName,historyRows); } catch(Exception ex) { MessageBox.Show(this,ex.Message,"导出失败"); }
            }
        }
        void SetHover(int day) { if(day!=hoverDay) { hoverDay=day; chart.Invalidate(); } }
        static Rectangle Plot(Rectangle bounds) { return Rectangle.FromLTRB(D(74),D(12),bounds.Right-D(30),bounds.Bottom-D(26)); }
        internal static void PaintTrend(Graphics g,Rectangle bounds,KeyValuePair<DateTime,long>[] rows,long peak,int peakDay,int hover,string error) {
            var p=Plot(bounds); int n=rows.Length;
            if(n==0 || peak==0) { Gfx.Text(g,error??"所选时间段暂无按键记录",Theme.Ui,Theme.Muted,bounds,StringAlignment.Center,StringAlignment.Center); return; }
            if(p.Width<1 || p.Height<1) return;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            double unit=Math.Pow(10,Math.Floor(Math.Log10(Math.Max(1,peak/4.0)))); double step=Math.Ceiling(peak/4.0/unit)*unit;
            using(var grid=new Pen(Color.FromArgb(237,241,250))) for(int i=0;i<=4;i++) {
                int y=p.Bottom-i*p.Height/4; grid.DashStyle=i==0?DashStyle.Solid:DashStyle.Dash; g.DrawLine(grid,p.Left,y,p.Right,y);
                double v=i*step; string tick=v>=1e8?(v/1e8).ToString("0.##")+"亿":v>=1e4?(v/1e4).ToString("0.##")+"万":v.ToString("0");
                Gfx.Text(g,tick,Theme.UiSmall,Theme.Muted,new Rectangle(0,y-D(11),p.Left-D(7),D(22)),StringAlignment.Far,StringAlignment.Center);
            }
            Func<int,PointF> point=i=>new PointF(n==1?p.Left+p.Width/2f:p.Left+(float)((double)i*p.Width/(n-1)),p.Bottom-(float)(rows[i].Value/(4*step)*p.Height));
            using(var line=new Pen(Theme.Accent,2.5f*D(100)/100)) using(var curve=new GraphicsPath()) {
                // Horizontal Bézier handles stay between the endpoint heights, including zero days.
                if(n>1) {
                    var a=point(0); for(int i=1;i<n;i++) { var b=point(i); float dx=(b.X-a.X)/3; curve.AddBezier(a,new PointF(a.X+dx,a.Y),new PointF(b.X-dx,b.Y),b); a=b; }
                    using(var area=(GraphicsPath)curve.Clone()) using(var fill=new LinearGradientBrush(p,Color.FromArgb(56,86,76,242),Color.FromArgb(4,86,76,242),90f)) {
                        area.AddLine(a.X,a.Y,p.Right,p.Bottom); area.AddLine(p.Right,p.Bottom,p.Left,p.Bottom); area.CloseFigure(); g.FillPath(fill,area);
                    }
                    g.DrawPath(line,curve);
                }
                for(int i=0;i<n;i++) if(n<=31 || i==peakDay) { var pt=point(i); int r=D(3); g.FillEllipse(Brushes.White,pt.X-r,pt.Y-r,2*r,2*r); g.DrawEllipse(line,pt.X-r,pt.Y-r,2*r,2*r); }
            }
            int labels=Math.Min(n,Math.Min(7,Math.Max(1,p.Width/D(92))));
            for(int i=0;i<labels;i++) { int day=labels==1?0:(int)Math.Round((double)i*(n-1)/(labels-1)); int w=D(82); int x=Math.Max(0,Math.Min(bounds.Right-w,(int)point(day).X-w/2)); Gfx.Text(g,rows[day].Key.ToString(n>365?"yy-MM-dd":"MM-dd"),Theme.UiSmall,Theme.Muted,new Rectangle(x,p.Bottom+2,w,D(22)),StringAlignment.Center,StringAlignment.Center); }
            if(hover<0 || hover>=n) return;
            var h=point(hover); using(var guide=new Pen(Lavender){DashStyle=DashStyle.Dash}) g.DrawLine(guide,h.X,p.Top,h.X,p.Bottom);
            int radius=D(5); using(var b=new SolidBrush(Theme.Accent)) using(var ring=new Pen(Color.White,D(2))) { g.FillEllipse(b,h.X-radius,h.Y-radius,2*radius,2*radius); g.DrawEllipse(ring,h.X-radius,h.Y-radius,2*radius,2*radius); }
            string text=DailyHistory.DateKey(rows[hover].Key)+" 周"+"日一二三四五六"[(int)rows[hover].Key.DayOfWeek]+"\n"+rows[hover].Value.ToString("N0")+" 次";
            int width=Math.Min(p.Width,TextRenderer.MeasureText(text,Theme.Ui).Width+D(20)),height=Math.Min(p.Height,D(52));
            var box=new Rectangle(Math.Min(p.Right-width,(int)h.X+D(10)),Math.Max(p.Top,Math.Min(p.Bottom-height,(int)h.Y-height/2)),width,height);
            Gfx.FillRound(g,box,D(9),Color.FromArgb(21,28,39),null,0); Gfx.Text(g,text,Theme.Ui,Color.White,box,StringAlignment.Center,StringAlignment.Center);
        }
    }
}
