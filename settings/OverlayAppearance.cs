using System;
using System.Drawing;
using System.Windows.Forms;

namespace KPSOverlaySettings
{
    sealed class ModuleStyle
    {
        internal bool Plate,Border,Labels,Grid;
        internal Color? Fill,Edge,Ink,Data;

        internal static ModuleStyle Read(string id,JMap source)
        {
            var s=source??new JMap();
            bool framed=id=="keys" || id=="graph";
            return new ModuleStyle {
                Plate=s.Bool("plate",framed), Border=s.Bool("border",framed),
                Labels=s.Bool("labels",true), Grid=s.Bool("grid",true),
                Fill=Optional(s,"fill"), Edge=Optional(s,"edge"), Ink=Optional(s,"ink"), Data=Optional(s,"data")
            };
        }
        static Color? Optional(JMap s,string name)
        {
            return s.Has(name)?(Color?)ColorUtil.Parse(s.Get(name),Color.White):null;
        }
        internal JMap Store()
        {
            var s=new JMap();
            s.Set("plate",Plate); s.Set("border",Border); s.Set("labels",Labels); s.Set("grid",Grid);
            if(Fill.HasValue) s.Set("fill",ColorUtil.Hex(Fill.Value));
            if(Edge.HasValue) s.Set("edge",ColorUtil.Hex(Edge.Value));
            if(Ink.HasValue) s.Set("ink",ColorUtil.Hex(Ink.Value));
            if(Data.HasValue) s.Set("data",ColorUtil.Hex(Data.Value));
            return s;
        }
    }

    partial class MainForm
    {
        Action<ClassicOptions> reloadSkin;
        ComboBox backgroundKind;
        ColorField backgroundColor;
        SectionCard DesktopAppearance(ClassicOptions o,Action save)
        {
            var card=new SectionCard(UiText.OverlayAppearance);
            bool updating=false;
            var actions=Flow(); actions.WrapContents=true;
            var simple=SoftButton(UiText.HideFrame); var reset=SoftButton(UiText.ResetAppearance);
            actions.Controls.AddRange(new Control[]{simple,reset}); card.AddWide(actions);
            var kind=backgroundKind=MakeCombo(UiText.Transparent,UiText.Solid);
            var baseColor=backgroundColor=new ColorField();
            var opacity=MakeNum(0,100,0,false);
            var border=MakeCheck(UiText.OuterBorder);
            card.AddRow(UiText.WindowBackdrop,kind); card.AddRow(UiText.BackgroundColor,baseColor);
            card.AddRow(UiText.BackgroundOpacity,opacity,"%"); card.AddWide(border);
            var part=MakeCombo(UiText.TrailsModule,UiText.KeyBoxes,UiText.KpsStatsModule,UiText.KpsGraph);
            card.AddRow(UiText.EditModule,part);
            var flags=Flow(); flags.WrapContents=true;
            var plate=MakeCheck(UiText.ShowBackground); var edge=MakeCheck(UiText.ShowBorder);
            var text=MakeCheck(UiText.Text); var grid=MakeCheck(UiText.ShowGrid);
            flags.Controls.AddRange(new Control[]{plate,edge,text,grid}); card.AddWide(flags);
            var fill=new ColorField(); var line=new ColorField(); var ink=new ColorField(); var data=new ColorField();
            card.AddPair(UiText.ModuleBackground,fill,UiText.BorderColor,line);
            card.AddPair(UiText.TextColor,ink,UiText.ContentColor,data);
            var revert=SoftButton(UiText.ResetModule); card.AddWide(revert);
            Action bind=delegate {
                updating=true;
                try {
                    int i=part.SelectedIndex;
                    var s=o.Styles[i];
                    kind.SelectedIndex=o.Backdrop==2 ? -1 : o.Backdrop;
                    baseColor.SetValue(o.Surface,false); opacity.Value=o.BgOpacity; border.Checked=o.OuterBorder;
                    RowVisible(baseColor,o.Backdrop==1);
                    RowVisible(opacity,o.Backdrop!=0);
                    plate.Checked=s.Plate; edge.Checked=s.Border; text.Checked=s.Labels; grid.Checked=s.Grid;
                    text.Visible=i!=0; grid.Visible=i==3;
                    text.Text=i==1?UiText.ShowBindings:i==2?UiText.ShowStatLabels:UiText.ShowTicks;
                    fill.SetValue(s.Fill,false); line.SetValue(s.Edge,false); ink.SetValue(s.Ink,false); data.SetValue(s.Data,false);
                    RowVisible(fill,true); RowVisible(line,true); ink.Enabled=i!=0;
                var table=(TableLayoutPanel)data.Parent;
                table.GetControlFromPosition(2,0).Text=new[]{UiText.BarColor,UiText.PressedColor,UiText.ValueColor,UiText.CurveColor}[i];
                    tips.SetToolTip(data,new[]{UiText.BarColor,UiText.PressedColor,UiText.ValueColorHint,UiText.CurveColor}[i]);
                } finally { updating=false; }
            };
            Action change=delegate {
                if(updating) return;
                o.Surface=baseColor.Value??ClassicOptions.DefaultSurface;
                o.BgOpacity=(int)opacity.Value; o.OuterBorder=border.Checked;
                var s=o.Styles[part.SelectedIndex];
                s.Plate=plate.Checked; s.Border=edge.Checked; s.Labels=text.Checked; s.Grid=grid.Checked;
                s.Fill=fill.Value; s.Edge=line.Value; s.Ink=ink.Value; s.Data=data.Value;
                bind(); save();
            };
            part.SelectedIndex=o.Bars?0:o.KeyBoxes?1:o.Metrics?2:3; bind();
            part.SelectedIndexChanged+=delegate { bind(); };
            foreach(var c in new[]{plate,edge,text,grid,border}) c.CheckedChanged+=delegate { change(); };
            foreach(var c in new[]{baseColor,fill,line,ink,data}) c.ValueChanged+=delegate { change(); };
            opacity.ValueChanged+=delegate { if(!updating) { o.BgOpacity=(int)opacity.Value; save(); } };
            kind.SelectedIndexChanged+=delegate {
                if(updating || kind.SelectedIndex<0) return;
                o.Backdrop=kind.SelectedIndex; o.OuterBorder=o.Backdrop==1;
                bind(); save();
            };
            revert.Click+=delegate {
                int i=part.SelectedIndex;
                o.Styles[i]=ModuleStyle.Read(ClassicOptions.Modules[i],null); bind(); save();
            };
            simple.Click+=delegate {
                o.Backdrop=0; o.OuterBorder=false;
                for(int i=0;i<4;i++) {
                    var s=o.Styles[i]; s.Plate=s.Border=s.Grid=false; s.Labels=i==1;
                }
                bind(); save();
            };
            reset.Click+=delegate {
                o.Backdrop=1; o.BgOpacity=85; o.Surface=ClassicOptions.DefaultSurface; o.Picture=""; o.OuterBorder=true;
                for(int i=0;i<4;i++) o.Styles[i]=ModuleStyle.Read(ClassicOptions.Modules[i],null);
                bind(); save();
            };
            reloadSkin=delegate(ClassicOptions value) { o=value; bind(); };
            return card;
        }
    }
}
