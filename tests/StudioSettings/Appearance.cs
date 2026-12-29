using System.IO;
using System.Reflection;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Ellipse=System.Windows.Shapes.Ellipse;
using System.Windows.Threading;
using Studio;

partial class Program {
 static int CheckAppearance(string outputPath,string sourcePath) {
  string output=Path.GetFullPath(outputPath);
  Directory.CreateDirectory(output);
  Environment.SetEnvironmentVariable("ORBINEXIS_SETTINGS_ROOT",Path.Combine(output,"preferences"));
  var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
  var project=WorkspaceDocument.Import(Path.GetFullPath(sourcePath),Path.Combine(output,"projects"));
  var profiles=project.Settings["appProfiles"].AsArray();
  profiles[0]["studioProfile"]=new JsonObject{["id"]="parent",["menuAppearance"]=new JsonObject{["highlightPercent"]=12}};
  profiles.Add(new JsonObject{["name"]="Дочерний профиль",["enable"]=true,["ahkHandles"]=new JsonArray("ahk_exe notepad.exe"),
   ["pieKeys"]=new JsonArray(),["studioProfile"]=new JsonObject{["id"]="child",["parentId"]="parent"}});
  var rootMenu=profiles[0]["pieKeys"][0]["pieMenus"][0].AsObject();
  rootMenu["studioStyle"]=new JsonObject{["accent"]="#E06666"};
  var window=new StudioWindow();
  void Call(string method,params object[] arguments)=>typeof(StudioWindow).GetMethod(method,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(window,arguments);
  void Click(DependencyObject target,string caption)=>All<Button>(target).Single(button=>button.Content?.ToString()==caption||
   AutomationProperties.GetName(button)==caption).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  T ByName<T>(DependencyObject dialog,string name) where T:DependencyObject=>
   All<T>(dialog).Single(control=>AutomationProperties.GetName(control)==name);
  void Visit(Action open,Action<FrameworkElement> test,string title="Оформление меню") {
   bool entered=false;
   Exception failure=null;
   var operation=Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
    var dialog=window.ModalHost.FindCard(t=>t==title);
    if(dialog==null)return;
    entered=true;
    Check(app.Windows.OfType<Window>().Count(w=>w.IsVisible)==1&&window.ModalHost.IsBlurred,$"{title} opens inside blurred StudioModalHost with single OS window");
    try {test(dialog);}
    catch(Exception exception){failure=exception;}
    finally {window.ModalHost.CloseCard(dialog,false);}
   }));
   open();operation.Abort();
   if(failure!=null)throw failure;
   if(!entered)throw new InvalidOperationException("The unified appearance dialog did not open.");
  }
  window.Show();Call("Load",project,true);
  Call("Navigate",Enum.Parse(typeof(StudioWindow).GetNestedType("StudioPage",BindingFlags.NonPublic),"Settings"));Pump();
  Visit(()=>Click(window,"Оформление меню…"),dialog=>{
   var scope=ByName<ListBox>(dialog,"Уровень оформления");
   var profile=ByName<ComboBox>(dialog,"Профиль предпросмотра");
   var menu=ByName<ComboBox>(dialog,"Меню предпросмотра");
   var canvas=ByName<Canvas>(dialog,"Предпросмотр Runtime");
   string Ring()=>canvas.Children.OfType<Ellipse>().First(shape=>shape.Stroke is SolidColorBrush).Stroke.ToString();
   Check(scope.SelectedIndex==0&&scope.Items.Count==3,"settings entry opens the unified project/profile/menu screen");
   ByName<ComboBox>(dialog,"Пресет или палитра").SelectedValue="signature";
   profile.SelectedIndex=1;
   scope.SelectedIndex=1;
   ByName<TextBox>(dialog,"Акцент").Text="#58B6FF";
   scope.SelectedIndex=2;
   Check(menu.Items.Count>=2&&Ring()=="#FFE06666","inherited root previews the owner menu override in the active profile");
   Check(ByName<TextBlock>(dialog,"Источник: Акцент").Text.Contains("Задано здесь"),"local source is visible per field");
   var accent=ByName<TextBox>(dialog,"Акцент");
   accent.Text="#bad";
   Check(!All<Button>(dialog).Single(button=>button.Content?.ToString()=="Применить").IsEnabled&&Ring()=="#FFE06666",
    "invalid text prevents apply and keeps the last valid preview");
   Click(dialog,"Сбросить: Акцент");
   Check(Ring()=="#FF58B6FF"&&ByName<TextBlock>(dialog,"Источник: Акцент").Text.Contains("Дочерний профиль"),
    "row reset immediately restores the active profile source and preview");
   ByName<TextBox>(dialog,"Подсветка направления").Text="0";
   ByName<ComboBox>(dialog,"Линия выбора").SelectedValue="false";
   menu.SelectedIndex=1;
   Check(Ring()=="#FF58B6FF"&&ByName<TextBox>(dialog,"Подсветка направления").Text=="12",
    "submenu resolves its own values without copying root overrides");
   menu.SelectedIndex=0;
   Check(ByName<TextBox>(dialog,"Подсветка направления").Text=="0"&&
    (string)ByName<ComboBox>(dialog,"Линия выбора").SelectedValue=="false","zero and false survive changing the preview menu");
   var fields=ByName<ScrollViewer>(dialog,"Параметры оформления");
   Check(fields.TranslatePoint(new Point(),dialog).X<canvas.TranslatePoint(new Point(),dialog).X,"preview appears to the right of appearance controls");
   Screenshot(window,Path.Combine(output,"appearance.png"));
   window.ModalHost.ResizeTop(710,540);Pump();
   var apply=All<Button>(dialog).Single(button=>button.Content?.ToString()=="Применить");
   Check(apply.TranslatePoint(new Point(0,apply.ActualHeight),dialog).Y<=dialog.ActualHeight&&
    canvas.ActualWidth>0,"narrow dialog retains actions and preview");
   Screenshot(window,Path.Combine(output,"appearance-narrow.png"));
   Click(dialog,"Применить");
  });
  Check((string)profiles[1]["studioProfile"]["menuAppearance"]["accent"]=="#58B6FF"&&
   rootMenu["studioStyle"]["accent"]==null&&(int)rootMenu["studioStyle"]["highlightPercent"]==0&&
   !(bool)rootMenu["studioStyle"]["lineEnabled"],"apply joins edits across scopes without replacing menu objects");
  Visit(()=>Click(window,"Переопределения меню…"),dialog=>{
   Check(ByName<ListBox>(dialog,"Уровень оформления").SelectedIndex==2,"menu entry opens the same screen at menu scope");
   ByName<TextBox>(dialog,"Акцент").Text="#55AA77";
   Click(dialog,"Отмена");
  });
  Check(rootMenu["studioStyle"]["accent"]==null,"cancel leaves saved/document appearance unchanged");
  Call("Save");
  var saved=WorkspaceDocument.Open(project.FilePath);
  var export=SettingsDocument.Export(saved.Settings,profileEngine:true);
  var child=export["appProfiles"][1]["pieKeys"][0]["pieMenus"];
  Check((long)child[0]["studioAppearance"]["accent"]==0xFF58B6FFL&&
   (int)child[0]["studioAppearance"]["highlightAlpha"]==0&&!(bool)child[0]["studioAppearance"]["lineEnabled"]&&
   (int)child[1]["studioAppearance"]["height"]==44,"saved workspace exports the effective preview with Signature geometry");
  WorkspaceDocument.WriteAtomic(Path.Combine(output,"appearance-runtime.json"),export);
  void EditFromProfiles(bool accept) {
   Visit(()=>Call("EditProfiles"),profileWindow=>{
    Visit(()=>Click(profileWindow,"Оформление профиля…"),dialog=>{
     Check(window.ModalHost.Depth==2&&app.Windows.OfType<Window>().Count(w=>w.IsVisible)==1&&window.ModalHost.IsBlurred,"nested modals stack inside single blurred host");
     var scope=ByName<ListBox>(dialog,"Уровень оформления");
     Check(scope.SelectedIndex==1,"profile editor opens the unified screen at profile scope");
     scope.SelectedIndex=0;
     ByName<TextBox>(dialog,"Непрозрачность карточек").Text="230";
     Click(dialog,"Применить");
    });
    Click(profileWindow,accept?"Сохранить профили":"Отмена");
   },"Профили и диагностика");
  }
  EditFromProfiles(false);
  Check(project.Settings["global"]["modernAppearance"]?["fillAlpha"]?.ToString()!="230",
   "cancelling the profile editor also cancels its appearance draft");
  EditFromProfiles(true);
  Check((int)project.Settings["global"]["modernAppearance"]["fillAlpha"]==230,
   "saving the profile editor applies a project-scope appearance edit");
  Call("Save");
  window.Close();app.Shutdown();return failures==0?0:1;
 }
}
