using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Studio;

// Includes Studio, the attached Runtime, translator workers and their browser trees.
// Programs launched by a menu action are deliberately outside these roots.
internal sealed class AppResourceMonitor {
 internal sealed record Group(double? Cpu,long Memory,int Processes);
 internal sealed record Reading(double? Cpu,long Memory,int Processes,bool Partial) {
  internal Group Studio {get;init;}=new(null,0,0);
  internal Group Runtime {get;init;}=new(null,0,0);
  internal Group Modules {get;init;}=new(null,0,0);
 }
 internal sealed record Entry(int Id,int Parent,string Name);
 readonly Dictionary<int,(long Start,TimeSpan Cpu,long Tick)> previous=new();
 readonly Dictionary<int,long> owned=new();
 internal Reading Current {get;private set;}=new(null,0,0,false);
 internal static HashSet<int> SelectProcesses(IReadOnlyList<Entry> entries,int studio,int runtime,IEnumerable<int> workers) {
  var roots=workers.Where(id=>id!=studio&&id!=runtime).ToHashSet();
  var selected=new HashSet<int>(roots){studio};if(runtime>0)selected.Add(runtime);
  // Only Studio helper processes may start another owned tree from Runtime.
  foreach(var e in entries)
   if((runtime>0&&e.Parent==runtime||e.Parent==studio)&&e.Id!=studio&&e.Name.Equals("Studio.exe",StringComparison.OrdinalIgnoreCase)){roots.Add(e.Id);selected.Add(e.Id);}
  bool changed;
  do {changed=false;foreach(var e in entries)if(roots.Contains(e.Parent)&&roots.Add(e.Id)){selected.Add(e.Id);changed=true;}}while(changed);
  // The UI process itself does not launch arbitrary programs. Its helpers are owned.
  return selected;
 }
 string configurationPath,configuredEditor;
 internal Reading Sample(int runtime,string configuration=null,bool includeManagedRuntimes=true) {
  if(configurationPath!=configuration) {
   configurationPath=configuration;configuredEditor=null;
   try {if(configuration!=null)configuredEditor=System.Text.Json.Nodes.JsonNode.Parse(System.IO.File.ReadAllText(configuration))?["global"]?["studioBridge"]?["editorPath"]?.ToString();}
   catch(Exception e)when(e is System.IO.IOException or UnauthorizedAccessException or System.Text.Json.JsonException){}
  }
  long now=Stopwatch.GetTimestamp();
  var entries=Inventory();
  var runtimeRoots=new HashSet<int>();if(runtime>0)runtimeRoots.Add(runtime);
  var editorImages=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  if(configuredEditor!=null)editorImages.Add(configuredEditor);
  if(includeManagedRuntimes)foreach(var entry in entries.Where(e=>e.Name.Equals("PieMenu.exe",StringComparison.OrdinalIgnoreCase))) {
   try {
    using var p=Process.GetProcessById(entry.Id);using var self=Process.GetCurrentProcess();if(p.SessionId!=self.SessionId)continue;
    string directory=System.IO.Path.GetDirectoryName(p.MainModule?.FileName??"");
    if(!Guid.TryParseExact(System.IO.Path.GetFileName(directory),"N",out _)||!string.Equals(System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(directory)),"runtime",StringComparison.OrdinalIgnoreCase))continue;
    var path=System.IO.Path.Combine(directory,"AHPSettings.json");
    var bridge=System.Text.Json.Nodes.JsonNode.Parse(System.IO.File.ReadAllText(path))?["global"]?["studioBridge"];
    string editor=bridge?["editorPath"]?.ToString();
    if(string.IsNullOrWhiteSpace(editor))continue;
    runtimeRoots.Add(entry.Id);editorImages.Add(editor);
   }catch(Exception e)when(e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or System.IO.IOException or UnauthorizedAccessException or System.Text.Json.JsonException){}
  }
  var retained=new List<int>();
  foreach(var item in owned.ToArray()) {
   if(runtimeRoots.Contains(item.Key)){owned.Remove(item.Key);continue;}
   try {using var p=Process.GetProcessById(item.Key);if(p.StartTime.ToUniversalTime().Ticks==item.Value)retained.Add(item.Key);else owned.Remove(item.Key);}
   catch(Exception e)when(e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception){owned.Remove(item.Key);}
  }
  // A translator worker may have been launched before this Studio attached.
  foreach(var entry in entries.Where(e=>e.Name.Equals("Studio.exe",StringComparison.OrdinalIgnoreCase)&&e.Id!=Environment.ProcessId)) {
   try {using var p=Process.GetProcessById(entry.Id);
    var image=p.MainModule?.FileName;
    if(string.Equals(image,Environment.ProcessPath,StringComparison.OrdinalIgnoreCase)||image!=null&&editorImages.Contains(image))retained.Add(entry.Id);
   }catch(Exception e)when(e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception){}
  }
  retained.AddRange(entries.Where(e=>runtimeRoots.Contains(e.Parent)&&e.Name.Equals("Studio.exe",StringComparison.OrdinalIgnoreCase)).Select(e=>e.Id));
  var selected=SelectProcesses(entries,Environment.ProcessId,runtime,retained);selected.UnionWith(runtimeRoots);
  double cpu=0;long memory=0;int count=0;bool measured=false,partial=false;
  var groupCpu=new double[3];var groupMemory=new long[3];var groupCount=new int[3];var groupMeasured=new bool[3];
  foreach(int id in selected) {
   try {
    using var p=Process.GetProcessById(id);long start=p.StartTime.ToUniversalTime().Ticks;
    var time=p.TotalProcessorTime;long working=p.WorkingSet64;memory+=working;count++;
    int group=id==Environment.ProcessId?0:runtimeRoots.Contains(id)?1:2;groupMemory[group]+=working;groupCount[group]++;
    if(previous.TryGetValue(id,out var old)&&old.Start==start) {
     double elapsed=Stopwatch.GetElapsedTime(old.Tick,now).TotalSeconds;
     if(elapsed>0){double value=Math.Max(0,(time-old.Cpu).TotalSeconds)/elapsed*100/Environment.ProcessorCount;cpu+=value;groupCpu[group]+=value;groupMeasured[group]=true;measured=true;}
    }
    previous[id]=(start,time,now);
    // Runtime is not a root for user-launched applications.
    if(!runtimeRoots.Contains(id))owned[id]=start;
   }catch(Exception e)when(e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception){partial=true;}
  }
  foreach(int id in previous.Keys.Except(selected).ToArray())previous.Remove(id);
  Group ReadGroup(int index)=>new(groupMeasured[index]?Math.Clamp(groupCpu[index],0,100):null,groupMemory[index],groupCount[index]);
  return Current=new(measured?Math.Clamp(cpu,0,100):null,memory,count,partial){Studio=ReadGroup(0),Runtime=ReadGroup(1),Modules=ReadGroup(2)};
 }
 static List<Entry> Inventory() {
  var result=new List<Entry>();IntPtr snapshot=CreateToolhelp32Snapshot(2,0);
  if(snapshot==new IntPtr(-1))return result;
  try {
   var entry=new ProcessEntry{Size=(uint)Marshal.SizeOf<ProcessEntry>()};
   if(Process32First(snapshot,ref entry))do{result.Add(new((int)entry.Id,(int)entry.Parent,entry.Name));}while(Process32Next(snapshot,ref entry));
  }finally{CloseHandle(snapshot);}
  return result;
 }
 [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
 struct ProcessEntry {public uint Size,Usage,Id;public UIntPtr Heap;public uint Module,Threads,Parent;public int Priority;public uint Flags;[MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)]public string Name;}
 [DllImport("kernel32.dll")]static extern IntPtr CreateToolhelp32Snapshot(uint flags,uint pid);
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,EntryPoint="Process32FirstW")]static extern bool Process32First(IntPtr snapshot,ref ProcessEntry entry);
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,EntryPoint="Process32NextW")]static extern bool Process32Next(IntPtr snapshot,ref ProcessEntry entry);
 [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr handle);
}
