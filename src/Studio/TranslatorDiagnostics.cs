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
   "microsoft"=>["HTTP + резерв (3 стиля и варианты)","Фоновый браузер (3 стиля)","Cloud API"],
   "deepl"=>["Фоновый браузер","DeepL API"],
   "yandex"=>["HTTP + резерв","Фоновый браузер","Yandex Cloud API"],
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

 internal static string SpeedSummary(string providerOrGroup) {
  string group=TranslatorService.ServiceGroup(providerOrGroup??"google-http");
  return group switch {
   "google"=>"1) HTTP + резерв (~60–150 мс, по умолчанию)\n2) API (~150–300 мс, стабильные квоты)\n3) В фоне / браузер",
   "microsoft"=>"1) HTTP + резерв (~115–170 мс, по умолчанию · 3 стиля и варианты)\n2) Azure API (~150–350 мс)\n3) В фоне (резерв)",
   "yandex"=>"1) HTTP + резерв (~80–140 мс, без капчи, по умолчанию)\n2) Cloud API (~150–350 мс)\n3) В фоне",
   "deepl"=>"1) DeepL API (~200–400 мс, быстрее всего · есть бесплатный ключ :fx)\n2) В фоне (без ключа, медленнее при старте)",
   "opus"=>"Локально на CPU (~100–400 мс, без интернета · только RU ↔ EN)",
   "gemma"=>"Локально через Ollama (~1–4 с, офлайн · зависит от GPU/CPU)",
   "cloud-llm"=>"Облачный API (~0,8–3 с · медленнее классических, но 7 режимов и контекст)",
   "local-llm"=>"Локальный сервер (~1–6 с, офлайн · 7 режимов, зависит от модели и GPU)",
   _=>""
  };
 }

 internal static (string Heading,string[] Ranking) SpeedGuide(string providerOrGroup) {
  string group=TranslatorService.ServiceGroup(providerOrGroup??"google-http");
  return group switch {
   "google"=>("Какой способ быстрее для Google Translate",[
    "1.\u00A0HTTP + резерв (рекомендуется по умолчанию) — ~60–150 мс, без API-ключа, пакетный перевод и синонимы; при сбое сам переходит на фоновый браузер.",
    "2.\u00A0Через API (Google Cloud) — ~150–300 мс, второй по скорости и самый предсказуемый при больших объёмах.",
    "3.\u00A0В фоне / В моём браузере — без ключа, но медленнее (~1–3 с на первый запуск браузера)."
   ]),
   "microsoft"=>("Какой способ быстрее для Microsoft Translator",[
    "1.\u00A0HTTP + резерв (рекомендуется по умолчанию) — ~115–170 мс для обычных переводов (Edge HTTP + словарные варианты), 3 стиля речи через Bing HTTP и автоматический резерв фонового браузера.",
    "2.\u00A0Через API (Azure Translator) — ~150–350 мс, второй по скорости и со стабильными официальными квотами.",
    "3.\u00A0В фоне (Bing) — запасной режим без ключа (~1–3 с при старте браузера), 3 стиля речи."
   ]),
   "yandex"=>("Какой способ быстрее для Яндекс Переводчика",[
    "1.\u00A0HTTP + резерв (рекомендуется по умолчанию) — ~125–380 мс, без ключа и капчи (пакетный перевод + автоязык), с откатом на фоновый браузер.",
    "2.\u00A0Через API (Yandex Cloud) — ~150–350 мс, второй по скорости и без риска ограничений.",
    "3.\u00A0В фоне — запасной вариант без ключа (медленнее из-за браузера, при частых запросах возможна проверка доступа)."
   ]),
   "deepl"=>("Какой способ быстрее для DeepL",[
    "1.\u00A0Через API (быстрее всего для DeepL) — ~200–400 мс, пакетный перевод и стили речи; бесплатный ключ Free (:fx) даёт 500 000 симв./мес.",
    "2.\u00A0В фоне — работает без API-ключа, но медленнее из-за запуска фонового браузера (~1–3 с на старт)."
   ]),
   "opus"=>("Скорость OPUS-MT",[
    "• ~100–400 мс полностью офлайн на CPU (только пара RU ↔ EN)."
   ]),
   "gemma"=>("Скорость TranslateGemma 4B",[
    "• ~1–4 с локально через Ollama (зависит от видеокарты/процессора), лучше передаёт контекст."
   ]),
   "cloud-llm"=>("Скорость облачных LLM",[
    "• ~0,8–3 с — медленнее Google/Microsoft/Яндекс HTTP, но лучше для стилей, грамматики и перефразирования."
   ]),
   "local-llm"=>("Скорость локальных LLM",[
    "• ~1–6 с полностью офлайн — скорость зависит от выбранной модели и GPU/CPU, доступны все 7 режимов."
   ]),
   _=>("Скорость перевода",Array.Empty<string>())
  };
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
