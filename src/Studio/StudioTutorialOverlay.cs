using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Studio;

/// <summary>
/// Kando-inspired interactive welcome & tutorial overlay in original Orbinexis cosmic design:
/// 5 numbered left chapters, "Показывать при запуске" switch, and a right 3D fanned card deck
/// with 13 native WPF vector-animated scenes and pagination dots.
/// </summary>
public static class StudioTutorialOverlay {
 sealed record SlideSpec(int ChapterIndex,string Badge,string Title,string Caption,string BgTop,string BgBottom,string Accent,int SceneKind);

 static readonly string[] ChapterNames=[
  "Первые шаги",
  "Подменю и возврат",
  "Режимы выбора",
  "Клавиши и профили",
  "Интерфейсы и помощь"
 ];

 public static void Show(StudioWindow owner,string primaryHotkeyDisplay="Ctrl + Space",Action onOpenOnboarding=null) {
  if(owner?.ModalHost==null)return;
  string hk=string.IsNullOrWhiteSpace(primaryHotkeyDisplay)?"Ctrl + Space":primaryHotkeyDisplay;
  var slides=BuildSlides(hk);
  int current=0;

  var root=new Grid{Width=940,Height=570};
  root.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(232)});
  root.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});

  // Left chapter rail
  var leftDock=new DockPanel{Margin=new Thickness(16,14,12,16)};
  var leftBg=new Border{Child=leftDock,BorderThickness=new Thickness(0,0,1,0)};
  leftBg.SetResourceReference(Border.BackgroundProperty,"OrbitNavigation");
  leftBg.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  Grid.SetColumn(leftBg,0);
  root.Children.Add(leftBg);

  var showAgainToggle=new CheckBox {
   Content="Показывать снова",
   IsChecked=StudioPreferences.Current.ShowTutorialOnStartup,
   Margin=new Thickness(6,10,4,0)
  };
  StudioTheme.UseSwitch(showAgainToggle);
  AutomationProperties.SetName(showAgainToggle,"Показывать туториал при запуске");
  showAgainToggle.Checked+=(_,_)=>StudioPreferences.Current.UpdateTutorialOnStartup(true);
  showAgainToggle.Unchecked+=(_,_)=>StudioPreferences.Current.UpdateTutorialOnStartup(false);
  DockPanel.SetDock(showAgainToggle,Dock.Bottom);
  leftDock.Children.Add(showAgainToggle);

  var leftHeader=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(6,2,4,16)};
  var capGlyph=new TextBlock{Text="🎓",FontSize=18,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,8,0)};
  var leftTitle=new TextBlock{Text="Обучение Orbinexis",FontSize=15,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center};
  leftTitle.SetResourceReference(TextBlock.ForegroundProperty,"OrbitText");
  leftHeader.Children.Add(capGlyph);leftHeader.Children.Add(leftTitle);
  DockPanel.SetDock(leftHeader,Dock.Top);
  leftDock.Children.Add(leftHeader);

  var chapterButtons=new List<Button>();
  var chapterPanel=new StackPanel();
  Action<int> selectSlide=null;
  for(int c=0;c<ChapterNames.Length;c++) {
   int chIdx=c;
   var row=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
   var num=new TextBlock{Text=(c+1).ToString(),FontSize=13,FontWeight=FontWeights.Bold,Width=22,VerticalAlignment=VerticalAlignment.Center};
   num.SetResourceReference(TextBlock.ForegroundProperty,"OrbitAccent");
   var lbl=new TextBlock{Text=ChapterNames[c],FontSize=13,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
   row.Children.Add(num);row.Children.Add(lbl);
   var btn=new Button {
    Content=row,HorizontalContentAlignment=HorizontalAlignment.Left,
    Padding=new Thickness(12,10,12,10),Margin=new Thickness(0,0,0,6),
    BorderThickness=new Thickness(1)
   };
   AutomationProperties.SetName(btn,$"Глава {c+1}: {ChapterNames[c]}");
   btn.Click+=(_,_)=>{
    int first=Array.FindIndex(slides,s=>s.ChapterIndex==chIdx);
    if(first>=0)selectSlide?.Invoke(first);
   };
   chapterButtons.Add(btn);
   chapterPanel.Children.Add(btn);
  }
  leftDock.Children.Add(chapterPanel);

  // Right 3D Card Fan Deck + Dots
  var rightDock=new DockPanel{Margin=new Thickness(18,14,18,14)};
  Grid.SetColumn(rightDock,1);
  root.Children.Add(rightDock);

  // Pagination footer
  var footerDock=new DockPanel{Margin=new Thickness(0,12,0,0)};
  DockPanel.SetDock(footerDock,Dock.Bottom);
  rightDock.Children.Add(footerDock);

  var prevBtn=new Button{Content="‹ Назад",Padding=new Thickness(12,6,12,6),MinWidth=88};
  AutomationProperties.SetName(prevBtn,"Предыдущий слайд");
  DockPanel.SetDock(prevBtn,Dock.Left);
  footerDock.Children.Add(prevBtn);

  var nextBtn=new Button{Content="Далее ›",Padding=new Thickness(14,6,14,6),MinWidth=96};
  nextBtn.SetResourceReference(FrameworkElement.StyleProperty,"OrbitPrimaryButton");
  AutomationProperties.SetName(nextBtn,"Следующий слайд");
  DockPanel.SetDock(nextBtn,Dock.Right);
  footerDock.Children.Add(nextBtn);

  var dotsPanel=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
  var dotButtons=new List<Ellipse>();
  for(int i=0;i<slides.Length;i++) {
   int sIdx=i;
   var dot=new Ellipse{Width=9,Height=9,Margin=new Thickness(4,0,4,0),Cursor=Cursors.Hand};
   dot.MouseLeftButtonUp+=(_,_)=>selectSlide?.Invoke(sIdx);
   dotButtons.Add(dot);
   dotsPanel.Children.Add(dot);
  }
  footerDock.Children.Add(dotsPanel);

  // 3D Fan Deck container
  var deckGrid=new Grid{ClipToBounds=false};
  rightDock.Children.Add(deckGrid);

  // Back fanned cards (-2, -1, +2, +1)
  Border MakeBackCard(double angle,double tx,double scale,double opacity,string bgTop,string bgBot) {
   var b=new Border {
    Width=560,Height=450,CornerRadius=new CornerRadius(18),
    Background=new LinearGradientBrush(ColorHex(bgTop),ColorHex(bgBot),new Point(0,0),new Point(1,1)),
    BorderBrush=new SolidColorBrush(Color.FromArgb(0x55,0xFF,0xFF,0xFF)),BorderThickness=new Thickness(1),
    Opacity=opacity,RenderTransformOrigin=new Point(0.5,0.55),Cursor=Cursors.Hand,
    Effect=new DropShadowEffect{BlurRadius=20,ShadowDepth=4,Opacity=0.35,Color=Colors.Black}
   };
   var tg=new TransformGroup();
   tg.Children.Add(new ScaleTransform(scale,scale));
   tg.Children.Add(new RotateTransform(angle));
   tg.Children.Add(new TranslateTransform(tx,Math.Abs(angle)*0.9));
   b.RenderTransform=tg;
   return b;
  }

  var backL2=MakeBackCard(-8.5,-54,0.88,0.42,"#25193B","#131526");
  var backL1=MakeBackCard(-4.5,-28,0.94,0.68,"#322252","#171B2E");
  var backR2=MakeBackCard(8.5,54,0.88,0.42,"#16323B","#121626");
  var backR1=MakeBackCard(4.5,28,0.94,0.68,"#1C3B47","#151C2E");
  backL1.MouseLeftButtonUp+=(_,_)=>{if(current>0)selectSlide?.Invoke(current-1);};
  backL2.MouseLeftButtonUp+=(_,_)=>{if(current>1)selectSlide?.Invoke(current-2);};
  backR1.MouseLeftButtonUp+=(_,_)=>{if(current<slides.Length-1)selectSlide?.Invoke(current+1);};
  backR2.MouseLeftButtonUp+=(_,_)=>{if(current<slides.Length-2)selectSlide?.Invoke(current+2);};
  deckGrid.Children.Add(backL2);
  deckGrid.Children.Add(backR2);
  deckGrid.Children.Add(backL1);
  deckGrid.Children.Add(backR1);

  // Active front card
  var activeScale=new ScaleTransform(1,1);
  var activeCard=new Border {
   Width=560,Height=456,CornerRadius=new CornerRadius(18),
   BorderThickness=new Thickness(1.2),ClipToBounds=true,
   RenderTransformOrigin=new Point(0.5,0.5),RenderTransform=activeScale,
   Effect=new DropShadowEffect{BlurRadius=32,ShadowDepth=10,Opacity=0.55,Color=Colors.Black}
  };
  var cardContent=new Grid();
  activeCard.Child=cardContent;
  deckGrid.Children.Add(activeCard);

  var sceneCanvas=new Canvas{Width=560,Height=456,ClipToBounds=true};
  cardContent.Children.Add(sceneCanvas);

  // Bottom caption scrim overlay
  var captionScrim=new Border {
   VerticalAlignment=VerticalAlignment.Bottom,
   Padding=new Thickness(24,28,24,20),
   Background=new LinearGradientBrush(Color.FromArgb(0x00,0x09,0x0B,0x14),Color.FromArgb(0xEB,0x09,0x0B,0x14),new Point(0,0),new Point(0,1))
  };
  var captionStack=new StackPanel();
  var badgePill=new Border{CornerRadius=new CornerRadius(6),Padding=new Thickness(8,3,8,3),HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,0,0,6)};
  var badgeTxt=new TextBlock{FontSize=11,FontWeight=FontWeights.SemiBold,Foreground=Brushes.White};
  badgePill.Child=badgeTxt;
  var slideTitle=new TextBlock{FontSize=19,FontWeight=FontWeights.SemiBold,Foreground=Brushes.White,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,5)};
  var slideBody=new TextBlock{FontSize=13,Foreground=new SolidColorBrush(Color.FromRgb(0xD8,0xDD,0xEE)),TextWrapping=TextWrapping.Wrap,LineHeight=19.5};
  captionStack.Children.Add(badgePill);
  captionStack.Children.Add(slideTitle);
  captionStack.Children.Add(slideBody);
  var extraActionWrap=new WrapPanel{Margin=new Thickness(0,10,0,0),Visibility=Visibility.Collapsed};
  captionStack.Children.Add(extraActionWrap);
  captionScrim.Child=captionStack;
  cardContent.Children.Add(captionScrim);

  Action<bool?> closeSelf=null;
  if(onOpenOnboarding!=null) {
   var wizBtn=new Button{Content="Открыть мастер настройки…",Padding=new Thickness(12,6,12,6),Margin=new Thickness(0,0,8,0)};
   wizBtn.SetResourceReference(FrameworkElement.StyleProperty,"OrbitPrimaryButton");
   wizBtn.Click+=(_,_)=>{closeSelf?.Invoke(true);onOpenOnboarding();};
   extraActionWrap.Children.Add(wizBtn);
  }

  // 60 FPS animation timer for live scene demos
  double phase=0;
  var animTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(33)};
  animTimer.Tick+=(_,_)=>{
   phase=(phase+0.025)%1.0;
   RenderScene(sceneCanvas,slides[current],phase,hk);
  };
  root.Loaded+=(_,_)=>animTimer.Start();
  root.Unloaded+=(_,_)=>animTimer.Stop();

  void SelectSlide(int index) {
   current=Math.Clamp(index,0,slides.Length-1);
   var s=slides[current];
   phase=0;
   activeCard.Background=new LinearGradientBrush(ColorHex(s.BgTop),ColorHex(s.BgBottom),new Point(0.1,0),new Point(0.9,1));
   activeCard.BorderBrush=new SolidColorBrush(Color.FromArgb(0x66,ColorHex(s.Accent).R,ColorHex(s.Accent).G,ColorHex(s.Accent).B));
   badgePill.Background=new SolidColorBrush(Color.FromArgb(0x44,ColorHex(s.Accent).R,ColorHex(s.Accent).G,ColorHex(s.Accent).B));
   badgeTxt.Text=s.Badge;
   slideTitle.Text=s.Title;
   slideBody.Text=s.Caption;
   extraActionWrap.Visibility=current==slides.Length-1&&onOpenOnboarding!=null?Visibility.Visible:Visibility.Collapsed;

   backL1.Visibility=current>=1?Visibility.Visible:Visibility.Hidden;
   backL2.Visibility=current>=2?Visibility.Visible:Visibility.Hidden;
   backR1.Visibility=current<=slides.Length-2?Visibility.Visible:Visibility.Hidden;
   backR2.Visibility=current<=slides.Length-3?Visibility.Visible:Visibility.Hidden;

   for(int c=0;c<chapterButtons.Count;c++) {
    bool active=c==s.ChapterIndex;
    chapterButtons[c].SetResourceReference(Control.BackgroundProperty,active?"OrbitSelection":"OrbitNavigation");
    chapterButtons[c].SetResourceReference(Control.BorderBrushProperty,active?"OrbitAccent":"OrbitNavigation");
   }
   for(int i=0;i<dotButtons.Count;i++) {
    bool active=i==current;
    dotButtons[i].Fill=active?new SolidColorBrush(ColorHex(s.Accent)):new SolidColorBrush(Color.FromArgb(0x44,0xD0,0xD4,0xE8));
    dotButtons[i].Width=dotButtons[i].Height=active?11:8;
   }
   prevBtn.IsEnabled=current>0;
   nextBtn.Content=current==slides.Length-1?"Готово ✓":"Далее ›";

   if(SystemParameters.ClientAreaAnimation) {
    var ease=new CubicEase{EasingMode=EasingMode.EaseOut};
    activeScale.BeginAnimation(ScaleTransform.ScaleXProperty,new DoubleAnimation(0.97,1,TimeSpan.FromMilliseconds(160)){EasingFunction=ease});
    activeScale.BeginAnimation(ScaleTransform.ScaleYProperty,new DoubleAnimation(0.97,1,TimeSpan.FromMilliseconds(160)){EasingFunction=ease});
   }
   RenderScene(sceneCanvas,s,phase,hk);
  }

  prevBtn.Click+=(_,_)=>{if(current>0)SelectSlide(current-1);};
  nextBtn.Click+=(_,_)=>{
   if(current<slides.Length-1)SelectSlide(current+1);
   else closeSelf?.Invoke(true);
  };
  root.PreviewKeyDown+=(_,e)=>{
   if(e.Key==Key.Right&&current<slides.Length-1){SelectSlide(current+1);e.Handled=true;}
   else if(e.Key==Key.Left&&current>0){SelectSlide(current-1);e.Handled=true;}
  };

  selectSlide=SelectSlide;
  SelectSlide(0);
  owner.ModalHost.ShowElement("Добро пожаловать в Orbinexis!",root,950,600,closeOnBackdropClick:true,showHeader:true,bindClose:cb=>closeSelf=cb);
 }

 static SlideSpec[] BuildSlides(string hk)=>[
  new(0,"Глава 1 · Знакомство","Быстрые радиальные меню на кончиках пальцев","Orbinexis открывает контекстные круговые меню прямо под курсором.\nЛистайте карточки стрелками или выбирайте главы слева.", "#1D1736","#0F1222","#AF9BFF",0),
  new(0,"Глава 1 · Вызов меню",$"Откройте меню сочетанием {hk}",$"Нажмите {hk} в любом окне, чтобы вызвать радиальное меню.\nЗакрыть его можно клавишей Esc, кликом в центр или правой кнопкой мыши.","#16223A","#0E1220","#78B6FF",1),
  new(0,"Глава 1 · Точность не обязательна","Нажимайте в любом месте сектора","Не нужно целиться в крошечную иконку.\nВесь сектор направления от центра до края экрана принадлежит выбранной опции.","#152B33","#0E141E","#74DDBB",2),
  new(1,"Глава 2 · Подменю","Подменю открывается прямо у курсора","Вам не нужно тянуться через весь экран или ждать окончания анимации.\nДоверьтесь мышечной памяти — следующий круг появляется там, где находится указатель.","#271A3C","#101222","#C4A5FF",3),
  new(1,"Глава 2 · Навигация назад","Возврат по центру или правой кнопкой","Чтобы подняться на уровень выше в подменю, нажмите в центр кольца или кликните ПКМ.\nВ корневом меню это мгновенно закроет круг.","#1B263B","#0E1320","#8DCAFF",4),
  new(1,"Глава 2 · Многоуровневые структуры","Объединяйте команды, сайты, макросы и шаблоны","Создавайте до 12 секторов, вложенные подменю, цепочки действий и динамические переменные {{app_name}}, {{window_name}}, {{pointer_x}}.","#1E2C2E","#0F151D","#7CE2C4",5),
  new(2,"Глава 3 · По клику","Режим «По клику» (по умолчанию)","Наведите курсор на нужную карточку и нажмите левую кнопку мыши.\nИдеально для спокойной работы и изучения новых меню без случайных срабатываний.","#1F1E3A","#0F1220","#AF9BFF",6),
  new(2,"Глава 3 · По наведению","Режим «По наведению» — молниеносный выбор","Как только курсор выходит за пределы центрального круга, подменю сразу раскрывается, а опция срабатывает без единого клика.","#2B1D39","#111220","#FF8AD4",7),
  new(2,"Глава 3 · При наведении дальше","Режим «При наведении дальше» с дугой натяжения","Наведение на опцию сначала подсвечивает её.\nПроведите курсор ближе к внешнему краю — дуга заполнится до 100% и плавно развернёт подменю или запустит команду.","#152E3A","#0E1420","#52D1DC",8),
  new(3,"Глава 4 · Режимы клавиши","Одноразово, Переключение или Зажатие","Настройте поведение клавиши вызова: одноразовое нажатие (по умолчанию), переключение (1-е вкл / 2-е выкл) или зажатие (отжали — меню сразу исчезло).","#2B241A","#13121C","#F2C879",9),
  new(3,"Глава 4 · Профили по приложениям","Автовыбор по окну и прямой вызов поверх всех окон","Назначайте разные профили для Photoshop, браузера и игр.\nДля любого профиля можно задать прямую клавишу вызова поверх любых окон.","#172D2B","#0F151C","#73E0BE",10),
  new(4,"Глава 5 · Три интерфейса на выбор","Orbinexis Studio, Kando Style и AutoHotPie Classic","В Настройках → Studio и мастере настройки можно мгновенно переключать интерфейс приложения — ваш проект studio.json при этом остаётся единым.","#241A3B","#0F1221","#B99BFF",11),
  new(4,"Глава 5 · Всё готово к работе","Интерактивная Справка и встроенный Переводчик","Переводите текст, картинки и игры горячими клавишами, импортируйте меню из Kando в 1 клик и настраивайте любые профили под себя!","#162839","#0E121E","#78B6FF",12)
 ];

 static void RenderScene(Canvas c,SlideSpec s,double t,string hk) {
  c.Children.Clear();
  var accent=ColorHex(s.Accent);
  var accentBrush=new SolidColorBrush(accent);
  double cx=280,cy=165;

  // Subtle cosmic starfield + orbital rings backdrop
  for(int i=0;i<16;i++) {
   double sx=(i*97+43)%520+20,sy=(i*67+29)%270+18;
   double pulse=0.25+0.45*Math.Abs(Math.Sin((t+i*0.13)*Math.PI*2));
   var star=new Ellipse{Width=i%3==0?3.2:2,Height=i%3==0?3.2:2,Fill=Brushes.White,Opacity=pulse};
   Canvas.SetLeft(star,sx);Canvas.SetTop(star,sy);c.Children.Add(star);
  }
  foreach(double r in new[]{64.0,108.0,152.0}) {
   var ring=new Ellipse{Width=r*2,Height=r*2,Stroke=accentBrush,StrokeThickness=1,Opacity=0.14,StrokeDashArray=new DoubleCollection{4,6}};
   Canvas.SetLeft(ring,cx-r);Canvas.SetTop(ring,cy-r);c.Children.Add(ring);
  }

  // Scene-specific animated interactive demonstration
  if(s.SceneKind==11) {
   // 3 Interface miniature cards
   string[] names=["Orbinexis","Kando Style","AutoHotPie"];
   string[] colors=["#AF9BFF","#FF8AD4","#40C1B3"];
   int activeIdx=(int)(t*3)%3;
   for(int i=0;i<3;i++) {
    double bx=54+i*158,by=68+(i==activeIdx?-8:0);
    var col=ColorHex(colors[i]);
    var mini=new Border {
     Width=142,Height=160,CornerRadius=new CornerRadius(12),
     Background=new SolidColorBrush(Color.FromArgb(0xCC,0x14,0x17,0x24)),
     BorderBrush=new SolidColorBrush(i==activeIdx?col:Color.FromArgb(0x44,0xFF,0xFF,0xFF)),
     BorderThickness=new Thickness(i==activeIdx?2:1),Padding=new Thickness(10)
    };
    var st=new StackPanel();
    st.Children.Add(new TextBlock{Text=names[i],FontSize=12.5,FontWeight=FontWeights.SemiBold,Foreground=new SolidColorBrush(col),Margin=new Thickness(0,0,0,8)});
    st.Children.Add(new Border{Height=12,CornerRadius=new CornerRadius(4),Background=new SolidColorBrush(Color.FromArgb(0x44,col.R,col.G,col.B)),Margin=new Thickness(0,0,0,6)});
    var mockRing=new Ellipse{Width=52,Height=52,Stroke=new SolidColorBrush(col),StrokeThickness=2,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,12,0,0)};
    st.Children.Add(mockRing);
    mini.Child=st;
    Canvas.SetLeft(mini,bx);Canvas.SetTop(mini,by);c.Children.Add(mini);
   }
   return;
  }

  // Radial ring + 6 orbiting items
  int count=6;
  int highlighted=(int)(t*count)%count;
  double hoverDist=s.SceneKind==8?(0.25+0.75*((t*2)%1.0)):s.SceneKind==7?0.9:0.65;
  double targetAngle=(highlighted*(360.0/count)-90)*Math.PI/180.0;
  double subCx=cx,subCy=cy;
  bool showSubmenu=s.SceneKind is 3 or 4 && t>0.45;
  if(showSubmenu) {
   subCx=cx+96*Math.Cos(0);subCy=cy-12;
  }

  // Selection line / wedge
  double curX=cx+Math.Cos(targetAngle)*(36+74*hoverDist);
  double curY=cy+Math.Sin(targetAngle)*(36+74*hoverDist);
  var ray=new Line{X1=cx,Y1=cy,X2=curX,Y2=curY,Stroke=accentBrush,StrokeThickness=2.5,Opacity=0.85};
  c.Children.Add(ray);

  // Tension progress arc for Scene 8 ("При наведении дальше")
  if(s.SceneKind==8) {
   double outerR=108;
   var guide=new Ellipse{Width=outerR*2,Height=outerR*2,Stroke=accentBrush,StrokeThickness=1.5,Opacity=0.4,StrokeDashArray=new DoubleCollection{5,4}};
   Canvas.SetLeft(guide,cx-outerR);Canvas.SetTop(guide,cy-outerR);c.Children.Add(guide);
   double prog=Math.Clamp((hoverDist-0.25)/0.75,0.05,1.0);
   double arcR=36,sweep=359*prog;
   double a0=targetAngle-sweep*Math.PI/360,a1=targetAngle+sweep*Math.PI/360;
   var fig=new PathFigure{StartPoint=new Point(cx+arcR*Math.Cos(a0),cy+arcR*Math.Sin(a0))};
   fig.Segments.Add(new ArcSegment(new Point(cx+arcR*Math.Cos(a1),cy+arcR*Math.Sin(a1)),new Size(arcR,arcR),0,sweep>180,SweepDirection.Clockwise,true));
   c.Children.Add(new System.Windows.Shapes.Path{Data=new PathGeometry{Figures={fig}},Stroke=accentBrush,StrokeThickness=4,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round});
  }

  // Center hub
  var hub=new Ellipse{Width=46,Height=46,Fill=new SolidColorBrush(Color.FromArgb(0xE0,0x15,0x18,0x25)),Stroke=accentBrush,StrokeThickness=2.4};
  Canvas.SetLeft(hub,cx-23);Canvas.SetTop(hub,cy-23);c.Children.Add(hub);
  var hubIcon=new TextBlock{Text=s.SceneKind==4?"←":"◎",FontSize=16,FontWeight=FontWeights.Bold,Foreground=Brushes.White};
  Canvas.SetLeft(hubIcon,cx-8);Canvas.SetTop(hubIcon,cy-11);c.Children.Add(hubIcon);

  // Orbit nodes
  string[] labels=["Браузер","Файлы","Заметки","Подменю","Медиа","Поиск"];
  for(int i=0;i<count;i++) {
   double ang=(i*(360.0/count)-90)*Math.PI/180.0;
   bool active=i==highlighted;
   double push=active&&s.SceneKind==8?10*hoverDist:0;
   double nx=cx+(88+push)*Math.Cos(ang),ny=cy+(88+push)*Math.Sin(ang);
   var pill=new Border {
    CornerRadius=new CornerRadius(9),Padding=new Thickness(9,4,9,4),
    Background=new SolidColorBrush(active?Color.FromArgb(0xE6,accent.R,accent.G,accent.B):Color.FromArgb(0xCC,0x18,0x1C,0x2B)),
    BorderBrush=new SolidColorBrush(active?Colors.White:Color.FromArgb(0x55,accent.R,accent.G,accent.B)),
    BorderThickness=new Thickness(active?1.5:1),
    Child=new TextBlock{Text=labels[i],FontSize=11.5,FontWeight=active?FontWeights.SemiBold:FontWeights.Normal,Foreground=active?new SolidColorBrush(ColorHex("#141224")):Brushes.White}
   };
   Canvas.SetLeft(pill,nx-34);Canvas.SetTop(pill,ny-13);c.Children.Add(pill);
  }

  // Animated submenu expansion at cursor for Scene 3/4
  if(showSubmenu) {
   var link=new Line{X1=cx,Y1=cy,X2=subCx,Y2=subCy,Stroke=Brushes.White,StrokeThickness=2,Opacity=0.6};
   c.Children.Add(link);
   var subHub=new Ellipse{Width=38,Height=38,Fill=new SolidColorBrush(Color.FromRgb(0x20,0x1A,0x36)),Stroke=Brushes.White,StrokeThickness=2};
   Canvas.SetLeft(subHub,subCx-19);Canvas.SetTop(subHub,subCy-19);c.Children.Add(subHub);
   for(int j=0;j<4;j++) {
    double a=(j*90-45)*Math.PI/180.0;
    var node=new Ellipse{Width=20,Height=20,Fill=accentBrush,Stroke=Brushes.White,StrokeThickness=1.2};
    Canvas.SetLeft(node,subCx+52*Math.Cos(a)-10);Canvas.SetTop(node,subCy+52*Math.Sin(a)-10);c.Children.Add(node);
   }
  }

  // Animated hotkey badge for Scene 1 & 9
  if(s.SceneKind is 1 or 9) {
   var keyBadge=new Border {
    CornerRadius=new CornerRadius(8),Padding=new Thickness(12,5,12,5),
    Background=new SolidColorBrush(Color.FromArgb(0xDD,0x15,0x18,0x27)),
    BorderBrush=accentBrush,BorderThickness=new Thickness(1.4),
    Child=new TextBlock{Text=s.SceneKind==1?hk:(t<0.33?"Одноразово":t<0.66?"Переключение":"Зажатие (удерживайте)"),FontSize=12.5,FontWeight=FontWeights.SemiBold,Foreground=Brushes.White}
   };
   Canvas.SetLeft(keyBadge,18);Canvas.SetTop(keyBadge,18);c.Children.Add(keyBadge);
  }

  // Animated cursor pointer
  var cursor=new Polygon {
   Points=new PointCollection{new(0,0),new(0,16),new(4.5,12.5),new(8.5,19),new(11,17.5),new(7,11),new(12.5,11)},
   Fill=Brushes.White,Stroke=new SolidColorBrush(ColorHex("#10121C")),StrokeThickness=1.2
  };
  Canvas.SetLeft(cursor,curX);Canvas.SetTop(cursor,curY);c.Children.Add(cursor);
 }

 static Color ColorHex(string hex)=>(Color)ColorConverter.ConvertFromString(hex);
}
