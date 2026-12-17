// KPS Overlay 设置编辑器基础控件与绘制工具
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace KPSOverlaySettings
{
    static class Gfx
    {
        public static GraphicsPath Round(Rectangle r, int radius)
        {
            GraphicsPath p = new GraphicsPath();
            int d = Math.Max(1, radius * 2);
            if (radius <= 0 || r.Width <= 0 || r.Height <= 0) { p.AddRectangle(r); return p; }
            d = Math.Min(d, Math.Min(r.Width, r.Height));
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void FillRound(Graphics g, Rectangle r, int radius, Color fill, Color? border, float borderW)
        {
            if (r.Width < 1 || r.Height < 1) return;
            using (GraphicsPath p = Round(r, radius))
            using (SolidBrush b = new SolidBrush(fill))
            {
                SmoothingMode old = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.FillPath(b, p);
                if (border.HasValue)
                    using (Pen pen = new Pen(border.Value, borderW)) g.DrawPath(pen, p);
                g.SmoothingMode = old;
            }
        }

        public static void Text(Graphics g, string s, Font f, Color c, RectangleF r, StringAlignment h, StringAlignment v)
        {
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = h;
                sf.LineAlignment = v;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                using (SolidBrush b = new SolidBrush(c)) g.DrawString(s, f, b, r, sf);
            }
        }
    }

    sealed class FieldCombo : ComboBox
    {
        internal void UseFieldStyle()
        {
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Theme.Field);
            int inset=Theme.Dpi(4);
            var bounds=new Rectangle(inset,0,Math.Max(1,Width-inset-Theme.Dpi(18)),Height);
            TextRenderer.DrawText(e.Graphics,Text,Font,bounds,Enabled?Theme.Text:SystemColors.GrayText,
                TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|
                TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);
            InputFrame.Arrow(e.Graphics,Width-Theme.Dpi(8),Height/2,1);
        }
        protected override void OnSelectedIndexChanged(EventArgs e)
        {
            base.OnSelectedIndexChanged(e); Invalidate();
        }
    }

    // Native editors keep their keyboard, focus and mouse-wheel behavior.
    // Give every field the same border, inset and baseline regardless of control type.
    sealed class InputFrame : Panel
    {
        readonly Control editor;
        public static Control Wrap(Control field)
        {
            if(field is ComboBox || field is NumericUpDown || field is TextBox)
                return new InputFrame(field);
            return field;
        }
        InputFrame(Control field)
        {
            editor=field;
            BackColor=field.BackColor=Theme.Field;
            field.ForeColor=Theme.Text;
            field.Font=Theme.Ui;
            field.Margin=Padding.Empty;
            var num=field as NumericUpDown;
            var text=field as TextBox;
            var combo=field as ComboBox;
            if(num!=null) {
                num.BorderStyle=BorderStyle.None;
                foreach(Control part in num.Controls) if(!(part is TextBoxBase))
                    part.Paint+=delegate(object sender,PaintEventArgs e) {
                        var bounds=((Control)sender).ClientRectangle;
                        e.Graphics.Clear(Theme.Field);
                        Arrow(e.Graphics,bounds.Width/2,bounds.Height/4,-1);
                        Arrow(e.Graphics,bounds.Width/2,bounds.Height*3/4,1);
                    };
            }
            if(text!=null) text.BorderStyle=BorderStyle.None;
            if(combo!=null) {
                if(combo is FieldCombo) ((FieldCombo)combo).UseFieldStyle();
                combo.FlatStyle=FlatStyle.Flat;
                combo.DrawMode=DrawMode.OwnerDrawFixed;
                combo.ItemHeight=Theme.Ui.Height+2;
                combo.DrawItem+=delegate(object sender,DrawItemEventArgs e) {
                    bool closed=(e.State&DrawItemState.ComboBoxEdit)!=0;
                    bool selected=!closed && (e.State&DrawItemState.Selected)!=0;
                    var bounds=e.Bounds;
                    using(var brush=new SolidBrush(selected?Theme.AccentSoft:Theme.Field))
                        e.Graphics.FillRectangle(brush,bounds);
                    if(e.Index<0 || e.Index>=combo.Items.Count) return;
                    bounds.X+=Theme.Dpi(3); bounds.Width-=Theme.Dpi(3);
                    TextRenderer.DrawText(e.Graphics,combo.GetItemText(combo.Items[e.Index]),Theme.Ui,bounds,
                        combo.Enabled ? (selected?Theme.AccentDark:Theme.Text) : SystemColors.GrayText,
                        TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding);
                };
            }
            Height=Math.Max(Theme.Dpi(28),Theme.Ui.Height+12);
            Width=field.Width;
            Controls.Add(field);
            SetStyle(ControlStyles.ResizeRedraw|ControlStyles.OptimizedDoubleBuffer,true);
            Enter+=delegate { Invalidate(); };
            Leave+=delegate { Invalidate(); };
            MouseDown+=delegate { if(!field.Enabled) return; field.Focus(); if(combo!=null) combo.DroppedDown=true; };
            PositionEditor();
        }
        void PositionEditor()
        {
            if(editor==null) return;
            int left=editor is ComboBox ? Theme.Dpi(1) : Theme.Dpi(5);
            editor.SetBounds(left,Math.Max(1,(Height-editor.Height)/2),Math.Max(1,Width-left-3),editor.Height);
        }
        internal static void Arrow(Graphics g,int x,int y,int direction)
        {
            int d=Theme.Dpi(3);
            using(var pen=new Pen(Theme.Muted,Math.Max(1,Theme.Dpi(1)))) {
                g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.DrawLines(pen,new[]{new Point(x-d,y-direction*d/2),new Point(x,y+direction*d/2),new Point(x+d,y-direction*d/2)});
            }
        }
        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e); PositionEditor();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            ControlPaint.DrawBorder(e.Graphics,ClientRectangle,ContainsFocus?Theme.Accent:Color.FromArgb(188,196,215),ButtonBorderStyle.Solid);
        }
    }

    sealed class SectionCard : Panel
    {
        readonly string title;
        readonly string subtitle;
        readonly TableLayoutPanel body;
        Button fold;
        bool folded;
        internal void AllowFolding(bool initiallyClosed)
        {
            fold=new Button { FlatStyle=FlatStyle.Flat, BackColor=Theme.Field, ForeColor=Theme.Muted, Font=Theme.UiSmall,
                AutoSize=false, Width=Theme.Dpi(66), Height=Theme.Dpi(24), Cursor=Cursors.Hand, AccessibleName=string.Format(UiText.ToggleGroup, title) };
            fold.FlatAppearance.BorderSize=0;
            Controls.Add(fold);
            Action position=delegate { fold.Location=new Point(Width-Theme.Dpi(80),Theme.Dpi(7)); };
            position(); SizeChanged+=delegate { position(); };
            fold.Click+=delegate { SetFolded(!folded); };
            MouseClick+=delegate(object sender,MouseEventArgs e) {
                if(e.Button==MouseButtons.Left && e.Y<Theme.Dpi(35)) SetFolded(!folded);
            };
            SetFolded(initiallyClosed);
        }
        internal bool Folded { get { return folded; } }
        internal void SetFolded(bool value)
        {
            if (fold == null) return;
            folded=value;
            fold.Text=value?UiText.Expand:UiText.Collapse;
            body.Visible=!value;
            AutoSize=!value;
            if(value) Height=Theme.Dpi(49);
            if(Parent!=null) Parent.PerformLayout();
            Invalidate();
        }

        public SectionCard(string title, string subtitle = null)
        {
            this.title = title;
            this.subtitle = subtitle;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Bg;
            Dock = DockStyle.Top;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(Theme.Dpi(16), subtitle == null ? Theme.Dpi(35) : Theme.Dpi(54), Theme.Dpi(16), Theme.Dpi(20));
            Margin = new Padding(0, 0, 0, Theme.Dpi(12));

            body = new TableLayoutPanel();
            body.Dock = DockStyle.Top;
            body.AutoSize = true;
            body.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            body.ColumnCount = 3;
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.Dpi(96)));
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.Dpi(78)));
            body.Padding=new Padding(0,0,0,Theme.Dpi(3));
            body.BackColor = Color.Transparent;
            Controls.Add(body);
            body.SizeChanged+=delegate {
                if(!folded && Parent!=null) Parent.PerformLayout(this,"PreferredSize");
            };
        }

        public override Size GetPreferredSize(Size proposedSize)
        {
            if(folded || body==null) return base.GetPreferredSize(proposedSize);
            // Use the wrapped height at the actual docked width, including scrollbars.
            return new Size(Width,Padding.Vertical+body.Height);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (Width < 4 || Height < 4) return;
            int bottom = Height - Theme.Dpi(10);
            if (bottom < 20) bottom = Height - 1;
            var main=FindForm() as MainForm;
            var box=new Rectangle(0,0,Width-1,bottom);
            if(main!=null) main.DrawWallpaper(this,g,false);
            Gfx.FillRound(g,box,10,Theme.Card,Theme.Line,1);
            if(main!=null && main.HasWallpaper) {
                var saved=g.Save();
                using(var path=Gfx.Round(box,10)) g.SetClip(path,CombineMode.Intersect);
                main.DrawWallpaper(this,g,true);
                g.Restore(saved);
            }
            Gfx.Text(g, title, Theme.UiSection, Theme.Text, new Rectangle(Theme.Dpi(14), Theme.Dpi(7), Width - Theme.Dpi(28), Theme.Dpi(24)),
                StringAlignment.Near, StringAlignment.Center);
            if (!folded && !string.IsNullOrEmpty(subtitle))
            {
                Gfx.Text(g, subtitle, Theme.UiSmall, Theme.Muted, new Rectangle(Theme.Dpi(14), Theme.Dpi(30), Width - Theme.Dpi(28), Theme.Dpi(20)),
                    StringAlignment.Near, StringAlignment.Center);
            }

        }

        public Control AddRow(string label, Control ctrl, string unit = null)
        {
            int r = body.RowCount;
            body.RowCount = r + 1;
            body.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            Label lab = new Label();
            lab.Text = label;
            lab.Dock = DockStyle.Fill;
            lab.TextAlign = ContentAlignment.MiddleLeft;
            lab.ForeColor = Theme.Text;
            lab.Font = Theme.Ui;
            lab.Margin = new Padding(0, 0, 8, 0);
            body.Controls.Add(lab, 0, r);

            var original=ctrl;
            ctrl=InputFrame.Wrap(ctrl);
            ctrl.Margin = new Padding(0, Theme.Dpi(3), 0, Theme.Dpi(3));
            if (ctrl is CheckBox) ctrl.Anchor = AnchorStyles.Left;
            else ctrl.Dock = DockStyle.Fill;
            body.Controls.Add(ctrl, 1, r);

            Label h = new Label();
            h.Text = unit ?? "";
            h.Dock = DockStyle.Fill;
            h.TextAlign = ContentAlignment.MiddleLeft;
            h.ForeColor = Theme.Muted;
            h.Font = Theme.UiSmall;
            h.Margin = new Padding(8, 0, 0, 0);
            if(string.IsNullOrEmpty(unit)) { body.SetColumnSpan(ctrl,2); h.Dispose(); }
            else body.Controls.Add(h, 2, r);
            return original;
        }

        // 双列紧凑行：适合 X/Y 偏移、宽/高等成对参数
        public void AddPair(string label1, Control c1, string label2, Control c2)
        {
            TableLayoutPanel pair = new TableLayoutPanel();
            pair.ColumnCount = 4;
            pair.RowCount = 1;
            pair.AutoSize = true;
            pair.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            pair.BackColor = Color.Transparent;
            pair.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.Dpi(96)));
            pair.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            pair.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.Dpi(108)));
            pair.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

            Label l1 = new Label { Text = label1, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Theme.Text, Font = Theme.Ui, Margin = new Padding(0, 0, 4, 0) };
            Label l2 = new Label { Text = label2, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Theme.Text, Font = Theme.Ui, Margin = new Padding(12, 0, 4, 0) };
            c1=InputFrame.Wrap(c1); c2=InputFrame.Wrap(c2);
            c1.Margin=c2.Margin=Padding.Empty;
            if (!(c1 is CheckBox)) c1.Dock = DockStyle.Fill; else c1.Anchor = AnchorStyles.Left;
            if (!(c2 is CheckBox)) c2.Dock = DockStyle.Fill; else c2.Anchor = AnchorStyles.Left;
            pair.Controls.Add(l1, 0, 0);
            pair.Controls.Add(c1, 1, 0);
            pair.Controls.Add(l2, 2, 0);
            pair.Controls.Add(c2, 3, 0);
            AddWide(pair, 0);
            pair.Margin=new Padding(0,Theme.Dpi(3),0,Theme.Dpi(3));
        }

        public Control AddWide(Control ctrl, int padTop = 4)
        {
            int r = body.RowCount;
            body.RowCount = r + 1;
            body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            ctrl.Margin = new Padding(0, padTop + 2, 0, 4);
            ctrl.Dock = DockStyle.Top;
            body.Controls.Add(ctrl, 0, r);
            body.SetColumnSpan(ctrl, 3);
            return ctrl;
        }
    }

    sealed class ColorField : TableLayoutPanel
    {
        readonly Button swatch;
        readonly Button clear;
        Color? value;
        public event EventHandler ValueChanged;
        public static readonly System.Collections.Generic.List<Color> SavedPalette = new System.Collections.Generic.List<Color>();
        public static event EventHandler PaletteChanged;

        public static void NotifyPaletteChanged()
        {
            if (PaletteChanged != null) PaletteChanged(null, EventArgs.Empty);
        }

        public ColorField()
        {
            ColumnCount = 2;
            RowCount = 1;
            Margin = new Padding(0);
            int h = Theme.Dpi(28);
            RowStyles.Add(new RowStyle(SizeType.Absolute, h));
            ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.Dpi(30)));
            Height = h;

            swatch = new Button();
            swatch.FlatStyle = FlatStyle.Flat;
            swatch.FlatAppearance.BorderColor = Theme.Line;
            swatch.FlatAppearance.BorderSize = 1;
            swatch.Dock = DockStyle.Fill;
            swatch.Margin = new Padding(0, 0, 4, 0);
            swatch.Cursor = Cursors.Hand;
            swatch.Click += Pick;
            Controls.Add(swatch, 0, 0);

            clear = new Button();
            clear.Text = "×";
            clear.FlatStyle = FlatStyle.Flat;
            clear.FlatAppearance.BorderColor = Theme.Line;
            clear.FlatAppearance.BorderSize = 1;
            clear.ForeColor = Theme.Muted;
            clear.BackColor = Theme.Field;
            clear.Dock = DockStyle.Fill;
            clear.Margin = new Padding(0);
            clear.Cursor = Cursors.Hand;
            clear.Click += delegate { SetValue(null, true); };
            Controls.Add(clear, 1, 0);

            SetValue(null, false);
        }

        void Pick(object s, EventArgs e)
        {
            Color initial = value.HasValue ? value.Value : Theme.Accent;
            Color chosen;
            if (ColorPickerDialog.Pick(this, initial, out chosen))
                SetValue(chosen, true);
        }

        public Color? Value { get { return value; } }

        public void SetValue(Color? v, bool fire)
        {
            value = v;
            bool has = v.HasValue;
            swatch.BackColor = has ? v.Value : Theme.Field;
            swatch.ForeColor = has ? ColorUtil.TextOn(v.Value) : Theme.Muted;
            swatch.Font = has ? Theme.UiMono : Theme.UiSmall;
            swatch.Text = has ? ColorUtil.Hex(v.Value) : UiText.Default;
            clear.Enabled = has;
            clear.ForeColor = has ? Theme.Muted : Color.FromArgb(205, 210, 222);
            if (fire && ValueChanged != null) ValueChanged(this, EventArgs.Empty);
        }
    }

    // 现代选色弹窗：支持直接输入 Hex、全局共享收藏色板（左键选用、右键删除）、一键打开系统调色盘
    sealed class ColorPickerDialog : Form
    {
        Color current;
        readonly Panel previewBox;
        readonly TextBox hexBox;
        readonly FlowLayoutPanel palettePanel;
        readonly Label statusLabel;
        bool syncing;

        static readonly Color[] QuickPresets = new Color[]
        {
            Color.White, Color.FromArgb(97, 216, 243), Color.FromArgb(167, 251, 253), Color.FromArgb(0, 255, 255),
            Color.FromArgb(140, 123, 255), Color.FromArgb(255, 165, 0), Color.FromArgb(255, 210, 74), Color.FromArgb(255, 77, 106),
            Color.FromArgb(85, 224, 160), Color.FromArgb(255, 105, 180), Color.FromArgb(40, 44, 60), Color.Black
        };

        ColorPickerDialog(Color initial)
        {
            current = initial;
            Text = UiText.ChooseColor;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = Theme.Card;
            Font = Theme.Ui;
            ClientSize = new Size(Theme.Dpi(380), Theme.Dpi(340));

            int pad = Theme.Dpi(16);
            int innerW = ClientSize.Width - pad * 2;

            // 顶部：当前颜色预览 + Hex 输入 + 系统调色盘
            previewBox = new Panel { Location = new Point(pad, pad), Size = new Size(Theme.Dpi(54), Theme.Dpi(54)), BorderStyle = BorderStyle.FixedSingle };
            Controls.Add(previewBox);

            Label hexLab = new Label { Text = UiText.HexCode, AutoSize = true, ForeColor = Theme.Muted, Font = Theme.UiSmall, Location = new Point(pad + Theme.Dpi(66), pad) };
            Controls.Add(hexLab);

            hexBox = new TextBox { Font = Theme.UiMono, BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Field, Location = new Point(pad + Theme.Dpi(66), pad + Theme.Dpi(20)), Width = Theme.Dpi(110) };
            hexBox.TextChanged += delegate
            {
                if (syncing) return;
                Color parsed = ColorUtil.Parse(hexBox.Text, Color.Empty);
                if (!parsed.IsEmpty) SetColor(parsed, false);
            };
            Controls.Add(hexBox);

            Button sysBtn = new Button
            {
                Text = UiText.SystemPalette,
                FlatStyle = FlatStyle.Flat,
                BackColor = Theme.Field,
                ForeColor = Theme.Text,
                Location = new Point(pad + Theme.Dpi(186), pad + Theme.Dpi(18)),
                Size = new Size(innerW - Theme.Dpi(186), Theme.Dpi(28)),
                Cursor = Cursors.Hand
            };
            sysBtn.FlatAppearance.BorderColor = Theme.Line;
            sysBtn.Click += delegate
            {
                using (ColorDialog d = new ColorDialog { FullOpen = true, AnyColor = true, Color = current })
                {
                    if (d.ShowDialog(this) == DialogResult.OK) SetColor(d.Color, true);
                }
            };
            Controls.Add(sysBtn);

            // 常用快捷色
            Label qLab = new Label { Text = UiText.CommonColors, AutoSize = true, ForeColor = Theme.Muted, Font = Theme.UiSmall, Location = new Point(pad, pad + Theme.Dpi(68)) };
            Controls.Add(qLab);

            FlowLayoutPanel quickPanel = new FlowLayoutPanel { Location = new Point(pad, pad + Theme.Dpi(88)), Size = new Size(innerW, Theme.Dpi(34)), WrapContents = false };
            foreach (Color c in QuickPresets)
            {
                Color cc = c;
                Button b = MakeSwatch(cc, false);
                b.Click += delegate { SetColor(cc, true); };
                quickPanel.Controls.Add(b);
            }
            Controls.Add(quickPanel);

            // 我的收藏颜色（全部模板通用）
            Label favLab = new Label { Text = UiText.FavoriteColors, AutoSize = true, ForeColor = Theme.Muted, Font = Theme.UiSmall, Location = new Point(pad, pad + Theme.Dpi(130)) };
            Controls.Add(favLab);

            palettePanel = new FlowLayoutPanel { Location = new Point(pad, pad + Theme.Dpi(152)), Size = new Size(innerW, Theme.Dpi(74)), WrapContents = true };
            Controls.Add(palettePanel);

            Button addFavBtn = new Button
            {
                Text = UiText.AddFavorite,
                FlatStyle = FlatStyle.Flat,
                BackColor = Theme.AccentSoft,
                ForeColor = Theme.AccentDark,
                Font = Theme.UiBold,
                Location = new Point(pad, pad + Theme.Dpi(232)),
                Size = new Size(Theme.Dpi(140), Theme.Dpi(30)),
                Cursor = Cursors.Hand
            };
            addFavBtn.FlatAppearance.BorderColor = Theme.Accent;
            addFavBtn.Click += delegate
            {
                string hex = ColorUtil.Hex(current);
                bool exists = ColorField.SavedPalette.Exists(delegate(Color x) { return ColorUtil.Hex(x) == hex; });
                if (exists)
                {
                    statusLabel.Text = string.Format(UiText.AlreadyFavorite, hex);
                    return;
                }
                if (ColorField.SavedPalette.Count >= 16) ColorField.SavedPalette.RemoveAt(0);
                ColorField.SavedPalette.Add(current);
                ColorField.NotifyPaletteChanged();
                RenderPalette();
                statusLabel.Text = string.Format(UiText.FavoriteAdded, hex);
            };
            Controls.Add(addFavBtn);

            statusLabel = new Label
            {
                Location = new Point(pad + Theme.Dpi(150), pad + Theme.Dpi(238)),
                Size = new Size(innerW - Theme.Dpi(150), Theme.Dpi(22)),
                ForeColor = Theme.Ok,
                Font = Theme.UiSmall
            };
            Controls.Add(statusLabel);

            Button ok = new Button { Text = UiText.Accept, DialogResult = DialogResult.OK, BackColor = Theme.Accent, ForeColor = Theme.OnAccent, Font = Theme.UiBold, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand };
            ok.FlatAppearance.BorderSize = 0;
            ok.SetBounds(ClientSize.Width - pad - Theme.Dpi(86), ClientSize.Height - pad - Theme.Dpi(32), Theme.Dpi(86), Theme.Dpi(32));
            Controls.Add(ok);

            Button cancel = new Button { Text = UiText.Cancel, DialogResult = DialogResult.Cancel, BackColor = Theme.Card, ForeColor = Theme.Text, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand };
            cancel.FlatAppearance.BorderColor = Theme.Line;
            cancel.SetBounds(ClientSize.Width - pad - Theme.Dpi(180), ClientSize.Height - pad - Theme.Dpi(32), Theme.Dpi(86), Theme.Dpi(32));
            Controls.Add(cancel);

            AcceptButton = ok;
            CancelButton = cancel;

            SetColor(initial, true);
            RenderPalette();
        }

        Button MakeSwatch(Color c, bool allowRightClick)
        {
            int sz = Theme.Dpi(26);
            Button b = new Button
            {
                Size = new Size(sz, sz),
                Margin = new Padding(0, 0, Theme.Dpi(5), Theme.Dpi(5)),
                FlatStyle = FlatStyle.Flat,
                BackColor = c,
                Cursor = Cursors.Hand,
                TabStop = false
            };
            b.FlatAppearance.BorderColor = Theme.Line;
            b.FlatAppearance.BorderSize = 1;
            return b;
        }

        void RenderPalette()
        {
            palettePanel.Controls.Clear();
            if (ColorField.SavedPalette.Count == 0)
            {
                palettePanel.Controls.Add(new Label
                {
                    Text = UiText.NoFavorites,
                    AutoSize = true,
                    ForeColor = Theme.Muted,
                    Font = Theme.UiSmall,
                    Margin = new Padding(0, Theme.Dpi(8), 0, 0)
                });
                return;
            }
            for (int i = 0; i < ColorField.SavedPalette.Count; i++)
            {
                int idx = i;
                Color c = ColorField.SavedPalette[i];
                Button b = MakeSwatch(c, true);
                b.MouseUp += delegate(object s, MouseEventArgs e)
                {
                    if (e.Button == MouseButtons.Right)
                    {
                        ColorField.SavedPalette.RemoveAt(idx);
                        ColorField.NotifyPaletteChanged();
                        RenderPalette();
                        statusLabel.Text = UiText.FavoriteRemoved;
                    }
                    else if (e.Button == MouseButtons.Left)
                    {
                        SetColor(c, true);
                    }
                };
                palettePanel.Controls.Add(b);
            }
        }

        void SetColor(Color c, bool updateBox)
        {
            current = c;
            previewBox.BackColor = c;
            if (updateBox)
            {
                syncing = true;
                hexBox.Text = ColorUtil.Hex(c);
                syncing = false;
            }
        }

        public static bool Pick(IWin32Window owner, Color initial, out Color chosen)
        {
            using (ColorPickerDialog dlg = new ColorPickerDialog(initial))
            {
                if (dlg.ShowDialog(owner) == DialogResult.OK)
                {
                    chosen = dlg.current;
                    return true;
                }
                chosen = initial;
                return false;
            }
        }
    }

    sealed class Prompt : Form
    {
        TextBox box;
        public static string Show(string label, string title, string initial, IWin32Window owner)
        {
            using (Prompt p = new Prompt())
            {
                p.Text = title;
                p.ClientSize = new Size(340, 134);
                p.FormBorderStyle = FormBorderStyle.FixedDialog;
                p.StartPosition = FormStartPosition.CenterParent;
                p.MaximizeBox = false;
                p.MinimizeBox = false;
                p.BackColor = Theme.Card;
                p.Font = Theme.Ui;
                Label l = new Label { Text = label, AutoSize = true, Location = new Point(16, 14), ForeColor = Theme.Muted };
                p.Controls.Add(l);
                p.box = new TextBox { Text = initial, Font = Theme.UiMono, BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Field };
                p.box.SetBounds(16, 40, 308, 26);
                p.Controls.Add(p.box);
                Button ok = new Button { Text = UiText.Accept, DialogResult = DialogResult.OK, BackColor = Theme.Accent, ForeColor = Theme.OnAccent, FlatStyle = FlatStyle.Flat };
                ok.FlatAppearance.BorderSize = 0;
                ok.SetBounds(244, 84, 80, 30);
                p.Controls.Add(ok);
                Button cancel = new Button { Text = UiText.Cancel, DialogResult = DialogResult.Cancel, FlatStyle = FlatStyle.Flat };
                cancel.FlatAppearance.BorderColor = Theme.Line;
                cancel.SetBounds(156, 84, 80, 30);
                p.Controls.Add(cancel);
                p.AcceptButton = ok;
                p.CancelButton = cancel;
                return p.ShowDialog(owner) == DialogResult.OK ? p.box.Text : null;
            }
        }
    }

    sealed class TopTabButton : Button
    {
        bool active;
        bool compact;
        public bool Active
        {
            get { return active; }
            set
            {
                active = value;
                BackColor = value ? Theme.Card : Theme.Bg;
                ForeColor = value ? Theme.AccentDark : Theme.Muted;
                UpdateFont();
                Invalidate();
            }
        }

        public bool Compact
        {
            get { return compact; }
            set
            {
                if (compact == value) return;
                compact = value;
                UpdateFont();
                Invalidate();
            }
        }

        void UpdateFont()
        {
            Font = compact ? (active ? Theme.UiSmallBold : Theme.UiSmall) : (active ? Theme.UiBold : Theme.Ui);
        }

        public TopTabButton(string text)
        {
            Text = text;
            Height = Theme.Dpi(34);
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(Theme.Dpi(12), 2, Theme.Dpi(12), 4);
            Margin = new Padding(0, 0, 4, 0);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            FlatAppearance.MouseOverBackColor = Theme.Field;
            Cursor = Cursors.Hand;
            UseVisualStyleBackColor = false;
            BackColor = Theme.Bg;
            ForeColor = Theme.Muted;
            Font = Theme.Ui;
            TabStop = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            using (SolidBrush bg = new SolidBrush(BackColor))
                e.Graphics.FillRectangle(bg, ClientRectangle);
            const TextFormatFlags flags = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix |
                TextFormatFlags.NoPadding | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis;
            Rectangle textRect = new Rectangle(2, 0, Math.Max(1, Width - 4), Math.Max(1, Height - 3));
            TextRenderer.DrawText(e.Graphics, Text, Font, textRect, ForeColor, flags);
            if (active)
            {
                using (SolidBrush b = new SolidBrush(Theme.Accent))
                    e.Graphics.FillRectangle(b, new Rectangle(8, Height - 3, Math.Max(1, Width - 16), 3));
            }
        }
    }

    sealed class TemplatePickerDialog : Form
    {
        readonly CheckedListBox list;
        readonly Button okBtn;

        TemplatePickerDialog(string sourceName, System.Collections.Generic.IList<string> candidates)
        {
            Text = UiText.CopyTargetTitle;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = Theme.Card;
            Font = Theme.Ui;
            ClientSize = new Size(Theme.Dpi(380), Theme.Dpi(330));

            int pad = Theme.Dpi(16);
            int innerW = ClientSize.Width - pad * 2;

            Label hint = new Label
            {
                Text = string.Format(UiText.CopyTargetHint, sourceName),
                Location = new Point(pad, pad),
                Size = new Size(innerW, Theme.Dpi(40)),
                ForeColor = Theme.Text,
                Font = Theme.Ui
            };
            Controls.Add(hint);

            list = new CheckedListBox
            {
                Location = new Point(pad, pad + Theme.Dpi(46)),
                Size = new Size(innerW, Theme.Dpi(188)),
                CheckOnClick = true,
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = Theme.Field,
                ForeColor = Theme.Text,
                Font = Theme.Ui
            };
            foreach (string name in candidates) list.Items.Add(name, false);
            Controls.Add(list);

            int btnY = ClientSize.Height - pad - Theme.Dpi(32);
            Button allBtn = new Button
            {
                Text = UiText.SelectAll,
                Location = new Point(pad, btnY),
                Size = new Size(Theme.Dpi(64), Theme.Dpi(30)),
                FlatStyle = FlatStyle.Flat,
                BackColor = Theme.Field,
                ForeColor = Theme.Text,
                Cursor = Cursors.Hand
            };
            allBtn.FlatAppearance.BorderColor = Theme.Line;
            allBtn.Click += delegate { for (int i = 0; i < list.Items.Count; i++) list.SetItemChecked(i, true); };
            Controls.Add(allBtn);

            Button noneBtn = new Button
            {
                Text = UiText.ClearSelection,
                Location = new Point(pad + Theme.Dpi(72), btnY),
                Size = new Size(Theme.Dpi(82), Theme.Dpi(30)),
                FlatStyle = FlatStyle.Flat,
                BackColor = Theme.Field,
                ForeColor = Theme.Text,
                Cursor = Cursors.Hand
            };
            noneBtn.FlatAppearance.BorderColor = Theme.Line;
            noneBtn.Click += delegate { for (int i = 0; i < list.Items.Count; i++) list.SetItemChecked(i, false); };
            Controls.Add(noneBtn);

            okBtn = new Button
            {
                Text = UiText.Accept,
                Location = new Point(ClientSize.Width - pad - Theme.Dpi(148), btnY),
                Size = new Size(Theme.Dpi(70), Theme.Dpi(30)),
                FlatStyle = FlatStyle.Flat,
                BackColor = Theme.Accent,
                ForeColor = Theme.OnAccent,
                Cursor = Cursors.Hand
            };
            okBtn.FlatAppearance.BorderSize = 0;
            okBtn.Click += delegate
            {
                if (list.CheckedItems.Count == 0)
                {
                    MessageBox.Show(this, UiText.SelectAtLeastOneTemplate, UiText.DialogTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.Add(okBtn);

            Button cancelBtn = new Button
            {
                Text = UiText.Cancel,
                DialogResult = DialogResult.Cancel,
                Location = new Point(ClientSize.Width - pad - Theme.Dpi(70), btnY),
                Size = new Size(Theme.Dpi(70), Theme.Dpi(30)),
                FlatStyle = FlatStyle.Flat,
                BackColor = Theme.Field,
                ForeColor = Theme.Text,
                Cursor = Cursors.Hand
            };
            cancelBtn.FlatAppearance.BorderColor = Theme.Line;
            Controls.Add(cancelBtn);

            AcceptButton = okBtn;
            CancelButton = cancelBtn;
        }

        public static System.Collections.Generic.List<string> Pick(IWin32Window owner, string sourceName, System.Collections.Generic.IList<string> candidates)
        {
            using (TemplatePickerDialog dlg = new TemplatePickerDialog(sourceName, candidates))
            {
                if (dlg.ShowDialog(owner) != DialogResult.OK) return null;
                var selected = new System.Collections.Generic.List<string>();
                foreach (object item in dlg.list.CheckedItems) selected.Add(item.ToString());
                return selected;
            }
        }
    }
}
