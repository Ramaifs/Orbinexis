using System.Globalization;
using System.IO;
using System.Text.Json.Nodes;
using System.Windows.Media;

namespace Studio;

internal sealed record StudioPalette(string Background,string Navigation,string Surface,string Control,
 string Border,string Text,string Muted,string Accent,string Canvas,string Error) {
 internal static readonly (string Key,string Label,Func<StudioPalette,string> Get)[] Fields=[
  ("background","Фон окна",p=>p.Background),("navigation","Навигация",p=>p.Navigation),
  ("surface","Панели",p=>p.Surface),("control","Поля и кнопки",p=>p.Control),
  ("border","Разделители",p=>p.Border),("text","Основной текст",p=>p.Text),
  ("muted","Вторичный текст",p=>p.Muted),("accent","Акцент",p=>p.Accent),
  ("canvas","Рабочий холст",p=>p.Canvas),("error","Текст ошибки",p=>p.Error)
 ];

 internal JsonObject ToJson() {
  var colors=new JsonObject();
  foreach(var field in Fields)colors[field.Key]=field.Get(this);
  return new JsonObject{["schemaVersion"]=1,["colors"]=colors};
 }

 internal static StudioPalette Parse(JsonNode document) {
  if(document is not JsonObject palette||palette["schemaVersion"] is not JsonValue version||
     !version.TryGetValue<int>(out int schema)||schema!=1||palette["colors"] is not JsonObject colors)
   throw new InvalidDataException("Ожидалась палитра Studio версии 1.");
  string Get(string key) {
   if(colors[key] is JsonValue value&&value.TryGetValue<string>(out string hex)&&StudioColor.IsHex(hex))
    return hex.ToUpperInvariant();
   throw new InvalidDataException($"Цвет «{Fields.First(field=>field.Key==key).Label}» задаётся как #RRGGBB.");
  }
  var result=new StudioPalette(Get("background"),Get("navigation"),Get("surface"),Get("control"),Get("border"),
   Get("text"),Get("muted"),Get("accent"),Get("canvas"),Get("error"));
  foreach(var field in Fields.Where(field=>field.Key is "text" or "muted" or "error")) {
   if(result.Surfaces.Min(surface=>StudioColor.Contrast(field.Get(result),surface))<4.5)
    throw new InvalidDataException($"Цвет «{field.Label}» должен иметь контраст от 4,5:1 на всех поверхностях.");
  }
  return result;
 }

 internal string[] Surfaces=>[Background,Navigation,Surface,Control,Canvas];
 internal bool IsLight=>StudioColor.Contrast(Background,"#000000")>StudioColor.Contrast(Background,"#FFFFFF");
}

internal static class StudioPalettes {
 internal static readonly string[] Names=["Classic","Orbital","Dark","Light","System","AMOLED","Graphite","Custom"];
 static readonly Dictionary<string,StudioPalette> builtIn=new() {
  ["classic"]=new("#0E1016","#14161F","#181B25","#202431","#2C303E","#F1F2FA","#B1B6CA","#AF9BFF","#12151E","#FFA1AE"),
  ["orbital"]=new("#11101D","#181526","#201C32","#30283F","#3E3451","#EEE8F8","#A89BBD","#A88BFF","#151224","#FFA3A9"),
  ["dark"]=new("#15171B","#1B1E23","#22262D","#2D323B","#353C47","#E9EDF4","#9BA5B4","#779BF3","#111419","#FFA3A9"),
  ["light"]=new("#F4F5F7","#E9EBEF","#FFFFFF","#EDF0F4","#CBD2DB","#202630","#596575","#4748C3","#F7F8FA","#A42332"),
  ["amoled"]=new("#000000","#090909","#121212","#202020","#292929","#F1F1F1","#999999","#A88BFF","#080808","#FFA3A9"),
  ["graphite"]=new("#171717","#1E1E1E","#262626","#333333","#404040","#EDEDED","#AAAAAA","#B0B0BD","#141414","#FFA3A9")
 };
 internal static bool Supports(string mode)=>builtIn.ContainsKey(mode)||mode is "system" or "custom";
 internal static StudioPalette Resolve(string mode,StudioPalette custom,bool systemIsLight)=>mode switch {
  "custom"=>custom??builtIn["classic"],
  "system"=>builtIn[systemIsLight?"light":"dark"],
  _=>builtIn[mode]
 };
}

internal static class StudioColor {
 internal static bool IsHex(string value)=>value?.Length==7&&value[0]=='#'&&value.AsSpan(1).IndexOfAnyExcept("0123456789ABCDEFabcdef")<0;
 internal static Color FromHex(string value)=>(Color)ColorConverter.ConvertFromString(value);
 internal static string Hex(Color color)=>$"#{color.R:X2}{color.G:X2}{color.B:X2}";
 internal static double Contrast(string first,string second) {
  double a=Luminance(FromHex(first)),b=Luminance(FromHex(second));
  return (Math.Max(a,b)+.05)/(Math.Min(a,b)+.05);
 }
 static double Luminance(Color color) {
  static double Channel(byte component) {
   double value=component/255d;
   return value<=.04045?value/12.92:Math.Pow((value+.055)/1.055,2.4);
  }
  return .2126*Channel(color.R)+.7152*Channel(color.G)+.0722*Channel(color.B);
 }
 internal static string Mix(string first,string second,double amount) {
  var a=FromHex(first);var b=FromHex(second);
  byte Blend(byte x,byte y)=>(byte)Math.Round(x+(y-x)*amount);
  return Hex(Color.FromRgb(Blend(a.R,b.R),Blend(a.G,b.G),Blend(a.B,b.B)));
 }
 internal static string OnAccent(string accent)=>Contrast(accent,"#000000")>=Contrast(accent,"#FFFFFF")?"#000000":"#FFFFFF";
 internal static (double Hue,double Saturation,double Value) ToHsv(Color color) {
  double r=color.R/255d,g=color.G/255d,b=color.B/255d;
  double max=Math.Max(r,Math.Max(g,b)),range=max-Math.Min(r,Math.Min(g,b));
  double hue=range==0?0:max==r?(g-b)/range:max==g?2+(b-r)/range:4+(r-g)/range;
  return ((60*hue+360)%360,max==0?0:100*range/max,100*max);
 }
 internal static Color FromHsv(double hue,double saturation,double value) {
  double chroma=value/100*saturation/100;
  double adjacent=chroma*(1-Math.Abs((hue/60)%2-1));
  double minimum=value/100-chroma;
  var (r,g,b)=((int)(hue%360/60)) switch {
   0=>(chroma,adjacent,0d),1=>(adjacent,chroma,0d),2=>(0d,chroma,adjacent),
   3=>(0d,adjacent,chroma),4=>(adjacent,0d,chroma),_=>(chroma,0d,adjacent)
  };
  byte Channel(double component)=>(byte)Math.Round((component+minimum)*255);
  return Color.FromRgb(Channel(r),Channel(g),Channel(b));
 }
 internal static bool TryParseTriple(string value,double maxFirst,double maxSecond,double maxThird,out double[] channels) {
  var parts=value.Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
  channels=new double[3];
  if(parts.Length!=3)return false;
  double[] limits=[maxFirst,maxSecond,maxThird];
  for(int index=0;index<3;index++) {
   string part=parts[index].Replace(',','.');
   if(!double.TryParse(part,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out double channel)||
      !double.IsFinite(channel)||channel<0||channel>limits[index])return false;
   channels[index]=channel;
  }
  return true;
 }
}
