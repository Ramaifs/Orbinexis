using System.IO;
using System.Text.Json.Nodes;

namespace Studio;

public sealed record MissingIconUsage(
 int ProfileIndex,
 string ProfileName,
 int KeyIndex,
 string MenuName,
 int MenuIndex,
 int SectorIndex,
 string SectorLabel,
 string MissingPath
);

public sealed record IconMatchCandidate(
 string MissingPath,
 IReadOnlyList<MissingIconUsage> Usages,
 IReadOnlyList<string> MatchingFiles,
 string SelectedFile
);

public static class IconRecovery {
 public static List<MissingIconUsage> FindMissing(JsonObject settings,string projectDirectory,string assetsRoot) {
  var result=new List<MissingIconUsage>();
  if(settings==null)return result;
  var profiles=SettingsDocument.Array(settings,"appProfiles");
  for(int pIdx=0;pIdx<profiles.Count;pIdx++) {
   var profile=profiles[pIdx];
   string pName=profile["name"]?.ToString()??$"Профиль {pIdx+1}";
   var keys=SettingsDocument.Array(profile,"pieKeys");
   for(int kIdx=0;kIdx<keys.Count;kIdx++) {
    var key=keys[kIdx];
    string keyName=key["name"]?.ToString()??$"Меню {kIdx+1}";
    var menus=SettingsDocument.Array(key,"pieMenus");
    for(int mIdx=0;mIdx<menus.Count;mIdx++) {
     var funcs=SettingsDocument.Array(menus[mIdx],"functions");
     for(int sIdx=0;sIdx<funcs.Count;sIdx++) {
      string path=funcs[sIdx]?["icon"]?["filePath"]?.ToString()?.Trim()??"";
      if(string.IsNullOrEmpty(path))continue;
      if(IconFiles.Resolve(projectDirectory,assetsRoot,path)!=null)continue;
      string label=funcs[sIdx]?["label"]?.ToString();
      if(string.IsNullOrWhiteSpace(label))label=sIdx==0?"Центр":$"Сектор {sIdx}";
      string mLabel=mIdx==0?keyName:$"{keyName} / Подменю {mIdx}";
      result.Add(new(pIdx,pName,kIdx,mLabel,mIdx,sIdx,label,path));
     }
    }
   }
  }
  return result;
 }

 public static List<IconMatchCandidate> MatchInFolder(IReadOnlyList<MissingIconUsage> missing,string folder) {
  var candidates=new List<IconMatchCandidate>();
  if(missing==null||missing.Count==0||string.IsNullOrWhiteSpace(folder)||!Directory.Exists(folder))return candidates;
  var byFileName=new Dictionary<string,List<string>>(StringComparer.OrdinalIgnoreCase);
  foreach(string file in Directory.EnumerateFiles(folder,"*.png",new EnumerationOptions{RecurseSubdirectories=true,AttributesToSkip=FileAttributes.ReparsePoint})) {
   string name=Path.GetFileName(file);
   if(!byFileName.TryGetValue(name,out var bucket)){bucket=new();byFileName[name]=bucket;}
   bucket.Add(file);
  }
  foreach(var group in missing.GroupBy(u=>u.MissingPath,StringComparer.OrdinalIgnoreCase)) {
   string missingPath=group.Key;
   string targetFile=Path.GetFileName(missingPath.Replace('\\','/'));
   var matches=byFileName.TryGetValue(targetFile,out var found)?found.OrderBy(f=>f,StringComparer.OrdinalIgnoreCase).ToList():new List<string>();
   string best=PickBestMatch(missingPath,matches);
   candidates.Add(new(missingPath,group.ToList(),matches,best));
  }
  return candidates;
 }

 static string PickBestMatch(string missingPath,IReadOnlyList<string> matches) {
  if(matches.Count==0)return null;
  if(matches.Count==1)return matches[0];
  string normalizedTarget=missingPath.Replace('\\','/').TrimStart('/');
  return matches.OrderByDescending(file=>{
   string norm=file.Replace('\\','/');
   int score=0;
   for(int i=1;i<=Math.Min(norm.Length,normalizedTarget.Length);i++) {
    if(char.ToLowerInvariant(norm[^i])==char.ToLowerInvariant(normalizedTarget[^i]))score++;
    else break;
   }
   return score;
  }).First();
 }

 public static int ApplyMatches(JsonObject settings,string projectIconsDir,IReadOnlyList<(string MissingPath,string SourceFile)> selections) {
  if(settings==null||selections==null||selections.Count==0)return 0;
  Directory.CreateDirectory(projectIconsDir);
  var remap=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
  foreach(var (missingPath,sourceFile) in selections) {
   if(string.IsNullOrWhiteSpace(missingPath)||string.IsNullOrWhiteSpace(sourceFile)||!File.Exists(sourceFile))continue;
   string imported=IconImport.Copy(sourceFile,projectIconsDir);
   remap[missingPath]=imported;
  }
  if(remap.Count==0)return 0;
  int updated=0;
  foreach(var profile in SettingsDocument.Array(settings,"appProfiles"))
   foreach(var key in SettingsDocument.Array(profile,"pieKeys"))
    foreach(var menu in SettingsDocument.Array(key,"pieMenus"))
     foreach(var sector in SettingsDocument.Array(menu,"functions")) {
      string current=sector?["icon"]?["filePath"]?.ToString()?.Trim()??"";
      if(remap.TryGetValue(current,out string replacement)) {
       sector["icon"]??=new JsonObject();
       sector["icon"]["filePath"]=replacement;
       updated++;
      }
     }
  return updated;
 }
}
