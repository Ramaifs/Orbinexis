using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using Microsoft.Win32;
namespace Studio;

public static class HotkeyCapture {
 public static string Format(Key key,ModifierKeys modifiers) {
  if(key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin or Key.None)return null;
  var prefix=(modifiers.HasFlag(ModifierKeys.Control)?"^":"")+(modifiers.HasFlag(ModifierKeys.Alt)?"!":"")+(modifiers.HasFlag(ModifierKeys.Shift)?"+":"")+(modifiers.HasFlag(ModifierKeys.Windows)?"#":"");
  var name=key switch{Key.Return=>"Enter",Key.Escape=>"Esc",Key.Space=>"Space",Key.Back=>"Backspace",_=>key>=Key.A&&key<=Key.Z?key.ToString().ToLowerInvariant():key>=Key.D0&&key<=Key.D9?((int)key-(int)Key.D0).ToString():key>=Key.F1&&key<=Key.F24?key.ToString():"vk"+KeyInterop.VirtualKeyFromKey(key).ToString("X2")};
  return prefix+name;
 }
}
public sealed partial class StudioWindow {
 void InitializeHotkeyCapture() {
  hotkey.IsReadOnly=true;InputMethod.SetIsInputMethodEnabled(hotkey,false);
  ComponentDispatcher.ThreadFilterMessage+=FilterRecordingMessage;
  Closed+=(_,_)=>{ComponentDispatcher.ThreadFilterMessage-=FilterRecordingMessage;StopRecordingHook();if(capturingHotkey){capturingHotkey=false;runtime.PauseForRecording(false);}};
  Deactivated+=(_,_)=>{if(capturingHotkey){hotkey.Text=HotkeyText.Display(hotkeyBeforeCapture);FinishCapture();status.Text="Запись сочетания отменена при смене окна.";}};
 }
 void BeginHotkeyCapture(){if(document==null)return;EndTextEdit();runtime.PauseForRecording(true);capturingHotkey=true;hotkeyBeforeCapture=menus.Current?.Key["hotkey"]?.ToString()??"";try{StartRecordingHook();}catch{capturingHotkey=false;runtime.PauseForRecording(false);throw;}captureKey.Content="Нажмите сочетание · Esc отменяет";hotkey.Text="";hotkey.Focus();status.Text="Нажмите горячую клавишу для открытия меню.";}
 void CaptureHotkey(System.Windows.Input.KeyEventArgs e) {
  e.Handled=true;var key=e.Key switch{Key.System=>e.SystemKey,Key.ImeProcessed=>e.ImeProcessedKey,Key.DeadCharProcessed=>e.DeadCharProcessedKey,_=>e.Key};AcceptRecordingKey(key,Keyboard.Modifiers);
 }
 void FilterRecordingMessage(ref MSG message,ref bool handled) {
  if(!capturingHotkey||message.hwnd!=new WindowInteropHelper(this).Handle)return;
  if(message.message is not (0x100 or 0x104 or 0x101 or 0x105))return;
  handled=true;if(message.message is 0x101 or 0x105)return;
  var modifiers=ModifierKeys.None;if((GetRecordingKeyState(0x11)&0x8000)!=0)modifiers|=ModifierKeys.Control;if((GetRecordingKeyState(0x12)&0x8000)!=0)modifiers|=ModifierKeys.Alt;if((GetRecordingKeyState(0x10)&0x8000)!=0)modifiers|=ModifierKeys.Shift;if((GetRecordingKeyState(0x5B)&0x8000)!=0||(GetRecordingKeyState(0x5C)&0x8000)!=0)modifiers|=ModifierKeys.Windows;
  int virtualKey=message.wParam.ToInt32();if(virtualKey==0xE5){uint scan=(uint)((message.lParam.ToInt64()>>16)&0xFF);if(scan!=0)virtualKey=(int)MapRecordingScanCode(scan,1);}
  AcceptRecordingKey(KeyInterop.KeyFromVirtualKey(virtualKey),modifiers);
 }
 void AcceptRecordingKey(Key key,ModifierKeys modifiers) {
  if(key==Key.Escape){hotkey.Text=HotkeyText.Display(hotkeyBeforeCapture);FinishCapture();status.Text="Запись сочетания отменена.";return;}
  var value=HotkeyCapture.Format(key,modifiers);if(value==null){hotkey.Text=HotkeyText.Display((modifiers.HasFlag(ModifierKeys.Control)?"^":"")+(modifiers.HasFlag(ModifierKeys.Alt)?"!":"")+(modifiers.HasFlag(ModifierKeys.Shift)?"+":"")+(modifiers.HasFlag(ModifierKeys.Windows)?"#":""));return;}if(menus.Current==null)return;
  EndTextEdit();menus.Current.Key["hotkey"]=value;hotkey.Text=HotkeyText.Display(value);MarkDirty();RefreshHotkeyCaption();FinishCapture();status.Text="Сочетание записано. Сохраните проект и перезапустите меню.";
 }
 void RefreshHotkeyCaption(){if(document==null)return;int menu=menus.SelectedIndex,sector=sectors.SelectedIndex;Load(document,false);menus.SelectedIndex=Math.Clamp(menu,0,menus.MenuCount-1);SelectMenu();sectors.SelectedIndex=Math.Clamp(sector,0,sectors.Items.Count-1);dirty=document.Envelope.ToJsonString()!=savedState;QueueRecovery();Title="Orbinexis Studio"+(dirty?" *":"");RefreshShellSessionState();}
 void FinishCapture(){capturingHotkey=false;StopRecordingHook();captureKey.Content="Записать сочетание";runtime.PauseForRecording(false);label.Focus();}
 [DllImport("user32.dll",EntryPoint="GetKeyState")]static extern short GetRecordingKeyState(int key);
 [DllImport("user32.dll",EntryPoint="MapVirtualKeyW")]static extern uint MapRecordingScanCode(uint code,uint mode);
 void BrowseArgument() {
  if(sectors.SelectedItem is not Sector selected)return;var code=selected.Node["function"]?.ToString();
  if(code=="openFolder"){var folder=new OpenFolderDialog{Title="Выберите папку"};if(StudioPathPicker.Pick(folder,this)==true){argument.Text=folder.FolderName;EndTextEdit();}}
  else {var file=new OpenFileDialog{Title="Выберите приложение",Filter="Приложения|*.exe"};if(StudioPathPicker.Pick(file,this)==true){argument.Text=file.FileName;EndTextEdit();}}
 }
 void ConfigureActionEditor(string code,JsonObject parameters) {
  browseArgument.Visibility=code is "switchApplication" or "launchApplication" or "openFolder"?Visibility.Visible:Visibility.Collapsed;
  submenuTarget.Visibility=code=="submenu"?Visibility.Visible:Visibility.Collapsed;
  if(code=="submenu"&&menus.Current is MenuChoice choice){submenuTarget.ItemsSource=MenuNavigator.ForKey(choice.Key,choice.ProfileName).Select((m,i)=>new SubmenuChoice(i,m.Name)).ToList();submenuTarget.SelectedIndex=parameters["pieMenuNumber"]?.GetValue<int>()??0;}
  if(code is "none" or "submenu")argument.Visibility=Visibility.Collapsed;
  ConfigureAutomationEditor(code,parameters);
 }
}
