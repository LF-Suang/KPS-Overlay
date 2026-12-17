using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace KPSOverlaySettings
{
    partial class MainForm
    {
        readonly BackgroundPicture wallpaper=new BackgroundPicture();
        readonly List<Control> backgrounds=new List<Control>();
        readonly List<Button> primaries=new List<Button>();
        Color editorBase=Theme.Bg;
        int pictureStrength;
        string appearanceFile;
        internal bool HasWallpaper { get; private set; }

        void InitializeAppearance()
        {
            appearanceFile=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)),"appearance.json");
            RegisterAppearance(this);
            ApplyAppearance(OverlayForm.ReadState(appearanceFile));
        }

        void RegisterAppearance(Control c)
        {
            if(c is ColorField) return;
            var button=c as Button;
            if(button!=null && !(c is TopTabButton) && c.BackColor==Theme.DefaultAccent) primaries.Add(button);
            if(c is Panel && (c.BackColor==Theme.Bg || c.BackColor==Theme.Rail)) {
                backgrounds.Add(c);
                if(!(c is SectionCard) && !(c is BufferedCanvas))
                    c.Paint+=delegate(object sender,PaintEventArgs e){ DrawWallpaper((Control)sender,e.Graphics,false); };
            }
            foreach(Control child in c.Controls) RegisterAppearance(child);
        }

        internal void DrawWallpaper(Control c,Graphics g,bool card)
        {
            if(!HasWallpaper) return;
            Bitmap img=wallpaper.Cover(ClientSize,pictureStrength);
            if(img==null) return;
            Point pos=Point.Empty;
            for(Control node=c;node!=null && node!=this;node=node.Parent) pos.Offset(node.Left,node.Top);
            g.DrawImageUnscaled(img,-pos.X,-pos.Y);
            if(card) using(var veil=new SolidBrush(Color.FromArgb(207,Color.White))) g.FillRectangle(veil,c.ClientRectangle);
        }

        void ApplyAppearance(JMap style)
        {
            Theme.SetAccent(ColorUtil.Alpha(ColorUtil.Parse(style.Get("accent"),Theme.DefaultAccent),255));
            editorBase=ColorUtil.Alpha(ColorUtil.Parse(style.Get("background"),Theme.Bg),255);
            pictureStrength=(int)ClampD(style.Num("strength",65),0,100);
            string file=style.Str("picture","");
            HasWallpaper=wallpaper.SetSource(file) && pictureStrength>0;
            if(!HasWallpaper && file.Length>0 && pictureStrength>0) Notify(UiText.BackgroundUnavailable);
            foreach(var c in backgrounds) c.BackColor=editorBase;
            foreach(var b in primaries) {
                b.BackColor=Theme.Accent; b.ForeColor=Theme.OnAccent;
            }
            foreach(var tab in navButtons) tab.Active=tab.Active;
            foreach(var tab in new[]{liveTab,historyTab,splitSourceTab,mergedSourceTab}) tab.Active=tab.Active;
            foreach(Button slot in laneSlots.Controls) {
                bool chosen=laneSlots.Controls.IndexOf(slot)==selectedSlot;
                slot.BackColor=chosen?Theme.Accent:Theme.Field;
                slot.ForeColor=chosen?Theme.OnAccent:Theme.Text;
            }
            PaintSelection();
            Invalidate(true);
        }

        void EditAppearance()
        {
            var original=OverlayForm.ReadState(appearanceFile);
            using(var dialog=new Form { Text=UiText.EditorAppearance,Font=Theme.Ui,BackColor=Theme.Bg,Icon=appIcon,
                ClientSize=new Size(Theme.Dpi(456),Theme.Dpi(390)), Padding=new Padding(Theme.Dpi(12)),
                FormBorderStyle=FormBorderStyle.FixedDialog,ShowInTaskbar=false,MaximizeBox=false,MinimizeBox=false,
                StartPosition=FormStartPosition.CenterParent,AutoScaleMode=AutoScaleMode.None }) {
                var card=new SectionCard(UiText.EditorAppearance);
                var accent=new ColorField(); var background=new ColorField();
                var presets=Flow();
                foreach(Color color in new[]{Theme.DefaultAccent,Color.FromArgb(41,109,222),Color.FromArgb(0,139,128),
                    Color.FromArgb(198,69,126),Color.FromArgb(218,104,35),Color.FromArgb(43,54,77)}) {
                    var chip=new Button { FlatStyle=FlatStyle.Flat, BackColor=color, Size=new Size(Theme.Dpi(32),Theme.Dpi(23)),
                        AccessibleName=ColorUtil.Hex(color),Cursor=Cursors.Hand };
                    chip.FlatAppearance.BorderSize=0; chip.Click+=delegate { accent.SetValue(color,true); };
                    presets.Controls.Add(chip);
                }
                card.AddWide(presets);
                card.AddRow(UiText.Accent,accent); card.AddRow(UiText.WindowBackground,background);
                string picture=original.Str("picture","");
                var buttons=Flow(); var choose=SoftButton(UiText.ChooseImage); var remove=SoftButton(UiText.Remove);
                buttons.Controls.AddRange(new Control[]{choose,remove}); card.AddWide(buttons);
                var filename=new Label {AutoEllipsis=true,Height=Theme.Dpi(20),ForeColor=Theme.Muted,Font=Theme.UiSmall};
                card.AddWide(filename);
                var opacity=MakeNum(0,100,0,false);
                card.AddRow(UiText.ImageOpacity,opacity,"%");
                var actions=Flow(); actions.Dock=DockStyle.Bottom;
                var reset=SoftButton(UiText.RestoreDefaults); var cancel=SoftButton(UiText.Cancel); var save=PrimaryButton(UiText.SaveAppearance);
                cancel.DialogResult=DialogResult.Cancel; dialog.CancelButton=cancel;
                actions.Controls.AddRange(new Control[]{reset,cancel,save});
                dialog.Controls.Add(card); dialog.Controls.Add(actions);
                bool syncing=false;
                Func<JMap> read=delegate {
                    var style=new JMap();
                    style.Set("accent",ColorUtil.Hex(accent.Value??Theme.DefaultAccent));
                    style.Set("background",ColorUtil.Hex(background.Value??Theme.Bg));
                    style.Set("picture",picture); style.Set("strength",(int)opacity.Value);
                    return style;
                };
                Action change=delegate {
                    if(syncing) return;
                    bool has=!String.IsNullOrEmpty(picture);
                    filename.Text=has?Path.GetFileName(picture):UiText.NoBackground;
                    remove.Enabled=opacity.Enabled=has;
                    ApplyAppearance(read());
                    save.BackColor=Theme.Accent; save.ForeColor=Theme.OnAccent;
                };
                Action<JMap> show=delegate(JMap style) {
                    syncing=true;
                    accent.SetValue(ColorUtil.Parse(style.Get("accent"),Theme.DefaultAccent),false);
                    background.SetValue(ColorUtil.Parse(style.Get("background"),Theme.Bg),false);
                    picture=style.Str("picture",""); opacity.Value=ClampNum(opacity,style.Num("strength",65));
                    syncing=false; change();
                };
                accent.ValueChanged+=delegate { change(); }; background.ValueChanged+=delegate { change(); };
                opacity.ValueChanged+=delegate { change(); };
                choose.Click+=delegate { var file=BackgroundPicture.Choose(dialog); if(file!=null) { picture=file; change(); } };
                remove.Click+=delegate { picture=""; change(); };
                reset.Click+=delegate { show(new JMap()); };
                save.Click+=delegate {
                    try {
                        var style=read();
                        OverlayForm.UpdateState(appearanceFile,delegate(JMap target) {
                            foreach(string key in style.Order) target.Set(key,style.Get(key));
                        });
                        dialog.DialogResult=DialogResult.OK;
                    } catch(Exception ex) { MessageBox.Show(dialog,ex.Message,UiText.AppearanceSaveFailed); }
                };
                show(original);
                if(dialog.ShowDialog(this)!=DialogResult.OK) ApplyAppearance(original);
            }
        }
    }
}
