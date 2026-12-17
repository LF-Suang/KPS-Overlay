// KPS Overlay 设置编辑器自检套件
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace KPSOverlaySettings
{
    static class SelfTest
    {
        public static int Run()
        {
            try { return RunCore(); }
            catch (Exception ex)
            {
                Console.Error.WriteLine("EX " + ex.GetType().FullName + ": " + ex.Message);
                Console.Error.WriteLine(ex.StackTrace);
                return 3;
            }
        }

        public static int Verify(string configPath)
        {
            try
            {
                Application.EnableVisualStyles();
                MainForm f = new MainForm(configPath);
                string before = File.ReadAllText(configPath, new UTF8Encoding(false));
                string after = f.TestSerialize();
                MainForm f2 = new MainForm(configPath);
                f2.Dispose();
                f.Dispose();
                return CompareFiles(before, after);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("VERIFY EX " + ex.GetType().FullName + ": " + ex.Message);
                Console.Error.WriteLine(ex.StackTrace);
                return 5;
            }
        }

        static int CompareFiles(string before, string after)
        {
            JavaScriptSerializer ser = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 };
            Dictionary<string, object> a = (Dictionary<string, object>)ser.DeserializeObject(before);
            Dictionary<string, object> b = (Dictionary<string, object>)ser.DeserializeObject(after);
            List<string> diffs = new List<string>();
            Compare("", a, b, diffs);
            if (diffs.Count == 0) { Console.WriteLine("VERIFY OK: 语义等价，未知键保留"); return 0; }
            Console.WriteLine("VERIFY DIFFS (" + diffs.Count + "):");
            foreach (string d in diffs) Console.WriteLine("  " + d);
            return 4;
        }

        public static int Shot(string configPath)
        {
            try
            {
                Application.EnableVisualStyles();
                MainForm f = new MainForm(configPath);
                f.WindowState = FormWindowState.Normal;
                f.StartPosition = FormStartPosition.Manual;
                f.Location = new Point(0, 0);
                f.ClientSize = new Size(1400, 880);
                f.Show();
                DateTime until = DateTime.Now.AddMilliseconds(700);
                while (DateTime.Now < until) { Application.DoEvents(); System.Threading.Thread.Sleep(20); }
                f.Refresh();
                using (Bitmap bmp = new Bitmap(f.Width, f.Height))
                {
                    f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
                    string outPath = Path.Combine(Path.GetDirectoryName(configPath), "_shot.png");
                    bmp.Save(outPath, System.Drawing.Imaging.ImageFormat.Png);
                    Console.WriteLine("SHOT " + outPath + " " + f.Width + "x" + f.Height);
                }
                f.Hide();
                f.Dispose();
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("SHOT EX " + ex.GetType().FullName + ": " + ex.Message);
                return 8;
            }
        }

        static void CheckHistoryBounds(Control parent, Action<bool,string> check)
        {
            var siblings=new List<Control>();
            foreach(Control child in parent.Controls) {
                if(!child.Visible) continue;
                check(child.Width>0 && child.Height>0 && parent.ClientRectangle.Contains(child.Bounds) &&
                    !siblings.Exists(c=>c.Bounds.IntersectsWith(child.Bounds)), "历史布局："+child.GetType().Name+" "+child.Bounds);
                siblings.Add(child); CheckHistoryBounds(child,check);
            }
        }

        static void CheckPageBounds(Control parent, Action<bool,string> check)
        {
            var used=new List<Control>();
            foreach(Control child in parent.Controls) {
                if(!child.Visible) continue;
                var area=parent is Panel && ((Panel)parent).AutoScroll ? parent.DisplayRectangle : parent.ClientRectangle;
                if(child.Width<=0 || child.Height<=0 || !area.Contains(child.Bounds) || used.Exists(c=>c.Bounds.IntersectsWith(child.Bounds)))
                    check(false,"控件越界或重叠："+parent.GetType().Name+" "+area+" -> "+child.GetType().Name+" "+child.Text+" "+child.Bounds);
                used.Add(child);
                if(child is Panel) CheckPageBounds(child,check);
            }
        }

        public static int LayoutCheck(string configPath)
        {
            try
            {
                Application.EnableVisualStyles();
                MainForm f = new MainForm(configPath);
                f.WindowState = FormWindowState.Normal;
                f.CreateControl();
                f.ClientSize = new Size(1400, 880);
                f.PerformLayout();
                Application.DoEvents();

                int fail = 0;
                Action<bool, string> chk = delegate(bool ok, string name)
                {
                    Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
                    if (!ok) fail++;
                };
                System.Reflection.BindingFlags bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
                Control ml = typeof(MainForm).GetField("modeList", bf).GetValue(f) as Control;
                Control pv = typeof(MainForm).GetField("preview", bf).GetValue(f) as Control;
                SplitContainer sp = typeof(MainForm).GetField("mainSplit", bf).GetValue(f) as SplitContainer;
                chk(ml != null && ml.Width >= 180, "左侧模式列表宽度 " + (ml == null ? 0 : ml.Width));
                chk(sp != null && sp.Orientation == Orientation.Vertical, "中间与预览左右分栏可拖拽");
                chk(f.TestPreviewKeyInput(), "实按键盘测试命中绑定键");
                f.Show();
                chk(f.TestBindingHeight(),"键位工具栏高度");
                var switchPage=typeof(MainForm).GetMethod("SwitchPage",bf);
                var desktop=(Control)typeof(MainForm).GetField("overlayPreviewHost",bf).GetValue(f);
                var obs=(Control)typeof(MainForm).GetField("previewHost",bf).GetValue(f);
                var history=(Control)typeof(MainForm).GetField("historyPage",bf).GetValue(f);
                var pages=(Panel[])typeof(MainForm).GetField("pages",bf).GetValue(f);
                foreach(int page in new int[]{0,1,2,3,4}) {
                    switchPage.Invoke(f,new object[]{page}); Application.DoEvents();
                    chk(ml.Visible && desktop.Visible==(page==4) && obs.Visible==(page<4) && !history.Visible && pages[page].Visible && !sp.Panel2Collapsed,"互斥预览页 "+(page+1));
                    CheckPageBounds(pages[page],chk);
                    if(page==4) {
                        var saved=f.Size;
                        f.Size=f.MinimumSize;
                        Application.DoEvents();
                        CheckPageBounds(pages[page],chk);
                        f.Size=saved;
                        Application.DoEvents();
                    }
                    if(page==1 || page==2) chk((int)((PreviewPanel)pv).ViewFilter==page,"锁定预览内容 "+page);
                    if(page==3) chk(pv != null && pv.Width >= 320 && pv.Height >= 500, "全高预览区尺寸 " + (pv == null ? 0 : pv.Width) + "x" + (pv == null ? 0 : pv.Height));
                }
                f.ShowHistory(true); Application.DoEvents();
                chk(history.Visible && !ml.Visible && !sp.Visible,"历史独占工作区");
                var pills=(Button[])typeof(MainForm).GetField("pills",bf).GetValue(f);
                var picker=(DateTimePicker)typeof(MainForm).GetField("startPicker",bf).GetValue(f);
                var endPicker=(DateTimePicker)typeof(MainForm).GetField("endPicker",bf).GetValue(f);
                foreach(int i in new[]{0,4,1,2,3}) {
                    pills[i].PerformClick(); Application.DoEvents();
                    chk(picker.Visible==(i==4) && endPicker.Visible==(i==4),"日期选择器："+pills[i].Text);
                    CheckHistoryBounds(history,chk);
                }
                pills[4].PerformClick(); picker.Value=endPicker.Value; Application.DoEvents();
                var trend=(Control)typeof(MainForm).GetField("chart",bf).GetValue(f);
                chk(!trend.Visible,"单日仅显示明细");
                pills[1].PerformClick(); Application.DoEvents(); chk(trend.Visible,"多日恢复折线图");
                f.ShowHistory(false);
                var header=desktop.Controls[0]; var canvas=desktop.Controls[1];
                chk(header.Bottom<=canvas.Top && desktop.ClientRectangle.Contains(canvas.Bounds) && canvas.Height>100,
                    "悬浮窗工具栏与独立画布无重叠、无溢出");
                foreach(Control c in header.Controls) chk(header.ClientRectangle.Contains(c.Bounds),"桌面预览标题栏："+c.Text);
                var root = ConfigStore.Load(configPath).Root;
                string defaultMode = root.Str("defaultMode", "");
                string other = ConfigStore.Modes(root).Order.Find(name => name != defaultMode);
                var demoBox = (CheckBox)typeof(MainForm).GetField("desktopDemoBox", bf).GetValue(f);
                var feedField = typeof(MainForm).GetField("desktopFeed", bf);
                Func<OverlayFeed> feed = () => (OverlayFeed)feedField.GetValue(f);
                demoBox.Checked = false;
                chk(other != null, "存在非默认预设");
                if (other != null) {
                    f.SelectModeForTest(other);
                    foreach (bool demo in new bool[] { true, false }) {
                        demoBox.Checked = demo;
                        chk(feed().ModeName == other, "演示按键 " + demo + " 保持 " + other);
                    }
                    f.SelectModeForTest(defaultMode);
                    chk(feed().ModeName == defaultMode && feed().State.Held.Length == feed().Mode.Keys.Length,
                        "桌面预览立即跟随预设并同步键位数");
                    f.TestSetWidth(f.TestGetWidth() == 48m ? 49m : 48m);
                    chk(feed().Mode.Width == (double)f.TestGetWidth(), "桌面预览同步未保存的键宽");
                }
                Rectangle sb = f.RectangleToScreen(f.ClientRectangle);
                chk(sb.Width >= 1200, "客户区宽 " + sb.Width);
                Console.WriteLine(fail == 0 ? "LAYOUT OK" : "LAYOUT FAIL " + fail);
                f.Dispose();
                return fail == 0 ? 0 : 9;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("LAYOUT EX " + ex.GetType().FullName + ": " + ex.Message);
                Console.Error.WriteLine(ex.StackTrace);
                return 10;
            }
        }

        public static int RenderPreview(string configPath, string outPng)
        {
            try
            {
                ConfigStore cs = ConfigStore.Load(configPath);
                JMap modes = ConfigStore.Modes(cs.Root);
                string name = cs.Root.Str("defaultMode", modes.Count > 0 ? modes.Order[0] : "4k");
                JMap m = (modes.Get(name) as JMap) ?? new JMap();
                ModeLook ml=ModeLook.From(m);
                StatsLook sl=StatsLook.From(ConfigStore.Stats(cs.Root));
                ObsScene.Apply(cs.Root,m,ml,sl);
                using (Bitmap bmp = new Bitmap(900, 480))
                {
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                        PreviewState demo = new PreviewState(ml.Keys.Length, 0);
                        demo.Advance(1.3, true, 5);
                        PreviewRenderer.Draw(g, new RectangleF(0, 0, 900, 480), ml, sl, name, demo, 1.3);
                    }
                    bmp.Save(outPng, System.Drawing.Imaging.ImageFormat.Png);
                }
                Console.WriteLine("PREVIEW " + outPng);
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("PREVIEW EX " + ex.Message);
                return 11;
            }
        }

        public static int EditTest(string configPath)
        {
            try
            {
                Application.EnableVisualStyles();
                string tempDir=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"kp-edit-"+Guid.NewGuid().ToString("N"))).FullName;
                string tmp=Path.Combine(tempDir,"config.json");
                File.Copy(configPath, tmp, true);
                MainForm f = new MainForm(tmp);
                // Custom template names do not imply any particular game mode.
                if(f.TestMode("4k")==null || f.TestMode("7k")==null) {
                    using(f) {
                        f.Show(); Application.DoEvents();
                        if(!f.TestPresetBindings() || !f.TestSave()) { Console.WriteLine("EDIT FAIL: preset routing or fields"); return 6; }
                    }
                    if(!Validator.Check(ConfigStore.Load(tmp).Root).Ok) return 6;
                    File.Delete(tmp);
                    if(File.Exists(tmp+".bak")) File.Delete(tmp+".bak");
                    File.Delete(OverlayForm.StatePath(tmp));
                    Directory.Delete(tempDir);
                    Console.WriteLine("EDIT OK: template switching, desktop undo, field alignment, dropdown and KPS visibility");
                    return 0;
                }
                f.SelectModeForTest("4k");
                if (f.TestCurrentMode() != "4k") { Console.WriteLine("EDIT FAIL 选择模式"); return 6; }
                f.Show();
                if(!f.TestStageTwoBinding() || !f.TestStageTwoVisibility()) { Console.WriteLine("EDIT FAIL Stage 2 binding or feature visibility"); return 6; }
                if (!f.TestLayoutEditing()) { Console.WriteLine("EDIT FAIL: key height or OBS layout"); return 6; }
                if (!f.TestCapture()) { Console.WriteLine("EDIT FAIL 录键"); return 6; }
                f.SelectModeForTest("4k");
                f.TestSetKeys("D, F, J, G");
                f.TestSetWidth(48);
                f.TestSetDrag("21");
                string other = ConfigStore.Modes(ConfigStore.Load(tmp).Root).Order.Find(delegate(string name) { return name != "4k"; });
                if (other == null) { Console.WriteLine("EDIT FAIL 缺少用于切换的第二个模板"); return 6; }
                f.SelectModeForTest(other);
                if (f.TestCurrentMode() != other) { Console.WriteLine("EDIT FAIL 切换到 " + other); return 6; }
                f.SelectModeForTest("4k");
                bool keep = f.TestGetKeys().Replace(" ", "") == "D,F,J,G" && f.TestGetWidth() == 48m && f.TestGetDrag() == "21";
                if (!keep) { Console.WriteLine("EDIT FAIL 草稿丢失"); return 6; }
                if (!f.TestHasUnsaved()) { Console.WriteLine("EDIT FAIL 未标记脏"); return 6; }
                f.TestSetOutline("2.5");
                JMap mt = f.TestMode("4k");
                if (!(mt.Get("outline") is double && Math.Abs(Convert.ToDouble(mt.Get("outline")) - 2.5) < 1e-9)) return 6;
                f.TestSetOutline("off");
                if (!(mt.Get("outline") is bool && !(bool)mt.Get("outline"))) return 6;
                f.TestSetOutline("");
                if (mt.Has("outline")) return 6;
                f.TestSetOutline("3");
                if (!f.TestStatsEdit()) { Console.WriteLine("EDIT FAIL 统计项编辑"); return 6; }
                if (!f.TestSave()) { Console.WriteLine("EDIT FAIL 保存被拒"); return 6; }
                var original=f.TestMode("4k");
                if(!f.ChangeTemplateName("stage-copy",true) || JsonOut.ToText(original)!=JsonOut.ToText(f.TestMode("stage-copy"))) { Console.WriteLine("EDIT FAIL: duplicate"); return 6; }
                f.ReorderTemplate("stage-copy",0);
                if(!f.ChangeTemplateName("stage-renamed",false) || !f.TestSave()) { Console.WriteLine("EDIT FAIL: rename"); return 6; }
                if(ConfigStore.Modes(ConfigStore.Load(tmp).Root).Order[0]!="stage-renamed") { Console.WriteLine("EDIT FAIL: persist order"); return 6; }
                f.Undo(); if(!f.TestSave() || ConfigStore.Modes(ConfigStore.Load(tmp).Root).Order[0]!="stage-copy") { Console.WriteLine("EDIT FAIL: undo rename"); return 6; }
                f.Undo(); f.Undo(); if(!f.TestSave() || ConfigStore.Modes(ConfigStore.Load(tmp).Root).Has("stage-copy")) { Console.WriteLine("EDIT FAIL: undo reorder and duplicate"); return 6; }
                using(var preview=new PreviewPanel { Size=new Size(320,250) }) {
                    var wide=new ModeLook { Keys=new string[10], Width=120, CanvasWidth=400, CanvasHeight=300 };
                    preview.SetLook("10k",wide,new StatsLook()); preview.ViewFilter=PreviewViewFilter.Keys;
                    var frame=preview.CanvasBounds; var keysRect=preview.Geometry.Keys;
                    if(frame.X+keysRect.Left*preview.CurrentZoom<0 || frame.X+keysRect.Right*preview.CurrentZoom>preview.Width) { Console.WriteLine("EDIT FAIL: wide fit"); return 6; }
                    preview.StepZoom(0.3f); preview.Pan.Offset=new Point(50,20); preview.ResetViewport();
                    if(preview.ManualZoom.HasValue || preview.CanvasBounds!=frame) { Console.WriteLine("EDIT FAIL: reset viewport"); return 6; }
                }
                f.Dispose();

                ConfigStore back = ConfigStore.Load(tmp);
                JMap m = ConfigStore.Modes(back.Root).Get("4k") as JMap;
                object[] keys = m.Get("keys") as object[];
                bool ok = keys.Length == 4 && (string)keys[3] == "G"
                    && Math.Abs(m.Num("width", 0) - 48) < 1e-9
                    && Math.Abs(((JMap)m.Get("obsScene")).Num("keysX", 0) - 21) < 1e-9
                    && m.Get("outline") is double && Math.Abs(m.Num("outline", 0) - 3) < 1e-9
                    && File.Exists(tmp + ".bak");
                File.Delete(tmp);
                try { File.Delete(tmp + ".bak"); } catch { }
                Directory.Delete(tempDir);
                if (!ok) { Console.WriteLine("EDIT FAIL 落盘内容不正确"); return 6; }
                Console.WriteLine("EDIT OK: 切换保留草稿、原子保存、备份生成");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("EDIT EX " + ex.GetType().FullName + ": " + ex.Message);
                Console.Error.WriteLine(ex.StackTrace);
                return 7;
            }
        }

        static void Compare(string key, object a, object b, List<string> diffs)
        {
            if (a == null && b == null) return;
            Dictionary<string, object> da = a as Dictionary<string, object>;
            Dictionary<string, object> db = b as Dictionary<string, object>;
            if (da != null && db != null)
            {
                foreach (string k in da.Keys) if (!db.ContainsKey(k)) diffs.Add(key + "/" + k + " 丢失");
                foreach (string k in db.Keys) if (!da.ContainsKey(k)) diffs.Add(key + "/" + k + " 新增");
                foreach (string k in da.Keys) if (db.ContainsKey(k)) Compare(key + "/" + k, da[k], db[k], diffs);
                return;
            }
            object[] aa = a as object[];
            object[] ab = b as object[];
            if (aa != null && ab != null)
            {
                if (aa.Length != ab.Length) { diffs.Add(key + " 长度 " + aa.Length + "!=" + ab.Length); return; }
                for (int i = 0; i < aa.Length; i++) Compare(key + "[" + i + "]", aa[i], ab[i], diffs);
                return;
            }
            if (a is double && b is double)
            {
                if (Math.Abs((double)a - (double)b) > 1e-9) diffs.Add(key + " 数 " + a + "!=" + b);
                return;
            }
            if (!Equals(a, b)) diffs.Add(key + " 值 " + a + "!=" + b);
        }

        static int RunCore()
        {
            StringBuilder log = new StringBuilder();
            int fail = 0;
            Action<bool, string> check = (cond, name) =>
            {
                log.AppendLine((cond ? "PASS " : "FAIL ") + name);
                if (!cond) fail++;
            };

            var tiers=new JMap(); var tier=new JMap(); tier.Set("min",0); tier.Set("color","#FFFFFF"); tiers.Set("kpsColors",new object[]{tier});
            check(StatsLook.From(tiers).ResolveKpsColor(7).HasValue,"legacy preview applies tiers");
            tier.Set("max",7);
            check(StatsLook.From(tiers).ResolveKpsColor(7).HasValue && !StatsLook.From(tiers).ResolveKpsColor(8).HasValue,"inclusive tier maximum");
            tier.Set("max",null);
            check(StatsLook.From(tiers).ResolveKpsColor(1000).HasValue,"null maximum is open-ended");
            tiers.Set("kpsColorEnabled",false);
            check(!StatsLook.From(tiers).ResolveKpsColor(7).HasValue && StatsLook.From(tiers).KpsColors.Count==1,"disabled preview preserves tiers");
            var legacyHistory=DailyHistory.Parse("{\"total\":42}");
            check(legacyHistory.Lifetime==42 && legacyHistory.Days.Count==0,"legacy history");
            var daily=DailyHistory.Parse("{\"total\":\"9\",\"daily\":{\"2024-12-29\":100,\"2024-12-30\":8,\"2025-01-01\":\"12\",\"2025-01-05\":1,\"2025-02-29\":9,\"2025-01-02\":-4}}");
            var today=new DateTime(2025,1,1);
            check(daily.Days.Count==4 && daily.Lifetime==9 && daily.Count(today)==12,"daily history parsing");
            Action<string,int,int> bounds=delegate(string key,int first,int last) {
                var days=daily.Range(today,key,today.AddDays(-6),today);
                check(days.Length==last-first+1 && days[0].Key==today.AddDays(first) && days[days.Length-1].Key==today.AddDays(last),"calendar range: "+key);
            };
            bounds("today",0,0); bounds("yesterday",-1,-1); bounds("week",-2,0); bounds("last",-9,-3); bounds("month",0,0); bounds("all",-3,0); bounds("range",-6,0);
            check(daily.Range(today.AddDays(-2),"week",today,today).Length==1,"Monday starts week");
            check(daily.Range(today,"range",today,today.AddDays(-3)).Length==1,"clamp reversed custom dates");
            foreach(int n in new[]{0,1,7,60}) {
                var rows=n==0?legacyHistory.Range(today,"all",today,today):n==1?daily.Range(today,"today",today,today):n==7?daily.Range(today.AddDays(4),"week",today,today):daily.Range(today,"range",today.AddDays(-59),today);
                long peak=0; int index=0; for(int i=0;i<rows.Length;i++) if(rows[i].Value>peak){peak=rows[i].Value;index=i;}
                using(var bmp=new Bitmap(800,210)) using(var graphics=Graphics.FromImage(bmp)) MainForm.PaintTrend(graphics,new Rectangle(0,0,800,210),rows,peak,index,n-1,null);
                check(rows.Length==n,"render daily chart: "+n);
            }
            var range=daily.Range(today,"range",today.AddDays(-6),today);
            check(range.Length==7 && range[0].Key==today.AddDays(-6) && range[5].Value==0 && range[6].Value==12,"continuous daily timeline");
            string csv=Path.GetTempFileName();
            try {
                var recorded=new List<KeyValuePair<DateTime,long>>(DailyHistory.Details(range));
                check(recorded.Count==3 && recorded[0].Value==12 && recorded[1].Value==8 && recorded[2].Value==100,"positive daily details newest first");
                DailyHistory.Export(csv,range);
                var bytes=File.ReadAllBytes(csv);
                check(bytes[0]==0xef && bytes[1]==0xbb && bytes[2]==0xbf && File.ReadAllText(csv)=="日期,按下总数\r\n2025-01-01,12\r\n2024-12-30,8\r\n2024-12-29,100\r\n","Excel CSV BOM, header and positive daily details newest first");
            } finally { File.Delete(csv); }
            JMap legacyStats = new JMap(); legacyStats.Set("showPeak", false);
            StatsLook legacyLook = StatsLook.From(legacyStats);
            check(!legacyStats.Has("items") && legacyLook.Items.Count == 3 && !legacyLook.Items[1].Bool("enabled", true) && legacyLook.Items[2].Str("label", "x") == "", "legacy stats flags");

            check(!legacyLook.ShowGraph && !legacyLook.ShowKeyBoxes && legacyLook.GraphSeconds==300 && legacyLook.GraphHeight==56, "legacy KPS card extensions off");
            JMap extended = new JMap(); extended.Set("showGraph",true); extended.Set("showKeyBoxes",true);
            extended.Set("graphSeconds",900); extended.Set("graphHeight",1);
            StatsLook ext=StatsLook.From(extended);
            check(ext.GraphSeconds==600 && ext.GraphHeight==28 && PreviewRenderer.Measure(new ModeLook(),ext).Stats.Height==104, "extended KPS card clamps and height");
            var look=new ModeLook{Keys=new[]{"A","S","D","F"}, X=37,Y=99, CanvasWidth=640, CanvasHeight=480};
            ext.Height=30; ext.X=55; ext.Y=-300; ext.GraphHeight=56;
            var standalone=PreviewRenderer.MeasureSource(look,ext,PreviewViewFilter.Stats);
            check(standalone.CanvasSize==new Size(280,126) && standalone.Stats.Location==PointF.Empty,
                "stats source uses full graphics height and ignores merged offsets");
            var keySource=PreviewRenderer.MeasureSource(look,ext,PreviewViewFilter.Keys);
            check(keySource.Keys.Location==PointF.Empty && keySource.CanvasSize==Size.Ceiling(keySource.Keys.Size),
                "independent keys use intrinsic bounds");
            look.SourceWidth=400; look.SourceHeight=500; look.Align="right";
            var aligned=PreviewRenderer.MeasureSource(look,ext,PreviewViewFilter.Keys);
            check(aligned.Keys.Right==400 && aligned.Keys.Bottom==500,"custom OBS key size and bottom-right alignment");
            look.Height = 420;
            var taller = PreviewRenderer.MeasureSource(look,ext,PreviewViewFilter.Keys);
            check(taller.Keys.Bottom==aligned.Keys.Bottom && taller.Keys.Top<aligned.Keys.Top,
                "OBS keys grow upwards within the source");
            var area = new Rectangle(-1200, 20, 1200, 900);
            var original = new Rectangle(-850, 420, 300, 300);
            var grown = OverlayForm.ResizeFromBottom(original, new Size(420, 540), area);
            check(grown == new Rectangle(-910, 180, 420, 540) &&
                  OverlayForm.ResizeFromBottom(grown, original.Size, area) == original,
                  "overlay resizing keeps the bottom and horizontal center on a secondary display");
            check(OverlayForm.ResizeFromBottom(original, new Size(420, 800), area).Top == area.Top,
                  "overlay remains inside the working area when preserving the bottom would clip the top");
            var merged=PreviewRenderer.MeasureSource(look,ext,PreviewViewFilter.All);
            check(merged.Keys.X==37 && merged.Keys.Y==99 && merged.Stats.X==55 && merged.Stats.Y==-300,"merged canvas uses top-left coordinates");
            JMap colStats = new JMap(); colStats.Set("layout", "column");
            StatsLook colLook = StatsLook.From(colStats);
            check(colLook.Layout == "column", "column stats layout");

            var testGraph=new PreviewState(2,0);
            check(testGraph.Sample(299,300)==0,"empty preview has no demo data");
            testGraph.Edge(0,true,.1); testGraph.Edge(1,true,.2);
            check(testGraph.Sample(299,300)==2 && testGraph.Sample(298,300)==0,"live chord in current graph sample");
            testGraph.Advance(1.4,false,5);
            check(testGraph.Sample(298,300)==2 && testGraph.Sample(299,300)==0,"KPS samples shift during silence");
            testGraph.Advance(601.4,false,5);
            check(testGraph.Sample(298,300)==0,"stale sample expires after full window");
            check(StatsLook.From(new JMap()).ResolveKpsColor(23)==ColorUtil.Parse("#FBBF24",Color.White),"default tiers enabled");
            PreviewState pv = new PreviewState(2, 0);
            pv.Edge(0, true, 0); pv.Edge(0, true, 0.1); pv.Edge(1, true, 0.2);
            check(pv.Counts[0] == 1 && pv.Total == 2 && pv.Kps == 2 && pv.Peak == 2, "preview chord / ignore repeat");
            pv.Edge(1, false, 0.35); pv.Advance(1, false, 0.5);
            check(pv.Held[0] != null && pv.Held[1] == null && pv.Bars.Count == 1 && pv.Kps == 1, "preview hold / release");

            check(KeyNames.VkFor("Space") == 0x20, "vk Space");
            check(KeyNames.VkFor("LAlt") == 0xA4 && KeyNames.VkFor("RAlt") == 0xA5, "vk LAlt/RAlt");
            check(KeyNames.VkFor("/") == 0xBF && KeyNames.VkFor("Tab") == 0x09, "vk symbols");
            check(KeyNames.VkFor("0xba") == 0xBA, "vk hex");
            check(KeyNames.VkFor("Nope") < 0, "vk unknown");

            JMap root = new JMap();
            root.Set("defaultMode", "4k");
            root.Set("custom", "keep-me");
            JMap stats = new JMap(); stats.Set("width", 230.0); root.Set("stats", stats);
            JMap modes = new JMap();
            JMap m = new JMap(); m.Set("keys", new object[] { "D", "F", "J", "K" }); m.Set("width", 35.0); m.Set("align", "center");
            modes.Set("4k", m); root.Set("modes", modes);

            ConfigStore cs = new ConfigStore { Root = root, Path = Path.Combine(Path.GetTempPath(), "kp-selftest-" + Guid.NewGuid().ToString("N") + ".json") };
            cs.Save();
            ConfigStore back = ConfigStore.Load(cs.Path);
            check(back.Root.Str("custom", "") == "keep-me", "roundtrip unknown");
            check(Validator.Check(back.Root).Ok, "valid config passes");
            cs.Save();
            check(File.Exists(cs.Path + ".bak"), "backup created");
            m.Set("keys",new[]{" D ","F","J","K"});
            cs.Save();
            var normalized=ConfigStore.Load(cs.Path);
            var firstMode=(JMap)ConfigStore.Modes(normalized.Root).Get("4k");
            check(((object[])firstMode.Get("keys"))[0].Equals("D") && Validator.Check(normalized.Root).Ok,"normalize imported keys");
            using(var feed=new OverlayFeed(cs.Path,true)) {
                feed.SetPreviewLook("4k",look,ext);
                using(var renderer=new OverlayRenderer(feed)) {
                var options=ClassicOptions.Read(new JMap());
                check(options.Items.Count==6,"desktop defaults retain original items");
                var customMetrics=new JMap();
                customMetrics.Set("classicItems",new object[0]);
                var customOptions=ClassicOptions.Read(customMetrics);
                check(customOptions.Items.Count==0,"empty desktop list stays empty");
                foreach(string metricType in new[]{"text","elapsed","hold","lastHold","text"})
                    customOptions.Add(Array.IndexOf(ClassicOptions.Types,metricType),metricType,true);
                customOptions.Store(customMetrics);
                customOptions=ClassicOptions.Read(ConfigStore.ParseRoot(JsonOut.ToText(customMetrics)));
                check(customOptions.Items.Count==5 && customOptions.Items[1].Str("type","")=="elapsed","custom desktop list round trip");
                var metricSize=renderer.Measure(customOptions,"classic",1);
                using(var metricImage=new Bitmap(metricSize.Width,metricSize.Height)) using(var graphics=Graphics.FromImage(metricImage)) renderer.Draw(graphics,metricSize,true);
                renderer.Measure(options,"keys",1);
                check(ext.Visible,"desktop keys view leaves shared stats unchanged");
                var size=renderer.Measure(options,"stats",1);
                check(size==new Size(280,126),"desktop stats-only includes graph and key boxes");
                using(var statsBmp=new Bitmap(size.Width,size.Height)) using(var g=Graphics.FromImage(statsBmp)) renderer.Draw(g,size,true);
                var state=new JMap();
                state.Set("moduleOrder",new object[]{"graph","graph","bad","keys","metrics","bars"});
                state.Set("moduleGap",13); state.Set("showBars",true); state.Set("showMetrics",false);
                options=ClassicOptions.Read(state); options.Store(state); options=ClassicOptions.Read(state);
                size=renderer.Measure(options,"classic",1);
                check(options.Order.Count==4 && renderer.ModuleTop("graph")==9 &&
                    renderer.ModuleTop("keys")==9+options.Height+13 &&
                    renderer.ModuleTop("bars")==renderer.ModuleTop("keys")+51+13 &&
                    size.Height==renderer.ModuleTop("bars")+options.BarHeight+9,"module order and gap skip hidden items");
                using(var bmp=new Bitmap(size.Width,size.Height)) using(var g=Graphics.FromImage(bmp)) renderer.Draw(g,size,true);
                options.Backdrop=0; options.OuterBorder=false; options.Styles[1].Plate=false;
                options.Styles[1].Ink=Color.FromArgb(10,120,210); options.Styles[3].Grid=false;
                options.Store(state);
                options=ClassicOptions.Read(ConfigStore.ParseRoot(JsonOut.ToText(state)));
                check(options.Backdrop==0 && !options.Styles[1].Plate && options.Styles[1].Ink==Color.FromArgb(10,120,210)
                    && !options.Styles[3].Grid && !options.OuterBorder,"per-module appearance round trip");
                size=renderer.Measure(options,"classic",1);
                using(var bmp=new Bitmap(size.Width,size.Height)) {
                    using(var g=Graphics.FromImage(bmp)) renderer.Draw(g,size,true);
                    check(bmp.GetPixel(5,size.Height/2).A==0,"transparent overlay has no background");
                }
                options.Backdrop=1; options.BgOpacity=100; options.Surface=Color.FromArgb(51,68,85);
                using(var bmp=new Bitmap(size.Width,size.Height)) {
                    using(var g=Graphics.FromImage(bmp)) renderer.Draw(g,size,true);
                    check(bmp.GetPixel(5,size.Height/2).ToArgb()==options.Surface.ToArgb(),"solid background color");
                }
                string picture=cs.Path+".png";
                try {
                    using(var tile=new Bitmap(20,12)) {
                        using(var g=Graphics.FromImage(tile)) g.Clear(Color.Gold);
                        tile.Save(picture,System.Drawing.Imaging.ImageFormat.Png);
                    }
                    options.Backdrop=2; options.Picture=picture;
                    using(var bmp=new Bitmap(size.Width,size.Height)) {
                        using(var g=Graphics.FromImage(bmp)) renderer.Draw(g,size,true);
                        check(bmp.GetPixel(5,size.Height/2).ToArgb()==Color.Gold.ToArgb(),"background image covers overlay");
                    }
                    using(File.Open(picture,FileMode.Open,FileAccess.Read,FileShare.None)) check(true,"source file unlocked after loading");
                } finally { if(File.Exists(picture)) File.Delete(picture); }
                }
            }
            try { File.Delete(cs.Path); File.Delete(cs.Path + ".bak"); } catch { }

            Console.WriteLine(log.ToString());
            return fail == 0 ? 0 : 2;
        }
    }
}
