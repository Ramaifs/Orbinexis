using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml;
using System.Xml.Linq;

namespace Studio;

public static class IconImport {
 public static string Copy(string file,string directory) {
  string extension=Path.GetExtension(file).ToLowerInvariant();
  if(extension is ".exe" or ".dll")return MenuVisuals.Extract(file,directory)??throw new InvalidDataException("В файле нет извлекаемой иконки.");
  if(new FileInfo(file).Length>8*1024*1024)throw new InvalidDataException("Файл иконки превышает 8 МиБ.");
  string name="custom/"+Guid.NewGuid().ToString("N")+".png",target=Path.Combine(directory,name);
  BitmapSource bitmap;
  if(extension==".svg")bitmap=RasterizeSvg(file);
  else if(extension==".ico") {
   using var stream=File.OpenRead(file);
   bitmap=new IconBitmapDecoder(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad)
    .Frames.Where(frame=>frame.PixelWidth<=1024&&frame.PixelHeight<=1024).MaxBy(frame=>frame.PixelWidth*frame.PixelHeight)
    ??throw new InvalidDataException("ICO не содержит подходящего размера.");
  }else if(extension==".png"&&IconFiles.Png(file)) {
   Directory.CreateDirectory(Path.GetDirectoryName(target));File.Copy(file,target);return name;
  }else throw new InvalidDataException("Выберите корректный PNG, ICO, SVG либо EXE / DLL с иконкой.");
  Directory.CreateDirectory(Path.GetDirectoryName(target));
  var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
  using var output=new FileStream(target,FileMode.CreateNew);
  encoder.Save(output);return name;
 }
 static BitmapSource RasterizeSvg(string file) {
  using var reader=XmlReader.Create(file,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=512000});
  var svg=XElement.Load(reader);
  if(svg.Name.LocalName!="svg")throw new InvalidDataException("Ожидался SVG.");
  var viewBox=((string)svg.Attribute("viewBox")??"0 0 24 24").Split(new[]{' ',',','\t','\n','\r'},StringSplitOptions.RemoveEmptyEntries)
   .Select(v=>double.Parse(v,CultureInfo.InvariantCulture)).ToArray();
  if(viewBox.Length!=4||viewBox.Any(n=>!double.IsFinite(n)||Math.Abs(n)>100000)||viewBox[2]<=0||viewBox[3]<=0)
   throw new InvalidDataException("Некорректный viewBox SVG.");
  var visual=new DrawingVisual();
  using(var drawing=visual.RenderOpen()) {
   double scale=Math.Min(60/viewBox[2],60/viewBox[3]);
   drawing.PushTransform(new MatrixTransform(scale,0,0,scale,(64-viewBox[2]*scale)/2-viewBox[0]*scale,(64-viewBox[3]*scale)/2-viewBox[1]*scale));
   Draw(svg,Brushes.Black,null,1);
   drawing.Pop();
   void Draw(XElement node,Brush inheritedFill,Brush inheritedStroke,double inheritedWidth,int depth=0) {
    if(depth>32||node.Attribute("transform")!=null||node.Attribute("style")!=null)
     throw new InvalidDataException("Для SVG с преобразованиями или стилями используйте PNG.");
    Brush fill=ReadBrush((string)node.Attribute("fill"),inheritedFill),stroke=ReadBrush((string)node.Attribute("stroke"),inheritedStroke);
    double strokeWidth=Number(node,"stroke-width",inheritedWidth);
    if(node.Name.LocalName is "svg" or "g"){foreach(var child in node.Elements())Draw(child,fill,stroke,strokeWidth,depth+1);return;}
    Geometry geometry=node.Name.LocalName switch {
     "path"=>Geometry.Parse((string)node.Attribute("d")??""),
     "circle"=>new EllipseGeometry(new Point(Number(node,"cx"),Number(node,"cy")),Number(node,"r"),Number(node,"r")),
     "ellipse"=>new EllipseGeometry(new Point(Number(node,"cx"),Number(node,"cy")),Number(node,"rx"),Number(node,"ry")),
     "rect"=>new RectangleGeometry(new Rect(Number(node,"x"),Number(node,"y"),Number(node,"width"),Number(node,"height")),Number(node,"rx"),Number(node,"ry")),
     "line"=>new LineGeometry(new Point(Number(node,"x1"),Number(node,"y1")),new Point(Number(node,"x2"),Number(node,"y2"))),
     "polygon" or "polyline"=>Geometry.Parse("M "+((string)node.Attribute("points")??"")+(node.Name.LocalName=="polygon"?" Z":"")),
     "title" or "desc"=>Geometry.Empty,
     _=>throw new InvalidDataException("SVG содержит неподдерживаемые элементы. Используйте PNG.")
    };
    if(geometry==Geometry.Empty)return;
    drawing.DrawGeometry(node.Name.LocalName=="line"?null:fill,stroke==null?null:new Pen(stroke,Math.Clamp(strokeWidth,0,1000)),geometry);
   }
  }
  var bitmap=new RenderTargetBitmap(64,64,96,96,PixelFormats.Pbgra32);
  bitmap.Render(visual);return bitmap;
 }
 static double Number(XElement node,string attribute,double fallback=0)=>
  node.Attribute(attribute) is XAttribute value?double.Parse(value.Value,CultureInfo.InvariantCulture):fallback;
 static Brush ReadBrush(string value,Brush fallback)=>value switch {
  null=>fallback,"none"=>null,"currentColor"=>Brushes.Black,
  _=>new SolidColorBrush((Color)ColorConverter.ConvertFromString(value))
 };
}
