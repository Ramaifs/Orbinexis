using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
namespace Studio;

public sealed record MenuChoice(JsonObject Key,JsonObject Menu,string Name,string ProfileName,string KeyName);

public sealed class MenuNavigator : TreeView {
 readonly List<MenuChoice> choices=new();
 readonly List<TreeViewItem> leaves=new();
 int index=-1;bool rebuilding;
 public event EventHandler SelectionChanged;
 public MenuChoice Current=>index>=0&&index<choices.Count?choices[index]:null;
 public IReadOnlyList<MenuChoice> Choices=>choices;
 public int MenuCount=>choices.Count;
 public int SelectedIndex {
  get=>index;
  set {if(value<0||value>=choices.Count){index=-1;return;}index=value;leaves[value].IsSelected=true;leaves[value].BringIntoView();}
 }
 public MenuNavigator(){SetResourceReference(StyleProperty,typeof(TreeView));BorderThickness=new Thickness(0);ScrollViewer.SetHorizontalScrollBarVisibility(this,ScrollBarVisibility.Disabled);SelectedItemChanged+=(_,e)=>{if(rebuilding||e.NewValue is not TreeViewItem leaf||leaf.Tag is not int next)return;if(choices[next].Key!=Current?.Key||SettingsDocument.Array(choices[next].Key,"pieMenus").IndexOf(choices[next].Menu)==0)trail.Clear();index=next;SelectionChanged?.Invoke(this,EventArgs.Empty);};}
 readonly Stack<JsonObject> trail=new();
 public bool CanReturn=>Current!=null&&SettingsDocument.Array(Current.Key,"pieMenus").IndexOf(Current.Menu)>0;
 public void ReturnToParent() {
  if(!CanReturn)return;
  var menu=Current;var all=SettingsDocument.Array(menu.Key,"pieMenus");int current=all.IndexOf(menu.Menu);
  while(trail.TryPop(out var from)) {
   int previous=all.IndexOf(from);
   if(previous>=0&&previous!=current){Open(menu.Key,previous);return;}
  }
  for(int i=0;i<all.Count;i++)
   if(i!=current&&SettingsDocument.Array(all[i],"functions").Any(n=>n["function"]?.ToString()=="submenu"&&n["params"]?["isBack"]?.ToString()!="true"&&n["params"]?["pieMenuNumber"]?.ToString()==current.ToString())){Open(menu.Key,i);return;}
  Open(menu.Key,0);
 }
 public void Follow(int target) {
  if(Current==null)return;
  var all=SettingsDocument.Array(Current.Key,"pieMenus");
  if(target<0||target>=all.Count||all[target]==Current.Menu)return;
  if(target>0)trail.Push(Current.Menu);
  Open(Current.Key,target);
 }
 public void Open(JsonObject key,int menuIndex) {
  var menus=SettingsDocument.Array(key,"pieMenus");
  if(menuIndex<0||menuIndex>=menus.Count)return;
  int next=choices.FindIndex(choice=>ReferenceEquals(choice.Menu,menus[menuIndex]));
  if(next>=0)SelectedIndex=next;
 }
 public void RefreshNames() {
  for(int i=0;i<choices.Count;i++){
   var old=choices[i];var updated=ForKey(old.Key,old.ProfileName).First(c=>ReferenceEquals(c.Menu,old.Menu));
   choices[i]=updated;
   if(old.Name!=updated.Name||old.KeyName!=updated.KeyName)leaves[i].Header=Caption(SettingsDocument.Array(updated.Key,"pieMenus").IndexOf(updated.Menu)==0?updated.Key["name"]?.ToString()??updated.Name:updated.Name);
   leaves[i].ToolTip=updated.KeyName;
  }
 }
 static FrameworkElement Caption(string name,bool profile=false) {
  var row=new DockPanel{MinHeight=20,ToolTip=name};
  var icon=new System.Windows.Shapes.Path{Data=System.Windows.Media.Geometry.Parse(profile?"M16 8 A4 4 0 1 1 8 8 A4 4 0 1 1 16 8 M4 22 V20 Q4 15 12 15 Q20 15 20 20 V22":"M2 7 L12 2 22 7 12 12 Z M2 12 L12 17 22 12 M2 17 L12 22 22 17"),Width=15,Height=15,Stretch=System.Windows.Media.Stretch.Uniform,StrokeThickness=1.3,Margin=new Thickness(0,0,10,0)};
  icon.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty,profile?"OrbitText":"OrbitMuted");row.Children.Add(icon);
  row.Children.Add(new TextBlock{Text=name,FontWeight=profile?FontWeights.SemiBold:FontWeights.Medium,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis});
  return row;
 }
 public static IEnumerable<MenuChoice> ForKey(JsonObject key,string profileName) {
  var menus=SettingsDocument.Array(key,"pieMenus");
  var names=new Dictionary<int,string>();
  foreach(var menu in menus)
   foreach(var sector in SettingsDocument.Array(menu,"functions")) {
    if(sector["function"]?.ToString()!="submenu"||sector["params"]?["isBack"]?.ToString()=="true")continue;
    if(sector["params"]?["pieMenuNumber"] is JsonValue target&&target.TryGetValue<int>(out int index)
       &&sector["label"]?.ToString() is string name&&!string.IsNullOrWhiteSpace(name))
     names.TryAdd(index,name);
   }
  string keyName=(key["name"]?.ToString()??"Меню")+" · "+HotkeyText.Display(key["hotkey"]?.ToString());
  for(int index=0;index<menus.Count;index++)
   yield return new(key,menus[index].AsObject(),index==0?"Главное меню":names.GetValueOrDefault(index,"Подменю "+index),profileName,keyName);
 }
 public void SetMenus(IEnumerable<MenuChoice> next) {
  rebuilding=true;try {
   trail.Clear();choices.Clear();choices.AddRange(next);Items.Clear();leaves.Clear();index=-1;
   var profiles=new Dictionary<JsonObject,TreeViewItem>();var keys=new Dictionary<JsonObject,TreeViewItem>();
   for(int i=0;i<choices.Count;i++) {
    var c=choices[i];
    var owner=c.Key.Parent.Parent.AsObject();
    if(!profiles.TryGetValue(owner,out var profile)){profile=new TreeViewItem{Header=Caption(c.ProfileName,true),IsExpanded=true,Margin=new Thickness(0,5,0,5)};var heading=new TextBlock{Text="М Е Н Ю",FontSize=10.5,FontWeight=FontWeights.Bold};heading.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
     profile.Items.Add(new TreeViewItem{Header=heading,Focusable=false,IsHitTestVisible=false,Padding=new Thickness(8,10,0,4)});profiles[owner]=profile;Items.Add(profile);}
    bool root=SettingsDocument.Array(c.Key,"pieMenus").IndexOf(c.Menu)==0;
    var leaf=new TreeViewItem{Header=Caption(root?c.Key["name"]?.ToString()??c.Name:c.Name),Tag=i,Margin=new Thickness(0,2,0,2),IsExpanded=true,ToolTip=c.KeyName};
    if(root||!keys.TryGetValue(c.Key,out var key)){profile.Items.Add(leaf);keys[c.Key]=leaf;}
    else key.Items.Add(leaf);
    leaves.Add(leaf);
   }
  }finally{rebuilding=false;}
 }
}
