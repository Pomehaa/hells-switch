#if CHARACTER_CHECKS
using System;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Orbit {
    sealed partial class Shell {
        // The export fixture owns its state. Unlock the requested level only here.
        internal Grid ReelScene(bool angel,int level,out string label){
            S.Character=new CharacterProgress{PendingXP=CharacterProgress.Threshold(level)}.Choose(angel);Theme();
            label=FormName(level);
            var holder=new Grid();
            Portrait(holder,level);
            var scene=(Grid)holder.Children[0];
            foreach(var b in scene.Children.OfType<Button>())b.Visibility=Visibility.Collapsed;
            holder.Measure(new Size(493,300));holder.Arrange(new Rect(0,0,493,300));holder.UpdateLayout();
            return scene;
        }
    }

    static class CharacterReel {
        class Shot {
            readonly Grid scene;
            readonly CharacterPortrait actor;
            readonly CityScene city;
            readonly BitmapSource[] frames;
            readonly FormattedText label;
            internal Shot(Shell shell,bool angel,int stage){
                string title;
                scene=shell.ReelScene(angel,stage,out title);
                city=scene.Children.OfType<CityScene>().Single();
                actor=scene.Children.OfType<CharacterPortrait>().Single();
                frames=CharacterArt.Decode(CharacterArt.Key(angel,stage),CancellationToken.None);
                if(frames.Length!=200)throw new InvalidDataException();
                label=new FormattedText(stage.ToString("00")+"    "+title,Lang.Culture,FlowDirection.LeftToRight,
                    new Typeface("Segoe UI Bold"),21,angel?Brushes.Wheat:Brushes.LightSalmon,1);
            }
            internal void Paint(DrawingContext dc,int tick,int x,int y){
                actor.ShowFrame(frames[tick]);city.SetFrame(tick);
                scene.UpdateLayout();
                var picture=new RenderTargetBitmap(493,300,96,96,PixelFormats.Pbgra32);
                picture.Render(scene);
                dc.DrawText(label,new Point(x,y-38));
                dc.PushClip(new RectangleGeometry(new Rect(x,y,493,300),15,15));
                dc.DrawImage(picture,new Rect(x,y,493,300));dc.Pop();
            }
        }
        internal static void Export(string dir,string encoder){
            Lang.Russian=true;
            var shell=new Shell(new Store(dir,dir,true));
            var ink=new SolidColorBrush(Color.FromRgb(19,19,35));
            var pixels=new byte[1040*380*4];
            var movie=Path.Combine(dir,"Evolution.mp4");
            var sheet=new DrawingVisual();
            var info=new ProcessStartInfo(encoder,"-v error -n -f rawvideo -pixel_format bgra -video_size 1040x380 -framerate 20 -i pipe:0 -an -c:v libx264 -threads 3 -preset veryfast -crf 16 -pix_fmt yuv420p -movflags +faststart \""+movie+"\""){
                CreateNoWindow=true,UseShellExecute=false,RedirectStandardInput=true
            };
            using(var board=sheet.RenderOpen())
            using(var process=Process.Start(info)){
                board.DrawRectangle(ink,null,new Rect(0,0,1040,3650));
                using(var pipe=process.StandardInput.BaseStream){
                    for(int i=1;i<=10;i++){
                        var a=new Shot(shell,false,i);
                        var b=new Shot(shell,true,i);
                        for(int t=0;t<200;t++){
                            var visual=new DrawingVisual();
                            using(var dc=visual.RenderOpen()){
                                dc.DrawRectangle(ink,null,new Rect(0,0,1040,380));
                                a.Paint(dc,t,18,57);b.Paint(dc,t,529,57);
                                dc.DrawRectangle(Brushes.LightSalmon,null,new Rect(18,368,1004*((i-1)*200+t+1)/2000.0,2));
                            }
                            var frame=new RenderTargetBitmap(1040,380,96,96,PixelFormats.Pbgra32);
                            frame.Render(visual);frame.CopyPixels(pixels,1040*4,0);
                            pipe.Write(pixels,0,pixels.Length);
                            if(t==0){
                                a.Paint(board,t,18,(i-1)*362+56);
                                b.Paint(board,t,529,(i-1)*362+56);
                            }
                        }
                        Console.WriteLine("Rendered stage "+i);
                    }
                }
                process.WaitForExit();
                if(process.ExitCode!=0)throw new InvalidOperationException("Video export failed");
            }
            var chart=new RenderTargetBitmap(1040,3650,96,96,PixelFormats.Pbgra32);
            chart.Render(sheet);
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(chart));
            using(var output=File.Create(Path.Combine(dir,"All-forms.png")))png.Save(output);
            shell.Close();
        }
    }
}
#endif
