using System.IO;
using System.Net.Http;
using System.Net.Sockets;

namespace Studio;

public enum ProviderCheckKind { Ok, MissingApiKey, NetworkUnreachable, CaptchaOrChallenge, InvalidConfiguration, OtherError }

public sealed record ProviderCapabilitySummary(
 string Provider,
 string GroupName,
 string[] Methods,
 string LanguageSupport,
 bool NeedsApiKey,
 bool ApiKeyConfigured,
 bool SupportsStyles,
 bool SupportsAutoDetect
);

public sealed record ProviderCheckDiagnosis(
 ProviderCheckKind Kind,
 string Title,
 string Detail,
 long LatencyMs=0
);

internal static class TranslatorDiagnostics {
 internal static ProviderCapabilitySummary DescribeCapabilities(TranslatorPreferences prefs,Func<string,string,bool> keyPresentCheck=null) {
  string prov=prefs?.Provider??"google-http";
  string group=TranslatorService.ServiceGroup(prov);
  string[] methods=group switch {
   "google"=>["HTTP + резерв","Фоновый браузер","Мой браузер","Cloud API"],
   "microsoft"=>["Фоновый браузер (3 стиля)","Cloud API"],
   "deepl"=>["Фоновый браузер","DeepL API"],
   "yandex"=>["Фоновый браузер","Yandex Cloud API"],
   "opus"=>["Локальный CPU (офлайн)"],
   "gemma"=>["Ollama (офлайн)"],
   "local-llm"=>["Локальный OpenAI-совместимый API"],
   "cloud-llm"=>["Облачный Chat Completions API"],
   _=>[prov]
  };
  bool needsKey=TranslatorService.KeyVariable(prov)!=null;
  bool hasKey=!needsKey||(keyPresentCheck?.Invoke(prov,prefs?.CloudEndpoint)??HasConfiguredKey(prov,prefs?.CloudEndpoint));
  int supportedCount=TranslatorLanguages.Catalog.Count(l=>TranslatorLanguages.Supports(prov,l.Code));
  bool autoDetect=TranslatorLanguages.SupportsDetection(prov);
  bool styles=TranslatorLanguages.SupportsStyles(prov);
  string langs=prov=="opus"?"RU ↔ EN (2 языка)":$"{supportedCount} языков"+(autoDetect?" · автоопределение":" · ручной исходный язык");
  return new(prov,group,methods,langs,needsKey,hasKey,styles,autoDetect);
 }

 static bool HasConfiguredKey(string provider,string endpoint) {
  if(TranslatorService.HasEnvironmentKey(provider))return true;
  try {return !string.IsNullOrWhiteSpace(TranslatorCredentials.Get(provider,endpoint));}
  catch {return false;}
 }

 internal static ProviderCheckDiagnosis ClassifyError(Exception error,TranslatorPreferences prefs) {
  if(error==null)return new(ProviderCheckKind.Ok,"Успешно","Контрольный перевод выполнен.");
  string msg=error.Message??"";
  string lower=msg.ToLowerInvariant();
  if(lower.Contains("api-ключ")||lower.Contains("api key")||lower.Contains("ключ")&&lower.Contains("вставьте")||
     lower.Contains("orbinexis_")||lower.Contains("401")) {
   return new(ProviderCheckKind.MissingApiKey,"Нет API-ключа или ключ не принят",
    "Сохраните действующий API-ключ в настройках подключения переводчика.");
  }
  if(lower.Contains("капч")||lower.Contains("captcha")||lower.Contains("challenge")||
     lower.Contains("запросил проверку")||lower.Contains("403")||lower.Contains("429")) {
   return new(ProviderCheckKind.CaptchaOrChallenge,"Сервис запросил проверку доступа (капча / лимит)",
    "Повторите позже или переключите способ перевода на другой сервис.");
  }
  if(error is HttpRequestException or SocketException or TaskCanceledException or TimeoutException||
     error.InnerException is HttpRequestException or SocketException||
     lower.Contains("недоступ")||lower.Contains("подключ")||lower.Contains("тайм-аут")||lower.Contains("истекло время")) {
   return new(ProviderCheckKind.NetworkUnreachable,"Сеть или сервер недоступны",
    "Проверьте интернет-соединение, VPN/прокси или адрес локального сервера.");
  }
  if(error is InvalidDataException) {
   return new(ProviderCheckKind.InvalidConfiguration,"Некорректные параметры сервиса",msg);
  }
  return new(ProviderCheckKind.OtherError,"Ошибка контрольного перевода",msg);
 }
}
