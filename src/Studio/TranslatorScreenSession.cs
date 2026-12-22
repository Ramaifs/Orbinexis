using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace Studio;

internal sealed partial class TranslatorRuntime {
 FirefoxDesktopTranslator reserve;
 CancellationTokenSource liveWork,lookupWork;
 Window wordWindow;
 IntPtr HotkeyMessage(IntPtr hwnd,int message,IntPtr w,IntPtr l,ref bool handled) {
  if(message==0x312){
   handled=true;
   dispatcher.BeginInvoke(new Action(async ()=>{
    if(closed)return;
    switch((int)w){
     case 1:Request(true);break;
     case 2:if(await Task.Run(ReadSelection) is {} selected)Speak(selected);break;
     case 3:OpenImageTranslator();break;
     case 4:TriggerScreenTranslator();break;
     case 5:Lookup();break;
    }
   }));
  }
  return IntPtr.Zero;
 }
 async Task<TranslatorResult> TranslateOne(string text,TranslatorPair pair,TranslatorTone tone,CancellationToken ct)=>
  (await TranslateMany([text],pair,tone,ct))[0];

 FirefoxDesktopTranslator Reserve()=>reserve??=new FirefoxDesktopTranslator(TranslatorBrowser.Resolve(options.BackgroundBrowser,true)?.Executable??"",
  FirefoxDesktopTranslator.Provider,options.BackgroundSpeedMode,options.BackgroundIdleMinutes);
 async Task<TranslatorResult[]> TranslateMany(string[] texts,TranslatorPair pair,TranslatorTone tone,CancellationToken ct) {
  var browser=firefox;
  bool usedReserve=false;
  if(options.Provider=="google-http"&&!TranslatorService.DirectAllowed){browser=Reserve();usedReserve=true;}
  if(browser==null&&browserBridge==null) {
   try{return await TranslationEngine.Run(options,texts,pair,tone,ct);}
   catch(Exception e)when(options.Provider=="google-http"&&!ct.IsCancellationRequested&&
    e is IOException or System.Net.Http.HttpRequestException or System.Text.Json.JsonException or TaskCanceledException) {
    ct.ThrowIfCancellationRequested();
    browser=Reserve();
    usedReserve=true;
   }
  }
  string packed=TranslatorOcr.PackBatch(texts);
  if(texts.Length==1)packed=texts[0];
  if(packed.Length>TranslatorInput.Limit&&texts.Length>1){
   int mid=texts.Length/2;
   return [..await TranslateMany(texts[..mid],pair,tone,ct),..await TranslateMany(texts[mid..],pair,tone,ct)];
  }
  var clock=Stopwatch.StartNew();
  var answer=browser!=null?await browser.Translate(packed,pair.From,pair.To,ct,tone):await browserBridge.Translate(packed,pair.From,pair.To,ct);
  long elapsed=Math.Max(1,clock.ElapsedMilliseconds);
  if(texts.Length==1)return [answer with {ElapsedMs=elapsed,FromFallbackBrowser=usedReserve}];
  return TranslatorOcr.UnpackBatch(answer.Text,texts.Length).Select((v,i)=>new TranslatorResult(string.IsNullOrWhiteSpace(v)?texts[i]:v,answer.SourceLanguage,null,elapsed,false,usedReserve)).ToArray();
 }
 Task<TranslatorOcrLayoutResult> Recognize(byte[] bytes,string lang,CancellationToken token,bool group)=>
  options.OcrEngine is "Tesseract" or "PaddleOCR"?TranslationLibrary.Ocr(options.OcrEngine,bytes,lang,token,group)
   :TranslatorOcr.RecognizeLayoutAsync(bytes,lang,token,group);

 async void Lookup(){
  lookupWork?.Cancel();wordWindow?.Close();
  using var work=lookupWork=new();
  var ct=work.Token;
  try {
   using var source=new TranslationCapture(options.CaptureEngine);
   var shot=await source.Grab(options.WindowOnly?TranslatorInput.GetForegroundWindow():IntPtr.Zero,true,true,ct);
   var layout=await Recognize(shot.PngBytes,options.DirectionMode==TranslatorLanguages.Fixed?options.SourceLanguage:null,ct,false);
   ct.ThrowIfCancellationRequested();
   double x=shot.CursorX,y=shot.CursorY;
   var hit=layout.Words.Where(b=>x>=b.X-2&&x<=b.X+b.Width+2&&y>=b.Y-2&&y<=b.Y+b.Height+2)
    .MinBy(b=>Math.Abs(x-b.X-b.Width/2)+Math.Abs(y-b.Y-b.Height/2));
   string word=hit?.Text.Trim(' ','.',',','!','?',':',';','"','(',')');
   string context=hit==null?"":layout.Blocks.Where(b=>hit.Y+hit.Height/2>=b.Y&&hit.Y+hit.Height/2<=b.Y+b.Height&&hit.X>=b.X-1&&hit.X<=b.X+b.Width).FirstOrDefault()?.Text??word;
   var pair=options.DirectionMode==TranslatorLanguages.Detect&&context.Length<3?
    new TranslatorPair(null,options.TargetLanguage):TranslatorLanguages.Resolve(options,string.IsNullOrEmpty(context)?"word":context);
   wordWindow=TranslationLibrary.Card(shot,word,context,pair,
    async (t,token)=>(await TranslateOne(t,pair,TranslatorTone.Neutral,token)).Text,
    async t=>await speech.ToggleOrSpeakAsync("word",t,pair.From,options.Provider),options);
   wordWindow.Show();
  }catch(OperationCanceledException){}
  catch(Exception e){SaveStatus(directory,e.Message);}
  finally{if(lookupWork==work)lookupWork=null;}
 }

 [DllImport("user32.dll")]static extern bool SetWindowDisplayAffinity(IntPtr h,uint mode);
 [DllImport("user32.dll")]static extern int GetWindowLongW(IntPtr h,int index);
 [DllImport("user32.dll")]static extern int SetWindowLongW(IntPtr h,int index,int value);
 [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int width,int height,uint flags);

 internal static Int32Rect Changes(byte[] previous,byte[] pixels,int width,int height,int stride) {
  if(previous==null||previous.Length!=pixels.Length)return new(0,0,width,height);
  int top=height,bottom=0,left=width,right=0;
  for(int y=0;y<height;y++) {
   var row=pixels.AsSpan(y*stride,stride);
   var old=previous.AsSpan(y*stride,stride);
   if(row.SequenceEqual(old))continue;
   top=Math.Min(top,y);bottom=y+1;
   for(int i=0;i<stride;i+=256) {
    int length=Math.Min(256,stride-i);
    if(row.Slice(i,length).SequenceEqual(old.Slice(i,length)))continue;
    left=Math.Min(left,i/4);right=Math.Max(right,(i+length)/4);
   }
  }
  if(bottom==0)return Int32Rect.Empty;
  left=Math.Max(0,left-96);top=Math.Max(0,top-48);
  return new(left,top,Math.Min(width,right+96)-left,Math.Min(height,bottom+48)-top);
 }
 async void ToggleLive(){
  if(liveWork!=null){liveWork.Cancel();return;}
  using var work=liveWork=new();
  var ct=work.Token;
  var target=TranslatorInput.GetForegroundWindow();
  var layer=new Canvas{IsHitTestVisible=false,ClipToBounds=true};
  var window=new Window{WindowStyle=WindowStyle.None,AllowsTransparency=true,Background=Brushes.Transparent,Topmost=true,
   ShowActivated=false,ShowInTaskbar=false,Focusable=false,ResizeMode=ResizeMode.NoResize,Content=layer};
  var watch=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(100)};
  watch.Tick+=(_,_)=>{
   if(target==TranslatorInput.GetForegroundWindow())return;
   watch.Stop();window.Hide();work.Cancel();
  };
  watch.Start();
  try {
   if(!OperatingSystem.IsWindowsVersionAtLeast(10,0,19041))throw new IOException("Live требует Windows 10 2004 или новее.");
   var hwnd=new WindowInteropHelper(window).EnsureHandle();
   SetWindowLongW(hwnd,-20,GetWindowLongW(hwnd,-20)|0x080000a0);
   if(!SetWindowDisplayAffinity(hwnd,0x11))throw new IOException("Windows не исключила оверлей из захвата.");
   using var source=new TranslationCapture(options.CaptureEngine);
   byte[] previous=null;
   ScreenCaptureResult last=null;
   var labels=new List<(TranslatorOcrBlock Block,Border Label)>();
   while(!ct.IsCancellationRequested&&target==TranslatorInput.GetForegroundWindow()) {
    var frame=await source.Grab(options.WindowOnly?target:IntPtr.Zero,false,false,ct);
    ct.ThrowIfCancellationRequested();
    if(target!=TranslatorInput.GetForegroundWindow())break;
    int w=frame.PixelWidth,h=frame.PixelHeight;
    if(last==null||last.Left!=frame.Left||last.Top!=frame.Top||last.PixelWidth!=w||last.PixelHeight!=h) {
     previous=null;labels.Clear();layer.Children.Clear();
     if(!window.IsVisible){
      window.Show();
      SetWindowLongW(hwnd,-20,GetWindowLongW(hwnd,-20)|0x080000a0);
      if((GetWindowLongW(hwnd,-20)&0x08000020)!=0x08000020)throw new IOException("Окно не пропускает ввод.");
     }
     SetWindowPos(hwnd,new IntPtr(-1),frame.Left,frame.Top,w,h,0x10);
    }
    last=frame;
    if(frame.Bitmap.Format.BitsPerPixel!=32)throw new IOException("Live требует 32-битный кадр.");
    var pixels=new byte[w*h*4];
    frame.Bitmap.CopyPixels(pixels,w*4,0);
    var region=Changes(previous,pixels,w,h,w*4);
    previous=pixels;
    if(!region.IsEmpty) {
     var bounds=new Rect(region.X,region.Y,region.Width,region.Height);
     foreach(var (block,_) in labels) {
      var rect=new Rect(block.X,block.Y,block.Width,block.Height);
      if(bounds.IntersectsWith(rect))bounds.Union(rect);
     }
     region=new((int)bounds.Left,(int)bounds.Top,Math.Min(w,(int)Math.Ceiling(bounds.Right))-(int)bounds.Left,Math.Min(h,(int)Math.Ceiling(bounds.Bottom))-(int)bounds.Top);
     var png=TranslatorOcr.CropRegionAsPng(frame.Bitmap,region,out var scale);
     var layout=await Recognize(png,options.DirectionMode==TranslatorLanguages.Fixed?options.SourceLanguage:null,ct,true);
     var blocks=layout.Blocks.Select(b=>new TranslatorOcrBlock(region.X+b.X/scale,region.Y+b.Y/scale,b.Width/scale,b.Height/scale,b.Text)).ToArray();
     ct.ThrowIfCancellationRequested();
     if(target!=TranslatorInput.GetForegroundWindow())break;
     foreach(var old in labels.ToArray()) {
      var b=old.Block;
      if(!bounds.IntersectsWith(new Rect(b.X,b.Y,b.Width,b.Height)))continue;
      if(blocks.Any(n=>n.Text==b.Text&&Math.Abs(n.X-b.X)<3&&Math.Abs(n.Y-b.Y)<3))continue;
      layer.Children.Remove(old.Label);labels.Remove(old);
     }
     var added=blocks.Where(b=>!labels.Any(a=>a.Block.Text==b.Text&&Math.Abs(a.Block.X-b.X)<3&&Math.Abs(a.Block.Y-b.Y)<3)).ToArray();
     if(added.Length>0) {
      var texts=added.Select(b=>b.Text).ToArray();
      var pair=TranslatorLanguages.Resolve(options,string.Join(" ",texts));
      var answers=await TranslateMany(texts,pair,options.DefaultTone,ct);
      ct.ThrowIfCancellationRequested();
      if(target!=TranslatorInput.GetForegroundWindow())break;
      var dpi=VisualTreeHelper.GetDpi(window);
      for(int i=0;i<added.Length;i++){
       var b=added[i];
       var label=new TextBlock{Text=answers[i].Text,Foreground=Brushes.White,TextWrapping=TextWrapping.Wrap,
        FontSize=Math.Clamp(b.Height/dpi.DpiScaleY*.7,11,24),MaxWidth=Math.Max(80,b.Width/dpi.DpiScaleX*1.25)};
       var card=new Border{Child=label,Background=new SolidColorBrush(Color.FromArgb(238,20,23,30)),Padding=new Thickness(4,2,4,2),CornerRadius=new CornerRadius(3)};
       Canvas.SetLeft(card,b.X/dpi.DpiScaleX);Canvas.SetTop(card,b.Y/dpi.DpiScaleY);
       layer.Children.Add(card);labels.Add((b,card));
      }
     }
    }
    await Task.Delay(500,ct);
   }
  }catch(OperationCanceledException){}
  catch(Exception e){SaveStatus(directory,"Live · "+e.Message);}
  finally{watch.Stop();window.Close();liveWork=null;}
 }
}
