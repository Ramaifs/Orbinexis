using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Text;

namespace Studio;

internal sealed record TranslatorInput(AutomationElement Element,IntPtr Window,string Text,string Value,int Offset,Rect Anchor,bool Selection,bool UsePasteReplace=false) {
 internal const int Limit=4000;
 internal const string FilterBlacklist="blacklist";
 internal const string FilterWhitelist="whitelist";

 static readonly HashSet<string> RichEditorProcesses=new(StringComparer.OrdinalIgnoreCase) {
  "discord","discordptb","discordcanary","vesktop","telegram","slack","teams","ms-teams",
  "chrome","msedge","firefox","opera","brave","vivaldi","yandex","browser","arc",
  "code","cursor","windsurf","notion","obsidian","whatsapp","viber","element","signal"
 };

 internal static bool IsRichEditorClassOrProcess(string className,string processName) {
  if(!string.IsNullOrWhiteSpace(className)&&(
   className.StartsWith("Chrome_WidgetWin",StringComparison.OrdinalIgnoreCase)||
   className.Equals("MozillaWindowClass",StringComparison.OrdinalIgnoreCase)||
   className.Equals("Electron_WidgetWin_1",StringComparison.OrdinalIgnoreCase)))
   return true;
  if(string.IsNullOrWhiteSpace(processName))return false;
  string bare=processName.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)?processName[..^4]:processName;
  return RichEditorProcesses.Contains(bare);
 }

 static bool ShouldUsePasteReplace(IntPtr window,AutomationElement element) {
  try {
   if(element.Current.ControlType==ControlType.Document)return true;
   var sb=new StringBuilder(128);
   string cls=GetClassName(window,sb,sb.Capacity)>0?sb.ToString():"";
   string procName="";
   try {
    using var p=Process.GetProcessById(element.Current.ProcessId);
    procName=p.ProcessName;
   }catch{}
   return IsRichEditorClassOrProcess(cls,procName);
  }catch {
   return false;
  }
 }

 static bool IsEditableElement(AutomationElement element) {
  var type=element.Current.ControlType;
  if(element.TryGetCurrentPattern(ValuePattern.Pattern,out var value)) {
   if(!((ValuePattern)value).Current.IsReadOnly)return type==ControlType.Edit||type==ControlType.Document;
   return false;
  }
  if(type==ControlType.Edit&&element.TryGetCurrentPattern(TextPattern.Pattern,out _))
   return element.Current.IsKeyboardFocusable;
  return false;
 }

 internal static bool IsExpected(Exception error)=>error is ElementNotAvailableException or InvalidOperationException or
  ArgumentException or COMException or System.ComponentModel.Win32Exception or UnauthorizedAccessException;

 internal static bool Usable(AutomationElement element) {
  if(element==null||element.Current.ProcessId==Environment.ProcessId||!element.Current.IsEnabled)return false;
  for(int depth=0;element!=null;depth++,element=TreeWalker.RawViewWalker.GetParent(element)) {
   if(depth==64)return false;
   if(element.Current.IsPassword)return false;
  }
  return true;
 }

 internal static bool IsProcessWatchable(string processName,string filterMode,HashSet<string> allowed,HashSet<string> excluded) {
  if(string.IsNullOrWhiteSpace(processName))return false;
  string exe=processName.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)?processName:processName+".exe";
  string bare=processName.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)?processName[..^4]:processName;
  if(string.Equals(filterMode,FilterBlacklist,StringComparison.OrdinalIgnoreCase)) {
   if(excluded==null||excluded.Count==0)return true;
   return !excluded.Contains(bare)&&!excluded.Contains(exe);
  }
  if(allowed==null||allowed.Count==0)return false;
  return allowed.Contains(bare)||allowed.Contains(exe);
 }

 internal static bool Watchable(AutomationElement element,HashSet<string> allowed)=>
  Watchable(element,FilterWhitelist,allowed,null);

 internal static bool Watchable(AutomationElement element,string filterMode,HashSet<string> allowed,HashSet<string> excluded) {
  if(!Usable(element))return false;
  var type=element.Current.ControlType;
  bool editable=false;
  if(element.TryGetCurrentPattern(ValuePattern.Pattern,out var value)) {
   if(!((ValuePattern)value).Current.IsReadOnly)editable=type==ControlType.Edit||type==ControlType.Document;
  }else if((type==ControlType.Edit||type==ControlType.Document)&&element.TryGetCurrentPattern(TextPattern.Pattern,out _)) {
   editable=element.Current.IsKeyboardFocusable;
  }
  if(!editable)return false;
  using var process=Process.GetProcessById(element.Current.ProcessId);
  return IsProcessWatchable(process.ProcessName,filterMode,allowed,excluded);
 }

 internal static TranslatorInput Capture(bool selection,HashSet<string> allowed)=>
  Capture(selection,FilterWhitelist,allowed,null);

 internal static TranslatorInput Capture(bool selection,string filterMode,HashSet<string> allowed,HashSet<string> excluded) {
  var window=GetForegroundWindow();
  var element=AutomationElement.FocusedElement;
  if(window==IntPtr.Zero||!Usable(element)||(!selection&&!Watchable(element,filterMode,allowed,excluded)))return null;
  if(GetWindowThreadProcessId(window,out uint process)==0||process!=element.Current.ProcessId)return null;
  var rect=element.Current.BoundingRectangle;
  string value=null;
  if(element.TryGetCurrentPattern(ValuePattern.Pattern,out var writable)) {
   var current=((ValuePattern)writable).Current;
   if(!current.IsReadOnly&&current.Value is {Length:<=Limit} valid)value=valid;
  }
  TextPattern pattern=element.TryGetCurrentPattern(TextPattern.Pattern,out var text)?(TextPattern)text:null;
  var ranges=pattern?.GetSelection();
  var range=ranges?.Length==1?ranges[0]:null;
  var bounds=range?.GetBoundingRectangles().LastOrDefault()??Rect.Empty;
  if(!bounds.IsEmpty&&bounds.Width>0&&bounds.Height>0)rect=bounds;
  if(!selection) {
   if((range?.GetText(1).Length??0)>0)return null;
   string autoText=value;
   if(string.IsNullOrWhiteSpace(autoText)&&pattern!=null) {
    string docText=pattern.DocumentRange.GetText(Limit+1);
    if(!string.IsNullOrWhiteSpace(docText)&&docText.Length<=Limit)autoText=docText.TrimEnd('\r','\n');
   }
   if(string.IsNullOrWhiteSpace(autoText))return null;
   bool pasteReplace=ShouldUsePasteReplace(window,element)||value==null;
   return new(element,window,autoText,value,value!=null?0:-1,rect,false,pasteReplace);
  }
  var content=range?.GetText(Limit+1);
  if(string.IsNullOrWhiteSpace(content)||content.Length>Limit)return null;
  int index=-1;
  if(value!=null&&string.Equals(pattern.DocumentRange.GetText(Limit+1),value,StringComparison.Ordinal)) {
   var before=pattern.DocumentRange.Clone();
   before.MoveEndpointByRange(TextPatternRangeEndpoint.End,range,TextPatternRangeEndpoint.Start);
   index=before.GetText(Limit+1).Length;
   if(index+content.Length>value.Length||!value.AsSpan(index,content.Length).SequenceEqual(content))index=-1;
  }
  bool editable=IsEditableElement(element);
  bool usePaste=editable&&(ShouldUsePasteReplace(window,element)||index<0);
  return new(element,window,content,value,index,rect,true,usePaste);
 }

 internal bool CanReplace=>Element!=null&&(UsePasteReplace||(Value!=null&&Offset>=0));
 internal bool Matches(TranslatorInput current) {
  if(current==null||Window!=current.Window||Element==null||current.Element==null)return false;
  if(Text!=current.Text||Selection!=current.Selection)return false;
  if(UsePasteReplace) {
   if(Element.Equals(current.Element))return true;
   try {
    return Element.Current.ProcessId==current.Element.Current.ProcessId&&
     Element.Current.ControlType==current.Element.Current.ControlType;
   }catch {return false;}
  }
  return Element.Equals(current.Element)&&Value==current.Value&&Offset==current.Offset;
 }
 internal bool Replace(string result,HashSet<string> allowed)=>Replace(result,FilterWhitelist,allowed,null);
 internal bool Replace(string result,string filterMode,HashSet<string> allowed,HashSet<string> excluded) {
  if(!CanReplace||GetForegroundWindow()!=Window)return false;
  var latest=Capture(Selection,filterMode,allowed,excluded);
  if(!Matches(latest))return false;
  if(UsePasteReplace)return ReplaceViaClipboardPaste(result,!Selection);
  if(!Element.TryGetCurrentPattern(ValuePattern.Pattern,out var target))return false;
  ((ValuePattern)target).SetValue(Value.Remove(Offset,Text.Length).Insert(Offset,result));
  return true;
 }

 static bool ReplaceViaClipboardPaste(string text,bool selectAll) {
  string previous=TryGetClipboardUnicodeText();
  if(!TrySetClipboardUnicodeText(text))return false;
  if(selectAll) {
   SendCtrlChord(0x41); // Ctrl + A
   Thread.Sleep(25);
  }
  SendCtrlChord(0x56); // Ctrl + V
  if(previous!=null) {
   _=Task.Run(async ()=>{
    await Task.Delay(180).ConfigureAwait(false);
    if(string.Equals(TryGetClipboardUnicodeText(),text,StringComparison.Ordinal))
     TrySetClipboardUnicodeText(previous);
   });
  }
  return true;
 }

 static void SendCtrlChord(ushort vk) {
  const ushort VK_CONTROL=0x11;
  const uint KEYEVENTF_KEYUP=0x0002;
  var inputs=new NativeInput[4];
  inputs[0]=new NativeInput{Type=1,Data=new InputUnion{Ki=new KeybdInput{Vk=VK_CONTROL}}};
  inputs[1]=new NativeInput{Type=1,Data=new InputUnion{Ki=new KeybdInput{Vk=vk}}};
  inputs[2]=new NativeInput{Type=1,Data=new InputUnion{Ki=new KeybdInput{Vk=vk,Flags=KEYEVENTF_KEYUP}}};
  inputs[3]=new NativeInput{Type=1,Data=new InputUnion{Ki=new KeybdInput{Vk=VK_CONTROL,Flags=KEYEVENTF_KEYUP}}};
  SendInput((uint)inputs.Length,inputs,Marshal.SizeOf<NativeInput>());
 }

 static string TryGetClipboardUnicodeText() {
  const uint CF_UNICODETEXT=13;
  for(int attempt=0;attempt<4;attempt++) {
   if(!OpenClipboard(IntPtr.Zero)){Thread.Sleep(10);continue;}
   try {
    if(!IsClipboardFormatAvailable(CF_UNICODETEXT))return null;
    IntPtr handle=GetClipboardData(CF_UNICODETEXT);
    if(handle==IntPtr.Zero)return null;
    IntPtr ptr=GlobalLock(handle);
    if(ptr==IntPtr.Zero)return null;
    try{return Marshal.PtrToStringUni(ptr);}
    finally{GlobalUnlock(handle);}
   }finally{CloseClipboard();}
  }
  return null;
 }

 static bool TrySetClipboardUnicodeText(string text) {
  const uint CF_UNICODETEXT=13;
  const uint GMEM_MOVEABLE=0x0002;
  for(int attempt=0;attempt<6;attempt++) {
   if(!OpenClipboard(IntPtr.Zero)){Thread.Sleep(12);continue;}
   try {
    EmptyClipboard();
    int bytes=(text.Length+1)*2;
    IntPtr hGlobal=GlobalAlloc(GMEM_MOVEABLE,(UIntPtr)bytes);
    if(hGlobal==IntPtr.Zero)return false;
    IntPtr ptr=GlobalLock(hGlobal);
    if(ptr==IntPtr.Zero){GlobalFree(hGlobal);return false;}
    try {
     Marshal.Copy(text.ToCharArray(),0,ptr,text.Length);
     Marshal.WriteInt16(ptr,text.Length*2,0);
    }finally{GlobalUnlock(hGlobal);}
    if(SetClipboardData(CF_UNICODETEXT,hGlobal)==IntPtr.Zero){GlobalFree(hGlobal);return false;}
    return true;
   }finally{CloseClipboard();}
  }
  return false;
 }

 internal static int NativeInputByteSize=>Marshal.SizeOf<NativeInput>();

 [StructLayout(LayoutKind.Sequential)]struct NativeInput{public uint Type;public InputUnion Data;}
 [StructLayout(LayoutKind.Explicit)]struct InputUnion{[FieldOffset(0)]public MouseInput Mi;[FieldOffset(0)]public KeybdInput Ki;}
 [StructLayout(LayoutKind.Sequential)]struct MouseInput{public int Dx,Dy;public uint MouseData,DwFlags,Time;public IntPtr ExtraInfo;}
 [StructLayout(LayoutKind.Sequential)]struct KeybdInput{public ushort Vk,Scan;public uint Flags,Time;public IntPtr ExtraInfo;}

 [DllImport("user32.dll")]internal static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr window,out uint process);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr window,StringBuilder name,int count);
 [DllImport("user32.dll",SetLastError=true)]static extern uint SendInput(uint nInputs,NativeInput[] pInputs,int cbSize);
 [DllImport("user32.dll",SetLastError=true)]static extern bool OpenClipboard(IntPtr hWndNewOwner);
 [DllImport("user32.dll",SetLastError=true)]static extern bool CloseClipboard();
 [DllImport("user32.dll",SetLastError=true)]static extern bool EmptyClipboard();
 [DllImport("user32.dll")]static extern bool IsClipboardFormatAvailable(uint format);
 [DllImport("user32.dll",SetLastError=true)]static extern IntPtr GetClipboardData(uint uFormat);
 [DllImport("user32.dll",SetLastError=true)]static extern IntPtr SetClipboardData(uint uFormat,IntPtr hMem);
 [DllImport("kernel32.dll",SetLastError=true)]static extern IntPtr GlobalAlloc(uint uFlags,UIntPtr dwBytes);
 [DllImport("kernel32.dll",SetLastError=true)]static extern IntPtr GlobalFree(IntPtr hMem);
 [DllImport("kernel32.dll",SetLastError=true)]static extern IntPtr GlobalLock(IntPtr hMem);
 [DllImport("kernel32.dll",SetLastError=true)]static extern bool GlobalUnlock(IntPtr hMem);
}
