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

 FirefoxDesktopTranslator Reserve(string fallbackProvider)=>reserve??=new FirefoxDesktopTranslator(TranslatorBrowser.Resolve(options.BackgroundBrowser,true)?.Executable??"",
  fallbackProvider??FirefoxDesktopTranslator.Provider,options.BackgroundSpeedMode,options.BackgroundIdleMinutes);
 async Task<TranslatorResult[]> TranslateMany(string[] texts,TranslatorPair pair,TranslatorTone tone,CancellationToken ct) {
  var browser=firefox;
  bool usedReserve=false;
  string fallbackProvider=TranslatorService.FallbackBackgroundProvider(options.Provider);
  if(fallbackProvider!=null&&!TranslatorService.DirectAllowed){browser=Reserve(fallbackProvider);usedReserve=true;}
  if(browser==null&&browserBridge==null) {
   try{return await TranslationEngine.Run(options,texts,pair,tone,ct);}
   catch(Exception e)when(fallbackProvider!=null&&!ct.IsCancellationRequested&&
    e is IOException or System.Net.Http.HttpRequestException or System.Text.Json.JsonException or TaskCanceledException) {
    ct.ThrowIfCancellationRequested();
    browser=Reserve(fallbackProvider);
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
  if(texts.Length==1)return [answer with {ElapsedMs=answer.FromCache?0:elapsed,FromFallbackBrowser=usedReserve,ServiceLatencyMs=answer.ServiceLatencyMs>0?answer.ServiceLatencyMs:(answer.FromCache?0:elapsed)}];
  var unpacked=TranslatorOcr.UnpackBatchStrict(answer.Text,texts.Length);
  var missingSet=unpacked.MissingIndices.ToHashSet();
  return unpacked.Translations.Select((v,i)=>missingSet.Contains(i)
   ?new TranslatorResult("",answer.SourceLanguage,null,elapsed,false,usedReserve,Failed:true)
   :new TranslatorResult(v,answer.SourceLanguage,null,elapsed,false,usedReserve,Failed:false)).ToArray();
 }
 async Task<TranslatorOcrLayoutResult> Recognize(byte[] bytes,string lang,CancellationToken token,bool group) {
  var route=OcrHeuristics.ResolveRoute(options.OcrEngine,lang,OcrPackages.Ready(lang));
  if(route.PrimaryEngine is "Local" or "Tesseract" or "PaddleOCR") {
   try {
    var primary=await TranslationLibrary.Ocr(route.PrimaryEngine,bytes,lang,token,group).ConfigureAwait(false);
    if(primary.Blocks.Length>0||string.IsNullOrEmpty(route.FallbackEngine))
     return primary with {FallbackReason=string.IsNullOrEmpty(primary.FallbackReason)?route.Reason:primary.FallbackReason};
   }catch(Exception ex)when(!token.IsCancellationRequested&&!string.IsNullOrEmpty(route.FallbackEngine)) {
    var fb=await TranslatorOcr.RecognizeLayoutAsync(bytes,lang,token,group).ConfigureAwait(false);
    return fb with {EngineUsed="Windows",FallbackReason=$"Резерв Windows OCR ({route.PrimaryEngine}: {ex.Message})"};
   }
   if(!string.IsNullOrEmpty(route.FallbackEngine)) {
    var fb=await TranslatorOcr.RecognizeLayoutAsync(bytes,lang,token,group).ConfigureAwait(false);
    return fb with {EngineUsed="Windows",FallbackReason=$"Резерв Windows OCR ({route.PrimaryEngine} не нашёл текст)"};
   }
  }
  var winRes=await TranslatorOcr.RecognizeLayoutAsync(bytes,lang,token,group).ConfigureAwait(false);
  return winRes with {EngineUsed="Windows",FallbackReason=route.Reason};
 }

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
 [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);

 static string ForegroundProcessName(IntPtr hwnd) {
  if(hwnd==IntPtr.Zero)return "default";
  try {
   GetWindowThreadProcessId(hwnd,out uint pid);
   if(pid==0)return "default";
   using var p=Process.GetProcessById((int)pid);
   return string.IsNullOrWhiteSpace(p.ProcessName)?"default":p.ProcessName+".exe";
  }catch {
   return "default";
  }
 }

 internal static Int32Rect Changes(byte[] previous,byte[] pixels,int width,int height,int stride)=>
  ChangesInZone(previous,pixels,width,height,stride,null);

 internal static Int32Rect ChangesInZone(byte[] previous,byte[] pixels,int width,int height,int stride,Int32Rect? zone) {
  int minX=0,minY=0,maxX=width,maxY=height;
  if(zone is {} z&&!z.IsEmpty) {
   minX=Math.Clamp(z.X,0,Math.Max(0,width-1));
   minY=Math.Clamp(z.Y,0,Math.Max(0,height-1));
   maxX=Math.Clamp(z.X+z.Width,minX+1,width);
   maxY=Math.Clamp(z.Y+z.Height,minY+1,height);
  }
  if(previous==null||previous.Length!=pixels.Length)return new(minX,minY,Math.Max(1,maxX-minX),Math.Max(1,maxY-minY));
  int top=maxY,bottom=0,left=maxX,right=0;
  int startByte=minX*4;
  int spanBytes=Math.Max(0,(maxX-minX)*4);
  for(int y=minY;y<maxY;y++) {
   var row=pixels.AsSpan(y*stride+startByte,spanBytes);
   var old=previous.AsSpan(y*stride+startByte,spanBytes);
   if(row.SequenceEqual(old))continue;
   top=Math.Min(top,y);bottom=y+1;
   for(int i=0;i<spanBytes;i+=256) {
    int length=Math.Min(256,spanBytes-i);
    if(row.Slice(i,length).SequenceEqual(old.Slice(i,length)))continue;
    left=Math.Min(left,minX+i/4);right=Math.Max(right,minX+(i+length)/4);
   }
  }
  if(bottom==0)return Int32Rect.Empty;
  left=Math.Max(minX,left-96);top=Math.Max(minY,top-48);
  int r=Math.Min(maxX,right+96);
  int b=Math.Min(maxY,bottom+48);
  return new(left,top,Math.Max(1,r-left),Math.Max(1,b-top));
 }

 sealed class LiveCardEntry {
  public TranslatorOcrBlock Block;
  public Border Card;
  public TextBlock Label;
  public int MissCount;
 }

 async void ToggleLive(){
  if(liveWork!=null){liveWork.Cancel();return;}
  using var work=liveWork=new();
  var ct=work.Token;
  var target=TranslatorInput.GetForegroundWindow();
  string processKey=ForegroundProcessName(target);
  bool lightTheme=options.OverlayTheme=="light";

  var layer=new Canvas{IsHitTestVisible=false,ClipToBounds=true};
  var zoneOutline=new System.Windows.Shapes.Rectangle {
   Stroke=new SolidColorBrush(Color.FromArgb(145,168,139,250)),
   StrokeThickness=1.5,
   StrokeDashArray=new DoubleCollection{6,4},
   Fill=Brushes.Transparent,
   Visibility=Visibility.Collapsed,
   IsHitTestVisible=false
  };
  layer.Children.Add(zoneOutline);

  var window=new Window{WindowStyle=WindowStyle.None,AllowsTransparency=true,Background=Brushes.Transparent,Topmost=true,
   ShowActivated=false,ShowInTaskbar=false,Focusable=false,ResizeMode=ResizeMode.NoResize,Content=layer};

  bool paused=false,peeking=false,selectingZone=false;
  LiveZoneNorm savedZone=LiveZoneStore.Load(processKey);
  ScreenCaptureResult last=null;
  byte[] previous=null;
  var cards=new List<LiveCardEntry>();
  TranslatorLiveHud hud=null;

  void UpdateZoneOutline(ScreenCaptureResult frame) {
   if(frame==null||savedZone==null||peeking) {
    zoneOutline.Visibility=Visibility.Collapsed;
    return;
   }
   var pxZone=TranslatorLiveStabilizer.ToPixelRect(savedZone,frame.PixelWidth,frame.PixelHeight);
   var dpi=VisualTreeHelper.GetDpi(window);
   Canvas.SetLeft(zoneOutline,pxZone.X/dpi.DpiScaleX);
   Canvas.SetTop(zoneOutline,pxZone.Y/dpi.DpiScaleY);
   zoneOutline.Width=Math.Max(1,pxZone.Width/dpi.DpiScaleX);
   zoneOutline.Height=Math.Max(1,pxZone.Height/dpi.DpiScaleY);
   zoneOutline.Visibility=Visibility.Visible;
  }

  void ClearCards() {
   foreach(var c in cards)layer.Children.Remove(c.Card);
   cards.Clear();
   previous=null;
  }

  hud=new TranslatorLiveHud(
   lightTheme,
   async ()=>{
    if(last==null||selectingZone||ct.IsCancellationRequested)return;
    selectingZone=true;
    try {
     var picked=await TranslatorLiveHud.SelectZoneAsync(
      last.MonitorDipRect,last.PixelWidth,last.PixelHeight,
      "Выделите зону субтитров или чата · Esc - отмена",lightTheme);
     if(ct.IsCancellationRequested)return;
     if(picked is {} r) {
      savedZone=TranslatorLiveStabilizer.FromPixelRect(r,last.PixelWidth,last.PixelHeight);
      LiveZoneStore.Save(processKey,savedZone);
      ClearCards();
      hud.SetZoneInfo(r);
      UpdateZoneOutline(last);
     }
    }finally {
     selectingZone=false;
    }
   },
   ()=>{
    savedZone=null;
    LiveZoneStore.Clear(processKey);
    ClearCards();
    hud?.SetZoneInfo(null);
    UpdateZoneOutline(last);
   },
   isPaused=>{paused=isPaused;},
   isPeeking=>{
    peeking=isPeeking;
    foreach(var c in cards)c.Card.Opacity=peeking?0.06:1.0;
    UpdateZoneOutline(last);
   },
   async text=>{
    string lang=options.TargetLanguage??"ru";
    await speech.ToggleOrSpeakAsync("live",text,lang,options.Provider);
   },
   ()=>work.Cancel());

  bool IsLiveActiveWindow(IntPtr fg)=>
   selectingZone||fg==target||(hud!=null&&fg==hud.Handle)||fg==IntPtr.Zero;

  var watch=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(120)};
  watch.Tick+=(_,_)=>{
   if(IsLiveActiveWindow(TranslatorInput.GetForegroundWindow()))return;
   watch.Stop();window.Hide();hud.Hide();work.Cancel();
  };
  watch.Start();
  try {
   if(!OperatingSystem.IsWindowsVersionAtLeast(10,0,19041))throw new IOException("Live требует Windows 10 2004 или новее.");
   var hwnd=new WindowInteropHelper(window).EnsureHandle();
   SetWindowLongW(hwnd,-20,GetWindowLongW(hwnd,-20)|0x080000a0);
   if(!SetWindowDisplayAffinity(hwnd,0x11))throw new IOException("Windows не исключила оверлей из захвата.");
   using var source=new TranslationCapture(options.CaptureEngine);
   while(!ct.IsCancellationRequested&&IsLiveActiveWindow(TranslatorInput.GetForegroundWindow())) {
    if(paused||selectingZone) {
     await Task.Delay(180,ct);
     continue;
    }
    var frame=await source.Grab(options.WindowOnly?target:IntPtr.Zero,false,false,ct);
    ct.ThrowIfCancellationRequested();
    if(!IsLiveActiveWindow(TranslatorInput.GetForegroundWindow()))break;
    int w=frame.PixelWidth,h=frame.PixelHeight;
    if(last==null||last.Left!=frame.Left||last.Top!=frame.Top||last.PixelWidth!=w||last.PixelHeight!=h) {
     ClearCards();
     if(!window.IsVisible){
      window.Show();
      SetWindowLongW(hwnd,-20,GetWindowLongW(hwnd,-20)|0x080000a0);
      if((GetWindowLongW(hwnd,-20)&0x08000020)!=0x08000020)throw new IOException("Окно не пропускает ввод.");
     }
     SetWindowPos(hwnd,new IntPtr(-1),frame.Left,frame.Top,w,h,0x10);
     if(!hud.IsVisible) {
      hud.PositionForFrame(frame.MonitorDipRect);
      hud.Show();
     }
     var pxZoneInit=savedZone!=null?TranslatorLiveStabilizer.ToPixelRect(savedZone,w,h):(Int32Rect?)null;
     hud.SetZoneInfo(pxZoneInit);
     UpdateZoneOutline(frame);
    }
    last=frame;
    if(frame.Bitmap.Format.BitsPerPixel!=32)throw new IOException("Live требует 32-битный кадр.");
    var pixels=new byte[w*h*4];
    frame.Bitmap.CopyPixels(pixels,w*4,0);
    Int32Rect? activeZone=savedZone!=null?TranslatorLiveStabilizer.ToPixelRect(savedZone,w,h):null;
    var region=ChangesInZone(previous,pixels,w,h,w*4,activeZone);
    previous=pixels;
    if(!region.IsEmpty) {
     var bounds=new Rect(region.X,region.Y,region.Width,region.Height);
     foreach(var entry in cards) {
      var rect=new Rect(entry.Block.X,entry.Block.Y,entry.Block.Width,entry.Block.Height);
      if(bounds.IntersectsWith(rect))bounds.Union(rect);
     }
     if(activeZone is {} az) {
      bounds.Intersect(new Rect(az.X,az.Y,az.Width,az.Height));
     }
     if(!bounds.IsEmpty&&bounds.Width>=8&&bounds.Height>=8) {
      region=new((int)bounds.Left,(int)bounds.Top,
       Math.Max(1,Math.Min(w,(int)Math.Ceiling(bounds.Right))-(int)bounds.Left),
       Math.Max(1,Math.Min(h,(int)Math.Ceiling(bounds.Bottom))-(int)bounds.Top));
      var png=TranslatorOcr.CropRegionAsPng(frame.Bitmap,region,out var scale);
      var layout=await Recognize(png,options.DirectionMode==TranslatorLanguages.Fixed?options.SourceLanguage:null,ct,true);
      var blocks=layout.Blocks.Select(b=>new TranslatorOcrBlock(region.X+b.X/scale,region.Y+b.Y/scale,b.Width/scale,b.Height/scale,b.Text)).ToArray();
      ct.ThrowIfCancellationRequested();
      if(!IsLiveActiveWindow(TranslatorInput.GetForegroundWindow()))break;

      var matchedNew=new HashSet<int>();
      var toTranslate=new List<(TranslatorOcrBlock Block,LiveCardEntry Existing)>();

      foreach(var old in cards.ToArray()) {
       var b=old.Block;
       if(!bounds.IntersectsWith(new Rect(b.X,b.Y,b.Width,b.Height)))continue;
       int bestIdx=-1;
       double bestScore=0;
       for(int i=0;i<blocks.Length;i++) {
        if(matchedNew.Contains(i))continue;
        double ov=TranslatorLiveStabilizer.OverlapScore(b,blocks[i]);
        if(ov>=0.38&&ov>bestScore){bestScore=ov;bestIdx=i;}
       }
       if(bestIdx>=0) {
        matchedNew.Add(bestIdx);
        old.MissCount=0;
        var nb=blocks[bestIdx];
        if(TranslatorLiveStabilizer.Similarity(b.Text,nb.Text)<0.86) {
         toTranslate.Add((nb,old));
        }else {
         old.Block=nb;
        }
       }else {
        old.MissCount++;
        if(old.MissCount>=2) {
         layer.Children.Remove(old.Card);
         cards.Remove(old);
        }
       }
      }

      for(int i=0;i<blocks.Length;i++) {
       if(matchedNew.Contains(i))continue;
       toTranslate.Add((blocks[i],null));
      }

      if(toTranslate.Count>0) {
       var texts=toTranslate.Select(item=>item.Block.Text).ToArray();
       var pair=TranslatorLanguages.Resolve(options,string.Join(" ",texts));
       var answers=await TranslateMany(texts,pair,options.DefaultTone,ct);
       ct.ThrowIfCancellationRequested();
       if(!IsLiveActiveWindow(TranslatorInput.GetForegroundWindow()))break;
       var dpi=VisualTreeHelper.GetDpi(window);
       for(int i=0;i<toTranslate.Count;i++) {
        var b=toTranslate[i].Block;
        var existing=toTranslate[i].Existing;
        string tr=answers[i].Text;
        var adaptive=TranslatorLiveStabilizer.SampleAdaptiveColors(pixels,w,h,w*4,b);
        var bgBrush=new SolidColorBrush(adaptive.Background);bgBrush.Freeze();
        var fgBrush=new SolidColorBrush(adaptive.Foreground);fgBrush.Freeze();
        var borderBrush=new SolidColorBrush(adaptive.Border);borderBrush.Freeze();
        if(existing!=null) {
         existing.Block=b;
         existing.Label.Text=tr;
         existing.Label.Foreground=fgBrush;
         existing.Label.FontSize=Math.Clamp(b.Height/dpi.DpiScaleY*.72,11,24);
         existing.Label.MaxWidth=Math.Max(90,b.Width/dpi.DpiScaleX*1.3);
         existing.Card.Background=bgBrush;
         existing.Card.BorderBrush=borderBrush;
         Canvas.SetLeft(existing.Card,b.X/dpi.DpiScaleX);
         Canvas.SetTop(existing.Card,b.Y/dpi.DpiScaleY);
        }else {
         var label=new TextBlock{
          Text=tr,Foreground=fgBrush,TextWrapping=TextWrapping.Wrap,FontWeight=FontWeights.Medium,
          FontSize=Math.Clamp(b.Height/dpi.DpiScaleY*.72,11,24),
          MaxWidth=Math.Max(90,b.Width/dpi.DpiScaleX*1.3)
         };
         var card=new Border{
          Child=label,Background=bgBrush,BorderBrush=borderBrush,BorderThickness=new(1),
          Padding=new Thickness(6,3,6,3),CornerRadius=new CornerRadius(5),
          Opacity=peeking?0.06:1.0
         };
         Canvas.SetLeft(card,b.X/dpi.DpiScaleX);
         Canvas.SetTop(card,b.Y/dpi.DpiScaleY);
         layer.Children.Add(card);
         cards.Add(new LiveCardEntry{Block=b,Card=card,Label=label,MissCount=0});
        }
        hud.AddLogEntry(b.Text,tr);
       }
      }
     }
    }
    await Task.Delay(activeZone.HasValue?250:450,ct);
   }
  }catch(OperationCanceledException){}
  catch(Exception e){SaveStatus(directory,"Live · "+e.Message);}
  finally{watch.Stop();hud?.Close();window.Close();liveWork=null;}
 }
}
