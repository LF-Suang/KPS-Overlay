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
        bool laneLoading, laneCustomWidth, syncingHeight;
        CheckBox squareKeys;
        readonly string[] laneProps = { "color", "borderColor", "keyColor", "pressedColor", "fontColor", "pressedFontColor" };
        readonly ColorField[] laneFields = new ColorField[6];

        // Page 1: 按键外观与拖尾
        CheckBox visBox, counterBox;
        ComboBox keyBoxModeBox, labelModeBox;
        SectionCard cardOverall, cardKeyBox, cardTrail;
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
            laneCard = new SectionCard(UiText.LaneStyle);
            laneSlots=Flow(); laneSlots.WrapContents=true; laneCard.AddWide(laneSlots);
            laneCaption = new Label { AutoSize = true, ForeColor = Theme.AccentDark, Font = Theme.UiBold };
            laneCard.AddWide(laneCaption, 0);
            laneLabel = MakeText();
            laneLabel.TextChanged += delegate { SaveLane(); };
            laneWidth = MakeNum(8, 500, 1,false);
            laneWidth.ValueChanged += delegate {
                if (laneLoading) return;
                laneCustomWidth = true;
                SaveLane();
            };
            laneCard.AddPair(UiText.KeyLabel, laneLabel, UiText.KeyWidth, laneWidth);
            string[] laneNames = { UiText.TrailColor, UiText.BorderColor, UiText.KeyBackground, UiText.PressedBackground, UiText.KeyTextColor, UiText.PressedTextColor };
            for (int i = 0; i < 6; i++)
            {
                laneFields[i] = new ColorField();
                laneFields[i].ValueChanged += delegate { SaveLane(); };
            }
            for (int i = 0; i < 6; i += 2)
                laneCard.AddPair(laneNames[i], laneFields[i], laneNames[i + 1], laneFields[i + 1]);
            Button resetLane = SoftButton(UiText.ResetKey);
            resetLane.Click += delegate { CancelCapture(); LoadLane(new JMap()); SaveLane(); };
            laneCard.AddWide(resetLane, 6);
        }

        // Page 1: 按键外观与拖尾
        void BuildPageAppearance(Panel page)
        {
            SectionCard cardVis = new SectionCard(UiText.DisplayContent);
            visBox = MakeCheck(UiText.ObsShowKeys);
            visBox.CheckedChanged += delegate { MarkDirty(); RefreshPreview(); };
            counterBox = MakeCheck(UiText.ShowCounts);
            counterBox.CheckedChanged += delegate { MarkDirty(); RefreshPreview(); };
            keyBoxModeBox = MakeCombo(UiText.AlwaysShow, UiText.WhenPressed, UiText.NeverShow);
            keyBoxModeBox.SelectedIndexChanged += delegate { MarkDirty(); RefreshPreview(); };
            labelModeBox = MakeCombo(UiText.AlwaysShow, UiText.WhenPressed, UiText.NeverShow);
            labelModeBox.SelectedIndexChanged += delegate { MarkDirty(); RefreshPreview(); };
            string[] ks = { "showBars", "barFade" };
            string[] titles = { UiText.ShowTrails, UiText.FadeTrails };
            for (int i = 0; i < ks.Length; i++)
            {
                CheckBox b = MakeCheck(titles[i]);
                b.CheckedChanged += delegate { MarkDirty(); RefreshPreview(); };
                overlayChecks[ks[i]] = b;
            }
            cardVis.AddWide(visBox);
            cardVis.AddPair(UiText.KeyBoxes, keyBoxModeBox, UiText.ShowBindings, labelModeBox);
            var checks = Flow(); checks.WrapContents = true;
            checks.Controls.AddRange(new Control[] { overlayChecks["showBars"], counterBox });
            cardVis.AddWide(checks);

            cardOverall = new SectionCard(UiText.OverallSettings);
            wNum = MakeNum(8, 500, 0);
            gNum = MakeNum(0, 200, 0);
            scaleNum = MakeNum(0.25m, 16m, 2);
            overlayNums["keyHeight"] = MakeNum(8, 2000, 1, false);
            overlayDefaults["keyHeight"] = 0;
            squareKeys = MakeCheck(UiText.SquareKeys);
            Action syncHeight = delegate {
                if (!squareKeys.Checked) return;
                syncingHeight = true;
                try { overlayNums["keyHeight"].Value = wNum.Value; }
                finally { syncingHeight = false; }
            };
            wNum.ValueChanged += delegate {
                syncHeight();
                if (laneWidth != null && !laneCustomWidth)
                {
                    laneLoading = true; laneWidth.Value = wNum.Value; laneLoading = false;
                }
            };
            squareKeys.CheckedChanged += delegate {
                if (loading) return;
                syncHeight(); MarkDirty(); RefreshPreview();
            };
            overlayNums["keyHeight"].ValueChanged += delegate {
                if (loading || syncingHeight) return;
                if (squareKeys.Checked) squareKeys.Checked = false;
                else { MarkDirty(); RefreshPreview(); }
            };
            alignBox = MakeCombo(UiText.CanvasLeft, UiText.CanvasCenter, UiText.CanvasRight);
            alignBox.SelectedIndexChanged += delegate { MarkDirty(); RefreshPreview(); };
            cardOverall.AddPair(UiText.KeyWidth, wNum, UiText.KeyGap, gNum);
            cardOverall.AddPair(UiText.Scale, scaleNum, UiText.KeyAlignment, alignBox);
            Button copyStyleAll = SoftButton(UiText.CopyAppearance);
            copyStyleAll.Click += CopyAppearanceToAllModes;
            cardOverall.AddWide(copyStyleAll, 6);

            cardKeyBox = new SectionCard(UiText.KeyBoxSettings);
            barF = MakeColor(); borderF = MakeColor(); keyF = MakeColor();
            pressedF = MakeColor(); fontF = MakeColor(); pressedFontF = MakeColor();
            outlineBox = MakeText();
            outlineBox.TextChanged += delegate { OnOutlineLeave(); };
            overlayNums["keyRadius"] = MakeNum(0, 500, 1); overlayDefaults["keyRadius"] = 4;
            overlayNums["fontSize"] = MakeNum(0, 300, 1); overlayDefaults["fontSize"] = 0;
            keyFamily = MakeText();
            keyFamily.TextChanged += delegate { if (!loading) { MarkDirty(); RefreshPreview(); } };
            cardKeyBox.AddWide(squareKeys);
            cardKeyBox.AddPair(UiText.KeyHeight, overlayNums["keyHeight"], UiText.KeyRadius, overlayNums["keyRadius"]);
            cardKeyBox.AddPair(UiText.BorderWidth, outlineBox, UiText.BorderColor, borderF);
            cardKeyBox.AddPair(UiText.KeyBackground, keyF, UiText.PressedBackground, pressedF);
            cardKeyBox.AddPair(UiText.KeyTextColor, fontF, UiText.PressedTextColor, pressedFontF);
            cardKeyBox.AddPair(UiText.FontName, keyFamily, UiText.TextSize, overlayNums["fontSize"]);

            cardTrail = new SectionCard(UiText.Trails);
            barDirection = MakeCombo(UiText.Rise, UiText.Fall);
            barDirection.SelectedIndexChanged += delegate { MarkDirty(); RefreshPreview(); };
            hNum = MakeNum(40, 2000, 0);
            speedNum = MakeNum(40, 5000, 0);
            overlayNums["barWidthRatio"] = MakeNum(0.2m, 1m, 2); overlayDefaults["barWidthRatio"] = 0.8;
            overlayNums["barRadius"] = MakeNum(0, 500, 1); overlayDefaults["barRadius"] = 2;
            overlayNums["fade"] = MakeNum(0, 10000, 1); overlayDefaults["fade"] = 70;
            cardTrail.AddPair(UiText.TrailColor, barF, UiText.Direction, barDirection);
            cardTrail.AddPair(UiText.DisplayHeight, hNum, UiText.Speed, speedNum);
            cardTrail.AddPair(UiText.WidthRatio, overlayNums["barWidthRatio"], UiText.Radius, overlayNums["barRadius"]);
            cardTrail.AddWide(overlayChecks["barFade"]);
            cardTrail.AddRow(UiText.FadeLength, overlayNums["fade"], UiText.Pixels);

            BuildLaneCard();
            Control[] fields={keyBoxModeBox,labelModeBox,overlayChecks["showBars"],counterBox,wNum,overlayNums["keyHeight"],gNum,scaleNum,alignBox,barDirection,hNum,speedNum,overlayNums["barWidthRatio"],overlayNums["barRadius"],overlayChecks["barFade"],overlayNums["fade"],barF,borderF,keyF,pressedF,fontF,pressedFontF,outlineBox,overlayNums["keyRadius"],keyFamily,overlayNums["fontSize"],laneLabel,laneWidth};
            string[] hints={UiText.BoxesTip,UiText.BindingsTip,UiText.TrailsTip,UiText.CountsTip,UiText.WidthTip,UiText.HeightTip,UiText.GapTip,UiText.ScaleTip,UiText.AlignmentTip,UiText.DirectionTip,UiText.DisplayHeightTip,UiText.SpeedTip,UiText.RatioTip,UiText.RadiusTip,UiText.FadeTip,UiText.FadeLengthTip,UiText.TrailColorTip,UiText.BorderColorTip,UiText.KeyBackgroundTip,UiText.PressedBackgroundTip,UiText.KeyTextTip,UiText.PressedTextTip,UiText.BorderWidthTip,UiText.KeyRadiusTip,UiText.FontTip,UiText.FontSizeTip,UiText.KeyLabelTip,UiText.LaneWidthTip};
            for(int i=0;i<fields.Length;i++) tips.SetToolTip(fields[i],hints[i]);
            foreach(var color in laneFields) tips.SetToolTip(color,UiText.LaneColorTip);
            cardOverall.AllowFolding(false);
            cardKeyBox.AllowFolding(false);
            cardTrail.AllowFolding(false);
            laneCard.AllowFolding(true);
            AddCards(page, cardVis, cardOverall, cardKeyBox, cardTrail, laneCard);
            appearanceVisibility = delegate {
                bool visible = visBox.Checked;
                bool showKeyBox = visible && (keyBoxModeBox.SelectedIndex != 2 || labelModeBox.SelectedIndex != 2 || counterBox.Checked);
                bool showTrail = visible && overlayChecks["showBars"].Checked;
                cardOverall.SetFolded(!visible);
                cardKeyBox.SetFolded(!showKeyBox);
                cardTrail.SetFolded(!showTrail);
            };
            visBox.CheckedChanged += delegate { if (!loading) UpdateAppearanceControlStates(); };
            counterBox.CheckedChanged += delegate { if (!loading) UpdateAppearanceControlStates(); };
            keyBoxModeBox.SelectedIndexChanged += delegate { if (!loading) UpdateAppearanceControlStates(); };
            labelModeBox.SelectedIndexChanged += delegate { if (!loading) UpdateAppearanceControlStates(); };
            overlayChecks["showBars"].CheckedChanged += delegate { if (!loading) UpdateAppearanceControlStates(); };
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
            if (modes.Count <= 1) { MessageBox.Show(this, UiText.OnlyTemplate, UiText.DialogTitle); return; }
            var candidates = new List<string>();
            foreach (string name in modes.Order) if (name != currentMode) candidates.Add(name);
            List<string> targets = TemplatePickerDialog.Pick(this, currentMode, candidates);
            if (targets == null || targets.Count == 0) return;
            JMap src = ModeObj(currentMode);
            string[] styleKeys = {
                "width", "gap", "scale", "visible", "showKeys", "keyBoxMode", "showLabels", "labelMode", "showBars",
                "barDirection", "barRadius", "barWidthRatio", "barFade", "keyRadius", "keyHeight",
                "fontSize", "fontFamily", "align", "color", "borderColor", "keyColor", "pressedColor",
                "fontColor", "pressedFontColor", "outline", "height", "speed", "fade", "counter"
            };
            int copied = 0;
            foreach (string name in targets)
            {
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
            Notify(string.Format(UiText.AppearanceCopied, currentMode, copied));
        }

        void LoadLane(JMap supplied = null)
        {
            if (laneCard == null) return;
            int i = selectedSlot;
            bool ok = currentMode != null && i >= 0 && i < bound.Count;
            laneCard.Enabled = ok;
            if (!ok)
            {
                laneCaption.Text = UiText.SelectKey;
                return;
            }
            object[] list = ModeObj(currentMode).Get("keyStyles") as object[];
            JMap style = supplied ?? (list != null && i < list.Length ? list[i] as JMap : null) ?? new JMap();
            laneLoading = true;
            try
            {
                laneCaption.Text = string.Format(UiText.LaneCaption, (i + 1), bound[i]);
                laneLabel.Text = style.Str("label", "");
                laneCustomWidth = style.Num("width", 0) > 0;
                laneWidth.Value = laneCustomWidth ? (decimal)ClampD(style.Num("width", 8), 8, 500) : wNum.Value;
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
            if (!laneCustomWidth) style.Remove("width"); else style.Set("width", (double)laneWidth.Value);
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
            bool ok = s.Length == 0 || s == "auto" || s == UiText.Adaptive || s == "on" || s == "true"
                || s == "yes" || s == UiText.Yes || s == "off" || s == "false" || s == "no" || s == UiText.No
                || double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
            outlineBox.BackColor = ok ? Theme.Field : Color.FromArgb(255, 236, 236);
        }
    }
}
