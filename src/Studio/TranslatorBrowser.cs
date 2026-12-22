using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Studio;

internal sealed record TranslatorBrowser(string Family,string Executable,string Name) {
 internal const string Windows="windows";
 internal const string Legacy="legacy";
 internal static bool SupportsBackground(string family)=>family is "firefox" or "edge" or "chrome" or "opera";
 internal static bool SupportsExtension(string family)=>family is "firefox" or "chrome" or "edge" or "opera";
 internal static string FamilyOf(string path)=>Path.GetFileName(path)?.ToLowerInvariant() switch {
  "firefox.exe"=>"firefox", "chrome.exe"=>"chrome", "msedge.exe"=>"edge", "opera.exe" or "launcher.exe"=>"opera", _=>null
 };
 internal static string WindowsName {
  get {
   string path=WindowsExecutable();
   return path==null?"Браузер не определён":Describe(path).Name;
  }
 }
 internal static TranslatorBrowser Resolve(string choice,bool background) {
  string path=choice switch {
   Windows=>WindowsExecutable(),
   null or Legacy when background=>FirefoxDesktopTranslator.FindExecutable()??
    Installed().FirstOrDefault(item=>SupportsBackground(item.Family))?.Executable,
   null or Legacy=>null,
   _=>choice
  };
  var browser=Describe(path);
  if(browser==null||!File.Exists(browser.Executable)||
     !(background?SupportsBackground(browser.Family):SupportsExtension(browser.Family)))return null;
  return browser;
 }
 internal static IEnumerable<TranslatorBrowser> Installed() {
  var paths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  void Add(string path){if(path!=null&&File.Exists(path))paths.Add(path);}
  Add(WindowsExecutable());
  foreach(var hive in new[]{Registry.CurrentUser,Registry.LocalMachine}) {
   foreach(string exe in new[]{"firefox.exe","chrome.exe","msedge.exe","opera.exe"}) {
    using var key=hive.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\"+exe);
    Add(ExecutableFromCommand(key?.GetValue(null) as string));
   }
   using var clients=hive.OpenSubKey(@"SOFTWARE\Clients\StartMenuInternet");
   if(clients==null)continue;
   foreach(string id in clients.GetSubKeyNames()) {
    using var entry=clients.OpenSubKey(id+@"\shell\open\command");
    Add(ExecutableFromCommand(entry?.GetValue(null) as string));
   }
  }
  foreach(var root in new[]{Environment.SpecialFolder.ProgramFiles,Environment.SpecialFolder.ProgramFilesX86,Environment.SpecialFolder.LocalApplicationData}) {
   string folder=Environment.GetFolderPath(root);
   if(string.IsNullOrEmpty(folder))continue;
   foreach(string relative in new[]{@"Mozilla Firefox\firefox.exe",@"Firefox Developer Edition\firefox.exe",@"Firefox Nightly\firefox.exe",
    @"Google\Chrome\Application\chrome.exe",@"Microsoft\Edge\Application\msedge.exe",@"Programs\Opera\opera.exe"})Add(Path.Combine(folder,relative));
  }
  return paths.Select(Describe).Where(browser=>browser?.Family!=null).OrderBy(browser=>browser.Name,StringComparer.CurrentCultureIgnoreCase);
 }
 static string WindowsExecutable() {
  using var choice=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\Shell\Associations\UrlAssociations\https\UserChoice");
  if(choice?.GetValue("ProgId") is not string id||id.Length==0)return null;
  using var handler=Registry.ClassesRoot.OpenSubKey(id+@"\shell\open\command");
  return ExecutableFromCommand(handler?.GetValue(null) as string);
 }
 static string ExecutableFromCommand(string command) {
  if(string.IsNullOrWhiteSpace(command))return null;
  command=Environment.ExpandEnvironmentVariables(command.Trim());
  int end;
  if(command.StartsWith('"'))end=command.IndexOf('"',1);
  else {
   int suffix=command.IndexOf(".exe",StringComparison.OrdinalIgnoreCase);
   end=suffix<0?-1:suffix+4;
  }
  return end<1?null:command[..end].Trim('"');
 }
 static TranslatorBrowser Describe(string path) {
  if(string.IsNullOrWhiteSpace(path))return null;
  string family=FamilyOf(path);
  var info=File.Exists(path)?FileVersionInfo.GetVersionInfo(path):null;
  string channel=family=="firefox"&&path.Contains("Developer Edition",StringComparison.OrdinalIgnoreCase)?"Firefox Developer Edition":
   family=="firefox"&&path.Contains("Nightly",StringComparison.OrdinalIgnoreCase)?"Firefox Nightly":info?.ProductName??Path.GetFileName(path);
  return new(family,path,string.IsNullOrWhiteSpace(info?.ProductVersion)?channel:channel+" "+info.ProductVersion);
 }
 internal static string NativeHostBrowser() {
  using var host=Process.GetCurrentProcess();
  int pid=host.Id;
  var started=host.StartTime;
  for(int hop=0;hop<5;hop++) {
   try {
    using var process=Process.GetProcessById(pid);
    if(process.StartTime>started)return null;
    string path=process.MainModule?.FileName;
    if(SupportsExtension(FamilyOf(path)))return path;
    if(NtQueryInformationProcess(process.Handle,0,out var info,Marshal.SizeOf<ProcessIdentity>(),out _)!=0)return null;
    long parent=info.Parent.ToInt64();
    if(parent<=0||parent==pid||parent>int.MaxValue)return null;
    started=process.StartTime;
    pid=(int)parent;
   }catch(Exception error)when(TranslatorInput.IsExpected(error)){return null;}
  }
  return null;
 }
 [StructLayout(LayoutKind.Sequential)]
 struct ProcessIdentity {
  public IntPtr ExitStatus,Peb,Affinity,Priority,Pid,Parent;
 }
 [DllImport("ntdll.dll")]
 static extern int NtQueryInformationProcess(IntPtr process,int kind,out ProcessIdentity information,int length,out int written);
}
