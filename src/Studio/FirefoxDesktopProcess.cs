using System.Collections;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Studio;

internal sealed class FirefoxDesktopProcess : IDisposable {
 const uint DesktopAccess=0x1ff;
 const uint CreateSuspended=4;
 const uint CreateUnicodeEnvironment=0x400;
 const uint StartUseShowWindow=1;
 const uint KillOnJobClose=0x2000;
 const int BasicAccountingInformation=1;
 const int ExtendedLimitInformation=9;
 readonly DesktopHandle desktop;
 readonly SafeFileHandle job;
 readonly Process process;
 internal string Profile {get;}
 internal bool HasExited=>process.HasExited&&ActiveProcesses()==0;

 internal static string InputDesktopName() {
  using var desktop=OpenInputDesktop(0,false,1);
  if(desktop.IsInvalid)return null;
  var name=new StringBuilder(160);
  return GetUserObjectInformation(desktop,2,name,name.Capacity*sizeof(char),out _)?name.ToString():null;
 }

 FirefoxDesktopProcess(DesktopHandle desktop,SafeFileHandle job,Process process,string profile) {
  this.desktop=desktop;
  this.job=job;
  this.process=process;
  Profile=profile;
 }
 internal static FirefoxDesktopProcess Start(string executable,string family="firefox") {
  string name="OrbinexisTranslator-"+Guid.NewGuid().ToString("N");
  string profile=Directory.CreateTempSubdirectory("OrbinexisTranslator-").FullName;
  DesktopHandle desktop=null;
  SafeFileHandle job=null;
  Process process=null;
  try {
   desktop=CreateDesktop(name,IntPtr.Zero,IntPtr.Zero,0,DesktopAccess,IntPtr.Zero);
   if(desktop.IsInvalid)throw new Win32Exception();
   job=CreateJobObject(IntPtr.Zero,null);
   if(job.IsInvalid)throw new Win32Exception();
   var limits=new JobLimits{Basic=new BasicJobLimits{Flags=KillOnJobClose}};
   if(!SetInformationJobObject(job,ExtendedLimitInformation,ref limits,Marshal.SizeOf<JobLimits>()))throw new Win32Exception();
   // The window belongs to a different Win32 desktop from birth. It still renders there.
   var startup=new StartupInfo{Size=Marshal.SizeOf<StartupInfo>(),Desktop=@"WinSta0\"+name,Flags=StartUseShowWindow,Show=1};
   var arguments=new StringBuilder(family=="firefox"
    ?$"\"{executable}\" -wait-for-browser -no-remote -profile \"{profile}\" --remote-debugging-port 0 about:blank"
    :$"\"{executable}\" --user-data-dir=\"{profile}\" --remote-debugging-port=0 --no-first-run --no-default-browser-check --disable-background-networking --disable-sync --disable-extensions about:blank");
   string[] inheritedModes=["MOZ_REMOTE_ALLOW_SYSTEM_ACCESS","MOZ_HEADLESS","MOZ_MARIONETTE"];
   string environment=string.Join('\0',Environment.GetEnvironmentVariables().Cast<DictionaryEntry>()
    .Where(entry=>!inheritedModes.Contains((string)entry.Key,StringComparer.OrdinalIgnoreCase))
    .OrderBy(entry=>(string)entry.Key,StringComparer.OrdinalIgnoreCase)
    .Select(entry=>$"{entry.Key}={entry.Value}"))+"\0\0";
   var block=Marshal.StringToHGlobalUni(environment);
   ProcessInfo started;
   try {
    if(!CreateProcess(executable,arguments,IntPtr.Zero,IntPtr.Zero,false,CreateSuspended|CreateUnicodeEnvironment,block,
       Path.GetDirectoryName(executable),ref startup,out started))throw new Win32Exception();
   }finally{Marshal.FreeHGlobal(block);}
   using var nativeProcess=new SafeFileHandle(started.Process,true);
   using var nativeThread=new SafeFileHandle(started.Thread,true);
   try {
    if(!AssignProcessToJobObject(job,nativeProcess))throw new Win32Exception();
    process=Process.GetProcessById(started.ProcessId);
    if(ResumeThread(nativeThread)==uint.MaxValue)throw new Win32Exception();
   }catch {
    TerminateProcess(nativeProcess,1);
    throw;
   }
   return new(desktop,job,process,profile);
  }catch {
   job?.Dispose();
   process?.Dispose();
   desktop?.Dispose();
   RemoveProfile(profile);
   throw;
  }
 }
 public void Dispose() {
  if(!job.IsClosed&&!job.IsInvalid) {
   TerminateJobObject(job,0);
   var deadline=Stopwatch.StartNew();
   while(ActiveProcesses()>0&&deadline.ElapsedMilliseconds<2500)Thread.Sleep(50);
  }
  job.Dispose();
  desktop.Dispose();
  using(process)process.WaitForExit(1500);
  for(int attempt=0;attempt<5&&!RemoveProfile(Profile);attempt++)Thread.Sleep(80);
 }
 static bool RemoveProfile(string profile) {
  try {Directory.Delete(profile,true);return true;}
  catch(DirectoryNotFoundException){return true;}
  catch(Exception error)when(error is IOException or UnauthorizedAccessException){return false;}
 }
 uint ActiveProcesses() {
  if(job.IsClosed||job.IsInvalid)return 0;
  return QueryInformationJobObject(job,BasicAccountingInformation,out JobAccounting accounting,Marshal.SizeOf<JobAccounting>(),IntPtr.Zero)
   ?accounting.ActiveProcesses:0;
 }

 sealed class DesktopHandle : SafeHandleZeroOrMinusOneIsInvalid {
  public DesktopHandle():base(true){}
  protected override bool ReleaseHandle()=>CloseDesktop(handle);
 }
 [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
 struct StartupInfo {
  public int Size;
  public string Reserved,Desktop,Title;
  public uint X,Y,Width,Height,CharsX,CharsY,Fill,Flags;
  public ushort Show,ReservedSize;
  public IntPtr Buffer,Input,Output,Error;
 }
 [StructLayout(LayoutKind.Sequential)]
 struct ProcessInfo {public IntPtr Process,Thread;public int ProcessId,ThreadId;}
 [StructLayout(LayoutKind.Sequential)]
 struct BasicJobLimits {
  public long PerProcessTime,PerJobTime;
  public uint Flags;
  public UIntPtr MinWorkingSet,MaxWorkingSet;
  public uint ActiveProcesses;
  public UIntPtr Affinity;
  public uint Priority,Scheduling;
 }
 [StructLayout(LayoutKind.Sequential)]
 struct JobAccounting {
  public long TotalUserTime,TotalKernelTime,PeriodUserTime,PeriodKernelTime;
  public uint PageFaultCount,TotalProcesses,ActiveProcesses,TotalTerminatedProcesses;
 }
 [StructLayout(LayoutKind.Sequential)]
 struct JobLimits {
  public BasicJobLimits Basic;
  public ulong ReadOperations,WriteOperations,OtherOperations,ReadBytes,WriteBytes,OtherBytes;
  public UIntPtr ProcessMemory,JobMemory,PeakProcessMemory,PeakJobMemory;
 }
 [DllImport("user32.dll",EntryPoint="CreateDesktopW",CharSet=CharSet.Unicode,SetLastError=true)]
 static extern DesktopHandle CreateDesktop(string name,IntPtr device,IntPtr mode,uint flags,uint access,IntPtr security);
 [DllImport("user32.dll",SetLastError=true)]static extern DesktopHandle OpenInputDesktop(uint flags,bool inherit,uint access);
 [DllImport("user32.dll",EntryPoint="GetUserObjectInformationW",CharSet=CharSet.Unicode,SetLastError=true)]
 static extern bool GetUserObjectInformation(DesktopHandle handle,int index,StringBuilder buffer,int bytes,out int needed);
 [DllImport("user32.dll")]static extern bool CloseDesktop(IntPtr desktop);
 [DllImport("kernel32.dll",EntryPoint="CreateJobObjectW",CharSet=CharSet.Unicode,SetLastError=true)]
 static extern SafeFileHandle CreateJobObject(IntPtr security,string name);
 [DllImport("kernel32.dll",SetLastError=true)]
 static extern bool SetInformationJobObject(SafeFileHandle job,int info,ref JobLimits limits,int length);
 [DllImport("kernel32.dll",SetLastError=true)]
 static extern bool QueryInformationJobObject(SafeFileHandle job,int info,out JobAccounting accounting,int length,IntPtr returned);
 [DllImport("kernel32.dll",SetLastError=true)]
 static extern bool AssignProcessToJobObject(SafeFileHandle job,SafeFileHandle process);
 [DllImport("kernel32.dll",EntryPoint="CreateProcessW",CharSet=CharSet.Unicode,SetLastError=true)]
 static extern bool CreateProcess(string application,StringBuilder command,IntPtr processSecurity,IntPtr threadSecurity,bool inherit,
  uint flags,IntPtr environment,string workingDirectory,ref StartupInfo startup,out ProcessInfo process);
 [DllImport("kernel32.dll",SetLastError=true)]static extern uint ResumeThread(SafeFileHandle thread);
 [DllImport("kernel32.dll")]static extern bool TerminateProcess(SafeFileHandle process,uint exitCode);
 [DllImport("kernel32.dll",SetLastError=true)]static extern bool TerminateJobObject(SafeFileHandle job,uint exitCode);
}
