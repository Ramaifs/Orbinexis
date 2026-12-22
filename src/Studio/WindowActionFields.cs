using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
namespace Studio;

public sealed class WindowActionFields : StackPanel {
 readonly ComboBox kind=new(){ItemsSource=new[]{"Активное окно","Приложение по EXE","Окно по классу"},SelectedIndex=0};
 readonly TextBox target=new(),x=new(),y=new(),width=new(),height=new();
 readonly CheckBox legacy=new(){Content="По точке открытия меню · исходное поведение",Margin=new Thickness(0,8,0,8)};
 readonly StackPanel coordinates=new(),dimensions=new();
 string action;bool loading;
 public event Action<JsonObject,string> Changed;
 public WindowActionFields() {
  Children.Add(new TextBlock{Text="Какое окно",Margin=new Thickness(0,10,0,5)});Children.Add(kind);Children.Add(target);Children.Add(legacy);
  Field(coordinates,"X · пиксели экрана",x);Field(coordinates,"Y · пиксели экрана",y);Children.Add(coordinates);
  Field(dimensions,"Ширина окна · пиксели",width);Field(dimensions,"Высота окна · пиксели",height);Children.Add(dimensions);
  kind.SelectionChanged+=(_,_)=>Update();legacy.Checked+=(_,_)=>Update();legacy.Unchecked+=(_,_)=>Update();foreach(var field in new[]{target,x,y,width,height})field.TextChanged+=(_,_)=>Update();
 }
 static void Field(Panel panel,string title,TextBox field){panel.Children.Add(new TextBlock{Text=title,Margin=new Thickness(0,8,0,4)});panel.Children.Add(field);}
 public void Load(string code,JsonObject parameters) {
  loading=true;action=code;Visibility=code is "moveWindow" or "resizeWindow" or "activateApplication"?Visibility.Visible:Visibility.Collapsed;
  var rule=parameters["target"]?.ToString()??"active";kind.SelectedIndex=rule.StartsWith("ahk_exe ")?1:rule.StartsWith("ahk_class ")?2:0;target.Text=kind.SelectedIndex==0?"":rule[(kind.SelectedIndex==1?8:10)..];
  x.Text=parameters["x"]?.ToString()??"100";y.Text=parameters["y"]?.ToString()??"100";width.Text=parameters["width"]?.ToString()??"800";height.Text=parameters["height"]?.ToString()??"600";
  legacy.Visibility=code=="activateApplication"?Visibility.Collapsed:Visibility.Visible;legacy.IsChecked=code=="moveWindow"?!parameters.ContainsKey("x"):code=="resizeWindow"&&!parameters.ContainsKey("width");loading=false;Layout();
 }
 void Layout(){target.Visibility=kind.SelectedIndex==0?Visibility.Collapsed:Visibility.Visible;coordinates.Visibility=action=="moveWindow"&&legacy.IsChecked!=true?Visibility.Visible:Visibility.Collapsed;dimensions.Visibility=action=="resizeWindow"&&legacy.IsChecked!=true?Visibility.Visible:Visibility.Collapsed;kind.IsEnabled=legacy.IsChecked!=true;target.IsEnabled=kind.IsEnabled;}
 void Update() {
  if(loading||Visibility!=Visibility.Visible)return;Layout();
  try {
   var p=new JsonObject();if(action!="activateApplication"&&legacy.IsChecked==true){Changed?.Invoke(p,null);return;}
   if(kind.SelectedIndex!=0&&string.IsNullOrWhiteSpace(target.Text))throw new InvalidOperationException("Укажите EXE или класс окна.");
   p["target"]=kind.SelectedIndex switch{1=>"ahk_exe "+target.Text.Trim(),2=>"ahk_class "+target.Text.Trim(),_=>"active"};
   if(action=="moveWindow"){p["x"]=int.Parse(x.Text);p["y"]=int.Parse(y.Text);}
   if(action=="resizeWindow"){p["width"]=int.Parse(width.Text);p["height"]=int.Parse(height.Text);}
   ActionParameters.Validate(action,p);Changed?.Invoke(p,null);
  } catch(Exception e){Changed?.Invoke(null,"Проверьте параметры окна: "+e.Message);}
 }
}
