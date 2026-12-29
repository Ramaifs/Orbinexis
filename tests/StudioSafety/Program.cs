using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Studio;
using OrbinexisSetup;

static class Program {
 static readonly string root=Path.GetFullPath("verification/safety337/"+Guid.NewGuid().ToString("N"));
 static void Check(bool ok,string title) {
  if(!ok)throw new Exception("FAIL "+title);
  Console.WriteLine("PASS "+title);
 }
 static void Put(string path,string value) {
  Directory.CreateDirectory(Path.GetDirectoryName(path));
  File.WriteAllText(path,value);
 }
 [STAThread] static void Main(string[] args) {
  Directory.CreateDirectory(root);
  Environment.SetEnvironmentVariable("ORBINEXIS_SETTINGS_ROOT",root);
  Environment.SetEnvironmentVariable("ORBINEXIS_LAYOUT_ROOT",root);
  TestInstall(args.FirstOrDefault());
  TestStorage();
  TestProjects();
  Console.WriteLine("Artifacts: "+root);
 }
 static void TestProjects() {
  var d=WorkspaceDocument.Import("dist/examples/AHPSettings.json",Path.Combine(root,"projects"));
  var competing=WorkspaceDocument.Open(d.FilePath);
  d.Envelope["winner"]=1;
  d.Save();
  competing.Envelope["winner"]=2;
  bool conflict=false;
  try {competing.Save();}catch(ProjectConflictException){conflict=true;}
  Check(conflict&&WorkspaceDocument.Open(d.FilePath).Envelope["winner"].ToString()=="1","competing editor cannot overwrite newer project");
  Put(Path.Combine(Path.GetDirectoryName(d.FilePath),"resources","icons","copy.fixture"),"icon");
  var copy=competing.SaveCopy(Path.Combine(root,"copies"));
  Check(File.Exists(Path.Combine(Path.GetDirectoryName(copy.FilePath),"resources","icons","copy.fixture"))&&
    WorkspaceDocument.Open(copy.FilePath).Envelope["winner"].ToString()=="2","separate copy preserves draft and resources");
  File.Delete(copy.FilePath);
  try {copy.Save();throw new Exception("Recreated missing file");}catch(ProjectConflictException){}
  Check(!File.Exists(copy.FilePath),"external deletion is detected");
  string saved=File.ReadAllText(d.FilePath);
  d.Settings["appProfiles"][0]["name"]="Recovered";
  ProjectRecovery.Write(d);
  Check(ProjectRecovery.Read(d.FilePath)["settings"]["appProfiles"][0]["name"].ToString()=="Recovered"&&
   File.ReadAllText(d.FilePath)==saved,"crash snapshot is independent of disk");
  var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
  var window=new StudioWindow();
  window.Show();
  object Call(string method,params object[] values)=>typeof(StudioWindow).GetMethod(method,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(window,values);
  void Choose(string caption) {
   window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
    var dialog=window.ModalHost.TopCard;
    Check(dialog!=null&&app.Windows.OfType<Window>().Count(w=>w.IsVisible)==1&&window.ModalHost.IsBlurred&&dialog.TryFindResource("OrbitPrimaryButton")!=null,"recovery modal uses blurred StudioModalHost and Studio theme");
    var shot=new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Max(1,window.ActualWidth),(int)Math.Max(1,window.ActualHeight),96,96,PixelFormats.Pbgra32);
    shot.Render((Visual)window.Content);
    var png=new System.Windows.Media.Imaging.PngBitmapEncoder();
    png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(shot));
    using(var file=File.Create(Path.Combine(root,caption+".png")))png.Save(file);
    var buttons=new List<Button>();
    void Walk(DependencyObject node) {
     if(node is Button b)buttons.Add(b);
     for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)Walk(VisualTreeHelper.GetChild(node,i));
    }
    Walk(dialog);
    buttons.Single(b=>b.Content?.ToString()==caption).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   }));
  }
  var fresh=WorkspaceDocument.Open(d.FilePath);
  Choose("Восстановить");
  Call("Load",fresh,true);
  Check(fresh.Settings["appProfiles"][0]["name"].ToString()=="Recovered"&&File.ReadAllText(d.FilePath)==saved,"WPF recovery opens unsaved draft only");
  Call("Save");
  Check(ProjectRecovery.Read(d.FilePath)==null&&WorkspaceDocument.Open(d.FilePath).Settings["appProfiles"][0]["name"].ToString()=="Recovered","save commits recovery then clears draft");
  fresh.Settings["appProfiles"][0]["name"]="Uncommitted";
  Call("MarkDirty");
  var frame=new DispatcherFrame();
  var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1.3)};
  timer.Tick+=(_,_)=>{timer.Stop();frame.Continue=false;};
  timer.Start();Dispatcher.PushFrame(frame);
  Check(ProjectRecovery.Read(d.FilePath)?["settings"]?["appProfiles"]?[0]?["name"]?.ToString()=="Uncommitted","editor automatically checkpoints pending changes");
  var disk=WorkspaceDocument.Open(d.FilePath);
  disk.Settings["appProfiles"][0]["name"]="External";
  disk.Save();
  foreach(string choice in new[]{"Отмена","Загрузить с диска"}) {
   Choose(choice);
   try {Call("Save");throw new Exception("conflicting save succeeded");}
   catch(TargetInvocationException ex)when(ex.InnerException is OperationCanceledException){}
   Check(WorkspaceDocument.Open(d.FilePath).Settings["appProfiles"][0]["name"].ToString()=="External"&&
    (ProjectRecovery.Read(d.FilePath)!=null)==(choice=="Отмена"),"conflict action "+choice+" preserves external edits");
  }
  var relaunch=d.SaveCopy(WorkspaceDocument.DefaultProjectsRoot);
  Call("GuardStartup",(object)new[]{"--after-update",relaunch.FilePath});
  var message=(TextBlock)typeof(StudioWindow).GetField("status",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(window);
  Check(message.Text.Contains(relaunch.FilePath)&&message.Text.Contains("Меню остановлено"),"reopened project reports actual shortcut availability");
  window.Close();
 }
 static void TestStorage() {
  string sessions=Path.Combine(root,"runtime");
  string Folder(int hours) {
   var path=Path.Combine(sessions,Guid.NewGuid().ToString("N"));
   foreach(var name in new[]{"PieMenu.exe","AHPSettings.json","profile-diagnostics.json","icons/a.png"}) {
    string item=Path.Combine(path,name);
    Put(item,name=="profile-diagnostics.json"?"{\"hookActive\":1}":"fixture");
    File.SetLastWriteTimeUtc(item,DateTime.UtcNow.AddHours(-hours));
   }
   return path;
  }
  var live=Folder(50);var last=Folder(1);var stale=Folder(4);var unknown=Folder(5);
  Put(Path.Combine(unknown,"notes.txt"),"keep");
  var config=Path.Combine(live,"AHPSettings.json");
  var sessionsFound=StudioStorage.Scan(sessions,false,config);
  Check(sessionsFound.Count==1&&sessionsFound[0].Folder==stale,"preserve active, last working and unrecognized sessions");
  var later=Folder(3);
  StudioStorage.Remove(sessions,false,config,sessionsFound);
  Check(!Directory.Exists(stale)&&new[]{live,last,unknown,later}.All(Directory.Exists),"only confirmed stale session removed");
  string downloads=Path.Combine(root,"downloads");
  string Package(int days) {
   string path=Path.Combine(downloads,"OrbinexisStudio-Update-"+Guid.NewGuid().ToString("N"),"OrbinexisStudio-3.3.5-Setup.exe");
   Put(path,"installer");
   File.SetLastWriteTimeUtc(path,DateTime.UtcNow.AddDays(-days));
   Directory.SetCreationTimeUtc(Path.GetDirectoryName(path),DateTime.UtcNow.AddDays(-days));return path;
  }
  var past=Package(3);var progress=Package(4);var today=Package(0);
  using var busy=File.Open(progress,FileMode.Open,FileAccess.ReadWrite,FileShare.None);
  var candidates=StudioStorage.Scan(downloads,true);
  Check(candidates.Count==1&&candidates[0].Files.Single()==past,"busy installer and recent download excluded");
  File.AppendAllText(past,"changed");
  Check(StudioStorage.Remove(downloads,true,null,candidates)==0&&File.Exists(past),"changed download skipped at confirmation");
  var ready=Package(6);
  StudioStorage.Remove(downloads,true,null,StudioStorage.Scan(downloads,true));
  Check(!File.Exists(ready)&&File.Exists(today)&&File.Exists(progress),"stale download removed separately");
 }
 static void TestInstall(string payload) {
  string target=Path.Combine(root,"install");
  string exe=Path.Combine(target,"Studio.exe"),profile=Path.Combine(target,"Projects","user","studio.json"),
   settings=Path.Combine(target,"Settings","settings.json"),component=Path.Combine(target,"runtime","modern","PieMenu.exe");
  Put(exe,"old");Put(profile,"user");Put(settings,"preferences");Put(component,"runtime");
  var archivePath=Path.Combine(root,"fake.zip");
  using(var zip=ZipFile.Open(archivePath,ZipArchiveMode.Create)) {
   foreach(var path in new[]{"Studio.exe","runtime/modern/PieMenu.exe","Projects/user/studio.json","Settings/settings.json","new.txt"}) {
    using var output=new StreamWriter(zip.CreateEntry(path).Open());
    output.Write("MZfixture");
   }
  }
  using(var zip=ZipFile.OpenRead(archivePath)) {
   foreach(string reason in new[]{"cancel","busy","full","success"}) {
    using var tx=new InstallTransaction(target);
    tx.Prepare(zip,null);
    using var fileLock=reason=="busy"?File.OpenRead(exe):null;
    try {
     tx.Commit(()=>{if(reason=="cancel")throw new OperationCanceledException();},
      count=>{if(reason=="full"&&count==3)throw new IOException("Simulated disk full");});
     Check(reason=="success"&&File.ReadAllText(exe)=="MZfixture","transaction commits complete package");
    } catch(Exception e)when(e is OperationCanceledException or IOException) {
     Check(reason!="success"&&File.ReadAllText(exe)=="old"&&File.ReadAllText(component)=="runtime"&&!File.Exists(Path.Combine(target,"new.txt")),
      "unchanged installation after "+reason);
    }
    Check(File.ReadAllText(profile)=="user"&&File.ReadAllText(settings)=="preferences","preserves user files on "+reason);
   }
  }
  var manifestPath=Path.Combine(target,InstallTransaction.FileManifestName);
  Check(File.Exists(manifestPath)&&File.ReadAllText(manifestPath).Contains("new.txt")&&!File.ReadAllText(manifestPath).Contains("Settings"),"file manifest tracks payload only");
  string staleNested=Path.Combine(target,"oldsub","obsolete.dll");
  Put(staleNested,"old-dll");
  File.WriteAllText(manifestPath,"[\"Studio.exe\",\"runtime\\\\modern\\\\PieMenu.exe\",\"new.txt\",\"oldsub\\\\obsolete.dll\"]");
  var prunedZip=Path.Combine(root,"pruned.zip");
  using(var zip=ZipFile.Open(prunedZip,ZipArchiveMode.Create)) {
   foreach(var path in new[]{"Studio.exe","runtime/modern/PieMenu.exe"}) {
    using var output=new StreamWriter(zip.CreateEntry(path).Open());
    output.Write("MZv2");
   }
  }
  using(var zip=ZipFile.OpenRead(prunedZip)) {
   using(var tx=new InstallTransaction(target)) {
    tx.Prepare(zip,null);
    using var lockedStale=File.OpenRead(staleNested);
    bool rolledBack=false;
    try {tx.Commit(()=>{});}catch(IOException){rolledBack=true;}
    Check(rolledBack&&File.Exists(staleNested)&&File.Exists(Path.Combine(target,"new.txt"))&&File.ReadAllText(exe)=="MZfixture",
     "rollback restores previous files when obsolete file is locked");
   }
   using(var tx=new InstallTransaction(target)) {
    tx.Prepare(zip,null);
    tx.Commit(()=>{});
   }
   Check(!File.Exists(Path.Combine(target,"new.txt"))&&!File.Exists(staleNested)&&!Directory.Exists(Path.Combine(target,"oldsub"))&&
    File.ReadAllText(exe)=="MZv2"&&File.ReadAllText(profile)=="user"&&File.ReadAllText(settings)=="preferences",
    "obsolete files and empty dirs removed while preserving user data");
  }
  var invalid=Path.Combine(root,"invalid.zip");
  using(var zip=ZipFile.Open(invalid,ZipArchiveMode.Create)) {
   using var writer=new StreamWriter(zip.CreateEntry("Studio.exe").Open());
   writer.Write("broken");
  }
  using(var zip=ZipFile.OpenRead(invalid))
  using(var tx=new InstallTransaction(target)) {
   bool rejected=false;
   try {tx.Prepare(zip,null);}catch(InvalidDataException){rejected=true;}
   Check(rejected&&File.ReadAllText(exe)=="MZv2","invalid executables rejected during staging");
  }
  if(payload!=null) {
   using var zip=ZipFile.OpenRead(payload);
   using var tx=new InstallTransaction(target);
   tx.Prepare(zip,null);tx.Commit(()=>{});
   Check(new FileInfo(exe).Length>1000000&&File.ReadAllText(profile)=="user"&&File.ReadAllText(settings)=="preferences","real compressed release verified and applied in isolation");
  }
 }
}
