using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using Studio;

partial class Program {
 static int CheckMenuUpdate(string testPackage,string output) {
  const BindingFlags members=BindingFlags.Instance|BindingFlags.NonPublic;
  var package=Path.GetFullPath(testPackage);
  Directory.CreateDirectory(output);
  var editor=Path.Combine(package,"Studio.exe");
  var interpreter=Path.Combine(package,"runtime","modern","PieMenu.exe");
  var expected=File.ReadAllText(Path.Combine(package,"test-mutex.txt")).Trim();
  var pinned=File.ReadAllText(Path.Combine(package,"test-runtime.sha256")).Trim();
  if(!expected.StartsWith(@"Local\Orbinexis.MenuUpdate.Test.",StringComparison.Ordinal)||
     Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(interpreter)))!=pinned)
   throw new InvalidDataException("This probe requires its isolated Runtime binary.");
  var settings=Path.Combine(package,"Settings");
  Environment.SetEnvironmentVariable("ORBINEXIS_SETTINGS_ROOT",settings);
  Environment.SetEnvironmentVariable("ORBINEXIS_LAYOUT_ROOT",settings);
  var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
  var doc=WorkspaceDocument.Import(Path.Combine(package,"examples","AHPSettings.json"),Path.Combine(package,"Projects"));
  var sessionRoot=Path.Combine(Path.GetDirectoryName(doc.FilePath),"runtime");
  var first=Path.Combine(sessionRoot,Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(first);
  var reference=Path.Combine(first,"AHPSettings.json");
  var label= new Func<JsonObject,JsonNode>(config=>config["appProfiles"][0]["pieKeys"][0]["pieMenus"][0]["functions"][1]);
  var hotkey=doc.Settings["appProfiles"][0]["pieKeys"][0];
  hotkey["hotkey"]="^!F20";
  label(doc.Settings)["label"]="Первое меню";
  doc.Save();
  var export=SettingsDocument.Export(doc.Settings,false,true);
  export["global"]["studioBridge"]=new JsonObject{
   ["projectFile"]=doc.FilePath,["editorPath"]=editor,["editorPid"]=Environment.ProcessId,
   ["builtinActionsEnabled"]=false,
   ["projectRevision"]=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(doc.Settings.ToJsonString())))
  };
  WorkspaceDocument.WriteAtomic(reference,export);
  File.Copy(interpreter,Path.Combine(first,"PieMenu.exe"));
  using var initial=Process.Start(new ProcessStartInfo(Path.Combine(first,"PieMenu.exe")){WorkingDirectory=first,UseShellExecute=false});
  var window=new StudioWindow();
  using var session=new RuntimeSession(package);
  typeof(StudioWindow).GetField("runtime",members).SetValue(window,session);
  object Call(string method,params object[] args)=>typeof(StudioWindow).GetMethod(method,members).Invoke(window,args);
  T Field<T>(string name)=>(T)typeof(StudioWindow).GetField(name,members).GetValue(window);
  string RevisionStatus()=>Field<TextBlock>("homeRuntimeRevision").Text;
  JsonNode State()=>JsonNode.Parse(session.Diagnostics());
  string LoadedLabel()=>label(SettingsDocument.Parse(File.ReadAllText(session.ConfigurationPath)))["label"].ToString();
  const string current="Сохранённое меню загружено в Runtime";
  const string pending="Сохранённые изменения ждут перезапуска Runtime";

  try {
   Call("Load",WorkspaceDocument.Open(doc.FilePath),true);
   window.Show();
   Call("Navigate",Enum.Parse(typeof(StudioWindow).GetNestedType("StudioPage",BindingFlags.NonPublic),"Home"));
   AwaitMenuUpdate(()=>session.IsRunning&&RevisionStatus()==current,"initial saved revision");
   Check(session.Id==initial.Id&&LoadedLabel()=="Первое меню","Studio recognizes the initial save and native export");
   var draft=Field<WorkspaceDocument>("document");
   label(draft.Settings)["label"]="Сохранённая правка";
   Call("MarkDirty");
   AwaitMenuUpdate(()=>Field<TextBlock>("homeProjectState").Text=="Есть изменения","draft in Studio");
   Check(RevisionStatus()==current&&LoadedLabel()=="Первое меню","an unsaved edit leaves the loaded and saved revisions equal");
   Call("Save");
   AwaitMenuUpdate(()=>RevisionStatus()==pending,"saved update pending");
   Check(LoadedLabel()=="Первое меню","saving does not change the active export");
   Screenshot(window,Path.Combine(output,"pending.png"));

   SelectMenuUpdateTrayRow(window,session.Id,214);
   AwaitMenuUpdate(()=>State()["hotkeysPaused"]?.ToString()=="1"&&Field<TextBlock>("homeRuntimeState").Text.Contains("Сочетания на паузе"),"pause from native tray");
   Check(session.Id==initial.Id,"Studio observes pause from the native tray");
   SelectMenuUpdateTrayRow(window,session.Id,214);
   AwaitMenuUpdate(()=>State()["hotkeysPaused"]?.ToString()=="0","resume from native tray");
   Check(session.Id==initial.Id,"pause and resume keep one Runtime process");

   SelectMenuUpdateTrayRow(window,session.Id,290);
   AwaitMenuUpdate(()=>session.IsRunning&&session.Id!=initial.Id&&RevisionStatus()==current,"saved menu applied through native tray");
   Check(initial.HasExited&&LoadedLabel()=="Сохранённая правка","tray restart loads the new label from disk");
   Screenshot(window,Path.Combine(output,"applied.png"));
   using var applied=Process.GetProcessById(session.Id);
   var appliedConfig=session.ConfigurationPath;
   var savedBytes=File.ReadAllBytes(doc.FilePath);
   File.WriteAllText(doc.FilePath,"{");
   AwaitMenuUpdate(()=>RevisionStatus()=="Загруженная версия меню неизвестна","unreadable saved revision");
   var preflight=new ProcessStartInfo(editor){UseShellExecute=false};
   foreach(string argument in new[]{"--restart-runtime","--project",doc.FilePath,"--runtime-pid",applied.Id.ToString(),
    "--runtime-dir",Path.GetDirectoryName(appliedConfig)})preflight.ArgumentList.Add(argument);
   using var failedRequest=Process.Start(preflight);
   AwaitMenuUpdate(()=>{
    failedRequest.Refresh();
    return failedRequest.MainWindowTitle=="Не удалось перезапустить Runtime"&&failedRequest.CloseMainWindow();
   },"preflight failure dialog");
   Check(failedRequest.WaitForExit(5000),"invalid project restart helper exits after showing the error");
   Check(session.Id==applied.Id&&!applied.HasExited&&LoadedLabel()=="Сохранённая правка",
    "an unreadable project leaves the running Runtime and export intact");
   File.WriteAllBytes(doc.FilePath,savedBytes);
   var broken=WorkspaceDocument.Open(doc.FilePath);
   broken.Settings["appProfiles"][0]["pieKeys"][0]["hotkey"]="not_a_valid_test_key";
   broken.Save();
   AwaitMenuUpdate(()=>RevisionStatus()==pending,"external save pending");
   SelectMenuUpdateTrayRow(window,session.Id,290);
   AwaitMenuUpdate(()=>session.IsRunning&&session.Id!=applied.Id&&RevisionStatus()==pending,"old export restored after failed restart");
   Check(applied.HasExited&&session.ConfigurationPath==appliedConfig&&LoadedLabel()=="Сохранённая правка",
    "failed native launch restores the previous export and leaves the new save pending");
   AwaitMenuUpdate(()=>CloseMenuUpdateError(editor),"restart failure dialog");
   File.WriteAllBytes(doc.FilePath,savedBytes);
   using var oldBuild=Process.GetProcessById(session.Id);
   var oldHash=SHA256.HashData(File.ReadAllBytes(oldBuild.MainModule.FileName));
   // Keep the native fixture mutex while giving the new build a distinct binary hash.
   using(var binary=File.Open(interpreter,FileMode.Append))binary.WriteByte(0x52);
   var newHash=SHA256.HashData(File.ReadAllBytes(interpreter));
   File.WriteAllText(Path.Combine(package,"runtime","modern","runtime.sha256"),Convert.ToHexString(newHash));
   using var replacement=new RuntimeSession(package);
   var saved=WorkspaceDocument.Open(doc.FilePath);
   Check(!replacement.TryAttach(saved,editor),"Studio detects that the older Runtime has a different binary");
   bool prepared=false;
   Check(!replacement.Start(saved,false,editor,confirmReplacement:()=>false,prepareProject:()=>prepared=true)&&
    !prepared&&!oldBuild.HasExited,"declining replacement preserves the existing PID and skips saving");
   Check(replacement.Start(saved,false,editor,confirmReplacement:()=>true)&&oldBuild.HasExited,
    "confirming replacement stops the earlier build and starts the requested build");
   using var newBuild=Process.GetProcessById(replacement.Id);
   Check(!oldHash.SequenceEqual(newHash)&&SHA256.HashData(File.ReadAllBytes(newBuild.MainModule.FileName)).SequenceEqual(newHash),
    "the running executable matches the new Studio package");
   AwaitMenuUpdate(()=>session.IsRunning&&session.Id==replacement.Id,"Studio observes replacement");
   SelectMenuUpdateTrayRow(window,session.Id,404);
   AwaitMenuUpdate(()=>!session.IsRunning&&Field<TextBlock>("homeRuntimeRevision").Visibility==Visibility.Collapsed,"stop from native tray");
   Check(!session.IsRunning,"Studio observes exit from the native tray");
  }finally {
   window.Close();
   app.Shutdown();
   CloseMenuUpdateError(editor);
   foreach(var runtime in Process.GetProcessesByName("PieMenu")) {
    using(runtime) {
     try {
      if(runtime.MainModule.FileName.StartsWith(sessionRoot+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)) {
       runtime.Kill();runtime.WaitForExit(5000);
      }
     }catch(Exception error)when(error is InvalidOperationException or System.ComponentModel.Win32Exception){}
    }
   }
  }
  return failures==0?0:1;
 }
 static void AwaitMenuUpdate(Func<bool> done,string operation) {
  var timer=Stopwatch.StartNew();
  while(timer.Elapsed<TimeSpan.FromSeconds(10)) {
   try{if(done())return;}
   catch(Exception error)when(error is IOException or JsonException){}
   WaitFor(45);
  }
  throw new TimeoutException(operation);
 }
 static bool CloseMenuUpdateError(string editor) {
  foreach(var candidate in Process.GetProcessesByName("Studio")) {
   using(candidate) {
    try {
     if(candidate.MainModule.FileName==editor&&candidate.MainWindowTitle=="Не удалось перезапустить Runtime")
      return candidate.CloseMainWindow();
    }catch(Exception error)when(error is InvalidOperationException or System.ComponentModel.Win32Exception){}
   }
  }
  return false;
 }
 static void SelectMenuUpdateTrayRow(Window owner,int pid,int y) {
  owner.Activate();
  var ownerHandle=new WindowInteropHelper(owner).Handle;
  AwaitMenuUpdate(()=>GetMenuUpdateForeground()==ownerHandle,"test Studio foreground");
  var source=MenuUpdateWindow(pid,(_,kind)=>kind=="AutoHotkey");
  if(source==IntPtr.Zero)throw new IOException("Missing native Runtime window.");
  AllowSetForegroundWindow(pid);
  PostMenuUpdateWindow(source,0x404,(IntPtr)0x404,(IntPtr)0x205);
  IntPtr popup=IntPtr.Zero;
  AwaitMenuUpdate(()=>{
   popup=MenuUpdateWindow(pid,(title,_)=>title=="Orbinexis Runtime");
   return popup!=IntPtr.Zero&&IsMenuUpdateWindowVisible(popup)&&GetMenuUpdateForeground()==popup;
  },"custom native tray popup");
  if(!GetMenuUpdateClientRect(popup,out var rect))throw new IOException("Missing tray client area.");
  double scale=rect.Right/310.0;
  int point=((int)(y*scale)<<16)|(int)(150*scale);
  if(SendMenuUpdateWindow(popup,0x202,IntPtr.Zero,(IntPtr)point,2,2000,out _)==IntPtr.Zero)
   throw new IOException("The tray click was not delivered.");
  AwaitMenuUpdate(()=>MenuUpdateWindow(pid,(title,_)=>title=="Orbinexis Runtime")==IntPtr.Zero,"tray popup closes after command");
 }
 delegate bool MenuUpdateWindowCallback(IntPtr hwnd,IntPtr data);
 static IntPtr MenuUpdateWindow(int process,Func<string,string,bool> match) {
  IntPtr result=IntPtr.Zero;
  EnumMenuUpdateWindows((hwnd,_)=>{
   GetMenuUpdateWindowPid(hwnd,out uint pid);
   if(pid!=process)return true;
   var title=new StringBuilder(100);var kind=new StringBuilder(100);
   GetMenuUpdateTitle(hwnd,title,title.Capacity);GetMenuUpdateClass(hwnd,kind,kind.Capacity);
   if(!match(title.ToString(),kind.ToString()))return true;
   result=hwnd;return false;
  },IntPtr.Zero);
  return result;
 }
 [StructLayout(LayoutKind.Sequential)] struct MenuUpdateRect {public int Left,Top,Right,Bottom;}
 [DllImport("user32.dll",EntryPoint="EnumWindows")] static extern bool EnumMenuUpdateWindows(MenuUpdateWindowCallback callback,IntPtr data);
 [DllImport("user32.dll",EntryPoint="GetWindowThreadProcessId")] static extern uint GetMenuUpdateWindowPid(IntPtr hwnd,out uint pid);
 [DllImport("user32.dll",EntryPoint="GetWindowTextW")] static extern int GetMenuUpdateTitle(IntPtr hwnd,[MarshalAs(UnmanagedType.LPWStr)] StringBuilder text,int count);
 [DllImport("user32.dll",EntryPoint="GetClassNameW")] static extern int GetMenuUpdateClass(IntPtr hwnd,[MarshalAs(UnmanagedType.LPWStr)] StringBuilder text,int count);
 [DllImport("user32.dll",EntryPoint="GetClientRect")] static extern bool GetMenuUpdateClientRect(IntPtr hwnd,out MenuUpdateRect rect);
 [DllImport("user32.dll",EntryPoint="GetForegroundWindow")] static extern IntPtr GetMenuUpdateForeground();
 [DllImport("user32.dll",EntryPoint="IsWindowVisible")] static extern bool IsMenuUpdateWindowVisible(IntPtr hwnd);
 [DllImport("user32.dll",EntryPoint="SendMessageTimeoutW")] static extern IntPtr SendMenuUpdateWindow(IntPtr hwnd,uint message,IntPtr wparam,IntPtr lparam,uint flags,uint timeout,out IntPtr result);
 [DllImport("user32.dll",EntryPoint="PostMessageW")] static extern bool PostMenuUpdateWindow(IntPtr hwnd,uint message,IntPtr wparam,IntPtr lparam);
 [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);
}
