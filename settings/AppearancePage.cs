using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace KPSOverlaySettings
{
    partial class MainForm
    {
        SectionCard laneCard;
        Label laneCaption;
        TextBox laneLabel;
        NumericUpDown laneWidth;
        bool laneLoading, syncingHeight;
        CheckBox squareKeys, inheritWidth;
        readonly string[] laneProps = { "color", "borderColor", "keyColor", "pressedColor", "fontColor", "pressedFontColor" };
        readonly ColorField[] laneFields = new ColorField[6];

        // Page 1: 按键外观与拖尾
        CheckBox visBox, counterBox;
        ComboBox keyBoxModeBox;
        readonly Dictionary<string, CheckBox> overlayChecks = new Dictionary<string, CheckBox>();
        readonly Dictionary<string, NumericUpDown> overlayNums = new Dictionary<string, NumericUpDown>();
        readonly Dictionary<string, double> overlayDefaults = new Dictionary<string, double>();
        NumericUpDown wNum, gNum, hNum, scaleNum, speedNum;
        TextBox outlineBox, keyFamily;
        ComboBox alignBox, barDirection;
        ColorField barF, borderF, keyF, pressedF, fontF, pressedFontF;
        FlowLayoutPanel laneSlots;
        Action appearanceVisibility;

        void BuildLaneCard()
        {
            laneCard = new SectionCard("为单个按键设置宽度、颜色和显示文字", "先选择按键。未单独设置的选项沿用模板样式。");
            laneSlots=Flow(); laneSlots.WrapContents=true; laneCard.AddWide(laneSlots);
            laneCaption = new Label { AutoSize = true, ForeColor = Theme.AccentDark, Font = Theme.UiBold };
            laneCard.AddWide(laneCaption, 0);
            laneLabel = MakeText();
            laneLabel.TextChanged += delegate { SaveLane(); };
            inheritWidth=MakeCheck("使用模板设定的按键宽度");
            laneWidth = MakeNum(8, 500, 1,false);
            inheritWidth.CheckedChanged+=delegate {
                laneWidth.Enabled=!inheritWidth.Checked;
                if(laneLoading) return;
                if(inheritWidth.Checked) laneWidth.Value=wNum.Value;
                SaveLane();
            };
            laneWidth.ValueChanged += delegate { SaveLane(); };
            laneCard.AddRow("按键显示文字", laneLabel, "可留空"); laneCard.AddWide(inheritWidth); laneCard.AddRow("按键宽度", laneWidth, "px");
            string[] laneNames = { "轨迹颜色", "边框颜色", "松开时的背景", "按下时的背景", "松开时的字色", "按下时的字色" };
            for (int i = 0; i < 6; i++)
            {
                laneFields[i] = new ColorField();
                laneFields[i].ValueChanged += delegate { SaveLane(); };
                laneCard.AddRow(laneNames[i], laneFields[i]);
            }
            Button resetLane = SoftButton("恢复这个键的默认样式");
            resetLane.Click += delegate { CancelCapture(); LoadLane(new JMap()); SaveLane(); };
            laneCard.AddWide(resetLane, 6);


        }

        // Page 1: 按键外观与拖尾
        void BuildPageAppearance(Panel page)
        {
            SectionCard cardVis = new SectionCard("显示内容");
            visBox = MakeCheck("在 OBS 中显示按键轨迹");
            visBox.CheckedChanged += delegate { MarkDirty(); RefreshPreview(); };
            counterBox = MakeCheck("显示每个键的按下次数");
            counterBox.CheckedChanged += delegate { MarkDirty(); RefreshPreview(); };
            keyBoxModeBox = MakeCombo("一直显示", "仅按下时显示", "不显示");
            keyBoxModeBox.SelectedIndexChanged += delegate { MarkDirty(); RefreshPreview(); };
            string[] ks = { "showLabels", "showBars", "barFade" };
            string[] titles = { "显示按键绑定", "显示按键轨迹条", "让轨迹前端逐渐变透明" };
            for (int i = 0; i < ks.Length; i++)
            {
                CheckBox b = MakeCheck(titles[i]);
                b.CheckedChanged += delegate { UpdateAppearanceControlStates(); MarkDirty(); RefreshPreview(); };
                overlayChecks[ks[i]] = b;
            }
            cardVis.AddWide(visBox);

            cardVis.AddRow("按键框",keyBoxModeBox);
            var checks=Flow(); checks.WrapContents=true; checks.Controls.AddRange(new Control[]{overlayChecks["showLabels"],counterBox});
            cardVis.AddWide(checks);

            SectionCard cardGeom = new SectionCard("尺寸与布局");
            wNum = MakeNum(8, 500, 0);
            gNum = MakeNum(0, 200, 0);
            gNum.ValueChanged+=delegate { UpdateAppearanceControlStates(); };
            scaleNum = MakeNum(0.25m, 16m, 2);
            overlayNums["keyHeight"] = MakeNum(8, 2000, 1,false);
            overlayDefaults["keyHeight"] = 0;
            squareKeys=MakeCheck("让每个按键框保持正方形");
            Action syncHeight=delegate {
                if(!squareKeys.Checked) return;
                syncingHeight=true;
                try { overlayNums["keyHeight"].Value=wNum.Value; }
                finally { syncingHeight=false; }
            };
            wNum.ValueChanged+=delegate {
                syncHeight();
                if(inheritWidth!=null && inheritWidth.Checked) {
                    laneLoading=true; laneWidth.Value=wNum.Value; laneLoading=false;
                }
            };
            squareKeys.CheckedChanged+=delegate {
                if(loading) return;
                syncHeight(); MarkDirty(); RefreshPreview();
            };
            overlayNums["keyHeight"].ValueChanged+=delegate {
                if(loading || syncingHeight) return;
                if(squareKeys.Checked) squareKeys.Checked=false;
                else { MarkDirty(); RefreshPreview(); }
            };
            alignBox = MakeCombo("在画布中靠左", "在画布中央", "在画布中靠右");
            alignBox.SelectedIndexChanged += delegate { MarkDirty(); RefreshPreview(); };
            cardGeom.AddWide(squareKeys);
            cardGeom.AddPair("按键宽度", wNum, "按键框高度", overlayNums["keyHeight"]);
            cardGeom.AddPair("按键间距", gNum, "缩放倍数", scaleNum);
            cardGeom.AddRow("按键对齐方式", alignBox, "");
            cardGeom.AddWide(new Label { AutoSize=true, Font=Theme.UiSmall, ForeColor=Theme.Muted,
                Text="单独输出按键轨迹时，画布与按键组等宽时，对齐方式不影响显示。" },0);

            SectionCard cardTrail = new SectionCard("按键轨迹");
            barDirection = MakeCombo("上升", "下落");
            barDirection.SelectedIndexChanged += delegate { MarkDirty(); RefreshPreview(); };
            hNum = MakeNum(40, 2000, 0);
            speedNum = MakeNum(40, 5000, 0);
            overlayNums["barWidthRatio"] = MakeNum(0.2m, 1m, 2); overlayDefaults["barWidthRatio"] = 0.8;
            overlayNums["barRadius"] = MakeNum(0, 500, 1); overlayDefaults["barRadius"] = 2;
            overlayNums["fade"] = MakeNum(0, 10000, 1); overlayDefaults["fade"] = 70;
            cardTrail.AddWide(overlayChecks["showBars"]);
            cardTrail.AddRow("移动方向", barDirection, "");
            cardTrail.AddPair("显示区域高度", hNum, "移动速度", speedNum);
            cardTrail.AddPair("轨迹宽度比例", overlayNums["barWidthRatio"], "圆角半径", overlayNums["barRadius"]);
            cardTrail.AddWide(overlayChecks["barFade"]);
            cardTrail.AddRow("淡出长度", overlayNums["fade"], "px");

            SectionCard cardStyle = new SectionCard("轨迹颜色、按键框样式和字体");
            barF = MakeColor(); borderF = MakeColor(); keyF = MakeColor();
            pressedF = MakeColor(); fontF = MakeColor(); pressedFontF = MakeColor();
            outlineBox = MakeText();
            outlineBox.TextChanged += delegate { OnOutlineLeave(); };
            overlayNums["keyRadius"] = MakeNum(0, 500, 1); overlayDefaults["keyRadius"] = 4;
            overlayNums["fontSize"] = MakeNum(0, 300, 1); overlayDefaults["fontSize"] = 0;
            keyFamily = MakeText();
            keyFamily.TextChanged += delegate { if (!loading) { MarkDirty(); RefreshPreview(); } };
            // 最常用的拖尾主色固定放在最上方
            cardStyle.AddRow("轨迹颜色", barF, "");

            cardStyle.AddRow("边框颜色", borderF); cardStyle.AddRow("松开时的背景", keyF);
            cardStyle.AddRow("按下时的背景", pressedF); cardStyle.AddRow("松开时的字色", fontF); cardStyle.AddRow("按下时的字色", pressedFontF);
            cardStyle.AddRow("边框粗细",outlineBox,"留空时自动"); cardStyle.AddRow("按键框圆角",overlayNums["keyRadius"],"px");
            cardStyle.AddPair("字体名称",keyFamily,"文字大小",overlayNums["fontSize"]);
            Button copyStyleAll = SoftButton("将当前外观复制到全部模板…");
            copyStyleAll.Click += CopyAppearanceToAllModes;
            cardStyle.AddWide(copyStyleAll, 6);

            BuildLaneCard();
            Control[] fields={keyBoxModeBox,overlayChecks["showLabels"],overlayChecks["showBars"],counterBox,wNum,overlayNums["keyHeight"],gNum,scaleNum,alignBox,barDirection,hNum,speedNum,overlayNums["barWidthRatio"],overlayNums["barRadius"],overlayChecks["barFade"],overlayNums["fade"],barF,borderF,keyF,pressedF,fontF,pressedFontF,outlineBox,overlayNums["keyRadius"],keyFamily,overlayNums["fontSize"],laneLabel,laneWidth};
            string[] hints={"隐藏按键框后，仍可单独显示按键绑定和按下次数。","在对应的轨迹下显示绑定的按键，例如 D 或 Space。","按住按键时会画出一条轨迹，按得越久，轨迹越长。","取消勾选只会隐藏次数，计数仍会继续。","每个键占用的默认宽度，单位为像素。","手动输入高度后，按键框将不再保持正方形。","设为 0 时，各列紧贴，轨迹占满整列并使用直角。","1 表示原大小。","单独输出按键轨迹时，如果画布比按键组宽，可以选择整组按键在画布中的对齐方式。","选择轨迹上升或下落。","总高度包含轨迹、按键框和按下次数，单位为像素。","轨迹每秒移动的像素数。","例如，0.8 表示轨迹占每列宽度的 80%。","0 表示直角。","轨迹最先出现的一端会逐渐变透明。","从轨迹前端开始，多少像素范围内需要淡出。","如果没有单独设置按下时的颜色，也会使用这个颜色。","按键外沿的颜色。","未按时框内的颜色。","按住时框内的颜色。","未按时键名的颜色。","按住时键名的颜色。","输入边框宽度（像素）。留空时自动调整，填 0 可隐藏边框。","数值越大，框角越圆。","输入本机已安装的字体名称。留空时使用默认字体。","填 0 时，字号会随按键宽度自动调整。","留空时显示实际绑定的按键。修改这里的文字不会改变键位。","仅调整当前按键的宽度。"};
            for(int i=0;i<fields.Length;i++) tips.SetToolTip(fields[i],hints[i]);
            foreach(var color in laneFields) tips.SetToolTip(color,"只改变这个键的颜色。点击 × 恢复模板颜色。");
            cardStyle.AllowFolding(true); laneCard.AllowFolding(true);
            AddCards(page,cardVis,cardGeom,cardTrail,cardStyle,laneCard);
            appearanceVisibility=delegate {
                bool visible=visBox.Checked, bars=overlayChecks["showBars"].Checked, labels=overlayChecks["showLabels"].Checked;
                bool boxes=keyBoxModeBox.SelectedIndex!=2, idle=keyBoxModeBox.SelectedIndex==0, gap=gNum.Value!=0;
                overlayChecks["showBars"].Visible=visible; RowVisible(keyBoxModeBox,visible); checks.Visible=cardGeom.Visible=cardStyle.Visible=laneCard.Visible=visible;
                cardTrail.Visible=visible;
                RowVisible(barDirection,bars); RowVisible(hNum,bars); overlayChecks["barFade"].Visible=bars;
                RowVisible(overlayNums["barWidthRatio"],bars && gap);
                RowVisible(overlayNums["fade"],bars && overlayChecks["barFade"].Checked);
                RowVisible(outlineBox,boxes); RowVisible(borderF,boxes); RowVisible(keyF,idle); RowVisible(pressedF,boxes);
                RowVisible(overlayNums["keyRadius"],boxes && gap); RowVisible(fontF,labels); RowVisible(pressedFontF,labels);
                RowVisible(keyFamily,labels || counterBox.Checked); RowVisible(laneLabel,labels);
                bool[] show={true,boxes,idle,boxes,labels,labels}; for(int i=0;i<show.Length;i++) RowVisible(laneFields[i],show[i]);
            };
            visBox.CheckedChanged+=delegate { UpdateAppearanceControlStates(); }; counterBox.CheckedChanged+=delegate { UpdateAppearanceControlStates(); };
            keyBoxModeBox.SelectedIndexChanged+=delegate { UpdateAppearanceControlStates(); };
        }

        // For paired fields collapse the whole pair; for ordinary rows include the caption and unit.
        static void RowVisible(Control field,bool visible)
        {
            if(field.Parent is InputFrame) field=field.Parent;
            var table=(TableLayoutPanel)field.Parent;
            if(table.ColumnCount==4) { table.Visible=visible; return; }
            int row=table.GetRow(field);
            foreach(Control cell in table.Controls) if(table.GetRow(cell)==row) cell.Visible=visible;
        }
        void UpdateAppearanceControlStates() { if(appearanceVisibility!=null) appearanceVisibility(); }

        void CopyAppearanceToAllModes(object s, EventArgs e)
        {
            if (currentMode == null) return;
            FlushMode();
            JMap modes = ConfigStore.Modes(store.Root);
            if (modes.Count <= 1) { MessageBox.Show(this, "当前只有一个模板。", "KPS Overlay 设置"); return; }
            if (MessageBox.Show(this,
                "确定把「" + currentMode + "」的外观、尺寸与配色复制到其他所有模板吗？\n（各模板的键位绑定和单键样式会保留不变）",
                "KPS Overlay 设置", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            JMap src = ModeObj(currentMode);
            string[] styleKeys = {
                "width", "gap", "scale", "visible", "showKeys", "keyBoxMode", "showLabels", "showBars",
                "barDirection", "barRadius", "barWidthRatio", "barFade", "keyRadius", "keyHeight",
                "fontSize", "fontFamily", "align", "color", "borderColor", "keyColor", "pressedColor",
                "fontColor", "pressedFontColor", "outline", "height", "speed", "fade", "counter"
            };
            int copied = 0;
            foreach (string name in modes.Order)
            {
                if (name == currentMode) continue;
                JMap dst = modes.Get(name) as JMap;
                if (dst == null) continue;
                foreach (string k in styleKeys)
                {
                    if (src.Has(k)) dst.Set(k, ConfigStore.DeepClone(src.Get(k)));
                    else dst.Remove(k);
                }
                copied++;
            }
            MarkDirty();
            Notify("已将「" + currentMode + "」的外观同步到其他 " + copied + " 个模板");
        }

        void LoadLane(JMap supplied = null)
        {
            if (laneCard == null) return;
            int i = selectedSlot;
            bool ok = currentMode != null && i >= 0 && i < bound.Count;
            laneCard.Enabled = ok;
            if (!ok)
            {
                laneCaption.Text = "请选择按键";
                return;
            }
            object[] list = ModeObj(currentMode).Get("keyStyles") as object[];
            JMap style = supplied ?? (list != null && i < list.Length ? list[i] as JMap : null) ?? new JMap();
            laneLoading = true;
            try
            {
                laneCaption.Text = "第 " + (i + 1) + " 列　" + bound[i];
                laneLabel.Text = style.Str("label", "");
                inheritWidth.Checked=style.Num("width",0)<=0;
                laneWidth.Enabled=!inheritWidth.Checked;
                laneWidth.Value=inheritWidth.Checked?wNum.Value:(decimal)ClampD(style.Num("width",8),8,500);
                foreach(Button slot in laneSlots.Controls) {
                    bool selected=slot==laneSlots.Controls[i];
                    slot.BackColor=selected?Theme.Accent:Theme.Field;
                    slot.ForeColor=selected?Theme.OnAccent:Theme.Text;
                }
                for (int j = 0; j < 6; j++) SetColorField(laneFields[j], style.Get(laneProps[j]));
            }
            finally { laneLoading = false; }
        }

        void SaveLane()
        {
            if (laneLoading || loading || currentMode == null || selectedSlot < 0 || selectedSlot >= bound.Count) return;
            CancelCapture();
            int i = selectedSlot;
            JMap m = ModeObj(currentMode);
            List<object> list = new List<object>(m.Get("keyStyles") as object[] ?? new object[0]);
            while (list.Count <= i) list.Add(null);
            JMap style = list[i] as JMap ?? new JMap();
            if (laneLabel.Text.Length == 0) style.Remove("label"); else style.Set("label", laneLabel.Text);
            if (inheritWidth.Checked) style.Remove("width"); else style.Set("width", (double)laneWidth.Value);
            for (int j = 0; j < 6; j++) SetOrRemoveColor(style, laneProps[j], laneFields[j]);
            list[i] = style.Count == 0 ? null : style;
            while (list.Count > 0 && list[list.Count - 1] == null) list.RemoveAt(list.Count - 1);
            if (list.Count == 0) m.Remove("keyStyles"); else m.Set("keyStyles", list.ToArray());
            MarkDirty();
            RefreshPreview();
        }

        void OnOutlineLeave()
        {
            if (loading) return;
            MarkDirty();
            FlushMode();
            RefreshPreview();
            string s = (outlineBox.Text ?? "").Trim().ToLowerInvariant();
            double v;
            bool ok = s.Length == 0 || s == "auto" || s == "自适应" || s == "on" || s == "true"
                || s == "yes" || s == "是" || s == "off" || s == "false" || s == "no" || s == "否"
                || double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
            outlineBox.BackColor = ok ? Theme.Field : Color.FromArgb(255, 236, 236);
        }
    }
}
