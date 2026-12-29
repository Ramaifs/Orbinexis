using System.IO;
using System.IO.Compression;

namespace OrbinexisSetup;

// A sibling directory keeps moves on the target volume. Only files of the payload are exchanged.
internal sealed class InstallTransaction : IDisposable {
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
   var parts=rel.Split(Path.DirectorySeparatorChar);
   if(parts.Any(p=>p.Length==0||p.Contains(':')||p.EndsWith('.')||p.EndsWith(' ')))
    throw new InvalidDataException("Некорректный путь в архиве. "+rel);
   if(parts[0].Equals("Settings",StringComparison.OrdinalIgnoreCase)||
      parts[0].Equals("Projects",StringComparison.OrdinalIgnoreCase))continue;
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
 internal void Commit(Action beforeReplace,Action<int> onInstalled=null) {
  string[] files=Directory.GetFiles(Stage,"*",SearchOption.AllDirectories)
   .Select(f=>Path.GetRelativePath(Stage,f)).OrderBy(p=>p=="orbinexis-install.json"?2:p=="Studio.exe"?1:0).ToArray();
  foreach(string rel in files) {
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
  } catch(Exception failure) {
   var errors=new List<Exception>();
   foreach(var (path,old) in moved) {
    try {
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
