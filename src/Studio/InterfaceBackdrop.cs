using System.Windows;
using System.Windows.Media;

namespace Studio;
internal sealed class InterfaceBackdrop : FrameworkElement {
 protected override void OnRender(DrawingContext dc) {
  base.OnRender(dc);if(ActualWidth<=0||ActualHeight<=0)return;
  var accent=(Color)ColorConverter.ConvertFromString(StudioTheme.Palette.Accent);
  var mist=new RadialGradientBrush(Color.FromArgb(13,accent.R,accent.G,accent.B),Colors.Transparent){Center=new Point(.82,.08),GradientOrigin=new Point(.82,.08),RadiusX=.7,RadiusY=.6};
  dc.DrawRectangle(mist,null,new Rect(0,0,ActualWidth,ActualHeight));
  var lower=new RadialGradientBrush(Color.FromArgb(6,96,215,173),Colors.Transparent){Center=new Point(.08,.92),GradientOrigin=new Point(.08,.92),RadiusX=.6,RadiusY=.5};
  dc.DrawRectangle(lower,null,new Rect(0,0,ActualWidth,ActualHeight));
 }
}
