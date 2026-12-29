using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Studio;

public enum HotkeySourceKind { Menu, ProfileEnableKey, Gesture, Translator }

public sealed record HotkeyBinding(
 HotkeySourceKind Kind,
 string Title,
 string Scope,
 string RawHotkey,
 string NormalizedAhk,
 string DisplayHotkey,
 int ProfileIndex=-1,
 int KeyIndex=-1,
 string TranslatorField=null
);

public sealed record HotkeyConflictItem(
 HotkeyBinding First,
 HotkeyBinding Second,
 string Severity,
 string Explanation
);

public static class HotkeyConflicts {
 public static string ToAhk(string input) {
  if(string.IsNullOrWhiteSpace(input))return "";
  string trimmed=input.Trim();
  // Human-readable chord format (e.g. "Ctrl + Shift + E", "Alt + F1")
  if(trimmed.Contains(" + ",StringComparison.Ordinal)||
     Regex.IsMatch(trimmed,@"^(ctrl|control|alt|shift|win)\b",RegexOptions.IgnoreCase)) {
   var parts=trimmed.Split('+',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries);
   string mods="";
   string key="";
   foreach(string part in parts) {
    string lower=part.ToLowerInvariant();
    if(lower is "ctrl" or "control")mods+="^";
    else if(lower is "left ctrl" or "lctrl")mods+="<^";
    else if(lower is "right ctrl" or "rctrl")mods+=">^";
    else if(lower is "alt")mods+="!";
    else if(lower is "left alt" or "lalt")mods+="<!";
    else if(lower is "right alt" or "ralt")mods+=">!";
    else if(lower is "shift")mods+="+";
    else if(lower is "left shift" or "lshift")mods+="<+";
    else if(lower is "right shift" or "rshift")mods+=">+";
    else if(lower is "win" or "lwin")mods+="#";
    else if(lower is "rwin")mods+=">#";
    else key=lower switch {
     "escape"=>"esc","return"=>"enter","page up"=>"pgup","page down"=>"pgdn",
     "del"=>"delete","ins"=>"insert","back"=>"backspace",_=>lower
    };
   }
   return string.IsNullOrEmpty(key)?"":ProfileRules.NormalizeHotkey(mods+key);
  }
  return ProfileRules.NormalizeHotkey(trimmed);
 }

 internal static List<HotkeyBinding> CollectBindings(JsonObject settings,TranslatorPreferences translator=null) {
  var list=new List<HotkeyBinding>();
  if(settings!=null) {
   JsonObject effective;
   try {effective=ProfileRules.Materialize(settings);}
   catch {effective=settings;}
   var profiles=SettingsDocument.Array(effective,"appProfiles");
   for(int pIdx=0;pIdx<profiles.Count;pIdx++) {
    var profile=profiles[pIdx];
    if(!ProfileRules.Enabled(profile))continue;
    string pName=profile["name"]?.ToString()??$"Профиль {pIdx+1}";
    if(profile["pieEnableKey"]?["useEnableKey"]?.GetValue<bool>()==true) {
     string raw=profile["pieEnableKey"]?["enableKey"]?.ToString()?.Trim()??"";
     string norm=ToAhk(raw);
     if(!string.IsNullOrEmpty(norm))
      list.Add(new(HotkeySourceKind.ProfileEnableKey,$"Клавиша включения профиля «{pName}»",pName,raw,norm,HotkeyText.Display(norm),pIdx,-1));
    }
    var keys=SettingsDocument.Array(profile,"pieKeys");
    for(int kIdx=0;kIdx<keys.Count;kIdx++) {
     var key=keys[kIdx];
     if(!ProfileRules.Enabled(key))continue;
     string kName=key["name"]?.ToString()??$"Меню {kIdx+1}";
     string raw=key["hotkey"]?.ToString()?.Trim()??"";
     string norm=ToAhk(raw);
     if(!string.IsNullOrEmpty(norm))
      list.Add(new(HotkeySourceKind.Menu,$"Меню «{kName}»",pName,raw,norm,HotkeyText.Display(norm),pIdx,kIdx));
     if(key["studioGestures"]?["enabled"]?.GetValue<bool>()==true) {
      string gRaw=key["studioGestures"]?["hotkey"]?.ToString()?.Trim()??"";
      string gNorm=ToAhk(gRaw);
      if(!string.IsNullOrEmpty(gNorm))
       list.Add(new(HotkeySourceKind.Gesture,$"Жесты меню «{kName}»",pName,gRaw,gNorm,HotkeyText.Display(gNorm),pIdx,kIdx));
     }
    }
   }
  }
  if(translator!=null&&translator.Enabled) {
   void AddTr(string field,string title,string raw) {
    string norm=ToAhk(raw);
    if(string.IsNullOrEmpty(norm))return;
    list.Add(new(HotkeySourceKind.Translator,title,"Переводчик",raw,norm,HotkeyText.Display(norm),-1,-1,field));
   }
   AddTr(nameof(TranslatorPreferences.TranslateKey),"Переводчик · Перевести выделенное",translator.TranslateKey);
   AddTr(nameof(TranslatorPreferences.SpeakKey),"Переводчик · Озвучить текст",translator.SpeakKey);
   AddTr(nameof(TranslatorPreferences.ImageKey),"Переводчик · Перевести изображение",translator.ImageKey);
   AddTr(nameof(TranslatorPreferences.ScreenKey),"Переводчик · Перевод экрана",translator.ScreenKey);
   if(translator.WordLookup)
    AddTr(nameof(TranslatorPreferences.WordLookupKey),"Переводчик · Словарь по слову",translator.WordLookupKey);
  }
  return list;
 }

 static bool ProfilesCanOverlap(JsonObject settings,int firstProfile,int secondProfile) {
  if(firstProfile<0||secondProfile<0||firstProfile==secondProfile)return true;
  if(settings==null)return true;
  var profiles=SettingsDocument.Array(settings,"appProfiles");
  if(firstProfile>=profiles.Count||secondProfile>=profiles.Count)return true;
  var a=SettingsDocument.Array(profiles[firstProfile],"ahkHandles").Select(h=>ProfileRules.Handle(h.ToString())).ToList();
  var b=SettingsDocument.Array(profiles[secondProfile],"ahkHandles").Select(h=>ProfileRules.Handle(h.ToString())).ToList();
  bool fallback=a.Contains("ahk_group regApps",StringComparer.OrdinalIgnoreCase)||b.Contains("ahk_group regApps",StringComparer.OrdinalIgnoreCase);
  if(fallback)return false;
  return a.Intersect(b,StringComparer.OrdinalIgnoreCase).Any()||
   a.Any(x=>x.StartsWith("ahk_class ",StringComparison.OrdinalIgnoreCase))&&b.Any(x=>x.StartsWith("ahk_exe ",StringComparison.OrdinalIgnoreCase))||
   b.Any(x=>x.StartsWith("ahk_class ",StringComparison.OrdinalIgnoreCase))&&a.Any(x=>x.StartsWith("ahk_exe ",StringComparison.OrdinalIgnoreCase));
 }

 internal static List<HotkeyConflictItem> FindConflicts(JsonObject settings,TranslatorPreferences translator=null) {
  var bindings=CollectBindings(settings,translator);
  var result=new List<HotkeyConflictItem>();
  for(int i=0;i<bindings.Count;i++) {
   for(int j=i+1;j<bindings.Count;j++) {
    var a=bindings[i];
    var b=bindings[j];
    if(!ProfileRules.HotkeysOverlap(a.NormalizedAhk,b.NormalizedAhk))continue;
    bool eitherGlobal=a.Kind==HotkeySourceKind.Translator||b.Kind==HotkeySourceKind.Translator;
    bool sameProfile=a.ProfileIndex>=0&&a.ProfileIndex==b.ProfileIndex;
    if(!eitherGlobal&&!sameProfile&&!ProfilesCanOverlap(settings,a.ProfileIndex,b.ProfileIndex))continue;
    string severity=(sameProfile||eitherGlobal)?"Ошибка":"Пересечение";
    string explanation=eitherGlobal
     ?"Сочетание переводчика действует глобально и пересекается с командой."
     :sameProfile
      ?$"Обе команды активны в одном профиле «{a.Scope}»."
      :$"Профили «{a.Scope}» и «{b.Scope}» могут совпадать по окнам; сработает более высокий приоритет.";
    result.Add(new(a,b,severity,explanation));
   }
  }
  return result;
 }

 internal static bool IsHotkeyFree(JsonObject settings,TranslatorPreferences translator,string candidateRawOrAhk,HotkeyBinding excluding=null) {
  string norm=ToAhk(candidateRawOrAhk);
  if(string.IsNullOrEmpty(norm))return false;
  foreach(var binding in CollectBindings(settings,translator)) {
   if(excluding!=null&&
      binding.Kind==excluding.Kind&&
      binding.ProfileIndex==excluding.ProfileIndex&&
      binding.KeyIndex==excluding.KeyIndex&&
      binding.TranslatorField==excluding.TranslatorField)
    continue;
   if(!ProfileRules.HotkeysOverlap(norm,binding.NormalizedAhk))continue;
   if(excluding!=null&&excluding.Kind!=HotkeySourceKind.Translator&&binding.Kind!=HotkeySourceKind.Translator&&
      excluding.ProfileIndex>=0&&binding.ProfileIndex>=0&&excluding.ProfileIndex!=binding.ProfileIndex&&
      !ProfilesCanOverlap(settings,excluding.ProfileIndex,binding.ProfileIndex))
    continue;
   return false;
  }
  return true;
 }

 internal static string SuggestFreeAhkHotkey(JsonObject settings,TranslatorPreferences translator,HotkeyBinding excluding=null) {
  var candidates=Enumerable.Range(1,24).Select(n=>"^!F"+n)
   .Concat(Enumerable.Range(1,12).Select(n=>"^+F"+n));
  return candidates.FirstOrDefault(c=>IsHotkeyFree(settings,translator,c,excluding));
 }
}
