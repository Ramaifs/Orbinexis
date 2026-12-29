using System.IO;
using System.Text;
using System.Text.Json;

namespace Studio;

public sealed record OcrScriptStats(int Han,int Kana,int Hangul,int Cyrillic,int Latin,int TotalLetters);

public sealed record OcrCandidateScore(string Language,double Score,OcrScriptStats Stats);

public sealed record OcrRouteDecision(string PrimaryEngine,string FallbackEngine,string Reason);

internal static class OcrHeuristics {
 internal const int DefaultModelCacheLimit=4;

 internal static OcrRouteDecision ResolveRoute(string configuredEngine,string preferredLang,bool localReady) {
  string mode=string.IsNullOrWhiteSpace(configuredEngine)?"Windows":configuredEngine.Trim();
  if(string.Equals(mode,"Auto",StringComparison.OrdinalIgnoreCase)) {
   if(localReady)
    return new("Local","Windows","Автовыбор: локальные пакеты OCR готовы, резерв — Windows OCR");
   return new("Windows",null,"Автовыбор: используется Windows OCR (локальные пакеты не установлены)");
  }
  if(string.Equals(mode,"Windows",StringComparison.OrdinalIgnoreCase))
   return new("Windows",null,"Явно выбран Windows OCR");
  if(string.Equals(mode,"Local",StringComparison.OrdinalIgnoreCase))
   return new("Local",null,"Явно выбран локальный OCR (RapidOCR + Tesseract)");
  return new(mode,null,$"Явно выбран движок {mode}");
 }

 internal static OcrScriptStats AnalyzeScript(string text) {
  if(string.IsNullOrEmpty(text))return new(0,0,0,0,0,0);
  int han=0,kana=0,hangul=0,cyr=0,lat=0;
  foreach(var rune in text.EnumerateRunes()) {
   int v=rune.Value;
   if(v is (>=0x3040 and <=0x309F) or (>=0x30A0 and <=0x30FF) or (>=0x31F0 and <=0x31FF))kana++;
   else if(v is (>=0x4E00 and <=0x9FFF) or (>=0x3400 and <=0x4DBF))han++;
   else if(v is (>=0xAC00 and <=0xD7AF) or (>=0x1100 and <=0x11FF))hangul++;
   else if(v is >=0x0400 and <=0x04FF)cyr++;
   else if(v is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or (>=0x00C0 and <=0x024F))lat++;
  }
  return new(han,kana,hangul,cyr,lat,han+kana+hangul+cyr+lat);
 }

 internal static bool ShouldNotExitEarlyOnRapidOcr(string rapidOcrText,bool jpnInstalled,string explicitLang) {
  if(!string.IsNullOrEmpty(explicitLang))return false;
  var stats=AnalyzeScript(rapidOcrText);
  if(stats.Kana>0)return true; // Definitely Japanese hiragana/katakana present
  if(jpnInstalled&&stats.Han>0)return true; // Pure kanji could be Japanese; evaluate jpn too
  if(stats.Hangul>0||stats.Cyrillic>0)return true; // Mixed non-Chinese scripts present
  return false;
 }

 internal static double ScoreLineForLanguage(string text,string langCode,double confidence=80.0) {
  var stats=AnalyzeScript(text);
  if(stats.TotalLetters==0)return 0;
  string code=(langCode??"").ToLowerInvariant();
  double baseScore=Math.Max(1.0,confidence)*0.25;
  return code switch {
   "ja" or "jpn"=>baseScore+stats.Kana*12.0+stats.Han*5.5-stats.Cyrillic*4.0-stats.Hangul*5.0,
   "zh" or "chi_sim"=>baseScore+stats.Han*6.5-stats.Kana*18.0-stats.Hangul*5.0-stats.Cyrillic*4.0,
   "ko" or "kor"=>baseScore+stats.Hangul*11.0-stats.Kana*8.0-stats.Cyrillic*4.0,
   "ru" or "rus" or "uk" or "ukr"=>baseScore+stats.Cyrillic*7.0+stats.Latin*1.0-stats.Han*5.0-stats.Kana*5.0,
   _=>baseScore+stats.Latin*5.5-stats.Cyrillic*4.0-stats.Han*5.0-stats.Kana*5.0
  };
 }

 internal static string[] FindCloseCandidates(IReadOnlyList<OcrCandidateScore> scores,double relativeMargin=0.18) {
  if(scores==null||scores.Count<2)return [];
  var ordered=scores.Where(s=>s.Score>0).OrderByDescending(s=>s.Score).ToList();
  if(ordered.Count<2)return [];
  var best=ordered[0];
  var second=ordered[1];
  if(string.Equals(best.Language,second.Language,StringComparison.OrdinalIgnoreCase))return [];
  if(second.Score>=best.Score*(1.0-relativeMargin))
   return [best.Language,second.Language];
  return [];
 }

 internal static string[] OrderModelsByRecent(IEnumerable<string> models,IReadOnlyList<string> recentLangCodes) {
  var list=models?.Distinct(StringComparer.OrdinalIgnoreCase).ToList()??new List<string>();
  if(list.Count<=1||recentLangCodes==null||recentLangCodes.Count==0)return list.ToArray();
  var rank=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
  for(int i=0;i<recentLangCodes.Count;i++) {
   string code=recentLangCodes[i];
   if(!rank.ContainsKey(code))rank[code]=i;
  }
  return list
   .Select((model,idx)=>(model,idx,code:OcrPackages.CodeFor(model)??model))
   .OrderBy(x=>rank.TryGetValue(x.code,out int r)?r:rank.TryGetValue(x.model,out int r2)?r2:int.MaxValue)
   .ThenBy(x=>x.idx)
   .Select(x=>x.model)
   .ToArray();
 }
}

internal static class OcrRecentLanguages {
 const int MaxEntries=8;
 static string FilePath(string rootOverride=null)=>Path.Combine(rootOverride??TranslationModels.Root,"ocr-recent.json");

 internal static List<string> Load(string rootOverride=null) {
  try {
   string path=FilePath(rootOverride);
   if(!File.Exists(path))return [];
   var list=JsonSerializer.Deserialize<List<string>>(File.ReadAllText(path));
   return list?.Where(s=>!string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxEntries).ToList()??[];
  } catch {return [];}
 }

 internal static void Record(string langCode,string rootOverride=null) {
  if(string.IsNullOrWhiteSpace(langCode))return;
  string norm=TranslatorLanguages.NormalizeDetected(langCode)??langCode.Trim().ToLowerInvariant();
  var list=Load(rootOverride);
  list.RemoveAll(x=>string.Equals(x,norm,StringComparison.OrdinalIgnoreCase));
  list.Insert(0,norm);
  if(list.Count>MaxEntries)list.RemoveRange(MaxEntries,list.Count-MaxEntries);
  try {
   string path=FilePath(rootOverride);
   Directory.CreateDirectory(Path.GetDirectoryName(path));
   File.WriteAllText(path,JsonSerializer.Serialize(list));
  } catch {}
 }
}

internal sealed class OcrModelLruCache<T> {
 readonly int capacity;
 readonly LinkedList<string> order=new();
 readonly Dictionary<string,(T Value,LinkedListNode<string> Node)> map=new(StringComparer.OrdinalIgnoreCase);

 internal OcrModelLruCache(int capacity=OcrHeuristics.DefaultModelCacheLimit) {
  this.capacity=Math.Max(1,capacity);
 }

 internal int Count=>map.Count;
 internal int Capacity=>capacity;

 internal bool TryGet(string key,out T value) {
  if(map.TryGetValue(key,out var entry)) {
   order.Remove(entry.Node);
   order.AddFirst(entry.Node);
   value=entry.Value;
   return true;
  }
  value=default;
  return false;
 }

 internal string Put(string key,T value) {
  if(map.TryGetValue(key,out var existing)) {
   order.Remove(existing.Node);
   order.AddFirst(existing.Node);
   map[key]=(value,existing.Node);
   return null;
  }
  string evicted=null;
  if(map.Count>=capacity&&order.Last is {} tail) {
   evicted=tail.Value;
   order.RemoveLast();
   map.Remove(evicted);
  }
  var node=order.AddFirst(key);
  map[key]=(value,node);
  return evicted;
 }
}
