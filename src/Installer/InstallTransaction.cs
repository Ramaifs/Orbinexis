using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace OrbinexisSetup;

// A sibling directory keeps moves on the target volume. Only files of the payload are exchanged.
internal sealed class InstallTransaction : IDisposable {
 internal const string FileManifestName="orbinexis-files.json";
 readonly string target,work,backup;
 readonly Mutex gate;
 bool keep;
 internal string Stage {get;}
 internal InstallTransaction(string destination) {
  target=Path.TrimEndingDirectorySeparator(Path.GetFullPath(destination));
  var parent=Directory.GetParent(target)??throw new InvalidDataException("Выберите отдельную папку программы.");
  work=Path.Combine(parent.FullName,".Orbinexis-"+Guid.NewGuid().ToString("N"));
  Stage=Path.Combine(work,"new");
  backup=Path.Combine(work,"previous");
  gate=new Mutex(false,@"Local\Orbinexis.Setup.Install");
  try {
   if(!gate.WaitOne(0)){gate.Dispose();throw new IOException("Уже выполняется установка Orbinexis.");}
  } catch(AbandonedMutexException){}
 }
 static void CheckDirectory(string dir) {
  if(Directory.Exists(dir)&&(File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)
   throw new IOException("Выберите папку без ссылок. "+dir);
 }
 internal static bool IsUserDataPath(string rel) {
  var parts=rel.Replace('/',Path.DirectorySeparatorChar).Split(Path.DirectorySeparatorChar);
  return parts.Length>0&&(parts[0].Equals("Settings",StringComparison.OrdinalIgnoreCase)||parts[0].Equals("Projects",StringComparison.OrdinalIgnoreCase));
 }
 internal static bool IsSafeRelativePath(string rel) {
  if(string.IsNullOrWhiteSpace(rel)||Path.IsPathRooted(rel))return false;
  var parts=rel.Replace('/',Path.DirectorySeparatorChar).Split(Path.DirectorySeparatorChar);
  return parts.All(p=>p.Length>0&&p!="."&&p!=".."&&!p.Contains(':')&&!p.EndsWith('.')&&!p.EndsWith(' '));
 }
 static bool IsReservedMetaFile(string rel)=>
  rel.Equals(FileManifestName,StringComparison.OrdinalIgnoreCase)||
  rel.Equals("orbinexis-install.json",StringComparison.OrdinalIgnoreCase)||
  rel.Equals("Uninstall-Orbinexis.cmd",StringComparison.OrdinalIgnoreCase);
 static readonly uint[] crcTable=Enumerable.Range(0,256).Select(i=>{
  uint r=(uint)i;
  for(int n=0;n<8;n++)r=(r&1)==0?r>>1:(r>>1)^0xEDB88320u;
  return r;
 }).ToArray();
 static void Verify(string file,ZipArchiveEntry entry,byte[] buffer) {
  using var input=File.OpenRead(file);
  uint crc=uint.MaxValue;
  int read;
  while((read=input.Read(buffer))>0)
   for(int i=0;i<read;i++)crc=crcTable[(crc^buffer[i])&255]^(crc>>8);
  if(input.Length!=entry.Length||~crc!=entry.Crc32)throw new InvalidDataException("Повреждён файл "+entry.FullName);
 }
 internal void Prepare(ZipArchive archive,IProgress<(int Percent,string Message)> progress) {
  CheckDirectory(target);
  Directory.CreateDirectory(Stage);
  var buffer=new byte[128*1024];
  int index=0;
  foreach(var entry in archive.Entries) {
   index++;
   string rel=entry.FullName.Replace('/',Path.DirectorySeparatorChar);
   if(string.IsNullOrEmpty(entry.Name))continue;
   if(!IsSafeRelativePath(rel))
    throw new InvalidDataException("Некорректный путь в архиве. "+rel);
   if(IsUserDataPath(rel))continue;
   var dest=Path.Combine(Stage,rel);
   Directory.CreateDirectory(Path.GetDirectoryName(dest));
   entry.ExtractToFile(dest,false);
   Verify(dest,entry,buffer);
   if(index%8==0||index==archive.Entries.Count)
    progress?.Report((5+index*65/archive.Entries.Count,$"Распаковка и проверка · {index} из {archive.Entries.Count}"));
  }
  foreach(var name in new[]{"Studio.exe",@"runtime\modern\PieMenu.exe"}) {
   using var exe=File.OpenRead(Path.Combine(Stage,name));
   if(exe.ReadByte()!='M'||exe.ReadByte()!='Z')throw new InvalidDataException("Некорректный файл "+name);
  }
 }
 static string[] ReadPreviousManifest(string targetDir) {
  string path=Path.Combine(targetDir,FileManifestName);
  if(!File.Exists(path))return [];
  try {
   var items=JsonSerializer.Deserialize<string[]>(File.ReadAllText(path,Encoding.UTF8));
   if(items==null)return [];
   return items.Select(p=>p.Replace('/',Path.DirectorySeparatorChar))
    .Where(p=>IsSafeRelativePath(p)&&!IsUserDataPath(p)&&!IsReservedMetaFile(p))
    .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
  } catch {
   return [];
  }
 }
 internal void Commit(Action beforeReplace,Action<int> onInstalled=null) {
  string[] tracked=Directory.GetFiles(Stage,"*",SearchOption.AllDirectories)
   .Select(f=>Path.GetRelativePath(Stage,f))
   .Where(p=>!IsUserDataPath(p)&&!IsReservedMetaFile(p))
   .OrderBy(p=>p,StringComparer.OrdinalIgnoreCase).ToArray();
  File.WriteAllText(Path.Combine(Stage,FileManifestName),
   JsonSerializer.Serialize(tracked,new JsonSerializerOptions{WriteIndented=true}),new UTF8Encoding(false));

  string[] files=Directory.GetFiles(Stage,"*",SearchOption.AllDirectories)
   .Select(f=>Path.GetRelativePath(Stage,f))
   .OrderBy(p=>p==FileManifestName?3:p=="orbinexis-install.json"?2:p=="Studio.exe"?1:0).ToArray();
  var incomingSet=new HashSet<string>(files,StringComparer.OrdinalIgnoreCase);
  string[] obsolete=ReadPreviousManifest(target)
   .Where(rel=>!incomingSet.Contains(rel))
   .Where(rel=>File.Exists(Path.Combine(target,rel)))
   .ToArray();

  foreach(string rel in files.Concat(obsolete)) {
   string dest=Path.Combine(target,rel);
   for(var parent=Path.GetDirectoryName(dest);parent!=null;parent=Path.GetDirectoryName(parent)) {
    CheckDirectory(parent);
    if(parent.Equals(target,StringComparison.OrdinalIgnoreCase))break;
   }
   if(Directory.Exists(dest)||File.Exists(dest)&&(File.GetAttributes(dest)&FileAttributes.ReparsePoint)!=0)
    throw new IOException("Проверьте путь к файлу "+dest);
  }
  beforeReplace();
  var moved=new Stack<(string path,string old)>();
  var obsoleteDirs=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  try {
   foreach(string rel in files) {
    string dest=Path.Combine(target,rel);
    Directory.CreateDirectory(Path.GetDirectoryName(dest));
    string old=null;
    if(File.Exists(dest)) {
     if(rel.StartsWith(@"Projects\",StringComparison.OrdinalIgnoreCase))
      throw new IOException("Папка стартового проекта уже используется.");
     old=Path.Combine(backup,rel);
     Directory.CreateDirectory(Path.GetDirectoryName(old));
     File.Move(dest,old);
    }
    if(old!=null)moved.Push((dest,old));
    File.Move(Path.Combine(Stage,rel),dest);
    if(old==null)moved.Push((dest,null));
    onInstalled?.Invoke(moved.Count);
   }
   foreach(string rel in obsolete) {
    string dest=Path.Combine(target,rel);
    string old=Path.Combine(backup,rel);
    Directory.CreateDirectory(Path.GetDirectoryName(old));
    File.Move(dest,old);
    moved.Push((dest,old));
    for(var dir=Path.GetDirectoryName(dest);dir!=null&&!dir.Equals(target,StringComparison.OrdinalIgnoreCase);dir=Path.GetDirectoryName(dir))
     obsoleteDirs.Add(dir);
   }
   foreach(string dir in obsoleteDirs.OrderByDescending(d=>d.Length)) {
    try {
     if(Directory.Exists(dir)&&!Directory.EnumerateFileSystemEntries(dir).Any())
      Directory.Delete(dir);
    } catch(IOException){} catch(UnauthorizedAccessException){}
   }
  } catch(Exception failure) {
   var errors=new List<Exception>();
   foreach(var (path,old) in moved) {
    try {
     Directory.CreateDirectory(Path.GetDirectoryName(path));
     if(old!=null)File.Move(old,path,true);
     else File.Delete(path);
    } catch(Exception ex){errors.Add(ex);}
   }
   if(errors.Count!=0) {
    keep=true;
    throw new IOException("Не удалось полностью вернуть прежние файлы. Резервная папка "+backup,
     new AggregateException(errors.Prepend(failure)));
   }
   throw new IOException("Установка отменена. Прежние файлы восстановлены. "+failure.Message,failure);
  }
 }
 public void Dispose() {
  try {
   if(!keep&&Directory.Exists(work))Directory.Delete(work,true);
  } catch(IOException){}catch(UnauthorizedAccessException){}
  finally {gate.ReleaseMutex();gate.Dispose();}
 }
}
