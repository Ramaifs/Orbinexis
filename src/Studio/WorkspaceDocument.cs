using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
namespace Studio;

public sealed class ProjectConflictException(string path) : IOException("Проект изменён или удалён другим приложением. Исходный файл сохранён без изменений. " + path);

public sealed class WorkspaceDocument {
 string lastRead;

 public static string DefaultProjectsRoot => Path.Combine(AppContext.BaseDirectory,"Projects");
 public string FilePath { get; }
 public JsonObject Envelope { get; private set; }
 public JsonObject Settings => Envelope["settings"].AsObject();
 WorkspaceDocument(string path,JsonObject envelope) {FilePath=path;Envelope=envelope;}
 public static WorkspaceDocument Import(string source,string importsRoot) {
  var directory=Path.Combine(importsRoot,Guid.NewGuid().ToString("N"));Directory.CreateDirectory(directory);
  var backup=Path.Combine(directory,"original.json");File.Copy(source,backup);
  var text=File.ReadAllText(backup);
  var settings=SettingsDocument.Parse(text);
  var input=settings.Parent as JsonObject;
  var envelope=input??new JsonObject{["schemaVersion"]=1,["settings"]=settings};
  var sourceDirectory=Path.GetDirectoryName(Path.GetFullPath(source));
  var resources=input!=null?Path.Combine(sourceDirectory,"resources"):sourceDirectory;
  foreach(var name in new[]{"icons","User Scripts"}) {
   var from=Path.Combine(resources,name);
   if(Directory.Exists(from))CopyResources(from,Path.Combine(directory,"resources",name));
  }
  var result=new WorkspaceDocument(Path.Combine(directory,"studio.json"),envelope);result.Save();return result;
 }
 public static WorkspaceDocument Open(string path) {
  var content=File.ReadAllText(path);
  var settings=SettingsDocument.Parse(content);
  if(settings.Parent is not JsonObject envelope)throw new InvalidDataException("Для исходного AHPSettings.json используйте импорт копии.");
  return new WorkspaceDocument(Path.GetFullPath(path),envelope){lastRead=content};
 }
 internal static WorkspaceDocument TranslatorProject() {
  var path=Path.Combine(DefaultProjectsRoot,"ModuleTranslator","studio.json");
  if(File.Exists(path))return Open(path);
  var settings=new JsonObject{
   ["global"]=new JsonObject(),
   ["appProfiles"]=new JsonArray(new JsonObject{["name"]="Переводчик",["enable"]=true,
    ["ahkHandles"]=new JsonArray("ahk_group regApps"),["pieKeys"]=new JsonArray()})
  };
  Directory.CreateDirectory(Path.GetDirectoryName(path));
  var project=new WorkspaceDocument(path,new JsonObject{["schemaVersion"]=1,["settings"]=settings});
  project.Save();
  return project;
 }
 public void Save(){
  SettingsDocument.Parse(Envelope.ToJsonString());
  MenuAppearance.NormalizeLegacy(Settings);
  // Serialize competing Studio writers, including parallel installed and portable instances.
  string key=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
   System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(FilePath).ToUpperInvariant())));
  using var mutex=new Mutex(false,"Local\\Orbinexis.Project."+key);
  try {if(!mutex.WaitOne(3000))throw new IOException("Проект сейчас сохраняется в другом окне.");}
  catch(AbandonedMutexException) { }
  try {
   WriteChecked(FilePath,Envelope,temporary=>{
    string pending=File.ReadAllText(temporary);
    if(lastRead==null)File.Move(temporary,FilePath,false);
    else {
     if(!File.Exists(FilePath))throw new ProjectConflictException(FilePath);
     if(File.ReadAllText(FilePath)!=lastRead)throw new ProjectConflictException(FilePath);
     // Replace requires an existing destination, so a concurrent deletion cannot recreate it.
     File.Replace(temporary,FilePath,null);
    }
    lastRead=pending;
   });
  } finally {mutex.ReleaseMutex();}
 }
 public WorkspaceDocument SaveCopy(string root) {
  var directory=Path.Combine(root,"Copy-"+Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(directory);
  var resources=Path.Combine(Path.GetDirectoryName(FilePath),"resources");
  if(Directory.Exists(resources))CopyResources(resources,Path.Combine(directory,"resources"));
  var copy=new WorkspaceDocument(Path.Combine(directory,"studio.json"),Envelope.DeepClone().AsObject());
  copy.Save();
  return copy;
 }
 // Undo may restore an unfinished text edit; persistence validates the full document.
 public void Restore(JsonObject snapshot) {if(snapshot["schemaVersion"]?.GetValue<int>()!=1||snapshot["settings"] is not JsonObject)throw new InvalidDataException("Некорректный снимок проекта.");Envelope=(JsonObject)snapshot.DeepClone();}
 public static void WriteAtomic(string path,JsonNode document)=>
  WriteChecked(path,document,temporary=>File.Move(temporary,path,true));
 static void WriteChecked(string path,JsonNode document,Action<string> commit) {
  var temporary=path+"."+Guid.NewGuid().ToString("N")+".tmp";
  try {
   using(var stream=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
    using(var writer=new Utf8JsonWriter(stream,new JsonWriterOptions{Indented=true}))document.WriteTo(writer);
    stream.Flush(true);
   }
   commit(temporary);
  } finally {if(File.Exists(temporary))File.Delete(temporary);}
 }
 public static void CopyResources(string source,string target) {
  if((File.GetAttributes(source)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Ссылки на каталоги ресурсов не поддерживаются.");
  Directory.CreateDirectory(target);
  foreach(var file in Directory.GetFiles(source)) {
   if((File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Обнаружена ссылка на ресурс.");
   File.Copy(file,Path.Combine(target,Path.GetFileName(file)));
  }
  foreach(var directory in Directory.GetDirectories(source))CopyResources(directory,Path.Combine(target,Path.GetFileName(directory)));
 }
}
