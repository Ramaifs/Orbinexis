namespace Studio;

internal sealed record TranslatorHistoryEntry(
 string Source,
 string Translation,
 string PairCaption,
 string ProviderCaption,
 long ElapsedMs,
 DateTime Timestamp);

internal sealed class TranslatorHistory {
 const int Capacity=10;
 readonly List<TranslatorHistoryEntry> items=[];

 internal IReadOnlyList<TranslatorHistoryEntry> Items=>items;

 internal void Record(string source,string translation,string pairCaption,string providerCaption,long elapsedMs) {
  if(string.IsNullOrWhiteSpace(source)||string.IsNullOrWhiteSpace(translation))return;
  string cleanSource=source.Trim();
  string cleanTranslation=translation.Trim();
  items.RemoveAll(e=>string.Equals(e.Source,cleanSource,StringComparison.OrdinalIgnoreCase)&&
   string.Equals(e.PairCaption,pairCaption,StringComparison.Ordinal));
  items.Insert(0,new TranslatorHistoryEntry(cleanSource,cleanTranslation,pairCaption??"",providerCaption??"",elapsedMs,DateTime.Now));
  if(items.Count>Capacity)items.RemoveRange(Capacity,items.Count-Capacity);
 }

 internal void Clear()=>items.Clear();
}
