using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Studio;

public sealed partial class StudioWindow {
 IEnumerable<MenuChoice> ProjectMenus()=>SettingsDocument.Array(document.Settings,"appProfiles")
  .SelectMany(profile=>SettingsDocument.Array(profile,"pieKeys")
   .SelectMany(key=>MenuNavigator.ForKey(key.AsObject(),profile["name"]?.ToString()??"Профиль")));

 void EditSectorTransfer() {
  if(menus.Current is not MenuChoice source||SelectedSector()<=0)throw new InvalidOperationException("Выберите внешний сектор.");
  int index=sectors.SelectedIndex;
  var destinations=ProjectMenus().Where(menu=>!ReferenceEquals(menu.Menu,source.Menu))
   .Select(menu=>new TransferDestination(menu,$"{menu.ProfileName} / {menu.KeyName} / {menu.Name}")).ToList();
  if(destinations.Count==0)throw new InvalidOperationException("Сначала создайте второе меню.");
  var dialog=new Window{Title="Перенести или обменять сектор",Owner=this,Width=580,SizeToContent=SizeToContent.Height,WindowStartupLocation=WindowStartupLocation.CenterOwner};
  StudioTheme.Apply(dialog);
  var panel=new StackPanel{Margin=new Thickness(16)};dialog.Content=panel;
  panel.Children.Add(new TextBlock{Text="Меню назначения"});
  var destination=new ComboBox{ItemsSource=destinations,DisplayMemberPath="Name",SelectedIndex=0,Margin=new Thickness(0,6,0,10)};
  var choices=new ComboBox{DisplayMemberPath="Name",Margin=new Thickness(0,6,0,10)};
  panel.Children.Add(destination);panel.Children.Add(new TextBlock{Text="Перенос или обмен с выбранным сектором"});panel.Children.Add(choices);
  void Update() {
   var target=((TransferDestination)destination.SelectedItem).Choice;
   choices.ItemsSource=new[]{new TransferSector(null,"Перенести в конец меню")}.Concat(SettingsDocument.Array(target.Menu,"functions")
    .Select((node,slot)=>new TransferSector(slot,node["label"]?.ToString()??"")).Skip(1)).ToList();
   choices.SelectedIndex=0;
  }
  destination.SelectionChanged+=(_,_)=>Update();Update();
  var message=new TextBlock{TextWrapping=TextWrapping.Wrap};panel.Children.Add(message);
  var apply=new Button{Content="Применить",IsDefault=true,Margin=new Thickness(0,8,0,0)};panel.Children.Add(apply);
  apply.Click+=(_,_)=>{
   try {
    var target=((TransferDestination)destination.SelectedItem).Choice;
    int next=0;
    Edit(_=>next=MenuEditing.Transfer(source.Key,source.Menu,index,target.Key,target.Menu,((TransferSector)choices.SelectedItem).Index,AutomationModel.Chains(document.Settings)));
    menus.Open(target.Key,SettingsDocument.Array(target.Key,"pieMenus").IndexOf(target.Menu));
    sectors.SelectedIndex=next;StudioModalHost.Close(dialog,true);
   }catch(Exception error){message.Text=error.Message;}
  };
  StudioModalHost.Show(this,dialog);
 }
 void ShareProfiles() {
  if(document==null)throw new InvalidOperationException("Откройте проект.");
  var dialog=new Window{Title="Обмен профилями",Owner=this,Width=475,SizeToContent=SizeToContent.Height,WindowStartupLocation=WindowStartupLocation.CenterOwner};
  StudioTheme.Apply(dialog);
  var panel=new StackPanel{Margin=new Thickness(16)};dialog.Content=panel;
  var profiles=new ComboBox{ItemsSource=SettingsDocument.Array(document.Settings,"appProfiles").Select(p=>p["name"]?.ToString()??"Профиль").ToList(),SelectedIndex=0};
  panel.Children.Add(profiles);
  var buttons=new WrapPanel{Margin=new Thickness(0,12,0,0)};panel.Children.Add(buttons);
  string directory=Path.GetDirectoryName(document.FilePath);
  Command(buttons,"Экспортировать профиль…",()=>{
   var picker=new SaveFileDialog{Filter="Профиль AutoHotPie|*.ahpprofile.json",FileName="profile.ahpprofile.json"};
   if(StudioPathPicker.Pick(picker,this)!=true)return;
   WorkspaceDocument.WriteAtomic(picker.FileName,MenuPackage.ExportProfile(document.Settings,profiles.SelectedIndex,directory,MenuVisuals.AssetsRoot));
   status.Text="Профиль экспортирован: "+picker.FileName;StudioModalHost.Close(dialog,true);
  });
  Command(buttons,"Импортировать профиль…",()=>{
   var picker=new OpenFileDialog{Filter="Профиль AutoHotPie|*.ahpprofile.json"};
   if(StudioPathPicker.Pick(picker,this)!=true)return;
   EndTextEdit();MenuPackage.ImportProfile(document.Settings,picker.FileName,directory);
   Load(document,false);MarkDirty();status.Text="Профиль, его цепочки и иконки импортированы.";StudioModalHost.Close(dialog,true);
  });
  StudioModalHost.Show(this,dialog,closeOnBackdropClick:true);
 }
 sealed record TransferDestination(MenuChoice Choice,string Name);
 sealed record TransferSector(int? Index,string Name);
}
