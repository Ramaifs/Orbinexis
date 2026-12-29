using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Studio;

public sealed partial class ProfileWindow {
 const string CommonHandle="ahk_group regApps";
 static readonly string[] ruleKinds=["title","exe","class","appRunning","always"];
 static JsonObject NewCondition()=>new(){["kind"]="title",["value"]=""};
 JsonObject Condition=>selected?["studioProfile"]?["when"] as JsonObject;

 void ShowCheckSection(){
  checkingMode=true;
  RunProfileSimulation();
  profileHead.Visibility=Visibility.Collapsed;
  nav.Visibility=Visibility.Collapsed;
  rulePage.Visibility=Visibility.Collapsed;
  keyPage.Visibility=Visibility.Collapsed;
  testPage.Visibility=Visibility.Visible;
  checkSectionBtn.SetResourceReference(Control.BackgroundProperty,"OrbitSelection");
  checkSectionBtn.SetResourceReference(Control.BorderBrushProperty,"OrbitAccent");
  checkSectionBtn.BorderThickness=new Thickness(1.6);
 }

 void ShowPage(int index){
  if(index==2){ShowCheckSection();return;}
  checkingMode=false;
  activeProfileTab=index;
  profileHead.Visibility=Visibility.Visible;
  nav.Visibility=Visibility.Visible;
  testPage.Visibility=Visibility.Collapsed;
  checkSectionBtn.SetResourceReference(Control.BackgroundProperty,"OrbitSurface");
  checkSectionBtn.SetResourceReference(Control.BorderBrushProperty,"OrbitStroke");
  checkSectionBtn.BorderThickness=new Thickness(1);
  var pages=new[]{rulePage,keyPage};
  for(int i=0;i<pages.Length;i++){
   bool current=i==index;
   pages[i].Visibility=current?Visibility.Visible:Visibility.Collapsed;
   if(i<nav.Children.Count) {
    var button=(Button)nav.Children[i];
    button.SetResourceReference(Control.BackgroundProperty,current?"OrbitSelection":"OrbitCanvas");
    button.SetResourceReference(Control.ForegroundProperty,current?"OrbitFocus":"OrbitMuted");
    button.SetResourceReference(Control.BorderBrushProperty,current?"OrbitAccent":"OrbitStroke");
   }
  }
 }
 void UpdateScope(){
  if(loading||selected==null)return;
  var lines=handles.Text.Split('\n',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries);
  bool common=lines.Contains(CommonHandle,StringComparer.OrdinalIgnoreCase);
  bool specific=lines.Any(line=>!line.Equals(CommonHandle,StringComparison.OrdinalIgnoreCase));
  void Paint(Button button,bool current){
   button.SetResourceReference(Control.BackgroundProperty,current?"OrbitSelection":"OrbitCanvas");
   button.SetResourceReference(Control.BorderBrushProperty,current?"OrbitAccent":"OrbitStroke");
   button.BorderThickness=new(current?2:1);
  }
  Paint(commonMode,common);Paint(appMode,specific||lines.Length==0);
  appEditor.Visibility=common&&!specific?Visibility.Collapsed:Visibility.Visible;
  profileType.Text=common?(Condition==null?"Общий":"По условиям"):"По приложению";
  string apps=string.Join(" или ",lines.Where(h=>h!=CommonHandle).Select(h=>h.Replace("ahk_exe ","").Replace("ahk_class ","класс ")));
  summaryHint.Text=enabled.IsChecked!=true?"Профиль выключен.":lines.Length==0?"Выберите приложение или общий профиль.":
   common&&Condition==null?(specific?$"Для {apps} и всех остальных окон без подходящего профиля.":"Используется, когда другие профили не подошли."):
   (common?"В любом приложении":"Для "+apps)+(Condition==null?".":" при выполнении условий выше.");
 }
 void AddCondition(){
  if(selected==null)return;
  var current=Condition;
  if(current==null)Metadata(selected)["when"]=NewCondition();
  else if(current["op"]?.ToString() is "all" or "any"&&current["children"] is JsonArray children){
   if(children.Count>=16)throw new InvalidOperationException("В одной группе может быть до 16 условий.");
   children.Add(NewCondition());
  }else Metadata(selected)["when"]=new JsonObject{["op"]="all",["children"]=new JsonArray(current.DeepClone(),NewCondition())};
  RefreshConditionSummary();
 }
 void RefreshConditionSummary(){
  var root=Condition;
  conditionRows.Children.Clear();
  clearConditionBtn.Visibility=root==null?Visibility.Collapsed:Visibility.Visible;
  void Explain(){
   conditionSummary.Text=Condition==null?"Дополнительных ограничений нет.":ConditionWindow.DescribeProfileCondition(Condition);
   UpdateScope();updateRow?.Invoke();
  }
  Explain();
  if(root==null)return;
  bool grouped=root["op"]?.ToString() is "all" or "any";
  var children=grouped?root["children"] as JsonArray:null;
  if(children!=null){
   var join=new ComboBox{ItemsSource=new[]{"Выполнены все условия","Достаточно одного условия"},SelectedIndex=root["op"].ToString()=="all"?0:1,Margin=new(0,8,0,2)};
   AutomationProperties.SetName(join,"Как объединить условия");
   join.SelectionChanged+=(_,_)=>{root["op"]=join.SelectedIndex==0?"all":"any";Explain();};
   conditionRows.Children.Add(join);
  }
  void Replace(int i,JsonObject node){
   if(children==null&&node==null)Metadata(selected).Remove("when");
   else if(children==null)Metadata(selected)["when"]=node;
   else if(node!=null)children[i]=node;
   else if(children.Count==1)Metadata(selected).Remove("when");
   else children.RemoveAt(i);
   RefreshConditionSummary();
  }
  void Row(int index,JsonObject node){
   bool except=node["op"]?.ToString()=="not";
   var leaf=except?node["children"]?[0] as JsonObject:node;
   var box=new StackPanel{Margin=new(0,8,0,2)};
   conditionRows.Children.Add(box);
   if(leaf?["op"]!=null||leaf==null){
    box.Children.Add(TranslatorSurface.Text("Вложенное правило можно изменить в разделе «Группы и исключения».",12,false,"OrbitMuted"));
    return;
   }
   var controls=new WrapPanel();
   box.Children.Add(controls);
   var polarity=new ComboBox{ItemsSource=new[]{"Если","Кроме случаев, когда"},SelectedIndex=except?1:0,Margin=new(0,0,6,4)};
   AutomationProperties.SetName(polarity,"Применить или исключить условие");
   polarity.SelectionChanged+=(_,_)=>Replace(index,except?(JsonObject)leaf.DeepClone():
    new JsonObject{["op"]="not",["children"]=new JsonArray(leaf.DeepClone())});
   controls.Children.Add(polarity);
   var kind=new ComboBox{ItemsSource=new[]{"Заголовок содержит","Активно приложение","Класс окна","Запущен процесс","Постоянное условие"},
    SelectedIndex=Array.IndexOf(ruleKinds,leaf["kind"]?.ToString()),Margin=new(0,0,6,4)};
   AutomationProperties.SetName(kind,"Вид условия");
   kind.SelectionChanged+=(_,_)=>{
    if(kind.SelectedIndex<0)return;
    string code=ruleKinds[kind.SelectedIndex];leaf["kind"]=code;
    leaf["value"]=code=="always"?"true":"";
    RefreshConditionSummary();
   };
   controls.Children.Add(kind);
   Button(controls,"Убрать",()=>Replace(index,null));
   string code=leaf["kind"]?.ToString();
   if(code=="always"){
    var permanent=new ComboBox{ItemsSource=new[]{"Всегда","Никогда"},SelectedIndex=leaf["value"]?.ToString() is "0" or "false" or "False"?1:0};
    permanent.SelectionChanged+=(_,_)=>{leaf["value"]=permanent.SelectedIndex==0?"true":"false";Explain();};
    box.Children.Add(permanent);return;
   }
   var line=new DockPanel();
   var value=new TextBox{Text=leaf["value"]?.ToString()??"",VerticalContentAlignment=VerticalAlignment.Center};
   AutomationProperties.SetName(value,"Значение условия профиля");
   value.TextChanged+=(_,_)=>{leaf["value"]=value.Text;Explain();};
   var pick=new WrapPanel{Margin=new(6,0,0,0)};
   Button(pick,"Из окна…",()=>{
    if(RunningWindowPicker.Pick(DialogOwner) is {} w)
     value.Text=code switch{"title"=>w.Title,"class"=>w.ClassName,_=>w.Exe};
   });
   DockPanel.SetDock(pick,Dock.Right);line.Children.Add(pick);line.Children.Add(value);box.Children.Add(line);
  }
  if(children==null)Row(0,root);
  else for(int i=0;i<children.Count;i++)Row(i,children[i] as JsonObject);
 }

 static bool IsRunning(string exe){
  string name=System.IO.Path.GetFileNameWithoutExtension(exe);
  if(string.IsNullOrWhiteSpace(name))return false;
  var processes=System.Diagnostics.Process.GetProcessesByName(name);
  foreach(var process in processes)process.Dispose();
  return processes.Length!=0;
 }
}
