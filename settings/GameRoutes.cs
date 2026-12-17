using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace KPSOverlaySettings
{
    static class GameRoutes
    {
        public static readonly List<string> Games = new List<string>{"std","taiko","catch"};
        static GameRoutes() { for(int n=1;n<=18;n++) Games.Add(n+"k"); }

        public static void Migrate(JMap root)
        {
            if(root.Has("gameBindings")) return;
            var map=new JMap();
            var modes=ConfigStore.Modes(root);
            foreach(string id in Games) {
                var m=modes.Get(id) as JMap;
                if(m==null) continue;
                var r=new JMap(); r.Set("template",id); r.Set("keys",m.Get("keys"));
                map.Set(id,r);
            }
            root.Set("gameBindings",map);
        }

        public static JMap WithKeys(JMap root,string name,string id,JMap template)
        {
            if(template==null || String.IsNullOrEmpty(id)) return template;
            var map=root.Get("gameBindings") as JMap;
            var route=map==null ? null : map.Get(id) as JMap;
            if(route==null || route.Str("template","")!=name) return template;
            var look=template.Clone(); look.Set("keys",route.Get("keys")); return look;
        }

        public static void Validate(JMap root,ValidateResult result)
        {
            if(!root.Has("gameBindings")) return;
            var map=root.Get("gameBindings") as JMap;
            if(map==null) { result.Errors.Add(UiText.InvalidBindings); return; }
            foreach(string id in map.Order) {
                var r=map.Get(id) as JMap;
                string owner=r==null ? null : r.Str("template",null);
                if(!Games.Contains(id) || owner==null || (owner!="" && !ConfigStore.Modes(root).Has(owner))) {
                    result.Errors.Add(string.Format(UiText.InvalidRoute, id)); continue;
                }
                var keys=r.Get("keys") as object[];
                if(keys==null || keys.Length==0) { result.Errors.Add(string.Format(UiText.RouteEmpty, id)); continue; }
                var seen=new HashSet<int>();
                foreach(object key in keys) {
                    int vk=KeyNames.VkFor(key as string ?? "");
                    if(vk<0 || !seen.Add(vk)) result.Errors.Add(string.Format(UiText.RouteKeysInvalid, id));
                }
            }
        }
    }

    partial class MainForm
    {
        JMap Routes { get { GameRoutes.Migrate(store.Root); return (JMap)store.Root.Get("gameBindings"); } }
        string editingGame="";
        readonly List<string> assigned=new List<string>();
        readonly Dictionary<string,CheckBox> gameChecks=new Dictionary<string,CheckBox>();
        string GameOwner(string id)
        {
            var route=Routes.Get(id) as JMap;
            return route==null ? "" : route.Str("template","");
        }
        void RenameOwner(string name)
        {
            foreach(string id in Routes.Order) if(GameOwner(id)==currentMode) ((JMap)Routes.Get(id)).Set("template",name);
        }

        string OccupiedHint(string id)
        {
            if(gameChecks[id].Enabled) return null;
            string owner=GameOwner(id);
            return String.IsNullOrEmpty(owner) ? null : string.Format(UiText.RouteOccupied, FormatModeName(id), owner);
        }

        SectionCard BuildRouteCard()
        {
            var card=new SectionCard(UiText.ApplicableModes);
            var row=new TableLayoutPanel { AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,ColumnCount=3,RowCount=7 };
            for(int i=0;i<3;i++) row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/3));
            for(int i=0;i<7;i++) row.RowStyles.Add(new RowStyle(SizeType.Absolute,Theme.Dpi(25)));
            foreach(string id in GameRoutes.Games) {
                var box=MakeCheck(FormatModeName(id));
                box.AutoSize=false; box.Width=Theme.Dpi(102); box.Height=Theme.Dpi(22); box.Font=Theme.UiSmall;
                box.Dock=DockStyle.Fill; box.AutoEllipsis=false; box.UseMnemonic=false; box.TabStop=true;
                box.Margin=new Padding(0,1,4,1);
                // Disabled controls do not receive hover messages. The cell stays enabled.
                var cell=new Panel { Dock=DockStyle.Fill,Margin=Padding.Empty };
                cell.Controls.Add(box);
                row.Controls.Add(cell);
                gameChecks.Add(id,box);
                cell.MouseHover+=delegate {
                    string hint=OccupiedHint(id);
                    if(hint!=null) {
                        var pt=cell.PointToClient(Cursor.Position);
                        tips.Show(hint,cell,pt.X+8,pt.Y+18,6000);
                    }
                };
                cell.MouseLeave+=delegate { if(!box.Enabled) tips.Hide(cell); };
                box.CheckedChanged+=delegate {
                    if(loading || currentMode==null) return;
                    var picked=new List<string>();
                    foreach(string game in GameRoutes.Games) if(gameChecks[game].Checked) picked.Add(game);
                    if(box.Checked) editingGame=id;
                    ApplyGames(picked);
                };
            }
            card.AddWide(row);
            card.AllowFolding(false);
            return card;
        }
        void RefreshRoutes()
        {
            assigned.Clear();
            foreach(string id in GameRoutes.Games) {
                string owner=GameOwner(id);
                bool mine=owner==currentMode && owner!="";
                var box=gameChecks[id];
                box.Checked=mine;
                box.Enabled=currentMode!=null && (owner=="" || mine);
                string label=id.EndsWith("k") ? id.ToUpperInvariant() : id=="std"?UiText.StandardShort:id=="taiko"?UiText.TaikoShort:UiText.CatchShort;
                box.Text=label+(box.Enabled ? "" : " · "+owner);
                box.ForeColor=!box.Enabled ? Theme.Muted : mine ? Theme.AccentDark : Theme.Text;
                if(mine) assigned.Add(id);
            }
            if(assigned.Count==0) assigned.Add("");
            if(!assigned.Contains(editingGame)) editingGame=assigned[0];
        }
        void ApplyGames(List<string> picked)
        {
            CancelCapture(); BeginAction();
            foreach(string id in GameRoutes.Games) {
                string owner=GameOwner(id);
                if(owner!="" && owner!=currentMode) continue;
                bool use=picked.Contains(id);
                if(use==(owner==currentMode)) continue;
                var r=Routes.Get(id) as JMap;
                if(r==null) {
                    r=new JMap();
                    int count=LinkedCount(id);
                    if(count==0) count=id=="std"?2:id=="catch"?3:4;
                    var keys=new List<string>();
                    if(bound.Count==count) keys.AddRange(bound);
                    else {
                        string seed=count==2?"ZX":count==3?"ZX,":count==4?"DFJK":count==5?"DF_JK":
                            count==6?"SDFJKL":count==7?"SDF_JKL":count==8?"ASDFJKL;":count==9?"ASDF_JKL;":"ASDFGHJKL;QWERTYUI";
                        foreach(char c in seed.Substring(0,count)) keys.Add(c=='_'?"Space":c.ToString());
                    }
                    r.Set("keys",keys.ToArray()); Routes.Set(id,r);
                }
                r.Set("template",use ? currentMode : "");
            }
            LoadMode(currentMode);
            if(assigned[0]!="") ModeObj(currentMode).Set("keys",((JMap)Routes.Get(assigned[0])).Get("keys"));
            MarkDirty();
        }
    }
}
