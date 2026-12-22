using System.Runtime.InteropServices;
namespace Studio;
internal sealed class SystemResourceMonitor {
 internal sealed record Reading(double? Cpu,double? MemoryPercent,ulong MemoryUsed,ulong MemoryTotal,bool ProcessorGroupOnly);
 (ulong Idle,ulong Kernel,ulong User)? previous;
 internal Reading Sample() {
  double? cpu=null;
  if(GetSystemTimes(out ulong idle,out ulong kernel,out ulong user)) {
   if(previous is {} old&&kernel>=old.Kernel&&user>=old.User&&idle>=old.Idle) {
    ulong elapsed=kernel-old.Kernel+user-old.User,rest=idle-old.Idle;
    if(elapsed>0)cpu=Math.Clamp(100d*(elapsed-Math.Min(elapsed,rest))/elapsed,0,100);
   }
   previous=(idle,kernel,user);
  }
  var memory=new MemoryStatus{Length=(uint)Marshal.SizeOf<MemoryStatus>()};
  bool available=GlobalMemoryStatusEx(ref memory);
  return new(cpu,available?memory.Load:null,available?memory.TotalPhysical-memory.AvailablePhysical:0,available?memory.TotalPhysical:0,Environment.ProcessorCount>64);
 }
 [StructLayout(LayoutKind.Sequential)]struct MemoryStatus {
  public uint Length,Load;
  public ulong TotalPhysical,AvailablePhysical,TotalPageFile,AvailablePageFile,TotalVirtual,AvailableVirtual,AvailableExtendedVirtual;
 }
 [DllImport("kernel32.dll",SetLastError=true)]static extern bool GetSystemTimes(out ulong idle,out ulong kernel,out ulong user);
 [DllImport("kernel32.dll",SetLastError=true)]static extern bool GlobalMemoryStatusEx(ref MemoryStatus memory);
}
