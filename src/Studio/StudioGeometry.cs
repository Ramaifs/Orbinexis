using System.Globalization;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;

namespace Studio;

public sealed partial class StudioWindow {
 static double GeometryValue(JsonObject menu,string key,double fallback) {
  if(menu[key] is not JsonValue value)return fallback;
  if(value.TryGetValue<double>(out double number)&&double.IsFinite(number))return number;
  return value.TryGetValue<int>(out int integer)?integer:fallback;
 }

 void EditGeometry() {
  if(menus.Current is not MenuChoice selected)throw new InvalidOperationException("Выберите меню.");
  var dialog=new Window {
   Title="Размеры и угол меню", Width=440, Height=Math.Min(790,SystemParameters.WorkArea.Height-28),
   MinWidth=360, MinHeight=340, Owner=this,
   WindowStartupLocation=WindowStartupLocation.CenterOwner, ResizeMode=ResizeMode.CanResize
  };
  StudioTheme.Apply(dialog);
  var panel=new StackPanel{Margin=new Thickness(18)};
  dialog.Content=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  var fields=new (string Key,string Label,double Fallback,double Min,double Max)[] {
   ("radius","Радиус центра",40,6,350),
   ("thickness","Толщина кольца",10,0,100),
   ("labelRadius","Расстояние от кольца до карточек",80,0,500),
   ("pieAngle","Поворот, градусы",0,-360,360)
  };
  var inputs=new List<TextBox>();
  foreach(var field in fields) {
   panel.Children.Add(new TextBlock{Text=field.Label,Margin=new Thickness(0,8,0,4)});
   var input=new TextBox{Text=GeometryValue(selected.Menu,field.Key,field.Fallback).ToString(CultureInfo.CurrentCulture)};
   if(field.Key=="labelRadius"&&Phase6Features.RingsEnabled(selected.Menu)) {
    input.IsEnabled=false;
    input.ToolTip="При включённых кольцах расстояния задаются в разделе «Кольца».";
   }
   inputs.Add(input);
   panel.Children.Add(input);
  }
  var style=MenuAppearance.Resolve(document.Settings,selected.Menu);
  var styleFields=new (string Key,string Label,int Value,int Min,int Max)[]{
   ("fillAlpha","Непрозрачность карточек · 0–255",style.FillAlpha,0,255),
   ("selectedFillAlpha","Непрозрачность выбранной карточки · 0–255",style.SelectedFillAlpha,0,255),
   ("lineAlpha","Непрозрачность линии · 0–255",style.LineAlpha,0,255),
   ("lineWidth","Толщина линии выбора",style.LineWidth,1,16)
  };
  var styleInputs=new List<TextBox>();
  foreach(var field in styleFields) {
   panel.Children.Add(new TextBlock{Text=field.Label,Margin=new Thickness(0,8,0,4)});
   var input=new TextBox{Text=field.Value.ToString(CultureInfo.CurrentCulture)};
   styleInputs.Add(input);panel.Children.Add(input);
  }
  var lineEnabled=new CheckBox{Content="Показывать линию выбора",IsChecked=style.LineEnabled,Margin=new Thickness(0,10,0,4)};
  var lineColor=new TextBox{Text=selected.Menu["studioStyle"]?["lineColor"]?.ToString()??""};
  var glow=new CheckBox{Content="Свечение линии",IsChecked=style.LineGlow,Margin=new Thickness(0,4,0,4)};
  var smooth=new CheckBox{Content="Сглаживание линии",IsChecked=style.LineSmooth,Margin=new Thickness(0,4,0,4)};
  StudioTheme.UseSwitch(lineEnabled,glow,smooth);
  panel.Children.Add(lineEnabled);panel.Children.Add(glow);panel.Children.Add(smooth);
  panel.Children.Add(new TextBlock{Text="Цвет линии · #RRGGBB или пусто для значения по умолчанию"});
  panel.Children.Add(lineColor);
  var error=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,6)};
  panel.Children.Add(error);
  var apply=new Button{Content="Применить",IsDefault=true};
  panel.Children.Add(apply);
  apply.Click+=(_,_)=>{
   var updates=new Dictionary<string,double>();
   for(int index=0;index<fields.Length;index++) {
    var field=fields[index];
    if(!inputs[index].IsEnabled)continue;
    if(!double.TryParse(inputs[index].Text,NumberStyles.Float,CultureInfo.CurrentCulture,out double value)||!double.IsFinite(value)) {
     error.Text=$"{field.Label}. Введите число.";
     inputs[index].Focus();
     return;
    }
    if(value==GeometryValue(selected.Menu,field.Key,field.Fallback))continue;
    if(value<field.Min||value>field.Max) {
     error.Text=$"{field.Label}. Введите число от {field.Min} до {field.Max}.";
     inputs[index].Focus();
     return;
    }
    updates.Add(field.Key,value);
   }
   var appearance=(JsonObject)(selected.Menu["studioStyle"]?.DeepClone()??new JsonObject());
   for(int index=0;index<styleFields.Length;index++) {
    var field=styleFields[index];
    if(!int.TryParse(styleInputs[index].Text,out int value)||value<field.Min||value>field.Max) {
     error.Text=$"{field.Label}. Введите целое число от {field.Min} до {field.Max}.";
     styleInputs[index].Focus();return;
    }
    if(value!=field.Value)appearance[field.Key]=value;
   }
   if(lineEnabled.IsChecked!=style.LineEnabled)appearance["lineEnabled"]=lineEnabled.IsChecked==true;
   if(glow.IsChecked!=style.LineGlow)appearance["lineGlow"]=glow.IsChecked==true;
   if(smooth.IsChecked!=style.LineSmooth)appearance["lineSmooth"]=smooth.IsChecked==true;
   string color=lineColor.Text.Trim();
   if(color.Length>0&&!MenuAppearance.Color(color)){error.Text="Укажите цвет как #RRGGBB.";lineColor.Focus();return;}
   if(color.Length>0)appearance["lineColor"]=color;else appearance.Remove("lineColor");
   if(updates.Count>0||!JsonNode.DeepEquals(appearance,selected.Menu["studioStyle"]??new JsonObject()))
    Edit(menu=>{foreach(var update in updates)menu[update.Key]=update.Value;menu["studioStyle"]=appearance;});
   dialog.DialogResult=true;
  };
  dialog.ShowDialog();
 }
}
