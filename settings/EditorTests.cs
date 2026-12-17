using System;
using System.Drawing;
using System.Collections.Generic;
using System.Windows.Forms;

namespace KPSOverlaySettings
{
    partial class MainForm
    {
        // ---- 供 SelfTest 使用的内部测试接口 --------------------------------
        public void SmokeClose()
        {
            Shown += delegate { BeginInvoke((Action)delegate { Close(); }); };
        }

        internal void SelectModeForTest(string name)
        {
            FlushMode();
            if (ConfigStore.Modes(store.Root).Has(name)) { LoadMode(name); RefreshModeList(name); }
        }

        internal string TestCurrentMode() { return currentMode; }
        internal bool TestPresetBindings()
        {
            foreach(string game in GameRoutes.Games) {
                string owner=GameOwner(game);
                if(owner=="") continue;
                modeList.SelectedIndex=modeKeys.IndexOf(owner);
                if(currentMode!=owner || keyRows.Count!=assigned.Count) return false;
                foreach(string id in GameRoutes.Games) {
                    bool mine=GameOwner(id)==owner;
                    if(gameChecks[id].Checked!=mine || keyRows.ContainsKey(id)!=mine) return false;
                    if(mine && keyRows[id].Keys.Controls.Count!=((object[])((JMap)Routes.Get(id)).Get("keys")).Length) return false;
                }
                SelectBindingRow(game);
                var expected=(object[])((JMap)Routes.Get(game)).Get("keys");
                if(!gameChecks[game].Checked || bound.Count!=expected.Length) { Console.WriteLine("mismatch "+game); return false; }
                for(int i=0;i<expected.Length;i++) if(bound[i]!=(string)expected[i]) return false;
            }
            string lastOwner=currentMode,lastGame=editingGame;
            if(modeKeys.Count>1) {
                modeList.SelectedIndex=(modeList.SelectedIndex+1)%modeKeys.Count;
                modeList.SelectedIndex=modeKeys.IndexOf(lastOwner);
                if(editingGame!=lastGame || caps!=keyRows[lastGame].Keys) return false;
            }
            if(!TestDesktopUndo()) return false;
            SwitchPage(2);
            if (!TestKpsRules()) return false;
            int initialPeriod=totalReset.SelectedIndex;
            if(!ConfigStore.Stats(store.Root).Has("totalReset") && initialPeriod!=1) return false;
            for(int i=0;i<totalPeriods.Length;i++) {
                totalReset.SelectedIndex=i;
                if(!Save() || ConfigStore.Stats(ConfigStore.Load(path).Root).Str("totalReset","startup")!=totalPeriods[i]) return false;
            }
            totalReset.SelectedIndex=initialPeriod;
            if(!Save()) return false;
            SwitchPage(1);
            if(!(alignBox.Parent is InputFrame) || !(gNum.Parent is InputFrame) ||
                alignBox.Parent.Height!=gNum.Parent.Height ||
                alignBox.Parent.PointToScreen(Point.Empty).X!=gNum.Parent.PointToScreen(Point.Empty).X) return false;
            alignBox.DroppedDown=true;
            if(!alignBox.DroppedDown) { Console.WriteLine("dropdown closed"); return false; }
            alignBox.DroppedDown=false;
            return TestStageTwoVisibility();
        }

        bool TestDesktopUndo()
        {
            SwitchPage(4);
            string file=OverlayForm.StatePath(path);
            int initial=backgroundKind.SelectedIndex, next=initial==0?1:0;
            int count=undo.Count;
            Color original=desktopOptions.Surface;
            Color sample=Color.FromArgb(40,44,60);
            backgroundColor.SetValue(sample,true);
            if(undo.Count!=count+1 || desktopOptions.Surface.ToArgb()!=sample.ToArgb()) return false;
            decimal width=wNum.Value;
            wNum.Value=width==35?36:35;
            if(undo.Count!=count+2) return false;
            Undo();
            if(wNum.Value!=width || desktopOptions.Surface.ToArgb()!=sample.ToArgb()) return false;
            Undo();
            if(backgroundColor.Value.Value.ToArgb()!=original.ToArgb() || desktopOptions.Surface.ToArgb()!=original.ToArgb()) return false;
            backgroundKind.SelectedIndex=next;
            if(undo.Count!=count+1 || desktopOptions.Backdrop!=next || !undoBtn.Enabled) return false;
            OverlayForm.UpdateState(file,s=>s.Set("x",123));
            decimal oldZoom=overlayZoomNum.Value;
            overlayZoomNum.Value=oldZoom==100?110:100;
            Undo();
            if(overlayZoomNum.Value!=oldZoom || backgroundKind.SelectedIndex!=next) return false;
            Undo();
            var restored=OverlayForm.ReadState(file);
            return undo.Count==count && restored.Num("x",0)==123 && ClassicOptions.Read(restored).Backdrop==initial
                && desktopOptions.Backdrop==initial && backgroundKind.SelectedIndex==initial;
        }

        internal bool TestStageTwoBinding()
        {
            var original=TestGetKeys();
            if(GameOwner("4k")!="4k" || GameOwner("7k")!="7k") return false;
            ChooseCount(7);
            if(currentMode!="4k" || TestGetKeys()!=original) return false;
            if(!gameChecks["4k"].Checked || gameChecks["7k"].Enabled) return false;
            if(OccupiedHint("5k")!=null || OccupiedHint("4k")!=null || !OccupiedHint("7k").Contains("「7k」")) return false;
            gameChecks["5k"].Checked=true;
            if(editingGame!="5k" || keyRows.Count!=2 || keyRows["4k"].Keys.Controls.Count!=4 || keyRows["5k"].Keys.Controls.Count!=5) return false;
            if(!ChangeTemplateName("night",false) || GameOwner("5k")!="night" || GameOwner("4k")!="night") return false;
            if(!ChangeTemplateName("4k",false)) return false;
            ApplyGames(new List<string>{"4k","5k","7k"});
            if(GameOwner("7k")!="7k" || GameOwner("5k")!="4k") return false;
            editingGame="5k"; LoadMode("4k");
            if(bound.Count!=5) return false;
            IntPtr originalWindow=Handle;
            WithFrozenRedraw(delegate {
                if(!Visible || Handle!=originalWindow || !ShowInTaskbar) throw new InvalidOperationException("Window hidden during edit");
            });
            keyRows["4k"].Rebind.PerformClick();
            if(editingGame!="4k" || !batchCapture) return false;
            keyRows["5k"].Rebind.PerformClick();
            if(editingGame!="5k" || !batchCapture) return false;
            foreach(char c in "QWERT") BindRecorded(c,0);
            if(TestGetKeys()!="Q,W,E,R,T") return false;
            gameChecks["5k"].Checked=false;
            if(GameOwner("5k")!="" || TestGetKeys()!=original) return false;
            ApplyGames(new List<string>{"4k","5k"});
            editingGame="5k"; LoadMode("4k");
            if(TestGetKeys()!="Q,W,E,R,T") return false;
            gameChecks["5k"].Checked=false;
            BeginCapture(0,true);
            BindRecorded('F',0); BindRecorded('D',0);
            if(recording!=2 || TestGetKeys()!=original) return false;
            CancelCapture();
            if(TestGetKeys()!=original || captureDraft.Count!=0) return false;
            BeginCapture(0,true);
            foreach(char c in "FDJK") BindRecorded(c,0);
            if(recording!=-1 || TestGetKeys()!="F,D,J,K") return false;
            Undo();
            if(TestGetKeys()!=original) return false;
            OpenPreset("19k",19);
            if(bound.Count!=19 || keyCount.Items.Count!=11) return false;
            ChooseCount(10);
            if(bound.Count!=10 || !Validator.Check(store.Root).Ok) return false;
            TestSetKeys("A,S,D,F"); ResizeKeys(7);
            if(TestGetKeys()!="A,S,D,F,Space,J,K") return false;
            ResizeKeys(2); if(TestGetKeys()!="A,S") return false;
            BeginCapture(0,true); BindRecorded('Q',0); if(recording!=1) return false;
            BindRecorded('Q',0); if(recording!=1 || bound[1]!="S") return false;
            BindRecorded('W',0); if(recording!=-1 || TestGetKeys()!="Q,W") return false;
            BeginCapture(0); CancelCapture(); if(recording!=-1 || bound[0]!="Q") return false;
            BeginCapture(0); BindRecorded('E',0); return recording==-1 && TestGetKeys()=="E,W";
        }

        internal bool TestBindingHeight() { return keyRows.Count>0 && keyRows[editingGame].Host.Height>0 && keyRows[editingGame].Host.Height<=Theme.Dpi(190); }

        internal bool TestLayoutEditing()
        {
            SelectModeForTest("4k");
            SwitchPage(1);
            visBox.Checked=true; overlayChecks["showBars"].Checked=true;
            var page=(SettingsPage)pages[1];
            // Make the viewport shorter than the content even with compact input rows.
            var previousSize=Size;
            Size=MinimumSize; Application.DoEvents();
            page.AutoScrollPosition=Point.Empty;
            preview.Focus();
            decimal oldWidth=wNum.Value;
            RoutePageWheel(page,wNum,-120);
            if(oldWidth!=wNum.Value || page.AutoScrollPosition.Y>=0) {
                Console.WriteLine("Wheel test: page "+page.ClientSize+" content "+page.DisplayRectangle+" width "+wNum.Value);
                return false;
            }
            int oldIndex=keyBoxModeBox.SelectedIndex;
            RoutePageWheel(page,keyBoxModeBox,120);
            if(oldIndex!=keyBoxModeBox.SelectedIndex) return false;
            wNum.Focus();
            int delta=oldWidth==wNum.Maximum?-120:120;
            RoutePageWheel(page,wNum,delta);
            if(wNum.Value!=oldWidth+delta/120) return false;
            preview.Focus();
            Size=previousSize; Application.DoEvents();
            laneCard.SetFolded(false); if(!laneWidth.Visible) return false;
            laneCard.SetFolded(true); if(laneWidth.Visible) return false;
            squareKeys.Checked=true; wNum.Value=34;
            var height=overlayNums["keyHeight"];
            if(height.Value!=34 || BuildModeLook(currentMode).KeyHeight!=0) return false;
            height.UpButton();
            if(squareKeys.Checked || Math.Abs(BuildModeLook(currentMode).KeyHeight-34.1)>.001) return false;
            squareKeys.Checked=true;
            SwitchPage(2); statsVisible.Checked=true;
            SwitchPage(3);
            if(mergedOutput || !keySource.Visible || !statsSource.Visible || merged.Visible || preview.ViewFilter!=PreviewViewFilter.Split) return false;
            SetOutputMode(true);
            SwitchPage(2); SwitchPage(3);
            if(!mergedOutput || keySource.Visible || !merged.Visible || !positions.Visible) return false;
            SelectArrangement(0);
            var layout=preview.Geometry;
            if(Math.Abs(layout.Keys.Left+layout.Keys.Width/2-layout.Stats.Left-layout.Stats.Width/2)>1 || layout.Stats.Y!=layout.Keys.Height+(float)sceneGap.Value) return false;
            SetOutputMode(false);
            widths[1].Value=603; heights[1].Value=443;
            if(PreviewRenderer.MeasureSource(BuildModeLook(currentMode),BuildStatsLook(),PreviewViewFilter.Keys).CanvasSize!=new Size(603,443)) return false;
            widths[2].Value=504; heights[2].Value=201;
            if(PreviewRenderer.MeasureSource(BuildModeLook(currentMode),BuildStatsLook(),PreviewViewFilter.Stats).CanvasSize!=new Size(504,201)) return false;
            SetOutputMode(true);
            widths[0].Value=1500; heights[0].Value=1300;
            DragOffset(PreviewPart.Keys,0,0); DragOffset(PreviewPart.Stats,0,0);
            if(preview.Geometry.Keys.Location!=PointF.Empty || preview.Geometry.Stats.Location!=PointF.Empty) return false;
            DragOffset(PreviewPart.Keys,25,10); DragOffset(PreviewPart.Stats,38,410);
            var bounds=ObsScene.Bounds(preview.Geometry);
            TightenCanvas();
            if(preview.CanvasSize!=Size.Ceiling(bounds.Size) || preview.Geometry.Keys.Location!=PointF.Empty ||
                preview.Geometry.Stats.Location!=new PointF(13,400)) return false;
            SelectArrangement(1);
            if(preview.Geometry.Stats.X!=preview.Geometry.Keys.Width+(float)sceneGap.Value) return false;
            SelectArrangement(0);
            return true;
        }

        internal bool TestStageTwoVisibility()
        {
            SwitchPage(1); visBox.Checked=true; overlayChecks["showBars"].Checked=true;
            keyBoxModeBox.SelectedIndex=2; labelModeBox.SelectedIndex=1; counterBox.Checked=false;
            if(BuildModeLook(currentMode).LabelMode!="pressed" || cardKeyBox.Folded) return false;
            labelModeBox.SelectedIndex=2;
            if(!cardKeyBox.Visible || !cardKeyBox.Folded) return false;
            if(!cardTrail.Visible || cardTrail.Folded) return false;
            overlayChecks["showBars"].Checked=false;
            if(!cardTrail.Visible || !cardTrail.Folded) return false;
            visBox.Checked=false;
            if(!cardOverall.Visible || !cardOverall.Folded || !cardTrail.Folded) return false;
            visBox.Checked=true; overlayChecks["showBars"].Checked=true;
            SwitchPage(2); statsVisible.Checked=true; statsGraph.Checked=true;
            if(!statsGraphCard.Visible || statsGraphCard.Folded || !graphSeconds.Visible || !graphHeight.Visible || statsGraph.Parent!=statsVisible.Parent) return false;
            statsVisible.Checked=false;
            if(!statsGraphCard.Visible || !statsGraphCard.Folded || !statsGeoCard.Folded || !statsItemsCard.Folded || !statsStyleCard.Folded) return false;
            statsVisible.Checked=true;
            if(statsGraphCard.Folded || statsGeoCard.Folded || statsItemsCard.Folded || statsStyleCard.Folded) return false;
            if (!TestRuleRow()) return false;
            statsGraph.Checked=false; if(!statsGraphCard.Visible || !statsGraphCard.Folded) return false;
            tierEnabled.Checked=false; kpsTierRows.Clear(); CommitKpsTiers(); tierEnabled.Checked=true;
            var stats=ConfigStore.Stats(store.Root); string tiers=JsonOut.ToText(stats.Get("kpsColors"));
            if(!statsTiersCard.Visible || statsTiersCard.Folded || kpsTierRows.Count!=4) return false;
            kpsTierMin.Value=7; if(kpsTierMax.Value!=12) return false;
            kpsTierMax.Value=19; kpsTierMin.Value=8; if(kpsTierMax.Value!=19) return false;
            kpsTierList.SelectedIndex=1; if(kpsTierMin.Value!=15 || kpsTierMax.Value!=22) return false;
            kpsTierMin.Value=998; if(kpsTierMax.Value!=999) return false;
            tierEnabled.Checked=false; if(!statsTiersCard.Visible || !statsTiersCard.Folded || stats.Bool("kpsColorEnabled",true) || tiers!=JsonOut.ToText(stats.Get("kpsColors"))) return false;
            SwitchPage(3); tosuEnabledCheck.Checked=true; if(!reconnectButton.Visible || !reconnectButton.Enabled) return false;
            tosuEnabledCheck.Checked=false; return reconnectButton.Visible && !reconnectButton.Enabled;
        }
        internal bool TestCapture()
        {
            OpenPreset("8k", 8);
            BeginCapture(0); BindRecorded('S', 0); if (recording != 0 || bound[0] != "A") return false;
            BindRecorded(0x10, 0x36L << 16); if (bound[0] != "RShift") return false;
            BeginCapture(1); BindRecorded(0x10, 0x2aL << 16); if (bound[1] != "LShift") return false;
            BeginCapture(2); BindRecorded(0x11, 1L << 24); if (bound[2] != "RCtrl") return false;
            BeginCapture(3); BindRecorded(0x11, 0); if (bound[3] != "LCtrl") return false;
            BeginCapture(4); BindRecorded(0x12, 0); if (bound[4] != "LAlt") return false;
            BeginCapture(5); BindRecorded(0x12, 1L << 24); if (bound[5] != "RAlt") return false;
            BeginCapture(bound.Count); CancelCapture(); if (bound.Count != 8) return false;
            BeginCapture(bound.Count); BindRecorded(0xbc, 0); if (bound.Count != 9 || bound[8] != ",") return false;
            SelectModeForTest("catch"); return bound.Contains(",");
        }
        internal void TestSetKeys(string text) { bound.Clear(); foreach (string k in text.Split(',')) bound.Add(k.Trim()); SyncBindings(); }
        internal string TestGetKeys() { return string.Join(",", bound.ToArray()); }
        internal void TestSetWidth(decimal v) { wNum.Value = v; }
        internal decimal TestGetWidth() { return wNum.Value; }
        internal void TestSetDrag(string text) { double v; xNum.Value = double.TryParse(text, out v) ? ClampNum(xNum, v) : 0m; }
        internal string TestGetDrag() { return NumText((double)xNum.Value, "0"); }
        internal void TestSetOutline(string text) { outlineBox.Text = text; OnOutlineLeave(); }
        internal string TestGetOutline() { return outlineBox.Text; }
        internal JMap TestMode(string name) { return ModeObj(name); }
        internal bool TestStatsEdit()
        {
            itemRows.Add(StatsLook.NewItem("avg")); CommitItems(itemRows.Count - 1);
            itemLabel.Text = ""; itemEnabled.Checked = false; itemColor.SetValue(Color.FromArgb(23, 45, 67), true);
            if (itemRows.Count > 1) MoveItem(-1);
            statsVisible.Checked = false; statsAlign.SelectedIndex = 2; strokeWidth.Value = 0; itemGap.Value = 23;
            StatsLook s = BuildStatsLook();
            JMap i = s.Items[itemList.SelectedIndex];
            return !s.Visible && s.Align == "right" && s.ItemGap == 23 && s.StrokeWidth == 0
                && i.Str("type", "") == "avg" && i.Str("label", "?") == "" && !i.Bool("enabled", true) && i.Str("color", "") == "#172D43";
        }
        internal bool TestPreviewKeyInput()
        {
            SelectModeForTest("4k");
            preview.ToggleLoop(false);
            preview.ResetTestCounts();
            bool hit = preview.Input('D', true);
            preview.Input('D', false);
            return hit && preview.PreviewTotal == 1;
        }
        internal bool TestHasUnsaved() { return store.Serialize() != savedSig; }
        bool TestRuleRow()
        {
            List<JMap> original = itemRows;
            int selected = itemList.SelectedIndex;
            string[] types = { "total", "avg", "peak", "session", "elapsed", "hold", "kps", "lastHold", "mode", "text" };
            ComboBox[] boxes = { totalReset, avgModeBox, peakResetBox, sessionResetBox, elapsedResetBox, holdResetBox };
            itemRows = new List<JMap>();
            foreach (string type in types) itemRows.Add(StatsLook.NewItem(type));
            FillItems(-1);
            int collapsed = statsItemsCard.Height;
            if (ruleRow.Visible) return false;
            for (int i = 0; i < types.Length; ++i)
            {
                itemList.SelectedIndex = i;
                bool hasRule = i < boxes.Length;
                if (ruleRow.Visible != hasRule || statsItemsCard.Height != collapsed +
                    (hasRule ? ruleRow.Height + ruleRow.Margin.Vertical : 0)) return false;
                for (int j = 0; j < boxes.Length; ++j)
                    if (boxes[j].Visible != (i == j)) return false;
            }
            itemRows = original;
            FillItems(selected);
            return true;
        }

        bool TestKpsRules()
        {
            JMap stats = ConfigStore.Stats(store.Root);
            int initialAvg = avgModeBox.SelectedIndex, initialPeak = peakResetBox.SelectedIndex;
            bool hasAvg = stats.Has("avgMode"), hasPeak = stats.Has("peakReset");
            int session = sessionResetBox.SelectedIndex, elapsed = elapsedResetBox.SelectedIndex, hold = holdResetBox.SelectedIndex;
            bool hasSession = stats.Has("sessionReset"), hasElapsed = stats.Has("elapsedReset"), hasHold = stats.Has("holdReset");
            FlushStats();
            if (hasSession != stats.Has("sessionReset") || hasElapsed != stats.Has("elapsedReset") ||
                hasHold != stats.Has("holdReset")) return false;
            if ((!hasAvg && (initialAvg != 0 || stats.Has("avgMode"))) ||
                (!hasPeak && (initialPeak != 0 || stats.Has("peakReset")))) return false;
            string[] averages = { "run_active", "startup_active", "startup_total" };
            string[] peaks = { "run", "startup", "daily" };
            foreach (int i in new int[] { 1, 2, 0 })
            {
                avgModeBox.SelectedIndex = i;
                peakResetBox.SelectedIndex = i;
                sessionResetBox.SelectedIndex = i;
                elapsedResetBox.SelectedIndex = i == 1 ? 1 : 0;
                holdResetBox.SelectedIndex = i == 0 ? 0 : 1;
                if (!Save()) return false;
                JMap saved = ConfigStore.Stats(ConfigStore.Load(path).Root);
                if (saved.Str("avgMode", "") != averages[i] || saved.Str("peakReset", "") != peaks[i]) return false;
                if (saved.Str("sessionReset", "") != peaks[i] || saved.Str("elapsedReset", "") != peaks[elapsedResetBox.SelectedIndex] ||
                    saved.Str("holdReset", "") != peaks[holdResetBox.SelectedIndex]) return false;
                loading = true;
                avgModeBox.SelectedIndex = peakResetBox.SelectedIndex = -1;
                sessionResetBox.SelectedIndex = elapsedResetBox.SelectedIndex = holdResetBox.SelectedIndex = -1;
                LoadStats();
                if (sessionResetBox.SelectedIndex != i || elapsedResetBox.SelectedIndex != (i == 1 ? 1 : 0) ||
                    holdResetBox.SelectedIndex != (i == 0 ? 0 : 1)) return false;
                if (avgModeBox.SelectedIndex != i || peakResetBox.SelectedIndex != i) return false;
            }
            avgModeBox.SelectedIndex = initialAvg;
            peakResetBox.SelectedIndex = initialPeak;
            sessionResetBox.SelectedIndex = session;
            elapsedResetBox.SelectedIndex = elapsed;
            holdResetBox.SelectedIndex = hold;
            return true;
        }

        internal bool TestSave() { return Save(); }
        internal string TestSerialize() { CommitAll(); return store.Serialize(); }
    }
}
