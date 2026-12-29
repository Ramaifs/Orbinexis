using System.Windows;
using System.Windows.Media;

namespace Studio;

// The picker and the live overlay share the same frozen vector artwork.
internal sealed record TranslationCardTheme(string Id,string Name,string Start,string End,string Accent) {
 internal static readonly TranslationCardTheme[] All=[
  new("orbit","Орбиты","#15132B","#372856","#DACBFF"),
  new("aurora","Северное сияние","#0D1F2C","#134343","#89F4DD"),
  new("sunset","Закат","#301A30","#A54D4E","#FFCFAC"),
  new("stars","Созвездия","#101828","#344071","#A5D5FF"),
  new("dark","Графит","#22242E","#22242E","#C4B2FF"),
  new("light","Снег","#F0F1FC","#F0F1FC","#584594")
 ];
 internal static TranslationCardTheme Find(string id)=>All.FirstOrDefault(t=>t.Id==id)??All.Single(t=>t.Id=="dark");
 internal Brush Surface {get;}=Gradient(Start,End);
 internal Brush Pattern {get;}=Draw(Id);
 static Color C(string value)=>(Color)ColorConverter.ConvertFromString(value);
 static Brush Gradient(string start,string end){
  var brush=new LinearGradientBrush(C(start),C(end),new Point(.22,0),new Point(1,.35));
  brush.Freeze();return brush;
 }
 static Brush Draw(string id) {
  if(id is "dark" or "light")return null;
  var fade=new LinearGradientBrush{MappingMode=BrushMappingMode.Absolute,StartPoint=new(0,0),EndPoint=new(0,130)};
  fade.GradientStops.Add(new(Colors.Transparent,0));fade.GradientStops.Add(new(Colors.White,.12));
  fade.GradientStops.Add(new(Colors.White,.88));fade.GradientStops.Add(new(Colors.Transparent,1));
  var art=new DrawingGroup{ClipGeometry=new RectangleGeometry(new Rect(0,0,380,130))};
  using(var dc=art.Open()) {
   dc.PushOpacityMask(fade);
   Brush Ink(string hex)=>new SolidColorBrush(C(hex));
   void Dot(double x,double y,double r,string color)=>dc.DrawEllipse(Ink(color),null,new(x,y),r,r);
   dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,380,130));
   for(int i=0;i<42;i++)Dot(145+i*71%235,i*i*17%127,i%5==1?1:.55,"#BFFFFFFF");
   switch(id) {
    case "orbit": break; // Только градиент и звёздная пыль.
    case "aurora":
     for(int j=0;j<42;j++) {
      var wave=Geometry.Parse($"M140 {118+j} C220 {72+j} 238 {-20+2*j} 286 {28+j} S370 {-21+j} 406 -25");
      dc.DrawGeometry(null,new Pen(Ink(j<22?"#3864FDDE":"#3896A4FF"),2),wave);
     }
     break;
    case "sunset":
     Dot(300,68,36,"#FFDA91");
     dc.DrawGeometry(Ink("#A14A55"),null,Geometry.Parse("M140 112 Q239 66 302 81 L380 48 V130 H140 Z"));
     dc.DrawGeometry(Ink("#55294D"),null,Geometry.Parse("M100 121 L280 86 304 97 380 69 V130 H100 Z"));
     dc.DrawGeometry(Ink("#341D3F"),null,Geometry.Parse("M170 125 L310 108 380 92 V130 H170 Z"));
     break;
    case "stars":
     dc.DrawGeometry(null,new Pen(Ink("#BADDFF"),1),Geometry.Parse("M188 29 L241 49 256 87 301 70 337 27 365 42 M241 49 L301 70"));
     foreach(var (x,y) in new[]{(188,29),(241,49),(256,87),(301,70),(337,27),(365,42)}){
      Dot(x,y,6,"#38BCCCFF");Dot(x,y,2.6,"#FFFFFF");
     }
     break;
   }
   dc.Pop();
  }
  var pattern=new DrawingBrush(art){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(0,0,380,130),Stretch=Stretch.Uniform,AlignmentX=AlignmentX.Right,AlignmentY=AlignmentY.Center};
  pattern.Freeze();return pattern;
 }
}
