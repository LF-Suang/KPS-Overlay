using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace KPSOverlaySettings
{
    partial class MainForm
    {
        CheckBox obsFixedModeCheck, tosuEnabledCheck;
        Label obsStatusLabel,desktopStatus;
        Button reconnectButton;
        readonly NumericUpDown[] widths=new NumericUpDown[3], heights=new NumericUpDown[3];
        readonly Label[] sizeHints=new Label[3];
        static readonly string[] SourceKinds={"all","keys","kps"};
        static readonly string[] SourcePrefixes={"","obsKeys","obsStats"};
        ComboBox arrangement;
        NumericUpDown sceneGap,xNum,yNum,stXNum,stYNum;
        bool displayingScene;

        JMap SceneForEdit()
        {
            var mode=ModeObj(currentMode);
            var scene=mode.Get("obsScene") as JMap;
            if(scene!=null) return scene;
            scene=new JMap();
            if(arrangement.SelectedIndex==4) StoreManual(scene);
            mode.Set("obsScene",scene);
            return scene;
        }

        void StoreManual(JMap scene)
        {
            scene.Set("layout","manual");
            scene.Set("keysX",(int)xNum.Value); scene.Set("keysY",(int)yNum.Value);
            scene.Set("statsX",(int)stXNum.Value); scene.Set("statsY",(int)stYNum.Value);
            scene.Set("width",(int)widths[0].Value); scene.Set("height",(int)heights[0].Value);
        }

        void SaveCoordinates()
        {
            if(displayingScene || loading || currentMode==null) return;
            StoreManual(SceneForEdit());
            SceneChanged(0);
        }

        void SceneChanged(int index)
        {
            if(activePage==3 && (index==0)!=mergedOutput) SetOutputMode(index==0);
            MarkDirty(); RefreshPreview(false,false);
        }

        void UpdateSizeHint(ModeLook ml,StatsLook sl)
        {
            if(currentMode==null || arrangement==null) return;
            displayingScene=true;
            try {
                var mode=ModeObj(currentMode);
                var scene=mode.Get("obsScene") as JMap;
                bool legacy=scene==null && (mode.Num("x",0)!=0 || mode.Num("y",0)!=0 ||
                    ConfigStore.Stats(store.Root).Num("x",0)!=0 || ConfigStore.Stats(store.Root).Num("y",0)!=0);
                int preset=scene==null?(legacy?4:0):Array.IndexOf(ObsScene.Presets,scene.Str("layout","below"));
                arrangement.SelectedIndex=Math.Max(0,preset);
                sceneGap.Value=ClampNum(sceneGap,scene==null?12:scene.Num("gap",12));
                sceneGap.Enabled=preset!=4;
                xNum.Value=ClampNum(xNum,ml.X); yNum.Value=ClampNum(yNum,ml.Y);
                stXNum.Value=ClampNum(stXNum,sl.X); stYNum.Value=ClampNum(stYNum,sl.Y);
                for(int i=0;i<3;i++) {
                    var l=PreviewRenderer.MeasureSource(ml,sl,(PreviewViewFilter)i);
                    var bounds=ObsScene.Bounds(l);
                    var size=l.CanvasSize;
                    widths[i].Value=ClampNum(widths[i],size.Width); heights[i].Value=ClampNum(heights[i],size.Height);
                    bool clipped=bounds.Left<0 || bounds.Top<0 || bounds.Right>size.Width || bounds.Bottom>size.Height;
                    sizeHints[i].Text=bounds.IsEmpty?UiText.NothingVisible:
                        string.Format(UiText.ContentSize, (int)Math.Ceiling(bounds.Width), (int)Math.Ceiling(bounds.Height), (clipped?UiText.Clipped:""));
                    sizeHints[i].ForeColor=clipped?Theme.Warn:Theme.Muted;
                }
            } finally { displayingScene=false; }
        }

        void ChangeDimension(int index,bool width)
        {
            if(displayingScene || loading || currentMode==null) return;
            var obj=index==0?SceneForEdit():ModeObj(currentMode);
            string name=index==0?(width?"width":"height"):SourcePrefixes[index]+(width?"Width":"Height");
            obj.Set(name,(int)(width?widths[index]:heights[index]).Value);
            SceneChanged(index);
        }

        void TightenCanvas()
        {
            var ml=BuildModeLook(currentMode); var sl=BuildStatsLook();
            ObsScene.Apply(store.Root,ModeObj(currentMode),ml,sl);
            var l=PreviewRenderer.Measure(ml,sl);
            var b=ObsScene.Bounds(l);
            if(b.IsEmpty) { Notify(UiText.NoCrop); return; }
            int w=(int)Math.Ceiling(b.Width), h=(int)Math.Ceiling(b.Height);
            if(w>l.CanvasSize.Width || h>l.CanvasSize.Height) {
                Notify(UiText.CannotCrop); return;
            }
            var scene=SceneForEdit();
            if(arrangement.SelectedIndex==4) {
                StoreManual(scene);
                scene.Set("keysX",(int)(ml.X-b.Left)); scene.Set("keysY",(int)(ml.Y-b.Top));
                scene.Set("statsX",(int)(sl.X-b.Left)); scene.Set("statsY",(int)(sl.Y-b.Top));
            }
            scene.Set("width",w); scene.Set("height",h);
            SceneChanged(0); preview.ResetViewport();
            Notify(string.Format(UiText.Cropped, w, h));
        }

        void SelectArrangement(int index)
        {
            if(loading || displayingScene || currentMode==null || index<0) return;
            var scene=SceneForEdit();
            if(index==4) StoreManual(scene);
            else {
                scene.Set("layout",ObsScene.Presets[index]); scene.Set("gap",(int)sceneGap.Value);
                scene.Remove("width"); scene.Remove("height");
            }
            SceneChanged(0);
        }

        SectionCard SourceCard(int index,string title)
        {
            var card=new SectionCard(title);
            var line=Flow(); line.WrapContents=true;
            var copy=PrimaryButton(UiText.CopyUrl); copy.Tag=SourceKinds[index]; copy.Click+=CopyObsUrl;
            var reset=SoftButton(index==0?UiText.CropCanvas:UiText.FitContent);
            reset.Click+=delegate {
                if(currentMode==null) return;
                if(index==0) { TightenCanvas(); return; }
                var m=ModeObj(currentMode);
                m.Remove(SourcePrefixes[index]+"Width"); m.Remove(SourcePrefixes[index]+"Height");
                SceneChanged(index);
            };
            line.Controls.AddRange(new Control[]{copy,reset});
            card.AddWide(line,0);
            var w=widths[index]=MakeNum(1,16384,0,false);
            var h=heights[index]=MakeNum(1,16384,0,false);
            w.ValueChanged+=delegate { ChangeDimension(index,true); };
            h.ValueChanged+=delegate { ChangeDimension(index,false); };
            card.AddPair(UiText.ResolutionWidth,w,UiText.ResolutionHeight,h);
            w.AccessibleName=UiText.WidthPixels; h.AccessibleName=UiText.HeightPixels;
            card.AddWide(sizeHints[index]=new Label { AutoSize=true, Font=Theme.UiSmall },0);
            return card;
        }

        TopTabButton splitSourceTab,mergedSourceTab;
        SectionCard keySource,statsSource,merged,positions;

        void SetOutputMode(bool combined)
        {
            mergedOutput=combined;
            var page=pages[3];
            page.SuspendLayout();
            try {
                splitSourceTab.Active=!combined; mergedSourceTab.Active=combined;
                keySource.Visible=statsSource.Visible=!combined;
                merged.Visible=positions.Visible=combined;
                if(preview!=null && activePage==3) {
                    preview.ViewFilter=combined?PreviewViewFilter.All:PreviewViewFilter.Split;
                    preview.ResetViewport();
                }
            } finally { page.ResumeLayout(true); }
        }

        void BuildPageObs(Panel page)
        {
            var tabs=Flow(); tabs.Dock=DockStyle.Top; tabs.BackColor=Theme.Card; tabs.Padding=new Padding(5,5,5,3);
            splitSourceTab=new TopTabButton(UiText.SeparateSources);
            mergedSourceTab=new TopTabButton(UiText.CombineSources);
            splitSourceTab.Click+=delegate { if(mergedOutput) SetOutputMode(false); };
            mergedSourceTab.Click+=delegate { if(!mergedOutput) SetOutputMode(true); };
            tabs.Controls.AddRange(new Control[]{splitSourceTab,mergedSourceTab});
            obsFixedModeCheck=MakeCheck(UiText.CurrentTemplateOnly);
            obsFixedModeCheck.Dock=DockStyle.Top; obsFixedModeCheck.BackColor=Theme.Card;
            obsFixedModeCheck.Padding=new Padding(9,0,0,Theme.Dpi(7));
            tips.SetToolTip(obsFixedModeCheck,UiText.CopyAgainHint);
            var note=new Label {AutoSize=false, Height=Theme.Dpi(22), Dock=DockStyle.Top, Font=Theme.UiSmall, ForeColor=Theme.Muted, BackColor=Theme.Card,Padding=new Padding(9,2,0,0),
                Text=UiText.SourceHint};
            keySource=SourceCard(1,UiText.ObsKeysSource);
            statsSource=SourceCard(2,UiText.StatsSource);
            merged=SourceCard(0,UiText.CombinedSource);
            positions=new SectionCard(UiText.CombinedLayout,UiText.DragHint);
            arrangement=MakeCombo(UiText.KeysAbove,UiText.KeysLeft,UiText.StatsAbove,UiText.StatsLeft,UiText.ManualLayout);
            arrangement.SelectionChangeCommitted+=delegate { SelectArrangement(arrangement.SelectedIndex); };
            sceneGap=MakeNum(0,500,0,false);
            sceneGap.ValueChanged+=delegate {
                if(loading || displayingScene || currentMode==null) return;
                SceneForEdit().Set("gap",(int)sceneGap.Value); SceneChanged(0);
            };
            positions.AddRow(UiText.ArrangementMode,arrangement);
            positions.AddRow(UiText.Gap,sceneGap,UiText.Pixels);
            xNum=MakeNum(-32768,32768,0,false); yNum=MakeNum(-32768,32768,0,false);
            stXNum=MakeNum(-32768,32768,0,false); stYNum=MakeNum(-32768,32768,0,false);
            foreach(var n in new[]{xNum,yNum,stXNum,stYNum}) n.ValueChanged+=delegate { SaveCoordinates(); };
            positions.AddPair(UiText.TrailX,xNum,UiText.TrailY,yNum);
            positions.AddPair(UiText.KpsX,stXNum,UiText.KpsY,stYNum);
            var actions=Flow(); actions.WrapContents=true;
            var keysOrigin=SoftButton(UiText.KeysOrigin); keysOrigin.Click+=delegate { DragOffset(PreviewPart.Keys,0,0); };
            var statsOrigin=SoftButton(UiText.StatsOrigin); statsOrigin.Click+=delegate { DragOffset(PreviewPart.Stats,0,0); };
            var restore=SoftButton(UiText.ResetLayout);
            restore.Click+=delegate {
                if(currentMode==null) return;
                var scene=new JMap(); scene.Set("layout","below"); ModeObj(currentMode).Set("obsScene",scene);
                SceneChanged(0); preview.ResetViewport();
            };
            var center=SoftButton(UiText.CenterStats); center.Click+=delegate { AlignStatsCenter(); };
            actions.Controls.AddRange(new Control[]{keysOrigin,statsOrigin,center,restore}); positions.AddWide(actions);
            var sizes=Flow(); sizes.WrapContents=true;
            foreach(var size in new[]{new Size(640,480),new Size(800,450),new Size(1280,360)}) {
                var preset=MiniButton(string.Format(UiText.SourceSize, size.Width, size.Height));
                preset.Click+=delegate {
                    if(currentMode==null) return;
                    var scene=SceneForEdit(); scene.Set("width",size.Width); scene.Set("height",size.Height);
                    SceneChanged(0);
                };
                sizes.Controls.Add(preset);
            }
            positions.AddWide(sizes);
            SectionCard cardTosu = new SectionCard(UiText.GameLink);
            obsStatusLabel = new Label { AutoSize = true, ForeColor = Theme.Text, Font = Theme.UiBold };
            cardTosu.AddWide(obsStatusLabel, 0);
            tosuEnabledCheck = MakeCheck(UiText.AutoSwitch);
            tips.SetToolTip(tosuEnabledCheck, UiText.AutoSwitchHint);
            tosuEnabledCheck.CheckedChanged += delegate
            {
                if (loading) return;
                WriteTosuEnabled();
                MarkDirty();
            };
            cardTosu.AddWide(tosuEnabledCheck, 6);
            reconnectButton = SoftButton(UiText.Reconnect);
            var reconn=reconnectButton;
            tosuEnabledCheck.CheckedChanged+=delegate { reconn.Enabled=tosuEnabledCheck.Checked; };
            reconn.Enabled=tosuEnabledCheck.Checked;
            reconn.Click += delegate { TriggerReconnect(); };
            cardTosu.AddWide(reconn, 6);

            var spacer=new Panel { Dock=DockStyle.Top,Height=Theme.Dpi(10),BackColor=Theme.Bg };
            AddCards(page,tabs,note,obsFixedModeCheck,spacer,keySource,statsSource,merged,positions,cardTosu);
            SetOutputMode(false);
        }

        // ---- 异步后端状态检测（绝不阻塞 UI 线程） ---------------------------
        void TriggerReconnect()
        {
            if(tosuEnabledCheck!=null && !tosuEnabledCheck.Checked) return;
            Native.RequestReconnect();
            fastProbes = 5;
            statusTimer.Interval = 350;
            statusTimer.Start();
            SetStatusText(UiText.Reconnecting, Theme.Warn);
            PollBackendStatusAsync();
        }

        void SetStatusText(string text, Color color)
        {
            if (connectionPill != null) { connectionPill.Text = text; connectionPill.ForeColor = color; }
            if (obsStatusLabel != null) { obsStatusLabel.Text = text; obsStatusLabel.ForeColor = color; }
        }

        void PollBackendStatusAsync()
        {
            if (Interlocked.CompareExchange(ref statusChecking, 1, 0) != 0) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string msg;
                Color col;
                try
                {
                    System.Net.HttpWebRequest r = (System.Net.HttpWebRequest)System.Net.WebRequest.Create("http://127.0.0.1:24170/status");
                    r.Proxy = null;
                    r.Timeout = 400;
                    r.ReadWriteTimeout = 400;
                    using (System.Net.WebResponse resp = r.GetResponse())
                    using (StreamReader rd = new StreamReader(resp.GetResponseStream()))
                    {
                        Dictionary<string, object> data = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(rd.ReadToEnd());
                        bool online = data.ContainsKey("online") && (bool)data["online"];
                        bool tosu = data.ContainsKey("tosuConnected") && (bool)data["tosuConnected"];
                        bool tosuOn = !data.ContainsKey("tosuEnabled") || !(data["tosuEnabled"] is bool) || (bool)data["tosuEnabled"];
                        string m = data.ContainsKey("mode") && data["mode"] != null ? data["mode"].ToString() : "-";
                        if(m=="" && data.ContainsKey("gameMode")) m=string.Format(UiText.Unbound, data["gameMode"]);
                        if (!tosuOn)
                        {
                            msg = string.Format(UiText.Standalone, m);
                            col = Theme.Muted;
                        }
                        else
                        {
                            msg = string.Format(UiText.LinkStatus, (online || tosu ? UiText.Connected : UiText.TosuMissing), m);
                            col = online ? Theme.Ok : Theme.AccentDark;
                        }
                    }
                }
                catch
                {
                    bool hasTray = Native.FindWindow("KPSOverlayTray", null) != IntPtr.Zero;
                    msg = hasTray ? UiText.ConnectionLost : UiText.Offline;
                    col = Theme.Muted;
                }
                finally
                {
                    Interlocked.Exchange(ref statusChecking, 0);
                }

                try
                {
                    if (!IsDisposed && IsHandleCreated)
                        BeginInvoke((Action)delegate { SetStatusText(msg, col); });
                }
                catch { }
            });
        }

        void CopyObsUrl(object s, EventArgs e)
        {
            string mode = (obsFixedModeCheck != null && obsFixedModeCheck.Checked)
                ? (currentMode ?? store.Root.Str("defaultMode", "4k"))
                : "auto";
            string view = ((s as Control) != null ? (s as Control).Tag as string : null) ?? "all";
            string url = "http://127.0.0.1:24170/?mode=" + Uri.EscapeDataString(mode) + "&view=" + view;
            try
            {
                Clipboard.SetText(url);
                int index=Array.IndexOf(SourceKinds,view);
                Notify(string.Format(UiText.UrlCopied, widths[index].Value, heights[index].Value));
            }
            catch (Exception ex)
            {
                MessageBox.Show(string.Format(UiText.CopyError, ex.Message, Environment.NewLine, url), UiText.DialogTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }
}
