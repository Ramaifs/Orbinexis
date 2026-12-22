using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Text;

namespace Studio;

internal sealed record TranslatorInput(AutomationElement Element,IntPtr Window,string Text,string Value,int Offset,Rect Anchor,bool Selection) {
 internal const int Limit=4000;
 internal const string FilterBlacklist="blacklist";
 internal const string FilterWhitelist="whitelist";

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
   return new(element,window,autoText,value,value!=null?0:-1,rect,false);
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
  return new(element,window,content,value,index,rect,true);
 }

 internal bool CanReplace=>Element!=null&&Value!=null&&Offset>=0;
 internal bool Matches(TranslatorInput current)=>current!=null&&Window==current.Window&&Element!=null&&Element.Equals(current.Element)&&
  Text==current.Text&&Value==current.Value&&Offset==current.Offset;
 internal bool Replace(string result,HashSet<string> allowed)=>Replace(result,FilterWhitelist,allowed,null);
 internal bool Replace(string result,string filterMode,HashSet<string> allowed,HashSet<string> excluded) {
  if(!CanReplace||!Matches(Capture(Selection,filterMode,allowed,excluded))||GetForegroundWindow()!=Window||
     !Element.TryGetCurrentPattern(ValuePattern.Pattern,out var target))return false;
  ((ValuePattern)target).SetValue(Value.Remove(Offset,Text.Length).Insert(Offset,result));
  return true;
 }
 [DllImport("user32.dll")]internal static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr window,out uint process);
}
