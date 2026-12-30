using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace Studio;

// Keep the native dialog's filter, initial directory and result contract for standalone tools.
internal static class StudioPathPicker {
 sealed record Entry(string FullName,bool Directory) {
  public override string ToString()=>Directory?"Папка    "+Path.GetFileName(FullName):Path.GetFileName(FullName);
 }
 internal static bool? Pick(CommonItemDialog dialog,Window owner=null) {
  var host=StudioModalHost.Resolve(owner);
  if(host==null)return owner==null?dialog.ShowDialog():dialog.ShowDialog(owner);
  bool save=dialog is SaveFileDialog,folder=dialog is OpenFolderDialog;
  var file=dialog as FileDialog;
  var panel=new DockPanel{Margin=new Thickness(16)};
  var top=new DockPanel{Margin=new Thickness(0,0,0,8)};
  DockPanel.SetDock(top,Dock.Top);panel.Children.Add(top);
  var bottom=new StackPanel{Margin=new Thickness(0,8,0,0)};
  DockPanel.SetDock(bottom,Dock.Bottom);panel.Children.Add(bottom);
  var list=new ListBox{HorizontalContentAlignment=HorizontalAlignment.Stretch};
  panel.Children.Add(list);
  AutomationProperties.SetName(list,"Папки и файлы");
  var location=new TextBox();
  var name=new TextBox{Text=file?.FileName??"",Visibility=folder?Visibility.Collapsed:Visibility.Visible};
  AutomationProperties.SetName(location,"Путь к папке");
  AutomationProperties.SetName(name,"Имя файла");
  var filters=(file?.Filter??"").Split('|');
  var formats=new ComboBox{Visibility=filters.Length<2?Visibility.Collapsed:Visibility.Visible,MaxWidth=260};
  for(int i=1;i<filters.Length;i+=2)formats.Items.Add(filters[i-1]);
  formats.SelectedIndex=0;
  AutomationProperties.SetName(formats,"Формат файла");
  var error=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,4)};
  error.SetResourceReference(TextBlock.ForegroundProperty,"OrbitError");
  var footer=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
  bottom.Children.Add(name);bottom.Children.Add(error);bottom.Children.Add(footer);
  footer.Children.Add(formats);
  string directory=null;
  string[] Patterns()=>formats.SelectedIndex<0?["*.*"]:filters[2*formats.SelectedIndex+1].Split(';');
  void Go(string path) {
   try {
    var dir=new DirectoryInfo(path.Trim().Trim('"'));
    var entries=dir.EnumerateDirectories().Select(d=>new Entry(d.FullName,true)).OrderBy(d=>d.FullName).ToList();
    var patterns=Patterns();
    if(!folder)entries.AddRange(dir.EnumerateFiles().Where(f=>patterns.Any(p=>p=="*.*"||System.IO.Enumeration.FileSystemName.MatchesSimpleExpression(p,f.Name,true))).Select(f=>new Entry(f.FullName,false)).OrderBy(f=>f.FullName));
    directory=dir.FullName;location.Text=directory;list.ItemsSource=entries;
    if(!save)name.Clear();
    error.Text=entries.Count==0?"Папка пуста или нет подходящих файлов.":"";
   }catch(Exception ex){error.Text=ex.Message;}
  }
  void Accept() {
   try {
    if(directory==null||location.Text!=directory){Go(location.Text);return;}
    if(dialog is OpenFolderDialog folderDialog) {
     folderDialog.FolderName=list.SelectedItem is Entry selected?selected.FullName:directory;
    } else {
     if(string.IsNullOrWhiteSpace(name.Text)){error.Text="Укажите файл.";return;}
     string path=Path.GetFullPath(name.Text.Trim().Trim('"'),directory);
     if(Directory.Exists(path)){Go(path);return;}
     if(save&&!Path.HasExtension(path)&&Patterns()[0].StartsWith("*.")&&Patterns()[0]!="*.*")path+=Patterns()[0][1..];
     if(!save&&!File.Exists(path)){error.Text="Файл не найден.";return;}
     if(!Directory.Exists(Path.GetDirectoryName(path))){error.Text="Папка не найдена.";return;}
     if(save&&File.Exists(path)&&StudioModalHost.Confirm(owner,"Заменить файл?",path,"Заменить",isDanger:true)!=MessageBoxResult.Yes)return;
     file.FileName=path;
     if(formats.SelectedIndex>=0)file.FilterIndex=formats.SelectedIndex+1;
    }
    host.CloseTop(true);
   }catch(Exception ex){error.Text=ex.Message;}
  }
  Button Add(Panel row,string title,Action click) {
   var button=new Button{Content=title,Margin=new Thickness(4,0,4,0),Padding=new Thickness(10,5,10,5)};
   button.Click+=(_,_)=>click();row.Children.Add(button);return button;
  }
  Add(top,"Вверх",()=>{if(directory!=null&&Directory.GetParent(directory) is {} parent)Go(parent.FullName);});
  var drives=new ComboBox{ItemsSource=Directory.GetLogicalDrives(),Width=80,Margin=new Thickness(0,0,6,0)};
  AutomationProperties.SetName(drives,"Диск");
  drives.SelectionChanged+=(_,_)=>{if(drives.SelectedItem is string root)Go(root);};
  top.Children.Add(drives);top.Children.Add(location);
  Add(footer,"Отмена",()=>host.CloseTop(false));
  Add(footer,save?"Сохранить":folder?"Выбрать папку":"Открыть",Accept).SetResourceReference(FrameworkElement.StyleProperty,"OrbitPrimaryButton");
  location.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;Go(location.Text);}};
  name.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;Accept();}};
  formats.SelectionChanged+=(_,_)=>{if(directory!=null)Go(directory);};
  list.SelectionChanged+=(_,_)=>{if(list.SelectedItem is Entry{Directory:false} entry)name.Text=Path.GetFileName(entry.FullName);};
  void OpenSelected() {
   if(list.SelectedItem is not Entry entry)return;
   if(entry.Directory)Go(entry.FullName);else Accept();
  }
  list.MouseDoubleClick+=(_,_)=>OpenSelected();
  list.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;OpenSelected();}};
  Go(Directory.Exists(dialog.InitialDirectory)?dialog.InitialDirectory:Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
  var title=string.IsNullOrWhiteSpace(dialog.Title)?save?"Сохранить файл":folder?"Выбрать папку":"Открыть файл":dialog.Title;
  return host.ShowElement(title,panel,740,530);
 }
}
