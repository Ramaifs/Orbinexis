using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;
namespace Studio;

public sealed partial class StudioWindow {
 delegate IntPtr KeyboardHook(int code,IntPtr message,IntPtr data);
 KeyboardHook recordingCallback;IntPtr recordingHook;int recordingEpoch;
 readonly HashSet<int> recordingModifiers=new();
 void StartRecordingHook(){StopRecordingHook();recordingModifiers.Clear();foreach(int vk in new[]{0xA0,0xA1,0xA2,0xA3,0xA4,0xA5,0x5B,0x5C})if((RecordingAsyncKeyState(vk)&0x8000)!=0)recordingModifiers.Add(vk);recordingCallback=RecordingHookMessage;recordingHook=SetRecordingHook(13,recordingCallback,GetRecordingModule(null),0);if(recordingHook==IntPtr.Zero)throw new Win32Exception(Marshal.GetLastWin32Error(),"Не удалось начать запись клавиш.");}
 void StopRecordingHook(){recordingEpoch++;if(recordingHook!=IntPtr.Zero){UnhookRecording(recordingHook);recordingHook=IntPtr.Zero;}recordingCallback=null;}
 IntPtr RecordingHookMessage(int code,IntPtr message,IntPtr data){if(code<0||!capturingHotkey||RecordingForeground()!=new WindowInteropHelper(this).Handle)return NextRecordingHook(IntPtr.Zero,code,message,data);int msg=message.ToInt32();if(msg is not (0x100 or 0x104 or 0x101 or 0x105))return NextRecordingHook(IntPtr.Zero,code,message,data);
  int vk=Marshal.ReadInt32(data),scan=Marshal.ReadInt32(data,4);bool down=msg is 0x100 or 0x104;
  if(vk==0xE5&&scan!=0)vk=(int)MapRecordingScanCode((uint)scan,1);
  bool modifier=vk is 0xA0 or 0xA1 or 0xA2 or 0xA3 or 0xA4 or 0xA5 or 0x5B or 0x5C;
  if(modifier){if(down)recordingModifiers.Add(vk);else recordingModifiers.Remove(vk);}
  var mods=ModifierKeys.None;if(recordingModifiers.Overlaps(new[]{0xA2,0xA3}))mods|=ModifierKeys.Control;if(recordingModifiers.Overlaps(new[]{0xA4,0xA5}))mods|=ModifierKeys.Alt;if(recordingModifiers.Overlaps(new[]{0xA0,0xA1}))mods|=ModifierKeys.Shift;if(recordingModifiers.Overlaps(new[]{0x5B,0x5C}))mods|=ModifierKeys.Windows;
  int epoch=recordingEpoch;var key=KeyInterop.KeyFromVirtualKey(vk);if(down||modifier)Dispatcher.BeginInvoke(new Action(()=>{if(capturingHotkey&&recordingEpoch==epoch)AcceptRecordingKey(down?key:Key.None,mods);}));
  return new IntPtr(1);
 }
 [DllImport("user32.dll",EntryPoint="SetWindowsHookExW",SetLastError=true)]static extern IntPtr SetRecordingHook(int type,KeyboardHook callback,IntPtr module,uint thread);
 [DllImport("user32.dll",EntryPoint="UnhookWindowsHookEx")]static extern bool UnhookRecording(IntPtr hook);
 [DllImport("user32.dll",EntryPoint="CallNextHookEx")]static extern IntPtr NextRecordingHook(IntPtr hook,int code,IntPtr message,IntPtr data);
 [DllImport("kernel32.dll",EntryPoint="GetModuleHandleW",CharSet=CharSet.Unicode)]static extern IntPtr GetRecordingModule(string name);
 [DllImport("user32.dll",EntryPoint="GetAsyncKeyState")]static extern short RecordingAsyncKeyState(int key);
 [DllImport("user32.dll",EntryPoint="GetForegroundWindow")]static extern IntPtr RecordingForeground();
}
