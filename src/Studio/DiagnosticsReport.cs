using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Studio;

public sealed record DiagnosticsSnapshot(
 DateTime TimestampUtc,
 string AppVersion,
 double? CurrentCpu,
 double CurrentRamMiB,
 double PeakCpu,
 double PeakRamMiB,
 int ProcessCount,
 double StudioRamMiB,
 double RuntimeRamMiB,
 double ModulesRamMiB,
 IReadOnlyList<string> Events
);

internal static class DiagnosticsReport {
 static readonly Regex QuotedUserText=new(@"«[^»]{1,200}»",RegexOptions.Compiled);

 internal static string DetectSpikeAnnotation(double? prevModulesMiB,double curModulesMiB,int prevProcesses,int curProcesses,bool hasOcrWorker,bool hasBrowserWorker) {
  double deltaMiB=prevModulesMiB.HasValue?curModulesMiB-prevModulesMiB.Value:0;
  bool procUp=prevProcesses>=0&&curProcesses>prevProcesses;
  if(deltaMiB<25&&!procUp)return null;
  if(hasOcrWorker&&(deltaMiB>=25||procUp))
   return $"Скачок нагрузки (+{Math.Max(0,deltaMiB):F1} МиБ): активен OCR-воркер";
  if(hasBrowserWorker&&(deltaMiB>=25||procUp))
   return $"Скачок нагрузки (+{Math.Max(0,deltaMiB):F1} МиБ): запуск фонового браузера переводчика";
  if(deltaMiB>=45)
   return $"Скачок памяти модулей (+{deltaMiB:F1} МиБ)";
  return null;
 }

 internal static (bool HasOcrWorker,bool HasBrowserWorker) DetectActiveWorkers() {
  bool ocr=false,browser=false;
  try {
   foreach(var name in new[]{"python","powershell"}) {
    if(Process.GetProcessesByName(name).Length>0) {ocr=true;break;}
   }
   foreach(var name in new[]{"firefox","msedge","chrome","opera"}) {
    if(Process.GetProcessesByName(name).Length>0) {browser=true;break;}
   }
  } catch {}
  return (ocr,browser);
 }

 internal static string SanitizeEventLine(string line) {
  if(string.IsNullOrWhiteSpace(line))return "";
  string clean=QuotedUserText.Replace(line,"«[скрыто]»");
  if(clean.Contains("Перевод:",StringComparison.OrdinalIgnoreCase))
   clean=clean[..clean.IndexOf("Перевод:",StringComparison.OrdinalIgnoreCase)]+"Перевод: [скрыто]";
  return clean.Trim();
 }

 internal static string FormatSanitizedJson(DiagnosticsSnapshot snapshot) {
  var payload=new {
   schema="orbinexis.diagnostics.v1",
   generatedUtc=snapshot.TimestampUtc.ToString("O"),
   appVersion=snapshot.AppVersion,
   privacy="No user input text, clipboard contents, or translation strings are included.",
   current=new {
    cpuPercent=snapshot.CurrentCpu.HasValue?Math.Round(snapshot.CurrentCpu.Value,2):(double?)null,
    ramMiB=Math.Round(snapshot.CurrentRamMiB,2),
    processes=snapshot.ProcessCount,
    studioRamMiB=Math.Round(snapshot.StudioRamMiB,2),
    runtimeRamMiB=Math.Round(snapshot.RuntimeRamMiB,2),
    modulesRamMiB=Math.Round(snapshot.ModulesRamMiB,2)
   },
   sessionPeaks=new {
    peakCpuPercent=Math.Round(snapshot.PeakCpu,2),
    peakRamMiB=Math.Round(snapshot.PeakRamMiB,2)
   },
   events=(snapshot.Events??Array.Empty<string>()).Select(SanitizeEventLine).Where(s=>s.Length>0).ToArray()
  };
  return JsonSerializer.Serialize(payload,new JsonSerializerOptions{WriteIndented=true});
 }
}
