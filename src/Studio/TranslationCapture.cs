using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Studio;

internal sealed class TranslationCapture(string source):IDisposable {
 Process process;
 bool isolated;
 string lastError;
 internal Task<ScreenCaptureResult> Grab(IntPtr target,bool word,bool encode,CancellationToken cancel)=>
  Task.Run(()=>{isolated=source=="WGC"&&target!=IntPtr.Zero;return TranslatorOcr.CaptureArea(target,word,encode,source is "DXGI" or "WGC"?ReadFrame:null,cancel,source=="WGC"&&target!=IntPtr.Zero);},cancel);

 BitmapSource ReadFrame(IntPtr monitor,int x,int y,int width,int height,CancellationToken cancel){
  if(process==null){
   if(!File.Exists(TranslationLibrary.ToolsPython))throw new IOException("Установите WGC и DXGI в настройках переводчика.");
   process=TranslationModels.Start(TranslationLibrary.ToolsPython,"-I","-X","utf8","-c",TranslationModels.Resource("TranslationCapture.py"));
   process.ErrorDataReceived+=(_,e)=>{if(!string.IsNullOrEmpty(e.Data))lastError=e.Data;};
   process.BeginErrorReadLine();
  }
  using var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancel);
  timeout.CancelAfter(TimeSpan.FromSeconds(15));
  using var registration=timeout.Token.Register(Stop);
  process.StandardInput.WriteLine(JsonSerializer.Serialize(new object[]{isolated?"window":source=="WGC"?"winrt":"dxgi",monitor.ToInt64(),x,y,width,height}));
  var data=new byte[checked(width*height*4)];
  try{process.StandardOutput.BaseStream.ReadExactly(data);}
  catch(EndOfStreamException){cancel.ThrowIfCancellationRequested();throw new IOException($"При захвате {source} не получен кадр. Проверьте установку модуля и доступ к монитору. "+lastError);}
  var image=BitmapSource.Create(width,height,96,96,PixelFormats.Bgr32,null,data,width*4);
  image.Freeze();
  return image;
 }
 void Stop(){try{if(process!=null&&!process.HasExited)process.Kill(true);}catch{}}
 public void Dispose(){Stop();process?.Dispose();}
}
