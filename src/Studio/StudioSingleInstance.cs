using System.IO;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Studio;

internal sealed class StudioSingleInstance : IDisposable {
 readonly Mutex mutex;
 readonly string pipeName;
 readonly CancellationTokenSource cancel=new();
 bool disposed;

 StudioSingleInstance(Mutex mutex,string pipeName) {
  this.mutex=mutex;
  this.pipeName=pipeName;
 }

 static string Key(string executablePath) {
  string normalized=Path.GetFullPath(executablePath??AppContext.BaseDirectory).ToUpperInvariant();
  return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)))[..16];
 }

 static string MutexName(string executablePath)=>$@"Local\Orbinexis.Studio.Gui.{Key(executablePath)}";
 static string PipeName(string executablePath)=>$"Orbinexis.Studio.Gui.{System.Diagnostics.Process.GetCurrentProcess().SessionId}.{Key(executablePath)}";

 internal static StudioSingleInstance TryAcquire(string executablePath) {
  var m=new Mutex(false,MutexName(executablePath));
  bool owned=false;
  try {owned=m.WaitOne(0);}
  catch(AbandonedMutexException){owned=true;}
  if(!owned){m.Dispose();return null;}
  return new StudioSingleInstance(m,PipeName(executablePath));
 }

 internal static bool TryForward(string executablePath,string[] args) {
  try {
   using var client=new NamedPipeClientStream(".",PipeName(executablePath),PipeDirection.Out,PipeOptions.CurrentUserOnly);
   client.Connect(1200);
   using var writer=new StreamWriter(client,new UTF8Encoding(false),leaveOpen:false);
   writer.WriteLine(JsonSerializer.Serialize(args??Array.Empty<string>()));
   writer.Flush();
   return true;
  }catch(Exception error)when(error is IOException or TimeoutException or UnauthorizedAccessException) {
   return false;
  }
 }

 internal void Listen(Action<string[]> onActivated) {
  _=Task.Run(async()=>{
   while(!cancel.IsCancellationRequested) {
    try {
     using var server=new NamedPipeServerStream(pipeName,PipeDirection.In,1,PipeTransmissionMode.Byte,
      PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly);
     await server.WaitForConnectionAsync(cancel.Token).ConfigureAwait(false);
     using var reader=new StreamReader(server,Encoding.UTF8);
     string line=await reader.ReadLineAsync(cancel.Token).ConfigureAwait(false);
     if(string.IsNullOrWhiteSpace(line))continue;
     var received=JsonSerializer.Deserialize<string[]>(line)??Array.Empty<string>();
     onActivated?.Invoke(received);
    }catch(OperationCanceledException)when(cancel.IsCancellationRequested){break;}
    catch(Exception error)when(error is IOException or UnauthorizedAccessException or JsonException){}
   }
  });
 }

 public void Dispose() {
  if(disposed)return;
  disposed=true;
  cancel.Cancel();
  try{mutex.ReleaseMutex();}catch(ApplicationException){}
  mutex.Dispose();
  cancel.Dispose();
 }
}
