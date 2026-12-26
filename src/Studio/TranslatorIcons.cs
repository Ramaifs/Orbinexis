using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Studio;

internal static class TranslatorIcons {
 // 24x24 vector stroke icons for Translator Studio and Runtime overlay actions.
 internal static readonly IReadOnlyDictionary<string,string> Paths=new Dictionary<string,string> {
  ["right"]="M 9 5 L 16 12 L 9 19",
  ["left"]="M 15 5 L 8 12 L 15 19",
  ["down"]="M 6 9 L 12 15 L 18 9",
  ["check"]="M 5 12 L 9 16 L 19 6",
  ["swap"]="M 3 8 L 20 8 L 16 4 M 21 16 L 4 16 L 8 20",
  ["arrow"]="M 3 12 L 20 12 M 14 6 L 20 12 L 14 18",
  ["close"]="M 6 6 L 18 18 M 6 18 L 18 6",
  ["lang"]="M 2 5 L 14 5 M 8 2 L 8 5 M 5 8 C 6 11 9 14 12 15 M 12 5 C 11 11 7 15 2 17 M 12 21 L 17 9 L 22 21 M 14 17 L 20 17",
  ["book"]="M 12 6 Q 8 3 2 5 L 2 20 Q 8 18 12 21 Q 16 18 22 20 L 22 5 Q 16 3 12 6 L 12 21",
  ["display"]="M 4 3 L 20 3 Q 22 3 22 5 L 22 15 Q 22 17 20 17 L 4 17 Q 2 17 2 15 L 2 5 Q 2 3 4 3 M 12 17 L 12 21 M 7 21 L 17 21",
  ["launch"]="M 13 2 L 4 14 L 11 14 L 10 22 L 20 9 L 12 9 Z",
  ["window"]="M 4 4 L 20 4 Q 22 4 22 6 L 22 18 Q 22 20 20 20 L 4 20 Q 2 20 2 18 L 2 6 Q 2 4 4 4 M 2 9 L 22 9 M 6 6.5 L 6.3 6.5 M 9 6.5 L 9.3 6.5",
  ["keys"]="M 3 5 L 21 5 Q 22 5 22 7 L 22 17 Q 22 19 21 19 L 3 19 Q 2 19 2 17 L 2 7 Q 2 5 3 5 M 6 9 L 6.2 9 M 10 9 L 10.2 9 M 14 9 L 14.2 9 M 18 9 L 18.2 9 M 6 12 L 6.2 12 M 10 12 L 10.2 12 M 14 12 L 14.2 12 M 18 12 L 18.2 12 M 8 15 L 16 15",
  ["shield"]="M 12 2 Q 16 5 21 5 L 21 11 Q 21 18 12 22 Q 3 18 3 11 L 3 5 Q 8 5 12 2 M 8 12 L 11 15 L 16 9",
  ["cpu"]="M 5 5 L 19 5 L 19 19 L 5 19 Z M 9 9 L 15 9 L 15 15 L 9 15 Z M 9 2 L 9 5 M 15 2 L 15 5 M 9 19 L 9 22 M 15 19 L 15 22 M 2 9 L 5 9 M 2 15 L 5 15 M 19 9 L 22 9 M 19 15 L 22 15",
  ["globe"]="M 21 12 A 9 9 0 1 1 3 12 A 9 9 0 1 1 21 12 M 3 12 L 21 12 M 12 3 Q 4 12 12 21 Q 20 12 12 3",
  ["sliders"]="M 3 7 L 6 7 M 10 7 L 21 7 M 3 17 L 14 17 M 18 17 L 21 17 M 6 7 A 2 2 0 1 0 10 7 A 2 2 0 1 0 6 7 M 14 17 A 2 2 0 1 0 18 17 A 2 2 0 1 0 14 17",
  ["sun"]="M 17 12 A 5 5 0 1 0 7 12 A 5 5 0 1 0 17 12 M 12 2 L 12 4 M 12 20 L 12 22 M 2 12 L 4 12 M 20 12 L 22 12 M 5 5 L 6.5 6.5 M 17.5 17.5 L 19 19 M 5 19 L 6.5 17.5 M 17.5 6.5 L 19 5",
  ["moon"]="M 21 14 A 9 9 0 0 1 10 3 A 9 9 0 1 0 21 14",
  ["copy"]="M 9 8 L 20 8 L 20 21 L 9 21 Z M 6 16 L 4 16 L 4 3 L 15 3 L 15 5",
  ["chat"]="M 21 11 A 9 8 0 0 1 12 19 L 8 19 L 3 21 L 4 15 A 9 8 0 1 1 21 11",
  ["reset"]="M 4 11 A 8 8 0 1 1 6 18 M 4 5 L 4 11 L 10 11",
  ["add"]="M 12 4 L 12 20 M 4 12 L 20 12",
  ["play"]="M 6 4 L 19 12 L 6 20 Z",
  ["star"]="M 12 2 L 15 9 L 22 9.5 L 16.7 14.5 L 18 22 L 12 18 L 6 22 L 7.3 14.5 L 2 9.5 L 9 9 Z",
  ["gear"]="M 9 4 L 10 2 L 14 2 L 15 4 L 17 5 L 19 4.7 L 21 8.2 L 19.4 10.2 L 19.4 13.8 L 21 15.8 L 19 19.3 L 17 19 L 15 20 L 14 22 L 10 22 L 9 20 L 7 19 L 5 19.3 L 3 15.8 L 4.6 13.8 L 4.6 10.2 L 3 8.2 L 5 4.7 L 7 5 Z M 15.5 12 A 3.5 3.5 0 1 0 8.5 12 A 3.5 3.5 0 1 0 15.5 12",
  ["repeat"]="M 3 9 L 3 8 Q 3 5 6 5 L 20 5 L 17 2 M 20 5 L 17 8 M 21 15 L 21 16 Q 21 19 18 19 L 4 19 L 7 22 M 4 19 L 7 16",
  ["search"]="M 18 11 A 7 7 0 1 1 4 11 A 7 7 0 1 1 18 11 M 16 16 L 21 21",
  ["expand"]="M 15 3 L 21 3 L 21 9 M 9 21 L 3 21 L 3 15 M 21 3 L 14 10 M 3 21 L 10 14",
  ["collapse"]="M 4 14 L 10 14 L 10 20 M 20 10 L 14 10 L 14 4 M 14 10 L 21 3 M 10 14 L 3 21",
  ["refresh"]="M 20 11 A 8 8 0 1 0 18 17 M 20 4 L 20 11 L 13 11",
  ["info"]="M 21 12 A 9 9 0 1 1 3 12 A 9 9 0 1 1 21 12 M 12 11 L 12 16 M 12 8 L 12.1 8",
  ["sparkles"]="M 12 3 L 13.8 8.2 L 19 10 L 13.8 11.8 L 12 17 L 10.2 11.8 L 5 10 L 10.2 8.2 Z M 19 15 L 19.9 17.1 L 22 18 L 19.9 18.9 L 19 21 L 18.1 18.9 L 16 18 L 18.1 17.1 Z",
  ["volume"]="M 11 5 L 6 9 L 2 9 L 2 15 L 6 15 L 11 19 Z M 15.5 8.5 A 5 5 0 0 1 15.5 15.5 M 18.5 5.5 A 9 9 0 0 1 18.5 18.5",
  ["stop"]="M 6 6 L 18 6 Q 19 6 19 7 L 19 17 Q 19 18 18 18 L 6 18 Q 5 18 5 17 L 5 7 Q 5 6 6 6 Z",
  ["image"]="M 4 4 L 20 4 Q 21 4 21 5 L 21 19 Q 21 20 20 20 L 4 20 Q 3 20 3 19 L 3 5 Q 3 4 4 4 M 9 9 A 1.5 1.5 0 1 0 6 9 A 1.5 1.5 0 1 0 9 9 M 21 15 L 16 10 L 6 20",
  ["upload"]="M 12 15 L 12 4 M 7 9 L 12 4 L 17 9 M 4 17 L 4 19 Q 4 20 5 20 L 19 20 Q 20 20 20 19 L 20 17",
  ["clipboard"]="M 9 4 L 15 4 L 15 7 L 9 7 Z M 15 5 L 18 5 Q 19 5 19 6 L 19 20 Q 19 21 18 21 L 6 21 Q 5 21 5 20 L 5 6 Q 5 5 6 5 L 9 5",
  ["download"]="M 12 4 L 12 15 M 7 10 L 12 15 L 17 10 M 4 17 L 4 19 Q 4 20 5 20 L 19 20 Q 20 20 20 19 L 20 17",
  ["crop"]="M 6 2 L 6 16 Q 6 18 8 18 L 22 18 M 2 6 L 16 6 Q 18 6 18 8 L 18 22",
  ["camera"]="M 4 7 L 7 7 L 9 4 L 15 4 L 17 7 L 20 7 Q 21 7 21 8 L 21 18 Q 21 19 20 19 L 4 19 Q 3 19 3 18 L 3 8 Q 3 7 4 7 M 15.5 13 A 3.5 3.5 0 1 0 8.5 13 A 3.5 3.5 0 1 0 15.5 13",
  ["pause"]="M 7 5 L 10 5 L 10 19 L 7 19 Z M 14 5 L 17 5 L 17 19 L 14 19 Z",
  ["pin"]="M 14 4 L 20 10 L 16 14 L 17 18 L 11 12 L 5 18 L 11 12 L 6 7 L 10 8 Z",
  ["history"]="M 3 12 A 9 9 0 1 0 6 5.5 M 3 4 L 3 9 L 8 9 M 12 7 L 12 12 L 15.5 14",
  ["keyboard"]="M 3 6 L 21 6 Q 22 6 22 7 L 22 17 Q 22 18 21 18 L 3 18 Q 2 18 2 17 L 2 7 Q 2 6 3 6 M 6 10 L 6.3 10 M 10 10 L 10.3 10 M 14 10 L 14.3 10 M 18 10 L 18.3 10 M 7 14 L 17 14",
  ["chevron-right"]="M 9 6 L 15 12 L 9 18",
  ["chevron-down"]="M 6 9 L 12 15 L 18 9",
  ["eye"]="M 2 12 Q 12 4 22 12 Q 12 20 2 12 M 15 12 A 3 3 0 1 0 9 12 A 3 3 0 1 0 15 12",
  ["split"]="M 12 3 L 12 21 M 4 6 L 9 6 Q 10 6 10 7 L 10 17 Q 10 18 9 18 L 4 18 Q 3 18 3 17 L 3 7 Q 3 6 4 6 M 15 6 L 20 6 Q 21 6 21 7 L 21 17 Q 21 18 20 18 L 15 18 Q 14 18 14 17 L 14 7 Q 14 6 15 6",
  ["minus"]="M 5 12 L 19 12"
 };

 static readonly Dictionary<string,Geometry> cache=new();

 internal static Geometry GeometryOf(string name) {
  if(cache.TryGetValue(name,out var cached))return cached;
  var geometry=Geometry.Parse(Paths[name]);
  geometry.Freeze();
  cache[name]=geometry;
  return geometry;
 }

 internal static Viewbox Create(string name,double size=15,Brush stroke=null,string colorResource=null,bool filled=false,double thickness=1.8) {
  var path=new Path {
   Data=GeometryOf(name),
   StrokeThickness=thickness,
   StrokeStartLineCap=PenLineCap.Round,
   StrokeEndLineCap=PenLineCap.Round,
   StrokeLineJoin=PenLineJoin.Round
  };
  if(stroke!=null) {
   path.Stroke=stroke;
   if(filled)path.Fill=stroke;
  }else if(colorResource!=null) {
   path.SetResourceReference(Shape.StrokeProperty,colorResource);
   if(filled)path.SetResourceReference(Shape.FillProperty,colorResource);
  }else {
   var bind=new Binding{RelativeSource=RelativeSource.Self,Path=new PropertyPath("(0)",TextElement.ForegroundProperty)};
   path.SetBinding(Shape.StrokeProperty,bind);
   if(filled)path.SetBinding(Shape.FillProperty,bind);
  }
  var canvas=new Canvas{Width=24,Height=24};
  canvas.Children.Add(path);
  return new Viewbox {
   Width=size,Height=size,Stretch=Stretch.Uniform,
   VerticalAlignment=VerticalAlignment.Center,
   HorizontalAlignment=HorizontalAlignment.Center,
   Child=canvas
  };
 }

 internal static StackPanel WithText(string iconName,string text,double iconSize=15,double fontSize=0,bool strong=false,
  string colorResource=null,Brush brush=null,double gap=7) {
  var row=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  var icon=Create(iconName,iconSize,brush,colorResource);
  icon.Margin=new(0,0,gap,0);
  row.Children.Add(icon);
  var label=new TextBlock{Text=text,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
  if(fontSize>0)label.FontSize=fontSize;
  if(strong)label.FontWeight=FontWeights.SemiBold;
  if(brush!=null)label.Foreground=brush;
  else if(colorResource!=null)label.SetResourceReference(TextBlock.ForegroundProperty,colorResource);
  row.Children.Add(label);
  return row;
 }
}
