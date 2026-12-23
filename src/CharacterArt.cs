using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Orbit {
    // All images are embedded, including the original WPF sheets from concepts.
    static class CharacterArt {
        internal static string Key(bool angel,int stage){
            return (angel?"angel":"hell")+stage.ToString("00",System.Globalization.CultureInfo.InvariantCulture);
        }
        static readonly Dictionary<string,BitmapSource> icons=new Dictionary<string,BitmapSource>();
        static readonly Dictionary<string,BitmapSource> stills=new Dictionary<string,BitmapSource>();
        internal static BitmapSource Still(string key,bool small){
            BitmapSource cached;
            var store=small?icons:stills;
            if(store.TryGetValue(key,out cached))return cached;
            using(var src=typeof(CharacterArt).Assembly.GetManifestResourceStream("Hells.Character."+key)){
                var image=new BitmapImage();
                image.BeginInit();
                image.StreamSource=src;
                image.CacheOption=BitmapCacheOption.OnLoad;
                if(small)image.DecodePixelWidth=128;
                image.EndInit();image.Freeze();
                store[key]=image;
                return image;
            }
        }

        // Same layout and frame timing as the original player.
        const int Side=160,Columns=10;
        internal const int Count=200,Interval=50;
        static readonly object gate=new object();
        // A visible portrait holds the loop strongly. Keep only weak references for
        // quick revisits: two 320px loops otherwise pin 156 MiB even in the tray.
        // The lock guards bookkeeping only, never image decoding.
        static readonly Dictionary<string,WeakReference<BitmapSource[]>> frameCache=new Dictionary<string,WeakReference<BitmapSource[]>>();
        static readonly List<string> frameOrder=new List<string>();
        const int CachedAnimationSets=2;
        static int U24(byte[] data,int at){
            return data[at] | data[at+1]<<8 | data[at+2]<<16;
        }
        internal static BitmapSource[] Cached(string key){
            lock(gate){
                BitmapSource[] result;
                WeakReference<BitmapSource[]> entry;
                if(!frameCache.TryGetValue(key,out entry))return null;
                if(!entry.TryGetTarget(out result)){
                    frameCache.Remove(key);frameOrder.Remove(key);
                    return null;
                }
                frameOrder.Remove(key);frameOrder.Add(key);
                return result;
            }
        }
        static void Remember(string key,BitmapSource[] frames,CancellationToken cancel){
            lock(gate){
                cancel.ThrowIfCancellationRequested();
                frameCache[key]=new WeakReference<BitmapSource[]>(frames);
                frameOrder.Remove(key);frameOrder.Add(key);
                if(frameOrder.Count>CachedAnimationSets){
                    frameCache.Remove(frameOrder[0]);frameOrder.RemoveAt(0);
                }
            }
        }
        // The large, supplied loops contain 200 lossless VP8L replacement rectangles.
        // Decode the original pixels using the Windows image codec. Only embedded
        // resources, with their known canvas, timing and no-blend mode, are accepted.
        static BitmapSource[] LargeFrames(Stream source,CancellationToken cancel,Action<BitmapSource[]> ready){
            const int side=320,stride=side*4;
            var frames=new BitmapSource[Count];
            var canvas=new byte[side*stride];
            using(var reader=new BinaryReader(source)){
                var header=reader.ReadBytes(44);
                if(header.Length!=44 || U24(header,24)!=side-1 || U24(header,27)!=side-1)
                    throw new InvalidDataException("Invalid WebP canvas");
                for(int i=0;i<Count;i++){
                    cancel.ThrowIfCancellationRequested();
                    if(reader.ReadUInt32()!=0x464D4E41)throw new InvalidDataException("Expected ANMF");
                    int length=reader.ReadInt32();
                    if(length<25 || length>side*stride+4096)throw new InvalidDataException("Invalid frame length");
                    var h=reader.ReadBytes(16);
                    int x=2*U24(h,0),y=2*U24(h,3),w=U24(h,6)+1,height=U24(h,9)+1;
                    if(x+w>side || y+height>side || U24(h,12)!=Interval || (h[15]&2)==0)
                        throw new InvalidDataException("Unexpected WebP mode");
                    byte[] still=new byte[length-4];
                    Buffer.BlockCopy(header,0,still,0,12);
                    Buffer.BlockCopy(BitConverter.GetBytes(still.Length-8),0,still,4,4);
                    if(source.Read(still,12,length-16)!=length-16)throw new EndOfStreamException();
                    if((length&1)!=0)reader.ReadByte();
                    using(var encoded=new MemoryStream(still,false)){
                        var decoder=BitmapDecoder.Create(encoded,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
                        var part=decoder.Frames[0];
                        if(part.PixelWidth!=w || part.PixelHeight!=height)throw new InvalidDataException("Invalid WebP frame");
                        var converted=new FormatConvertedBitmap(part,PixelFormats.Pbgra32,null,0);
                        converted.CopyPixels(canvas,stride,y*stride+x*4);
                    }
                    var frame=BitmapSource.Create(side,side,96,96,PixelFormats.Pbgra32,null,canvas,stride);
                    frame.Freeze();Volatile.Write(ref frames[i],frame);
                    if(i==2 && ready!=null)ready(frames);
                    if((h[15]&1)!=0)for(int row=y;row<y+height;row++)Array.Clear(canvas,row*stride+x*4,w*4);
                }
            }
            return frames;
        }
        internal static BitmapSource[] Decode(string key,CancellationToken cancel,Action<BitmapSource[]> ready=null){
            cancel.ThrowIfCancellationRequested();
            var cached=Cached(key);
            if(cached!=null)return cached;
            using(var stream=typeof(CharacterArt).Assembly.GetManifestResourceStream("Hells.Motion."+key)){
                if(stream==null)return null;
                int first=stream.ReadByte();stream.Position=0;
                if(first=='R'){
                    var large=LargeFrames(stream,cancel,ready);
                    Remember(key,large,cancel);return large;
                }
                var sheet=new PngBitmapDecoder(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnDemand).Frames[0];
                if(sheet.PixelWidth!=Side*Columns || sheet.PixelHeight!=Side*Count/Columns)
                    throw new InvalidDataException("Invalid animation dimensions");
                var pixels=new FormatConvertedBitmap(sheet,PixelFormats.Pbgra32,null,0);
                // Stream one ten-frame strip at a time in PNG scanline order.
                // This also bounds the temporary pixel buffer to one strip.
                const int stride=Side*Columns*4;
                var strip=new byte[stride*Side];
                var block=new byte[Side*Side*4];
                var frames=new BitmapSource[Count];
                for(int i=0;i<Count;i++){
                    cancel.ThrowIfCancellationRequested();
                    if(i%Columns==0)pixels.CopyPixels(new Int32Rect(0,i/Columns*Side,Side*Columns,Side),strip,stride,0);
                    for(int row=0;row<Side;row++)
                        Buffer.BlockCopy(strip,row*stride+i%Columns*Side*4,block,row*Side*4,Side*4);
                    var frame=BitmapSource.Create(Side,Side,96,96,PixelFormats.Pbgra32,null,block,Side*4);
                    frame.Freeze();Volatile.Write(ref frames[i],frame);
                    if(i==2 && ready!=null)ready(frames);
                }
                Remember(key,frames,cancel);
                return frames;
            }
        }
    }

    sealed class CharacterPortrait:Image {
        readonly string key;
        string motionKey;
        readonly BitmapSource still;
        // Image.Source participates in measure. Keep the still for sizing and
        // update just the retained drawing as each equal-aspect frame arrives.
        readonly ImageDrawing picture=new ImageDrawing();
        readonly Stopwatch elapsed=new Stopwatch();
        readonly DispatcherTimer timer;
        BitmapSource[] frames;
        CancellationTokenSource request;
        Window owner;
        bool failed;
        internal Action<int> FrameChanged;
        Action<BitmapSource> clipFloor;
        protected override void OnRender(DrawingContext dc){
            picture.Rect=new Rect(RenderSize);
            dc.DrawDrawing(picture);
        }
        internal void ShowFrame(BitmapSource value){
            if(picture.ImageSource==value)return;
            picture.ImageSource=value;
            if(clipFloor!=null)clipFloor(value);
        }
        // The airborne loops include a faint ground shadow near the bottom.
        // Clip the preview floor only below the last opaque row of each pose.
        internal void HideFloor(int start){
            int previous=-1;
            byte[] band=null;
            clipFloor=source=>{
                if(source.Format!=PixelFormats.Pbgra32 && source.Format!=PixelFormats.Bgra32)
                    source=new FormatConvertedBitmap(source,PixelFormats.Pbgra32,null,0);
                int height=source.PixelHeight,stride=source.PixelWidth*4;
                int from=height*start/160;
                int bytes=(height-from)*stride;
                if(band==null || band.Length!=bytes)band=new byte[bytes];
                source.CopyPixels(new Int32Rect(0,from,source.PixelWidth,height-from),band,stride,0);
                int bottom=from;
                for(int p=bytes-1;p>=3;p-=4){
                    if(band[p]>112){bottom=from+p/stride+1;break;}
                }
                int line=(int)Math.Round(Height*bottom/height);
                if(previous==line)return;
                previous=line;Clip=new RectangleGeometry(new Rect(0,0,Width,line));
            };
            clipFloor(still);
        }
        void Present(int index){
            var frame=Volatile.Read(ref frames[index]);
            if(frame==null){elapsed.Stop();return;}
            elapsed.Start();
            if(picture.ImageSource==frame)return;
            ShowFrame(frame);
            if(FrameChanged!=null)FrameChanged(index);
        }
        void Play(BitmapSource[] decoded){
            if(frames!=null)return;
            frames=decoded;Present(0);timer.Start();
        }
        internal bool Running {get{return timer.IsEnabled;}}
#if CHARACTER_CHECKS
        internal ImageSource CurrentFrame {get{return picture.ImageSource;}}
        internal int DecodedFrameCount {get{return frames==null?0:Array.FindAll(frames,x=>x!=null).Length;}}
#endif
        internal CharacterPortrait(string resource,bool animate,bool welcome=false){
            key=resource;
            motionKey=welcome?"welcome."+resource:resource;
            Source=still=CharacterArt.Still(key,false);
            picture.ImageSource=still;
            Stretch=Stretch.Uniform;
            IsHitTestVisible=false;
            RenderOptions.SetBitmapScalingMode(this,BitmapScalingMode.HighQuality);
            timer=new DispatcherTimer(DispatcherPriority.Background,Dispatcher);
            timer.Interval=TimeSpan.FromMilliseconds(CharacterArt.Interval);
            timer.Tick+=delegate{
                if(frames==null)return;
                var now=elapsed.ElapsedMilliseconds;
                Present((int)((now/CharacterArt.Interval)%frames.Length));
                // Correct for dispatcher jitter instead of adding it to every frame.
                timer.Interval=TimeSpan.FromMilliseconds(CharacterArt.Interval-now%CharacterArt.Interval);
            };
            if(!animate)return;
            Loaded+=delegate{
                owner=Window.GetWindow(this);
                if(owner!=null)owner.StateChanged+=WindowChanged;
                Playback();
            };
            Unloaded+=delegate{
                if(owner!=null)owner.StateChanged-=WindowChanged;
                owner=null;Stop();
            };
            IsVisibleChanged+=delegate{Playback();};
        }
        void WindowChanged(object sender,EventArgs args){Playback();}
        void Stop(){
            if(request!=null){request.Cancel();request=null;}
            timer.Stop();elapsed.Reset();frames=null;ShowFrame(still);
            if(FrameChanged!=null)FrameChanged(0);
        }
        async void Playback(){
            if(!IsLoaded || !IsVisible || owner==null || owner.WindowState==WindowState.Minimized){Stop();return;}
            if(failed || request!=null || frames!=null)return;
            var cached=CharacterArt.Cached(motionKey);
            if(cached!=null){Play(cached);return;}
            using(var pending=new CancellationTokenSource()){
                request=pending;
                BitmapSource[] result=null;
                try{
                    result=await Task.Run(()=>CharacterArt.Decode(motionKey,pending.Token,partial=>{
                        Dispatcher.BeginInvoke(new Action(delegate{if(request==pending)Play(partial);}));
                    }),pending.Token).ConfigureAwait(false);
                }catch(OperationCanceledException){return;}
                catch(IOException){}
                catch(FileFormatException){}
                catch(NotSupportedException){}
                catch(InvalidDataException){}
                catch(System.Runtime.InteropServices.COMException){}
                // A show/hide cycle may have replaced this request during decode.
                // Use the owning dispatcher even without a WPF sync context.
                try{
                    await Dispatcher.InvokeAsync(delegate{
                        if(request!=pending)return;
                        request=null;
                        if(result==null){
                            // If the high-resolution WebP codec is unavailable, the
                            // welcome scene can still play the standard PNG atlas.
                            Stop();
                            if(motionKey!=key){motionKey=key;Playback();}
                            else failed=true;
                            return;
                        }
                        Play(result);
                    });
                }catch(OperationCanceledException){} // Dispatcher shutdown
            }
        }
    }
}
