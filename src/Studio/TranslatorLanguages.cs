using System.IO;

namespace Studio;

internal sealed record TranslatorLanguage(string Code, string Name, string NativeName, string VoiceLocale) {
 internal string Caption => $"{Name} · {NativeName} ({Code})";
}

internal readonly record struct TranslatorPair(string From, string To);

internal static class TranslatorLanguages {
 internal const string Legacy = "legacy";
 internal const string Fixed = "fixed";
 internal const string Detect = "detect";
 internal const int Schema = 1;
 internal static readonly TranslatorTone[] AllTones = {
  TranslatorTone.Neutral, TranslatorTone.Conversational, TranslatorTone.Business,
  TranslatorTone.GrammarFix, TranslatorTone.Natural, TranslatorTone.Rewrite, TranslatorTone.Custom
 };
 internal static readonly TranslatorTone[] FormalityTones = {
  TranslatorTone.Neutral, TranslatorTone.Conversational, TranslatorTone.Business
 };
 internal static readonly TranslatorTone[] SingleTone = { TranslatorTone.Neutral };
 internal static readonly TranslatorLanguage[] Catalog = {
  new("ru", "Русский", "Русский", "ru-RU"), new("en", "Английский", "English", "en-US"),
  new("de", "Немецкий", "Deutsch", "de-DE"), new("es", "Испанский", "Español", "es-ES"),
  new("fr", "Французский", "Français", "fr-FR"), new("it", "Итальянский", "Italiano", "it-IT"),
  new("pt", "Португальский", "Português", "pt-BR"), new("uk", "Украинский", "Українська", "uk-UA"),
  new("pl", "Польский", "Polski", "pl-PL"), new("tr", "Турецкий", "Türkçe", "tr-TR"),
  new("ja", "Японский", "日本語", "ja-JP"), new("ko", "Корейский", "한국어", "ko-KR"),
  new("zh", "Китайский (упрощённый)", "简体中文", "zh-CN")
 };

 internal static TranslatorPreferences Migrate(TranslatorPreferences settings) {
  if(settings.DirectionMode != null) return settings;
  return settings.Direction switch {
   "ru-en" => settings with {DirectionMode=Fixed, SourceLanguage="ru", TargetLanguage="en"},
   "en-ru" => settings with {DirectionMode=Fixed, SourceLanguage="en", TargetLanguage="ru"},
   _ => settings with {DirectionMode=Legacy, SourceLanguage="ru", TargetLanguage="en"}
  };
 }

 internal static TranslatorLanguage Find(string code) => Catalog.FirstOrDefault(language => language.Code == code);

 internal static bool SupportsDetection(string provider) =>
  provider is "google" or "microsoft" or "deepl" or "yandex"
   or "google-http" or "microsoft-http" or "yandex-http"
   or FirefoxDesktopTranslator.Provider or TranslatorBrowserBridge.Provider
   or FirefoxDesktopTranslator.MicrosoftWebProvider or FirefoxDesktopTranslator.YandexWebProvider;

 internal static bool Supports(string provider, string code) => Find(code) != null && (provider!="opus" || code is "en" or "ru");

 internal static TranslatorTone[] SupportedTones(string provider) => provider switch {
  "local-llm" or "cloud-llm" => AllTones,
  "deepl" or "microsoft-http" or FirefoxDesktopTranslator.MicrosoftWebProvider => FormalityTones,
  _ => SingleTone
 };

 internal static bool SupportsStyles(string provider) => SupportedTones(provider).Length > 1;

 internal static bool SupportsCustomInstruction(string provider) => provider is "local-llm" or "cloud-llm";

 internal static TranslatorTone CoerceTone(string provider, TranslatorTone tone) {
  var supported = SupportedTones(provider);
  return supported.Contains(tone) ? tone : TranslatorTone.Neutral;
 }

 internal static string ToneName(TranslatorTone tone) => tone switch {
  TranslatorTone.Neutral => "Обычный",
  TranslatorTone.Conversational => "Разговорный",
  TranslatorTone.Business => "Деловой",
  TranslatorTone.GrammarFix => "Грамматика",
  TranslatorTone.Natural => "Естественный",
  TranslatorTone.Rewrite => "Перефразировать",
  TranslatorTone.Custom => "Своя инструкция",
  _ => "Обычный"
 };

 internal static string ToneDescription(TranslatorTone tone) => tone switch {
  TranslatorTone.Neutral => "Точный перевод в нейтральном стиле.",
  TranslatorTone.Conversational => "Непринуждённая разговорная формулировка.",
  TranslatorTone.Business => "Официальный тон для деловой переписки.",
  TranslatorTone.GrammarFix => "Исправление грамматики, орфографии и пунктуации (LLM).",
  TranslatorTone.Natural => "Естественное звучание с сохранением смысла (LLM).",
  TranslatorTone.Rewrite => "Альтернативная формулировка текста (LLM).",
  TranslatorTone.Custom => "Обработка по вашей инструкции для языковой модели.",
  _ => ""
 };

 internal static void Validate(TranslatorPreferences settings) {
  if(settings.SchemaVersion > Schema) throw new InvalidDataException("Схема настроек переводчика новее этой версии Studio.");
  switch(settings.DirectionMode) {
   case Legacy:
    return;
   case Fixed:
    ValidatePair(settings.Provider, new(settings.SourceLanguage, settings.TargetLanguage));
    return;
   case Detect when SupportsDetection(settings.Provider):
    ValidatePair(settings.Provider, new(null, settings.TargetLanguage));
    return;
   case Detect:
    throw new InvalidDataException("Этот сервис требует указать исходный язык.");
   default:
    throw new InvalidDataException("Выберите режим направления перевода.");
  }
 }

 static void ValidatePair(string provider, TranslatorPair pair) {
  if(!Supports(provider, pair.To) || pair.From != null && !Supports(provider, pair.From))
   throw new InvalidDataException("Выбранный сервис не поддерживает эту языковую пару.");
  if(pair.From == pair.To)
   throw new InvalidDataException("Язык оригинала совпадает с языком перевода. Выберите другой язык.");
 }

 internal static TranslatorPair Resolve(TranslatorPreferences settings, string text) {
  settings = Migrate(settings);
  Validate(settings);
  if(settings.DirectionMode == Legacy) return LegacyPair(text);
  if(settings.DirectionMode == Fixed) return new(settings.SourceLanguage, settings.TargetLanguage);
  if(text.EnumerateRunes().Count(System.Text.Rune.IsLetter) < 3 && !text.Any(c=>c is >= '一' and <= '鿿' or >= 'ぁ' and <= 'ヿ' or >= '가' and <= '힣'))
   throw new InvalidDataException("Текст слишком короткий для определения языка. Укажите исходный язык.");
  return new(null, settings.TargetLanguage);
 }

 internal static TranslatorPair LegacyPair(string text) =>
  text.Any(character => character is >= '\u0400' and <= '\u04ff') ? new("ru", "en") : new("en", "ru");

 internal static string ProviderCode(string provider, string code, bool target) => (provider, code, target) switch {
  (_, null, _) => null,
  ("google" or "google-http" or FirefoxDesktopTranslator.Provider or TranslatorBrowserBridge.Provider, "zh", _) => "zh-CN",
  ("microsoft" or "microsoft-http" or FirefoxDesktopTranslator.MicrosoftWebProvider, "zh", _) => "zh-Hans",
  ("deepl", "en", true) => "EN-US",
  ("deepl", "pt", true) => "PT-BR",
  ("deepl", "zh", true) => "ZH-HANS",
  ("deepl", _, _) => code.ToUpperInvariant(),
  _ => code
 };

 internal static string NormalizeDetected(string code) {
  string normalized = code?.ToLowerInvariant();
  return normalized is "zh-cn" or "zh-hans" ? "zh" : normalized?.Split('-')[0];
 }
}
