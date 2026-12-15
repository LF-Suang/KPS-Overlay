using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace KPSOverlaySettings
{
    partial class MainForm
    {
        // Page 0: 键位与单键
        readonly List<string> bound = new List<string>();
        Panel caps;
        Label captureHint;
        int recording = -1, selectedSlot = -1;
        ComboBox keyCount;

        readonly HashSet<int> pressedSlots = new HashSet<int>();

        void ReleaseKeycaps()
        {
            if (pressedSlots.Count==0) return;
            pressedSlots.Clear();
            PaintSelection();
        }

        bool HighlightKeycap(int vk,bool down)
        {
            for(int i=0;i<bound.Count;i++) {
                if(KeyNames.VkFor(bound[i])!=vk) continue;
                if(down) pressedSlots.Add(i); else pressedSlots.Remove(i);
                PaintSelection();
                return true;
            }
            return false;
        }

        readonly List<string> captureDraft = new List<string>();
        bool batchCapture;
        Button rebindAll;


        // Parse a game identifier, never a template name.
        static int LinkedCount(string name)
        {
            int n;
            if (String.IsNullOrEmpty(name) || !name.EndsWith("k",StringComparison.Ordinal) ||
                !Int32.TryParse(name.Substring(0,name.Length-1),out n)) return 0;
            return n>=1 && n<=18 && name==n+"k" ? n : 0;
        }

        const int ManualLimit = 10;
        const string SeedKeys = "A S D F Space J K L ; Q W E R T Y U I O P Z X C V B N M G H 1 2 3 4 5 6 7 8 9 0";
        void ChooseCount(int count)
        {
            if(currentMode==null || count<1 || count>ManualLimit) return;
            if(LinkedCount(editingGame)==0) ResizeKeys(count);
        }

        // Keep the native button background, but never wrap a key name onto a second line.
        sealed class KeyButton : Button
        {
            string caption="";
            public string Caption {
                set { if(caption!=value) { caption=value; Invalidate(); } }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                const TextFormatFlags flags=TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix |
                    TextFormatFlags.NoPadding | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter;
                var area=Rectangle.Inflate(ClientRectangle,-2,0);
                if(area.Width<=0) return;
                var font=Theme.UiBold;
                if(caption.Length>1 && TextRenderer.MeasureText(e.Graphics,caption,font,Size.Empty,flags).Width>area.Width)
                    font=Theme.UiSmall;
                TextRenderer.DrawText(e.Graphics,caption,font,area,ForeColor,flags | TextFormatFlags.EndEllipsis);
            }
        }

        sealed class KeyRow
        {
            public Panel Host, Keys;
            public Button Name, Rebind;
            public ComboBox Count;
            public Label Hint;
        }
        readonly Dictionary<string,KeyRow> keyRows=new Dictionary<string,KeyRow>();
        Panel rowsHost;
        bool arrangingRows;

        void BuildPageKeys(Panel page)
        {
            var routeCard=BuildRouteCard();
            rowsHost=new Panel { Dock=DockStyle.Top, BackColor=Theme.Bg, Height=1 };
            rowsHost.SizeChanged+=delegate { ArrangeRows(); };
            page.ClientSizeChanged+=delegate {
                int pad=Math.Max(8,(page.ClientSize.Width-Theme.Dpi(1040))/2);
                page.Padding=new Padding(pad,8,pad,0);
            };
            AddCards(page,routeCard,rowsHost);
        }

        void SelectBindingRow(string id)
        {
            if(editingGame==id) return;
            CancelCapture();
            ReleaseKeycaps();
            editingGame=id;
            bound.Clear();
            var source=id=="" ? ModeObj(currentMode) : (JMap)Routes.Get(id);
            foreach(object key in (object[])source.Get("keys")) bound.Add((string)key);
            selectedSlot=0;
            RenderSlots();
            RefreshPreview(false,false);
        }

        KeyRow CreateKeyRow(string id)
        {
            var r=new KeyRow();
            r.Host=new Panel { BackColor=Theme.Card };
            r.Name=SoftButton(id=="" ? "手动键位" : FormatModeName(id));
            r.Name.Padding=Padding.Empty;
            r.Name.FlatAppearance.BorderSize=0;
            r.Name.Click+=delegate { CancelCapture(); SelectBindingRow(id); };
            r.Rebind=PrimaryButton("重新绑定");
            r.Rebind.Padding=Padding.Empty;
            r.Rebind.AccessibleName=r.Name.Text+" 重新绑定";
            r.Rebind.Click+=delegate {
                if(recording>=0 && editingGame==id) { CancelCapture(); return; }
                SelectBindingRow(id); BeginCapture(0,true);
            };
            primaries.Add(r.Rebind);
            r.Host.Disposed+=delegate { primaries.Remove(r.Rebind); };
            r.Count=MakeCombo();
            r.Count.Visible=LinkedCount(id)==0;
            for(int i=1;i<=ManualLimit;i++) r.Count.Items.Add(i+" 键");
            r.Count.SelectionChangeCommitted+=delegate {
                int n=r.Count.SelectedIndex+1;
                SelectBindingRow(id); ChooseCount(n);
            };
            r.Hint=new Label { AutoEllipsis=true,Font=Theme.UiSmall,ForeColor=Theme.AccentDark,TextAlign=ContentAlignment.MiddleLeft };
            r.Keys=new Panel { BackColor=Theme.Card };
            r.Host.Controls.AddRange(new Control[]{r.Name,r.Count,r.Rebind,r.Keys,r.Hint});
            r.Host.Paint+=delegate(object sender,PaintEventArgs e) {
                using(var p=new Pen(id==editingGame ? Theme.Accent : Theme.Line))
                    e.Graphics.DrawRectangle(p,0,0,r.Host.Width-1,r.Host.Height-1);
            };
            rowsHost.Controls.Add(r.Host);
            return r;
        }

        void ArrangeRows()
        {
            if(arrangingRows || rowsHost==null || rowsHost.ClientSize.Width<10) return;
            arrangingRows=true;
            rowsHost.SuspendLayout();
            try {
                int y=0, pad=Theme.Dpi(10), gap=Theme.Dpi(5), width=rowsHost.ClientSize.Width;
                foreach(string id in assigned) {
                    KeyRow r;
                    if(!keyRows.TryGetValue(id,out r)) continue;
                    int n=r.Keys.Controls.Count, inner=Math.Max(1,width-2*pad);
                    int available=inner-Theme.Dpi(188)-gap*2;
                    bool inline=LinkedCount(id)>0 && available>=n*Theme.Dpi(46);
                    int keyWidth=inline ? available : inner;
                    int cols=Math.Max(1,Math.Min(n,(keyWidth+gap)/Theme.Dpi(46)));
                    int keyH=Theme.Dpi(36), head=Theme.Dpi(32);
                    int keyArea=((n+cols-1)/cols)*(keyH+gap);
                    if(inline) head=keyH;
                    int top=inline ? pad : pad+head+gap;
                    bool capturing=recording>=0 && id==editingGame;
                    r.Host.SetBounds(0,y,width,top+keyArea+pad-gap+(capturing?Theme.Dpi(25):0));
                    r.Name.AutoSize=r.Rebind.AutoSize=false;
                    r.Name.SetBounds(pad,pad,Theme.Dpi(96),head);
                    r.Count.SetBounds(r.Name.Right+gap,pad+gap,Theme.Dpi(70),head);
                    r.Rebind.SetBounds(width-pad-Theme.Dpi(92),pad,Theme.Dpi(92),head);
                    r.Keys.SetBounds(inline ? r.Name.Right+gap : pad,top,keyWidth,keyArea);
                    for(int i=0;i<n;i++) {
                        int col=i%cols;
                        int left=col*(keyWidth+gap)/cols, right=(col+1)*(keyWidth+gap)/cols-gap;
                        r.Keys.Controls[i].SetBounds(left,i/cols*(keyH+gap),Math.Max(1,right-left),keyH);
                    }
                    r.Hint.Visible=capturing;
                    r.Hint.SetBounds(pad,top+keyArea,inner,Theme.Dpi(22));
                    y+=r.Host.Height+pad;
                }
                rowsHost.Height=Math.Max(1,y);
            } finally { rowsHost.ResumeLayout(); arrangingRows=false; }
        }

        void RenderBindingRows()
        {
            // Drop references to the old active row before removing its controls.
            caps=null; keyCount=null; rebindAll=null; captureHint=null;
            foreach(string old in new List<string>(keyRows.Keys)) {
                if(assigned.Contains(old)) continue;
                keyRows[old].Host.Dispose(); keyRows.Remove(old);
            }
            foreach(string id in assigned) {
                KeyRow row;
                if(!keyRows.TryGetValue(id,out row)) keyRows[id]=row=CreateKeyRow(id);
                bool active=id==editingGame;
                var keys=active ? bound.ToArray() : Array.ConvertAll((object[])((JMap)Routes.Get(id)).Get("keys"),x=>(string)x);
                row.Name.BackColor=active ? Theme.AccentSoft : Theme.Card;
                row.Name.ForeColor=active ? Theme.AccentDark : Theme.Text;
                row.Host.Invalidate();
                while(row.Count.Items.Count>ManualLimit) row.Count.Items.RemoveAt(ManualLimit);
                if(keys.Length>ManualLimit) row.Count.Items.Add(keys.Length+" 键");
                row.Count.SelectedIndex=Math.Min(ManualLimit,keys.Length-1);
                while(row.Keys.Controls.Count>keys.Length) row.Keys.Controls[row.Keys.Controls.Count-1].Dispose();
                for(int i=0;i<keys.Length;i++) {
                    int slot=i;
                    if(i>=row.Keys.Controls.Count) {
                        var b=new KeyButton { FlatStyle=FlatStyle.Flat,TabStop=false,Cursor=Cursors.Hand,Tag=i };
                        b.FlatAppearance.BorderColor=Theme.Line;
                        b.Click+=delegate { SelectBindingRow(id); BeginCapture(slot); };
                        row.Keys.Controls.Add(b);
                    }
                    var key=(KeyButton)row.Keys.Controls[i];
                    key.Caption=keys[i];
                    key.AccessibleName=row.Name.Text+" 第 "+(i+1)+" 键 "+keys[i];
                    key.BackColor=Theme.Field; key.ForeColor=Theme.Text;
                }
                if(active) {
                    caps=row.Keys; rebindAll=row.Rebind; keyCount=row.Count; captureHint=row.Hint;
                }
            }
            ArrangeRows();
        }

        void ResizeKeys(int count)
        {
            if(currentMode==null || count<1 || count>ManualLimit || count==bound.Count) return;
            CancelCapture(); BeginAction();
            while(bound.Count>count) { if(editingGame=="") ShiftLaneStyles(ModeObj(currentMode),bound.Count-1,false); bound.RemoveAt(bound.Count-1); }
            foreach(string key in SeedKeys.Split(' ')) {
                if(bound.Count==count) break;
                if(!IsBoundVk(KeyNames.VkFor(key))) bound.Add(key);
            }
            selectedSlot=Math.Min(selectedSlot,count-1); SyncBindings();
        }

        // ---- 键位录键与单键覆写 --------------------------------------------
        internal static void ShiftLaneStyles(JMap m, int index, bool insert)
        {
            object[] a = m.Get("keyStyles") as object[];
            if (a == null || index < 0 || index >= a.Length) return;
            List<object> list = new List<object>(a);
            if (insert) list.Insert(index, null); else list.RemoveAt(index);
            m.Set("keyStyles", list.ToArray());
        }

        void BeginCapture(int slot,bool sequence=false)
        {
            if (slot<0 || slot>bound.Count || currentMode==null || (sequence && bound.Count==0)) return;
            ReleaseKeycaps();
            captureDraft.Clear();
            batchCapture=sequence;
            selectedSlot=slot;
            recording=slot;
            LoadLane();
            ShowCaptureStep();
        }

        void ShowCaptureStep()
        {
            PaintSelection();
            rebindAll.Text="取消录制";
            ArrangeRows();
            captureHint.Text=batchCapture
                ? "请按下第 "+(recording+1)+" / "+bound.Count+" 个键，全部按完后自动保存。按 Esc 取消。"
                : "请按下第 "+(recording+1)+" 列的新按键。按 Esc 取消。";
            UpdateKeyTestStatus();
        }

        void CancelCapture()
        {
            if (recording<0 && !batchCapture) return;
            batchCapture=false;
            captureDraft.Clear();
            recording=-1;
            rebindAll.Text="重新绑定";
            ArrangeRows();
            captureHint.Text="";
            PaintSelection();
            UpdateKeyTestStatus();
        }

        void PaintSelection()
        {
            if(caps==null || caps.IsDisposed) return;
            foreach(KeyButton b in caps.Controls) {
                int i=(int)b.Tag;
                if(i>=bound.Count) continue;
                b.Caption=i==recording ? "…" : i<captureDraft.Count ? captureDraft[i] : bound[i];
                bool pressed=pressedSlots.Contains(i);
                b.BackColor=pressed ? Theme.Accent : i==recording ? Theme.AccentSoft : Theme.Field;
                b.ForeColor=pressed ? Theme.OnAccent : Theme.Text;
                b.FlatAppearance.BorderColor=i==recording ? Theme.Accent : Theme.Line;
            }
        }

        void RenderSlots()
        {
            ReleaseKeycaps();
            if(currentMode==null) { assigned.Clear(); caps=null; }
            RenderBindingRows();
            selectedSlot=Math.Max(0,Math.Min(bound.Count-1,selectedSlot));
            while(laneSlots.Controls.Count>0) laneSlots.Controls[0].Dispose();
            for(int i=0;i<bound.Count;i++) { int slot=i; var b=MiniButton(bound[i]); b.Click+=delegate { selectedSlot=slot; LoadLane(); }; laneSlots.Controls.Add(b); }
            LoadLane();
        }

        void SyncBindings() { RenderSlots(); RefreshPreview(); MarkDirty(); }

        // ---- 全局键盘消息过滤：确保无输入框时按键永远能测试预览 ------------
        static bool IsEditingTextInput(Control target)
        {
            for (Control c = target; c != null; c = c.Parent)
            {
                TextBoxBase box = c as TextBoxBase;
                if (box != null && !box.ReadOnly) return true;
                if (c is NumericUpDown) return true;
                ComboBox combo = c as ComboBox;
                if (combo != null && (combo.DroppedDown || combo.DropDownStyle != ComboBoxStyle.DropDownList)) return true;
            }
            return false;
        }

        public bool PreFilterMessage(ref Message msg)
        {
            if(msg.Msg==0x20A) return RouteWheel(ref msg);
            bool down = msg.Msg == 0x100 || msg.Msg == 0x104;
            bool up = msg.Msg == 0x101 || msg.Msg == 0x105;
            if (!down && !up) return false;
            if (ActiveForm != this && (popup == null || ActiveForm != popup)) return false;

            long flags = msg.LParam.ToInt64();
            int vk = msg.WParam.ToInt32();
            bool repeat = down && (flags & (1L << 30)) != 0;

            Control target = Control.FromChildHandle(msg.HWnd) ?? ActiveControl;
            bool editing = IsEditingTextInput(target);
            if (recording<0 && !editing && down && vk=='Z' && (ModifierKeys & Keys.Control)!=0) { if(!repeat) Undo(); return true; }

            // 若中文输入法拦截按键（VK_PROCESSKEY = 0xE5），在非文本编辑状态下通过扫描码还原真实键位
            if (vk == 0xE5 && (!editing || recording >= 0))
            {
                uint sc = (uint)((flags >> 16) & 0xFF);
                uint mapped = Native.MapVirtualKey(sc, 1);
                if (mapped != 0) vk = (int)mapped;
            }

            if (recording >= 0)
            {
                if (!down) return true;
                if (repeat) return true;
                if (vk == 27) CancelCapture();
                else BindRecorded(vk, flags);
                return true;
            }

            // 在输入框中按 Esc 立即退回预览区，方便马上按键盘测试
            if (editing && down && vk == 27)
            {
                FocusPreview();
                return true;
            }

            if (historyTab.Active) return false;
            if (activePage==0 && !editing) {
                int key=PhysicalVk(vk,flags);
                if(repeat) return IsBoundVk(key);
                if(!HighlightKeycap(key,down)) return false;
                preview.Input(key,down); return true;
            }
            if (preview != null && (!down || !editing))
            {
                int pvk = PhysicalVk(vk, flags);
                if (!repeat)
                {
                    bool matched = preview.Input(pvk, down);
                    // 若命中当前模式绑定键且未在编辑文本，拦截该按键，防止 Space/Enter/方向键误触按钮或列表
                    if (matched && !editing) return true;
                }
                else if (!editing && IsBoundVk(pvk))
                {
                    return true;
                }
            }
            return false;
        }

        bool IsBoundVk(int vk)
        {
            for (int i = 0; i < bound.Count; i++)
                if (KeyNames.VkFor(bound[i]) == vk) return true;
            return false;
        }

        static int PhysicalVk(int vk, long flags)
        {
            if (vk == 0x10) return ((flags >> 16) & 255) == 0x36 ? 0xA1 : 0xA0;
            if (vk == 0x11) return (flags & (1L << 24)) != 0 ? 0xA3 : 0xA2;
            if (vk == 0x12) return (flags & (1L << 24)) != 0 ? 0xA5 : 0xA4;
            return vk;
        }

        void BindRecorded(int vk, long flags)
        {
            vk = PhysicalVk(vk, flags);
            string key = null;
            foreach (string name in KeyNames.PreferredNames)
                if (KeyNames.VkFor(name) == vk) { key = name; break; }
            if (key == null && ((vk >= 'A' && vk <= 'Z') || (vk >= '0' && vk <= '9'))) key = ((char)vk).ToString();
            if (key == null) key = "0x" + vk.ToString("X2");
            if (KeyNames.VkFor(key) < 0) { captureHint.Text = "不支持此按键，请重试或按 Esc。"; return; }
            // Batch input compares only the draft so swaps never conflict with the old layout.
            var used = batchCapture ? captureDraft : bound;
            for (int i=0; i<used.Count; i++) {
                if ((batchCapture || i!=recording) && KeyNames.VkFor(used[i])==vk) {
                    captureHint.Text=key+" 已用于第 "+(i+1)+" 列，请换一个键或按 Esc。";
                    return;
                }
            }
            if(batchCapture) {
                captureDraft.Add(key);
                if(captureDraft.Count<bound.Count) {
                    recording=captureDraft.Count;
                    ShowCaptureStep();
                    return;
                }
            }
            BeginAction();
            if(batchCapture) {
                bound.Clear();
                bound.AddRange(captureDraft);
            } else if(recording==bound.Count) {
                ShiftLaneStyles(ModeObj(currentMode), recording, true);
                bound.Add(key);
            } else bound[recording]=key;
            CancelCapture();
            SyncBindings();
            UpdateKeyTestStatus();
        }
    }
}
