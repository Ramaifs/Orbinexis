using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace OrbinexisSetup;

internal static class Program {
 public const string AppVersion="3.3.9";
 public const string DefaultRepoUrl="https://github.com/Ramaifs/Orbinexis";
 const string UninstallRegKey=@"Software\Microsoft\Windows\CurrentVersion\Uninstall\OrbinexisStudio";
 const string AppPathsRegKey=@"Software\Microsoft\Windows\CurrentVersion\App Paths\Orbinexis.exe";
 const string RunRegKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
 const string RunRegValue="Orbinexis Studio";

 [DllImport("shell32.dll")]
 static extern void SHChangeNotify(int wEventId,uint uFlags,IntPtr dwItem1,IntPtr dwItem2);

 [STAThread]
 public static int Main(string[] args) {
  if(args.Contains("--silent",StringComparer.OrdinalIgnoreCase)) {
   return RunSilent(args);
  }
  var app=new Application();
  var win=new InstallerWindow(args);
  app.Run(win);
  return win.ExitCode;
 }

 static int RunSilent(string[] args) {
  try {
   string dir=ReadOpt(args,"--dir")??DetectExistingInstallDirectory()??DefaultInstallDirectory();
   string edition=ReadOpt(args,"--edition");
   bool upgrade=args.Contains("--upgrade",StringComparer.OrdinalIgnoreCase);
   bool relaunch=args.Contains("--relaunch",StringComparer.OrdinalIgnoreCase);
   bool noShortcuts=args.Contains("--no-shortcuts",StringComparer.OrdinalIgnoreCase);
   WaitForPid(ReadOpt(args,"--wait-pid"));
   var options=new InstallOptions(
    TargetDirectory:Path.GetFullPath(dir),
    CleanEdition:string.Equals(edition,"clean",StringComparison.OrdinalIgnoreCase),
    PreserveEditionOnUpgrade:upgrade&&string.IsNullOrEmpty(edition),
    DesktopShortcut:!noShortcuts&&!upgrade,
    StartMenuShortcut:!noShortcuts);
   PerformInstall(options,null);
   if(relaunch)LaunchStudio(options.TargetDirectory);
   return 0;
  } catch(Exception ex) {
   try {
    File.WriteAllText(Path.Combine(Path.GetTempPath(),"OrbinexisSetup-error.log"),ex.ToString(),Encoding.UTF8);
   } catch {}
   Console.Error.WriteLine(ex.Message);
   return 1;
  }
 }

 internal static void WaitForPid(string rawPid) {
  if(int.TryParse(rawPid,out int waitPid)&&waitPid>0) {
   try {
    using var proc=Process.GetProcessById(waitPid);
    if(!proc.WaitForExit(15000))throw new IOException("Studio ещё открыта. Установка отменена.");
   } catch(ArgumentException){}
  }
 }

 internal static void LaunchStudio(string targetDirectory,string project=null) {
  string exe=Path.Combine(targetDirectory,"Studio.exe");
  if(!File.Exists(exe))return;
  var start=new ProcessStartInfo(exe){UseShellExecute=false,WorkingDirectory=targetDirectory};
  if(project!=null&&Path.GetFullPath(project).StartsWith(Path.GetFullPath(Path.Combine(targetDirectory,"Projects"))+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)) {
   start.ArgumentList.Add("--after-update");
   start.ArgumentList.Add(project);
  }
  Process.Start(start);
 }

 internal static string ReadOpt(string[] args,string flag) {
  for(int i=0;i<args.Length-1;i++)
   if(string.Equals(args[i],flag,StringComparison.OrdinalIgnoreCase))return args[i+1];
  return null;
 }

 internal static string DetectExistingInstallDirectory() {
  try {
   using var key=Registry.CurrentUser.OpenSubKey(UninstallRegKey);
   if(key?.GetValue("InstallLocation") is string dir&&Directory.Exists(dir)&&File.Exists(Path.Combine(dir,"Studio.exe")))
    return dir;
  } catch {}
  return null;
 }

 internal static bool IsExistingInstall(string directory) {
  if(string.IsNullOrWhiteSpace(directory))return false;
  try {
   return File.Exists(Path.Combine(directory,"orbinexis-install.json"))||File.Exists(Path.Combine(directory,"Studio.exe"));
  } catch {return false;}
 }

 internal static string DefaultInstallDirectory()=>
  Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","Orbinexis Studio");

 internal sealed record InstallOptions(
  string TargetDirectory,
  bool CleanEdition,
  bool PreserveEditionOnUpgrade,
  bool DesktopShortcut,
  bool StartMenuShortcut);

 internal static void PerformInstall(InstallOptions options,IProgress<(int Percent,string Message)> progress) {
  string target=Path.TrimEndingDirectorySeparator(Path.GetFullPath(options.TargetDirectory));
  if(string.IsNullOrWhiteSpace(target)||target.Length<4)
   throw new InvalidDataException("Укажите корректную папку установки.");

  string previousDir=FindPreviousInstallDirectory(target);
  using var payloadStream=Assembly.GetExecutingAssembly().GetManifestResourceStream("OrbinexisSetup.Payload.zip")
   ??throw new InvalidOperationException("Встроенный архив установки не найден в исполняемом файле.");

  // Preserve previous manifest metadata on upgrade (same folder or relocated install)
  string manifestPath=File.Exists(Path.Combine(target,"orbinexis-install.json"))
   ?Path.Combine(target,"orbinexis-install.json")
   :(previousDir!=null?Path.Combine(previousDir,"orbinexis-install.json"):Path.Combine(target,"orbinexis-install.json"));
  string repoUrl=DefaultRepoUrl;
  string feedUrl="";
  string presetMode=options.CleanEdition?"clean":"standard";
  if(File.Exists(manifestPath)) {
   try {
    if(JsonNode.Parse(File.ReadAllText(manifestPath)) is JsonObject prev) {
     if(prev["repoUrl"]?.ToString() is {Length:>0} prevRepo)repoUrl=prevRepo;
     if(prev["feedUrl"]?.ToString() is {Length:>0} prevFeed)feedUrl=prevFeed;
     if(options.PreserveEditionOnUpgrade&&prev["presetMode"]?.ToString() is {Length:>0} prevPreset)
      presetMode=prevPreset;
    }
   } catch {}
  }

  using var transaction=new InstallTransaction(target);
  using var archive=new ZipArchive(payloadStream,ZipArchiveMode.Read,leaveOpen:false);
  transaction.Prepare(archive,progress);
  string stage=transaction.Stage;
  progress?.Report((73,"Проверка профилей и конфигурации…"));
  string projectsDir=Path.Combine(target,"Projects");
  bool hasUserProjects=Directory.Exists(projectsDir)&&Directory.GetDirectories(projectsDir)
   .Any(d=>!string.Equals(System.IO.Path.GetFileName(d),"ModuleTranslator",StringComparison.OrdinalIgnoreCase)&&
           File.Exists(System.IO.Path.Combine(d,"studio.json")));

  if(string.Equals(presetMode,"standard",StringComparison.OrdinalIgnoreCase)&&!hasUserProjects&&!Directory.Exists(Path.Combine(projectsDir,"Starter"))&&!IsExistingInstall(target)) {
   string starterTemplate=Path.Combine(stage,"examples","StarterSettings.json");
   if(File.Exists(starterTemplate)) {
    string starterDir=Path.Combine(stage,"Projects","Starter");
    Directory.CreateDirectory(starterDir);
    string rawSettings=File.ReadAllText(starterTemplate,Encoding.UTF8);
    File.WriteAllText(Path.Combine(starterDir,"original.json"),rawSettings,new UTF8Encoding(false));
    var parsedSettings=JsonNode.Parse(rawSettings)!.AsObject();
    var envelope=new JsonObject{["schemaVersion"]=1,["settings"]=parsedSettings};
    File.WriteAllText(Path.Combine(starterDir,"studio.json"),
     envelope.ToJsonString(new JsonSerializerOptions{WriteIndented=true}),new UTF8Encoding(false));
   }
  }

  progress?.Report((76,"Запись манифеста установки…"));
  var manifest=new JsonObject {
   ["mode"]="installed",
   ["presetMode"]=presetMode,
   ["version"]=AppVersion,
   ["repoUrl"]=repoUrl,
   ["feedUrl"]=feedUrl,
   ["installedAt"]=DateTimeOffset.Now.ToString("O")
  };
  File.WriteAllText(Path.Combine(stage,"orbinexis-install.json"),manifest.ToJsonString(new JsonSerializerOptions{WriteIndented=true}),new UTF8Encoding(false));

  WriteUninstaller(stage);
  Directory.CreateDirectory(target);
  Directory.CreateDirectory(Path.Combine(target,"Settings"));
  Directory.CreateDirectory(projectsDir);
  transaction.Commit(()=>{
   progress?.Report((80,"Закрытие Studio и ожидание выхода переводчика…"));
   StopProcessesInDirectory(target);
   if(previousDir!=null)StopProcessesInDirectory(previousDir);
   progress?.Report((87,"Замена проверенных файлов…"));
  });

  if(previousDir!=null) {
   progress?.Report((92,"Замена прежней установленной версии и перенос данных…"));
   ReplacePreviousInstall(previousDir,target,StopProcessesInDirectory);
  }
  WriteRegistry(target);

  progress?.Report((96,"Обновление ярлыков и поиска Windows…"));
  UpdateShortcuts(target,options.DesktopShortcut,options.StartMenuShortcut,previousDir);
  progress?.Report((100,"Orbinexis Studio готов к работе. Настройки и проекты сохранены."));
 }

 static void StopProcessesInDirectory(string targetDir) {
  string studio=Path.Combine(targetDir,"Studio.exe");
  string projects=Path.Combine(targetDir,"Projects")+Path.DirectorySeparatorChar;
  IEnumerable<Process> Owned(string name) {
   foreach(var proc in Process.GetProcessesByName(name)) {
    using(proc) {
     string path;
     try {path=proc.MainModule?.FileName;}
     catch(Exception e)when(e is InvalidOperationException or System.ComponentModel.Win32Exception){continue;}
     if(path==null)continue;
     if(name=="Studio") {
      if(path.Equals(studio,StringComparison.OrdinalIgnoreCase))yield return proc;
     } else if(path.StartsWith(projects,StringComparison.OrdinalIgnoreCase)&&
       Path.GetRelativePath(projects,path).Split(Path.DirectorySeparatorChar) is [_, "runtime",var id,"PieMenu.exe"]&&
       Guid.TryParseExact(id,"N",out _))yield return proc;
    }
   }
  }
  // An editor can veto WM_CLOSE. Do not stop its menu until the editor has really closed.
  foreach(var editor in Owned("Studio")) {
   if(editor.MainWindowHandle==IntPtr.Zero)continue;
   if(!editor.CloseMainWindow()||!editor.WaitForExit(30000))
    throw new IOException("Studio не закрыта. Сохраните изменения и повторите обновление.");
  }
  foreach(var menu in Owned("PieMenu")) {
   if(!menu.HasExited)menu.Kill();
   if(!menu.WaitForExit(5000))throw new IOException("Runtime ещё работает.");
  }
  foreach(var module in Owned("Studio"))
   if(!module.WaitForExit(10000))throw new IOException("Studio или переводчик ещё работают. Повторите после их закрытия.");
 }

 static void WriteUninstaller(string targetDir) {
  string uninstallCmd=Path.Combine(targetDir,"Uninstall-Orbinexis.cmd");
  string script="@echo off\r\n"+
   "chcp 65001 >nul\r\n"+
   "echo Удаление Orbinexis Studio (папки Projects и Settings будут удалены вместе с программой)...\r\n"+
   "reg delete \"HKCU\\"+RunRegKey+"\" /v \""+RunRegValue+"\" /f >nul 2>nul\r\n"+
   "reg delete \"HKCU\\"+UninstallRegKey+"\" /f >nul 2>nul\r\n"+
   "reg delete \"HKCU\\"+AppPathsRegKey+"\" /f >nul 2>nul\r\n"+
   "del /f /q \"%USERPROFILE%\\Desktop\\Orbinexis Studio.lnk\" >nul 2>nul\r\n"+
   "rmdir /s /q \"%APPDATA%\\Microsoft\\Windows\\Start Menu\\Programs\\Orbinexis Studio\" >nul 2>nul\r\n"+
   "start \"\" /b cmd /c \"ping 127.0.0.1 -n 2 >nul & rmdir /s /q \"\"%~dp0\"\"\"\r\n";
  File.WriteAllText(uninstallCmd,script,new UTF8Encoding(false));
 }
 static void WriteRegistry(string targetDir) {
  string uninstallCmd=Path.Combine(targetDir,"Uninstall-Orbinexis.cmd");
  string studioExe=Path.Combine(targetDir,"Studio.exe");

  try {
   using var uninstallRoot=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall",true);
   if(uninstallRoot!=null) {
    foreach(string sub in uninstallRoot.GetSubKeyNames()) {
     if(string.Equals(sub,"OrbinexisStudio",StringComparison.OrdinalIgnoreCase))continue;
     try {
      using var legacy=uninstallRoot.OpenSubKey(sub,false);
      string pub=legacy?.GetValue("Publisher")?.ToString();
      string name=legacy?.GetValue("DisplayName")?.ToString();
      if(string.Equals(pub,"Orbinexis",StringComparison.OrdinalIgnoreCase)&&
         name!=null&&name.StartsWith("Orbinexis",StringComparison.OrdinalIgnoreCase)) {
       uninstallRoot.DeleteSubKeyTree(sub,false);
      }
     } catch {}
    }
   }
   using var key=Registry.CurrentUser.CreateSubKey(UninstallRegKey,true);
   if(key!=null) {
    key.SetValue("DisplayName","Orbinexis Studio");
    key.SetValue("DisplayVersion",AppVersion);
    key.SetValue("Publisher","Orbinexis");
    key.SetValue("InstallLocation",targetDir);
    key.SetValue("DisplayIcon",studioExe);
    key.SetValue("UninstallString",$"\"{uninstallCmd}\"");
    key.SetValue("NoModify",1,RegistryValueKind.DWord);
    key.SetValue("NoRepair",1,RegistryValueKind.DWord);
   }
  } catch {}
  try {
   using var appPath=Registry.CurrentUser.CreateSubKey(AppPathsRegKey,true);
   if(appPath!=null) {
    appPath.SetValue("",studioExe);
    appPath.SetValue("Path",targetDir);
   }
  } catch {}
 }

 internal static string FindPreviousInstallDirectory(string newTarget) {
  string candidate=DetectExistingInstallDirectory();
  if(string.IsNullOrWhiteSpace(candidate))return null;
  return IsReplaceablePreviousInstall(candidate,newTarget)?Path.TrimEndingDirectorySeparator(Path.GetFullPath(candidate)):null;
 }

 internal static bool IsReplaceablePreviousInstall(string candidateDir,string newTargetDir) {
  if(string.IsNullOrWhiteSpace(candidateDir)||string.IsNullOrWhiteSpace(newTargetDir))return false;
  string oldFull=Path.TrimEndingDirectorySeparator(Path.GetFullPath(candidateDir));
  string newFull=Path.TrimEndingDirectorySeparator(Path.GetFullPath(newTargetDir));
  if(oldFull.Equals(newFull,StringComparison.OrdinalIgnoreCase))return false;
  if(oldFull.StartsWith(newFull+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||
     newFull.StartsWith(oldFull+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))return false;
  if(!Directory.Exists(oldFull)||(File.GetAttributes(oldFull)&FileAttributes.ReparsePoint)!=0)return false;
  if(!File.Exists(Path.Combine(oldFull,"Studio.exe")))return false;
  string manifest=Path.Combine(oldFull,"orbinexis-install.json");
  if(!File.Exists(manifest))return false;
  try {
   if(JsonNode.Parse(File.ReadAllText(manifest,Encoding.UTF8)) is JsonObject obj)
    return string.Equals(obj["mode"]?.ToString(),"installed",StringComparison.OrdinalIgnoreCase);
  } catch {}
  return false;
 }

 static bool FilesEqualSha256(string a,string b) {
  var fa=new FileInfo(a);
  var fb=new FileInfo(b);
  if(!fa.Exists||!fb.Exists||fa.Length!=fb.Length)return false;
  using var sa=File.OpenRead(a);
  using var sb=File.OpenRead(b);
  return SHA256.HashData(sa).AsSpan().SequenceEqual(SHA256.HashData(sb));
 }

 static bool MigrateUserSubtree(string oldSub,string newSub) {
  if(!Directory.Exists(oldSub))return true;
  if((File.GetAttributes(oldSub)&FileAttributes.ReparsePoint)!=0)return false;
  Directory.CreateDirectory(newSub);
  bool allMatched=true;
  foreach(string file in Directory.GetFiles(oldSub,"*",SearchOption.AllDirectories)) {
   if((File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0){allMatched=false;continue;}
   string rel=Path.GetRelativePath(oldSub,file);
   string dest=Path.Combine(newSub,rel);
   Directory.CreateDirectory(Path.GetDirectoryName(dest));
   if(!File.Exists(dest)) {
    File.Copy(file,dest,false);
    if(!FilesEqualSha256(file,dest)){allMatched=false;continue;}
   } else if(!FilesEqualSha256(file,dest)) {
    allMatched=false;
   }
  }
  if(allMatched) {
   try {Directory.Delete(oldSub,true);} catch {return false;}
  }
  return allMatched;
 }

 static readonly string[] LegacyProgramDirs=["runtime","assets","BrowserExtension","examples","docs"];
 static readonly string[] LegacyRootFiles=["Studio.exe","Uninstall-Orbinexis.cmd","orbinexis-install.json",InstallTransaction.FileManifestName,"LICENSE-AutoHotPie.md"];

 internal static void ReplacePreviousInstall(string oldDir,string newTarget,Action<string> stopProcesses,bool updateRunRegistry=true) {
  if(!IsReplaceablePreviousInstall(oldDir,newTarget))return;
  string oldFull=Path.TrimEndingDirectorySeparator(Path.GetFullPath(oldDir));
  string newFull=Path.TrimEndingDirectorySeparator(Path.GetFullPath(newTarget));
  try {stopProcesses?.Invoke(oldFull);} catch {}

  // Migrate Settings\ and Projects\ without overwriting newer files in newTarget.
  bool settingsMoved=MigrateUserSubtree(Path.Combine(oldFull,"Settings"),Path.Combine(newFull,"Settings"));
  bool projectsMoved=MigrateUserSubtree(Path.Combine(oldFull,"Projects"),Path.Combine(newFull,"Projects"));

  // Remove obsolete program files from oldDir.
  var manifestPath=Path.Combine(oldFull,InstallTransaction.FileManifestName);
  if(File.Exists(manifestPath)) {
   try {
    var tracked=JsonSerializer.Deserialize<string[]>(File.ReadAllText(manifestPath,Encoding.UTF8));
    if(tracked!=null) {
     foreach(string raw in tracked) {
      string rel=raw.Replace('/',Path.DirectorySeparatorChar);
      if(!InstallTransaction.IsSafeRelativePath(rel)||InstallTransaction.IsUserDataPath(rel))continue;
      string fp=Path.Combine(oldFull,rel);
      try {if(File.Exists(fp)&&(File.GetAttributes(fp)&FileAttributes.ReparsePoint)==0)File.Delete(fp);} catch {}
     }
    }
   } catch {}
  }
  foreach(string dirName in LegacyProgramDirs) {
   string dir=Path.Combine(oldFull,dirName);
   try {
    if(Directory.Exists(dir)&&(File.GetAttributes(dir)&FileAttributes.ReparsePoint)==0)
     Directory.Delete(dir,true);
   } catch {}
  }
  foreach(string name in LegacyRootFiles) {
   string fp=Path.Combine(oldFull,name);
   try {if(File.Exists(fp)&&(File.GetAttributes(fp)&FileAttributes.ReparsePoint)==0)File.Delete(fp);} catch {}
  }
  if(settingsMoved&&projectsMoved) {
   try {
    if(Directory.Exists(oldFull)&&!Directory.EnumerateFileSystemEntries(oldFull).Any())
     Directory.Delete(oldFull);
   } catch {}
  }

  if(updateRunRegistry) {
   try {
    using var runKey=Registry.CurrentUser.OpenSubKey(RunRegKey,true);
    if(runKey?.GetValue(RunRegValue) is string cmd&&cmd.Contains(oldFull,StringComparison.OrdinalIgnoreCase)) {
     string oldExe=Path.Combine(oldFull,"Studio.exe");
     string newExe=Path.Combine(newFull,"Studio.exe");
     string updated=cmd.Replace(oldExe,newExe,StringComparison.OrdinalIgnoreCase)
      .Replace(oldFull+@"\Projects\",newFull+@"\Projects\",StringComparison.OrdinalIgnoreCase);
     runKey.SetValue(RunRegValue,updated);
    }
   } catch {}
  }
 }

 internal static void UpdateShortcuts(string target,bool desktopShortcut,bool startMenuShortcut,string previousDir=null) {
  string studioExe=Path.Combine(target,"Studio.exe");
  if(startMenuShortcut) {
   string programsRoot=Environment.GetFolderPath(Environment.SpecialFolder.Programs);
   string programsDir=Path.Combine(programsRoot,"Orbinexis Studio");
   string canonicalLnk=Path.Combine(programsDir,"Orbinexis Studio.lnk");
   CleanupStaleShortcuts(programsRoot,canonicalLnk,previousDir);
   CleanupStaleShortcuts(programsDir,canonicalLnk,previousDir);
   CreateShortcut(canonicalLnk,studioExe,target,"Orbinexis Studio");
  }
  string desktop=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
  string desktopLnk=Path.Combine(desktop,"Orbinexis Studio.lnk");
  if(desktopShortcut) {
   CleanupStaleShortcuts(desktop,desktopLnk,previousDir);
   CreateShortcut(desktopLnk,studioExe,target,"Orbinexis Studio");
  } else if(previousDir!=null&&File.Exists(desktopLnk)) {
   string existingTarget=ReadShortcutTarget(desktopLnk);
   string prevPrefix=Path.TrimEndingDirectorySeparator(previousDir)+Path.DirectorySeparatorChar;
   if(existingTarget!=null&&(existingTarget.StartsWith(prevPrefix,StringComparison.OrdinalIgnoreCase)||existingTarget.Equals(previousDir,StringComparison.OrdinalIgnoreCase)))
    CreateShortcut(desktopLnk,studioExe,target,"Orbinexis Studio");
  }
  try {SHChangeNotify(0x08000000,0,IntPtr.Zero,IntPtr.Zero);} catch {}
 }

 static string ReadShortcutTarget(string lnkPath) {
  try {
   var shellType=Type.GetTypeFromProgID("WScript.Shell");
   if(shellType==null)return null;
   dynamic shell=Activator.CreateInstance(shellType);
   dynamic sc=shell.CreateShortcut(lnkPath);
   return sc.TargetPath as string;
  } catch {return null;}
 }

 internal static void CleanupStaleShortcuts(string folder,string canonicalLnk,string previousDir) {
  if(string.IsNullOrWhiteSpace(folder)||!Directory.Exists(folder))return;
  try {
   foreach(string lnk in Directory.GetFiles(folder,"Orbinexis*.lnk",SearchOption.TopDirectoryOnly)) {
    if(lnk.Equals(canonicalLnk,StringComparison.OrdinalIgnoreCase))continue;
    string tgt=ReadShortcutTarget(lnk);
    if(string.IsNullOrWhiteSpace(tgt))continue;
    bool isOrbinexisExe=Path.GetFileName(tgt).Equals("Studio.exe",StringComparison.OrdinalIgnoreCase);
    string prevPrefix=previousDir!=null?Path.TrimEndingDirectorySeparator(previousDir)+Path.DirectorySeparatorChar:null;
    bool fromPrevDir=prevPrefix!=null&&tgt.StartsWith(prevPrefix,StringComparison.OrdinalIgnoreCase);
    if(isOrbinexisExe||fromPrevDir) {
     try {File.Delete(lnk);} catch {}
    }
   }
  } catch {}
 }

 static void CreateShortcut(string shortcutPath,string targetExe,string workingDir,string description) {
  try {
   Directory.CreateDirectory(Path.GetDirectoryName(shortcutPath));
   var shellType=Type.GetTypeFromProgID("WScript.Shell");
   if(shellType==null)return;
   dynamic shell=Activator.CreateInstance(shellType);
   dynamic shortcut=shell.CreateShortcut(shortcutPath);
   shortcut.TargetPath=targetExe;
   shortcut.WorkingDirectory=workingDir;
   shortcut.Description=description;
   shortcut.IconLocation=targetExe+",0";
   shortcut.Save();
  } catch {}
 }
}

internal sealed class InstallerWindow : Window {
 static SolidColorBrush Hex(string c)=>(SolidColorBrush)new BrushConverter().ConvertFromString(c);
 public int ExitCode { get; private set; }

 readonly bool isUpdateMode;
 readonly bool autoStartUpdate;
 readonly string waitPidArg,returnProject;
 readonly TextBox pathBox;
 readonly Button browseBtn;
 readonly Button stdEditionBtn;
 readonly Button cleanEditionBtn;
 readonly Panel editionSection;
 readonly CheckBox desktopBox;
 readonly CheckBox startMenuBox;
 readonly CheckBox launchAfterBox;
 readonly Border progressTrack;
 readonly Border progressFill;
 readonly TextBlock statusLabel;
 readonly TextBlock percentLabel;
 readonly Button actionBtn;
 readonly TextBlock subtitleText;
 bool cleanEdition;
 bool running;
 bool finished;

 public InstallerWindow(string[] args) {
  Closing+=(_,e)=>{if(running)e.Cancel=true;};
  string dirArg=Program.ReadOpt(args,"--dir");
  string detectedDir=dirArg??Program.DetectExistingInstallDirectory()??Program.DefaultInstallDirectory();
  isUpdateMode=args.Contains("--upgrade",StringComparer.OrdinalIgnoreCase)||
   args.Contains("--update-ui",StringComparer.OrdinalIgnoreCase)||
   Program.IsExistingInstall(detectedDir);
  autoStartUpdate=args.Contains("--update-ui",StringComparer.OrdinalIgnoreCase);
  waitPidArg=Program.ReadOpt(args,"--wait-pid");
  returnProject=Program.ReadOpt(args,"--return-project");

  Title=isUpdateMode?"Обновление Orbinexis Studio":"Установка Orbinexis Studio";
  Width=600;
  Height=isUpdateMode?390:475;
  MinWidth=540;
  MinHeight=isUpdateMode?370:445;
  ResizeMode=ResizeMode.CanMinimize;
  WindowStartupLocation=WindowStartupLocation.CenterScreen;
  Background=Hex("#1A191B");
  Foreground=Hex("#F3F4F8");
  FontFamily=new FontFamily("Segoe UI Variable Text, Segoe UI");
  FontSize=13.5;
  try {
   Icon=BitmapFrame.Create(new Uri("pack://application:,,,/Assets/Orbinexis.ico"));
  } catch {}

  var root=new DockPanel{UseLayoutRounding=true,SnapsToDevicePixels=true};
  Content=root;

  // Signature Metrolist-style bottom status bar: status text + percent + slim progress bar on left, primary button on right.
  var bottomBar=new Border {
   Background=Hex("#141315"),
   BorderBrush=Hex("#2A2930"),
   BorderThickness=new Thickness(0,1,0,0),
   Padding=new Thickness(24,14,24,16)
  };
  DockPanel.SetDock(bottomBar,Dock.Bottom);
  var bottomDock=new DockPanel();
  bottomBar.Child=bottomDock;

  actionBtn=MakeButton(isUpdateMode?"Обновить":"Установить",primary:true);
  actionBtn.MinWidth=124;
  actionBtn.Height=38;
  actionBtn.Margin=new Thickness(20,0,0,0);
  actionBtn.VerticalAlignment=VerticalAlignment.Center;
  actionBtn.Click+=(_,_)=>OnActionClicked();
  DockPanel.SetDock(actionBtn,Dock.Right);
  bottomDock.Children.Add(actionBtn);

  var statusStack=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
  var statusTop=new DockPanel{Margin=new Thickness(0,0,0,8)};
  percentLabel=new TextBlock {
   Text="0%",
   FontSize=12.5,
   FontWeight=FontWeights.SemiBold,
   Foreground=Hex("#AF9BFF"),
   VerticalAlignment=VerticalAlignment.Center,
   Margin=new Thickness(10,0,0,0),
   Visibility=Visibility.Collapsed
  };
  DockPanel.SetDock(percentLabel,Dock.Right);
  statusTop.Children.Add(percentLabel);
  statusLabel=new TextBlock {
   Text=isUpdateMode?"Готово к обновлению Orbinexis Studio.":"Готово к установке Orbinexis Studio.",
   Foreground=Hex("#E7E9F0"),
   FontSize=13,
   TextTrimming=TextTrimming.CharacterEllipsis,
   VerticalAlignment=VerticalAlignment.Center
  };
  statusTop.Children.Add(statusLabel);
  statusStack.Children.Add(statusTop);

  progressFill=new Border {
   Height=4,
   Width=0,
   HorizontalAlignment=HorizontalAlignment.Left,
   CornerRadius=new CornerRadius(2),
   Background=Hex("#AF9BFF")
  };
  progressTrack=new Border {
   Height=4,
   CornerRadius=new CornerRadius(2),
   Background=Hex("#32313A"),
   ClipToBounds=true,
   Child=progressFill
  };
  statusStack.Children.Add(progressTrack);
  bottomDock.Children.Add(statusStack);
  root.Children.Add(bottomBar);

  // Main body
  var body=new StackPanel{Margin=new Thickness(24,20,24,14)};
  root.Children.Add(body);

  body.Children.Add(new TextBlock {
   Text=$"Orbinexis Studio {Program.AppVersion}",
   FontSize=23,
   FontWeight=FontWeights.Bold,
   Foreground=Hex("#FFFFFF")
  });
  subtitleText=new TextBlock {
   Text=isUpdateMode
    ?"Установите обновление без изменения ваших настроек и проектов. Orbinexis перезапустится автоматически."
    :"Выберите папку установки. Настройки (Settings\\) и проекты (Projects\\) хранятся портативно.",
   Foreground=Hex("#B6B8C4"),
   FontSize=13,
   Margin=new Thickness(0,5,0,18),
   TextWrapping=TextWrapping.Wrap
  };
  body.Children.Add(subtitleText);

  // Install location row
  body.Children.Add(new TextBlock {
   Text="Папка установки",
   Foreground=isUpdateMode?Hex("#8E909C"):Hex("#D4D6E0"),
   FontSize=12.5,
   Margin=new Thickness(0,0,0,6)
  });
  var folderRow=new DockPanel{Margin=new Thickness(0,0,0,14)};
  browseBtn=MakeButton("Обзор…",primary:false);
  browseBtn.Margin=new Thickness(10,0,0,0);
  browseBtn.Padding=new Thickness(16,6,16,6);
  browseBtn.Height=36;
  browseBtn.IsEnabled=!isUpdateMode;
  DockPanel.SetDock(browseBtn,Dock.Right);
  folderRow.Children.Add(browseBtn);

  pathBox=new TextBox {
   Text=detectedDir,
   Height=36,
   VerticalContentAlignment=VerticalAlignment.Center,
   Background=Hex("#242327"),
   Foreground=isUpdateMode?Hex("#8E909C"):Hex("#F3F4F8"),
   BorderBrush=Hex("#35343D"),
   BorderThickness=new Thickness(1),
   Padding=new Thickness(10,0,10,0),
   CaretBrush=Hex("#AF9BFF"),
   IsEnabled=!isUpdateMode
  };
  AutomationProperties.SetName(pathBox,"Папка установки");
  folderRow.Children.Add(pathBox);
  browseBtn.Click+=(_,_)=>{
   var picker=new OpenFolderDialog{Title="Выберите папку для установки Orbinexis Studio"};
   if(picker.ShowDialog(this)==true) {
    string chosen=picker.FolderName;
    if(!chosen.EndsWith("Orbinexis Studio",StringComparison.OrdinalIgnoreCase))
     chosen=System.IO.Path.Combine(chosen,"Orbinexis Studio");
    pathBox.Text=chosen;
   }
  };
  body.Children.Add(folderRow);

  // Edition toggle (only shown on fresh install)
  var edGrid=new System.Windows.Controls.Primitives.UniformGrid{Columns=2,Margin=new Thickness(0,0,0,14)};
  stdEditionBtn=MakeEditionToggle("Стандартная · с примерами","Нейтральные стартовые меню",selected:true);
  cleanEditionBtn=MakeEditionToggle("Чистая · без профилей","Пустая папка Projects\\",selected:false);
  stdEditionBtn.Margin=new Thickness(0,0,6,0);
  cleanEditionBtn.Margin=new Thickness(6,0,0,0);
  stdEditionBtn.Click+=(_,_)=>SetEdition(false);
  cleanEditionBtn.Click+=(_,_)=>SetEdition(true);
  edGrid.Children.Add(stdEditionBtn);
  edGrid.Children.Add(cleanEditionBtn);
  editionSection=new StackPanel{Visibility=isUpdateMode?Visibility.Collapsed:Visibility.Visible};
  editionSection.Children.Add(new TextBlock{Text="Комплектация профилей",Foreground=Hex("#D4D6E0"),FontSize=12.5,Margin=new Thickness(0,0,0,6)});
  editionSection.Children.Add(edGrid);
  body.Children.Add(editionSection);

  // Checkboxes
  desktopBox=MakeCheck("Создать ярлык на рабочем столе",isChecked:!isUpdateMode,enabled:!isUpdateMode);
  startMenuBox=MakeCheck(isUpdateMode?"Обновить ярлык в меню «Пуск» (Поиск Windows)":"Добавить ярлык в меню «Пуск» (Поиск Windows)",isChecked:true,enabled:true);
  launchAfterBox=MakeCheck("Запустить Orbinexis Studio после завершения",isChecked:true,enabled:true);
  body.Children.Add(desktopBox);
  body.Children.Add(startMenuBox);
  body.Children.Add(launchAfterBox);

  if(autoStartUpdate) {
   Loaded+=(_,_)=>Dispatcher.BeginInvoke(new Action(StartInstall));
  }
 }

 void SetEdition(bool clean) {
  cleanEdition=clean;
  StyleEdition(stdEditionBtn,!clean);
  StyleEdition(cleanEditionBtn,clean);
 }

 static void StyleEdition(Button btn,bool active) {
  btn.Background=active?Hex("#28253A"):Hex("#222126");
  btn.BorderBrush=active?Hex("#AF9BFF"):Hex("#35343D");
 }

 static Button MakeEditionToggle(string title,string desc,bool selected) {
  var sp=new StackPanel();
  sp.Children.Add(new TextBlock{Text=title,FontWeight=FontWeights.SemiBold,FontSize=12.5,Foreground=Hex("#F3F4F8")});
  sp.Children.Add(new TextBlock{Text=desc,FontSize=11.5,Foreground=Hex("#9FA2B0"),Margin=new Thickness(0,2,0,0)});
  var btn=new Button {
   Content=sp,
   Padding=new Thickness(10,8,10,8),
   HorizontalContentAlignment=HorizontalAlignment.Left,
   BorderThickness=new Thickness(1),
   Cursor=System.Windows.Input.Cursors.Hand
  };
  StyleEdition(btn,selected);
  return btn;
 }

 static CheckBox MakeCheck(string text,bool isChecked,bool enabled) {
  var cb=new CheckBox {
   Content=new TextBlock{Text=text,Foreground=enabled?Hex("#E7E9F0"):Hex("#7E808C"),FontSize=13,VerticalAlignment=VerticalAlignment.Center},
   IsChecked=isChecked,
   IsEnabled=enabled,
   Margin=new Thickness(0,5,0,5),
   Cursor=enabled?System.Windows.Input.Cursors.Hand:System.Windows.Input.Cursors.Arrow
  };
  var tpl=new ControlTemplate(typeof(CheckBox));
  var row=new FrameworkElementFactory(typeof(StackPanel));
  row.SetValue(StackPanel.OrientationProperty,Orientation.Horizontal);
  var box=new FrameworkElementFactory(typeof(Border));
  box.Name="Box";
  box.SetValue(Border.WidthProperty,18.0);
  box.SetValue(Border.HeightProperty,18.0);
  box.SetValue(Border.CornerRadiusProperty,new CornerRadius(4));
  box.SetValue(Border.BorderThicknessProperty,new Thickness(1.2));
  box.SetValue(Border.BackgroundProperty,Hex(enabled?"#222126":"#1E1D21"));
  box.SetValue(Border.BorderBrushProperty,Hex(enabled?"#4C4B56":"#36353D"));
  box.SetValue(Border.MarginProperty,new Thickness(0,0,10,0));
  box.SetValue(Border.VerticalAlignmentProperty,VerticalAlignment.Center);
  var mark=new FrameworkElementFactory(typeof(System.Windows.Shapes.Path));
  mark.Name="Mark";
  mark.SetValue(System.Windows.Shapes.Path.DataProperty,Geometry.Parse("M 3.5,9.2 L 7.2,12.8 L 14.2,5.0"));
  mark.SetValue(System.Windows.Shapes.Path.StrokeProperty,Hex(enabled?"#FFFFFF":"#8A8C98"));
  mark.SetValue(System.Windows.Shapes.Path.StrokeThicknessProperty,2.0);
  mark.SetValue(System.Windows.Shapes.Path.StrokeStartLineCapProperty,PenLineCap.Round);
  mark.SetValue(System.Windows.Shapes.Path.StrokeEndLineCapProperty,PenLineCap.Round);
  mark.SetValue(System.Windows.Shapes.Path.StrokeLineJoinProperty,PenLineJoin.Round);
  mark.SetValue(UIElement.VisibilityProperty,Visibility.Collapsed);
  box.AppendChild(mark);
  row.AppendChild(box);
  var presenter=new FrameworkElementFactory(typeof(ContentPresenter));
  presenter.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
  row.AppendChild(presenter);
  tpl.VisualTree=row;
  var checkedTrigger=new Trigger{Property=System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty,Value=true};
  checkedTrigger.Setters.Add(new Setter(UIElement.VisibilityProperty,Visibility.Visible,"Mark"));
  checkedTrigger.Setters.Add(new Setter(Border.BackgroundProperty,Hex(enabled?"#6E5FE0":"#383742"),"Box"));
  checkedTrigger.Setters.Add(new Setter(Border.BorderBrushProperty,Hex(enabled?"#9D8CFF":"#4D4C59"),"Box"));
  tpl.Triggers.Add(checkedTrigger);
  cb.Template=tpl;
  return cb;
 }

 static Button MakeButton(string caption,bool primary) {
  var btn=new Button {
   Content=caption,
   Padding=new Thickness(18,6,18,6),
   FontWeight=FontWeights.SemiBold,
   FontSize=13,
   Background=primary?Hex("#6E5FE0"):Hex("#2A2930"),
   Foreground=Hex("#FFFFFF"),
   BorderBrush=primary?Hex("#9D8CFF"):Hex("#3F3E48"),
   BorderThickness=new Thickness(1),
   Cursor=System.Windows.Input.Cursors.Hand
  };
  var tpl=new ControlTemplate(typeof(Button));
  var bd=new FrameworkElementFactory(typeof(Border));
  bd.Name="Bd";
  bd.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Control.BackgroundProperty));
  bd.SetValue(Border.BorderBrushProperty,new TemplateBindingExtension(Control.BorderBrushProperty));
  bd.SetValue(Border.BorderThicknessProperty,new TemplateBindingExtension(Control.BorderThicknessProperty));
  bd.SetValue(Border.CornerRadiusProperty,new CornerRadius(4));
  bd.SetValue(Border.PaddingProperty,new TemplateBindingExtension(Control.PaddingProperty));
  var cp=new FrameworkElementFactory(typeof(ContentPresenter));
  cp.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Center);
  cp.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
  bd.AppendChild(cp);
  tpl.VisualTree=bd;
  var hover=new Trigger{Property=UIElement.IsMouseOverProperty,Value=true};
  hover.Setters.Add(new Setter(Border.BackgroundProperty,primary?Hex("#7E6FEE"):Hex("#363540"),"Bd"));
  tpl.Triggers.Add(hover);
  var disabled=new Trigger{Property=UIElement.IsEnabledProperty,Value=false};
  disabled.Setters.Add(new Setter(Border.BackgroundProperty,Hex("#222126"),"Bd"));
  disabled.Setters.Add(new Setter(Border.BorderBrushProperty,Hex("#33323B"),"Bd"));
  disabled.Setters.Add(new Setter(Control.ForegroundProperty,Hex("#6F717D")));
  tpl.Triggers.Add(disabled);
  btn.Template=tpl;
  return btn;
 }

 void UpdateProgressVisual(int percent,string message) {
  int clamped=Math.Clamp(percent,0,100);
  statusLabel.Text=message;
  percentLabel.Text=$"{clamped}%";
  percentLabel.Visibility=Visibility.Visible;
  double trackW=progressTrack.ActualWidth>0?progressTrack.ActualWidth:360;
  progressFill.Width=trackW*(clamped/100.0);
  if(clamped>=100) {
   progressFill.Background=Hex("#51C796");
   percentLabel.Foreground=Hex("#51C796");
  }
 }

 void OnActionClicked() {
  if(running)return;
  if(finished) {
   if(launchAfterBox.IsChecked==true&&!autoStartUpdate)Program.LaunchStudio(pathBox.Text.Trim());
   Close();
   return;
  }
  StartInstall();
 }

 async void StartInstall() {
  if(running||finished)return;
  running=true;
  string targetDir=pathBox.Text.Trim();
  var opts=new Program.InstallOptions(
   TargetDirectory:targetDir,
   CleanEdition:cleanEdition,
   PreserveEditionOnUpgrade:isUpdateMode,
   DesktopShortcut:desktopBox.IsChecked==true,
   StartMenuShortcut:startMenuBox.IsChecked==true);

  actionBtn.IsEnabled=false;
  actionBtn.Content=isUpdateMode?"Обновление…":"Установка…";
  pathBox.IsEnabled=browseBtn.IsEnabled=stdEditionBtn.IsEnabled=cleanEditionBtn.IsEnabled=false;
  desktopBox.IsEnabled=startMenuBox.IsEnabled=false;
  UpdateProgressVisual(2,isUpdateMode?"Подготовка к обновлению…":"Подготовка к установке…");

  var progress=new Progress<(int Percent,string Message)>(p=>UpdateProgressVisual(p.Percent,p.Message));

  try {
   await Task.Run(()=>{
    Program.WaitForPid(waitPidArg);
    Program.PerformInstall(opts,progress);
   });
   finished=true;
   running=false;
   UpdateProgressVisual(100,isUpdateMode?"Orbinexis Studio обновлён и готов к работе.":"Orbinexis Studio установлен и готов к работе.");
   actionBtn.Content="Закрыть";
   actionBtn.Background=Hex("#383640");
   actionBtn.BorderBrush=Hex("#4D4B58");
   actionBtn.IsEnabled=true;
   if(autoStartUpdate&&launchAfterBox.IsChecked==true) {
    Program.LaunchStudio(targetDir,returnProject);
   }
  } catch(Exception ex) {
   running=false;
   ExitCode=1;
   statusLabel.Foreground=Hex("#FF7D8C");
   progressFill.Background=Hex("#FF7D8C");
   statusLabel.Text="Ошибка: "+ex.Message;
   actionBtn.Content=isUpdateMode?"Повторить":"Повторить";
   actionBtn.IsEnabled=true;
   if(!isUpdateMode)pathBox.IsEnabled=browseBtn.IsEnabled=stdEditionBtn.IsEnabled=cleanEditionBtn.IsEnabled=desktopBox.IsEnabled=startMenuBox.IsEnabled=true;
  }
 }
}
