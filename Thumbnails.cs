using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Media.Imaging;
using System.Collections.Generic;
using System.Threading.Tasks;

static class JpegPreview {
 public static Bitmap Load(string path,int width){
  using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete)){
   var decoder=new JpegBitmapDecoder(stream,BitmapCreateOptions.DelayCreation,BitmapCacheOption.None);
   var frame=decoder.Frames[0];
   BitmapSource source=null;
   int orientation=1;
   try{
    var metadata=frame.Metadata as BitmapMetadata;
    if(metadata!=null)orientation=Convert.ToInt32(metadata.GetQuery("/app1/ifd/{ushort=274}"));
    if(width<=320)source=frame.Thumbnail;
   }catch(Exception){}
   if(source==null||source.PixelWidth>width*2){
    stream.Position=0;
    var image=new BitmapImage();
    image.BeginInit();image.StreamSource=stream;image.CacheOption=BitmapCacheOption.OnLoad;
    if(frame.PixelWidth>=frame.PixelHeight)image.DecodePixelWidth=Math.Min(width,frame.PixelWidth);
    else image.DecodePixelHeight=Math.Min(width,frame.PixelHeight);
    image.EndInit();source=image;
   }
   var pixels=new FormatConvertedBitmap(source,System.Windows.Media.PixelFormats.Bgra32,null,0);
   var result=new Bitmap(pixels.PixelWidth,pixels.PixelHeight,PixelFormat.Format32bppArgb);
   try{
    var rect=new Rectangle(Point.Empty,result.Size);
    var bits=result.LockBits(rect,ImageLockMode.WriteOnly,result.PixelFormat);
    try{pixels.CopyPixels(System.Windows.Int32Rect.Empty,bits.Scan0,bits.Stride*bits.Height,bits.Stride);}
    finally{result.UnlockBits(bits);}
    if(orientation==6)result.RotateFlip(RotateFlipType.Rotate90FlipNone);
    if(orientation==8)result.RotateFlip(RotateFlipType.Rotate270FlipNone);
    if(orientation==3)result.RotateFlip(RotateFlipType.Rotate180FlipNone);
    return result;
   }catch{result.Dispose();throw;}
  }
 }
}

// UI-owned, bounded cache. Replace the pending list on scroll so off-screen work never piles up.
sealed class Thumbnails:IDisposable {
 readonly Dictionary<string,Bitmap> images=new Dictionary<string,Bitmap>();
 readonly Queue<string> order=new Queue<string>();
 readonly Queue<string> visible=new Queue<string>();
 readonly HashSet<string> pending=new HashSet<string>();
 readonly Action invalidate;
 bool disposed;
 int running;
 public Thumbnails(Action redraw){invalidate=redraw;}
 public void BeginFrame(){visible.Clear();}
 public Bitmap Get(string path,out bool failed){
  Bitmap image;failed=false;
  if(images.TryGetValue(path,out image)){failed=image==null;return image;}
  if(!pending.Contains(path))visible.Enqueue(path);
  return null;
 }
 public async void Pump(){
  while(!disposed&&running<2&&visible.Count>0){
   string path=visible.Dequeue();
   if(images.ContainsKey(path)||!pending.Add(path))continue;
   running++;
   Bitmap bitmap=null;
   try{bitmap=await Task.Run(()=>JpegPreview.Load(path,300));}catch(Exception){}
   running--;pending.Remove(path);
   if(disposed){if(bitmap!=null)bitmap.Dispose();return;}
   images.Add(path,bitmap);order.Enqueue(path);
   while(order.Count>Math.Max(180,visible.Count+80)){
    var oldest=order.Dequeue();
    if(images[oldest]!=null)images[oldest].Dispose();
    images.Remove(oldest);
   }
   invalidate();
  }
 }
 public void Dispose(){
  disposed=true;
  foreach(var image in images.Values)if(image!=null)image.Dispose();
  images.Clear();
 }
}
