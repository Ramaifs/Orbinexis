using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
namespace Studio;

public sealed class MenuExamplePreview : Grid {
 readonly Canvas canvas=new(){ClipToBounds=true,MinHeight=160};
 readonly TextBlock caption=new(){Margin=new Thickness(10,4,10,6),Foreground=StudioTheme.Brush("#B4C4CE"),TextWrapping=TextWrapping.Wrap};
 JsonObject appearance,profile;string resourceDirectory;
 JsonObject menu;SectorContext context=new();int selected;string gesture="";bool resolve;
 readonly bool showRuntimeCenter;
 public event Action<int> SectorSelected;
 public MenuExamplePreview():this(false){}
 public MenuExamplePreview(bool showRuntimeCenter) {
  this.showRuntimeCenter=showRuntimeCenter;
  Background=StudioTheme.Brush("#10151B");
  RowDefinitions.Add(new());
  RowDefinitions.Add(new(){Height=GridLength.Auto});
  Children.Add(canvas);
  SetRow(caption,1);
  Children.Add(caption);
  var previewArea=showRuntimeCenter?(FrameworkElement)canvas:this;
  previewArea.SizeChanged+=(_,_)=>Draw();
 }
 public void Show(JsonObject source,int selectedSector,SectorContext snapshot,string directions="",bool dynamic=false,string description="",JsonObject appearanceSettings=null,string projectDirectory=null,JsonObject appearanceProfile=null) {appearance=appearanceSettings;profile=appearanceProfile;resourceDirectory=projectDirectory;menu=source;selected=selectedSector;context=snapshot;gesture=directions;resolve=dynamic;caption.Text=description;Draw();}
 void Draw(){canvas.Children.Clear();if(menu==null)return;double w=ActualWidth,h=showRuntimeCenter?canvas.ActualHeight:Math.Max(160,ActualHeight-caption.ActualHeight);if(w<50||h<=0)return;var colors=MenuAppearance.Resolve(appearance??new JsonObject{["global"]=new JsonObject()},menu,profile:profile);var items=SettingsDocument.Array(menu,"functions");bool multi=Phase6Features.RingsEnabled(menu);
  var radii=multi?Phase6Features.Radii(menu):new[]{180.0};
  double scale=Math.Max(.04,Math.Min((w-170)/2,(h-65)/2)/radii[^1]);
  double cx=w/2,cy=h/2;
  if(!showRuntimeCenter||multi)foreach(double radius in radii){double r=radius*scale;var shape=new Ellipse{Width=r*2,Height=r*2,Stroke=StudioTheme.Brush("#44545E"),StrokeThickness=1};Canvas.SetLeft(shape,cx-r);Canvas.SetTop(shape,cy-r);canvas.Children.Add(shape);}
  if(showRuntimeCenter) {
   double radius=Phase6Features.Number(menu["radius"])+Phase6Features.Number(menu["thickness"]);
   double centerScale=multi?scale:radii[0]*scale/RadialLayout.Distance(radius,Phase6Features.Number(menu["labelRadius"]),items.Count-1);
   var center=new Point(cx,cy);
   MenuVisuals.DrawRing(canvas,center,radius*centerScale,colors,centerScale);
   MenuVisuals.DrawCenterMarker(canvas,center,colors,centerScale);
  }
  for(int index=0;index<items.Count;index++){
   if(showRuntimeCenter&&index==0)continue;
   int sectorIndex=index;var original=items[index].AsObject();var item=resolve?Phase6Features.Resolve(original,context):original;bool center=index==0,hidden=item["visible"]?.GetValue<bool>()==false;int ring=multi?Math.Clamp(Phase6Features.Ring(original),0,radii.Length-1):0;var group=Enumerable.Range(1,items.Count-1).Where(i=>!multi||Phase6Features.Ring(items[i])==ring).ToList();
   double angle=center?0:((group.IndexOf(index)+.5)*360/Math.Max(1,group.Count)+(menu["pieAngle"] is JsonNode offset?Phase6Features.Number(offset):0)-90)*Math.PI/180,r=center?0:radii[ring]*scale;
   double x=cx+Math.Cos(angle)*r,y=cy+Math.Sin(angle)*r,bw=center?(multi?28:48):Math.Min(142,Math.Max(54,2*r*Math.Sin(Math.PI/Math.Max(2,group.Count))*.78));
   double cardHeight=showRuntimeCenter?colors.Height-(multi?12:6):Math.Min(colors.Height,multi?32:38);
   double bh=center?(multi?28:48):cardHeight;
   if(!center&&Math.Abs(Math.Cos(angle))>.15)x+=Math.Sign(Math.Cos(angle))*bw/2;
   var text=new TextBlock{Text=center?(multi?"●":"Центр"):hidden?"Свободная позиция":item["label"]?.ToString(),FontSize=11,TextWrapping=TextWrapping.Wrap,TextAlignment=TextAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
   var button=new Button{Content=text,Width=bw,Height=bh,Padding=new Thickness(4),Opacity=hidden ? .35 : 1,Background=StudioTheme.Brush(index==selected?colors.Selected:colors.Background),Foreground=StudioTheme.Brush(index==selected?colors.SelectedText:colors.Text),BorderBrush=StudioTheme.Brush(colors.Accent),BorderThickness=new Thickness(index==selected?2:1),ToolTip=(center?"Центр":"Кольцо "+(ring+1))+" · "+item["function"]};
   if(!center)button.Content=MenuVisuals.Content(item,hidden?"Свободная позиция":item["label"]?.ToString(),index==selected?colors.SelectedText:colors.Text,resourceDirectory,iconColor:index==selected?colors.SelectedText:colors.Accent);button.Style=MenuVisuals.CardStyle(colors.Radius);
   button.Click+=(_,_)=>SectorSelected?.Invoke(sectorIndex);Canvas.SetLeft(button,x-bw/2);Canvas.SetTop(button,y-bh/2);canvas.Children.Add(button);
  }
  if(gesture.Length>0){double x=cx,y=cy;foreach(string token in gesture.Split(',',StringSplitOptions.RemoveEmptyEntries)){int d=Array.IndexOf(Phase6Features.Directions,token);if(d<0)continue;double a=d*Math.PI/4,nx=x+30*Math.Sin(a),ny=y-30*Math.Cos(a);canvas.Children.Add(new Line{X1=x,Y1=y,X2=nx,Y2=ny,Stroke=StudioTheme.Brush("#9BEA42"),StrokeThickness=3,IsHitTestVisible=false});x=nx;y=ny;}var dot=new Ellipse{Width=7,Height=7,Fill=StudioTheme.Brush("#9BEA42"),IsHitTestVisible=false};Canvas.SetLeft(dot,x-3.5);Canvas.SetTop(dot,y-3.5);canvas.Children.Add(dot);}
 }
}
