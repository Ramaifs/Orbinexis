using System.Buffers.Binary;
using System.IO;
using System.IO.Pipes;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Win32;

namespace Studio;

internal sealed class TranslatorBrowserBridge : IDisposable {
 internal const string Name="com.orbinexis.translator";
 internal const string Origin="chrome-extension://kacmgfnamepdigpbjoadlilgdhngnepd/";
 internal const string FirefoxId="translator@orbinexis.local";
 internal const string Provider="google-web";
 const int MaxFrame=65536;
 static string PipeName=>Name+"."+System.Diagnostics.Process.GetCurrentProcess().SessionId;
 readonly CancellationTokenSource lifetime=new();
 readonly object gate=new();
 readonly SemaphoreSlim writes=new(1);
 readonly string expectedBrowser;
 readonly string pipeName;
 readonly Action<bool> connected;
 NamedPipeServerStream browser;
 Pending pending;
 sealed record Pending(string Id,TaskCompletionSource<JsonObject> Completion);

 internal TranslatorBrowserBridge(string expectedBrowser=null,Action<bool> connected=null,string pipeName=null) {
  this.expectedBrowser=expectedBrowser;
  this.connected=connected;
  this.pipeName=pipeName??PipeName;
  _=Listen(lifetime.Token);
 }
 async Task Listen(CancellationToken cancel) {
  while(!cancel.IsCancellationRequested) {
   using var pipe=new NamedPipeServerStream(pipeName,PipeDirection.InOut,1,PipeTransmissionMode.Byte,
    PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly);
   bool accepted=false;
   try {
    await pipe.WaitForConnectionAsync(cancel).ConfigureAwait(false);
    if(expectedBrowser!=null) {
     using var handshake=CancellationTokenSource.CreateLinkedTokenSource(cancel);
     handshake.CancelAfter(TimeSpan.FromSeconds(3));
     var hello=await Read(pipe,handshake.Token).ConfigureAwait(false);
     if(expectedBrowser.Length==0||hello?["type"]?.ToString()!="browser"||
        !string.Equals(hello["executable"]?.ToString(),expectedBrowser,StringComparison.OrdinalIgnoreCase))continue;
    }
    lock(gate)browser=pipe;
    accepted=true;
    connected?.Invoke(true);
    while(!cancel.IsCancellationRequested) {
     var reply=await Read(pipe,cancel).ConfigureAwait(false);
     if(reply==null)break;
     lock(gate) {
      if(pending is {} request&&reply["id"]?.ToString()==request.Id)
       request.Completion.TrySetResult(reply);
     }
    }
   }catch(IOException){}catch(JsonException){}catch(OperationCanceledException)when(!cancel.IsCancellationRequested){}
   catch(Exception error)when(cancel.IsCancellationRequested&&error is (OperationCanceledException or ObjectDisposedException)){}
   finally {
    lock(gate) {
     browser=null;
     pending?.Completion.TrySetException(new IOException("Расширение отключилось. Подключите его в браузере."));
    }
    if(accepted)connected?.Invoke(false);
   }
  }
 }
 internal async Task<TranslatorResult> Translate(string text,string from,string to,CancellationToken cancel) {
  if((from!=null&&TranslatorLanguages.Find(from)==null)||TranslatorLanguages.Find(to)==null||from==to||
     string.IsNullOrWhiteSpace(text)||text.Length>TranslatorInput.Limit)
   throw new InvalidDataException("Выберите поддерживаемую языковую пару и выделите текст для перевода.");
  string source=TranslatorLanguages.ProviderCode(Provider,from,false)??"auto";
  string target=TranslatorLanguages.ProviderCode(Provider,to,true);
  var current=new Pending(Guid.NewGuid().ToString("N"),new(TaskCreationOptions.RunContinuationsAsynchronously));
  NamedPipeServerStream pipe;
  lock(gate) {
   pipe=browser??throw new InvalidOperationException("Подключите расширение Orbinexis в браузере.");
   pending=current;
  }
  try {
   var message=new JsonObject{["type"]="translate",["id"]=current.Id,["text"]=text,["from"]=source,["to"]=target};
   await writes.WaitAsync(cancel).ConfigureAwait(false);
   try {await Write(pipe,message,lifetime.Token).ConfigureAwait(false);}
   finally{writes.Release();}
   var reply=await current.Completion.Task.WaitAsync(TimeSpan.FromSeconds(35),cancel).ConfigureAwait(false);
   string result=reply["text"]?.ToString();
   if(!string.IsNullOrWhiteSpace(result)&&result.Length<=12000) {
    string original=from??TranslatorLanguages.NormalizeDetected(reply["detected"]?.ToString());
    if(from==null&&original==to)
     throw new InvalidDataException("Сервис определил тот же язык, что и язык перевода. Выберите другой язык.");
    return new(result.Trim(),original);
   }
   throw new IOException(reply["error"]?.ToString() switch {
    "consent"=>"Откройте вкладку Google Translate и завершите действие, которое запрашивает сайт.",
    "closed"=>"Вкладка Google Translate закрыта. Вызовите перевод снова.",
    "timeout"=>"Страница Google Translate не вернула перевод. Проверьте её в браузере.",
    _=>"Расширение не получило перевод со страницы Google."
   });
  }catch(TimeoutException) {
   await CancelBrowserRequest(pipe,current).ConfigureAwait(false);
   throw new IOException("Истекло время ожидания перевода Google.");
  }catch(OperationCanceledException)when(cancel.IsCancellationRequested) {
   await CancelBrowserRequest(pipe,current).ConfigureAwait(false);
   throw;
  }finally{lock(gate){if(ReferenceEquals(pending,current))pending=null;}}
 }
 async Task CancelBrowserRequest(NamedPipeServerStream pipe,Pending request) {
  try {
   await writes.WaitAsync(lifetime.Token).ConfigureAwait(false);
   try {
    lock(gate){if(!ReferenceEquals(pending,request)||!ReferenceEquals(browser,pipe))return;}
    await Write(pipe,new JsonObject{["type"]="cancel",["id"]=request.Id},lifetime.Token).ConfigureAwait(false);
   }finally{writes.Release();}
  }catch(Exception error)when(error is IOException or OperationCanceledException or ObjectDisposedException){}
 }
 internal static void Register(string family=null) {
  string extension=Path.Combine(AppContext.BaseDirectory,"BrowserExtension","manifest.json");
  if(!File.Exists(extension))throw new IOException("Папка BrowserExtension отсутствует в комплекте Studio.");
  string directory=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Orbinexis Studio","Browser");
  Directory.CreateDirectory(directory);
  var manifest=new JsonObject{
   ["name"]=Name,["description"]="Orbinexis Runtime translation bridge",["path"]=Environment.ProcessPath,
   ["type"]="stdio"
  };
  void RegisterHost(string filename,string permission,string identifier,params string[] browsers) {
   string path=Path.Combine(directory,filename);
   var entry=(JsonObject)manifest.DeepClone();
   entry[permission]=new JsonArray(identifier);
   WorkspaceDocument.WriteAtomic(path,entry);
   foreach(string browser in browsers) {
    string subkey=string.Join('\\',"Software",browser,"NativeMessagingHosts",Name);
    using var key=Registry.CurrentUser.CreateSubKey(subkey)
     ??throw new IOException("Не удалось зарегистрировать связь с "+browser+".");
    key.SetValue("",path,RegistryValueKind.String);
   }
  }
  if(family is null or "chrome" or "opera")RegisterHost("translator-host-chrome.json","allowed_origins",Origin,@"Google\Chrome");
  if(family is null or "edge")RegisterHost("translator-host-edge.json","allowed_origins",Origin,@"Microsoft\Edge");
  if(family is null or "firefox")RegisterHost("translator-host-firefox.json","allowed_extensions",FirefoxId,"Mozilla");
 }
 internal static async Task Host() {
  using var input=Console.OpenStandardInput();
  using var output=Console.OpenStandardOutput();
  using var pipe=new NamedPipeClientStream(".",PipeName,PipeDirection.InOut,PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly);
  using var stop=new CancellationTokenSource();
  try {
   await pipe.ConnectAsync(2500,stop.Token).ConfigureAwait(false);
   await Write(pipe,new JsonObject{["type"]="browser",["executable"]=TranslatorBrowser.NativeHostBrowser()},stop.Token).ConfigureAwait(false);
   await Write(output,new JsonObject{["type"]="ready"},stop.Token).ConfigureAwait(false);
   var completed=await Task.WhenAny(Forward(input,pipe,stop.Token),Forward(pipe,output,stop.Token)).ConfigureAwait(false);
   await completed.ConfigureAwait(false);
  }catch(Exception error)when(error is IOException or OperationCanceledException or TimeoutException or UnauthorizedAccessException) {
   try{await Write(output,new JsonObject{["type"]="offline"},CancellationToken.None).ConfigureAwait(false);}
   catch(IOException){}
  }finally{stop.Cancel();}
 }
 static async Task Forward(Stream input,Stream output,CancellationToken cancel) {
  while(await Read(input,cancel).ConfigureAwait(false) is {} message)
   await Write(output,message,cancel).ConfigureAwait(false);
 }
 static async Task<JsonObject> Read(Stream stream,CancellationToken cancel) {
  var size=new byte[4];
  if(await stream.ReadAsync(size.AsMemory(0,1),cancel).ConfigureAwait(false)==0)return null;
  await stream.ReadExactlyAsync(size.AsMemory(1),cancel).ConfigureAwait(false);
  int length=BinaryPrimitives.ReadInt32LittleEndian(size);
  if(length is <=0 or >MaxFrame)throw new IOException("Некорректный размер сообщения расширения.");
  var payload=new byte[length];
  await stream.ReadExactlyAsync(payload,cancel).ConfigureAwait(false);
  return JsonNode.Parse(payload) as JsonObject??throw new IOException("Некорректное сообщение расширения.");
 }
 static async Task Write(Stream stream,JsonObject message,CancellationToken cancel) {
  byte[] payload=JsonSerializer.SerializeToUtf8Bytes(message);
  if(payload.Length>MaxFrame)throw new IOException("Сообщение расширения слишком длинное.");
  var frame=new byte[4+payload.Length];
  BinaryPrimitives.WriteInt32LittleEndian(frame,payload.Length);
  payload.CopyTo(frame,4);
  await stream.WriteAsync(frame,cancel).ConfigureAwait(false);
  await stream.FlushAsync(cancel).ConfigureAwait(false);
 }
 public void Dispose() {
  lifetime.Cancel();
  lock(gate)browser?.Dispose();
  lifetime.Dispose();
 }
}
