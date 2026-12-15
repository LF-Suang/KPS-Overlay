using System;
using System.Drawing;

namespace KPSOverlaySettings
{
    // OBS positions are unscaled CSS pixels measured from the same top-left corner.
    // A preset follows content size changes until a coordinate is edited.
    static class ObsScene
    {
        internal static readonly string[] Presets={"below","right","above","left","manual"};
        internal static void Apply(JMap root,JMap mode,ModeLook keys,StatsLook stats)
        {
            var scene=mode.Get("obsScene") as JMap;
            var layout=PreviewRenderer.Measure(keys,stats);
            var k=Size.Ceiling(layout.Keys.Size);
            var s=Size.Ceiling(layout.Stats.Size);
            if(scene==null && (keys.X!=0 || keys.Y!=0 || stats.X!=0 || stats.Y!=0)) {
                // Convert legacy, explicitly offset scenes in memory. Opening a file never rewrites it.
                keys.CanvasWidth=root.Num("canvasWidth",mode.Num("canvasWidth",640));
                keys.CanvasHeight=root.Num("canvasHeight",mode.Num("canvasHeight",480));
                double anchor=keys.Align=="left"?0:keys.Align=="right"?1:.5;
                keys.X=Math.Floor(keys.X+(keys.CanvasWidth-k.Width)*anchor+.5);
                keys.Y=Math.Floor(keys.Y+(keys.CanvasHeight-k.Height)/2+.5);
                stats.X=Math.Floor(stats.X+(keys.CanvasWidth-layout.Stats.Width)/2+.5);
                stats.Y=Math.Floor(stats.Y+keys.CanvasHeight-layout.Stats.Height-24+.5);
                return;
            }
            scene=scene??new JMap();
            string preset=scene.Str("layout","below");
            int gap=k.Width>0 && k.Height>0 && s.Height>0 ? (int)PreviewPanel.Clamp(scene.Num("gap",12),0,500) : 0;
            keys.X=keys.Y=stats.X=stats.Y=0;
            switch(preset) {
                case "manual":
                    keys.X=scene.Num("keysX",0); keys.Y=scene.Num("keysY",0);
                    stats.X=scene.Num("statsX",0); stats.Y=scene.Num("statsY",0); break;
                case "right": stats.X=k.Width+gap; break;
                case "left": keys.X=s.Width+gap; break;
                case "above": keys.Y=s.Height+gap; break;
                default: stats.Y=k.Height+gap; break;
            }
            if(preset!="manual" && k.Height>0 && s.Height>0) {
                if(preset=="left" || preset=="right") {
                    double h=scene.Num("height",Math.Max(k.Height,s.Height));
                    keys.Y=Math.Floor((h-k.Height)/2); stats.Y=Math.Floor((h-s.Height)/2);
                } else {
                    double w=scene.Num("width",Math.Max(k.Width,s.Width));
                    keys.X=Math.Floor((w-k.Width)/2); stats.X=Math.Floor((w-s.Width)/2);
                }
            }
            var bounds=Bounds(PreviewRenderer.Measure(keys,stats));
            keys.CanvasWidth=PreviewPanel.Clamp(scene.Num("width",Math.Ceiling(bounds.Right)),1,16384);
            keys.CanvasHeight=PreviewPanel.Clamp(scene.Num("height",Math.Ceiling(bounds.Bottom)),1,16384);
        }

        internal static RectangleF Bounds(PreviewRenderer.Layout layout)
        {
            var keys=layout.Keys; var stats=layout.Stats;
            if(keys.Width<=0 || keys.Height<=0) return stats.Width>0 && stats.Height>0?stats:RectangleF.Empty;
            if(stats.Width<=0 || stats.Height<=0) return keys;
            return RectangleF.Union(keys,stats);
        }
    }
}
