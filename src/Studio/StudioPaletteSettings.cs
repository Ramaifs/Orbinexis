using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Microsoft.Win32;

namespace Studio;

public sealed partial class StudioWindow {
 Window PaletteDialog(string title,double width,double height,Panel fields) {
  var dialog=new Window{Title=title,Owner=this,Width=width,Height=height,
   WindowStartupLocation=WindowStartupLocation.CenterOwner,Content=InspectorScroll(fields)};
  StudioTheme.Apply(dialog);
  return dialog;
 }
 static TextBlock PaletteError(Panel fields) {
  var error=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,6,0,6)};
  error.SetResourceReference(TextBlock.ForegroundProperty,"OrbitError");
  AutomationProperties.SetLiveSetting(error,AutomationLiveSetting.Polite);
  fields.Children.Add(error);return error;
 }
 void PaletteActions(Window dialog,Panel fields,TextBlock error,Action apply,Action restoreDefault=null) {
  var commands=new WrapPanel{Margin=new Thickness(0,6,0,0)};fields.Children.Add(commands);
  var button=Command(commands,"Применить",()=>{
   try {apply();StudioModalHost.Close(dialog,true);}
   catch(Exception failure) when(failure is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException) {
    error.Text=failure.Message;
   }
  });
  button.SetResourceReference(StyleProperty,"OrbitPrimaryButton");button.IsDefault=true;
  if(restoreDefault!=null)Command(commands,"По умолчанию",restoreDefault);
  commands.Children.Add(new Button{Content="Отмена",IsCancel=true,Margin=new Thickness(0,0,0,6)});
 }
 void EditStudioAccent()=>EditAccent("Акцент Studio",StudioTheme.Palette.Accent,StudioTheme.BasePalette.Accent,color=>{
  if(color!=null)StoreStudioAccent(color);
  else {
   StudioPreferences.Current.Update(resetAccent:true);
   StudioTheme.Refresh();status.Text="Для Studio восстановлен акцент темы.";
  }
 });
 void EditAccent(string title,string current,string defaultColor,Action<string> apply) {
  var fields=new StackPanel{Margin=new Thickness(18)};
  var dialog=PaletteDialog(title,510,710,fields);
  var hex=new TextBox{MaxLength=7};
  var rgb=new TextBox{MaxLength=20};var hsv=new TextBox{MaxLength=30};
  Field(fields,"HEX · #RRGGBB",hex);
  Field(fields,"RGB · 0–255 через пробел",rgb);
  Field(fields,"HSV · 0–360° и два значения 0–100% через пробел",hsv);
  var color=StudioColor.FromHex(current);
  var sample=new TextBlock{Text=title,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(8)};
  var swatch=new Border{Child=sample,CornerRadius=new CornerRadius(8),Margin=new Thickness(0,10,0,0)};
  fields.Children.Add(swatch);
  var sliderPanel=new StackPanel();fields.Children.Add(sliderPanel);
  var sliders=new[]{new Slider{Maximum=360},new Slider{Maximum=100},new Slider{Maximum=100}};
  Field(sliderPanel,"Тон",sliders[0]);Field(sliderPanel,"Насыщенность",sliders[1]);Field(sliderPanel,"Яркость",sliders[2]);
  var quick=new WrapPanel{Margin=new Thickness(0,8,0,0)};fields.Children.Add(quick);
  var error=PaletteError(fields);
  bool syncing=false,restore=false;
  TextBox invalid=null;
  void SetColor(Color selected,TextBox source=null,bool fromSliders=false) {
   color=selected;syncing=true;restore=false;
   try {
    var code=StudioColor.Hex(color);var (h,s,v)=StudioColor.ToHsv(color);
    if(source!=hex)hex.Text=code;
    if(source!=rgb)rgb.Text=$"{color.R} {color.G} {color.B}";
    if(source!=hsv)hsv.Text=FormattableString.Invariant($"{h:0.##} {s:0.##} {v:0.##}");
    if(!fromSliders){sliders[0].Value=h;sliders[1].Value=s;sliders[2].Value=v;}
    swatch.Background=StudioTheme.Brush(code);
    sample.Foreground=StudioTheme.Brush(StudioColor.OnAccent(code));
    if(invalid!=null){StudioTheme.SetHasFieldError(invalid,false);AutomationProperties.SetHelpText(invalid,"");}
    invalid=null;error.Text="";
   } finally {syncing=false;}
  }
  void Invalid(TextBox input,string message) {
   if(invalid!=null&&invalid!=input) {
    StudioTheme.SetHasFieldError(invalid,false);AutomationProperties.SetHelpText(invalid,"");
   }
   invalid=input;StudioTheme.SetHasFieldError(input,true);AutomationProperties.SetHelpText(input,message);error.Text=message;
  }
  hex.TextChanged+=(_,_)=>{
   if(syncing)return;
   if(StudioColor.IsHex(hex.Text))SetColor(StudioColor.FromHex(hex.Text),hex);
   else Invalid(hex,"Укажите цвет как #RRGGBB.");
  };
  rgb.TextChanged+=(_,_)=>{
   if(syncing)return;
   if(StudioColor.TryParseTriple(rgb.Text,255,255,255,out var n)&&n.All(x=>x==Math.Truncate(x)))
    SetColor(Color.FromRgb((byte)n[0],(byte)n[1],(byte)n[2]),rgb);
   else Invalid(rgb,"Введите три целых числа от 0 до 255 через пробел.");
  };
  hsv.TextChanged+=(_,_)=>{
   if(syncing)return;
   if(StudioColor.TryParseTriple(hsv.Text,360,100,100,out var n))SetColor(StudioColor.FromHsv(n[0],n[1],n[2]),hsv);
   else Invalid(hsv,"Введите тон от 0 до 360 и два числа от 0 до 100 через пробел.");
  };
  foreach(var slider in sliders)slider.ValueChanged+=(_,_)=>{
   if(!syncing)SetColor(StudioColor.FromHsv(sliders[0].Value,sliders[1].Value,sliders[2].Value),fromSliders:true);
  };
  foreach(var accent in new[]{defaultColor,"#A88BFF","#51C796","#F4B860","#1267A8"}.Distinct()) {
   var button=Command(quick,accent,()=>SetColor(StudioColor.FromHex(accent)));
   button.Background=StudioTheme.Brush(accent);button.Foreground=StudioTheme.Brush(StudioColor.OnAccent(accent));
  }
  SetColor(color);
  PaletteActions(dialog,fields,error,()=>{
   if(invalid!=null){invalid.Focus();throw new InvalidOperationException(error.Text);}
   string selected=StudioColor.Hex(color);
   if(restore||!selected.Equals(current,StringComparison.OrdinalIgnoreCase))apply(restore?null:selected);
  },()=>{SetColor(StudioColor.FromHex(defaultColor));restore=true;});
  StudioModalHost.Show(this,dialog);
 }
 void EditStudioPalette() {
  var palette=StudioPreferences.Current.CustomPalette??StudioTheme.Palette;
  var fields=new StackPanel{Margin=new Thickness(18)};
  var dialog=PaletteDialog("Пользовательская палитра Studio",620,680,fields);
  fields.Children.Add(new TextBlock{Text="Применение включает тему Custom. Цвета задаются в HEX.",TextWrapping=TextWrapping.Wrap});
  var inputs=new Dictionary<string,TextBox>();
  var colorsGrid=new UniformGrid{Columns=2};
  fields.Children.Add(colorsGrid);
  foreach(var field in StudioPalette.Fields) {
   var input=new TextBox{MaxLength=7,Text=field.Get(palette)};
   var column=new StackPanel{Margin=new Thickness(0,0,10,0)};
   colorsGrid.Children.Add(column);
   Field(column,field.Label,input);inputs.Add(field.Key,input);
  }
  var error=PaletteError(fields);
  foreach(var input in inputs.Values)input.TextChanged+=(_,_)=>{
   StudioTheme.SetHasFieldError(input,false);
   error.Text="";
  };
  PaletteActions(dialog,fields,error,()=>{
   var colors=new JsonObject();
   foreach(var (key,input) in inputs) {
    colors[key]=input.Text.Trim();
    StudioTheme.SetHasFieldError(input,!StudioColor.IsHex(colors[key].ToString()));
   }
   ApplyStudioPalette(StudioPalette.Parse(new JsonObject{["schemaVersion"]=1,["colors"]=colors}));
  });
  StudioModalHost.Show(this,dialog);
 }
 void ApplyStudioPalette(StudioPalette palette) {
  StudioPreferences.Current.ApplyCustomPalette(palette);
  StudioTheme.Refresh();status.Text="Пользовательская палитра Studio сохранена.";
 }
 void ImportStudioPalette() {
  var dialog=new OpenFileDialog{Title="Импорт палитры Studio",Filter="Палитра Studio (*.json)|*.json"};
  if(StudioPathPicker.Pick(dialog,this)!=true)return;
  ApplyStudioPalette(StudioPalette.Parse(JsonNode.Parse(File.ReadAllText(dialog.FileName))));
 }
 void ExportStudioPalette() {
  var dialog=new SaveFileDialog{Title="Экспорт палитры Studio",Filter="Палитра Studio (*.json)|*.json",FileName="studio-palette.json"};
  if(StudioPathPicker.Pick(dialog,this)!=true)return;
  WorkspaceDocument.WriteAtomic(dialog.FileName,StudioTheme.Palette.ToJson());
  status.Text="Палитра Studio экспортирована.";
 }
}
