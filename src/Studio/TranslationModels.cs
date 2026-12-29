using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Studio;

internal static class TranslationModels {
 internal static string Root=>Path.Combine(StudioPreferences.DefaultRoot,"Translation");
 internal static bool OpusInstalled=>File.Exists(Path.Combine(Root,"opus-env","ready"));
 internal static string[] OpusFiles(string root){
  var manifest=JsonNode.Parse(Resource("TranslationModels.json")).AsObject();
  return manifest.SelectMany(pair=>pair.Value.AsObject().Select(file=>Path.Combine(root,pair.Key,file.Key)))
   .Prepend(Path.Combine(root,"opus-env","ready")).Where(File.Exists).ToArray();
 }
 internal static void RemoveOpus(string root){
  if(!mutex.Wait(0))throw new IOException("Дождитесь окончания перевода.");
  try {
   var files=OpusFiles(root);
   foreach(string file in files){
    var parent=Directory.GetParent(file);
    if(parent.Attributes.HasFlag(FileAttributes.ReparsePoint)||parent.Parent.Attributes.HasFlag(FileAttributes.ReparsePoint))
     throw new IOException("Удаление через ссылку на другую папку отключено.");
   }
   Stop();
   foreach(string file in files)File.Delete(file);
  }finally{mutex.Release();}
 }
 internal static async Task<bool?> GemmaInstalled(){
  try{
   using var timeout=new CancellationTokenSource(2000);
   var data=await ollama.GetFromJsonAsync<JsonObject>("tags",timeout.Token);
   return data?["models"]?.AsArray().Any(item=>item?["name"]?.ToString()==Model);
  }catch(Exception e) when(e is HttpRequestException or OperationCanceledException or JsonException or InvalidOperationException){return null;}
 }
 static readonly HttpClient ollama=new(new SocketsHttpHandler{AllowAutoRedirect=false,UseProxy=false}){BaseAddress=new("http://127.0.0.1:11434/api/"),Timeout=Timeout.InfiniteTimeSpan};
 const string Model="translategemma:4b";
 static readonly SemaphoreSlim mutex=new(1);
 static Process worker;
 static readonly Timer idle=new(_=>Release(),null,Timeout.Infinite,Timeout.Infinite);
 static void Release() {
  if(!mutex.Wait(0))return;
  try{Stop();}finally{mutex.Release();}
 }
 static void Stop() {
  if(worker==null)return;
  try{worker.StandardInput.Close();if(!worker.HasExited)worker.Kill(true);}catch(Exception){}
  worker.Dispose();worker=null;
 }
 internal static string Resource(string name) {
  using var reader=new StreamReader(typeof(TranslationModels).Assembly.GetManifestResourceStream("Studio."+name));
  return reader.ReadToEnd();
 }
 internal static Process Start(string executable,params string[] args) {
  Directory.CreateDirectory(Root);
  var start=new ProcessStartInfo(executable){WorkingDirectory=Root,UseShellExecute=false,CreateNoWindow=true,
   RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,
   StandardInputEncoding=new UTF8Encoding(false),StandardErrorEncoding=Encoding.UTF8};
  foreach(var arg in args)start.ArgumentList.Add(arg);
  return Process.Start(start);
 }
 internal static Task Install(string id,IProgress<string> progress,CancellationToken cancel)=>
  Install(id,progress,cancel,null);

 internal static async Task Install(string id,IProgress<string> progress,CancellationToken cancel,Func<string,bool> confirmManualFallback) {
  if(id=="gemma") {
   await PythonRuntime.EnsureOllamaRunningAsync(ollama,progress,cancel);
   using var request=new HttpRequestMessage(HttpMethod.Post,"pull"){Content=JsonContent.Create(new{model=Model,stream=true})};
   using var response=await ollama.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,cancel);
   response.EnsureSuccessStatusCode();
   using var reader=new StreamReader(await response.Content.ReadAsStreamAsync(cancel));
   while(await reader.ReadLineAsync(cancel) is string line) {
    var data=JsonNode.Parse(line);
    if(data["error"]!=null)throw new IOException(data["error"].ToString());
    string status=data["status"]?.ToString();
    if(status=="success")return;
    progress.Report(data["total"] is {} total&&data["completed"] is {} done?$"{100*done.GetValue<long>()/Math.Max(1,total.GetValue<long>())}%":status);
   }
   throw new IOException("Ollama прервала загрузку.");
  }
  string python=await PythonRuntime.EnsurePython312Async(progress,cancel,confirmManualFallback);
  progress?.Report("Запуск подготовки OPUS-MT…");
  using var p=Start(python,"-I","-X","utf8","-c",Resource("TranslationWorker.py"),"setup",Resource("TranslationModels.json"));
  using var registration=cancel.Register(()=>{try{p.Kill(true);}catch{}});
  var errors=p.StandardError.ReadToEndAsync();
  while(await p.StandardOutput.ReadLineAsync(cancel) is string line)progress?.Report(line);
  await p.WaitForExitAsync(cancel);
  if(p.ExitCode!=0)throw new IOException((await errors).Trim().Split('\n').LastOrDefault()??"Ошибка установки Python.");
 }
 internal static async Task<string> Translate(string id,string text,TranslatorPair pair,CancellationToken cancel) {
  string result;
  if(id=="gemma") {
   string lang(string code)=>code switch {"en"=>"English","ru"=>"Russian",_=>code};
   string prompt=$"You are a professional {lang(pair.From)} ({pair.From}) to {lang(pair.To)} ({pair.To}) translator. Your goal is to accurately convey the meaning and nuances of the original {lang(pair.From)} text while adhering to {lang(pair.To)} grammar, vocabulary, and cultural sensitivities.\nProduce only the {lang(pair.To)} translation, without any additional explanations or commentary. Please translate the following {lang(pair.From)} text into {lang(pair.To)}:\n\n\n{text}";
   using var response=await ollama.PostAsJsonAsync("generate",new{model=Model,prompt,stream=false,keep_alive="90s",options=new{temperature=0}},cancel);
   if(!response.IsSuccessStatusCode)throw new IOException("Проверьте установку TranslateGemma в Ollama.");
   result=(await response.Content.ReadFromJsonAsync<JsonObject>(cancel))?["response"]?.ToString();
  }else{
   await mutex.WaitAsync(cancel);
   try {
    idle.Change(Timeout.Infinite,Timeout.Infinite);
    if(!File.Exists(Path.Combine(Root,"opus-env","ready")))throw new IOException("Загрузите OPUS-MT в настройках переводчика.");
    if(worker==null||worker.HasExited) {
     Stop();
     worker=Start(Path.Combine(Root,"opus-env","Scripts","python.exe"),"-I","-X","utf8","-c",Resource("TranslationWorker.py"),"serve");
     worker.BeginErrorReadLine();
    }
    await worker.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new[]{pair.From+"-"+pair.To,text}));
    string line=await worker.StandardOutput.ReadLineAsync(cancel);
    result=line==null?null:JsonSerializer.Deserialize<string>(line);
   }catch{Stop();throw;}
   finally{idle.Change(90000,Timeout.Infinite);mutex.Release();}
  }
  return !string.IsNullOrWhiteSpace(result)?result.Trim():throw new IOException("Нет ответа модели. Проверьте языковую пару и установку.");
 }
}
