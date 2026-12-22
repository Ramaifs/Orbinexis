using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using System.Windows.Input;

namespace Studio;

public static class SystemHotkeyCheck {
 public static IEnumerable<string> Check(JsonObject settings) {
  var profiles=SettingsDocument.Array(ProfileRules.Materialize(settings),"appProfiles");
  var keys=profiles.Where(ProfileRules.Enabled).SelectMany(p=>SettingsDocument.Array(p,"pieKeys"))
   .Where(ProfileRules.Enabled).Select(k=>k["hotkey"].ToString()).Distinct(StringComparer.OrdinalIgnoreCase);
  foreach(string key in keys) {
   if(!TryParse(key,out uint modifiers,out uint virtualKey)) {
    yield return $"{HotkeyText.Display(key)} · проверяется движком AutoHotkey при запуске";
    continue;
   }
   const int probeId=0x5C71;
   bool available=RegisterHotKey(IntPtr.Zero,probeId,modifiers|0x4000,virtualKey);
   if(available)UnregisterHotKey(IntPtr.Zero,probeId);
   yield return $"{HotkeyText.Display(key)} · "+(available?"Windows разрешила регистрацию":"Windows не разрешила регистрацию");
  }
 }
 public static bool TryParse(string hotkey,out uint modifiers,out uint virtualKey) {
  modifiers=virtualKey=0;
  if(hotkey.IndexOfAny(new[]{'<','>','*','~','$','&',' '})>=0)return false;
  int index=0;
  while(index<hotkey.Length) {
   uint flag=hotkey[index] switch{'!'=>1u,'^'=>2u,'+'=>4u,'#'=>8u,_=>0u};
   if(flag==0)break;
   modifiers|=flag;index++;
  }
  string key=hotkey[index..];
  if(key.Length==1&&char.IsAsciiDigit(key[0])){virtualKey=key[0];return true;}
  key=key.ToLowerInvariant() switch{"esc"=>"Escape","backspace"=>"Back","enter"=>"Return","pgup"=>"PageUp","pgdn"=>"PageDown",_=>key};
  if(!Enum.TryParse<Key>(key,true,out var known))return false;
  virtualKey=(uint)KeyInterop.VirtualKeyFromKey(known);return virtualKey>0;
 }
 [DllImport("user32.dll")] [return:MarshalAs(UnmanagedType.Bool)] static extern bool RegisterHotKey(IntPtr window,int id,uint modifiers,uint key);
 [DllImport("user32.dll")] [return:MarshalAs(UnmanagedType.Bool)] static extern bool UnregisterHotKey(IntPtr window,int id);
}
