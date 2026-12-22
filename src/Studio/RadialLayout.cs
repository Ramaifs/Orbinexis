using System.Windows;

namespace Studio;

public static class RadialLayout {
 public static double Angle(int index,int count,double offset)=>(index+.5)*360/count+offset;
 public static double Distance(double radius,double labelRadius,int count)=>
  Math.Max(radius+Math.Max(64,labelRadius),count>6?count*32:0);

 public static Rect Card(Point center,double angle,double distance,double width,double height) {
  double radians=(angle-90)*Math.PI/180;
  double dx=Math.Cos(radians),dy=Math.Sin(radians);
  return new Rect(center.X+distance*dx-(dx>.1?0:dx<-.1?width:width/2),
   center.Y+distance*dy-height/2,width,height);
 }

 public static (Point Start,Point End)? Connector(Point center,double radius,Rect card) {
  var delta=new Point(card.Left+card.Width/2,card.Top+card.Height/2)-center;
  double length=delta.Length;
  if(length<=radius)return null;
  double factor=Math.Max(Math.Abs(delta.X)/(card.Width/2),Math.Abs(delta.Y)/(card.Height/2));
  double edge=1-1/factor;
  if(edge*length<=radius)return null;
  return (center+delta*(radius/length),center+delta*edge);
 }

 public static Rect Place(Rect preferred,Rect area,IReadOnlyList<Rect> occupied,double gap) {
  double width=Math.Min(preferred.Width,area.Width),height=Math.Min(preferred.Height,area.Height);
  double x=Math.Clamp(preferred.X,area.Left,area.Right-width),y=Math.Clamp(preferred.Y,area.Top,area.Bottom-height);
  var natural=new Rect(x,y,width,height);
  if(Fits(natural,occupied,gap))return natural;
  var xs=new HashSet<double>{x,area.Left,area.Right-width};
  var ys=new HashSet<double>{y,area.Top,area.Bottom-height};
  foreach(var other in occupied) {
   xs.Add(Math.Clamp(other.Left-width-gap,area.Left,area.Right-width));
   xs.Add(Math.Clamp(other.Right+gap,area.Left,area.Right-width));
   ys.Add(Math.Clamp(other.Top-height-gap,area.Top,area.Bottom-height));
   ys.Add(Math.Clamp(other.Bottom+gap,area.Top,area.Bottom-height));
  }
  var slots=from row in ys from column in xs
            orderby Math.Abs(column-x)+Math.Abs(row-y),Math.Abs(column-x),row,column
            select new Rect(column,row,width,height);
  foreach(var slot in slots)if(Fits(slot,occupied,gap))return slot;
  return natural;
 }
 static bool Fits(Rect card,IReadOnlyList<Rect> occupied,double gap) {
  foreach(var other in occupied)
   if(card.Left<other.Right+gap&&card.Right>other.Left-gap&&card.Top<other.Bottom+gap&&card.Bottom>other.Top-gap)return false;
  return true;
 }
}
