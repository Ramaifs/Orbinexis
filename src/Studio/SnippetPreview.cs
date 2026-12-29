namespace Studio;

public sealed record SnippetSampleValues(DateTime Timestamp,string ClipboardSample,
 string AppName="Code.exe",string WindowName="main.cs — Visual Studio Code",int PointerX=960,int PointerY=540);

public static class SnippetPreview {
 public static bool UsesClipboard(string template)=>
  !string.IsNullOrEmpty(template)&&template.Contains("{{clipboard}}",StringComparison.Ordinal);

 public static string Render(string template,SnippetSampleValues sample) {
  if(string.IsNullOrEmpty(template))return "";
  string clip=sample?.ClipboardSample??"[содержимое буфера обмена]";
  var ts=sample?.Timestamp??DateTime.Now;
  string app=sample?.AppName??"Code.exe";
  string win=sample?.WindowName??"main.cs — Visual Studio Code";
  int px=sample?.PointerX??960,py=sample?.PointerY??540;
  return template
   .Replace("{{date}}",ts.ToString("dd.MM.yyyy"))
   .Replace("{{time}}",ts.ToString("HH:mm"))
   .Replace("{{clipboard}}",clip)
   .Replace("{{app_name}}",app)
   .Replace("{{window_name}}",win)
   .Replace("{{pointer_x}}",px.ToString())
   .Replace("{{pointer_y}}",py.ToString());
 }
}
