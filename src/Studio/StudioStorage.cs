using System.Diagnostics;
using System.IO;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Studio;

internal static class StudioStorage {
 internal sealed record Candidate(string Folder,string Label,long Bytes,DateTime Modified,string[] Files);
 static readonly HashSet<string> SessionFiles=new(StringComparer.OrdinalIgnoreCase){
  "PieMenu.exe","AHPSettings.json","profile-diagnostics.json","translator-connection.json",
  "translator-status.txt","AutoHotkey.exe"
 };
 static bool Plain(string path)=>(File.GetAttributes(path)&FileAttributes.ReparsePoint)==0;
 static bool Available(string file) {
  try {using var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.None);return true;}
  catch(Exception e)when(e is IOException or UnauthorizedAccessException){return false;}
 }
 static bool Active(string path) {
  foreach(var proc in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(path))) {
   using(proc) {
    try {if(string.Equals(proc.MainModule?.FileName,path,StringComparison.OrdinalIgnoreCase))return true;}
    catch(InvalidOperationException){}
    catch(System.ComponentModel.Win32Exception){return true;}
   }
  }
  return false;
 }
 static Candidate Inspect(string folder,bool installer,string activeConfig) {
  if(!Plain(folder))return null;
  var files=new List<string>();
  string label;
  var entries=Directory.GetFileSystemEntries(folder);
  if(installer) {
   if(Directory.GetCreationTimeUtc(folder)>DateTime.UtcNow.AddDays(-1)||entries.Length!=1||!Plain(entries[0])||!File.Exists(entries[0]))return null;
   var match=Regex.Match(Path.GetFileName(entries[0]),@"^OrbinexisStudio-(\d+(?:\.\d+){1,3})-Setup\.exe$");
   if(!match.Success||Active(entries[0]))return null;
   label="v"+match.Groups[1].Value;
   files.Add(entries[0]);
  } else {
   string config=Path.Combine(folder,"AHPSettings.json"),exe=Path.Combine(folder,"PieMenu.exe");
   if(config.Equals(activeConfig,StringComparison.OrdinalIgnoreCase)||!File.Exists(config)||!File.Exists(exe)||Active(exe))return null;
   foreach(string item in entries) {
    if(!Plain(item))return null;
    if(File.Exists(item)) {
     if(!SessionFiles.Contains(Path.GetFileName(item)))return null;
     files.Add(item);
    } else {
     string name=Path.GetFileName(item);
     if(name is not ("icons" or "scripts"))return null;
     foreach(var asset in Directory.GetFileSystemEntries(item)) {
      if(!Plain(asset)||!File.Exists(asset))return null;
      string ext=Path.GetExtension(asset).ToLowerInvariant();
      if(name=="icons"?ext is not (".png" or ".ico" or ".jpg" or ".jpeg"):ext!=".ahk")return null;
      files.Add(asset);
     }
    }
   }
   var diagnostics=Path.Combine(folder,"profile-diagnostics.json");
   if(!File.Exists(diagnostics))return null;
   var info=JsonNode.Parse(File.ReadAllText(diagnostics));
   if(info?["hookActive"]?.ToString()!="1"||!string.IsNullOrEmpty(info?["error"]?.ToString()))return null;
   label=Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(folder)));
  }
  if(!files.All(Available))return null;
  return new(folder,label,files.Sum(f=>new FileInfo(f).Length),files.Max(File.GetLastWriteTimeUtc),
   files.OrderBy(f=>f,StringComparer.OrdinalIgnoreCase).ToArray());
 }
 internal static List<Candidate> Scan(string root,bool installers,string activeConfig=null) {
  var result=new List<Candidate>();
  if(!Directory.Exists(root)||!Plain(root))return result;
  string prefix=installers?"OrbinexisStudio-Update-":"";
  foreach(var dir in Directory.EnumerateDirectories(root,prefix+"*")) {
   string name=Path.GetFileName(dir);
   if(!Guid.TryParseExact(name[prefix.Length..],"N",out _))continue;
   try {
    var entry=Inspect(dir,installers,activeConfig);
    if(entry!=null)result.Add(entry);
   }catch(Exception e)when(e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException){}
  }
  var ordered=result.OrderByDescending(c=>c.Modified).ThenBy(c=>c.Folder).ToList();
  // Keep the most recent completed, working session in addition to the live one.
  return ordered.Skip(installers?0:1).Where(c=>c.Modified<DateTime.UtcNow-(installers?TimeSpan.FromDays(1):TimeSpan.FromMinutes(10))).ToList();
 }
 internal static long Remove(string root,bool installers,string activeConfig,IEnumerable<Candidate> approved) {
  var current=Scan(root,installers,activeConfig).ToDictionary(c=>c.Folder);
  long removed=0;
  foreach(var item in approved) {
   if(!current.TryGetValue(item.Folder,out var now)||now.Modified!=item.Modified||
      item.Bytes!=now.Bytes||!item.Files.SequenceEqual(now.Files))continue;
   var checkedAgain=Inspect(item.Folder,installers,activeConfig);
   if(checkedAgain==null||!checkedAgain.Files.SequenceEqual(item.Files)||checkedAgain.Modified!=item.Modified||checkedAgain.Bytes!=item.Bytes)continue;
   foreach(var file in item.Files) {
    if(!Plain(item.Folder)||!Plain(Path.GetDirectoryName(file))||!Plain(file))throw new IOException("Содержимое папки изменилось.");
    File.Delete(file);
   }
   foreach(var sub in Directory.GetDirectories(item.Folder))
    if(Plain(sub)&&Path.GetFileName(sub) is "icons" or "scripts")Directory.Delete(sub,false);
   Directory.Delete(item.Folder,false);
   removed+=item.Bytes;
  }
  return removed;
 }
}

public sealed partial class StudioWindow {
 void AddStorageCard(StackPanel panel) {
  var (card,body,_)=BuildOptimizationCard("Очистка файлов","Открытый проект и загруженные обновления",
   Color.FromRgb(116,222,191),"M4 6 H20 M9 6 V3 H15 V6 M6 6 L7 21 H17 L18 6 M10 10 V17 M14 10 V17","Вручную");
  card.Margin=new Thickness(0,12,0,0);
  panel.Children.Add(card);
  var hint=new TextBlock{Text="Сохраняются активная и последняя рабочая сессии. Установщики доступны для удаления через сутки после загрузки.",
   TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,6,0,10)};
  body.Children.Add(hint);
  var actions=new WrapPanel();
  body.Children.Add(actions);
  void Add(string title,bool installers) {
   var button=new Button{Content=title,Padding=new Thickness(12,6,12,6),Margin=new Thickness(0,0,8,6)};
   actions.Children.Add(button);
   button.Click+=async (_,_)=>{
    if(!installers&&document==null){hint.Text="Сначала откройте проект.";return;}
    string root=installers?Path.GetTempPath():Path.Combine(Path.GetDirectoryName(document.FilePath),"runtime");
    string config=runtime.ConfigurationPath;
    actions.IsEnabled=false;
    hint.Text="Проверка файлов…";
    try {
     var items=await Task.Run(()=>StudioStorage.Scan(root,installers,config));
     if(items.Count==0){hint.Text=title+" · нет файлов для удаления.";return;}
     double size=items.Sum(i=>i.Bytes)/1048576d;
     hint.Text=$"{title} · {items.Count} · {size:F2} МиБ";
     var rows=items.Take(8).Select(i=>$"{i.Label} · {i.Modified.ToLocalTime():g} · {i.Bytes/1048576d:F2} МиБ");
     var details=string.Join("\n",rows)+(items.Count>8?$"\nЕщё · {items.Count-8}":"");
     if(!IsVisible||StudioModalHost.Notify(this,$"{root}\n\n{details}\n\nУдалить {items.Count} папок и освободить {size:F2} МиБ?",
      title,MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
     config=runtime.ConfigurationPath;
     long bytes=await Task.Run(()=>StudioStorage.Remove(root,installers,config,items));
     hint.Text=$"Освобождено {bytes/1048576d:F2} МиБ. Изменённые и занятые файлы пропущены.";
    } catch(Exception error){hint.Text="Проверка или очистка прервана. "+error.Message;}
    finally{actions.IsEnabled=true;}
   };
  }
  Add("Старые сессии Runtime",false);
  Add("Старые установщики",true);
 }
}
