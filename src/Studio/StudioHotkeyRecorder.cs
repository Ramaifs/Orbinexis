using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Studio;

/// <summary>
/// Supports both simultaneous hotkey capture AND Kando-style sequential recording
/// (tap Ctrl, then Shift, then K — avoids Windows global shortcut interception).
/// </summary>
public sealed class StudioHotkeyRecorder : Border {
 readonly Button captureBtn=new(){Padding=new Thickness(14,8,14,8),MinHeight=36,FontWeight=FontWeights.SemiBold};
 readonly CheckBox sequentialToggle=new(){Content="Запись по одной клавише",FontSize=12,Margin=new Thickness(0,6,0,0)};
 readonly TextBlock hint=new(){FontSize=11.5,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,0)};
 readonly List<string> pendingMods=new();
 bool recording;
 internal bool Recording=>recording;
 string ahkValue="^space";

 public event Action<string> HotkeyChanged;
 public string Hotkey {
  get=>ahkValue;
  set {
   ahkValue=string.IsNullOrWhiteSpace(value)?"":ProfileRules.NormalizeHotkey(value);
   recording=false;
   pendingMods.Clear();
   RefreshText();
  }
 }

 public StudioHotkeyRecorder(string initialHotkey="^space",bool showExamples=true):this(initialHotkey,showExamples,false) {}
 internal StudioHotkeyRecorder(string initialHotkey,bool showExamples,bool optional) {
  ahkValue=string.IsNullOrWhiteSpace(initialHotkey)?(optional?"":"^space"):ProfileRules.NormalizeHotkey(initialHotkey);
  CornerRadius=new CornerRadius(11);
  BorderThickness=new Thickness(1);
  Padding=new Thickness(12,10,12,10);
  SetResourceReference(BackgroundProperty,"OrbitCanvas");
  SetResourceReference(BorderBrushProperty,"OrbitStroke");
  StudioTheme.UseSwitch(sequentialToggle);

  var stack=new StackPanel();
  var topRow=new DockPanel();
  var clearBtn=new Button{Content=optional?"Убрать":"Сбросить",Padding=new Thickness(10,6,10,6),Margin=new Thickness(8,0,0,0)};
  clearBtn.Click+=(_,_)=>{
   recording=false;pendingMods.Clear();
   Hotkey=optional?"":"^space";
   HotkeyChanged?.Invoke(ahkValue);
  };
  DockPanel.SetDock(clearBtn,Dock.Right);
  topRow.Children.Add(clearBtn);
  captureBtn.SetResourceReference(StyleProperty,"OrbitPrimaryButton");
  AutomationProperties.SetName(captureBtn,"Записать сочетание клавиш");
  topRow.Children.Add(captureBtn);
  stack.Children.Add(topRow);

  if(showExamples) {
   var presets=new WrapPanel{Margin=new Thickness(0,8,0,0)};
   foreach(var (code,label) in new[]{("^space","Ctrl + Space"),("!q","Alt + Q"),("!z","Alt + Z"),("^!f1","Ctrl + Alt + F1"),("f8","F8")}) {
    string c=code;
    var chip=new Button{Content=label,Padding=new Thickness(9,4,9,4),Margin=new Thickness(0,0,6,4),FontSize=12};
    chip.SetResourceReference(StyleProperty,"OrbitGhostButton");
    chip.Click+=(_,_)=>{
     recording=false;pendingMods.Clear();
     Hotkey=c;
     HotkeyChanged?.Invoke(ahkValue);
    };
    presets.Children.Add(chip);
   }
   stack.Children.Add(presets);
  }

  AutomationProperties.SetName(sequentialToggle,"Последовательная запись клавиш");
  stack.Children.Add(sequentialToggle);
  hint.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  stack.Children.Add(hint);
  Child=stack;

  captureBtn.Click+=(_,_)=>{
   recording=!recording;
   pendingMods.Clear();
   RefreshText();
   if(recording)captureBtn.Focus();
  };
  captureBtn.LostKeyboardFocus+=(_,_)=>{
   if(recording){recording=false;pendingMods.Clear();RefreshText();}
  };
  captureBtn.PreviewKeyDown+=OnCaptureKeyDown;
  sequentialToggle.Checked+=(_,_)=>RefreshText();
  sequentialToggle.Unchecked+=(_,_)=>{pendingMods.Clear();RefreshText();};
  RefreshText();
 }

 void OnCaptureKeyDown(object sender,KeyEventArgs e) {
  if(!recording)return;
  e.Handled=true;
  var key=e.Key==Key.System?e.SystemKey:e.Key;
  if(key==Key.Escape){recording=false;pendingMods.Clear();RefreshText();return;}

  bool isSeq=sequentialToggle.IsChecked==true;
  string modToken=key switch {
   Key.LeftCtrl or Key.RightCtrl=>"^",
   Key.LeftAlt or Key.RightAlt=>"!",
   Key.LeftShift or Key.RightShift=>"+",
   Key.LWin or Key.RWin=>"#",
   _=>null
  };
  if(modToken!=null) {
   if(isSeq) {
    if(!pendingMods.Contains(modToken))pendingMods.Add(modToken);
    RefreshText();
   }
   return;
  }

  string keyName=KeyToAhkToken(key);
  if(string.IsNullOrEmpty(keyName))return;

  string mods=isSeq
   ?string.Concat(pendingMods)
   :((Keyboard.Modifiers.HasFlag(ModifierKeys.Control)?"^":"")+
     (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)?"!":"")+
     (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)?"+":""));
  ahkValue=ProfileRules.NormalizeHotkey(mods+keyName);
  recording=false;
  pendingMods.Clear();
  RefreshText();
  HotkeyChanged?.Invoke(ahkValue);
 }

 void RefreshText() {
  if(!recording) {
   string disp=string.IsNullOrWhiteSpace(ahkValue)?"Не назначено":HotkeyText.Display(ahkValue);
   captureBtn.Content=disp;captureBtn.ToolTip="Нажмите для записи сочетания";
   hint.Text=sequentialToggle.IsChecked==true
    ?"Нажимайте клавиши по очереди (например, Ctrl → Shift → K), чтобы Windows не перехватывала системные комбинации."
    :"Нажмите на сочетание, чтобы изменить его.";
  } else if(sequentialToggle.IsChecked==true) {
   string queued=pendingMods.Count==0?"":string.Join(" + ",pendingMods.Select(m=>m switch{"^"=>"Ctrl","!"=>"Alt","+"=>"Shift","#"=>"Win",_=>m}))+" + ";
   captureBtn.Content=$"Запись: {queued}…";
   hint.Text="Сначала нажмите модификаторы по одному (Ctrl, Alt, Shift), затем основную клавишу.";
  } else {
   captureBtn.Content="Нажмите клавиши…";
   hint.Text="Удерживайте модификаторы и нажмите основную клавишу. Esc отменяет запись.";
  }
 }

 public static string KeyToAhkToken(Key key) {
  int vk=KeyInterop.VirtualKeyFromKey(key);
  return vk switch {
   0x14=>"capslock",0x90=>"numlock",0x91=>"scrolllock",0x13=>"pause",
   0x20=>"space",0x09=>"tab",0x2D=>"insert",0x2E=>"delete",0x24=>"home",0x23=>"end",0x21=>"pgup",0x22=>"pgdn",
   0x26=>"up",0x28=>"down",0x25=>"left",0x27=>"right",
   >=0x70 and <=0x87=>"f"+(vk-0x6F),
   >=0x41 and <=0x5A=>((char)(vk+32)).ToString(),
   >=0x30 and <=0x39=>((char)vk).ToString(),
   _=>null
  };
 }
}
