namespace Studio;

public sealed record SnippetSampleValues(DateTime Timestamp,string ClipboardSample);

public static class SnippetPreview {
 public static bool UsesClipboard(string template)=>
  !string.IsNullOrEmpty(template)&&template.Contains("{{clipboard}}",StringComparison.Ordinal);

 public static string Render(string template,SnippetSampleValues sample) {
  if(string.IsNullOrEmpty(template))return "";
  string clip=sample?.ClipboardSample??"[содержимое буфера обмена]";
  var ts=sample?.Timestamp??DateTime.Now;
  return template
   .Replace("{{date}}",ts.ToString("dd.MM.yyyy"))
   .Replace("{{time}}",ts.ToString("HH:mm"))
   .Replace("{{clipboard}}",clip);
 }
}
