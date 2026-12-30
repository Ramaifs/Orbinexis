using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Studio;

public sealed class MenuTestWindow : Window {
 public MenuTestWindow(JsonObject settings,JsonObject key,JsonObject menu,string directory,bool simulate=true) {
  var snapshot=(JsonObject)settings.DeepClone();
  var sampleKey=(JsonObject)key.DeepClone();
  int menuIndex=SettingsDocument.Array(key,"pieMenus").IndexOf(menu);
  var profile=key.Parent?.Parent is JsonObject owner?new JsonObject{["studioProfile"]=owner["studioProfile"]?.DeepClone()}:null;
  var preview=new MenuTestPreview();
  preview.Show(snapshot,sampleKey,sampleKey["pieMenus"][menuIndex].AsObject(),directory,profile,simulate);
  Title=(simulate?"Тест меню":"Предпросмотр меню")+" · Orbinexis Studio";Width=960;Height=640;MinWidth=560;MinHeight=400;
  WindowStartupLocation=WindowStartupLocation.CenterOwner;StudioTheme.Apply(this);
  var root=new DockPanel{Margin=new Thickness(16)};Content=root;
  var toolbar=new WrapPanel();DockPanel.SetDock(toolbar,Dock.Top);root.Children.Add(toolbar);
  AddButton(toolbar,"Назад",preview.Back);AddButton(toolbar,"Закрыть · Esc",()=>StudioModalHost.Close(this,false));
  string tLabel=ProfileRules.TriggerModeLabel(ProfileRules.ReadTriggerMode(sampleKey["activationMode"]));
  string sLabel=ProfileRules.SelectionModeLabel(ProfileRules.ReadSelectionMode(sampleKey["activationMode"]));
  var note=new TextBlock{Text=simulate?$"Тест меню · {tLabel} · {sLabel}":"Предпросмотр оформления",FontSize=17,Margin=new Thickness(8,5,0,12)};
  toolbar.Children.Add(note);
  var feedback=new TextBlock{Text=ProfileRules.ReadSelectionMode(sampleKey["activationMode"]) switch {
   "hover"=>"Режим «По наведению»: наведите курсор на опцию, чтобы сразу открыть подменю или запустить действие.",
   "hoverFurther"=>"Режим «При наведении дальше»: наведите на опцию и потяните курсор ближе к краю, чтобы развернуть её.",
   _=>"Выберите сектор мышью или стрелками. Enter открывает подменю."
  },TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,12,0,0)};
  DockPanel.SetDock(feedback,Dock.Bottom);root.Children.Add(feedback);root.Children.Add(preview);
  preview.StatusChanged+=text=>feedback.Text=text;
  root.PreviewKeyDown+=(_,e)=>{
   if(e.Key==Key.Escape){StudioModalHost.Close(this,false);e.Handled=true;return;}
   e.Handled=preview.HandleKey(e.Key);
  };
 }
 static void AddButton(Panel panel,string title,Action action) {
  var button=new Button{Content=title,Margin=new Thickness(0,0,8,8)};button.Click+=(_,_)=>action();panel.Children.Add(button);
 }
}

internal sealed class MenuTestPreview : Canvas {
 JsonObject settings,key,profile;
 string directory;
 bool simulate,showSelection;
 readonly Stack<int> parents=new();
 readonly List<(int Index,Rect Bounds)> cards=new();
 int menuIndex,selected=-1;
 double hoverProgress,lastOuterTriggerRadius,lastHubRadius;
 long stageOpenTicks;
 JsonObject Menu=>key?["pieMenus"]?[menuIndex] as JsonObject;
 string SelectionMode=>ProfileRules.ReadSelectionMode(key?["activationMode"]);
 internal event Action<string> StatusChanged;
 internal event Action<JsonObject> MenuChanged;
 internal event Action<int> SectorSelected;
 internal event Action<int> SubmenuIndexChanged;
 internal bool EditorSelectionMode {get;set;}
 internal int SelectedSectorIndex=>selected;
 internal void SetSelectedSector(int index){selected=index;Draw();}

 internal MenuTestPreview() {
  Focusable=true;KeyDown+=(_,e)=>{if(Keyboard.Modifiers==ModifierKeys.None)e.Handled=HandleKey(e.Key);};
  ClipToBounds=true;
  Background=StudioTheme.DotGrid();
  System.Windows.Automation.AutomationProperties.SetName(this,"Предпросмотр Runtime");
  SizeChanged+=(_,_)=>Draw();
  MouseMove+=(_,e)=>HandlePointerMove(e.GetPosition(this));
  MouseLeave+=(_,_)=>{if(hoverProgress>0){hoverProgress=0;Draw();}};
 }
 void HandlePointerMove(Point pos) {
  if(!simulate||Menu==null||ActualWidth<32||ActualHeight<32)return;
  string sMode=SelectionMode;
  if(sMode=="click")return;
  var center=new Point(ActualWidth/2,ActualHeight/2);
  var delta=pos-center;
  double dist=delta.Length;
  bool guardPassed=(Environment.TickCount64-stageOpenTicks)>=180;
  if(dist<=lastHubRadius) {
   if(hoverProgress>0){hoverProgress=0;Draw();}
   return;
  }
  int nearest=cards.Where(c=>Available(c.Index)).OrderBy(c=>{
   var cDelta=new Point(c.Bounds.Left+c.Bounds.Width/2,c.Bounds.Top+c.Bounds.Height/2)-center;
   double a1=(Math.Atan2(delta.Y,delta.X)*180/Math.PI+450)%360;
   double a2=(Math.Atan2(cDelta.Y,cDelta.X)*180/Math.PI+450)%360;
   double diff=Math.Abs(a1-a2);return Math.Min(diff,360-diff);
  }).Select(c=>c.Index).DefaultIfEmpty(-1).First();
  if(nearest<0)return;
  if(sMode=="hover") {
   selected=nearest;
   if(guardPassed){Choose(nearest);return;}
   Draw();return;
  }
  // hoverFurther: pull cursor from hub toward outer edge to expand submenu / execute option
  double span=Math.Max(22,lastOuterTriggerRadius-lastHubRadius);
  double nextProg=Math.Clamp((dist-lastHubRadius)/span,0,1);
  bool changed=selected!=nearest||Math.Abs(nextProg-hoverProgress)>=0.05;
  selected=nearest;
  hoverProgress=nextProg;
  if(nextProg>=1.0&&guardPassed) {
   hoverProgress=0;
   Choose(nearest);
   return;
  }
  if(changed)Draw();
 }
 internal void Show(JsonObject settings,JsonObject key,JsonObject menu,string directory,JsonObject profile,bool simulate=false,bool showSelection=false) {
  bool different=!ReferenceEquals(this.key,key)||!ReferenceEquals(Menu,menu)||!ReferenceEquals(this.profile,profile);
  this.settings=settings;this.key=key;this.directory=directory;this.profile=profile;this.simulate=simulate;this.showSelection=showSelection;
  if(different) {
   menuIndex=key==null?0:SettingsDocument.Array(key,"pieMenus").IndexOf(menu);
   parents.Clear();
   selected=InitialSelection();
   hoverProgress=0;
   stageOpenTicks=Environment.TickCount64;
  }
  Draw();
 }
 int InitialSelection()=>showSelection&&Menu!=null?
  Enumerable.Range(1,Menu["functions"].AsArray().Count-1).FirstOrDefault(Available,-1):-1;
 internal bool HandleKey(Key key) {
  if(key==Key.Back){Back();return true;}
  if(key==Key.Enter){if(EditorSelectionMode&&Menu?["functions"]?.AsArray().ElementAtOrDefault(selected)?["function"]?.ToString()!="submenu")SectorSelected?.Invoke(selected);else Choose(selected);return true;}
  double? angle=key switch{Key.Up=>0,Key.Right=>90,Key.Down=>180,Key.Left=>270,_=>null};
  if(angle==null)return false;
  var center=new Point(ActualWidth/2,ActualHeight/2);
  selected=cards.Where(card=>Available(card.Index)).OrderBy(card=>{
   var delta=new Point(card.Bounds.Left+card.Bounds.Width/2,card.Bounds.Top+card.Bounds.Height/2)-center;
   double direction=(Math.Atan2(delta.Y,delta.X)*180/Math.PI+450)%360;
   double difference=Math.Abs(direction-angle.Value);return Math.Min(difference,360-difference);
  }).Select(card=>card.Index).DefaultIfEmpty(-1).First();
  Draw();return true;
 }
 bool Available(int index)=>index>0&&index<Menu["functions"].AsArray().Count
  &&Menu["functions"][index]["visible"]?.ToString()!="false"&&Menu["functions"][index]["enabled"]?.ToString()!="false";
 int BackTarget() {
  if(parents.TryPeek(out int parent))return parent;
  if(menuIndex<=0||Menu?["functions"] is not JsonArray functions)return -1;
  var back=functions.FirstOrDefault(sector=>sector?["params"]?["isBack"]?.ToString()=="true");
  return back?["params"]?["pieMenuNumber"]?.GetValue<int>() is int target&&target>=0&&target<key["pieMenus"].AsArray().Count&&target!=menuIndex
   ?target:-1;
 }
 internal void Back() {
  int parent=BackTarget();if(parent<0)return;
  if(parents.Count>0)parents.Pop();
  menuIndex=parent;selected=InitialSelection();hoverProgress=0;stageOpenTicks=Environment.TickCount64;StatusChanged?.Invoke("Возврат в родительское меню.");MenuChanged?.Invoke(Menu);SubmenuIndexChanged?.Invoke(menuIndex);Draw();
 }
 void Choose(int index) {
  if(index<=0||index>=Menu["functions"].AsArray().Count||(!EditorSelectionMode&&!Available(index)))return;
  var sector=Menu["functions"][index];
  if(sector["function"]?.ToString()=="submenu") {
   if(!int.TryParse(sector["params"]?["pieMenuNumber"]?.ToString(),out int target))return;
   if(target<0||target>=key["pieMenus"].AsArray().Count)return;
   if(sector["params"]["isBack"]?.ToString()=="true"){Back();return;}
   if(target==menuIndex)return;
   parents.Push(menuIndex);
   menuIndex=target;selected=InitialSelection();hoverProgress=0;stageOpenTicks=Environment.TickCount64;StatusChanged?.Invoke("Подменю открыто.");MenuChanged?.Invoke(Menu);SubmenuIndexChanged?.Invoke(menuIndex);Draw();return;
  }
  if(simulate){hoverProgress=0;stageOpenTicks=Environment.TickCount64;StatusChanged?.Invoke("Симуляция выбора · "+sector["label"]);Draw();}
 }
 void Draw() {
  Children.Clear();cards.Clear();
  if(Menu==null||ActualWidth<32||ActualHeight<32)return;
  var colors=MenuAppearance.Resolve(settings,Menu,profile:profile);
  var functions=Menu["functions"].AsArray();
  var center=new Point(ActualWidth/2,ActualHeight/2);
  double innerRadius=Math.Max(6,Phase6Features.Number(Menu["radius"]));
  double thickness=Math.Max(0,Phase6Features.Number(Menu["thickness"]));
  double radius=innerRadius+thickness;
  double distance=RadialLayout.Distance(radius,Phase6Features.Number(Menu["labelRadius"]),functions.Count-1);
  bool multi=Phase6Features.RingsEnabled(Menu);
  var radii=Phase6Features.Radii(Menu);
  var appearance=settings["global"]?["globalAppearance"];
  string fontName=appearance?["font"]?.ToString();
  var font=new FontFamily(string.IsNullOrWhiteSpace(fontName)?"Segoe UI":fontName);
  double fontSize=appearance?["fontSize"] is JsonNode configuredFontSize?Math.Max(12,Phase6Features.Number(configuredFontSize)):12;
  bool highlight=settings["global"]?["modernAppearance"]?["highlight"]?.ToString()!="false";
  bool isModern=colors.RuntimeStyle=="modern";
  bool isAhp=colors.RuntimeStyle=="autohotpie";
  var layout=new List<(int Index,string Label,Rect Bounds)>();
  for(int index=1;index<functions.Count;index++) {
   var sector=functions[index].AsObject();
   if(!EditorSelectionMode&&sector["visible"]?.ToString()=="false")continue;
   string title=sector["label"]?.ToString()??"";
   if(sector["hotkey"]?.ToString() is {Length:>0} shortcut)title+="  ["+shortcut+"]";
   var text=new FormattedText(title,System.Globalization.CultureInfo.CurrentCulture,FlowDirection.LeftToRight,
    new Typeface(font,FontStyles.Normal,FontWeights.Normal,FontStretches.Normal),fontSize,Brushes.White,VisualTreeHelper.GetDpi(this).PixelsPerDip);
   double iconSize=sector["icon"]?["size"] is JsonValue size?Phase6Features.Number(size):0;
   double inset=iconSize>0?iconSize+(isModern&&colors.IconBadge?24:18):(isModern&&colors.IconBadge?46:42);
   int ringIndex=Phase6Features.Ring(sector);
   var group=Enumerable.Range(1,functions.Count-1).Where(i=>!multi||Phase6Features.Ring(functions[i])==ringIndex).ToList();
   double sectorAngle=sector["fixedAngle"] is JsonValue faVal
    ?Phase6Features.Number(faVal)
    :RadialLayout.Angle(group.IndexOf(index),group.Count,Phase6Features.Number(Menu["pieAngle"]));
   layout.Add((index,title,RadialLayout.Card(new Point(),sectorAngle,
    multi?radii[Math.Clamp(ringIndex,0,radii.Length-1)]:distance,
    Math.Max(168,Math.Ceiling(text.WidthIncludingTrailingWhitespace+inset+16+(MenuVisuals.HasChevron(sector)?24:0))),
    Math.Max(colors.Height,Math.Ceiling(text.Height+16)))));
  }
  double extentX=layout.Select(card=>Math.Max(-card.Bounds.Left,card.Bounds.Right)).Append(radius).Max();
  double extentY=layout.Select(card=>Math.Max(-card.Bounds.Top,card.Bounds.Bottom)).Append(radius).Max();
  double scale=Math.Min(1,Math.Min((center.X-8)/extentX,(center.Y-8)/extentY));
  var area=new Rect(4,4,ActualWidth-8,ActualHeight-8);
  var occupied=new List<Rect>{new(center.X-radius*scale/2,center.Y-radius*scale/2,radius*scale,radius*scale)};
  var placed=new List<(int Index,string Label,Rect Rect,bool Available,bool Active)>();
  foreach(var card in layout) {
   var rect=new Rect(center.X+card.Bounds.X*scale,center.Y+card.Bounds.Y*scale,card.Bounds.Width*scale,card.Bounds.Height*scale);
   rect=RadialLayout.Place(rect,area,occupied,3*scale);
   occupied.Add(rect);
   cards.Add((card.Index,rect));
   bool available=Available(card.Index);
   bool active=card.Index==selected&&available&&highlight;
   placed.Add((card.Index,card.Label,rect,available,active));
  }
  double hubR=radius*scale;
  lastHubRadius=hubR;
  lastOuterTriggerRadius=Math.Max(hubR+56*scale,distance*scale*0.92);
  double dialR=Math.Max(hubR+8*scale,(multi?radii.Min():distance)*scale*.78);
  if(isModern) {
   foreach(var p in placed) {
    if(RadialLayout.Connector(center,hubR,p.Rect) is {} conn)dialR=Math.Min(dialR,(conn.End-center).Length-7*scale);
   }
   dialR=Math.Max(hubR+7*scale,dialR);
   MenuVisuals.DrawModernBackdrop(this,center,hubR,dialR,placed.Select(p=>(p.Rect,p.Active)).ToList(),colors,scale);
  } else if(isAhp) {
   MenuVisuals.DrawAutoHotPieWheel(this,center,innerRadius*scale,Math.Max(8*scale,thickness*scale),functions.Count-1,selected,Phase6Features.Number(Menu["pieAngle"]),colors,scale);
  } else {
   MenuVisuals.DrawRing(this,center,hubR,colors,scale);
  }
  if(BackTarget()>=0) {
   double size=Math.Clamp(hubR,24,34);
   var back=new Button{Content=KandoShellView.VectorGlyph("M19 12 H5 M11 6 L5 12 L11 18",16),Width=size,Height=size,FontSize=20,Padding=new Thickness(0),ToolTip="Вернуться на уровень выше"};
   System.Windows.Automation.AutomationProperties.SetName(back,"Вернуться на уровень выше");
   back.Click+=(_,_)=>Back();
   SetLeft(back,center.X-size/2);SetTop(back,center.Y-size/2);SetZIndex(back,2);Children.Add(back);
  } else if(isModern) {
   MenuVisuals.DrawCenterPieEmblem(this,center,hubR,colors,scale);
  } else if(!isAhp) {
   MenuVisuals.DrawCenterMarker(this,center,colors,scale);
  }
  if(EditorSelectionMode) {
   double hitSize=Math.Max(36,hubR*2);
   var hubHit=new Border{
    Width=hitSize,Height=hitSize,CornerRadius=new CornerRadius(hitSize/2),
    Background=Brushes.Transparent,Cursor=Cursors.Hand,
    ToolTip=BackTarget()>=0?"Нажмите для выбора свойств меню (двойной клик - назад)":"Свойства меню"
   };
   hubHit.MouseLeftButtonDown+=(_,e)=>{
    if(e.ClickCount==2&&BackTarget()>=0){Back();e.Handled=true;return;}
    selected=-1;Draw();SectorSelected?.Invoke(-1);e.Handled=true;
   };
   SetLeft(hubHit,center.X-hitSize/2);SetTop(hubHit,center.Y-hitSize/2);SetZIndex(hubHit,1);Children.Add(hubHit);
  }
  if(multi)foreach(double ringRadius in radii) {
   double size=2*ringRadius*scale;
   var guide=new Ellipse{Width=size,Height=size,Stroke=StudioTheme.Brush(colors.Accent),
    StrokeThickness=scale,Opacity=.35,StrokeDashArray=new DoubleCollection{3,5},IsHitTestVisible=false};
   SetLeft(guide,center.X-size/2);SetTop(guide,center.Y-size/2);Children.Add(guide);
  }
  foreach(var p in placed) {
   var sector=functions[p.Index].AsObject();
   string sectorAccent=MenuAppearance.SectorAccent(sector,colors);
   string lineOverride=MenuAppearance.HasSectorColor(sector)?sectorAccent:null;
   if(p.Active) {
    if(isModern) {
     MenuVisuals.DrawCardBorderFX(this,p.Rect,colors,scale,sectorAccent);
    } else if(!isAhp&&colors.SelectedAlpha>0) {
     MenuVisuals.DrawCardHalo(this,p.Rect,colors,sectorAccent);
    }
    if(!isAhp&&colors.LineEnabled&&colors.LineAlpha>0) {
     MenuVisuals.DrawSelection(this,center,isModern?hubR+3*scale:hubR,p.Rect,colors,scale,lineOverride);
     if(isModern&&colors.RingNodeEnabled&&colors.DialEnabled)MenuVisuals.DrawRingNode(this,center,dialR,p.Rect,colors,scale,lineOverride);
    }
    if(!isAhp)MenuVisuals.DrawDirection(this,center,isModern?hubR+3*scale:hubR,p.Rect,colors,scale,sectorAccent);
    if(simulate&&hoverProgress>0.01) {
     var outerGuide=new Ellipse{Width=2*lastOuterTriggerRadius,Height=2*lastOuterTriggerRadius,Stroke=StudioTheme.Brush(sectorAccent),StrokeThickness=1.2*scale,Opacity=0.28,StrokeDashArray=new DoubleCollection{4,4},IsHitTestVisible=false};
     SetLeft(outerGuide,center.X-lastOuterTriggerRadius);SetTop(outerGuide,center.Y-lastOuterTriggerRadius);Children.Add(outerGuide);
     double tRad=(isModern?hubR+9*scale:hubR+6*scale);
     double sweep=Math.Clamp(359.5*hoverProgress,12,359.5);
     var dir=new Point(p.Rect.Left+p.Rect.Width/2,p.Rect.Top+p.Rect.Height/2)-center;
     double baseAng=Math.Atan2(dir.Y,dir.X);
     double aStart=baseAng-(sweep*Math.PI/360.0),aEnd=baseAng+(sweep*Math.PI/360.0);
     var p0=new Point(center.X+tRad*Math.Cos(aStart),center.Y+tRad*Math.Sin(aStart));
     var p1=new Point(center.X+tRad*Math.Cos(aEnd),center.Y+tRad*Math.Sin(aEnd));
     var fig=new PathFigure{StartPoint=p0};
     fig.Segments.Add(new ArcSegment(p1,new Size(tRad,tRad),0,sweep>180,SweepDirection.Clockwise,true));
     var arcPath=new System.Windows.Shapes.Path{Data=new PathGeometry{Figures={fig}},Stroke=StudioTheme.Brush(sectorAccent),StrokeThickness=3.2*scale,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,IsHitTestVisible=false};
     Children.Add(arcPath);
    }
   }
   string textHex=MenuVisuals.CardTextHex(colors,sector,p.Active);
   string iconHex=colors.CardStyle=="tinted"?textHex:(p.Active?sectorAccent:textHex);
   var content=MenuVisuals.RuntimeContent(sector,p.Label,textHex,iconHex,directory,scale,colors,p.Active);
   content.Opacity=p.Available?1:.4;
   double borderTh=p.Active?(isModern?colors.BorderWidth:1.6)*scale:(colors.CardStyle=="glass"?1.25:1)*scale;
   var button=new Button{Content=content,Width=p.Rect.Width,Height=p.Rect.Height,IsEnabled=EditorSelectionMode||p.Available,
    FontFamily=font,FontSize=Math.Max(6,fontSize*scale),Padding=new Thickness((isModern?10:12)*scale,0,(isModern?10:12)*scale,0),
    BorderBrush=MenuVisuals.CardBorderBrush(colors,sector,p.Active),BorderThickness=new Thickness(borderTh),
    Background=MenuVisuals.CardSurfaceBrush(colors,sector,p.Active),
    Style=MenuVisuals.CardStyle((int)Math.Round(colors.Radius*scale),sectorAccent),Tag=p.Index};
   System.Windows.Automation.AutomationProperties.SetName(button,sector["label"]?.ToString()??"Сектор");
   int index=p.Index;
   if(EditorSelectionMode) {
    button.Click+=(_,_)=>{selected=index;Draw();SectorSelected?.Invoke(index);};
    button.MouseDoubleClick+=(_,e)=>{
     if(functions[index]?["function"]?.ToString()=="submenu"){Choose(index);e.Handled=true;}
    };
   } else {
    button.MouseEnter+=(_,_)=>{if(selected==index)return;selected=index;Draw();};
    button.Click+=(_,_)=>Choose(index);
   }
   SetLeft(button,p.Rect.X);SetTop(button,p.Rect.Y);Children.Add(button);
  }
 }
}
