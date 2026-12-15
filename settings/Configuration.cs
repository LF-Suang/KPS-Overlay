using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace KPSOverlaySettings
{
    partial class MainForm
    {
        string savedSig, groupBaseline;

        sealed class UndoEntry {
            internal string Config;
            internal Action<JMap> Desktop;
        }
        readonly List<UndoEntry> undo = new List<UndoEntry>();
        readonly System.Windows.Forms.Timer liveSyncTimer = new System.Windows.Forms.Timer();

        string activateAfterSave;

        void Restore(JMap root)
        {
            activateAfterSave=null;
            ready=false;
            try {
                WithFrozenRedraw(delegate {
                    string selected=currentMode;
                    currentMode=null;
                    store.Root=root;
                    LoadCustomColors();
                    LoadStats();
                    ReloadModes(selected);
                });
            }
            finally { ready=true; }
        }

        void ImportConfig(object sender, EventArgs e)
        {
            using(var dialog=new OpenFileDialog { Filter="JSON 配置 (*.json)|*.json" }) {
                if(dialog.ShowDialog(this)!=DialogResult.OK) return;
                try {
                    var imported=ConfigStore.Load(dialog.FileName);
                    var result=Validator.Check(imported.Root);
                    if(!result.Ok) throw new FormatException(string.Join("；",result.Errors.ToArray()));
                    if(dirty && !Save()) return;
                    BeginAction(); Restore(imported.Root); MarkDirty(); Save();
                } catch(Exception ex) { MessageBox.Show(this,ex.Message,"导入失败"); }
            }
        }

        void ExportConfig(object s, EventArgs e)
        {
            using (SaveFileDialog d = new SaveFileDialog())
            {
                d.Filter = "JSON 配置 (*.json)|*.json|所有文件 (*.*)|*.*";
                d.FileName = "KPSOverlay-config.json";
                d.InitialDirectory = Path.GetDirectoryName(Path.GetFullPath(path));
                if (d.ShowDialog(this) == DialogResult.OK)
                {
                    try
                    {
                        File.WriteAllText(d.FileName, store.Serialize(), new System.Text.UTF8Encoding(false));
                        Notify("已导出配置到 " + d.FileName);
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show("保存失败：" + ex.Message, "KPS Overlay 设置", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
            }
        }

        bool Save()
        {
            liveSyncTimer.Stop();
            if (!dirty) return true;
            try
            {
                var validation=Validator.Check(store.Root);
                if(!validation.Ok) throw new FormatException(validation.Errors[0]);
                string backup=store.Save();
                groupBaseline=savedSig=store.Serialize();
                dirty=groupOpen=false;
                if(interactive) Native.NotifyBackend(activateAfterSave);
                activateAfterSave=null;
                UpdateDirty(); saveStatus.Text="已自动保存";
                Notify(backup==null ? "已保存配置" : "已保存配置 · 上一版本已备份至 config.json.bak");
                return true;
            }
            catch(Exception ex)
            {
                saveStatus.Text="保存失败";
                detailLabel.Text="保存失败："+ex.Message; detailLabel.ForeColor=Theme.Err;
                return false;
            }
        }

        void OnClosing(object s, FormClosingEventArgs e)
        {
            if(!interactive) return;
            Validate();
            if(dirty && !Save()) e.Cancel=MessageBox.Show(this,"保存失败。放弃未保存的改动并退出？","KPS Overlay 设置",MessageBoxButtons.YesNo)==DialogResult.No;
        }

        void CommitAll()
        {
            if (IsHandleCreated) this.Validate();
            if (currentMode != null) FlushMode();
            FlushStats();
        }

        // Continuous edits share a snapshot until the debounce fires. Template actions
        // start a separate group even when the preceding write is still pending.
        void PushSnapshot(string snapshot)
        {
            PushUndo(new UndoEntry { Config=snapshot });
            groupOpen=true;
        }
        void PushUndo(UndoEntry entry)
        {
            if(undo.Count==30) undo.RemoveAt(0);
            undo.Add(entry);
        }
        void BeginAction() { PushSnapshot(store.Serialize()); discreteAction=true; }
        internal void Undo()
        {
            if(undo.Count==0) return;
            CancelCapture();
            var entry=undo[undo.Count-1];
            if(entry.Desktop!=null) {
                if(!SaveDesktopState(OverlayForm.StatePath(path),entry.Desktop)) return;
                undo.RemoveAt(undo.Count-1);
                reloadDesktop(OverlayForm.ReadState(OverlayForm.StatePath(path)));
                RefreshDesktopOutput();
                UpdateDirty();
                return;
            }
            string state=entry.Config; undo.RemoveAt(undo.Count-1);
            Restore(ConfigStore.ParseRoot(state)); groupBaseline=state; groupOpen=false;
            dirty=state!=savedSig; ScheduleSave();
        }
        void ScheduleSave()
        {
            liveSyncTimer.Stop();
            if(interactive && dirty) liveSyncTimer.Start();
            UpdateDirty();
        }
        void MarkDirty()
        {
            if(!ready || loading) return;
            if(!groupOpen) PushSnapshot(groupBaseline);
            if(discreteAction) { groupBaseline=store.Serialize(); groupOpen=false; discreteAction=false; }
            dirty=true; ScheduleSave();
        }
        void UpdateDirty()
        {
            undoBtn.Enabled=undo.Count>0;
            saveStatus.Text=dirty ? "保存中…" : "已保存";
        }

        void Notify(string text)
        {
            if (detailLabel != null) { detailLabel.Text = text; detailLabel.ForeColor = Theme.Ok; }
        }

        void LoadCustomColors()
        {
            ColorField.SavedPalette.Clear();
            object[] raw = store.Root.Get("customColors") as object[];
            if (raw == null || raw.Length == 0) return;
            foreach (object o in raw)
            {
                string s = o as string;
                if (!string.IsNullOrEmpty(s))
                {
                    Color c = ColorUtil.Parse(s, Color.Empty);
                    if (!c.IsEmpty) ColorField.SavedPalette.Add(c);
                }
                else
                {
                    try
                    {
                        int bgr = Convert.ToInt32(o, CultureInfo.InvariantCulture);
                        if (bgr != 0xFFFFFF && bgr != 0)
                            ColorField.SavedPalette.Add(Color.FromArgb(bgr & 0xFF, (bgr >> 8) & 0xFF, (bgr >> 16) & 0xFF));
                    }
                    catch { }
                }
            }
        }

        void OnCustomColorsChanged(object sender, EventArgs e)
        {
            if (ColorField.SavedPalette.Count == 0)
            {
                store.Root.Remove("customColors");
            }
            else
            {
                object[] arr = new object[ColorField.SavedPalette.Count];
                for (int i = 0; i < arr.Length; i++) arr[i] = ColorUtil.Hex(ColorField.SavedPalette[i]);
                store.Root.Set("customColors", arr);
            }
            MarkDirty();
        }

        // ---- 辅助函数 ------------------------------------------------------
        static void SetColorField(ColorField f, object raw)
        {
            string s = raw as string;
            if (string.IsNullOrEmpty(s)) f.SetValue(null, false);
            else f.SetValue(ColorUtil.Parse(s, Theme.Accent), false);
        }

        static double ClampD(double v, double lo, double hi) { return v < lo ? lo : (v > hi ? hi : v); }

        static string NumText(object o, string d)
        {
            if (o == null) return d;
            if (o is double || o is int || o is long || o is decimal || o is float)
            {
                double v = Convert.ToDouble(o, CultureInfo.InvariantCulture);
                if (Math.Abs(v - Math.Round(v)) < 1e-9) return ((long)Math.Round(v)).ToString(CultureInfo.InvariantCulture);
                return v.ToString("0.###", CultureInfo.InvariantCulture);
            }
            return (o as string) ?? d;
        }

        static void SetOrRemoveOptional(JMap m, string key, double v, double def)
        {
            if (Math.Abs(v - def) < 1e-9 && !m.Has(key)) { m.Remove(key); return; }
            m.Set(key, v);
        }

        static void SetOrRemoveNum(JMap m, string key, string text)
        {
            double v;
            if (double.TryParse((text ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) m.Set(key, v);
            else m.Remove(key);
        }

        static decimal ClampNum(NumericUpDown n, double v)
        {
            if (v < (double)n.Minimum) return n.Minimum;
            if (v > (double)n.Maximum) return n.Maximum;
            return (decimal)Math.Round(v);
        }

        static void SetOrRemoveOutline(JMap m, string key, string text)
        {
            string s = (text ?? "").Trim().ToLowerInvariant();
            if (s.Length == 0 || s == "auto" || s == "自适应") { m.Remove(key); return; }
            if (s == "off" || s == "false" || s == "no" || s == "否") { m.Set(key, false); return; }
            if (s == "on" || s == "true" || s == "yes" || s == "是") { m.Set(key, true); return; }
            double v;
            if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) m.Set(key, v);
            else m.Remove(key);
        }

        static void SetOrRemoveColor(JMap m, string key, ColorField f)
        {
            if (f.Value.HasValue) m.Set(key, ColorUtil.Hex(f.Value.Value));
            else m.Remove(key);
        }
    }
}
