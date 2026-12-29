using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text;
using Microsoft.Win32;

namespace Studio;

internal sealed class PythonSetupRequiredException(string installerPath,string downloadUrl,string message) : IOException(message) {
 internal string InstallerPath {get;}=installerPath;
 internal string DownloadUrl {get;}=downloadUrl;
}

internal static class PythonRuntime {
 internal const string Python312Version="3.12.10";
 internal const string Python312InstallerUrl="https://www.python.org/ftp/python/3.12.10/python-3.12.10-amd64.exe";
 internal const string Python312DownloadPageUrl="https://www.python.org/downloads/release/python-31210/";
 internal const string OllamaDownloadPageUrl="https://ollama.com/download/windows";

 static readonly object cacheGate=new();
 static string cachedPython312;

 internal static void ClearCache() {
  lock(cacheGate)cachedPython312=null;
 }

 internal static string FindPython312(bool bypassCache=false) {
  lock(cacheGate) {
   if(!bypassCache&&!string.IsNullOrEmpty(cachedPython312)&&File.Exists(cachedPython312))
    return cachedPython312;
  }
  foreach(string candidate in EnumeratePython312Candidates()) {
   if(IsValidPython312X64(candidate)) {
    lock(cacheGate)cachedPython312=candidate;
    return candidate;
   }
  }
  return null;
 }

 internal static IEnumerable<string> EnumeratePython312Candidates() {
  var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  IEnumerable<string> YieldIfExists(string path) {
   if(string.IsNullOrWhiteSpace(path))yield break;
   string full;
   try{full=Path.GetFullPath(path.Trim().Trim('"'));}catch{yield break;}
   if(File.Exists(full)&&seen.Add(full))yield return full;
  }

  // 1. PEP 514 Windows Registry (per-user first, then machine)
  foreach(var hive in new[]{Registry.CurrentUser,Registry.LocalMachine}) {
   foreach(string sub in new[]{@"SOFTWARE\Python\PythonCore\3.12\InstallPath",@"SOFTWARE\Wow6432Node\Python\PythonCore\3.12\InstallPath"}) {
    string exe=null,dir=null;
    try {
     using var key=hive.OpenSubKey(sub,false);
     if(key!=null) {
      exe=key.GetValue("ExecutablePath")?.ToString();
      dir=key.GetValue("")?.ToString();
     }
    } catch {}
    foreach(string c in YieldIfExists(exe))yield return c;
    if(!string.IsNullOrWhiteSpace(dir))
     foreach(string c in YieldIfExists(Path.Combine(dir,"python.exe")))yield return c;
   }
  }

  // 2. Standard Windows Python 3.12 installation paths
  string localApp=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
  string progFiles=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
  foreach(string path in new[] {
   Path.Combine(localApp,"Programs","Python","Python312","python.exe"),
   Path.Combine(progFiles,"Python312","python.exe"),
   @"C:\Python312\python.exe"
  }) {
   foreach(string c in YieldIfExists(path))yield return c;
  }

  // 3. Base Python referenced by any already-created Orbinexis venv (pyvenv.cfg)
  foreach(string venvName in new[]{"ocr","opus-env","tools"}) {
   string cfg=Path.Combine(TranslationModels.Root,venvName,"pyvenv.cfg");
   if(!File.Exists(cfg))continue;
   string homeDir=null;
   try {
    foreach(string line in File.ReadLines(cfg)) {
     if(line.StartsWith("home",StringComparison.OrdinalIgnoreCase)&&line.IndexOf('=') is int eq&&eq>0) {
      homeDir=line[(eq+1)..].Trim();
      break;
     }
    }
   } catch {}
   if(!string.IsNullOrWhiteSpace(homeDir))
    foreach(string c in YieldIfExists(Path.Combine(homeDir,"python.exe")))yield return c;
  }

  // 4. py.exe launcher (-3.12)
  foreach(string pyExe in new[]{"py.exe",Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"py.exe")}) {
   string resolved=TryResolveViaPyLauncher(pyExe);
   foreach(string c in YieldIfExists(resolved))yield return c;
  }

  // 5. python.exe on PATH
  string pathEnv=Environment.GetEnvironmentVariable("PATH")??"";
  foreach(string dir in pathEnv.Split(Path.PathSeparator,StringSplitOptions.RemoveEmptyEntries)) {
   string trimmed=dir.Trim().Trim('"');
   if(string.IsNullOrEmpty(trimmed)||trimmed.Contains("WindowsApps",StringComparison.OrdinalIgnoreCase))continue;
   foreach(string c in YieldIfExists(Path.Combine(trimmed,"python.exe")))yield return c;
  }
 }

 static string TryResolveViaPyLauncher(string pyExecutable) {
  try {
   var psi=new ProcessStartInfo(pyExecutable) {
    UseShellExecute=false,CreateNoWindow=true,
    RedirectStandardOutput=true,RedirectStandardError=true,
    StandardOutputEncoding=Encoding.UTF8
   };
   psi.ArgumentList.Add("-3.12");
   psi.ArgumentList.Add("-c");
   psi.ArgumentList.Add("import sys; print(sys.executable)");
   using var p=Process.Start(psi);
   if(p==null)return null;
   string stdout=p.StandardOutput.ReadToEnd();
   if(!p.WaitForExit(3500)){try{p.Kill(true);}catch{}return null;}
   if(p.ExitCode!=0)return null;
   return stdout.Split(['\r','\n'],StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim();
  } catch {return null;}
 }

 internal static bool IsValidPython312X64(string pythonExecutable) {
  if(string.IsNullOrWhiteSpace(pythonExecutable)||!File.Exists(pythonExecutable))return false;
  try {
   var psi=new ProcessStartInfo(pythonExecutable) {
    UseShellExecute=false,CreateNoWindow=true,
    RedirectStandardOutput=true,RedirectStandardError=true
   };
   psi.ArgumentList.Add("-I");
   psi.ArgumentList.Add("-c");
   psi.ArgumentList.Add("import sys,struct,venv; sys.exit(0 if sys.version_info[:2]==(3,12) and struct.calcsize('P')==8 else 2)");
   using var p=Process.Start(psi);
   if(p==null)return false;
   if(!p.WaitForExit(4000)){try{p.Kill(true);}catch{}return false;}
   return p.ExitCode==0;
  } catch {return false;}
 }

 internal static async Task<string> EnsurePython312Async(IProgress<string> progress,CancellationToken cancel,Func<string,bool> confirmManualFallback=null) {
  string existing=FindPython312();
  if(existing!=null)return existing;

  progress?.Report($"Python {Python312Version} (x64) не найден — скачиваем официальный установщик (~26 МБ)…");
  string tempDir=Path.Combine(Path.GetTempPath(),"Orbinexis-Python312");
  Directory.CreateDirectory(tempDir);
  string installerPath=Path.Combine(tempDir,$"python-{Python312Version}-amd64.exe");
  string partPath=installerPath+"."+Guid.NewGuid().ToString("N")+".part";

  try {
   if(!File.Exists(installerPath)||new FileInfo(installerPath).Length<10*1024*1024) {
    using var http=new HttpClient(new SocketsHttpHandler{AllowAutoRedirect=true}){Timeout=TimeSpan.FromMinutes(10)};
    http.DefaultRequestHeaders.UserAgent.ParseAdd($"OrbinexisStudio/{StudioDistribution.CurrentVersion}");
    using var response=await http.GetAsync(Python312InstallerUrl,HttpCompletionOption.ResponseHeadersRead,cancel).ConfigureAwait(false);
    if(!response.IsSuccessStatusCode)
     throw new PythonSetupRequiredException(null,Python312DownloadPageUrl,$"Не удалось скачать установщик Python {Python312Version} (HTTP {(int)response.StatusCode}).");
    long? total=response.Content.Headers.ContentLength;
    await using var input=await response.Content.ReadAsStreamAsync(cancel).ConfigureAwait(false);
    await using(var output=new FileStream(partPath,FileMode.Create,FileAccess.Write,FileShare.None,81920,useAsync:true)) {
     var buf=new byte[81920];
     long received=0;
     int read;
     while((read=await input.ReadAsync(buf.AsMemory(0,buf.Length),cancel).ConfigureAwait(false))>0) {
      await output.WriteAsync(buf.AsMemory(0,read),cancel).ConfigureAwait(false);
      received+=read;
      if(total is >0)
       progress?.Report($"Скачивание Python {Python312Version}: {received*100/total.Value}% ({received/1048576.0:F1} / {total.Value/1048576.0:F1} МБ)");
      else
       progress?.Report($"Скачивание Python {Python312Version}: {received/1048576.0:F1} МБ");
     }
    }
    byte[] header=new byte[2];
    await using(var check=File.OpenRead(partPath)) {
     if(await check.ReadAsync(header,cancel).ConfigureAwait(false)<2||header[0]!=(byte)'M'||header[1]!=(byte)'Z')
      throw new PythonSetupRequiredException(null,Python312DownloadPageUrl,"Загруженный установщик Python 3.12 повреждён.");
    }
    File.Move(partPath,installerPath,true);
   }
  } catch(OperationCanceledException) {
   try{if(File.Exists(partPath))File.Delete(partPath);}catch{}
   throw;
  } catch(PythonSetupRequiredException) {
   try{if(File.Exists(partPath))File.Delete(partPath);}catch{}
   throw;
  } catch(Exception ex) {
   try{if(File.Exists(partPath))File.Delete(partPath);}catch{}
   throw new PythonSetupRequiredException(null,Python312DownloadPageUrl,"Не удалось скачать Python 3.12: "+ex.Message);
  }

  // Try automatic silent per-user install (no admin required)
  string targetDir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","Python","Python312");
  progress?.Report($"Автоматическая установка Python {Python312Version} (x64)…");
  int exitCode=await RunInstallerAsync(installerPath,
   ["/quiet","InstallAllUsers=0","PrependPath=0","Include_launcher=1","Include_test=0","Include_doc=0","Include_tcltk=0","SimpleInstall=1",$"TargetDir={targetDir}"],
   useShellExecute:false,cancel).ConfigureAwait(false);

  string installed=FindPython312(bypassCache:true);
  if(installed!=null) {
   try{File.Delete(installerPath);}catch{}
   return installed;
  }

  // Semi-automatic fallback: let the user complete the official Python 3.12 wizard
  if(confirmManualFallback!=null&&confirmManualFallback(installerPath)) {
   progress?.Report($"Запуск интерактивного установщика Python {Python312Version}… Завершите установку в открывшемся окне.");
   await RunInstallerAsync(installerPath,
    ["InstallAllUsers=0","Include_launcher=1",$"TargetDir={targetDir}"],
    useShellExecute:true,cancel).ConfigureAwait(false);
   installed=FindPython312(bypassCache:true);
   if(installed!=null) {
    try{File.Delete(installerPath);}catch{}
    return installed;
   }
  }

  throw new PythonSetupRequiredException(installerPath,Python312DownloadPageUrl,
   $"Не удалось автоматически установить Python {Python312Version} (код {exitCode}). Установите Python 3.12 (x64) вручную и повторите загрузку.");
 }

 static async Task<int> RunInstallerAsync(string installerPath,string[] args,bool useShellExecute,CancellationToken cancel) {
  var psi=new ProcessStartInfo(installerPath) {
   UseShellExecute=useShellExecute,
   CreateNoWindow=!useShellExecute
  };
  foreach(string a in args)psi.ArgumentList.Add(a);
  using var proc=Process.Start(psi)??throw new IOException("Не удалось запустить установщик Python 3.12.");
  using var reg=cancel.Register(()=>{try{if(!proc.HasExited)proc.Kill(true);}catch{}});
  await proc.WaitForExitAsync(cancel).ConfigureAwait(false);
  return proc.ExitCode;
 }

 internal static string FindOllama() {
  string localApp=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
  string progFiles=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
  foreach(string path in new[] {
   Path.Combine(localApp,"Programs","Ollama","ollama.exe"),
   Path.Combine(progFiles,"Ollama","ollama.exe")
  }) {
   if(File.Exists(path))return path;
  }
  string pathEnv=Environment.GetEnvironmentVariable("PATH")??"";
  foreach(string dir in pathEnv.Split(Path.PathSeparator,StringSplitOptions.RemoveEmptyEntries)) {
   string candidate=Path.Combine(dir.Trim().Trim('"'),"ollama.exe");
   if(File.Exists(candidate))return candidate;
  }
  return null;
 }

 internal static async Task EnsureOllamaRunningAsync(HttpClient ollamaClient,IProgress<string> progress,CancellationToken cancel) {
  if(await IsOllamaAliveAsync(ollamaClient,cancel).ConfigureAwait(false))return;
  string exe=FindOllama();
  if(exe==null)
   throw new IOException("Ollama не установлена. Установите Ollama для Windows и повторите загрузку.");
  progress?.Report("Запуск службы Ollama…");
  try {
   Process.Start(new ProcessStartInfo(exe,"serve"){UseShellExecute=false,CreateNoWindow=true});
  } catch(Exception ex) {
   throw new IOException("Не удалось запустить Ollama: "+ex.Message);
  }
  for(int i=0;i<20;i++) {
   await Task.Delay(500,cancel).ConfigureAwait(false);
   if(await IsOllamaAliveAsync(ollamaClient,cancel).ConfigureAwait(false))return;
  }
  throw new IOException("Ollama запущена, но не отвечает на 127.0.0.1:11434.");
 }

 static async Task<bool> IsOllamaAliveAsync(HttpClient ollamaClient,CancellationToken cancel) {
  try {
   using var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancel);
   timeout.CancelAfter(TimeSpan.FromSeconds(2));
   using var resp=await ollamaClient.GetAsync("tags",timeout.Token).ConfigureAwait(false);
   return resp.IsSuccessStatusCode;
  } catch {return false;}
 }
}
