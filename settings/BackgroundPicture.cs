using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace KPSOverlaySettings
{
    // Keep a detached copy. The original file can be moved or replaced while the editor is open.
    sealed class BackgroundPicture : IDisposable
    {
        string source;
        Bitmap image, scaled;
        int alpha;
        internal static Bitmap Load(string path)
        {
            using(var stream=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite | FileShare.Delete))
            using(var original=Image.FromStream(stream,false,true)) {
                double ratio=Math.Min(1,4096.0/Math.Max(original.Width,original.Height));
                return new Bitmap(original,Math.Max(1,(int)(original.Width*ratio)),Math.Max(1,(int)(original.Height*ratio)));
            }
        }
        internal static string Choose(IWin32Window parent)
        {
            using(var picker=new OpenFileDialog { Title=UiText.PickBackground,Filter=UiText.ImageFilter,CheckFileExists=true }) {
                if(picker.ShowDialog(parent)!=DialogResult.OK) return null;
                try { using(Load(picker.FileName)) return picker.FileName; }
                catch(Exception) { MessageBox.Show(parent,UiText.InvalidImage,UiText.BackgroundImage); return null; }
            }
        }
        internal bool SetSource(string path)
        {
            if(path==source) return image!=null;
            Dispose(); source=path;
            if(!string.IsNullOrWhiteSpace(path)) {
                try { image=Load(path); }
                catch(Exception) { return false; }
            }
            return image!=null;
        }
        internal Bitmap Cover(Size target,int percent)
        {
            if(image==null || target.Width<1 || target.Height<1 || percent==0) return null;
            if(scaled!=null && scaled.Size==target && percent==alpha) return scaled;
            if(scaled!=null) scaled.Dispose();
            scaled=new Bitmap(target.Width,target.Height,PixelFormat.Format32bppPArgb);
            alpha=percent;
            float scale=Math.Max(target.Width/(float)image.Width,target.Height/(float)image.Height);
            float w=target.Width/scale,h=target.Height/scale;
            using(var g=Graphics.FromImage(scaled))
            using(var attr=new ImageAttributes()) {
                var matrix=new ColorMatrix(); matrix.Matrix33=percent/100f;
                attr.SetColorMatrix(matrix); attr.SetWrapMode(WrapMode.TileFlipXY);
                g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                g.DrawImage(image,new Rectangle(Point.Empty,target),(image.Width-w)/2,(image.Height-h)/2,w,h,GraphicsUnit.Pixel,attr);
            }
            return scaled;
        }
        public void Dispose()
        {
            if(image!=null) image.Dispose();
            if(scaled!=null) scaled.Dispose();
            image=scaled=null; source=null;
        }
    }
}
