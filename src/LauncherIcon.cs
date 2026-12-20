using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Orbit {
    /// <summary>Build the Windows icon independently of the light and dark in-app frames.</summary>
    internal static class LauncherIcon {
        static readonly int[] sizes={16,20,24,28,30,32,36,40,44,48,60,64,72,80,96,128,256};
        static BitmapSource Symbol(){
            using(var src=typeof(LauncherIcon).Assembly.GetManifestResourceStream("Hells.Brand")){
                var bitmap=BitmapFrame.Create(src,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
                // Only the original mark and its white inset, never the outer border of the supplied screen.
                var symbol=new CroppedBitmap(bitmap,new Int32Rect(21,36,35,24));
                symbol.Freeze();
                return symbol;
            }
        }
        static BitmapSource Frame(BitmapSource symbol,int size){
            var v=new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(v,BitmapScalingMode.HighQuality);
            using(var dc=v.RenderOpen()){
                double r=size*.305;
                dc.DrawRoundedRectangle(Brushes.White,null,new Rect(0,0,size,size),r,r);
                double scale=size/42.0;
                double w=symbol.PixelWidth*scale, h=symbol.PixelHeight*scale;
                dc.DrawImage(symbol,new Rect((size-w)*.5,(size-h)*.5,w,h));
            }
            var frame=new RenderTargetBitmap(size,size,96,96,PixelFormats.Pbgra32);
            frame.Render(v);frame.Freeze();
            return frame;
        }
        static byte[] Png(BitmapSource image){
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));
            using(var stream=new MemoryStream()){png.Save(stream);return stream.ToArray();}
        }
        public static void Build(string file){
            var symbol=Symbol();
            var images=Array.ConvertAll(sizes,n=>Png(Frame(symbol,n)));
            using(var data=new BinaryWriter(File.Create(file))){
                data.Write((ushort)0);data.Write((ushort)1);data.Write((ushort)sizes.Length);
                int offset=6+16*sizes.Length;
                for(int i=0;i<sizes.Length;i++){
                    byte size=(byte)(sizes[i]==256?0:sizes[i]);
                    data.Write(size);data.Write(size);data.Write((ushort)0);
                    data.Write((ushort)1);data.Write((ushort)32);
                    data.Write(images[i].Length);data.Write(offset);offset+=images[i].Length;
                }
                foreach(var image in images)data.Write(image);
            }
        }
        [STAThread] public static void Main(){
            Build("Orbit.ico");
        }
    }
}
