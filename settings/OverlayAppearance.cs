using System;
using System.Drawing;
using System.IO;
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
            var card=new SectionCard("悬浮窗外观","背景适用于整个悬浮窗，组件样式可以单独调整。");
            bool updating=false;
            var actions=Flow(); actions.WrapContents=true;
            var simple=SoftButton("隐藏背景和边框"); var reset=SoftButton("恢复默认外观");
            actions.Controls.AddRange(new Control[]{simple,reset}); card.AddWide(actions);
            var kind=backgroundKind=MakeCombo("透明","纯色","图片");
            var baseColor=backgroundColor=new ColorField();
            var opacity=MakeNum(0,100,0,false);
            var border=MakeCheck("显示外边框");
            var choose=SoftButton("选择背景图片…");
            var forget=MiniButton("移除图片");
            var filename=new Label { Height=Theme.Dpi(20),AutoEllipsis=true,Font=Theme.UiSmall,ForeColor=Theme.Muted };
            card.AddRow("窗口背景",kind); card.AddRow("背景颜色",baseColor);
            var pictures=Flow(); pictures.WrapContents=true; pictures.Controls.AddRange(new Control[]{choose,forget});
            card.AddWide(pictures); card.AddWide(filename);
            card.AddRow("背景不透明度",opacity,"%"); card.AddWide(border);
            var part=MakeCombo("按键轨迹","按键框","KPS 统计","KPS 曲线");
            card.AddRow("调整组件",part);
            var flags=Flow(); flags.WrapContents=true;
            var plate=MakeCheck("显示背景"); var edge=MakeCheck("显示边框");
            var text=MakeCheck("文字"); var grid=MakeCheck("显示网格");
            flags.Controls.AddRange(new Control[]{plate,edge,text,grid}); card.AddWide(flags);
            var fill=new ColorField(); var line=new ColorField(); var ink=new ColorField(); var data=new ColorField();
            card.AddRow("组件背景色",fill); card.AddRow("边框颜色",line);
            card.AddRow("文字颜色",ink); card.AddRow("内容颜色",data);
            var revert=SoftButton("恢复当前组件的默认样式"); card.AddWide(revert);
            Action bind=delegate {
                updating=true;
                try {
                    int i=part.SelectedIndex;
                    var s=o.Styles[i];
                    kind.SelectedIndex=o.Backdrop;
                    baseColor.SetValue(o.Surface,false); opacity.Value=o.BgOpacity; border.Checked=o.OuterBorder;
                    RowVisible(baseColor,o.Backdrop==1);
                    RowVisible(opacity,o.Backdrop!=0);
                    pictures.Visible=filename.Visible=o.Backdrop==2;
                    filename.Text=File.Exists(o.Picture)?Path.GetFileName(o.Picture):"未找到图片，使用纯色背景";
                    plate.Checked=s.Plate; edge.Checked=s.Border; text.Checked=s.Labels; grid.Checked=s.Grid;
                    text.Visible=i!=0; grid.Visible=i==3;
                    text.Text=i==1?"显示按键绑定":i==2?"显示统计项名称":"显示坐标刻度";
                    fill.SetValue(s.Fill,false); line.SetValue(s.Edge,false); ink.SetValue(s.Ink,false); data.SetValue(s.Data,false);
                    RowVisible(fill,s.Plate); RowVisible(line,s.Border); RowVisible(ink,i!=0 && (s.Labels || i==1));
                var table=(TableLayoutPanel)data.Parent;
                table.GetControlFromPosition(0,table.GetRow(data)).Text=new[]{"按键轨迹颜色","按下时的颜色","数值颜色","曲线颜色"}[i];
                    tips.SetToolTip(data,new[]{"按键轨迹颜色","按下时的颜色","数值颜色，默认跟随 KPS 分段配色","曲线颜色"}[i]);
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
            Action pick=delegate {
                string file=BackgroundPicture.Choose(this);
                if(file!=null) { o.Picture=file; o.Backdrop=2; bind(); save(); }
                else bind();
            };
            choose.Click+=delegate { pick(); };
            forget.Click+=delegate { o.Picture=""; o.Backdrop=0; bind(); save(); };
            kind.SelectedIndexChanged+=delegate {
                if(updating) return;
                if(kind.SelectedIndex==2 && !File.Exists(o.Picture)) { pick(); return; }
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
