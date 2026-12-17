using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace KPSOverlaySettings
{
    partial class MainForm
    {
        Action statsVisibility;
        SectionCard statsGeoCard, statsGraphCard, statsItemsCard, statsTiersCard, statsStyleCard;
        static readonly string[] totalPeriods = { "daily", "startup", "run", "never" };
        static readonly string[] avgModes = { "run_active", "startup_active", "startup_total" };
        static readonly string[] resetPeriods = { "run", "startup", "daily" };
        static readonly string[] activePeriods = { "run", "startup" };
        ComboBox totalReset, avgModeBox, peakResetBox;
        ComboBox sessionResetBox, elapsedResetBox, holdResetBox;
        Panel ruleRow;
        Dictionary<string, ComboBox> ruleBoxes;
        CheckBox tierEnabled;


        // Page 2: 统计与自由显示
        CheckBox statsVisible, bgBox, itemEnabled, itemThousands;
        ComboBox statsLayoutBox, statsAlign, statsWeight, newTypeBox, itemLabelPosBox;
        CheckBox statsGraph, statsKeys;
        NumericUpDown graphSeconds, graphHeight;
        NumericUpDown stWNum, stHNum, stFontNum, itemGap, strokeWidth;
        TextBox itemLabel;
        ColorField stColorF, stAccentF, stBgF, strokeColorF, itemColor;
        ListBox itemList;
        List<JMap> itemRows = new List<JMap>();
        ListBox kpsTierList;
        List<JMap> kpsTierRows = new List<JMap>();
        NumericUpDown kpsTierMin, kpsTierMax;
        CheckBox kpsTierNoMax;
        ColorField kpsTierColor;
        bool syncingItem, statsReady;

        // Page 2: KPS 与统计
        void BuildPageStats(Panel page)
        {
            SectionCard cardMain = new SectionCard(UiText.DisplayContent);
            statsVisible = MakeCheck(UiText.ObsShowStats);
            bgBox = MakeCheck(UiText.StatsBackground);
            statsLayoutBox = MakeCombo(UiText.Horizontal, UiText.Vertical);
            statsLayoutBox.SelectedIndexChanged += StatsChanged;
            statsAlign = MakeCombo(UiText.Left, UiText.Center, UiText.Right);
            statsAlign.SelectedIndexChanged += StatsChanged;
            statsGraph = MakeCheck(UiText.LiveGraph);
            statsKeys = MakeCheck(UiText.StatsKeys);
            tierEnabled = MakeCheck(UiText.AutoColor);
            statsVisible.CheckedChanged += delegate { if (!loading && statsVisibility != null) statsVisibility(); StatsChanged(null, EventArgs.Empty); };
            bgBox.CheckedChanged += StatsChanged;
            statsKeys.CheckedChanged += StatsChanged;
            statsGraph.CheckedChanged += delegate { if (!loading && statsVisibility != null) statsVisibility(); StatsChanged(null, EventArgs.Empty); };
            cardMain.AddWide(statsVisible);
            cardMain.AddWide(bgBox, 0);
            cardMain.AddWide(statsKeys, 0);
            cardMain.AddWide(statsGraph, 0);
            cardMain.AddWide(tierEnabled, 0);

            var geometry = statsGeoCard = new SectionCard(UiText.Dimensions);
            var cardGraph = statsGraphCard = new SectionCard(UiText.GraphSettings);
            graphSeconds = MakeNum(15, 600, 0);
            graphHeight = MakeNum(28, 200, 0);
            cardGraph.AddPair(UiText.GraphSeconds, graphSeconds, UiText.GraphHeight, graphHeight);
            tips.SetToolTip(graphSeconds, UiText.DurationTip);
            tips.SetToolTip(graphHeight, UiText.GraphHeightTip);

            SectionCard cardItems = statsItemsCard = new SectionCard(UiText.StatItems);
            itemList = new ListBox
            {
                Height = 140,
                IntegralHeight = false,
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = Theme.Field,
                ForeColor = Theme.Text,
                Font = Theme.Ui
            };
            itemList.SelectedIndexChanged += delegate { if (!syncingItem) ShowItem(); };
            cardItems.AddWide(itemList, 0);

            FlowLayoutPanel itemOps = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Margin = Padding.Empty };
            Button upBtn = SoftButton(UiText.MoveUp), downBtn = SoftButton(UiText.MoveDown), delBtn = SoftButton(UiText.Delete);
            upBtn.Click += delegate { MoveItem(-1); };
            downBtn.Click += delegate { MoveItem(1); };
            delBtn.Click += delegate
            {
                int i = itemList.SelectedIndex;
                if (i >= 0) { itemRows.RemoveAt(i); CommitItems(Math.Min(i, itemRows.Count - 1)); }
            };
            newTypeBox = new FieldCombo { DropDownStyle = ComboBoxStyle.DropDownList, Width = Theme.Dpi(142), Font = Theme.Ui, Margin = new Padding(10, 3, 4, 0) };
            foreach (string t in StatsLook.Types) newTypeBox.Items.Add(StatsLook.TypeTitle(t));
            newTypeBox.SelectedIndex = 0;
            Button addItemBtn = PrimaryButton(UiText.Add);
            addItemBtn.Click += delegate
            {
                string type = StatsLook.Types[Math.Max(0, newTypeBox.SelectedIndex)];
                itemRows.Add(StatsLook.NewItem(type));
                CommitItems(itemRows.Count - 1);
            };
            itemOps.Controls.AddRange(new Control[] { upBtn, downBtn, delBtn, InputFrame.Wrap(newTypeBox), addItemBtn });
            cardItems.AddWide(itemOps, 6);

            itemEnabled = MakeCheck(UiText.ShowItem);
            itemThousands = MakeCheck(UiText.Thousands);
            tips.SetToolTip(itemThousands, UiText.ThousandsTip);
            itemLabel = MakeText();
            itemLabelPosBox = MakeCombo(UiText.Prefix, UiText.Suffix);
            itemColor = new ColorField();
            itemEnabled.CheckedChanged += delegate { EditStatItem("enabled"); };
            itemThousands.CheckedChanged += delegate { EditStatItem("thousands"); };
            itemLabel.TextChanged += delegate { EditStatItem("label"); };
            itemLabelPosBox.SelectedIndexChanged += delegate { EditStatItem("labelPos"); };
            itemColor.ValueChanged += delegate { EditStatItem("color"); };
            var itemFlags=Flow(); itemFlags.WrapContents=true; itemFlags.Controls.AddRange(new Control[]{itemEnabled,itemThousands}); cardItems.AddWide(itemFlags);
            cardItems.AddRow(UiText.CustomLabel, itemLabel, UiText.Optional);
            cardItems.AddRow(UiText.LabelPosition, itemLabelPosBox, "");
            cardItems.AddRow(UiText.TextColor, itemColor);

            totalReset = MakeCombo(UiText.ResetDaily, UiText.ResetOnStart, UiText.ResetOnPlay, UiText.NeverReset);
            avgModeBox = MakeCombo(UiText.AvgRunActive, UiText.AvgStartupActive, UiText.AvgStartupTotal);
            peakResetBox = MakeCombo(UiText.PeakResetRun, UiText.PeakResetStartup, UiText.PeakResetDaily);
            sessionResetBox = MakeCombo(UiText.PeakResetRun, UiText.PeakResetStartup, UiText.PeakResetDaily);
            elapsedResetBox = MakeCombo(UiText.PeakResetRun, UiText.PeakResetStartup);
            holdResetBox = MakeCombo(UiText.PeakResetRun, UiText.PeakResetStartup);
            ruleBoxes = new Dictionary<string, ComboBox> {
                { "total", totalReset }, { "avg", avgModeBox }, { "peak", peakResetBox },
                { "session", sessionResetBox }, { "elapsed", elapsedResetBox }, { "hold", holdResetBox }
            };
            ruleRow = new Panel { Visible = false, BackColor = Color.Transparent };
            foreach (ComboBox box in ruleBoxes.Values)
            {
                box.SelectedIndexChanged += StatsChanged;
                Control frame = InputFrame.Wrap(box);
                ruleRow.Height = frame.Height;
                frame.Dock = DockStyle.Fill;
                frame.Visible = false;
                ruleRow.Controls.Add(frame);
            }
            ruleRow.Controls.Add(new Label {
                Text = UiText.StatRule, Dock = DockStyle.Left, Width = Theme.Dpi(96),
                TextAlign = ContentAlignment.MiddleLeft, Font = Theme.Ui, ForeColor = Theme.Text
            });
            cardItems.AddWide(ruleRow, 0);

            SectionCard cardStyle = statsStyleCard = new SectionCard(UiText.StatsStyle);
            stWNum = MakeNum(120, 1200, 0);
            stHNum = MakeNum(24, 800, 0);
            stFontNum = MakeNum(0.5m, 3m, 2);
            itemGap = MakeNum(0, 1000, 1);
            statsWeight = MakeCombo(UiText.Bold, UiText.Regular);
            statsWeight.SelectedIndexChanged += StatsChanged;
            strokeWidth = MakeNum(0, 6, 1);
            strokeColorF = MakeColor();
            stColorF = MakeColor();
            stAccentF = MakeColor();
            stBgF = MakeColor();
            geometry.AddPair(UiText.StatsWidth, stWNum, UiText.StatsHeight, stHNum);
            geometry.AddPair(UiText.FontScale, stFontNum, UiText.ItemGap, itemGap);
            geometry.AddPair(UiText.Orientation, statsLayoutBox, UiText.TextAlign, statsAlign);

            cardStyle.AddRow(UiText.FontWeight, statsWeight, "");
            cardStyle.AddPair(UiText.StrokeWidth, strokeWidth, UiText.StrokeColor, strokeColorF);
            cardStyle.AddPair(UiText.DefaultTextColor, stColorF, UiText.KpsAccent, stAccentF);
            cardStyle.AddRow(UiText.BackgroundColor, stBgF, "");

            SectionCard cardTiers = statsTiersCard = new SectionCard(UiText.ColorTiers);
            kpsTierList = new ListBox
            {
                Height = Theme.Dpi(122),
                IntegralHeight = false,
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = Theme.Field,
                ForeColor = Theme.Text,
                Font = Theme.Ui, DrawMode=DrawMode.OwnerDrawFixed, ItemHeight=Theme.Dpi(29)
            };
            kpsTierList.DrawItem+=delegate(object sender,DrawItemEventArgs e) {
                if(e.Index<0 || e.Index>=kpsTierRows.Count) return;
                bool selected=(e.State&DrawItemState.Selected)!=0;
                using(var bg=new SolidBrush(selected?Theme.AccentSoft:Theme.Card)) e.Graphics.FillRectangle(bg,e.Bounds);
                var chip=new Rectangle(Theme.Dpi(10),e.Bounds.Top+Theme.Dpi(6),Theme.Dpi(38),Theme.Dpi(17));
                Gfx.FillRound(e.Graphics,chip,Theme.Dpi(4),ColorUtil.Parse(kpsTierRows[e.Index].Get("color"),Theme.Accent),Color.Silver,1);
                var rect=e.Bounds; rect.X=chip.Right+Theme.Dpi(10);
                TextRenderer.DrawText(e.Graphics,kpsTierList.Items[e.Index].ToString(),selected?Theme.UiBold:Theme.Ui,rect,
                    selected?Theme.AccentDark:Theme.Text,TextFormatFlags.VerticalCenter|TextFormatFlags.Left);
            };
            bool settingRange=false, maxEdited=false;
            kpsTierList.SelectedIndexChanged += delegate
            {
                int idx = kpsTierList.SelectedIndex;
                maxEdited=false;
                if (idx >= 0 && idx < kpsTierRows.Count)
                {
                    settingRange=true;
                    int min=(int)ClampD(kpsTierRows[idx].Num("min", 0), 0, 999);
                    bool inf=TierIsInfinite(idx);
                    kpsTierMin.Value = min;
                    kpsTierNoMax.Checked = inf;
                    kpsTierMax.Enabled = !inf;
                    kpsTierMax.Value = inf ? Math.Min(999, min + 5) : (decimal)ClampD(TierEffectiveMax(idx), 0, 999);
                    settingRange=false;
                    SetColorField(kpsTierColor, kpsTierRows[idx].Get("color"));
                }
            };
            cardTiers.AddWide(kpsTierList, 0);
            kpsTierMin = MakeNum(0, 999, 0,false);
            kpsTierMax = MakeNum(0, 999, 0,false);
            kpsTierMax.Value=5;
            kpsTierNoMax = MakeCheck(UiText.TierInfinite);
            kpsTierNoMax.CheckedChanged += delegate {
                kpsTierMax.Enabled = !kpsTierNoMax.Checked;
                if(!settingRange) maxEdited=true;
            };
            kpsTierMax.ValueChanged+=delegate { if(!settingRange) maxEdited=true; };
            kpsTierMin.ValueChanged+=delegate {
                if(settingRange || maxEdited || kpsTierNoMax.Checked) return;
                settingRange=true;
                kpsTierMax.Value=Math.Min(999,kpsTierMin.Value+5);
                settingRange=false;
            };
            kpsTierColor = new ColorField();
            cardTiers.AddPair(UiText.ThresholdMin, kpsTierMin, UiText.ThresholdMax, kpsTierMax);
            cardTiers.AddWide(kpsTierNoMax, 0);
            cardTiers.AddRow(UiText.TierColor, kpsTierColor);
            FlowLayoutPanel tierOps = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Margin = Padding.Empty };
            Button addTierBtn = PrimaryButton(UiText.SaveRule);
            Button delTierBtn = SoftButton(UiText.DeleteRule);
            Button presetTierBtn = SoftButton(UiText.ResetRules);
            Button clearTierBtn = SoftButton(UiText.ClearRules);
            addTierBtn.Click += delegate
            {
                double minVal = (double)kpsTierMin.Value;
                Color col = kpsTierColor.Value ?? Theme.Accent;
                JMap existing = kpsTierRows.Find(delegate(JMap r) { return Math.Abs(r.Num("min", -1) - minVal) < 1e-6; });
                if (existing == null) { existing = new JMap(); kpsTierRows.Add(existing); }
                existing.Set("min", minVal);
                if (kpsTierNoMax.Checked) existing.Remove("max");
                else existing.Set("max", Math.Max(minVal, (double)kpsTierMax.Value));
                existing.Set("color", ColorUtil.Hex(col));
                CommitKpsTiers();
                kpsTierList.SelectedIndex=kpsTierRows.IndexOf(existing);
            };
            delTierBtn.Click += delegate
            {
                int idx = kpsTierList.SelectedIndex;
                if (idx >= 0 && idx < kpsTierRows.Count) { kpsTierRows.RemoveAt(idx); CommitKpsTiers(); }
            };
            Action preset = delegate
            {
                kpsTierRows.Clear();
                kpsTierRows.AddRange(StatsLook.DefaultTiers());
                CommitKpsTiers();
            };
            presetTierBtn.Click+=delegate { preset(); };
            tierEnabled.CheckedChanged+=delegate {
                if(loading) return;
                ConfigStore.Stats(store.Root).Set("kpsColorEnabled",tierEnabled.Checked);
                if(tierEnabled.Checked && kpsTierRows.Count==0) preset();
                if(statsVisibility!=null) statsVisibility();
                StatsChanged(null,EventArgs.Empty);
            };
            clearTierBtn.Click += delegate { kpsTierRows.Clear(); CommitKpsTiers(); };
            tierOps.Controls.AddRange(new Control[] { addTierBtn, delTierBtn, presetTierBtn, clearTierBtn });
            cardTiers.AddWide(tierOps, 4);

            geometry.AllowFolding(false);
            cardGraph.AllowFolding(false);
            cardItems.AllowFolding(false);
            cardTiers.AllowFolding(false);
            cardStyle.AllowFolding(false);
            statsVisibility=delegate {
                bool on = statsVisible.Checked;
                geometry.SetFolded(!on);
                cardGraph.SetFolded(!(on && statsGraph.Checked));
                cardItems.SetFolded(!on);
                cardTiers.SetFolded(!(on && tierEnabled.Checked));
                cardStyle.SetFolded(!on);
            };
            AddCards(page, cardMain, geometry, cardGraph, cardItems, cardTiers, cardStyle);
        }

        // ---- 统计项编辑 ----------------------------------------------------
        void StatsChanged(object sender, EventArgs e)
        {
            if (!loading && statsReady) { MarkDirty(); RefreshPreview(); }
        }

        static string RowCaption(JMap row)
        {
            string on = row.Bool("enabled", true) ? "✓ " : "○ ";
            string type = StatsLook.TypeTitle(row.Str("type", "?"));
            string lbl = row.Str("label", "");
            string extra = "";
            if (row.Str("labelPos", "prefix") == "suffix") extra += UiText.SuffixNote;
            if (row.Bool("thousands", false)) extra += UiText.ThousandsNote;
            return on + type + (lbl.Length > 0 ? string.Format(UiText.LabelSummary, lbl) : UiText.NumberOnly) + extra;
        }

        void FillItems(int index)
        {
            syncingItem = true;
            try
            {
                itemList.Items.Clear();
                foreach (JMap row in itemRows) itemList.Items.Add(RowCaption(row));
                if (index >= 0 && index < itemList.Items.Count) itemList.SelectedIndex = index;
            }
            finally { syncingItem = false; }
            ShowItem();
        }

        void ShowItem()
        {
            int i = itemList.SelectedIndex;
            syncingItem = true;
            try
            {
                bool has = i >= 0 && i < itemRows.Count;
                JMap row = has ? itemRows[i] : new JMap();
                string type = row.Str("type", "");
                ComboBox rule;
                ruleBoxes.TryGetValue(type, out rule);
                foreach (ComboBox box in ruleBoxes.Values) box.Parent.Visible = box == rule;
                ruleRow.Visible = rule != null;
                itemEnabled.Enabled = itemLabel.Enabled = itemColor.Enabled = has;
                itemLabelPosBox.Enabled = has && type != "text";
                itemThousands.Enabled = has && (type == "kps" || type == "peak" || type == "total" || type == "session");
                itemEnabled.Checked = has && row.Bool("enabled", true);
                itemThousands.Checked = has && row.Bool("thousands", false);
                itemLabel.Text = row.Str("label", "");
                itemLabelPosBox.SelectedIndex = row.Str("labelPos", "prefix") == "suffix" ? 1 : 0;
                SetColorField(itemColor, row.Get("color"));
            }
            finally { syncingItem = false; }
        }

        void SaveItems()
        {
            ConfigStore.Stats(store.Root).Set("items", itemRows.ToArray());
            MarkDirty();
            RefreshPreview();
        }

        void CommitItems(int index) { FillItems(index); SaveItems(); }

        void MoveItem(int delta)
        {
            int i = itemList.SelectedIndex, j = i + delta;
            if (i < 0 || j < 0 || j >= itemRows.Count) return;
            JMap row = itemRows[i];
            itemRows.RemoveAt(i);
            itemRows.Insert(j, row);
            CommitItems(j);
        }

        void EditStatItem(string key)
        {
            int i = itemList.SelectedIndex;
            if (loading || syncingItem || i < 0 || i >= itemRows.Count) return;
            JMap row = itemRows[i];
            if (key == "enabled") row.Set("enabled", itemEnabled.Checked);
            else if (key == "label") row.Set("label", itemLabel.Text);
            else if (key == "thousands") { if (itemThousands.Checked) row.Set("thousands", true); else row.Remove("thousands"); }
            else if (key == "labelPos") { if (itemLabelPosBox.SelectedIndex == 1) row.Set("labelPos", "suffix"); else row.Remove("labelPos"); }
            else SetOrRemoveColor(row, "color", itemColor);

            syncingItem = true;
            try { itemList.Items[i] = RowCaption(row); }
            finally { syncingItem = false; }
            SaveItems();
        }

        bool TierIsInfinite(int idx)
        {
            JMap row = kpsTierRows[idx];
            if (row.Has("max")) return row.Num("max", 999) >= 999;
            return idx + 1 >= kpsTierRows.Count;
        }

        int TierEffectiveMax(int idx)
        {
            JMap row = kpsTierRows[idx];
            int min = (int)row.Num("min", 0);
            if (row.Has("max")) return Math.Max(min, (int)row.Num("max", min));
            if (idx + 1 < kpsTierRows.Count) return Math.Max(min, (int)kpsTierRows[idx + 1].Num("min", min + 5) - 1);
            return Math.Min(999, min + 5);
        }

        void FillKpsTiers()
        {
            if (kpsTierList == null) return;
            kpsTierRows.Sort(delegate(JMap a, JMap b) { return a.Num("min", 0).CompareTo(b.Num("min", 0)); });
            kpsTierList.Items.Clear();
            for(int i=0;i<kpsTierRows.Count;i++) {
                int min=(int)kpsTierRows[i].Num("min",0);
                kpsTierList.Items.Add(TierIsInfinite(i) ? string.Format(UiText.TierRangeInfinite,min) : string.Format(UiText.TierRange,min,TierEffectiveMax(i)));
            }
            if(kpsTierList.Items.Count>0) kpsTierList.SelectedIndex=0;
        }

        void CommitKpsTiers()
        {
            FillKpsTiers();
            JMap s = ConfigStore.Stats(store.Root);
            s.Set("kpsColors", kpsTierRows.ToArray());
            MarkDirty();
            RefreshPreview();
        }

        void LoadStats()
        {
            JMap s = ConfigStore.Stats(store.Root);
            loading = true;
            StatsLook look = StatsLook.From(s);
            int period=Array.IndexOf(totalPeriods,s.Str("totalReset","startup"));
            totalReset.SelectedIndex=period<0 ? 1 : period;
            avgModeBox.SelectedIndex = Math.Max(0, Array.IndexOf(avgModes, s.Str("avgMode", "")));
            peakResetBox.SelectedIndex = Math.Max(0, Array.IndexOf(resetPeriods, s.Str("peakReset", "")));
            sessionResetBox.SelectedIndex = Math.Max(0, Array.IndexOf(resetPeriods, s.Str("sessionReset", "")));
            elapsedResetBox.SelectedIndex = Math.Max(0, Array.IndexOf(activePeriods, s.Str("elapsedReset", "")));
            holdResetBox.SelectedIndex = Math.Max(0, Array.IndexOf(activePeriods, s.Str("holdReset", "")));
            statsGraph.Checked = look.ShowGraph; statsKeys.Checked = look.ShowKeyBoxes;
            graphSeconds.Value = look.GraphSeconds; graphHeight.Value = look.GraphHeight;
            stWNum.Value = (decimal)ClampD(s.Num("width", 280), 120, 1200);
            stHNum.Value = (decimal)ClampD(s.Num("height", 36), 24, 800);
            stFontNum.Value = (decimal)ClampD(s.Num("fontScale", 1), 0.5, 3);
            statsVisible.Checked = s.Bool("visible", true);
            bgBox.Checked = s.Bool("bg", false);
            statsLayoutBox.SelectedIndex = s.Str("layout", "row") == "column" ? 1 : 0;
            itemGap.Value = (decimal)ClampD(s.Num("itemGap", 18), 0, 1000);
            strokeWidth.Value = (decimal)ClampD(s.Num("strokeWidth", 2.5), 0, 6);
            string al = s.Str("align", "center");
            statsAlign.SelectedIndex = al == "left" ? 0 : al == "right" ? 2 : 1;
            statsWeight.SelectedIndex = s.Str("fontWeight", "bold") == "normal" ? 1 : 0;
            SetColorField(strokeColorF, s.Get("strokeColor"));
            itemRows = StatsLook.ReadItems(s);
            FillItems(itemRows.Count == 0 ? -1 : 0);
            tierEnabled.Checked=look.KpsColorEnabled;
            kpsTierRows = StatsLook.ReadKpsColors(s);
            statsVisibility();
            FillKpsTiers();
            SetColorField(stColorF, s.Get("color"));
            SetColorField(stAccentF, s.Get("accent"));
            SetColorField(stBgF, s.Get("bgColor"));
            if (tosuEnabledCheck != null) tosuEnabledCheck.Checked = store.Root.Bool("tosuEnabled", true);
            statsReady = true;
            loading = false;
            RefreshPreview(false,false);
        }

        // tosuEnabled 缺省为 true；仅在用户关闭过或字段已存在时才显式写入，保证向后兼容
        void WriteTosuEnabled()
        {
            if (tosuEnabledCheck == null) return;
            if (store.Root.Has("tosuEnabled") || !tosuEnabledCheck.Checked)
                store.Root.Set("tosuEnabled", tosuEnabledCheck.Checked);
        }

        static void WriteStatRule(JMap stats, string key, ComboBox box, string[] values, int defaultIndex = 0)
        {
            int index = box.SelectedIndex;
            if (index >= 0 && (stats.Has(key) || index != defaultIndex)) stats.Set(key, values[index]);
        }

        void FlushStats()
        {
            if (loading || !statsReady) return;
            JMap s = ConfigStore.Stats(store.Root);
            WriteStatRule(s, "totalReset", totalReset, totalPeriods, 1);
            WriteStatRule(s, "avgMode", avgModeBox, avgModes);
            WriteStatRule(s, "peakReset", peakResetBox, resetPeriods);
            WriteStatRule(s, "sessionReset", sessionResetBox, resetPeriods);
            WriteStatRule(s, "elapsedReset", elapsedResetBox, activePeriods);
            WriteStatRule(s, "holdReset", holdResetBox, activePeriods);
            if (s.Has("showGraph") || statsGraph.Checked) s.Set("showGraph", statsGraph.Checked);
            if (s.Has("showKeyBoxes") || statsKeys.Checked) s.Set("showKeyBoxes", statsKeys.Checked);
            if (s.Has("graphSeconds") || graphSeconds.Value != 300) s.Set("graphSeconds", (int)graphSeconds.Value);
            if (s.Has("graphHeight") || graphHeight.Value != 56) s.Set("graphHeight", (int)graphHeight.Value);
            s.Set("width", (double)stWNum.Value);
            s.Set("height", (double)stHNum.Value);
            s.Set("fontScale", (double)stFontNum.Value);
            if (s.Has("visible") || !statsVisible.Checked) s.Set("visible", statsVisible.Checked);
            if (s.Has("layout") || statsLayoutBox.SelectedIndex == 1) s.Set("layout", statsLayoutBox.SelectedIndex == 1 ? "column" : "row");
            SetOrRemoveOptional(s, "itemGap", (double)itemGap.Value, 18);
            SetOrRemoveOptional(s, "strokeWidth", (double)strokeWidth.Value, 2.5);
            string[] aligns = { "left", "center", "right" };
            string al = aligns[Math.Max(0, Math.Min(2, statsAlign.SelectedIndex))];
            if (s.Has("align") || al != "center") s.Set("align", al);
            string wt = statsWeight.SelectedIndex == 1 ? "normal" : "bold";
            if (s.Has("fontWeight") || wt != "bold") s.Set("fontWeight", wt);
            SetOrRemoveColor(s, "strokeColor", strokeColorF);
            s.Set("bg", bgBox.Checked);
            SetOrRemoveColor(s, "color", stColorF);
            SetOrRemoveColor(s, "accent", stAccentF);
            SetOrRemoveColor(s, "bgColor", stBgF);
            WriteTosuEnabled();
        }
    }
}
