using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Studio;

internal static class ProjectRecovery {
 internal static string Location(string project) {
  string key=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(project).ToUpperInvariant())));
  return Path.Combine(StudioPreferences.DefaultRoot,"Drafts",key+".json");
 }
 internal static void Write(WorkspaceDocument project) {
  string path=Location(project.FilePath);
  Directory.CreateDirectory(Path.GetDirectoryName(path));
  WorkspaceDocument.WriteAtomic(path,new JsonObject{
   ["project"]=Path.GetFullPath(project.FilePath),["draft"]=project.Envelope.DeepClone()
  });
 }
 internal static JsonObject Read(string project) {
  var path=Location(project);
  if(!File.Exists(path))return null;
  var data=JsonNode.Parse(File.ReadAllText(path));
  if(!string.Equals(data?["project"]?.ToString(),Path.GetFullPath(project),StringComparison.OrdinalIgnoreCase)||
     data?["draft"] is not JsonObject draft||draft["schemaVersion"]?.ToString()!="1")
   throw new InvalidDataException("Проверьте файл черновика "+path);
  SettingsDocument.Parse(draft.ToJsonString());
  return draft.DeepClone().AsObject();
 }
}

public sealed partial class StudioWindow {
 DispatcherTimer recoveryTimer;
 void QueueRecovery() {
  if(!dirty){ClearRecovery();return;}
  if(recoveryTimer==null) {
   recoveryTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(850)};
   recoveryTimer.Tick+=(_,_)=>FlushRecovery();
  }
  // Throttle rather than restart on every keystroke during a long edit.
  if(!recoveryTimer.IsEnabled)recoveryTimer.Start();
 }
 void FlushRecovery() {
  recoveryTimer?.Stop();
  if(!dirty||document==null)return;
  try {ProjectRecovery.Write(document);}
  catch(Exception e){status.Text="Не удалось записать черновик. "+e.Message;}
 }
 void ClearRecovery() {
  recoveryTimer?.Stop();
  if(document==null)return;
  try {File.Delete(ProjectRecovery.Location(document.FilePath));}
  catch(IOException e){status.Text=e.Message;}
  catch(UnauthorizedAccessException e){status.Text=e.Message;}
 }
 string CompareSummary(JsonObject saved,JsonObject draft) {
  var rows=CompareVersions(saved.DeepClone().AsObject(),draft.DeepClone().AsObject());
  string Short(string value)=>value?.Length>52?value[..49]+"…":value;
  return rows.Count==0?"Версии совпадают.":string.Join("\n",rows.Take(6).Select(r=>
   $"{r.Label} · {Short(r.OldValue)} → {Short(r.NewValue)}"))+(rows.Count>6?$"\nЕщё изменений · {rows.Count-6}":"");
 }
 string VersionChoice(string title,string summary,params string[] choices) {
  var body=new StackPanel{Margin=new Thickness(22)};
  var dialog=new Window{Title=title,Width=590,SizeToContent=SizeToContent.Height,MaxHeight=620,
   Content=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},
   WindowStartupLocation=IsVisible?WindowStartupLocation.CenterOwner:WindowStartupLocation.CenterScreen};
  if(IsVisible)dialog.Owner=this;
  StudioTheme.Apply(dialog);
  dialog.SetResourceReference(BackgroundProperty,"OrbitSurface");
  dialog.SetResourceReference(ForegroundProperty,"OrbitText");
  body.Children.Add(new TextBlock{Text=title,FontSize=19,FontWeight=FontWeights.SemiBold});
  body.Children.Add(new TextBlock{Text=summary,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,12,0,18)});
  var actions=new WrapPanel();
  body.Children.Add(actions);
  string result=null;
  foreach(string label in choices) {
   var button=new Button{Content=label,Margin=new Thickness(0,4,8,0),Padding=new Thickness(10,6,10,6)};
   if(label is "Восстановить" or "Сохранить копию")button.SetResourceReference(StyleProperty,"OrbitPrimaryButton");
   button.Click+=(_,_)=>{result=label;StudioModalHost.Close(dialog,true);};
   actions.Children.Add(button);
  }
  StudioModalHost.Show(this,dialog);
  return result;
 }
 void OfferRecovery() {
  try {
   var draft=ProjectRecovery.Read(document.FilePath);
   if(draft==null)return;
   if(JsonNode.DeepEquals(draft,document.Envelope)){ClearRecovery();return;}
   var stamp=File.GetLastWriteTime(ProjectRecovery.Location(document.FilePath));
   var choice=VersionChoice("Найден несохранённый черновик",
    $"{document.FilePath}\n{stamp:g}\n\nНа диске → в черновике\n"+CompareSummary(document.Envelope,draft)+
    "\n\nВосстановление откроет изменения в редакторе. Файл на диске останется прежним до сохранения.",
    "Восстановить","Открыть файл","Удалить черновик");
   if(choice=="Восстановить") {
    document.Restore(draft);
    Load(document,false);
    MarkDirty();
    status.Text="Черновик восстановлен. Проверьте изменения перед сохранением.";
   } else if(choice=="Удалить черновик")ClearRecovery();
   else status.Text="Открыта сохранённая версия. Новые правки заменят прежний черновик.";
  } catch(Exception e){status.Text="Черновик не восстановлен. "+e.Message;}
 }
 string ResolveSaveConflict() {
  FlushRecovery();
  WorkspaceDocument disk=null;
  string comparison;
  try {
   disk=WorkspaceDocument.Open(document.FilePath);
   comparison=CompareSummary(disk.Envelope,document.Envelope);
  } catch(Exception e){comparison="Не удалось прочитать файл. "+e.Message;}
  const string copy="Сохранить копию",reload="Загрузить с диска";
  string choice=VersionChoice("Проект изменён вне Studio",
   document.FilePath+"\n\nНа диске → в редакторе\n"+comparison+
   "\n\nКопия сохранится в отдельном проекте вместе с ресурсами. При загрузке с диска текущие правки будут отброшены.",
   disk==null?[copy,"Отмена"]:[copy,reload,"Отмена"]);
  if(choice==copy) {
   var saved=document.SaveCopy(WorkspaceDocument.DefaultProjectsRoot);
   ClearRecovery();
   Load(saved);
   return "Открыта сохранённая копия · "+saved.FilePath;
  } else if(choice==reload&&disk!=null) {
   ClearRecovery();
   Load(disk);
   return "Открыта версия с диска · "+disk.FilePath;
  }
  return "Сохранение отменено. Черновик оставлен в редакторе.";
 }
}
