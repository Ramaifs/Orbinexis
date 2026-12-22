using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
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
 public const string AppVersion="3.1.0";
 public const string DefaultRepoUrl="https://github.com/Ramaifs/Orbinexis";
 const string UninstallRegKey=@"Software\Microsoft\Windows\CurrentVersion\Uninstall\OrbinexisStudio";

 [STAThread]
 public static int Main(string[] args) {
  if(args.Contains("--silent",StringComparer.OrdinalIgnoreCase)) {
   return RunSilent(args);
  }
  var app=new Application();
  var win=new InstallerWindow();
  app.Run(win);
  return win.ExitCode;
 }

 static int RunSilent(string[] args) {
  try {
   string dir=ReadOpt(args,"--dir")??DefaultInstallDirectory();
   string edition=ReadOpt(args,"--edition");
   bool upgrade=args.Contains("--upgrade",StringComparer.OrdinalIgnoreCase);
   bool relaunch=args.Contains("--relaunch",StringComparer.OrdinalIgnoreCase);
   bool shortcuts=!args.Contains("--no-shortcuts",StringComparer.OrdinalIgnoreCase)&&!upgrade;
   if(int.TryParse(ReadOpt(args,"--wait-pid"),out int waitPid)&&waitPid>0) {
    try {
     using var proc=Process.GetProcessById(waitPid);
     proc.WaitForExit(15000);
    } catch {}
   }
   var options=new InstallOptions(
    TargetDirectory:Path.GetFullPath(dir),
    CleanEdition:string.Equals(edition,"clean",StringComparison.OrdinalIgnoreCase),
    PreserveEditionOnUpgrade:upgrade&&string.IsNullOrEmpty(edition),
    DesktopShortcut:shortcuts,
    StartMenuShortcut:shortcuts);
   PerformInstall(options,null);
   if(relaunch) {
    string exe=Path.Combine(options.TargetDirectory,"Studio.exe");
    if(File.Exists(exe))Process.Start(new ProcessStartInfo(exe){UseShellExecute=true,WorkingDirectory=options.TargetDirectory});
   }
   return 0;
  } catch(Exception ex) {
   try {
    File.WriteAllText(Path.Combine(Path.GetTempPath(),"OrbinexisSetup-error.log"),ex.ToString(),Encoding.UTF8);
   } catch {}
   Console.Error.WriteLine(ex.Message);
   return 1;
  }
 }

 static string ReadOpt(string[] args,string flag) {
  for(int i=0;i<args.Length-1;i++)
   if(string.Equals(args[i],flag,StringComparison.OrdinalIgnoreCase))return args[i+1];
  return null;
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
  string target=Path.GetFullPath(options.TargetDirectory);
  if(string.IsNullOrWhiteSpace(target)||target.Length<4)
   throw new InvalidDataException("Укажите корректную папку установки.");

  using var payloadStream=Assembly.GetExecutingAssembly().GetManifestResourceStream("OrbinexisSetup.Payload.zip")
   ??throw new InvalidOperationException("Встроенный архив установки не найден в исполняемом файле.");

  // Preserve previous manifest metadata on upgrade
  string manifestPath=Path.Combine(target,"orbinexis-install.json");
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

  progress?.Report((5,"Проверка запущенных процессов в папке установки…"));
  StopProcessesInDirectory(target);

  Directory.CreateDirectory(target);
  Directory.CreateDirectory(Path.Combine(target,"Settings"));
  Directory.CreateDirectory(Path.Combine(target,"Projects"));

  using var archive=new ZipArchive(payloadStream,ZipArchiveMode.Read,leaveOpen:false);
  int total=Math.Max(1,archive.Entries.Count);
  int index=0;
  foreach(var entry in archive.Entries) {
   index++;
   string rel=entry.FullName.Replace('/',Path.DirectorySeparatorChar).TrimStart(Path.DirectorySeparatorChar);
   if(string.IsNullOrEmpty(rel))continue;
   // Never overwrite user Settings or Projects files during install/upgrade
   if(rel.StartsWith("Settings"+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||
      rel.StartsWith("Projects"+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))continue;

   string destPath=Path.GetFullPath(Path.Combine(target,rel));
   if(!destPath.StartsWith(target.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
    continue;

   if(string.IsNullOrEmpty(entry.Name)) {
    Directory.CreateDirectory(destPath);
    continue;
   }
   Directory.CreateDirectory(Path.GetDirectoryName(destPath)!);
   entry.ExtractToFile(destPath,overwrite:true);
   if(index%8==0||index==total) {
    int pct=10+(index*70/total);
    progress?.Report((pct,$"Распаковка файлов: {index} из {total}…"));
   }
  }

  progress?.Report((84,"Настройка комплектации профилей…"));
  string projectsDir=Path.Combine(target,"Projects");
  bool hasUserProjects=Directory.GetDirectories(projectsDir)
   .Any(d=>!string.Equals(System.IO.Path.GetFileName(d),"ModuleTranslator",StringComparison.OrdinalIgnoreCase)&&
           File.Exists(System.IO.Path.Combine(d,"studio.json")));

  if(string.Equals(presetMode,"standard",StringComparison.OrdinalIgnoreCase)&&!hasUserProjects) {
   string starterTemplate=Path.Combine(target,"examples","StarterSettings.json");
   if(File.Exists(starterTemplate)) {
    string starterDir=Path.Combine(projectsDir,"Starter");
    Directory.CreateDirectory(starterDir);
    string rawSettings=File.ReadAllText(starterTemplate,Encoding.UTF8);
    File.WriteAllText(Path.Combine(starterDir,"original.json"),rawSettings,new UTF8Encoding(false));
    var parsedSettings=JsonNode.Parse(rawSettings)!.AsObject();
    var envelope=new JsonObject{["schemaVersion"]=1,["settings"]=parsedSettings};
    File.WriteAllText(Path.Combine(starterDir,"studio.json"),
     envelope.ToJsonString(new JsonSerializerOptions{WriteIndented=true}),new UTF8Encoding(false));
   }
  }

  progress?.Report((90,"Запись манифеста установки и деинсталлятора…"));
  var manifest=new JsonObject {
   ["mode"]="installed",
   ["presetMode"]=presetMode,
   ["version"]=AppVersion,
   ["repoUrl"]=repoUrl,
   ["feedUrl"]=feedUrl,
   ["installedAt"]=DateTimeOffset.Now.ToString("O")
  };
  File.WriteAllText(manifestPath,manifest.ToJsonString(new JsonSerializerOptions{WriteIndented=true}),new UTF8Encoding(false));

  WriteUninstallerAndRegistry(target);

  progress?.Report((95,"Создание ярлыков…"));
  string studioExe=Path.Combine(target,"Studio.exe");
  if(options.DesktopShortcut) {
   string desktop=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
   CreateShortcut(Path.Combine(desktop,"Orbinexis Studio.lnk"),studioExe,target,"Orbinexis Studio");
  }
  if(options.StartMenuShortcut) {
   string programs=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs),"Orbinexis Studio");
   Directory.CreateDirectory(programs);
   CreateShortcut(Path.Combine(programs,"Orbinexis Studio.lnk"),studioExe,target,"Orbinexis Studio");
  }
  progress?.Report((100,"Установка успешно завершена."));
 }

 static void StopProcessesInDirectory(string targetDir) {
  string prefix=Path.GetFullPath(targetDir).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
  int selfPid=Environment.ProcessId;
  foreach(string name in new[]{"PieMenu","Studio"}) {
   foreach(var proc in Process.GetProcessesByName(name)) {
    try {
     if(proc.Id==selfPid||proc.HasExited)continue;
     string exePath=proc.MainModule?.FileName;
     if(exePath!=null&&exePath.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)) {
      proc.Kill(entireProcessTree:true);
      proc.WaitForExit(5000);
     }
    } catch {}
    finally {proc.Dispose();}
   }
  }
 }

 static void WriteUninstallerAndRegistry(string targetDir) {
  string uninstallCmd=Path.Combine(targetDir,"Uninstall-Orbinexis.cmd");
  string script="@echo off\r\n"+
   "chcp 65001 >nul\r\n"+
   "echo Удаление Orbinexis Studio (папки Projects и Settings будут удалены вместе с программой)...\r\n"+
   "reg delete \"HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Run\" /v \"Orbinexis Studio\" /f >nul 2>nul\r\n"+
   "reg delete \"HKCU\\"+UninstallRegKey+"\" /f >nul 2>nul\r\n"+
   "del /f /q \"%USERPROFILE%\\Desktop\\Orbinexis Studio.lnk\" >nul 2>nul\r\n"+
   "rmdir /s /q \"%APPDATA%\\Microsoft\\Windows\\Start Menu\\Programs\\Orbinexis Studio\" >nul 2>nul\r\n"+
   "start \"\" /b cmd /c \"ping 127.0.0.1 -n 2 >nul & rmdir /s /q \"\"%~dp0\"\"\"\r\n";
  File.WriteAllText(uninstallCmd,script,new UTF8Encoding(false));

  try {
   using var key=Registry.CurrentUser.CreateSubKey(UninstallRegKey,true);
   if(key!=null) {
    key.SetValue("DisplayName","Orbinexis Studio");
    key.SetValue("DisplayVersion",AppVersion);
    key.SetValue("Publisher","Orbinexis");
    key.SetValue("InstallLocation",targetDir);
    key.SetValue("DisplayIcon",Path.Combine(targetDir,"Studio.exe"));
    key.SetValue("UninstallString",$"\"{uninstallCmd}\"");
    key.SetValue("NoModify",1,RegistryValueKind.DWord);
    key.SetValue("NoRepair",1,RegistryValueKind.DWord);
   }
  } catch {}
 }

 static void CreateShortcut(string shortcutPath,string targetExe,string workingDir,string description) {
  try {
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

 readonly TextBox pathBox;
 readonly RadioButton standardCardRadio;
 readonly RadioButton cleanCardRadio;
 readonly CheckBox desktopBox;
 readonly CheckBox startMenuBox;
 readonly CheckBox launchAfterBox;
 readonly ProgressBar bar;
 readonly TextBlock statusLabel;
 readonly Button installBtn;
 bool installedDone;

 public InstallerWindow() {
  Title=$"Установка Orbinexis Studio v{Program.AppVersion}";
  Width=660;
  Height=585;
  MinWidth=580;
  MinHeight=540;
  WindowStartupLocation=WindowStartupLocation.CenterScreen;
  Background=Hex("#11141D");
  Foreground=Hex("#EEF1FA");
  FontFamily=new FontFamily("Segoe UI Variable Text, Segoe UI");
  FontSize=13.5;
  try {
   Icon=BitmapFrame.Create(new Uri("pack://application:,,,/Assets/Orbinexis.ico"));
  } catch {}

  var root=new DockPanel{Margin=new Thickness(26,22,26,22)};
  Content=root;

  // Header
  var header=new DockPanel{Margin=new Thickness(0,0,0,18)};
  DockPanel.SetDock(header,Dock.Top);
  var orbitGlyph=new System.Windows.Shapes.Path {
   Data=Geometry.Parse("M 19,5 A 11,11 0 1 0 22,14 M 16,13 A 3,3 0 1 1 10,13 A 3,3 0 1 1 16,13 M 15,11 L 23,3 M 22,3 L 24,3"),
   Stroke=Hex("#AF9BFF"),StrokeThickness=1.8,Width=32,Height=32,Margin=new Thickness(0,2,14,0),VerticalAlignment=VerticalAlignment.Center
  };
  DockPanel.SetDock(orbitGlyph,Dock.Left);
  header.Children.Add(orbitGlyph);
  var titleStack=new StackPanel();
  titleStack.Children.Add(new TextBlock{Text=$"Orbinexis Studio v{Program.AppVersion}",FontSize=23,FontWeight=FontWeights.SemiBold});
  titleStack.Children.Add(new TextBlock{
   Text="Установщик программы · портативное хранение Projects\\ и Settings\\ с поддержкой обновлений",
   Foreground=Hex("#9AA2BA"),FontSize=12.5,Margin=new Thickness(0,3,0,0),TextWrapping=TextWrapping.Wrap
  });
  header.Children.Add(titleStack);
  root.Children.Add(header);

  // Footer
  var footer=new DockPanel{Margin=new Thickness(0,16,0,0)};
  DockPanel.SetDock(footer,Dock.Bottom);
  var cancelBtn=MakeButton("Отмена",false);
  cancelBtn.Margin=new Thickness(0,0,10,0);
  cancelBtn.Click+=(_,_)=>Close();
  installBtn=MakeButton("Установить",true);
  installBtn.Click+=(_,_)=>OnInstallClicked();
  var btnWrap=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
  btnWrap.Children.Add(cancelBtn);
  btnWrap.Children.Add(installBtn);
  DockPanel.SetDock(btnWrap,Dock.Right);
  footer.Children.Add(btnWrap);
  root.Children.Add(footer);

  var body=new StackPanel();
  root.Children.Add(new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});

  // Folder selector
  body.Children.Add(new TextBlock{Text="Папка установки",FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,6)});
  var folderRow=new DockPanel{Margin=new Thickness(0,0,0,16)};
  var browseBtn=MakeButton("Обзор…",false);
  browseBtn.Margin=new Thickness(8,0,0,0);
  browseBtn.Padding=new Thickness(14,7,14,7);
  DockPanel.SetDock(browseBtn,Dock.Right);
  folderRow.Children.Add(browseBtn);
  pathBox=new TextBox {
   Text=Program.DefaultInstallDirectory(),
   Background=Hex("#191E2B"),Foreground=Hex("#EEF1FA"),BorderBrush=Hex("#2C3347"),
   BorderThickness=new Thickness(1),Padding=new Thickness(10,7,10,7),CaretBrush=Hex("#AF9BFF")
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

  // Edition cards
  body.Children.Add(new TextBlock{Text="Комплектация профилей",FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,8)});
  standardCardRadio=MakeEditionCard(
   "Стандартная установка (с нейтральными примерами меню)",
   "Добавляет готовые стартовые меню «Быстрые действия» и «Навигация и медиа». В мастере первого запуска можно сразу выбрать удобную клавишу вызова.",
   isChecked:true);
  cleanCardRadio=MakeEditionCard(
   "Чистая установка (без предустановленных профилей)",
   "Папка Projects\\ остаётся полностью пустой. Мастер первоначальной настройки поможет создать профиль с нуля или работать только с переводчиком.",
   isChecked:false);
  body.Children.Add(standardCardRadio);
  body.Children.Add(cleanCardRadio);

  // Checkboxes
  var optsPanel=new StackPanel{Margin=new Thickness(0,8,0,14)};
  desktopBox=MakeCheck("Создать ярлык на Рабочем столе",true);
  startMenuBox=MakeCheck("Добавить ярлык в меню «Пуск»",true);
  launchAfterBox=MakeCheck("Запустить Orbinexis Studio после установки",true);
  optsPanel.Children.Add(desktopBox);
  optsPanel.Children.Add(startMenuBox);
  optsPanel.Children.Add(launchAfterBox);
  body.Children.Add(optsPanel);

  // Progress
  bar=new ProgressBar {
   Minimum=0,Maximum=100,Value=0,Height=8,
   Background=Hex("#191E2B"),Foreground=Hex("#AF9BFF"),BorderThickness=new Thickness(0),
   Visibility=Visibility.Collapsed,Margin=new Thickness(0,2,0,6)
  };
  body.Children.Add(bar);
  statusLabel=new TextBlock{Foreground=Hex("#9AA2BA"),FontSize=12.5,TextWrapping=TextWrapping.Wrap};
  body.Children.Add(statusLabel);
 }

 static RadioButton MakeEditionCard(string title,string subtitle,bool isChecked) {
  var sp=new StackPanel{Margin=new Thickness(6,-2,0,0)};
  sp.Children.Add(new TextBlock{Text=title,FontWeight=FontWeights.SemiBold,Foreground=Hex("#EEF1FA"),TextWrapping=TextWrapping.Wrap});
  sp.Children.Add(new TextBlock{Text=subtitle,FontSize=12,Foreground=Hex("#9AA2BA"),Margin=new Thickness(0,3,0,0),TextWrapping=TextWrapping.Wrap});
  var rb=new RadioButton {
   GroupName="EditionMode",IsChecked=isChecked,Content=sp,
   Foreground=Hex("#EEF1FA"),Margin=new Thickness(0,0,0,8),Padding=new Thickness(6,4,6,4)
  };
  return rb;
 }

 static CheckBox MakeCheck(string text,bool isChecked)=>new() {
  Content=new TextBlock{Text=text,Foreground=Hex("#EEF1FA")},
  IsChecked=isChecked,Margin=new Thickness(0,4,0,4)
 };

 static Button MakeButton(string caption,bool primary)=>new() {
  Content=caption,
  Padding=new Thickness(20,8,20,8),
  FontWeight=FontWeights.SemiBold,
  Background=primary?Hex("#7765E3"):Hex("#1E2434"),
  Foreground=Hex("#FFFFFF"),
  BorderBrush=primary?Hex("#9D8CFF"):Hex("#313A52"),
  BorderThickness=new Thickness(1),
  Cursor=System.Windows.Input.Cursors.Hand
 };

 async void OnInstallClicked() {
  if(installedDone) {
   if(launchAfterBox.IsChecked==true) {
    string exe=System.IO.Path.Combine(pathBox.Text.Trim(),"Studio.exe");
    if(File.Exists(exe))Process.Start(new ProcessStartInfo(exe){UseShellExecute=true,WorkingDirectory=pathBox.Text.Trim()});
   }
   Close();
   return;
  }

  string targetDir=pathBox.Text.Trim();
  var opts=new Program.InstallOptions(
   TargetDirectory:targetDir,
   CleanEdition:cleanCardRadio.IsChecked==true,
   PreserveEditionOnUpgrade:false,
   DesktopShortcut:desktopBox.IsChecked==true,
   StartMenuShortcut:startMenuBox.IsChecked==true);

  installBtn.IsEnabled=false;
  pathBox.IsEnabled=standardCardRadio.IsEnabled=cleanCardRadio.IsEnabled=false;
  bar.Visibility=Visibility.Visible;

  var progress=new Progress<(int Percent,string Message)>(p=>{
   bar.Value=p.Percent;
   statusLabel.Text=p.Message;
  });

  try {
   await Task.Run(()=>Program.PerformInstall(opts,progress));
   installedDone=true;
   installBtn.Content=launchAfterBox.IsChecked==true?"Запустить Studio":"Готово";
   installBtn.IsEnabled=true;
   statusLabel.Foreground=Hex("#6BE0B3");
  } catch(Exception ex) {
   ExitCode=1;
   statusLabel.Foreground=Hex("#FF7D8C");
   statusLabel.Text="Ошибка установки: "+ex.Message;
   installBtn.IsEnabled=true;
   pathBox.IsEnabled=standardCardRadio.IsEnabled=cleanCardRadio.IsEnabled=true;
  }
 }
}
