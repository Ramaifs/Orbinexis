using System.Globalization;
using System.Text.Json.Nodes;
namespace Studio;
public static class MenuAppearance {
 public static readonly string[] Palettes={"orbinexis","signature","original","green","blue","violet","amber","light","clean-circle","neon-lights","purity","rainbow-labels","custom"};
 public const string DefaultAccent="#7779EE";
 public static readonly string[] Styles={"rounded","square","pill"};
 public static readonly string[] RuntimeStyles={"modern","classic","autohotpie"};
 public static readonly string[] BorderStyles={"glow","double","crisp","minimal"};
 public static readonly string[] CardStyles={"classic","glass","tinted","transparent"};
 internal sealed record Resolved(Colors Colors,string Palette,string Shape,IReadOnlyDictionary<string,string> Sources);
 public sealed record Colors(string Background,string Accent,string Text,string SelectedText,int Radius,int Height){
  public string Selected=>Accent;
  public string RuntimeStyle{get;init;}="modern";
  public string CardStyle{get;init;}="classic";
  public string BorderStyle{get;init;}="glow";
  public int BorderWidth{get;init;}=2;
  public bool DialEnabled{get;init;}=true;
  public bool ConeEnabled{get;init;}=true;
  public bool RingNodeEnabled{get;init;}=true;
  public bool IconBadge{get;init;}=true;
  public bool HubGlow{get;init;}=true;
  public int CardTintPercent{get;init;}=16;
  public int FillAlpha{get;init;}=245;
  public int SelectedFillAlpha{get;init;}=245;
  public int SelectedAlpha{get;init;}
  public double HighlightPercent=>SelectedAlpha*100d/255;
  public int LineAlpha{get;init;}=255;
  public int LineWidth{get;init;}=2;
  public bool LineEnabled{get;init;}=true;
  public bool LineGlow{get;init;}
  public bool LineSmooth{get;init;}=true;
  public string LineColor{get;init;}
 }
 static string Rgba(JsonNode value,string fallback)=>value is JsonArray a&&a.Count>=3&&a.Take(3).All(n=>n is JsonValue v&&v.TryGetValue<int>(out int c)&&c>=0&&c<=255)?"#"+string.Concat(a.Take(3).Select(n=>n.GetValue<int>().ToString("X2"))):fallback;
 public static bool Color(string value)=>value?.Length==7&&value[0]=='#'&&uint.TryParse(value.AsSpan(1),NumberStyles.HexNumber,CultureInfo.InvariantCulture,out _);
 static string PaletteCode(string value)=>value=="compact"?"signature":value;
 static string ShapeCode(string value)=>value=="compact"?"rounded":value;
 static string RuntimeStyleCode(string value)=>value is "modern" or "classic" or "autohotpie"?value:null;
 static string BorderStyleCode(string value)=>value is "glow" or "double" or "crisp" or "minimal"?value:null;
 static string CardStyleCode(string value)=>value is "classic" or "glass" or "tinted" or "transparent"?value:null;
 public static string SectorAccent(JsonObject sector,Colors colors)=>
  sector?["cardColor"]?.ToString() is {Length:>0} hex&&Color(hex)?hex:colors.Accent;
 public static bool HasSectorColor(JsonObject sector)=>
  sector?["cardColor"]?.ToString() is {Length:>0} hex&&Color(hex);
 internal static void NormalizeLegacy(JsonObject settings) {
  Normalize(settings["global"]?["modernAppearance"]);
  foreach(var profile in SettingsDocument.Array(settings,"appProfiles")) {
   Normalize(profile["studioProfile"]?["menuAppearance"]);
   foreach(var key in SettingsDocument.Array(profile,"pieKeys"))
    foreach(var menu in SettingsDocument.Array(key,"pieMenus"))Normalize(menu["studioStyle"]);
  }
  static void Normalize(JsonNode node) {
   if(node is not JsonObject options)return;
   if(options["palette"]?.ToString()=="compact")options["palette"]="signature";
   if(options["widgetStyle"]?.ToString()=="compact")options["widgetStyle"]="rounded";
  }
 }
 public static void Validate(JsonObject settings) {
  ValidateOptions(settings["global"]?["modernAppearance"]);
  if(settings["appProfiles"] is JsonArray profiles)
   foreach(var profile in profiles)ValidateOptions(profile["studioProfile"]?["menuAppearance"]);
 }
 static void ValidateOptions(JsonNode options) {
  if(options==null)return;
  if(options is not JsonObject)throw new System.IO.InvalidDataException("Оформление меню должно быть объектом JSON.");
  if(options["palette"]!=null&&!Palettes.Contains(PaletteCode(options["palette"].ToString())))throw new System.IO.InvalidDataException("Неизвестная палитра меню.");
  if(options["widgetStyle"]!=null&&!Styles.Contains(ShapeCode(options["widgetStyle"].ToString())))throw new System.IO.InvalidDataException("Неизвестный стиль карточек.");
  if(options["runtimeStyle"]!=null&&!RuntimeStyles.Contains(options["runtimeStyle"].ToString()))throw new System.IO.InvalidDataException("Неизвестный стиль Runtime.");
  if(options["borderStyle"]!=null&&!BorderStyles.Contains(options["borderStyle"].ToString()))throw new System.IO.InvalidDataException("Неизвестный стиль границ.");
  if(options["cardStyle"]!=null&&!CardStyles.Contains(options["cardStyle"].ToString()))throw new System.IO.InvalidDataException("Неизвестный стиль карточек.");
  foreach(string key in new[]{"background","accent","text"})
   if(options[key]!=null&&!Color(options[key].ToString()))throw new System.IO.InvalidDataException("Цвет задаётся как #RRGGBB.");
 }
 internal static string PresetShape(string palette)=>PaletteCode(palette)=="signature"?"rounded":null;

 sealed record Layer(JsonObject Options,string Source);
 static IEnumerable<Layer> ProfileAppearance(JsonObject settings,JsonObject profile) {
  var profiles=settings["appProfiles"] as JsonArray;
  var visited=new HashSet<JsonObject>();
  while(profile!=null&&visited.Add(profile)) {
   if(profile["studioProfile"]?["menuAppearance"] is JsonObject options)
    yield return new(options,"Из профиля · "+(profile["name"]?.ToString()??"Без названия"));
   var parentId=profile["studioProfile"]?["parentId"]?.ToString();
   if(profiles==null||string.IsNullOrEmpty(parentId))yield break;
   int parent=Enumerable.Range(0,profiles.Count).FirstOrDefault(index=>ProfileRules.Id(profiles[index],index)==parentId,-1);
   profile=parent<0?null:profiles[parent].AsObject();
  }
 }
 public static Colors Resolve(JsonObject settings,JsonObject menu,bool useMenuAccent=true,JsonObject profile=null)=>
  ReadAppearance(settings,menu,useMenuAccent,profile,true,true,null).Colors;
 internal static Resolved ResolveWithSources(JsonObject settings,JsonObject menu,JsonObject profile,bool includeProfile,bool includeMenu)=>
  ReadAppearance(settings,menu,true,profile,includeProfile,includeMenu,new Dictionary<string,string>());
 static Resolved ReadAppearance(JsonObject settings,JsonObject menu,bool useMenuAccent,JsonObject profile,bool includeProfile,bool includeMenu,
  Dictionary<string,string> sources) {
  var project=settings["global"]?["modernAppearance"] as JsonObject;
  profile??=menu.Parent?.Parent?.Parent?.Parent as JsonObject;
  var local=includeMenu&&menu["studioStyle"] is JsonObject options?new Layer(options,"Из меню"):null;
  var overrides=(includeProfile?ProfileAppearance(settings,profile):Enumerable.Empty<Layer>()).Prepend(local).Where(layer=>layer!=null).ToArray();
  var layers=overrides.Append(project==null?null:new Layer(project,"Из проекта")).Where(layer=>layer!=null).ToArray();
  var paletteLayer=layers.FirstOrDefault(layer=>Palettes.Contains(PaletteCode(layer.Options["palette"]?.ToString())));
  string palette=PaletteCode(paletteLayer?.Options["palette"]?.ToString())??"orbinexis";
  SetSource("palette",paletteLayer,"Из стандартных настроек");
  var runtimeLayer=layers.FirstOrDefault(layer=>RuntimeStyleCode(layer.Options["runtimeStyle"]?.ToString())!=null);
  string runtimeStyle=RuntimeStyleCode(runtimeLayer?.Options["runtimeStyle"]?.ToString())
   ??(project?["enabled"]?.ToString()=="false"?"autohotpie":"modern");
  SetSource("runtimeStyle",runtimeLayer,project?["enabled"]?.ToString()=="false"?"Из проекта":"По умолчанию");
  bool isModernStyle=runtimeStyle=="modern";
  var shapeLayer=layers.FirstOrDefault(layer=>Shape(layer)!=null);
  string style=shapeLayer==null?"rounded":Shape(shapeLayer);
  if(sources!=null)sources["widgetStyle"]=shapeLayer==null?"Из пресета":
   Styles.Contains(ShapeCode(shapeLayer.Options["widgetStyle"]?.ToString()))?shapeLayer.Source:"Форма пресета · "+shapeLayer.Source.ToLowerInvariant();
  string Shape(Layer layer) {
   var shape=ShapeCode(layer.Options["widgetStyle"]?.ToString());
   return Styles.Contains(shape)?shape:PresetShape(layer.Options["palette"]?.ToString());
  }
  void SetSource(string name,Layer layer,string fallback="Из пресета") {
   if(sources!=null)sources[name]=layer?.Source??fallback;
  }
  JsonNode Value(string name,string fallback="Из пресета") {
   var layer=layers.FirstOrDefault(candidate=>candidate.Options[name]!=null);
   SetSource(name,layer,fallback);
   return layer?.Options[name];
  }
  bool ReadBool(string name,bool fallback) {
   var node=Value(name,"Из стиля Runtime");
   if(node==null)return fallback;
   return node.ToString()!="false";
  }
  var colors=palette switch{
  "original"=>(Rgba(menu["backgroundColor"],"#232323"),Rgba(menu["selectionColor"],"#93E803"),Rgba(menu["fontColor"],"#FFFFFF")),
  "signature"=>("#20242A","#4748C3","#EDF0F4"),
  "clean-circle"=>("#FFFFFF","#E86BA8","#222222"),
  "neon-lights"=>("#110D1C","#FF78C8","#FFF0FA"),
  "purity"=>("#0D0D0D","#8400FF","#F2F2F8"),
  "rainbow-labels"=>("#2B2E36","#52D1DC","#EBEFF5"),
  "blue"=>("#172331","#58B6FF","#EDF6FF"),"violet"=>("#251E35","#BE91FF","#F6EFFF"),"amber"=>("#302619","#FFBD59","#FFF6E8"),"light"=>("#EDF1F5","#2468B4","#172533"),"custom"=>(project?["background"]?.ToString()??"#22272E",project?["accent"]?.ToString()??DefaultAccent,project?["text"]?.ToString()??"#EEF1F5"),"green"=>("#22272E","#9BEA42","#EEF1F5"),_=>("#20242A",DefaultAccent,"#EDF0F4")};
  var accentLayer=overrides.FirstOrDefault(layer=>(useMenuAccent||!ReferenceEquals(layer,local))&&Color(layer.Options["accent"]?.ToString()));
  string accent=accentLayer?.Options["accent"]?.ToString()??colors.Item2;
  SetSource("accent",accentLayer,palette=="custom"&&project?["accent"]!=null?"Из проекта":"Из пресета");
  SetSource("background",null,palette=="custom"&&project?["background"]!=null?"Из проекта":"Из пресета");
  SetSource("text",null,palette=="custom"&&project?["text"]!=null?"Из проекта":"Из пресета");
  int fillAlpha=ReadNumber(Value("fillAlpha"),palette=="signature"?242:245,0,255);
  var highlight=layers.FirstOrDefault(layer=>layer.Options["highlightPercent"]!=null||layer.Options["selectedAlpha"]!=null);
  SetSource("highlightPercent",highlight);
  int emphasis=highlight?.Options["highlightPercent"] is JsonNode percent
   ?(int)Math.Round(ReadNumber(percent,12,0,40)*255/100d):ReadNumber(highlight?.Options["selectedAlpha"],31,0,255);
  var lineLayer=layers.FirstOrDefault(layer=>Color(layer.Options["lineColor"]?.ToString()));
  string lineColor=lineLayer?.Options["lineColor"]?.ToString()??accent;
  SetSource("lineColor",lineLayer,"Из акцента");
  var borderLayer=layers.FirstOrDefault(layer=>BorderStyleCode(layer.Options["borderStyle"]?.ToString())!=null);
  string borderStyle=BorderStyleCode(borderLayer?.Options["borderStyle"]?.ToString())??"glow";
  SetSource("borderStyle",borderLayer,"Из стиля Runtime");
  var cardStyleLayer=layers.FirstOrDefault(layer=>CardStyleCode(layer.Options["cardStyle"]?.ToString())!=null);
  string cardStyle=CardStyleCode(cardStyleLayer?.Options["cardStyle"]?.ToString())??"classic";
  SetSource("cardStyle",cardStyleLayer,"По умолчанию");
  return new(new Colors(colors.Item1,accent,colors.Item3,colors.Item1,style=="square"?0:style=="pill"?22:8,44){
   RuntimeStyle=runtimeStyle,
   CardStyle=cardStyle,
   BorderStyle=borderStyle,
   BorderWidth=ReadNumber(Value("borderWidth","Из стиля Runtime"),2,1,4),
   DialEnabled=ReadBool("dialEnabled",isModernStyle),
   ConeEnabled=ReadBool("coneEnabled",isModernStyle),
   RingNodeEnabled=ReadBool("ringNodeEnabled",isModernStyle),
   IconBadge=ReadBool("iconBadge",isModernStyle),
   HubGlow=ReadBool("hubGlow",isModernStyle),
   CardTintPercent=ReadNumber(Value("cardTintPercent","Из стиля Runtime"),isModernStyle?16:0,0,40),
   FillAlpha=fillAlpha,SelectedFillAlpha=ReadNumber(Value("selectedFillAlpha","Из непрозрачности карточек"),fillAlpha,0,255),
   SelectedAlpha=emphasis,LineAlpha=ReadNumber(Value("lineAlpha"),255,0,255),
   LineWidth=ReadNumber(Value("lineWidth"),2,1,16),LineEnabled=Value("lineEnabled")?.ToString()!="false",
   LineGlow=Value("lineGlow")?.ToString()!="false",LineSmooth=Value("lineSmooth")?.ToString()!="false",
   LineColor=lineColor
  },palette,style,sources);
 }
 static int ReadNumber(JsonNode node,int fallback,int min,int max)=>
  node is JsonValue value&&value.TryGetValue<int>(out int number)?Math.Clamp(number,min,max):fallback;
 static long Argb(string color,int alpha=255)=>((long)alpha<<24)|Convert.ToInt64(color[1..],16);
 public static void Apply(JsonObject settings){foreach(var p in SettingsDocument.Array(settings,"appProfiles"))foreach(var k in SettingsDocument.Array(p,"pieKeys"))foreach(JsonObject menu in SettingsDocument.Array(k,"pieMenus")){var c=Resolve(settings,menu);menu["studioAppearance"]=new JsonObject{["runtimeStyle"]=c.RuntimeStyle,["cardStyle"]=c.CardStyle,["borderStyle"]=c.BorderStyle,["borderWidth"]=c.BorderWidth,["dialEnabled"]=c.DialEnabled,["coneEnabled"]=c.ConeEnabled,["ringNodeEnabled"]=c.RingNodeEnabled,["iconBadge"]=c.IconBadge,["hubGlow"]=c.HubGlow,["cardTintPercent"]=c.CardTintPercent,["fill"]=Argb(c.Background,c.FillAlpha),["selectedFill"]=Argb(c.Background,c.SelectedFillAlpha),["highlightAlpha"]=c.SelectedAlpha,["accent"]=Argb(c.Accent),["text"]=Argb(c.Text),["selectedText"]=Argb(c.Text),["radius"]=c.Radius,["height"]=c.Height,["line"]=Argb(c.LineColor,c.LineAlpha),["lineWidth"]=c.LineWidth,["lineEnabled"]=c.LineEnabled,["lineGlow"]=c.LineGlow,["lineSmooth"]=c.LineSmooth};}}
}
