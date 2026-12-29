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
internal sealed record TranslatorOcrBlock(double X,double Y,double Width,double Height,string Text) { internal double LineHeight {get;init;} }
internal sealed record TranslatorOcrLayoutResult(TranslatorOcrBlock[] Blocks,string DetectedLanguage,string[] AvailableLanguages,int ImageWidth,int ImageHeight) {
 internal TranslatorOcrBlock[] Words {get;init;}=[];
 internal string EngineUsed {get;init;}="Windows";
 internal string FallbackReason {get;init;}="";
 internal string[] CloseCandidates {get;init;}=[];
}
internal sealed record BlockBatchResult(string[] Translations,int[] MissingIndices);
internal sealed record ScreenCaptureResult(BitmapSource Bitmap,byte[] PngBytes,Rect MonitorDipRect,int PixelWidth,int PixelHeight,int Left=0,int Top=0,int CursorX=0,int CursorY=0) {
 public ScreenCaptureResult(BitmapSource bitmap,byte[] png,Rect rect,int width,int height):this(bitmap,png,rect,width,height,0,0,0,0){}
}

internal static class TranslatorOcr {
 const string WorkerScript=@"
$ErrorActionPreference = 'Stop'
[Console]::InputEncoding = [System.Text.Encoding]::UTF8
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
[void][Windows.Graphics.Imaging.BitmapDecoder, Windows.Graphics.Imaging, ContentType=WindowsRuntime]
[void][Windows.Media.Ocr.OcrEngine, Windows.Foundation, ContentType=WindowsRuntime]
$avail = @([Windows.Media.Ocr.OcrEngine]::AvailableRecognizerLanguages)
$tags = @($avail | ForEach-Object { $_.LanguageTag })
$engineCache = @{}
function GetEngine($langObj) {
 $k = $langObj.LanguageTag
 if (-not $engineCache.ContainsKey($k)) {
  $engineCache[$k] = [Windows.Media.Ocr.OcrEngine]::TryCreateFromLanguage($langObj)
 }
 return $engineCache[$k]
}
function RunOcr($langObj, $sbmp) {
 $eng = GetEngine $langObj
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
function ScoreOcrText([string]$txt, [string]$langTag) {
 if (-not $txt) { return @{ score = -1e9; bad = 0; total = 0 } }
 $isCyr = $langTag -ilike 'ru*' -or $langTag -ilike 'uk*' -or $langTag -ilike 'bg*' -or $langTag -ilike 'sr*' -or $langTag -ilike 'be*'
 $isLat = $langTag -ilike 'en*' -or $langTag -ilike 'de*' -or $langTag -ilike 'fr*' -or $langTag -ilike 'es*' -or $langTag -ilike 'it*' -or $langTag -ilike 'pt*' -or $langTag -ilike 'pl*'
 $isEn = $langTag -ilike 'en*'
 $cjkCount = ([regex]::Matches($txt, '[\u3040-\u30FF\u4E00-\u9FFF\uAC00-\uD7AF]')).Count
 $score = 0.0; $badCount = 0; $totalCount = 0
 if (-not $isCyr -and -not $isLat) { $score += $cjkCount * 5.0 }
 $tokens = [regex]::Split($txt, '[^\p{L}\p{N}]+')
 foreach ($tok in $tokens) {
  if (-not $tok) { continue }
  $cyr = ([regex]::Matches($tok, '[\u0400-\u04FF]')).Count
  $lat = ([regex]::Matches($tok, '[A-Za-z]')).Count
  $extLat = ([regex]::Matches($tok, '[\u00C0-\u024F]')).Count
  $dig = ([regex]::Matches($tok, '[0-9]')).Count
  $letters = $cyr + $lat + $extLat
  if ($letters -eq 0) { continue }
  $totalCount++
  $bad = $false
  if ($dig -gt 0 -and $letters -ge 2) {
   if ($tok -notmatch '^(?:[vV]?\d+[A-Za-z]|[A-Za-z]\d+|\d+[xX]\d+|\d+[pPkKmMgGbB]{1,2}|[hHxX]\d+|mp[34]|MP[34]|utf8|UTF8)$') {
    $score -= $tok.Length * 6.0; $bad = $true
   }
  }
  if ($cyr -gt 0 -and ($lat + $extLat) -gt 0) {
   $score -= $tok.Length * 6.0; $bad = $true
  }
  if ($isEn -and $extLat -gt 0) {
   $score -= $extLat * 5.0; $bad = $true
  }
  if (-not $bad -and $letters -ge 3) {
   $onlyLetters = [regex]::Replace($tok, '[^A-Za-z\u00C0-\u024F\u0400-\u04FF]', '')
   $allLower = ($onlyLetters -ceq $onlyLetters.ToLowerInvariant())
   $allUpper = ($onlyLetters -ceq $onlyLetters.ToUpperInvariant())
   $isTitle = ($onlyLetters.Length -ge 2 -and ($onlyLetters.Substring(0,1) -ceq $onlyLetters.Substring(0,1).ToUpperInvariant()) -and ($onlyLetters.Substring(1) -ceq $onlyLetters.Substring(1).ToLowerInvariant()))
   if (-not $allLower -and -not $allUpper -and -not $isTitle) {
    $l2u = 0; $u2l = 0
    for ($i = 1; $i -lt $onlyLetters.Length; $i++) {
     $prevUp = [char]::IsUpper($onlyLetters[$i-1])
     $curUp = [char]::IsUpper($onlyLetters[$i])
     if (-not $prevUp -and $curUp) { $l2u++ }
     elseif ($prevUp -and -not $curUp) { $u2l++ }
    }
    $lastUp = [char]::IsUpper($onlyLetters[$onlyLetters.Length - 1])
    $benignCamel = ($l2u -eq 1 -and $u2l -le 2 -and -not $lastUp -and $onlyLetters.Length -le 14 -and $cyr -eq 0)
    if (-not $benignCamel) {
     $score -= $tok.Length * 5.0; $bad = $true
    }
   }
   if (-not $bad) {
    if ($cyr -eq $letters) {
     $hasV = $onlyLetters -match '[аеёиоуыэюяАЕЁИОУЫЭЮЯіїєІЇЄ]'
     if (-not $hasV -and $letters -ge 4) { $score -= $tok.Length * 4.0; $bad = $true }
    } elseif (($lat + $extLat) -eq $letters) {
     $hasV = $onlyLetters -match '[aeiouyAEIOUY]'
     if (-not $hasV -and (($letters -ge 3 -and -not $allUpper) -or $letters -ge 5)) { $score -= $tok.Length * 4.0; $bad = $true }
    }
   }
  }
  if ($bad) { $badCount++ }
  else {
   if ($letters -eq 1) { $score += 0.5 }
   elseif ($cyr -eq $letters) { $score += if ($isCyr) { $letters * 4.5 } else { $letters * 1.5 } }
   elseif ($lat -eq $letters) { $score += if ($isLat) { $letters * 4.0 } elseif ($isCyr) { $letters * 2.5 } else { $letters * 1.5 } }
   else { $score += $letters * 2.0 }
  }
 }
 return @{ score = $score; bad = $badCount; total = $totalCount }
}
[Console]::Out.WriteLine('READY')
[Console]::Out.Flush()
while ($true) {
 $rawLine = [Console]::In.ReadLine()
 if ($null -eq $rawLine) { break }
 if (-not $rawLine.Trim()) { continue }
 try {
  $req = $rawLine | ConvertFrom-Json
  if ($avail.Count -eq 0) {
   [Console]::Out.WriteLine('OCR:' + (@{ text = ''; language = ''; available = @(); width = 0; height = 0; lines = @() } | ConvertTo-Json -Compress -Depth 4))
   [Console]::Out.Flush()
   continue
  }
  $bytes = [Convert]::FromBase64String($req.b64)
  $ms = New-Object System.IO.MemoryStream(,$bytes)
  $ras = [System.IO.WindowsRuntimeStreamExtensions]::AsRandomAccessStream($ms)
  $decoder = Await ([Windows.Graphics.Imaging.BitmapDecoder]::CreateAsync($ras)) ([Windows.Graphics.Imaging.BitmapDecoder])
  $sbmp = Await ($decoder.GetSoftwareBitmapAsync()) ([Windows.Graphics.Imaging.SoftwareBitmap])
  $imgW = [int]$sbmp.PixelWidth
  $imgH = [int]$sbmp.PixelHeight
  $chosen = @{ text = ''; lines = @() }
  $chosenTag = ''
  $bestScore = [double]::NegativeInfinity
  $needFallback = $true
  $pref = [string]$req.lang
  if ($pref) {
   $match = $avail | Where-Object { $_.LanguageTag -ieq $pref -or $_.LanguageTag -ilike ($pref + '-*') } | Select-Object -First 1
   if ($match) {
    $chosen = RunOcr $match $sbmp
    $chosenTag = $match.LanguageTag
    if ($chosen.text) {
     $ev = ScoreOcrText $chosen.text $chosenTag
     $bestScore = [double]$ev.score
     $badPct = if ($ev.total -gt 0) { ($ev.bad * 100.0) / $ev.total } else { 0.0 }
     if ($bestScore -ge 0 -and -not ($ev.total -ge 3 -and $badPct -ge 15.0)) {
      $needFallback = $false
     }
    }
   }
  }
  if ($needFallback -and (!$pref -or $match)) {
   $candidates = New-Object System.Collections.ArrayList
   $en = $avail | Where-Object { $_.LanguageTag -ilike 'en*' } | Select-Object -First 1
   $ru = $avail | Where-Object { $_.LanguageTag -ilike 'ru*' } | Select-Object -First 1
   if ($en) { [void]$candidates.Add($en) }
   if ($ru -and $ru.LanguageTag -ne $en.LanguageTag) { [void]$candidates.Add($ru) }
   foreach ($a in $avail) {
    if ($candidates.Count -ge 3) { break }
    if (-not ($candidates | Where-Object { $_.LanguageTag -eq $a.LanguageTag })) { [void]$candidates.Add($a) }
   }
   $enResult = if ($chosenTag -ilike 'en*') { $chosen } else { $null }
   foreach ($c in $candidates) {
    if ($chosenTag -and $c.LanguageTag -eq $chosenTag) { continue }
    $out = RunOcr $c $sbmp
    if ($c.LanguageTag -ilike 'en*') { $enResult = $out }
    $txt = $out.text
    if (-not $txt) { continue }
    $ev = ScoreOcrText $txt $c.LanguageTag
    $score = [double]$ev.score
    if ($score -gt $bestScore) {
     $bestScore = $score
     $chosen = $out
     $chosenTag = $c.LanguageTag
    }
   }
   if ($chosenTag -ilike 'ru*' -and $null -ne $enResult -and $enResult.lines.Count -gt 0) {
    $enWords = New-Object System.Collections.ArrayList
    foreach ($el in $enResult.lines) {
     foreach ($ew in $el.words) { [void]$enWords.Add($ew) }
    }
    if ($enWords.Count -gt 0) {
     $rebuiltTexts = New-Object System.Collections.ArrayList
     foreach ($rl in $chosen.lines) {
      $newLineWords = New-Object System.Collections.ArrayList
      foreach ($rw in $rl.words) {
       $wt = [string]$rw.text
       if ($wt.Length -ge 2 -and $wt -notmatch '[\u0400-\u04FF]') {
        $rx1 = [double]$rw.x; $ry1 = [double]$rw.y; $rx2 = $rx1 + [double]$rw.w; $ry2 = $ry1 + [double]$rw.h
        $rArea = [math]::Max(1.0, [double]$rw.w * [double]$rw.h)
        $bestEn = $null; $bestIou = 0.0
        foreach ($ew in $enWords) {
         $ex1 = [double]$ew.x; $ey1 = [double]$ew.y; $ex2 = $ex1 + [double]$ew.w; $ey2 = $ey1 + [double]$ew.h
         $ix = [math]::Max(0.0, [math]::Min($rx2, $ex2) - [math]::Max($rx1, $ex1))
         $iy = [math]::Max(0.0, [math]::Min($ry2, $ey2) - [math]::Max($ry1, $ey1))
         if ($ix -le 0 -or $iy -le 0) { continue }
         $inter = $ix * $iy
         $union = [math]::Max(1.0, $rArea + ([double]$ew.w * [double]$ew.h) - $inter)
         $iou = $inter / $union
         if ($iou -ge 0.45 -and $iou -gt $bestIou) { $bestIou = $iou; $bestEn = $ew }
        }
        if ($null -ne $bestEn) {
         $et = [string]$bestEn.text
         if ($et -and $et -ne $wt) {
          $ruBad = ($wt -match '[A-Za-z][01][a-z]' -or $wt -match '^\d{2,3}96$' -or $wt -match '[A-Za-z]\d+[A-Za-z]')
          $enPct = ($et -match '^\d{1,3}%$' -and $wt -match '^\d{2,4}6$')
          $evRu = ScoreOcrText $wt 'en-US'
          $evEn = ScoreOcrText $et 'en-US'
          if ($enPct -or ($ruBad -and $evEn.bad -lt $evRu.bad) -or ($evEn.bad -eq 0 -and $evRu.bad -gt 0)) {
           $rw.text = $et
          }
         }
        }
       }
       [void]$newLineWords.Add([string]$rw.text)
      }
      if ($newLineWords.Count -gt 0) { $rl.text = ($newLineWords -join ' ') }
      [void]$rebuiltTexts.Add([string]$rl.text)
     }
     $chosen.text = ($rebuiltTexts -join ""`n"")
    }
   }
  }
  $sbmp.Dispose()
  $ras.Dispose()
  $ms.Dispose()
  $payload = @{ text = $chosen.text; language = $chosenTag; available = $tags; width = $imgW; height = $imgH; lines = @($chosen.lines) }
  [Console]::Out.WriteLine('OCR:' + ($payload | ConvertTo-Json -Compress -Depth 8))
  [Console]::Out.Flush()
 } catch {
  $err = @{ error = $_.Exception.Message } | ConvertTo-Json -Compress
  [Console]::Out.WriteLine('ERR:' + $err)
  [Console]::Out.Flush()
 }
}
";
 static readonly SemaphoreSlim workerGate=new(1,1);
 static Process workerProc;
 static System.Threading.Timer workerIdle;
 static readonly TimeSpan WorkerIdleTimeout=TimeSpan.FromSeconds(90);

 internal static void ShutdownWorker() {
  if(!workerGate.Wait(250))return;
  try{KillWorkerUnsafe();}
  finally{workerGate.Release();}
 }

 static void KillWorkerUnsafe() {
  workerIdle?.Dispose();workerIdle=null;
  if(workerProc!=null) {
   try{if(!workerProc.HasExited)workerProc.Kill(true);}catch{}
   try{workerProc.Dispose();}catch{}
   workerProc=null;
  }
 }

 static void ScheduleIdleShutdown() {
  workerIdle?.Dispose();
  workerIdle=new System.Threading.Timer(_=>{
   if(!workerGate.Wait(0))return;
   try{KillWorkerUnsafe();}
   finally{workerGate.Release();}
  },null,WorkerIdleTimeout,Timeout.InfiniteTimeSpan);
 }

 static async Task EnsureWorkerUnsafeAsync(CancellationToken cancel) {
  if(workerProc!=null&&!workerProc.HasExited)return;
  KillWorkerUnsafe();
  string encoded=Convert.ToBase64String(Encoding.Unicode.GetBytes(WorkerScript));
  var psi=new ProcessStartInfo {
   FileName="powershell.exe",
   Arguments=$"-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand {encoded}",
   UseShellExecute=false,
   CreateNoWindow=true,
   RedirectStandardInput=true,
   RedirectStandardOutput=true,
   RedirectStandardError=true,
   StandardInputEncoding=new UTF8Encoding(false),
   StandardOutputEncoding=Encoding.UTF8,
   StandardErrorEncoding=Encoding.UTF8
  };
  workerProc=Process.Start(psi)??throw new IOException("Не удалось запустить модуль распознавания Windows OCR.");
  string ready=await workerProc.StandardOutput.ReadLineAsync(cancel).ConfigureAwait(false);
  if(!string.Equals(ready,"READY",StringComparison.Ordinal)) {
   string err="";
   try{err=await workerProc.StandardError.ReadToEndAsync(CancellationToken.None).ConfigureAwait(false);}catch{}
   KillWorkerUnsafe();
   throw new IOException(string.IsNullOrWhiteSpace(err)?"Не удалось инициализировать Windows OCR.":$"Windows OCR: {err.Trim()}");
  }
 }

 internal static byte[] EnhanceImageForOcr(byte[] imageBytes,out double scale) {
  scale=1.0;
  var src=DecodeImage(imageBytes);
  int w=src.PixelWidth,h=src.PixelHeight;
  if(w<=0||h<=0)return imageBytes;
  BitmapSource working=src;
  if(Math.Max(w,h)<1200) {
   scale=Math.Min(2.0,1400.0/Math.Max(1,Math.Max(w,h)));
   if(scale>1.05) {
    var scaled=new TransformedBitmap(src,new ScaleTransform(scale,scale));
    scaled.Freeze();
    working=scaled;
   }else scale=1.0;
  }
  var converted=new FormatConvertedBitmap(working,PixelFormats.Bgra32,null,0);
  int pw=converted.PixelWidth,ph=converted.PixelHeight,stride=pw*4;
  var px=new byte[ph*stride];
  converted.CopyPixels(px,stride,0);
  long lumaSum=0;
  byte minL=255,maxL=0;
  int sampleCount=0;
  for(int i=0;i<px.Length;i+=16) {
   byte l=(byte)((px[i]*29+px[i+1]*150+px[i+2]*77)>>8);
   lumaSum+=l;sampleCount++;
   if(l<minL)minL=l;
   if(l>maxL)maxL=l;
  }
  bool darkBg=sampleCount>0&&(lumaSum/sampleCount)<115;
  double span=Math.Max(24.0,maxL-minL);
  for(int i=0;i<px.Length;i+=4) {
   byte l=(byte)((px[i]*29+px[i+1]*150+px[i+2]*77)>>8);
   int stretched=(int)Math.Clamp((l-minL)*255.0/span,0,255);
   if(darkBg)stretched=255-stretched;
   byte v=(byte)stretched;
   px[i]=px[i+1]=px[i+2]=v;
   px[i+3]=255;
  }
  var enhanced=BitmapSource.Create(pw,ph,96,96,PixelFormats.Bgra32,null,px,stride);
  enhanced.Freeze();
  return EncodeBitmapSourceAsPng(enhanced,upscaleSmall:false);
 }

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
  var primary=await RecognizeLayoutOnceAsync(imageBytes,preferredLanguage,cancel,groupBlocks).ConfigureAwait(false);
  if(primary.Blocks.Length>0||cancel.IsCancellationRequested)return primary;
  try {
   byte[] enhanced=EnhanceImageForOcr(imageBytes,out double scale);
   var fallback=await RecognizeLayoutOnceAsync(enhanced,preferredLanguage,cancel,groupBlocks).ConfigureAwait(false);
   if(fallback.Blocks.Length==0)return primary;
   if(Math.Abs(scale-1.0)>0.01) {
    var mappedBlocks=fallback.Blocks.Select(b=>new TranslatorOcrBlock(b.X/scale,b.Y/scale,b.Width/scale,b.Height/scale,b.Text){LineHeight=b.LineHeight>0?b.LineHeight/scale:b.Height/scale}).ToArray();
    var mappedWords=fallback.Words.Select(w=>new TranslatorOcrBlock(w.X/scale,w.Y/scale,w.Width/scale,w.Height/scale,w.Text){LineHeight=w.Height/scale}).ToArray();
    return new(mappedBlocks,fallback.DetectedLanguage,fallback.AvailableLanguages,primary.ImageWidth,primary.ImageHeight){Words=mappedWords};
   }
   return fallback;
  }catch(Exception)when(!cancel.IsCancellationRequested){return primary;}
 }

 static async Task<TranslatorOcrLayoutResult> RecognizeLayoutOnceAsync(byte[] imageBytes,string preferredLanguage,CancellationToken cancel,bool groupBlocks) {
  string reqLine=JsonSerializer.Serialize(new{b64=Convert.ToBase64String(imageBytes),lang=preferredLanguage??""});
  string jsonLine=null;
  await workerGate.WaitAsync(cancel).ConfigureAwait(false);
  try {
   for(int attempt=0;attempt<2;attempt++) {
    try {
     await EnsureWorkerUnsafeAsync(cancel).ConfigureAwait(false);
     workerIdle?.Change(Timeout.Infinite,Timeout.Infinite);
     await workerProc.StandardInput.WriteLineAsync(reqLine).ConfigureAwait(false);
     await workerProc.StandardInput.FlushAsync(cancel).ConfigureAwait(false);
     string line=await workerProc.StandardOutput.ReadLineAsync(cancel).ConfigureAwait(false);
     if(line==null)throw new IOException("Процесс Windows OCR завершился неожиданно.");
     if(line.StartsWith("ERR:",StringComparison.Ordinal)) {
      using var errDoc=JsonDocument.Parse(line[4..]);
      string msg=errDoc.RootElement.TryGetProperty("error",out var e)?e.GetString():"Ошибка Windows OCR.";
      throw new IOException($"Windows OCR: {msg}");
     }
     if(!line.StartsWith("OCR:",StringComparison.Ordinal))throw new IOException("Windows OCR вернул неожиданный ответ.");
     jsonLine=line[4..];
     break;
    }catch(OperationCanceledException) {
     KillWorkerUnsafe();
     throw;
    }catch when(attempt==0) {
     KillWorkerUnsafe();
    }
   }
   ScheduleIdleShutdown();
  }finally {
   workerGate.Release();
  }
  if(string.IsNullOrWhiteSpace(jsonLine))throw new IOException("Windows OCR не вернул результат.");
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
    string t=CleanOcrLineText(item.TryGetProperty("text",out var te)?te.GetString()?.Trim()??"":"");
    if(string.IsNullOrWhiteSpace(t))continue;
    double x=item.TryGetProperty("x",out var xe)?xe.GetDouble():0;
    double y=item.TryGetProperty("y",out var ye)?ye.GetDouble():0;
    double w=item.TryGetProperty("w",out var we)?we.GetDouble():1;
    double h=item.TryGetProperty("h",out var he)?he.GetDouble():1;
    lines.Add(new(x,y,w,h,t){LineHeight=h});
    if(item.TryGetProperty("words",out var items))foreach(var v in items.EnumerateArray())
     words.Add(new(v.GetProperty("x").GetDouble(),v.GetProperty("y").GetDouble(),v.GetProperty("w").GetDouble(),v.GetProperty("h").GetDouble(),v.GetProperty("text").GetString()));
   }
  }
  var finalBlocks=groupBlocks?GroupLinesIntoBlocks(lines):lines.ToArray();
  return new(finalBlocks,TranslatorLanguages.NormalizeDetected(lang),available,imgW,imgH){Words=words.ToArray()};
 }

 static readonly Regex BenignAlphaNum=new(@"^(?:[vV]?\d+[A-Za-z]|[A-Za-z]\d+|\d+[xX]\d+|\d+[pPkKmMgGbB]{1,2}|[hHxX]\d+|mp[34]|MP[34]|utf8|UTF8)$",RegexOptions.Compiled);
 static readonly Regex TokenSplit=new(@"[^\p{L}\p{N}]+",RegexOptions.Compiled);
 static readonly Regex CyrVowels=new(@"[аеёиоуыэюяАЕЁИОУЫЭЮЯіїєІЇЄ]",RegexOptions.Compiled);
 static readonly Regex LatVowels=new(@"[aeiouyAEIOUY]",RegexOptions.Compiled);

 internal static double ScoreOcrCandidate(string text,string langTag) {
  if(string.IsNullOrWhiteSpace(text))return -1e9;
  string tag=(langTag??"").ToLowerInvariant();
  bool isCyr=tag.StartsWith("ru")||tag.StartsWith("uk")||tag.StartsWith("bg")||tag.StartsWith("sr")||tag.StartsWith("be");
  bool isLat=tag.StartsWith("en")||tag.StartsWith("de")||tag.StartsWith("fr")||tag.StartsWith("es")||tag.StartsWith("it")||tag.StartsWith("pt")||tag.StartsWith("pl");
  bool isEn=tag.StartsWith("en");
  double score=0;
  if(!isCyr&&!isLat) {
   int cjk=text.EnumerateRunes().Count(r=>r.Value is (>=0x3040 and <=0x30FF) or (>=0x4E00 and <=0x9FFF) or (>=0xAC00 and <=0xD7AF));
   score+=cjk*5.0;
  }
  foreach(string tok in TokenSplit.Split(text)) {
   if(string.IsNullOrEmpty(tok))continue;
   int cyr=0,lat=0,extLat=0,dig=0;
   var lettersOnly=new StringBuilder(tok.Length);
   foreach(char ch in tok) {
    if(ch is >= '\u0400' and <= '\u04FF'){cyr++;lettersOnly.Append(ch);}
    else if(ch is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z')){lat++;lettersOnly.Append(ch);}
    else if(ch is >= '\u00C0' and <= '\u024F'){extLat++;lettersOnly.Append(ch);}
    else if(ch is >= '0' and <= '9'){dig++;}
   }
   int letters=cyr+lat+extLat;
   if(letters==0)continue;
   bool bad=false;
   if(dig>0&&letters>=2&&!BenignAlphaNum.IsMatch(tok)) {
    score-=tok.Length*6.0;bad=true;
   }
   if(cyr>0&&(lat+extLat)>0) {
    score-=tok.Length*6.0;bad=true;
   }
   if(isEn&&extLat>0) {
    score-=extLat*5.0;bad=true;
   }
   if(!bad&&letters>=3) {
    string only=lettersOnly.ToString();
    bool allLower=only==only.ToLowerInvariant();
    bool allUpper=only==only.ToUpperInvariant();
    bool isTitle=only.Length>=2&&char.IsUpper(only[0])&&only[1..]==only[1..].ToLowerInvariant();
    if(!allLower&&!allUpper&&!isTitle) {
     int l2u=0,u2l=0;
     for(int i=1;i<only.Length;i++) {
      bool prevUp=char.IsUpper(only[i-1]),curUp=char.IsUpper(only[i]);
      if(!prevUp&&curUp)l2u++;
      else if(prevUp&&!curUp)u2l++;
     }
     bool benignCamel=l2u==1&&u2l<=2&&!char.IsUpper(only[^1])&&only.Length<=14&&cyr==0;
     if(!benignCamel){score-=tok.Length*5.0;bad=true;}
    }
    if(!bad) {
     if(cyr==letters&&!CyrVowels.IsMatch(only)&&letters>=4){score-=tok.Length*4.0;bad=true;}
     else if((lat+extLat)==letters&&!LatVowels.IsMatch(only)&&((letters>=3&&!allUpper)||letters>=5)){score-=tok.Length*4.0;bad=true;}
    }
   }
   if(!bad) {
    if(letters==1)score+=0.5;
    else if(cyr==letters)score+=isCyr?letters*4.5:letters*1.5;
    else if(lat==letters)score+=isLat?letters*4.0:isCyr?letters*2.5:letters*1.5;
    else score+=letters*2.0;
   }
  }
  return score;
 }

 internal static bool IsAlreadyTargetLanguage(string text,string targetLang,string ocrDetectedLang=null) {
  if(string.IsNullOrWhiteSpace(text)||string.IsNullOrWhiteSpace(targetLang))return false;
  string trimmed=text.Trim();
  if(Regex.IsMatch(trimmed,@"^(?:https?://|www\.)\S+$",RegexOptions.IgnoreCase))return true;
  int cyr=0,lat=0,cjk=0,ukr=0;
  foreach(var r in text.EnumerateRunes()) {
   int v=r.Value;
   if(v is >=0x0400 and <=0x04FF) {
    cyr++;
    if(v is 0x0456 or 0x0406 or 0x0457 or 0x0407 or 0x0454 or 0x0404 or 0x0491 or 0x0490)ukr++;
   }else if(v is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z'))lat++;
   else if(v is (>=0x3040 and <=0x30FF) or (>=0x4E00 and <=0x9FFF) or (>=0xAC00 and <=0xD7AF))cjk++;
  }
  int total=cyr+lat+cjk;
  if(total==0)return true;
  string tl=targetLang.ToLowerInvariant();
  if(tl.StartsWith("ru"))return cjk==0&&ukr==0&&((cyr>=2&&(lat==0||cyr>=lat*2))||(cyr==1&&lat==0));
  if(tl.StartsWith("uk"))return cjk==0&&cyr>=2&&(lat==0||cyr>=lat*2);
  if(tl.StartsWith("en"))return cyr==0&&cjk==0&&lat>0&&string.Equals(ocrDetectedLang,"en",StringComparison.OrdinalIgnoreCase);
  return false;
 }

 static readonly Regex OcrZeroOneInLatin=new(@"(?<=[A-Za-z])[01]+(?=[a-z])",RegexOptions.Compiled);

 internal static string CleanOcrLineText(string text) {
  if(string.IsNullOrWhiteSpace(text))return "";
  string cleaned=OcrZeroOneInLatin.Replace(text,m=>m.Value.Replace('1','l').Replace('0','o'));
  return cleaned.Trim();
 }

 internal const int MaxScreenBlocks=120;

 internal static TranslatorOcrBlock[] GroupLinesIntoBlocks(IReadOnlyList<TranslatorOcrBlock> rawLines) {
  var filtered=rawLines
   .Where(l=>!string.IsNullOrWhiteSpace(l.Text)&&l.Text.EnumerateRunes().Any(r=>Rune.IsLetter(r)||Rune.IsDigit(r)))
   .Where(l=>l.Text.Length>=2||l.Text.EnumerateRunes().Any(r=>r.Value>=0x3040))
   .OrderBy(l=>l.Y).ThenBy(l=>l.X)
   .ToList();
  if(filtered.Count<=1)return filtered.ToArray();

  // Pass 1: Merge OCR fragments belonging to the same visual horizontal line (e.g. RU text + inline EN code chips).
  var mergedLines=new List<TranslatorOcrBlock>(filtered.Count);
  var used=new bool[filtered.Count];
  for(int i=0;i<filtered.Count;i++) {
   if(used[i])continue;
   used[i]=true;
   var row=new List<TranslatorOcrBlock>{filtered[i]};
   double baseCy=filtered[i].Y+filtered[i].Height*0.5;
   double baseH=filtered[i].LineHeight>0?filtered[i].LineHeight:filtered[i].Height;
   bool grew=true;
   while(grew) {
    grew=false;
    double rowMinX=row.Min(b=>b.X),rowMaxX=row.Max(b=>b.X+b.Width);
    double avgH=row.Average(b=>b.LineHeight>0?b.LineHeight:b.Height);
    double maxGapX=Math.Max(avgH*2.8,44.0);
    for(int j=0;j<filtered.Count;j++) {
     if(used[j])continue;
     var cand=filtered[j];
     double cH=cand.LineHeight>0?cand.LineHeight:cand.Height;
     double cCy=cand.Y+cand.Height*0.5;
     if(Math.Abs(cCy-baseCy)>Math.Max(avgH,cH)*0.48)continue;
     double hRatio=Math.Max(avgH,cH)/Math.Max(1.0,Math.Min(avgH,cH));
     if(hRatio>1.7)continue;
     double cRight=cand.X+cand.Width;
     double gapRight=cand.X-rowMaxX;
     double gapLeft=rowMinX-cRight;
     bool nearRight=gapRight>=-Math.Min(avgH,cH)*0.5&&gapRight<=maxGapX;
     bool nearLeft=gapLeft>=-Math.Min(avgH,cH)*0.5&&gapLeft<=maxGapX;
     if(!nearRight&&!nearLeft)continue;
     used[j]=true;
     row.Add(cand);
     baseCy=row.Average(b=>b.Y+b.Height*0.5);
     grew=true;
    }
   }
   row.Sort((a,b)=>a.X.CompareTo(b.X));
   if(row.Count==1) {
    mergedLines.Add(row[0]);
   }else {
    double minX=row.Min(b=>b.X),minY=row.Min(b=>b.Y);
    double maxX=row.Max(b=>b.X+b.Width),maxY=row.Max(b=>b.Y+b.Height);
    double avgH=row.Average(b=>b.LineHeight>0?b.LineHeight:b.Height);
    mergedLines.Add(new TranslatorOcrBlock(minX,minY,Math.Max(1,maxX-minX),Math.Max(1,maxY-minY),string.Join(" ",row.Select(b=>b.Text))){LineHeight=avgH});
   }
  }
  mergedLines.Sort((a,b)=>{int c=a.Y.CompareTo(b.Y);return c!=0?c:a.X.CompareTo(b.X);});

  // Pass 2: Merge vertically stacked lines into cohesive paragraphs while keeping true single-line height.
  var groups=new List<(double MinX,double MinY,double MaxX,double MaxY,double LastBottom,double AvgH,List<string> Texts)>();
  foreach(var line in mergedLines) {
   double lLeft=line.X,lRight=line.X+line.Width,lTop=line.Y,lBottom=line.Y+line.Height;
   double lH=line.LineHeight>0?line.LineHeight:line.Height;
   int best=-1;
   double bestDist=double.MaxValue;
   for(int i=0;i<groups.Count;i++) {
    var g=groups[i];
    double gapY=lTop-g.LastBottom;
    if(gapY<-g.AvgH*0.5||gapY>Math.Max(g.AvgH,lH)*0.95)continue;
    double heightRatio=Math.Max(g.AvgH,lH)/Math.Max(1.0,Math.Min(g.AvgH,lH));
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
     (g.AvgH*(g.Texts.Count-1)+lH)/g.Texts.Count,
     g.Texts
    );
   }else {
    groups.Add((lLeft,lTop,lRight,lBottom,lBottom,lH,new List<string>{line.Text}));
   }
  }
  return groups
   .OrderBy(g=>g.MinY).ThenBy(g=>g.MinX)
   .Take(MaxScreenBlocks)
   .Select(g=>new TranslatorOcrBlock(g.MinX,g.MinY,Math.Max(1,g.MaxX-g.MinX),Math.Max(1,g.MaxY-g.MinY),string.Join(" ",g.Texts)){LineHeight=g.AvgH})
   .ToArray();
 }

 internal static string PackBatch(IReadOnlyList<string> blocks) {
  if(blocks==null||blocks.Count==0)return "";
  if(blocks.Count==1)return blocks[0];
  var sb=new StringBuilder();
  for(int i=0;i<blocks.Count;i++) {
   if(i>0)sb.Append("\n");
   sb.Append($"[{i+1}] ").Append(blocks[i].Replace("\r"," ").Replace("\n"," "));
  }
  return sb.ToString();
 }

 internal static string[] UnpackBatch(string translated,int expectedCount) {
  if(expectedCount<=0)return [];
  if(expectedCount==1)return [(translated??"").Trim()];
  var result=new string[expectedCount];
  var matches=Regex.Matches(translated??"",@"(?:^|\s)\s*\[\s*(\d+)\s*\]\s*");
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

 internal static BlockBatchResult UnpackBatchStrict(string translated,int expectedCount) {
  if(expectedCount<=0)return new([],[]);
  if(expectedCount==1) {
   string single=(translated??"").Trim();
   return string.IsNullOrWhiteSpace(single)?new([""],[0]):new([single],[]);
  }
  var result=new string[expectedCount];
  var matches=Regex.Matches(translated??"",@"(?:^|\s)\s*\[\s*(\d+)\s*\]\s*");
  if(matches.Count>0) {
   for(int i=0;i<matches.Count;i++) {
    if(!int.TryParse(matches[i].Groups[1].Value,out int idx)||idx<1||idx>expectedCount)continue;
    int start=matches[i].Index+matches[i].Length;
    int end=i+1<matches.Count?matches[i+1].Index:(translated?.Length??start);
    if(end>=start) {
     string piece=(translated??"")[start..end].Trim();
     if(!string.IsNullOrWhiteSpace(piece))result[idx-1]=piece;
    }
   }
  } else {
   var paras=Regex.Split((translated??"").Trim(),@"\r?\n\s*\r?\n").Where(p=>!string.IsNullOrWhiteSpace(p)).ToArray();
   if(paras.Length==expectedCount) {
    for(int i=0;i<expectedCount;i++)result[i]=paras[i].Trim();
   } else {
    var lines=(translated??"").Split(['\r','\n'],StringSplitOptions.RemoveEmptyEntries);
    if(lines.Length==expectedCount) {
     for(int i=0;i<expectedCount;i++)result[i]=lines[i].Trim();
    }
   }
  }
  var missing=new List<int>();
  for(int i=0;i<expectedCount;i++) {
   if(string.IsNullOrWhiteSpace(result[i])) {
    result[i]="";
    missing.Add(i);
   }
  }
  return new(result,missing.ToArray());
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
