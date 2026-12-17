using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace KPSOverlaySettings
{
    partial class MainForm
    {
        ListBox modeList;
        Label templateHeading;
        readonly List<string> modeKeys = new List<string>();
        Button delModeBtn;

        // ---- 左侧栏：模板列表 ----------------------------------------------
        void BuildLeftRail(TableLayoutPanel host)
        {
            Panel rail = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Rail,
                Padding = new Padding(12, 12, 12, 12)
            };
            rail.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Theme.Line)) e.Graphics.DrawLine(p, rail.Width - 1, 0, rail.Width - 1, rail.Height);
            };
            host.Controls.Add(rail, 0, 0);

            TableLayoutPanel stack = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                BackColor = Theme.Rail
            };
            stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            stack.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // 标题：模板列表
            stack.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); // 模板列表
            stack.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // 操作按钮
            rail.Controls.Add(stack);

            stack.Controls.Add(templateHeading=new Label
            {
                Text = UiText.TemplateList,
                BackColor=Theme.Card, Dock=DockStyle.Fill, Padding=new Padding(6,5,4,5),
                Font = Theme.UiBold,
                ForeColor = Theme.Text,
                AutoSize = true,
                Margin = new Padding(2, 0, 0, 8)
            }, 0, 0);

            modeList = new ListBox
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None,
                BackColor = Theme.Card,
                ForeColor = Theme.Text,
                Font = Theme.Ui,
                IntegralHeight = false,
                ItemHeight = Theme.Dpi(31),
                DrawMode = DrawMode.OwnerDrawFixed
            };
            modeList.DrawItem += DrawModeListItem;
            modeList.SelectedIndexChanged += delegate
            {
                if (loading) return;
                int idx = modeList.SelectedIndex;
                if (idx >= 0 && idx < modeKeys.Count && modeKeys[idx] != currentMode)
                {
                    LoadMode(modeKeys[idx]);
                    UpdateModeButtons();
                    // 让 OBS 的 ?mode=auto 浏览器源立刻切到该预设（无需保存或改默认模式）
                    activateAfterSave=dirty ? currentMode : null;
                    if(interactive) QueueModeNotification();
                    FocusPreview();
                }
            };
            WireTemplateActions();
            stack.Controls.Add(modeList, 0, 1);

            TableLayoutPanel modeBtns = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                ColumnCount = 2,
                RowCount = 1,
                Margin = new Padding(0, 10, 0, 0),
                BackColor = Theme.Rail
            };
            modeBtns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            modeBtns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            int btnH = Math.Max(Theme.Dpi(32), TextRenderer.MeasureText(UiText.Delete, Theme.Ui).Height + 12);
            Button addBtn = SoftButton(UiText.New);
            delModeBtn = SoftButton(UiText.Delete);
            addBtn.AutoSize = false; addBtn.Padding = new Padding(2, 0, 2, 0); addBtn.Height = btnH; addBtn.Dock = DockStyle.Fill;
            delModeBtn.AutoSize = false; delModeBtn.Padding = new Padding(2, 0, 2, 0); delModeBtn.Height = btnH; delModeBtn.Dock = DockStyle.Fill;
            addBtn.Margin = new Padding(0, 0, 4, 0);
            delModeBtn.Margin = new Padding(4, 0, 0, 0);
            addBtn.Click += OnAddModeClick;
            delModeBtn.Click += DelMode;
            modeBtns.Controls.Add(addBtn, 0, 0);
            modeBtns.Controls.Add(delModeBtn, 1, 0);
            stack.Controls.Add(modeBtns, 0, 2);
        }

        void SetCurrentAsDefault()
        {
            if (currentMode == null || currentMode == store.Root.Str("defaultMode", "")) return;
            BeginAction();
            store.Root.Set("defaultMode", currentMode);
            MarkDirty();
            RefreshModeList();
        }

        int dropSlot=-1;
        void IndicateDrop(int slot)
        {
            if(slot==dropSlot) return;
            dropSlot=slot;
            templateHeading.Text=slot<0?UiText.TemplateList:slot==modeKeys.Count?UiText.MoveToEnd:UiText.InsertHere;
            templateHeading.ForeColor=slot<0?Theme.Text:Theme.AccentDark;
            modeList.Invalidate();
        }
        void WireTemplateActions()
        {
            var menu=new ContextMenuStrip(); modeList.ContextMenuStrip=menu;
            menu.Items.Add(UiText.CopyTemplate,null,delegate { PromptTemplate(true); });
            var setDefault=menu.Items.Add(UiText.SetDefault,null,delegate { SetCurrentAsDefault(); });
            menu.Items.Add(UiText.Rename,null,delegate { PromptTemplate(false); });
            var delete=menu.Items.Add(UiText.DeleteTemplate,null,DelMode);
            menu.Opening+=delegate(object s,System.ComponentModel.CancelEventArgs e) {
                e.Cancel=modeList.SelectedIndex<0;
                delete.Enabled=delModeBtn.Enabled;
                setDefault.Enabled=currentMode!=null && currentMode!=store.Root.Str("defaultMode","");
            };
            Point origin=Point.Empty; string source=null; modeList.AllowDrop=true;
            modeList.MouseDown+=delegate(object sender,MouseEventArgs e) {
                int index=modeList.IndexFromPoint(e.Location); source=null;
                if(e.Button==MouseButtons.Right) modeList.SelectedIndex=index;
                if(e.Button==MouseButtons.Left && index>=0) { origin=e.Location; source=modeKeys[index]; }
            };
            modeList.MouseMove+=delegate(object sender,MouseEventArgs e) {
                if(source==null || e.Button!=MouseButtons.Left) return;
                Size threshold=SystemInformation.DragSize;
                if(Math.Abs(origin.X-e.X)<threshold.Width/2 && Math.Abs(origin.Y-e.Y)<threshold.Height/2) return;
                try { modeList.DoDragDrop(source,DragDropEffects.Move); }
                finally { source=null; IndicateDrop(-1); }
            };
            tips.SetToolTip(modeList,UiText.ReorderHint);
            modeList.DragLeave+=delegate { IndicateDrop(-1); };
            modeList.DragOver+=delegate(object sender,DragEventArgs e) {
                if(source==null) { e.Effect=DragDropEffects.None; return; }
                e.Effect=DragDropEffects.Move;
                var mouse=modeList.PointToClient(new Point(e.X,e.Y));
                int index=modeList.IndexFromPoint(mouse);
                if(index<0) { IndicateDrop(mouse.Y<0?0:modeKeys.Count); return; }
                Rectangle row=modeList.GetItemRectangle(index);
                IndicateDrop(index+(mouse.Y>=row.Top+row.Height/2?1:0));
                if(mouse.Y<6 && modeList.TopIndex>0) modeList.TopIndex--;
                if(mouse.Y>modeList.ClientSize.Height-6 && index<modeKeys.Count-1) modeList.TopIndex++;
            };
            modeList.DragDrop+=delegate(object sender,DragEventArgs e) {
                if(source==null || dropSlot<0) return;
                int from=modeKeys.IndexOf(source);
                if(from>=0) ReorderTemplate(source,dropSlot-(from<dropSlot?1:0));
                IndicateDrop(-1);
            };
            modeList.Disposed+=delegate { menu.Dispose(); };
        }
        void PromptTemplate(bool copy)
        {
            string name=Prompt.Show(UiText.EnterName,copy ? UiText.CopyTemplate : UiText.Rename,currentMode+(copy ? "-copy" : ""),this);
            if(string.IsNullOrWhiteSpace(name) || (!copy && name.Trim()==currentMode)) return;
            if(!ChangeTemplateName(name.Trim(),copy)) MessageBox.Show(this,UiText.NameExists);
        }
        internal bool ChangeTemplateName(string name,bool copy)
        {
            var modes=ConfigStore.Modes(store.Root);
            if(currentMode==null || modes.Has(name)) return false;
            BeginAction(); int index=modes.Order.IndexOf(currentMode);
            modes.Set(name,copy ? ModeObj(currentMode).Clone() : ModeObj(currentMode));
            if(!copy) {
                RenameOwner(name);
                modes.Remove(currentMode); modes.Order.Remove(name); modes.Order.Insert(index,name);
                if(store.Root.Str("defaultMode","")==currentMode) store.Root.Set("defaultMode",name);
            }
            activateAfterSave=name;
            ReloadModes(name); MarkDirty(); return true;
        }
        internal void ReorderTemplate(string name,int index)
        {
            var order=ConfigStore.Modes(store.Root).Order;
            if(order.IndexOf(name)==index) return;
            BeginAction(); order.Remove(name); order.Insert(index,name); RefreshModeList(); MarkDirty();
        }

        void DrawModeListItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= modeKeys.Count) return;
            string key = modeKeys[e.Index];
            bool sel = (e.State & DrawItemState.Selected) != 0;
            bool isDef = key == store.Root.Str("defaultMode", "");
            using (SolidBrush bg = new SolidBrush(sel ? Theme.AccentSoft : Theme.Card))
                e.Graphics.FillRectangle(bg, e.Bounds);
            if (sel)
            {
                using (SolidBrush bar = new SolidBrush(Theme.Accent))
                    e.Graphics.FillRectangle(bar, new Rectangle(e.Bounds.X, e.Bounds.Y + 3, 3, e.Bounds.Height - 6));
            }
            string label = key;
            TextRenderer.DrawText(e.Graphics, label, sel ? Theme.UiBold : Theme.Ui,
                new Rectangle(e.Bounds.X + 10, e.Bounds.Y, e.Bounds.Width - 62, e.Bounds.Height),
                sel ? Theme.AccentDark : Theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
            // Only one row paints a shared boundary, regardless of DPI.
            if(dropSlot==e.Index || (dropSlot==modeKeys.Count && e.Index==dropSlot-1)) {
                int y=dropSlot==e.Index?e.Bounds.Top:e.Bounds.Bottom-1;
                using(var ink=new SolidBrush(Theme.Accent))
                    e.Graphics.FillRectangle(ink,e.Bounds.Left,y,e.Bounds.Width,1);
            }
            if (isDef)
            {
                TextRenderer.DrawText(e.Graphics, UiText.Default, Theme.UiSmall,
                    new Rectangle(e.Bounds.Right - 46, e.Bounds.Y, 40, e.Bounds.Height),
                    Theme.Ok, TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
            }
        }

        static string FormatModeName(string k)
        {
            if (k == "std") return UiText.StandardMode;
            if (k == "taiko") return UiText.TaikoMode;
            if (k == "catch") return UiText.CatchMode;
            if (LinkedCount(k)>0) return string.Format(UiText.ManiaName, LinkedCount(k));
            return k;
        }

        // ---- 模式列表与数据绑定 --------------------------------------------
        void ReloadModes(string select)
        {
            JMap modes = ConfigStore.Modes(store.Root);
            if (select == null || !modes.Has(select)) select = store.Root.Str("defaultMode", null);
            if (select == null || !modes.Has(select)) select = modes.Count > 0 ? modes.Order[0] : null;
            RefreshModeList(select);
            if (select != null) LoadMode(select);
            else { currentMode = null; ClearModeFields(); }
            UpdateModeButtons();
            UpdateDirty();
        }

        void RefreshModeList(string selectOverride = null)
        {
            string target = selectOverride ?? currentMode;
            JMap modes = ConfigStore.Modes(store.Root);
            modeKeys.Clear();
            modeKeys.AddRange(modes.Order);

            bool prevLoading = loading;
            loading = true;
            try
            {
                modeList.BeginUpdate();
                modeList.Items.Clear();
                foreach (string k in modeKeys) modeList.Items.Add(k);
                int idx = target != null ? modeKeys.IndexOf(target) : -1;
                if (idx >= 0) modeList.SelectedIndex = idx;
                modeList.EndUpdate();
                modeList.Invalidate();
            }
            finally { loading = prevLoading; }
            UpdateModeButtons();
        }

        // Coalesce rapid selections and never wait for WM_COPYDATA on the UI thread.
        readonly object modeGate=new object();
        string pendingMode;
        bool sendingMode;
        void QueueModeNotification()
        {
            lock(modeGate) {
                pendingMode=currentMode;
                if(sendingMode) return;
                sendingMode=true;
            }
            System.Threading.ThreadPool.QueueUserWorkItem(delegate {
                while(true) {
                    string target;
                    lock(modeGate) {
                        target=pendingMode; pendingMode=null;
                        if(target==null) { sendingMode=false; return; }
                    }
                    Native.NotifyBackendMode(target);
                }
            });
        }

        void UpdateModeButtons()
        {
            if (delModeBtn != null)
                delModeBtn.Enabled = currentMode != null && ConfigStore.Modes(store.Root).Count > 1;
        }

        JMap ModeObj(string name)
        {
            JMap modes = ConfigStore.Modes(store.Root);
            return modes.Get(name) as JMap;
        }

        void ClearModeFields()
        {
            loading = true;
            bound.Clear(); selectedSlot = recording = -1; RenderSlots();
            scaleNum.Value = 1; wNum.Value = 35; gNum.Value = 4; hNum.Value = 300;
            speedNum.Value = 450;
            alignBox.SelectedIndex = 1;
            visBox.Checked = true; counterBox.Checked = true;

            barF.SetValue(null, false); borderF.SetValue(null, false);
            keyF.SetValue(null, false); pressedF.SetValue(null, false);
            fontF.SetValue(null, false); pressedFontF.SetValue(null, false);
            loading = false;
            RefreshPreview();
        }

        readonly Dictionary<string,string> lastBindingRow=new Dictionary<string,string>();
        void LoadMode(string name)
        {
            if(name==null) return;
            WithFrozenRedraw(delegate {
                bool changed=currentMode!=name;
                if(changed) {
                    if(currentMode!=null) lastBindingRow[currentMode]=editingGame;
                    if(!lastBindingRow.TryGetValue(name,out editingGame)) editingGame="";
                    pages[0].AutoScrollPosition=Point.Empty;
                }
                pages[0].SuspendLayout();
                rowsHost.SuspendLayout();
                try { LoadModeControls(name); }
                finally {
                    loading=false;
                    rowsHost.ResumeLayout(true);
                    pages[0].ResumeLayout(true);
                }
                ArrangeRows();
                pages[0].Invalidate(true);
                UpdateKeyTestStatus();
            });
        }

        void LoadModeControls(string name)
        {
            CancelCapture();
            ReleaseKeycaps();
            currentMode = name;
            JMap m = ModeObj(name);
            loading = true;

            RefreshRoutes();
            object[] keys = (editingGame=="" ? m : Routes.Get(editingGame) as JMap).Get("keys") as object[];
            List<string> ks = new List<string>();
            if (keys != null) foreach (object o in keys) if (o is string) ks.Add((string)o);
            bound.Clear(); bound.AddRange(ks); selectedSlot = recording = -1;
            scaleNum.Value = (decimal)ClampD(m.Num("scale", 1), 0.25, 16);
            wNum.Value = (decimal)ClampD(m.Num("width", 35), 8, 500);
            gNum.Value = (decimal)ClampD(m.Num("gap", 4), 0, 200);
            hNum.Value = (decimal)ClampD(m.Num("height", 300), 40, 2000);
            speedNum.Value = (decimal)ClampD(m.Num("speed", 450), (double)speedNum.Minimum, (double)speedNum.Maximum);
            object ol = m.Get("outline");
            if (ol is bool) outlineBox.Text = ((bool)ol) ? "on" : "off";
            else outlineBox.Text = NumText(ol, "");
            string al = m.Str("align", "center").ToLowerInvariant();
            alignBox.SelectedIndex = al == "left" ? 0 : (al == "right" ? 2 : 1);
            visBox.Checked = m.Bool("visible", true);
            counterBox.Checked = m.Bool("counter", true);

            string bm = m.Str("keyBoxMode", "");
            if (bm == "pressed") keyBoxModeBox.SelectedIndex = 1;
            else if (bm == "none" || bm == "off" || !m.Bool("showKeys", true)) keyBoxModeBox.SelectedIndex = 2;
            else keyBoxModeBox.SelectedIndex = 0;

            string lm = m.Str("labelMode", "");
            if (lm == "pressed") labelModeBox.SelectedIndex = 1;
            else if (lm == "none" || lm == "off" || !m.Bool("showLabels", true)) labelModeBox.SelectedIndex = 2;
            else labelModeBox.SelectedIndex = 0;

            foreach (var e in overlayChecks) e.Value.Checked = m.Bool(e.Key, e.Key != "barFade");
            RenderSlots();
            foreach (var e in overlayNums) e.Value.Value = (decimal)ClampD(m.Num(e.Key, overlayDefaults[e.Key]), (double)e.Value.Minimum, (double)e.Value.Maximum);
            barDirection.SelectedIndex = m.Str("barDirection", "up") == "down" ? 1 : 0;
            keyFamily.Text = m.Str("fontFamily", "");

            squareKeys.Checked=m.Num("keyHeight",0)<=0;
            if(squareKeys.Checked) overlayNums["keyHeight"].Value=wNum.Value;
            SetColorField(barF, m.Get("color"));
            SetColorField(borderF, m.Get("borderColor"));
            SetColorField(keyF, m.Get("keyColor"));
            SetColorField(pressedF, m.Get("pressedColor"));
            SetColorField(fontF, m.Get("fontColor"));
            SetColorField(pressedFontF, m.Get("pressedFontColor"));

            loading = false;
            UpdateAppearanceControlStates();
            RefreshPreview(false,false);
        }

        void FlushMode()
        {
            if (currentMode == null || loading) return;
            JMap m = ModeObj(currentMode);
            if(editingGame!="") ((JMap)Routes.Get(editingGame)).Set("keys",bound.ToArray());
            if(editingGame=="" || assigned[0]==editingGame) m.Set("keys", bound.ToArray());
            m.Set("scale", (double)scaleNum.Value);
            m.Set("width", (double)wNum.Value);
            m.Set("gap", (double)gNum.Value);
            m.Set("height", (double)hNum.Value);
            double sp = (double)speedNum.Value;
            if (sp > 0)
                m.Set("speed", sp);
            string[] aligns = { "left", "center", "right" };
            m.Set("align", aligns[Math.Max(0, Math.Min(2, alignBox.SelectedIndex))]);
            m.Set("visible", visBox.Checked);
            m.Set("counter", counterBox.Checked);

            int bmIdx = keyBoxModeBox.SelectedIndex;
            if (bmIdx == 1) { m.Set("keyBoxMode", "pressed"); m.Set("showKeys", true); }
            else if (bmIdx == 2) { m.Set("showKeys", false); if(m.Has("keyBoxMode")) m.Set("keyBoxMode", "none"); }
            else { if (m.Has("showKeys")) m.Set("showKeys", true); m.Remove("keyBoxMode"); }

            int lmIdx = labelModeBox.SelectedIndex;
            if (lmIdx == 1) { m.Set("labelMode", "pressed"); m.Set("showLabels", true); }
            else if (lmIdx == 2) { m.Set("showLabels", false); if(m.Has("labelMode")) m.Set("labelMode", "none"); }
            else { if (m.Has("showLabels")) m.Set("showLabels", true); m.Remove("labelMode"); }

            foreach (var e in overlayChecks)
            {
                bool def = e.Key != "barFade";
                if (e.Value.Checked != def || m.Has(e.Key)) m.Set(e.Key, e.Value.Checked);
            }
            foreach (var e in overlayNums) SetOrRemoveOptional(m, e.Key, e.Key=="keyHeight" && squareKeys.Checked ? 0 : (double)e.Value.Value, overlayDefaults[e.Key]);
            if (barDirection.SelectedIndex == 1 || m.Has("barDirection")) m.Set("barDirection", barDirection.SelectedIndex == 1 ? "down" : "up");
            if (keyFamily.Text.Trim().Length > 0) m.Set("fontFamily", keyFamily.Text.Trim()); else m.Remove("fontFamily");

            SetOrRemoveOutline(m, "outline", outlineBox.Text);

            SetOrRemoveColor(m, "color", barF);
            SetOrRemoveColor(m, "borderColor", borderF);
            SetOrRemoveColor(m, "keyColor", keyF);
            SetOrRemoveColor(m, "pressedColor", pressedF);
            SetOrRemoveColor(m, "fontColor", fontF);
            SetOrRemoveColor(m, "pressedFontColor", pressedFontF);
        }

        // ---- 模式增删与保存 ------------------------------------------------
        void OnAddModeClick(object s, EventArgs e)
        {
            string raw = Prompt.Show(UiText.EnterName, UiText.NewTemplate, "", this);
            if (string.IsNullOrEmpty(raw)) return;
            string name = raw.Trim();
            if (name.Length == 0) return;
            if (ConfigStore.Modes(store.Root).Has(name))
            {
                MessageBox.Show(string.Format(UiText.TemplateExists, name), UiText.DialogTitle);
                modeList.SelectedIndex=modeKeys.IndexOf(name);
                return;
            }
            OpenPreset(name, 4);
        }

        void OpenPreset(string name, int count)
        {
            JMap modes = ConfigStore.Modes(store.Root);
            if (modes.Has(name)) { ReloadModes(name); return; }
            string seed = count == 2 ? "ZX" : count == 3 ? "ZXC" : count == 4 ? "DFJK"
                : count == 6 ? "SDFJKL" : count == 7 ? "SDF_JKL"
                : count == 8 ? "ASDFJKL;" : count == 9 ? "ASDF_JKL;" : "ASDFGHJKL;";
            foreach (char c in "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789")
                if (seed.IndexOf(c) < 0) seed += c;
            List<string> keys = new List<string>();
            foreach (char c in seed.Substring(0, Math.Min(count, seed.Length)))
                keys.Add(c == '_' ? "Space" : c.ToString());
            JMap m = new JMap();
            m.Set("keys", keys.ToArray());
            m.Set("width", 35.0); m.Set("gap", 4.0); m.Set("scale", 1.0);
            m.Set("visible", true); m.Set("align", "center");
            m.Set("color", "#8C7BFF"); m.Set("height", 300.0); m.Set("speed", 450.0);
            m.Set("fade", 70.0); m.Set("barFade", false); m.Set("counter", true);
            BeginAction();
            modes.Set(name, m);
            activateAfterSave=name;
            if(modes.Count==1) store.Root.Set("defaultMode",name);
            MarkDirty();
            ReloadModes(name);
        }

        void DelMode(object s, EventArgs e)
        {
            if (currentMode == null) return;
            JMap modes = ConfigStore.Modes(store.Root);
            if (modes.Count <= 1) { MessageBox.Show(UiText.KeepTemplate, UiText.DialogTitle); return; }
            if (MessageBox.Show(string.Format(UiText.ConfirmDelete, currentMode), UiText.DialogTitle,
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            BeginAction();
            RenameOwner("");
            modes.Remove(currentMode);
            activateAfterSave=null;
            currentMode = null;
            if (!modes.Has(store.Root.Str("defaultMode", "")))
                foreach (string k in modes.Order) { store.Root.Set("defaultMode", k); break; }
            MarkDirty();
            ReloadModes(null);
        }
    }
}
