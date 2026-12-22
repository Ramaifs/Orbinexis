using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Studio;

internal sealed record TranslatorOcrResult(string Text,string DetectedLanguage,string[] AvailableLanguages);
internal sealed record TranslatorOcrBlock(double X,double Y,double Width,double Height,string Text);
internal sealed record TranslatorOcrLayoutResult(TranslatorOcrBlock[] Blocks,string DetectedLanguage,string[] AvailableLanguages,int ImageWidth,int ImageHeight) { internal TranslatorOcrBlock[] Words {get;init;}=[]; }
internal sealed record ScreenCaptureResult(BitmapSource Bitmap,byte[] PngBytes,Rect MonitorDipRect,int PixelWidth,int PixelHeight,int Left=0,int Top=0,int CursorX=0,int CursorY=0) {
 public ScreenCaptureResult(BitmapSource bitmap,byte[] png,Rect rect,int width,int height):this(bitmap,png,rect,width,height,0,0,0,0){}
}

internal static class TranslatorOcr {
 const string Script=@"
param([string]$ImagePath, [string]$PreferredLang)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
Add-Type -AssemblyName System.Runtime.WindowsRuntime
$asTaskGeneric = ([System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object {
 $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1'
})[0]
function Await($task, $type) {
 $m = $asTaskGeneric.MakeGenericMethod($type)
 $t = $m.Invoke($null, @($task))
 $t.Wait(-1) | Out-Null
 return $t.Result
}
[void][Windows.Storage.StorageFile, Windows.Storage, ContentType=WindowsRuntime]
[void][Windows.Graphics.Imaging.BitmapDecoder, Windows.Graphics.Imaging, ContentType=WindowsRuntime]
[void][Windows.Media.Ocr.OcrEngine, Windows.Foundation, ContentType=WindowsRuntime]
$avail = @([Windows.Media.Ocr.OcrEngine]::AvailableRecognizerLanguages)
$tags = @($avail | ForEach-Object { $_.LanguageTag })
if ($avail.Count -eq 0) {
 Write-Output (@{ text = ''; language = ''; available = @(); width = 0; height = 0; lines = @() } | ConvertTo-Json -Compress -Depth 4)
 exit 0
}
$file = Await ([Windows.Storage.StorageFile]::GetFileFromPathAsync($ImagePath)) ([Windows.Storage.StorageFile])
$stream = Await ($file.OpenAsync([Windows.Storage.FileAccessMode]::Read)) ([Windows.Storage.Streams.IRandomAccessStream])
$decoder = Await ([Windows.Graphics.Imaging.BitmapDecoder]::CreateAsync($stream)) ([Windows.Graphics.Imaging.BitmapDecoder])
$sbmp = Await ($decoder.GetSoftwareBitmapAsync()) ([Windows.Graphics.Imaging.SoftwareBitmap])
$imgW = [int]$sbmp.PixelWidth
$imgH = [int]$sbmp.PixelHeight
function RunOcr($langObj) {
 $eng = [Windows.Media.Ocr.OcrEngine]::TryCreateFromLanguage($langObj)
 if ($null -eq $eng) { return @{ text = ''; lines = @() } }
 $res = Await ($eng.RecognizeAsync($sbmp)) ([Windows.Media.Ocr.OcrResult])
 $lineItems = New-Object System.Collections.ArrayList
 $texts = New-Object System.Collections.ArrayList
 foreach ($line in $res.Lines) {
  $t = $line.Text.Trim()
  if (-not $t) { continue }
  $minX = [double]::MaxValue; $minY = [double]::MaxValue
  $maxX = 0.0; $maxY = 0.0
  foreach ($w in $line.Words) {
   $r = $w.BoundingRect
   if ($r.X -lt $minX) { $minX = $r.X }
   if ($r.Y -lt $minY) { $minY = $r.Y }
   if (($r.X + $r.Width) -gt $maxX) { $maxX = $r.X + $r.Width }
   if (($r.Y + $r.Height) -gt $maxY) { $maxY = $r.Y + $r.Height }
  }
  if ($minX -lt [double]::MaxValue) {
   [void]$texts.Add($t)
   [void]$lineItems.Add(@{
    x = [math]::Round($minX, 1)
    y = [math]::Round($minY, 1)
    w = [math]::Round([math]::Max(1, $maxX - $minX), 1)
    h = [math]::Round([math]::Max(1, $maxY - $minY), 1)
    text = $t
    words = @($line.Words | ForEach-Object { @{text=$_.Text; x=$_.BoundingRect.X; y=$_.BoundingRect.Y; w=$_.BoundingRect.Width; h=$_.BoundingRect.Height} })
   })
  }
 }
 return @{ text = ($texts -join ""`n""); lines = @($lineItems) }
}
$chosen = @{ text = ''; lines = @() }
$chosenTag = ''
if ($PreferredLang) {
 $match = $avail | Where-Object { $_.LanguageTag -ieq $PreferredLang -or $_.LanguageTag -ilike ($PreferredLang + '-*') } | Select-Object -First 1
 if ($match) {
  $chosen = RunOcr $match
  $chosenTag = $match.LanguageTag
 }
}
if (-not $chosen.text) {
 $candidates = New-Object System.Collections.ArrayList
 $en = $avail | Where-Object { $_.LanguageTag -ilike 'en*' } | Select-Object -First 1
 $ru = $avail | Where-Object { $_.LanguageTag -ilike 'ru*' } | Select-Object -First 1
 if ($en) { [void]$candidates.Add($en) }
 if ($ru -and $ru.LanguageTag -ne $en.LanguageTag) { [void]$candidates.Add($ru) }
 foreach ($a in $avail) {
  if ($candidates.Count -ge 3) { break }
  if (-not ($candidates | Where-Object { $_.LanguageTag -eq $a.LanguageTag })) { [void]$candidates.Add($a) }
 }
 $bestScore = -1
 foreach ($c in $candidates) {
  $out = RunOcr $c
  $txt = $out.text
  if (-not $txt) { continue }
  $cyr = ([regex]::Matches($txt, '[\u0400-\u04FF]')).Count
  $lat = ([regex]::Matches($txt, '[A-Za-z]')).Count
  $cjk = ([regex]::Matches($txt, '[\u3040-\u30FF\u4E00-\u9FFF\uAC00-\uD7AF]')).Count
  $letters = $cyr + $lat + $cjk
  $bonus = 0
  if ($c.LanguageTag -ilike 'ru*' -or $c.LanguageTag -ilike 'uk*') { $bonus = $cyr * 2 }
  elseif ($c.LanguageTag -ilike 'en*' -or $c.LanguageTag -ilike 'de*' -or $c.LanguageTag -ilike 'fr*' -or $c.LanguageTag -ilike 'es*') { $bonus = $lat * 2 }
  else { $bonus = $cjk * 2 + $letters }
  $score = $letters + $bonus
  if ($score -gt $bestScore) {
   $bestScore = $score
   $chosen = $out
   $chosenTag = $c.LanguageTag
  }
 }
}
$stream.Dispose()
Write-Output (@{
 text = $chosen.text
 language = $chosenTag
 available = $tags
 width = $imgW
 height = $imgH
 lines = @($chosen.lines)
} | ConvertTo-Json -Compress -Depth 8)
";

 internal static byte[] EncodeBitmapSourceAsPng(BitmapSource source,bool upscaleSmall=true) {
  if(source==null)throw new ArgumentNullException(nameof(source));
  BitmapSource prepared=source;
  if(upscaleSmall&&source.PixelWidth>0&&source.PixelHeight>0&&Math.Min(source.PixelWidth,source.PixelHeight)<160) {
   double scale=Math.Min(2.5,240.0/Math.Min(source.PixelWidth,source.PixelHeight));
   prepared=new TransformedBitmap(source,new ScaleTransform(scale,scale));
  }
  var encoder=new PngBitmapEncoder();
  encoder.Frames.Add(BitmapFrame.Create(prepared));
  using var ms=new MemoryStream();
  encoder.Save(ms);
  return ms.ToArray();
 }

 internal static BitmapImage DecodeImage(byte[] bytes) {
  using var ms=new MemoryStream(bytes);
  var bitmap=new BitmapImage();
  bitmap.BeginInit();
  bitmap.CacheOption=BitmapCacheOption.OnLoad;
  bitmap.StreamSource=ms;
  bitmap.EndInit();
  bitmap.Freeze();
  return bitmap;
 }

 [DllImport("dwmapi.dll")]static extern int DwmGetWindowAttribute(IntPtr hwnd,int attr,out NativeRect rect,int size);
 [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr window,out NativeRect rect);
 internal static ScreenCaptureResult CaptureCursorMonitor()=>CaptureArea(IntPtr.Zero,false,true);
 internal static ScreenCaptureResult CaptureArea(IntPtr window,bool word,bool encode,
  Func<IntPtr,int,int,int,int,CancellationToken,BitmapSource> readFrame=null,CancellationToken cancel=default,bool isolated=false) {
  GetCursorPos(out var pt);
  var monitor=MonitorFromPoint(pt,2);
  var info=new MonitorInfo{Size=Marshal.SizeOf<MonitorInfo>()};
  NativeRect area;
  if(GetMonitorInfo(monitor,ref info))area=info.Monitor;
  else area=new NativeRect{Left=0,Top=0,Right=(int)SystemParameters.PrimaryScreenWidth,Bottom=(int)SystemParameters.PrimaryScreenHeight};
  var origin=area;
  if(window!=IntPtr.Zero){
   if(!GetWindowRect(window,out var bounds))throw new IOException("Окно недоступно.");
   if(isolated) {
    if(DwmGetWindowAttribute(window,9,out bounds,Marshal.SizeOf<NativeRect>())!=0)throw new IOException("Окно недоступно для WGC.");
    origin=bounds;
   }
   area.Left=Math.Max(area.Left,bounds.Left);area.Top=Math.Max(area.Top,bounds.Top);
   area.Right=Math.Min(area.Right,bounds.Right);area.Bottom=Math.Min(area.Bottom,bounds.Bottom);
  }
  if(word){
   area.Left=Math.Max(area.Left,pt.X-400);area.Top=Math.Max(area.Top,pt.Y-72);
   area.Right=Math.Min(area.Right,pt.X+400);area.Bottom=Math.Min(area.Bottom,pt.Y+72);
  }
  if(area.Left>=area.Right||area.Top>=area.Bottom)throw new IOException("Активное окно вне выбранного монитора.");
  int width=Math.Max(1,area.Right-area.Left);
  int height=Math.Max(1,area.Bottom-area.Top);

  double scaleX=1.0,scaleY=1.0;
  try {
   if(GetDpiForMonitor(monitor,0,out uint dpiX,out uint dpiY)==0&&dpiX>0&&dpiY>0) {
    scaleX=dpiX/96.0;
    scaleY=dpiY/96.0;
   }
  }catch(EntryPointNotFoundException){}

  if(readFrame!=null){
   var image=readFrame(isolated?window:monitor,area.Left-origin.Left,area.Top-origin.Top,width,height,cancel);
   return new(image,encode?EncodeBitmapSourceAsPng(image,false):null,new Rect(area.Left/scaleX,area.Top/scaleY,width/scaleX,height/scaleY),
    width,height,area.Left,area.Top,pt.X-area.Left,pt.Y-area.Top);
  }
  IntPtr screenDc=GetDC(IntPtr.Zero);
  if(screenDc==IntPtr.Zero)throw new IOException("Не удалось получить контекст экрана для снимка.");
  IntPtr memDc=IntPtr.Zero;
  IntPtr hBitmap=IntPtr.Zero;
  IntPtr oldObj=IntPtr.Zero;
  try {
   memDc=CreateCompatibleDC(screenDc);
   hBitmap=CreateCompatibleBitmap(screenDc,width,height);
   oldObj=SelectObject(memDc,hBitmap);
   const int SRCCOPY=0x00CC0020;
   const int CAPTUREBLT=0x40000000;
   if(!BitBlt(memDc,0,0,width,height,screenDc,area.Left,area.Top,SRCCOPY|CAPTUREBLT))
    throw new IOException("Не удалось захватить изображение экрана.");
   var bmp=Imaging.CreateBitmapSourceFromHBitmap(hBitmap,IntPtr.Zero,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
   bmp.Freeze();
   byte[] png=encode?EncodeBitmapSourceAsPng(bmp,upscaleSmall:false):null;
   var dipRect=new Rect(area.Left/scaleX,area.Top/scaleY,width/scaleX,height/scaleY);
   return new(bmp,png,dipRect,width,height,area.Left,area.Top,pt.X-area.Left,pt.Y-area.Top);
  }finally {
   if(oldObj!=IntPtr.Zero&&memDc!=IntPtr.Zero)SelectObject(memDc,oldObj);
   if(hBitmap!=IntPtr.Zero)DeleteObject(hBitmap);
   if(memDc!=IntPtr.Zero)DeleteDC(memDc);
   ReleaseDC(IntPtr.Zero,screenDc);
  }
 }

 internal static byte[] CropRegionAsPng(BitmapSource fullBitmap,Int32Rect pixelRegion,out double upscaleFactor) {
  int x=Math.Clamp(pixelRegion.X,0,Math.Max(0,fullBitmap.PixelWidth-1));
  int y=Math.Clamp(pixelRegion.Y,0,Math.Max(0,fullBitmap.PixelHeight-1));
  int w=Math.Clamp(pixelRegion.Width,1,fullBitmap.PixelWidth-x);
  int h=Math.Clamp(pixelRegion.Height,1,fullBitmap.PixelHeight-y);
  var cropped=new CroppedBitmap(fullBitmap,new Int32Rect(x,y,w,h));
  upscaleFactor=1.0;
  BitmapSource finalSource=cropped;
  if(Math.Min(w,h)<160) {
   upscaleFactor=Math.Min(2.5,240.0/Math.Min(w,h));
   finalSource=new TransformedBitmap(cropped,new ScaleTransform(upscaleFactor,upscaleFactor));
  }
  return EncodeBitmapSourceAsPng(finalSource,upscaleSmall:false);
 }

 internal static async Task<TranslatorOcrResult> RecognizeAsync(byte[] imageBytes,string preferredLanguage,CancellationToken cancel) {
  var layout=await RecognizeLayoutAsync(imageBytes,preferredLanguage,cancel,groupBlocks:false).ConfigureAwait(false);
  string joined=string.Join("\n",layout.Blocks.Select(b=>b.Text));
  return new(joined.Trim(),layout.DetectedLanguage,layout.AvailableLanguages);
 }

 internal static async Task<TranslatorOcrLayoutResult> RecognizeLayoutAsync(byte[] imageBytes,string preferredLanguage,CancellationToken cancel,bool groupBlocks=true) {
  if(imageBytes==null||imageBytes.Length==0)throw new InvalidDataException("Изображение пустое.");
  string tempImg=Path.Combine(Path.GetTempPath(),$"orbinexis-ocr-{Guid.NewGuid():N}.png");
  string tempScript=Path.Combine(Path.GetTempPath(),$"orbinexis-ocr-{Guid.NewGuid():N}.ps1");
  try {
   await File.WriteAllBytesAsync(tempImg,imageBytes,cancel).ConfigureAwait(false);
   await File.WriteAllTextAsync(tempScript,Script,new UTF8Encoding(true),cancel).ConfigureAwait(false);
   var psi=new ProcessStartInfo {
    FileName="powershell.exe",
    Arguments=$"-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{tempScript}\" -ImagePath \"{tempImg}\" -PreferredLang \"{(preferredLanguage??"").Replace("\"","")}\"",
    UseShellExecute=false,
    CreateNoWindow=true,
    RedirectStandardOutput=true,
    RedirectStandardError=true,
    StandardOutputEncoding=Encoding.UTF8,
    StandardErrorEncoding=Encoding.UTF8
   };
   using var proc=Process.Start(psi)??throw new IOException("Не удалось запустить модуль распознавания Windows OCR.");
   using var reg=cancel.Register(()=>{try{if(!proc.HasExited)proc.Kill(true);}catch{}});
   string stdout=await proc.StandardOutput.ReadToEndAsync(cancel).ConfigureAwait(false);
   string stderr=await proc.StandardError.ReadToEndAsync(cancel).ConfigureAwait(false);
   await proc.WaitForExitAsync(cancel).ConfigureAwait(false);
   string jsonLine=stdout.Split(['\r','\n'],StringSplitOptions.RemoveEmptyEntries).LastOrDefault(l=>l.TrimStart().StartsWith('{'));
   if(string.IsNullOrWhiteSpace(jsonLine))
    throw new IOException(string.IsNullOrWhiteSpace(stderr)?"Windows OCR не вернул результат.":$"Windows OCR: {stderr.Trim()}");
   using var doc=JsonDocument.Parse(jsonLine);
   string lang=doc.RootElement.TryGetProperty("language",out var l)?l.GetString()??"":"";
   int imgW=doc.RootElement.TryGetProperty("width",out var wp)&&wp.ValueKind==JsonValueKind.Number?wp.GetInt32():0;
   int imgH=doc.RootElement.TryGetProperty("height",out var hp)&&hp.ValueKind==JsonValueKind.Number?hp.GetInt32():0;
   string[] available=[];
   if(doc.RootElement.TryGetProperty("available",out var a)) {
    if(a.ValueKind==JsonValueKind.Array)available=a.EnumerateArray().Select(x=>x.GetString()).Where(x=>!string.IsNullOrEmpty(x)).ToArray();
    else if(a.ValueKind==JsonValueKind.String&&!string.IsNullOrEmpty(a.GetString()))available=[a.GetString()];
   }
   var lines=new List<TranslatorOcrBlock>();
   var words=new List<TranslatorOcrBlock>();
   if(doc.RootElement.TryGetProperty("lines",out var linesEl)&&linesEl.ValueKind==JsonValueKind.Array) {
    foreach(var item in linesEl.EnumerateArray()) {
     string t=item.TryGetProperty("text",out var te)?te.GetString()?.Trim()??"":"";
     if(string.IsNullOrWhiteSpace(t))continue;
     double x=item.TryGetProperty("x",out var xe)?xe.GetDouble():0;
     double y=item.TryGetProperty("y",out var ye)?ye.GetDouble():0;
     double w=item.TryGetProperty("w",out var we)?we.GetDouble():1;
     double h=item.TryGetProperty("h",out var he)?he.GetDouble():1;
     lines.Add(new(x,y,w,h,t));
     if(item.TryGetProperty("words",out var items))foreach(var v in items.EnumerateArray())
      words.Add(new(v.GetProperty("x").GetDouble(),v.GetProperty("y").GetDouble(),v.GetProperty("w").GetDouble(),v.GetProperty("h").GetDouble(),v.GetProperty("text").GetString()));
    }
   }
   var finalBlocks=groupBlocks?GroupLinesIntoBlocks(lines):lines.ToArray();
   return new(finalBlocks,TranslatorLanguages.NormalizeDetected(lang),available,imgW,imgH){Words=words.ToArray()};
  }finally {
   try{if(File.Exists(tempImg))File.Delete(tempImg);}catch{}
   try{if(File.Exists(tempScript))File.Delete(tempScript);}catch{}
  }
 }

 internal static TranslatorOcrBlock[] GroupLinesIntoBlocks(IReadOnlyList<TranslatorOcrBlock> rawLines) {
  var filtered=rawLines
   .Where(l=>!string.IsNullOrWhiteSpace(l.Text)&&l.Text.EnumerateRunes().Any(r=>Rune.IsLetter(r)||Rune.IsDigit(r)))
   .Where(l=>l.Text.Length>=2||l.Text.EnumerateRunes().Any(r=>r.Value>=0x3040))
   .OrderBy(l=>l.Y).ThenBy(l=>l.X)
   .ToList();
  if(filtered.Count<=1)return filtered.ToArray();

  var groups=new List<(double MinX,double MinY,double MaxX,double MaxY,double LastBottom,double AvgH,List<string> Texts)>();
  foreach(var line in filtered) {
   double lLeft=line.X,lRight=line.X+line.Width,lTop=line.Y,lBottom=line.Y+line.Height;
   int best=-1;
   double bestDist=double.MaxValue;
   for(int i=0;i<groups.Count;i++) {
    var g=groups[i];
    double gapY=lTop-g.LastBottom;
    if(gapY<-g.AvgH*0.5||gapY>Math.Max(g.AvgH,line.Height)*0.95)continue;
    double heightRatio=Math.Max(g.AvgH,line.Height)/Math.Max(1.0,Math.Min(g.AvgH,line.Height));
    if(heightRatio>1.65)continue;
    double overlapX=Math.Min(g.MaxX,lRight)-Math.Max(g.MinX,lLeft);
    double minWidth=Math.Max(1.0,Math.Min(g.MaxX-g.MinX,line.Width));
    bool alignedLeft=Math.Abs(g.MinX-lLeft)<=Math.Max(g.AvgH*2.2,40);
    bool alignedCenter=Math.Abs(((g.MinX+g.MaxX)/2.0)-((lLeft+lRight)/2.0))<=Math.Max(g.AvgH*3.0,65);
    if(overlapX<=0&&!alignedLeft&&!alignedCenter)continue;
    if(overlapX<minWidth*0.2&&!alignedLeft&&!alignedCenter)continue;
    if(gapY<bestDist) {bestDist=gapY;best=i;}
   }
   if(best>=0) {
    var g=groups[best];
    g.Texts.Add(line.Text);
    groups[best]=(
     Math.Min(g.MinX,lLeft),
     Math.Min(g.MinY,lTop),
     Math.Max(g.MaxX,lRight),
     Math.Max(g.MaxY,lBottom),
     Math.Max(g.LastBottom,lBottom),
     (g.AvgH*(g.Texts.Count-1)+line.Height)/g.Texts.Count,
     g.Texts
    );
   }else {
    groups.Add((lLeft,lTop,lRight,lBottom,lBottom,line.Height,new List<string>{line.Text}));
   }
  }
  return groups
   .OrderBy(g=>g.MinY).ThenBy(g=>g.MinX)
   .Take(24)
   .Select(g=>new TranslatorOcrBlock(g.MinX,g.MinY,Math.Max(1,g.MaxX-g.MinX),Math.Max(1,g.MaxY-g.MinY),string.Join(" ",g.Texts)))
   .ToArray();
 }

 internal static string PackBatch(IReadOnlyList<string> blocks) {
  if(blocks==null||blocks.Count==0)return "";
  if(blocks.Count==1)return blocks[0];
  var sb=new StringBuilder();
  for(int i=0;i<blocks.Count;i++) {
   if(i>0)sb.Append("\n\n");
   sb.Append($"[{i+1}] ").Append(blocks[i].Replace("\r"," ").Replace("\n"," "));
  }
  return sb.ToString();
 }

 internal static string[] UnpackBatch(string translated,int expectedCount) {
  if(expectedCount<=0)return [];
  if(expectedCount==1)return [(translated??"").Trim()];
  var result=new string[expectedCount];
  var matches=Regex.Matches(translated??"",@"(?:^|\n)\s*\[\s*(\d+)\s*\]\s*");
  if(matches.Count>0) {
   for(int i=0;i<matches.Count;i++) {
    if(!int.TryParse(matches[i].Groups[1].Value,out int idx)||idx<1||idx>expectedCount)continue;
    int start=matches[i].Index+matches[i].Length;
    int end=i+1<matches.Count?matches[i+1].Index:(translated?.Length??start);
    if(end>=start)result[idx-1]=(translated??"")[start..end].Trim();
   }
   if(result.Count(s=>!string.IsNullOrWhiteSpace(s))>=Math.Max(1,expectedCount/2)) {
    for(int i=0;i<expectedCount;i++)result[i]??="";
    return result;
   }
  }
  var paras=Regex.Split((translated??"").Trim(),@"\r?\n\s*\r?\n").Where(p=>!string.IsNullOrWhiteSpace(p)).ToArray();
  if(paras.Length==expectedCount)return paras.Select(p=>p.Trim()).ToArray();
  var lines=(translated??"").Split(['\r','\n'],StringSplitOptions.RemoveEmptyEntries);
  for(int i=0;i<expectedCount;i++)result[i]=i<lines.Length?lines[i].Trim():"";
  return result;
 }

 [StructLayout(LayoutKind.Sequential)]struct NativePoint{public int X,Y;}
 [StructLayout(LayoutKind.Sequential)]struct NativeRect{public int Left,Top,Right,Bottom;}
 [StructLayout(LayoutKind.Sequential)]struct MonitorInfo{public int Size;public NativeRect Monitor,Work;public uint Flags;}
 [DllImport("user32.dll")]static extern bool GetCursorPos(out NativePoint point);
 [DllImport("user32.dll")]static extern IntPtr MonitorFromPoint(NativePoint point,uint flags);
 [DllImport("user32.dll")]static extern bool GetMonitorInfo(IntPtr monitor,ref MonitorInfo info);
 [DllImport("shcore.dll")]static extern int GetDpiForMonitor(IntPtr monitor,int dpiType,out uint dpiX,out uint dpiY);
 [DllImport("user32.dll")]static extern IntPtr GetDC(IntPtr hwnd);
 [DllImport("user32.dll")]static extern int ReleaseDC(IntPtr hwnd,IntPtr hdc);
 [DllImport("gdi32.dll")]static extern IntPtr CreateCompatibleDC(IntPtr hdc);
 [DllImport("gdi32.dll")]static extern bool DeleteDC(IntPtr hdc);
 [DllImport("gdi32.dll")]static extern IntPtr CreateCompatibleBitmap(IntPtr hdc,int width,int height);
 [DllImport("gdi32.dll")]static extern IntPtr SelectObject(IntPtr hdc,IntPtr hgdiobj);
 [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr hObject);
 [DllImport("gdi32.dll")]static extern bool BitBlt(IntPtr hdcDest,int xDest,int yDest,int w,int h,IntPtr hdcSrc,int xSrc,int ySrc,int rop);
}
