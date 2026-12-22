using System.Text;

namespace Studio;

internal sealed record LayoutSuggestion(string SuggestedText, string TargetLanguage);

internal static class TranslatorLayoutHelper {
 const string EnKeys="`qwertyuiop[]asdfghjkl;'zxcvbnm,.~QWERTYUIOP{}ASDFGHJKL:\"ZXCVBNM<>";
 const string RuKeys="ёйцукенгшщзхъфывапролджэячсмитьбюЁЙЦУКЕНГШЩЗХЪФЫВАПРОЛДЖЭЯЧСМИТЬБЮ";

 static readonly Dictionary<char,char> EnToRuMap=BuildMap(EnKeys,RuKeys);
 static readonly Dictionary<char,char> RuToEnMap=BuildMap(RuKeys,EnKeys);

 static readonly HashSet<char> EnVowels=['a','e','i','o','u','y'];
 static readonly HashSet<char> RuVowels=['а','е','ё','и','о','у','ы','э','ю','я'];

 static readonly HashSet<string> EnBigrams=[
  "th","he","in","er","an","re","on","at","en","nd","ti","es","or","te","of","ed","is","it","al","ar",
  "st","to","nt","ng","se","ha","as","ou","io","le","ve","co","me","de","hi","ri","ro","ic","ne","ea",
  "ra","ce","li","ch","ll","be","ma","si","om","ur","sh","wh","oo","ee","ck","qu","pl","pr","tr","gr",
  "br","cr","dr","fr","sp","sc","sk","sl","sm","sn","sw","tw","el","lo","wo","rl","ld","ke","la","ta",
  "ns","sl","ph","pe","op","up","ow","ay","ey","oy","ai","ei","oi","ui","ie","ue","oa","au","aw","ew",
  "ct","ft","lt","mp","nk","pt","rd","rk","rm","rn","rt","ry","ty","ly","ny","my","by","dy","fy","gy"
 ];

 static readonly HashSet<string> RuBigrams=[
  "ст","но","то","на","ен","ов","ни","ра","во","ко","пр","по","ро","ре","ер","ос","ор","ет","те","де",
  "не","ел","ал","ка","та","ла","ло","ли","ри","ви","ве","ме","ми","ол","ан","ин","он","от","до","за",
  "из","об","од","ом","ой","ей","ий","ый","ая","ое","ие","ые","го","мо","со","бо","до","хо","шо","жо",
  "ча","ща","чу","щу","жи","ши","ци","цы","ть","ся","сь","ак","ек","ик","ок","ук","ав","ев","ив","ув",
  "ад","ед","ид","уд","ам","ем","им","ум","ар","ур","ас","ес","ис","ус","ат","ит","ут","ач","еч","ич",
  "аш","еш","иш","ош","уш","бл","вл","гл","дл","кл","мл","пл","сл","фл","хл","бр","вр","гр","др","кр",
  "мр","ср","тр","фр","хр","ск","сп","св","см","сн","ст","тв","дв","зв","кв","сх","вс","вз","вт","гд",
  "кт","чт","шт","жн","зн","кн","мн","пн","сн","тн","чн","шн","рь","ль","нь","дь","ть","вь","бь","пь",
  "пе","се","ле","бе","ге","же","зе","ке","фе","хе","це","че","ше","ще","да","ва","га","жа","за","ма",
  "па","са","фа","ха","ца","ша","ня","ля","ря","тя","дя","ся","вя","бя","мя","пя","ка","па","ба","га"
 ];

 static readonly HashSet<string> EnCommonWords=[
  "the","and","for","are","but","not","you","all","can","her","was","one","our","out","day","get","has",
  "him","his","how","man","new","now","old","see","two","way","who","boy","did","its","let","put","say",
  "she","too","use","hello","world","test","good","morning","evening","night","please","thank","thanks",
  "sorry","yes","help","open","close","save","copy","paste","find","search","file","folder","window",
  "screen","game","play","start","stop","settings","translate","translator","language","word","text","code",
  "schedule","computer","keyboard","mouse","click","press","button","menu","profile","studio","check",
  "work","working","time","date","year","week","home","back","next","done","cancel","apply","reset",
  "error","warning","info","status","update","version","install","download","upload","server","client",
  "local","cloud","fast","slow","auto","manual","mode","theme","dark","light","color","font","size"
 ];

 static readonly HashSet<string> RuCommonWords=[
  "привет","пока","спасибо","пожалуйста","здравствуйте","добрый","утро","вечер","день","ночь","как","дела",
  "что","это","где","кто","когда","почему","зачем","сколько","куда","откуда","да","нет","хорошо","плохо",
  "нормально","отлично","супер","класс","очень","можно","нужно","надо","хочу","могу","буду","есть","было",
  "будет","мир","дом","код","тест","окно","экран","игра","игры","текст","слово","слова","перевод","переводчик",
  "язык","настройка","настройки","клавиша","клавиши","кнопка","меню","профиль","файл","папка","поиск","сохранить",
  "отмена","готово","далее","назад","закрыть","открыть","копировать","вставить","удалить","добавить","изменить",
  "время","дата","сегодня","завтра","вчера","сейчас","потом","всегда","никогда","здесь","тут","там","все","всё",
  "он","она","они","мы","вы","ты","я","его","её","их","наш","ваш","мой","твой","свой","для","без","под","над",
  "про","при","через","после","перед","между","если","или","либо","чтобы","потому","также","тоже","уже","ещё","еще"
 ];

 static readonly HashSet<string> EnRareBigrams=[
  "qj","qx","qz","vq","vx","vz","wx","wz","xj","xq","xz","zj","zq","zx","jq","jx","jz","fq","fx","fz",
  "gb","gd","gf","gk","gp","gt","gv","gw","gx","gz","bd","bf","bg","bh","bk","bm","bp","bt","bv","bw",
  "dt","df","dg","dk","dm","dn","dp","dv","dw","dx","dz","ht","hf","hg","hk","hm","hn","hp","hv","hw",
  "jf","jg","jh","jk","jm","jn","jp","jr","js","jt","jv","jw","kf","kg","kj","km","kp","kt","kv","kw",
  "pf","pg","pj","pk","pm","pn","pv","pw","px","pz","tf","tg","tj","tk","tp","tv","tx","tz","vf","vg",
  "vh","vj","vk","vm","vn","vp","vt","vw","xf","xg","xh","xk","xm","xn","xv","xw","yf","yg","yj","yk"
 ];

 static readonly HashSet<string> RuBadBigrams=[
  "щк","щц","щж","щш","щф","щч","щх","щй","щъ","щы","цщ","цж","цш","цч","цф","цх","цй","цъ","ць",
  "фн","фщ","фц","фж","фш","фч","фх","фй","фъ","фь","жц","жщ","жф","жх","жй","жъ","шц","шщ","шф",
  "шй","шъ","чц","чщ","чж","чш","чф","чй","чъ","хщ","хц","хж","хш","хч","хф","хй","хъ","йц","йщ",
  "йж","йш","йч","йф","йх","йъ","йь","ыс","ыу","ые","ыа","ыо","ыи","ыя","ыю","ыё","ыэ","ыъ","ыь",
  "уы","аы","оы","еы","иы","яы","юы","эы","ёы","ьы","ъы","ъа","ъо","ъу","ъи","ъы","ъэ","ъб","ъв",
  "ъг","ъд","ъж","ъз","ък","ъл","ъм","ън","ъп","ър","ъс","ът","ъф","ъх","ъц","ъч","ъш","ъщ","ъь","ъъ",
  "дщ","гду","рудд","екф","сщь","зге","фзз","цру","рщц","вщт"
 ];

 static readonly HashSet<string> EnContractionSuffixes=["s","t","m","d","re","ve","ll"];

 static Dictionary<char,char> BuildMap(string from,string to) {
  var map=new Dictionary<char,char>(from.Length);
  for(int i=0;i<from.Length;i++)map[from[i]]=to[i];
  return map;
 }

 internal static string ConvertEnToRu(string text)=>Convert(text,EnToRuMap);
 internal static string ConvertRuToEn(string text)=>Convert(text,RuToEnMap);

 static string Convert(string text,Dictionary<char,char> map) {
  if(string.IsNullOrEmpty(text))return text;
  var sb=new StringBuilder(text.Length);
  foreach(char c in text)sb.Append(map.TryGetValue(c,out char mapped)?mapped:c);
  return sb.ToString();
 }

 internal static LayoutSuggestion TrySuggestCorrection(string raw) {
  if(string.IsNullOrWhiteSpace(raw))return null;
  string text=raw.Trim();
  if(text.Length<3||text.Length>160)return null;
  if(text.Contains("://",StringComparison.Ordinal)||text.Contains('@')||text.Contains('\\')||text.Contains('/'))return null;

  int latin=0,cyrillic=0,digits=0;
  foreach(char c in text) {
   if(c is >= 'a' and <= 'z' or >= 'A' and <= 'Z')latin++;
   else if(c is >= '\u0400' and <= '\u04ff')cyrillic++;
   else if(char.IsDigit(c))digits++;
  }
  if(digits>latin+cyrillic)return null;
  if(latin>=3&&cyrillic==0)return EvaluateEnToRu(text);
  if(cyrillic>=3&&latin==0)return EvaluateRuToEn(text);
  return null;
 }

 static LayoutSuggestion EvaluateEnToRu(string text) {
  string converted=ConvertEnToRu(text);
  if(string.Equals(text,converted,StringComparison.Ordinal))return null;

  var rawTokens=SplitWordsForEnToRu(text);
  if(rawTokens.Count==0)return null;

  double enTotal=0,ruTotal=0;
  int punctuationSignal=0;
  int counted=0;
  foreach(string token in rawTokens) {
   string cleanEn=TrimOuterNonQwerty(token);
   if(cleanEn.Length<2)continue;
   if(HasIntraWordQwertyPunctuation(cleanEn))punctuationSignal++;
   string ruToken=ConvertEnToRu(cleanEn);
   enTotal+=ScoreEnglishWord(cleanEn);
   ruTotal+=ScoreRussianWord(ruToken);
   counted++;
  }
  if(counted==0)return null;

  double avgEn=enTotal/counted;
  double avgRu=ruTotal/counted;
  if(punctuationSignal>0&&avgRu>=1.0&&avgRu>avgEn+1.0)
   return new LayoutSuggestion(converted,"ru");
  if(avgRu>=2.0&&avgRu-avgEn>=3.2)
   return new LayoutSuggestion(converted,"ru");
  return null;
 }

 static LayoutSuggestion EvaluateRuToEn(string text) {
  string converted=ConvertRuToEn(text);
  if(string.Equals(text,converted,StringComparison.Ordinal))return null;

  var rawTokens=text.Split([' ','\t','\r','\n'],StringSplitOptions.RemoveEmptyEntries);
  if(rawTokens.Count()==0)return null;

  double ruTotal=0,enTotal=0;
  int counted=0;
  foreach(string token in rawTokens) {
   string cleanRu=token.Trim('!','?','(',')','"','-','_','+','=');
   if(cleanRu.Length<2)continue;
   string enToken=ConvertRuToEn(cleanRu);
   ruTotal+=ScoreRussianWord(cleanRu);
   enTotal+=ScoreEnglishWord(enToken);
   counted++;
  }
  if(counted==0)return null;

  double avgRu=ruTotal/counted;
  double avgEn=enTotal/counted;
  if(avgEn>=2.0&&avgEn-avgRu>=3.2)
   return new LayoutSuggestion(converted,"en");
  return null;
 }

 static List<string> SplitWordsForEnToRu(string text) {
  var list=new List<string>();
  var cur=new StringBuilder();
  foreach(char c in text) {
   if(char.IsWhiteSpace(c)) {
    if(cur.Length>0){list.Add(cur.ToString());cur.Clear();}
   }else cur.Append(c);
  }
  if(cur.Length>0)list.Add(cur.ToString());
  return list;
 }

 static string TrimOuterNonQwerty(string token) {
  string trimmed=token.Trim('!','?','(',')','"','-','_','+','=');
  // Keep trailing '.' or ',' only if the converted token looks like a real Russian word ending in ю/б (e.g. "k.,k.")
  while(trimmed.Length>1&&trimmed[^1] is '.' or ',' or ';' or ':') {
   string withPunct=ConvertEnToRu(trimmed);
   string withoutPunct=trimmed[..^1];
   if(ScoreRussianWord(withPunct)>ScoreRussianWord(ConvertEnToRu(withoutPunct))+1.5)break;
   trimmed=withoutPunct;
  }
  return trimmed;
 }

 static bool HasIntraWordQwertyPunctuation(string token) {
  for(int i=0;i<token.Length;i++) {
   char c=token[i];
   if(c is '[' or ']' or '{' or '}' or ';' or ':' or '`' or '~')return true;
   if(c=='\''&&i>0&&i<token.Length-1) {
    string suffix=token[(i+1)..].ToLowerInvariant();
    if(!EnContractionSuffixes.Contains(suffix))return true;
   }
   if(c is ',' or '.' or '<' or '>'&&i>0&&i<token.Length-1)return true;
  }
  return false;
 }

 static double ScoreEnglishWord(string word) {
  string lower=word.ToLowerInvariant();
  int letters=0,vowels=0,nonLetters=0;
  foreach(char c in lower) {
   if(c is >= 'a' and <= 'z') {
    letters++;
    if(EnVowels.Contains(c))vowels++;
   }else if(c!='\'')nonLetters++;
  }
  if(letters==0)return -8;
  double score=0;
  if(nonLetters>0)score-=nonLetters*4.0;
  if(EnCommonWords.Contains(lower))score+=7.5;
  if(letters>=3&&vowels==0)score-=7.5;
  else if(letters>=2) {
   double ratio=(double)vowels/letters;
   if(ratio is >= 0.20 and <= 0.72)score+=1.8;
   else score-=1.5;
  }
  int consonantRun=0,maxConsonantRun=0;
  foreach(char c in lower) {
   if(c is >= 'a' and <= 'z'&&!EnVowels.Contains(c)){consonantRun++;if(consonantRun>maxConsonantRun)maxConsonantRun=consonantRun;}
   else consonantRun=0;
  }
  if(maxConsonantRun>=5)score-=6.0;
  else if(maxConsonantRun==4)score-=2.0;

  int goodBi=0,badBi=0;
  for(int i=0;i<lower.Length-1;i++) {
   if(lower[i] is < 'a' or > 'z'||lower[i+1] is < 'a' or > 'z')continue;
   string bi=lower.Substring(i,2);
   if(EnBigrams.Contains(bi))goodBi++;
   if(EnRareBigrams.Contains(bi))badBi++;
  }
  if(letters>=2) {
   score+=(double)goodBi/(letters-1)*4.5;
   score-=badBi*2.6;
  }
  return score;
 }

 static double ScoreRussianWord(string word) {
  string lower=word.ToLowerInvariant();
  int letters=0,vowels=0,nonLetters=0;
  foreach(char c in lower) {
   if(c is >= 'а' and <= 'я' or 'ё') {
    letters++;
    if(RuVowels.Contains(c))vowels++;
   }else nonLetters++;
  }
  if(letters==0)return -8;
  double score=0;
  if(nonLetters>0)score-=nonLetters*4.0;
  if(RuCommonWords.Contains(lower))score+=7.5;
  if(lower[0] is 'ъ' or 'ь' or 'ы')score-=8.0;
  if(letters>=3&&vowels==0)score-=7.5;
  else if(letters>=2) {
   double ratio=(double)vowels/letters;
   if(ratio is >= 0.22 and <= 0.72)score+=1.8;
   else score-=1.5;
  }
  int consonantRun=0,maxConsonantRun=0;
  foreach(char c in lower) {
   if(c is >= 'а' and <= 'я' or 'ё'&&!RuVowels.Contains(c)){consonantRun++;if(consonantRun>maxConsonantRun)maxConsonantRun=consonantRun;}
   else consonantRun=0;
  }
  if(maxConsonantRun>=5)score-=5.5;
  int goodBi=0,badBi=0;
  for(int i=0;i<lower.Length-1;i++) {
   string bi=lower.Substring(i,2);
   if(RuBigrams.Contains(bi))goodBi++;
   if(RuBadBigrams.Contains(bi))badBi++;
  }
  for(int i=0;i<lower.Length-2;i++) {
   string tri=lower.Substring(i,3);
   if(RuBadBigrams.Contains(tri))badBi+=2;
  }
  if(letters>=2) {
   score+=(double)goodBi/(letters-1)*4.5;
   score-=badBi*3.2;
  }
  return score;
 }
}
