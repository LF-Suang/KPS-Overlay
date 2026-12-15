using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace KPSOverlaySettings
{
    partial class MainForm
    {
        Action statsVisibility;
        static readonly string[] totalPeriods = { "daily", "startup", "run", "never" };
        ComboBox totalReset;
        CheckBox tierEnabled;


        // Page 2: 统计与自由显示
        CheckBox statsVisible, bgBox, itemEnabled, itemThousands;
        ComboBox statsLayoutBox, statsAlign, statsWeight, newTypeBox, itemLabelPosBox;
        CheckBox statsGraph, statsKeys;
        NumericUpDown graphSeconds, graphHeight;
        NumericUpDown stWNum, stHNum, stFontNum, itemGap, strokeWidth;
        TextBox fontFamily, itemLabel;
        ColorField stColorF, stAccentF, stBgF, strokeColorF, itemColor;
        ListBox itemList;
        List<JMap> itemRows = new List<JMap>();
        ListBox kpsTierList;
        List<JMap> kpsTierRows = new List<JMap>();
        NumericUpDown kpsTierMin;
        ColorField kpsTierColor;
        bool syncingItem, statsReady;

        // Page 2: KPS 与统计
        void BuildPageStats(Panel page)
        {
            SectionCard cardMain = new SectionCard("显示内容");
            statsVisible = MakeCheck("在 OBS 中显示 KPS 统计");
            bgBox = MakeCheck("显示统计栏背景");
            statsVisible.CheckedChanged += StatsChanged;
            bgBox.CheckedChanged += StatsChanged;
            statsLayoutBox = MakeCombo("横向单行", "纵向多行");
            statsLayoutBox.SelectedIndexChanged += StatsChanged;
            statsAlign = MakeCombo("靠左", "居中", "靠右");
            statsAlign.SelectedIndexChanged += StatsChanged;
            cardMain.AddWide(statsVisible); cardMain.AddWide(bgBox,0);
            var geometry=new SectionCard("尺寸与布局");

            statsGraph = MakeCheck("显示实时 KPS 曲线");
            statsKeys = MakeCheck("在统计栏中显示按键框");
            statsGraph.CheckedChanged += StatsChanged;
            statsKeys.CheckedChanged += StatsChanged;
            graphSeconds = MakeNum(15, 600, 0);
            graphHeight = MakeNum(28, 200, 0);
            cardMain.AddWide(statsKeys, 0);
            cardMain.AddWide(statsGraph, 0);
            cardMain.AddPair("显示秒数", graphSeconds, "曲线高度", graphHeight);
            totalReset=MakeCombo("每天零点清零", "每次启动软件时清零", "每局开始时清零（包括重开谱面）", "不自动清零");
            totalReset.SelectedIndexChanged+=StatsChanged;
            cardMain.AddRow("累计按键次数",totalReset);
            cardMain.AddWide(new Label { AutoSize=true, Font=Theme.UiSmall, ForeColor=Theme.Muted,
                Text="此设置同时用于 OBS 和悬浮窗。清零不会删除历史统计。" },0);
            tips.SetToolTip(graphSeconds,"选择曲线要显示最近多少秒的 KPS。");
            tips.SetToolTip(graphHeight,"设置曲线在统计栏中占用的高度，单位为像素。");

            SectionCard cardItems = new SectionCard("统计项目");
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
            Button upBtn = SoftButton("↑ 上移"), downBtn = SoftButton("↓ 下移"), delBtn = SoftButton("删除");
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
            Button addItemBtn = PrimaryButton("＋ 添加");
            addItemBtn.Click += delegate
            {
                string type = StatsLook.Types[Math.Max(0, newTypeBox.SelectedIndex)];
                itemRows.Add(StatsLook.NewItem(type));
                CommitItems(itemRows.Count - 1);
            };
            itemOps.Controls.AddRange(new Control[] { upBtn, downBtn, delBtn, InputFrame.Wrap(newTypeBox), addItemBtn });
            cardItems.AddWide(itemOps, 6);

            itemEnabled = MakeCheck("显示选中的统计项");
            itemThousands = MakeCheck("每三位加一个逗号");
            tips.SetToolTip(itemThousands, "大数字自动加逗号，如 1,234");
            itemLabel = MakeText();
            itemLabelPosBox = MakeCombo("标签在前（如 KPS 12）", "标签在后（如 12 KPS）");
            itemColor = new ColorField();
            itemEnabled.CheckedChanged += delegate { EditStatItem("enabled"); };
            itemThousands.CheckedChanged += delegate { EditStatItem("thousands"); };
            itemLabel.TextChanged += delegate { EditStatItem("label"); };
            itemLabelPosBox.SelectedIndexChanged += delegate { EditStatItem("labelPos"); };
            itemColor.ValueChanged += delegate { EditStatItem("color"); };
            var itemFlags=Flow(); itemFlags.WrapContents=true; itemFlags.Controls.AddRange(new Control[]{itemEnabled,itemThousands}); cardItems.AddWide(itemFlags);
            cardItems.AddRow("自定义标签", itemLabel, "可留空");
            cardItems.AddRow("标签位置", itemLabelPosBox, "");
            cardItems.AddRow("文字颜色", itemColor);

            SectionCard cardStyle = new SectionCard("统计文字的字体、颜色和描边");
            stWNum = MakeNum(120, 1200, 0);
            stHNum = MakeNum(24, 800, 0);
            stFontNum = MakeNum(0.5m, 3m, 2);
            itemGap = MakeNum(0, 1000, 1);
            fontFamily = MakeText();
            fontFamily.TextChanged += StatsChanged;
            statsWeight = MakeCombo("加粗", "常规");
            statsWeight.SelectedIndexChanged += StatsChanged;
            strokeWidth = MakeNum(0, 6, 1);
            strokeColorF = MakeColor();
            stColorF = MakeColor();
            stAccentF = MakeColor();
            stBgF = MakeColor();
            geometry.AddPair("统计栏宽度", stWNum, "统计栏高度", stHNum);
            geometry.AddPair("字号缩放倍数", stFontNum, "项目间距", itemGap);
            geometry.AddPair("排列方向", statsLayoutBox, "文字对齐", statsAlign);

            cardStyle.AddPair("字体名称", fontFamily, "文字粗细", statsWeight);
            cardStyle.AddRow("描边宽度", strokeWidth, "px");
            cardStyle.AddRow("描边颜色", strokeColorF, "");
            cardStyle.AddRow("默认文字颜色", stColorF, "");
            cardStyle.AddRow("KPS 强调色", stAccentF, "");
            cardStyle.AddRow("背景颜色", stBgF, "");

            SectionCard cardTiers = new SectionCard("KPS 分段配色");
            tierEnabled=MakeCheck("根据 KPS 数值自动切换颜色"); cardTiers.AddWide(tierEnabled);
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
            kpsTierList.SelectedIndexChanged += delegate
            {
                int idx = kpsTierList.SelectedIndex;
                if (idx >= 0 && idx < kpsTierRows.Count)
                {
                    kpsTierMin.Value = (decimal)ClampD(kpsTierRows[idx].Num("min", 0), 0, 999);
                    SetColorField(kpsTierColor, kpsTierRows[idx].Get("color"));
                }
            };
            cardTiers.AddWide(kpsTierList, 0);
            kpsTierMin = MakeNum(0, 999, 0,false);
            kpsTierColor = new ColorField();
            cardTiers.AddRow("KPS 达到", kpsTierMin);
            cardTiers.AddRow("使用颜色", kpsTierColor, "");
            FlowLayoutPanel tierOps = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Margin = Padding.Empty };
            Button addTierBtn = PrimaryButton("保存这条规则");
            Button delTierBtn = SoftButton("删除选中规则");
            Button presetTierBtn = SoftButton("恢复默认配色");
            Button clearTierBtn = SoftButton("清空规则");
            addTierBtn.Click += delegate
            {
                double minVal = (double)kpsTierMin.Value;
                Color col = kpsTierColor.Value ?? Theme.Accent;
                JMap existing = kpsTierRows.Find(delegate(JMap r) { return Math.Abs(r.Num("min", -1) - minVal) < 1e-6; });
                if (existing == null) { existing = new JMap(); kpsTierRows.Add(existing); }
                existing.Set("min", minVal);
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
                StatsChanged(null,EventArgs.Empty);
            };
            clearTierBtn.Click += delegate { kpsTierRows.Clear(); CommitKpsTiers(); };
            tierOps.Controls.AddRange(new Control[] { addTierBtn, delTierBtn, presetTierBtn, clearTierBtn });
            cardTiers.AddWide(tierOps, 4);

            statsVisibility=delegate {
                bool on=statsVisible.Checked; statsKeys.Visible=geometry.Visible=bgBox.Visible=on; RowVisible(statsAlign,on);
                cardItems.Visible=statsGraph.Visible=cardTiers.Visible=cardStyle.Visible=on;
                RowVisible(stBgF,bgBox.Checked); RowVisible(graphSeconds,on && statsGraph.Checked);
                kpsTierList.Visible=tierOps.Visible=tierEnabled.Checked;
                RowVisible(kpsTierMin,tierEnabled.Checked); RowVisible(kpsTierColor,tierEnabled.Checked);
            };
            cardStyle.AllowFolding(true); cardItems.AllowFolding(true);
            AddCards(page, cardMain, geometry, cardItems, cardTiers, cardStyle);
        }

        // ---- 统计项编辑 ----------------------------------------------------
        void StatsChanged(object sender, EventArgs e)
        {
            if(statsVisibility!=null) statsVisibility();
            if (!loading && statsReady) { MarkDirty(); RefreshPreview(); }
        }

        static string RowCaption(JMap row)
        {
            string on = row.Bool("enabled", true) ? "✓ " : "○ ";
            string type = StatsLook.TypeTitle(row.Str("type", "?"));
            string lbl = row.Str("label", "");
            string extra = "";
            if (row.Str("labelPos", "prefix") == "suffix") extra += "（标签在数字后）";
            if (row.Bool("thousands", false)) extra += "（每三位加逗号）";
            return on + type + (lbl.Length > 0 ? "  ·  标签「" + lbl + "」" : "  ·  只显示数字") + extra;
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

        void FillKpsTiers()
        {
            if (kpsTierList == null) return;
            kpsTierRows.Sort(delegate(JMap a, JMap b) { return a.Num("min", 0).CompareTo(b.Num("min", 0)); });
            kpsTierList.Items.Clear();
            for(int i=0;i<kpsTierRows.Count;i++) {
                int min=(int)kpsTierRows[i].Num("min",0);
                int max=i+1<kpsTierRows.Count?(int)kpsTierRows[i+1].Num("min",0)-1:-1;
                kpsTierList.Items.Add(max<0?min+" KPS 及以上":(min==max?min.ToString():min+" – "+max)+" KPS");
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
            fontFamily.Text = s.Str("fontFamily", "");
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

        void FlushStats()
        {
            if (loading || !statsReady) return;
            JMap s = ConfigStore.Stats(store.Root);
            if(totalReset.SelectedIndex>=0 && (s.Has("totalReset") || totalReset.SelectedIndex!=1))
                s.Set("totalReset",totalPeriods[totalReset.SelectedIndex]);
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
            if (s.Has("fontFamily") || fontFamily.Text.Length != 0) s.Set("fontFamily", fontFamily.Text);
            SetOrRemoveColor(s, "strokeColor", strokeColorF);
            s.Set("bg", bgBox.Checked);
            SetOrRemoveColor(s, "color", stColorF);
            SetOrRemoveColor(s, "accent", stAccentF);
            SetOrRemoveColor(s, "bgColor", stBgF);
            WriteTosuEnabled();
        }
    }
}
