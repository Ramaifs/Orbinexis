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
/// Interactive 3D card-fan tutorial overlay rendered cleanly inside StudioModalHost:
/// responsive non-clipping layout, 5 chapters, 10 distinct retained 60 FPS animated vector scenes,
/// zero Unicode emoji icons, keyboard navigation, and smooth deck transitions.
/// </summary>
public static class StudioTutorialOverlay {
 sealed record SlideSpec(
  int ChapterIndex,string Badge,string Title,string Caption,
  string BgTop,string BgBottom,string Accent,int SceneKind);

 interface ITutorialScene {
  UIElement Root {get;}
  void Update(double t);
 }

 static readonly string[] ChapterNames=[
  "Первые шаги",
  "Подменю и возврат",
  "Режимы управления",
  "Профили и контекст",
  "Интерфейсы и старт"
 ];

 public static void Show(StudioWindow owner,string primaryHotkeyDisplay="Ctrl + Space",Action onOpenOnboarding=null) {
  if(owner?.ModalHost==null)return;
  string hk=string.IsNullOrWhiteSpace(primaryHotkeyDisplay)?"Ctrl + Space":primaryHotkeyDisplay;
  var slides=BuildSlides(hk);
  int current=0;
  Action<bool?> closeSelf=null;
  Action<int,int> selectSlide=null;

  var root=new Grid{MinWidth=620,MinHeight=420};
  root.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(226)});
  root.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});

  // --- Left Chapter Rail ---
  var leftDock=new DockPanel{Margin=new Thickness(16,16,14,16)};
  var leftBg=new Border {
   Child=leftDock,BorderThickness=new Thickness(0,0,1,0),
   CornerRadius=new CornerRadius(15,0,0,15)
  };
  leftBg.SetResourceReference(Border.BackgroundProperty,"OrbitNavigation");
  leftBg.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  Grid.SetColumn(leftBg,0);
  root.Children.Add(leftBg);

  // Bottom: "Показывать снова" toggle
  var toggleWrap=new StackPanel{Margin=new Thickness(4,12,4,0)};
  var railSep=new Border{Height=1,Margin=new Thickness(0,0,0,12)};
  railSep.SetResourceReference(Border.BackgroundProperty,"OrbitStroke");
  toggleWrap.Children.Add(railSep);
  var showAgainToggle=new CheckBox {
   Content="Показывать снова",
   IsChecked=StudioPreferences.Current.ShowTutorialOnStartup
  };
  StudioTheme.UseSwitch(showAgainToggle);
  AutomationProperties.SetName(showAgainToggle,"Показывать туториал при запуске");
  showAgainToggle.Checked+=(_,_)=>StudioPreferences.Current.UpdateTutorialOnStartup(true);
  showAgainToggle.Unchecked+=(_,_)=>StudioPreferences.Current.UpdateTutorialOnStartup(false);
  toggleWrap.Children.Add(showAgainToggle);
  DockPanel.SetDock(toggleWrap,Dock.Bottom);
  leftDock.Children.Add(toggleWrap);

  // Top: Crisp vector brand emblem + title
  var leftHeader=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(4,0,4,18)};
  var emblemBox=new Border {
   Width=32,Height=32,CornerRadius=new CornerRadius(9),
   Margin=new Thickness(0,0,10,0),VerticalAlignment=VerticalAlignment.Center,
   Child=KandoShellView.VectorGlyph("M19 5 A10 10 0 1 0 21.5 14 M15.5 12 A3.5 3.5 0 1 1 8.5 12 A3.5 3.5 0 1 1 15.5 12 M15 9 L21 3",18,"OrbitAccent")
  };
  emblemBox.SetResourceReference(Border.BackgroundProperty,"OrbitSelection");
  var titleCol=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
  var leftTitle=new TextBlock{Text="Обучение",FontSize=15,FontWeight=FontWeights.SemiBold};
  leftTitle.SetResourceReference(TextBlock.ForegroundProperty,"OrbitText");
  var leftSub=new TextBlock{Text="Orbinexis Studio",FontSize=11.5};
  leftSub.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  titleCol.Children.Add(leftTitle);titleCol.Children.Add(leftSub);
  leftHeader.Children.Add(emblemBox);leftHeader.Children.Add(titleCol);
  DockPanel.SetDock(leftHeader,Dock.Top);
  leftDock.Children.Add(leftHeader);

  // Chapter buttons
  var chapterButtons=new List<(Button Btn,Border Badge,TextBlock Num,TextBlock Label)>();
  var chapterPanel=new StackPanel();
  for(int c=0;c<ChapterNames.Length;c++) {
   int chIdx=c;
   int slideCount=slides.Count(s=>s.ChapterIndex==chIdx);
   var row=new DockPanel{VerticalAlignment=VerticalAlignment.Center};
   var numText=new TextBlock{Text=(c+1).ToString(),FontSize=11.5,FontWeight=FontWeights.Bold,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
   var numBadge=new Border{Width=22,Height=22,CornerRadius=new CornerRadius(11),Margin=new Thickness(0,0,10,0),Child=numText,VerticalAlignment=VerticalAlignment.Center};
   DockPanel.SetDock(numBadge,Dock.Left);
   row.Children.Add(numBadge);
   var lblStack=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
   var lbl=new TextBlock{Text=ChapterNames[c],FontSize=12.5,FontWeight=FontWeights.Medium,TextTrimming=TextTrimming.CharacterEllipsis};
   var sub=new TextBlock{Text=slideCount==1?"1 слайд":slideCount<5?$"{slideCount} слайда":$"{slideCount} слайдов",FontSize=10.5};
   sub.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
   lblStack.Children.Add(lbl);lblStack.Children.Add(sub);
   row.Children.Add(lblStack);

   var btn=new Button {
    Content=row,HorizontalContentAlignment=HorizontalAlignment.Stretch,
    Padding=new Thickness(10,8,10,8),Margin=new Thickness(0,0,0,6),
    BorderThickness=new Thickness(1),Cursor=Cursors.Hand
   };
   AutomationProperties.SetName(btn,$"Глава {c+1}: {ChapterNames[c]}");
   btn.Click+=(_,_)=>{
    int first=Array.FindIndex(slides,s=>s.ChapterIndex==chIdx);
    if(first>=0)selectSlide?.Invoke(first,first>=current?1:-1);
   };
   chapterButtons.Add((btn,numBadge,numText,lbl));
   chapterPanel.Children.Add(btn);
  }
  leftDock.Children.Add(new ScrollViewer{Content=chapterPanel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});

  // --- Right Stage (Top bar + Responsive 3D Fan Deck + Pagination Footer) ---
  var rightGrid=new Grid{Margin=new Thickness(16,12,16,14)};
  rightGrid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
  rightGrid.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});
  rightGrid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
  Grid.SetColumn(rightGrid,1);
  root.Children.Add(rightGrid);

  // Top bar: slide progress + keyboard hint + close button
  var topBar=new DockPanel{Margin=new Thickness(6,0,2,8)};
  var closeBtn=new Button {
   Content=KandoShellView.VectorGlyph("M6 6 L18 18 M18 6 L6 18",14),
   Width=30,Height=30,Padding=new Thickness(0),ToolTip="Закрыть · Esc"
  };
  closeBtn.SetResourceReference(FrameworkElement.StyleProperty,"OrbitGhostButton");
  AutomationProperties.SetName(closeBtn,"Закрыть туториал");
  closeBtn.Click+=(_,_)=>closeSelf?.Invoke(false);
  DockPanel.SetDock(closeBtn,Dock.Right);topBar.Children.Add(closeBtn);

  var keyHint=new TextBlock{Text="Листайте стрелками",FontSize=11.5,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,12,0)};
  keyHint.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  DockPanel.SetDock(keyHint,Dock.Right);topBar.Children.Add(keyHint);

  var stepCounter=new TextBlock{FontSize=12.5,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center};
  stepCounter.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  topBar.Children.Add(stepCounter);
  Grid.SetRow(topBar,0);rightGrid.Children.Add(topBar);

  // Responsive Viewbox holding the 700x468 3D Fanned Card Deck (zero clipping at any window size!)
  var deckStage=new Grid{Width=700,Height=466,ClipToBounds=false};
  var deckViewbox=new Viewbox{Child=deckStage,Stretch=Stretch.Uniform,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
  Grid.SetRow(deckViewbox,1);rightGrid.Children.Add(deckViewbox);

  // Helper to build a tactile 3D neighbor card with subtle title peek
  (Border Card,TextBlock PeekTitle,Border TopStrip) MakeFanCard(double angle,double tx,double ty,double scale,double opacity) {
   var peek=new TextBlock {
    FontSize=11.5,FontWeight=FontWeights.SemiBold,Foreground=new SolidColorBrush(Color.FromArgb(0xB8,0xE8,0xEC,0xFA)),
    Margin=new Thickness(18,14,18,0),TextTrimming=TextTrimming.CharacterEllipsis
   };
   var topStrip=new Border{Height=3,VerticalAlignment=VerticalAlignment.Top,CornerRadius=new CornerRadius(18,18,0,0),Opacity=0.65};
   var inner=new Grid();
   inner.Children.Add(topStrip);
   inner.Children.Add(peek);
   var b=new Border {
    Width=556,Height=434,CornerRadius=new CornerRadius(18),
    BorderBrush=new SolidColorBrush(Color.FromArgb(0x44,0xFF,0xFF,0xFF)),BorderThickness=new Thickness(1),
    Opacity=opacity,RenderTransformOrigin=new Point(0.5,0.58),Cursor=Cursors.Hand,
    Child=inner,
    Effect=new DropShadowEffect{BlurRadius=22,ShadowDepth=6,Opacity=0.38,Color=Colors.Black}
   };
   var tg=new TransformGroup();
   tg.Children.Add(new ScaleTransform(scale,scale));
   tg.Children.Add(new RotateTransform(angle));
   tg.Children.Add(new TranslateTransform(tx,ty));
   b.RenderTransform=tg;
   return (b,peek,topStrip);
  }

  var backL2=MakeFanCard(-7.2,-60,10,0.86,0.42);
  var backL1=MakeFanCard(-3.6,-32,5,0.93,0.72);
  var backR2=MakeFanCard(7.2,60,10,0.86,0.42);
  var backR1=MakeFanCard(3.6,32,5,0.93,0.72);
  backL1.Card.MouseLeftButtonUp+=(_,_)=>{if(current>0)selectSlide?.Invoke(current-1,-1);};
  backL2.Card.MouseLeftButtonUp+=(_,_)=>{if(current>1)selectSlide?.Invoke(current-2,-1);};
  backR1.Card.MouseLeftButtonUp+=(_,_)=>{if(current<slides.Length-1)selectSlide?.Invoke(current+1,1);};
  backR2.Card.MouseLeftButtonUp+=(_,_)=>{if(current<slides.Length-2)selectSlide?.Invoke(current+2,1);};
  deckStage.Children.Add(backL2.Card);
  deckStage.Children.Add(backR2.Card);
  deckStage.Children.Add(backL1.Card);
  deckStage.Children.Add(backR1.Card);

  // Active Front Card: 2 non-overlapping rows (276px Stage + 168px Explanation)
  var cardScale=new ScaleTransform(1,1);
  var cardSlide=new TranslateTransform(0,0);
  var cardTx=new TransformGroup();
  cardTx.Children.Add(cardScale);cardTx.Children.Add(cardSlide);
  var activeCard=new Border {
   Width=566,Height=444,CornerRadius=new CornerRadius(18),
   BorderThickness=new Thickness(1.2),ClipToBounds=true,
   RenderTransformOrigin=new Point(0.5,0.5),RenderTransform=cardTx,
   Effect=new DropShadowEffect{BlurRadius=32,ShadowDepth=10,Opacity=0.52,Color=Colors.Black}
  };
  var cardLayout=new Grid();
  cardLayout.RowDefinitions.Add(new RowDefinition{Height=new GridLength(274)});
  cardLayout.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});
  activeCard.Child=cardLayout;
  deckStage.Children.Add(activeCard);

  // Upper Scene Host
  var sceneHost=new Border{ClipToBounds=true,Background=Brushes.Transparent};
  Grid.SetRow(sceneHost,0);
  cardLayout.Children.Add(sceneHost);

  // Lower Explanation Panel (cleanly separated from visual stage)
  var captionPanel=new Border {
   Padding=new Thickness(24,14,24,16),
   BorderThickness=new Thickness(0,1,0,0),
   BorderBrush=new SolidColorBrush(Color.FromArgb(0x28,0xFF,0xFF,0xFF)),
   Background=new SolidColorBrush(Color.FromArgb(0xE6,0x0C,0x0F,0x1A))
  };
  var captionStack=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
  var badgePill=new Border{CornerRadius=new CornerRadius(6),Padding=new Thickness(8,2.5,8,2.5),HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,0,0,6)};
  var badgeTxt=new TextBlock{FontSize=11,FontWeight=FontWeights.SemiBold,Foreground=Brushes.White};
  badgePill.Child=badgeTxt;
  var slideTitle=new TextBlock{FontSize=18,FontWeight=FontWeights.SemiBold,Foreground=Brushes.White,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,4)};
  var slideBody=new TextBlock{FontSize=12.8,Foreground=new SolidColorBrush(Color.FromRgb(0xD4,0xDA,0xEC)),TextWrapping=TextWrapping.Wrap,LineHeight=18.8};
  var extraActionWrap=new WrapPanel{Margin=new Thickness(0,8,0,0),Visibility=Visibility.Collapsed};
  if(onOpenOnboarding!=null) {
   var wizBtn=new Button{Content="Открыть мастер настройки…",Padding=new Thickness(12,5,12,5),FontSize=12};
   wizBtn.SetResourceReference(FrameworkElement.StyleProperty,"OrbitPrimaryButton");
   wizBtn.Click+=(_,_)=>{closeSelf?.Invoke(true);onOpenOnboarding();};
   extraActionWrap.Children.Add(wizBtn);
  }
  captionStack.Children.Add(badgePill);
  captionStack.Children.Add(slideTitle);
  captionStack.Children.Add(slideBody);
  captionStack.Children.Add(extraActionWrap);
  captionPanel.Child=captionStack;
  Grid.SetRow(captionPanel,1);
  cardLayout.Children.Add(captionPanel);

  // Footer: Prev | Interactive Pill Dots | Next
  var footerDock=new DockPanel{Margin=new Thickness(6,10,6,0)};
  Grid.SetRow(footerDock,2);rightGrid.Children.Add(footerDock);

  var prevBtn=new Button{Content=KandoShellView.LabelWithIcon("M15 5 L8 12 L15 19","Назад"),Padding=new Thickness(14,7,14,7),MinWidth=92};
  AutomationProperties.SetName(prevBtn,"Предыдущий слайд");
  DockPanel.SetDock(prevBtn,Dock.Left);footerDock.Children.Add(prevBtn);

  var nextBtn=new Button{Content="Далее",Padding=new Thickness(16,7,16,7),MinWidth=112};
  nextBtn.SetResourceReference(FrameworkElement.StyleProperty,"OrbitPrimaryButton");
  AutomationProperties.SetName(nextBtn,"Следующий слайд");
  DockPanel.SetDock(nextBtn,Dock.Right);footerDock.Children.Add(nextBtn);

  var dotsPanel=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
  var dotPills=new List<Border>();
  for(int i=0;i<slides.Length;i++) {
   int sIdx=i;
   var pill=new Border{Width=8,Height=8,CornerRadius=new CornerRadius(4),Margin=new Thickness(3.5,0,3.5,0),Cursor=Cursors.Hand,ToolTip=slides[i].Title};
   pill.MouseLeftButtonUp+=(_,_)=>selectSlide?.Invoke(sIdx,sIdx>=current?1:-1);
   dotPills.Add(pill);
   dotsPanel.Children.Add(pill);
  }
  footerDock.Children.Add(dotsPanel);

  // Smooth 60 FPS animation loop updating ONLY retained scene transforms (zero flickering / GC thrash)
  ITutorialScene activeScene=null;
  long startTicks=Environment.TickCount64;
  var animTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(16)};
  animTimer.Tick+=(_,_)=>{
   if(activeScene==null)return;
   double elapsed=(Environment.TickCount64-startTicks)/1000.0;
   double t=(elapsed/4.4)%1.0;
   activeScene.Update(t);
  };
  root.Loaded+=(_,_)=>{
   if(SystemParameters.ClientAreaAnimation)animTimer.Start();
   else activeScene?.Update(0.55);
  };
  root.Unloaded+=(_,_)=>animTimer.Stop();

  void UpdateNeighborCard((Border Card,TextBlock PeekTitle,Border TopStrip) slot,int targetIdx) {
   if(targetIdx<0||targetIdx>=slides.Length) {
    slot.Card.Visibility=Visibility.Hidden;
    return;
   }
   var ns=slides[targetIdx];
   var ac=ColorHex(ns.Accent);
   slot.Card.Visibility=Visibility.Visible;
   slot.Card.Background=new LinearGradientBrush(ColorHex(ns.BgTop),ColorHex(ns.BgBottom),new Point(0,0),new Point(1,1));
   slot.TopStrip.Background=new SolidColorBrush(ac);
   slot.PeekTitle.Text=$"{targetIdx+1}. {ns.Title}";
  }

  void SelectSlide(int index,int dir) {
   current=Math.Clamp(index,0,slides.Length-1);
   var s=slides[current];
   var ac=ColorHex(s.Accent);

   stepCounter.Text=$"Глава {s.ChapterIndex+1} · {ChapterNames[s.ChapterIndex]}   ({current+1} из {slides.Length})";
   activeCard.Background=new LinearGradientBrush(ColorHex(s.BgTop),ColorHex(s.BgBottom),new Point(0.15,0),new Point(0.85,1));
   activeCard.BorderBrush=new SolidColorBrush(Color.FromArgb(0x78,ac.R,ac.G,ac.B));
   badgePill.Background=new SolidColorBrush(Color.FromArgb(0x45,ac.R,ac.G,ac.B));
   badgeTxt.Text=s.Badge;
   slideTitle.Text=s.Title;
   slideBody.Text=s.Caption;
   extraActionWrap.Visibility=current==slides.Length-1&&onOpenOnboarding!=null?Visibility.Visible:Visibility.Collapsed;

   UpdateNeighborCard(backL1,current-1);
   UpdateNeighborCard(backL2,current-2);
   UpdateNeighborCard(backR1,current+1);
   UpdateNeighborCard(backR2,current+2);

   for(int c=0;c<chapterButtons.Count;c++) {
    bool isCh=c==s.ChapterIndex;
    var (btn,badge,num,lbl)=chapterButtons[c];
    btn.SetResourceReference(Control.BackgroundProperty,isCh?"OrbitSelection":"OrbitNavigation");
    btn.SetResourceReference(Control.BorderBrushProperty,isCh?"OrbitAccent":"OrbitNavigation");
    badge.SetResourceReference(Border.BackgroundProperty,isCh?"OrbitAccent":"OrbitSurface");
    num.SetResourceReference(TextBlock.ForegroundProperty,isCh?"OrbitAccentText":"OrbitMuted");
    lbl.SetResourceReference(TextBlock.ForegroundProperty,isCh?"OrbitText":"OrbitMuted");
   }
   for(int i=0;i<dotPills.Count;i++) {
    bool isCur=i==current;
    dotPills[i].Width=isCur?24:8;
    dotPills[i].Background=isCur?new SolidColorBrush(ac):new SolidColorBrush(Color.FromArgb(0x45,0xD0,0xD6,0xEA));
   }
   prevBtn.IsEnabled=current>0;
   nextBtn.Content=current==slides.Length-1?"Начать работу":"Далее";

   // Build retained scene once per slide
   activeScene=CreateScene(s,hk);
   sceneHost.Child=activeScene.Root;
   startTicks=Environment.TickCount64;
   activeScene.Update(SystemParameters.ClientAreaAnimation?0.0:0.55);

   if(SystemParameters.ClientAreaAnimation&&dir!=0) {
    var ease=new CubicEase{EasingMode=EasingMode.EaseOut};
    var dur=TimeSpan.FromMilliseconds(210);
    cardSlide.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(dir*28,0,dur){EasingFunction=ease});
    cardScale.BeginAnimation(ScaleTransform.ScaleXProperty,new DoubleAnimation(0.955,1,dur){EasingFunction=ease});
    cardScale.BeginAnimation(ScaleTransform.ScaleYProperty,new DoubleAnimation(0.955,1,dur){EasingFunction=ease});
    activeCard.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(0.6,1,TimeSpan.FromMilliseconds(180)){EasingFunction=ease});
   }
  }

  prevBtn.Click+=(_,_)=>{if(current>0)SelectSlide(current-1,-1);};
  nextBtn.Click+=(_,_)=>{
   if(current<slides.Length-1)SelectSlide(current+1,1);
   else closeSelf?.Invoke(true);
  };
  root.PreviewKeyDown+=(_,e)=>{
   if(e.Key==Key.Right&&current<slides.Length-1){SelectSlide(current+1,1);e.Handled=true;}
   else if(e.Key==Key.Left&&current>0){SelectSlide(current-1,-1);e.Handled=true;}
  };

  selectSlide=SelectSlide;
  SelectSlide(0,0);
  owner.ModalHost.ShowElement("Обучение Orbinexis",root,960,610,closeOnBackdropClick:true,showHeader:false,bindClose:cb=>closeSelf=cb);
 }

 static SlideSpec[] BuildSlides(string hk)=>[
  new(0,"Глава 1 · Знакомство","Быстрые радиальные меню у курсора",
   "Orbinexis открывает круговое меню в любой программе прямо под указателем мыши.\nВсе часто используемые команды, сайты и подменю находятся в одном движении руки.","#1D1736","#0F1222","#AF9BFF",0),
  new(0,"Глава 1 · Вызов меню",$"Нажмите {hk}, чтобы открыть круг",
   $"Используйте сочетание {hk} в любом окне - меню мгновенно появится у курсора.\nЗакрыть его без действия можно клавишей Esc, кликом в центр или правой кнопкой мыши.","#15233A","#0E1220","#78B6FF",1),
  new(0,"Глава 1 · Удобный выбор","Нажимайте в любом месте сектора",
   "Целиться в саму карточку не обязательно.\nВесь угловой сектор от центра до края экрана принадлежит выбранной команде.","#142A33","#0E141E","#74DEBF",2),
  new(1,"Глава 2 · Вложенность","Подменю раскрывается прямо под курсором",
   "Следующий уровень меню появляется в текущей точке указателя.\nНе нужно возвращаться к центру экрана или ждать окончания анимации - работает мышечная память.","#271A3C","#101222","#C4A5FF",3),
  new(1,"Глава 2 · Возврат назад","Центр кольца или правая кнопка мыши",
   "Чтобы вернуться на уровень выше, нажмите на центральную кнопку «←» или кликните ПКМ.\nВ корневом меню это мгновенно закроет радиальный круг.","#1B263B","#0E1320","#8DCAFF",4),
  new(2,"Глава 3 · Выбор опций","По клику, по наведению или с натяжением к краю",
   "Выберите привычный темп: классический клик, мгновенный выбор при наведении или плавное раскрытие «При наведении дальше» с дугой заполнения у внешнего края.","#152D3A","#0E1420","#52D1DC",5),
  new(2,"Глава 3 · Режим клавиши","Одноразовое нажатие, переключение или зажатие",
   "Настройте поведение клавиши вызова для каждого меню и профиля:\nодноразовое открытие, переключение (вкл/выкл) или удержание до отпускания клавиши.","#2B241A","#13121C","#F2C879",6),
  new(3,"Глава 4 · Профили по окнам","Автоматическое переключение под каждое приложение",
   "Задайте отдельные наборы меню для браузера, редактора и игр.\nДля любого профиля можно также назначить прямую клавишу вызова поверх любых окон.","#162D2A","#0F151C","#73E0BE",7),
  new(4,"Глава 5 · Три интерфейса","Orbinexis Studio, Kando Style и AutoHotPie Classic",
   "Все три интерфейса работают с одним и тем же проектом studio.json и не перебрасывают друг в друга.\nВ каждом режиме доступны свои вкладки «Модули · Переводчик» и «Настройки».","#241A3B","#0F1221","#B99BFF",8),
  new(4,"Глава 5 · Переводчик и старт","Мгновенный перевод текста, картинок и игр",
   "Переводите выделенный текст и области экрана горячими клавишами, импортируйте меню Kando в один клик и запускайте лёгкий нативный Runtime.","#162839","#0E121E","#78B6FF",9)
 ];

 static ITutorialScene CreateScene(SlideSpec s,string hk)=>s.SceneKind switch {
  0=>new OrbitIntroScene(ColorHex(s.Accent)),
  1=>new HotkeyBloomScene(ColorHex(s.Accent),hk),
  2=>new WideWedgeScene(ColorHex(s.Accent)),
  3=>new SubmenuAtCursorScene(ColorHex(s.Accent)),
  4=>new BackNavigationScene(ColorHex(s.Accent)),
  5=>new SelectionModesScene(ColorHex(s.Accent)),
  6=>new KeyTriggerModesScene(ColorHex(s.Accent)),
  7=>new AppProfilesScene(ColorHex(s.Accent)),
  8=>new ThreeInterfacesScene(ColorHex(s.Accent)),
  _=>new TranslatorReadyScene(ColorHex(s.Accent))
 };

 // --- Shared Scene Building Helpers ---
 static Canvas CreateBackdropCanvas(Color accent) {
  var c=new Canvas{Width=566,Height=274,ClipToBounds=true};
  // Soft radial ambient glow centered in stage
  var glow=new Ellipse {
   Width=360,Height=260,IsHitTestVisible=false,
   Fill=new RadialGradientBrush(Color.FromArgb(0x36,accent.R,accent.G,accent.B),Color.FromArgb(0x00,accent.R,accent.G,accent.B))
  };
  Canvas.SetLeft(glow,103);Canvas.SetTop(glow,7);c.Children.Add(glow);
  // Subtle crisp star dots
  for(int i=0;i<14;i++) {
   double sx=(i*89+31)%536+15,sy=(i*53+23)%244+14;
   double sz=i%3==0?2.6:1.7;
   var dot=new Ellipse{Width=sz,Height=sz,Fill=Brushes.White,Opacity=0.22+(i%4)*0.08,IsHitTestVisible=false};
   Canvas.SetLeft(dot,sx);Canvas.SetTop(dot,sy);c.Children.Add(dot);
  }
  return c;
 }

 static Border CenteredPill(string text,double width,double height,Color accent,out TextBlock label) {
  label=new TextBlock {
   Text=text,FontSize=11.5,FontWeight=FontWeights.Medium,Foreground=Brushes.White,
   HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center
  };
  return new Border {
   Width=width,Height=height,CornerRadius=new CornerRadius(9),
   Background=new SolidColorBrush(Color.FromArgb(0xD8,0x16,0x1A,0x2A)),
   BorderBrush=new SolidColorBrush(Color.FromArgb(0x55,accent.R,accent.G,accent.B)),
   BorderThickness=new Thickness(1),Child=label
  };
 }

 static Polygon MakeCursor() {
  var p=new Polygon {
   Points=new PointCollection{new(0,0),new(0,16),new(4.2,12.5),new(8.2,19),new(10.8,17.6),new(6.8,11.2),new(12.2,11.2)},
   Fill=Brushes.White,Stroke=new SolidColorBrush(Color.FromRgb(0x10,0x12,0x1C)),StrokeThickness=1.2,
   IsHitTestVisible=false
  };
  return p;
 }

 static double EaseInOut(double x)=>x<0.5?2*x*x:1-Math.Pow(-2*x+2,2)/2;
 static double Lerp(double a,double b,double t)=>a+(b-a)*t;
 static Color ColorHex(string hex)=>(Color)ColorConverter.ConvertFromString(hex);

 // --- Scene 0: Smooth Orbital Radial Menu Intro ---
 sealed class OrbitIntroScene : ITutorialScene {
  readonly Canvas canvas;
  readonly Color accent;
  readonly double cx=283,cy=137,dist=92;
  readonly (Border Card,TextBlock Txt,Point Pos)[] nodes=new (Border,TextBlock,Point)[6];
  readonly Line ray;
  readonly TranslateTransform curTx=new();
  public UIElement Root=>canvas;

  public OrbitIntroScene(Color accent) {
   this.accent=accent;
   canvas=CreateBackdropCanvas(accent);
   var guide=new Ellipse{Width=dist*2,Height=dist*2,Stroke=new SolidColorBrush(accent),StrokeThickness=1,Opacity=0.22,StrokeDashArray=new DoubleCollection{4,5}};
   Canvas.SetLeft(guide,cx-dist);Canvas.SetTop(guide,cy-dist);canvas.Children.Add(guide);

   ray=new Line{X1=cx,Y1=cy,Stroke=new SolidColorBrush(accent),StrokeThickness=2.4,Opacity=0.85};
   canvas.Children.Add(ray);

   var hub=new Border {
    Width=44,Height=44,CornerRadius=new CornerRadius(22),
    Background=new SolidColorBrush(Color.FromArgb(0xEE,0x14,0x18,0x28)),
    BorderBrush=new SolidColorBrush(accent),BorderThickness=new Thickness(2),
    Child=KandoShellView.VectorGlyph("M12 4 A8 8 0 1 0 20 12 M12 12 m-2.5 0 a2.5 2.5 0 1 0 5 0 a2.5 2.5 0 1 0 -5 0",18,"OrbitText")
   };
   Canvas.SetLeft(hub,cx-22);Canvas.SetTop(hub,cy-22);canvas.Children.Add(hub);

   string[] labels=["Браузер","Файлы","Заметки","Подменю","Медиа","Поиск"];
   for(int i=0;i<6;i++) {
    double a=(i*60-90)*Math.PI/180.0;
    double nx=cx+dist*Math.Cos(a),ny=cy+dist*Math.Sin(a);
    var card=CenteredPill(labels[i],82,28,accent,out var txt);
    Canvas.SetLeft(card,nx-41);Canvas.SetTop(card,ny-14);
    canvas.Children.Add(card);
    nodes[i]=(card,txt,new Point(nx,ny));
   }
   var cur=MakeCursor();cur.RenderTransform=curTx;canvas.Children.Add(cur);
  }

  public void Update(double t) {
   double seg=t*6.0;
   int from=(int)seg%6,to=(from+1)%6;
   double local=EaseInOut(Math.Clamp((seg-Math.Floor(seg))*1.45,0,1));
   double a0=(from*60-90)*Math.PI/180.0,a1=(to*60-90)*Math.PI/180.0;
   if(a1<a0)a1+=Math.PI*2;
   double ang=Lerp(a0,a1,local);
   double px=cx+76*Math.Cos(ang),py=cy+76*Math.Sin(ang);
   curTx.X=px;curTx.Y=py;
   ray.X2=px;ray.Y2=py;
   int active=local<0.5?from:to;
   for(int i=0;i<6;i++) {
    bool hit=i==active;
    nodes[i].Card.Background=new SolidColorBrush(hit?Color.FromArgb(0xEC,accent.R,accent.G,accent.B):Color.FromArgb(0xD8,0x16,0x1A,0x2A));
    nodes[i].Card.BorderBrush=new SolidColorBrush(hit?Colors.White:Color.FromArgb(0x55,accent.R,accent.G,accent.B));
    nodes[i].Txt.Foreground=hit?new SolidColorBrush(Color.FromRgb(0x12,0x12,0x22)):Brushes.White;
    nodes[i].Txt.FontWeight=hit?FontWeights.SemiBold:FontWeights.Medium;
   }
  }
 }

 // --- Scene 1: Hotkey Press -> Menu Bloom -> Esc Close ---
 sealed class HotkeyBloomScene : ITutorialScene {
  readonly Canvas canvas;
  readonly ScaleTransform wheelScale=new(1,1);
  readonly Canvas wheelLayer=new Canvas{Width=566,Height=274};
  readonly Border mainKeyCap,escKeyCap;
  readonly TranslateTransform mainKeyTx=new(),escKeyTx=new();
  readonly Color accent;
  public UIElement Root=>canvas;

  public HotkeyBloomScene(Color accent,string hk) {
   this.accent=accent;
   canvas=CreateBackdropCanvas(accent);

   // Tactile keycap bar on the left
   mainKeyCap=MakeKeycap(hk,accent,mainKeyTx);
   Canvas.SetLeft(mainKeyCap,28);Canvas.SetTop(mainKeyCap,92);canvas.Children.Add(mainKeyCap);

   escKeyCap=MakeKeycap("Esc",Color.FromRgb(0x94,0xA3,0xB8),escKeyTx);
   Canvas.SetLeft(escKeyCap,28);Canvas.SetTop(escKeyCap,148);canvas.Children.Add(escKeyCap);

   double cx=365,cy=137,dist=80;
   wheelLayer.RenderTransformOrigin=new Point(cx/566.0,cy/274.0);
   wheelLayer.RenderTransform=wheelScale;
   var ring=new Ellipse{Width=dist*2,Height=dist*2,Stroke=new SolidColorBrush(accent),StrokeThickness=1.2,Opacity=0.35};
   Canvas.SetLeft(ring,cx-dist);Canvas.SetTop(ring,cy-dist);wheelLayer.Children.Add(ring);
   var hub=new Ellipse{Width=38,Height=38,Fill=new SolidColorBrush(Color.FromRgb(0x15,0x19,0x2A)),Stroke=new SolidColorBrush(accent),StrokeThickness=2};
   Canvas.SetLeft(hub,cx-19);Canvas.SetTop(hub,cy-19);wheelLayer.Children.Add(hub);
   string[] labels=["Поиск","Браузер","Папки","Заметки","Терминал","Окна"];
   for(int i=0;i<6;i++) {
    double a=(i*60-90)*Math.PI/180.0;
    var p=CenteredPill(labels[i],76,26,accent,out _);
    Canvas.SetLeft(p,cx+dist*Math.Cos(a)-38);Canvas.SetTop(p,cy+dist*Math.Sin(a)-13);
    wheelLayer.Children.Add(p);
   }
   canvas.Children.Add(wheelLayer);
   var cur=MakeCursor();Canvas.SetLeft(cur,cx+4);Canvas.SetTop(cur,cy+4);canvas.Children.Add(cur);
  }

  static Border MakeKeycap(string label,Color borderCol,TranslateTransform tx) {
   return new Border {
    MinWidth=118,Padding=new Thickness(14,8,14,8),CornerRadius=new CornerRadius(10),
    Background=new SolidColorBrush(Color.FromArgb(0xEC,0x18,0x1D,0x2E)),
    BorderBrush=new SolidColorBrush(borderCol),BorderThickness=new Thickness(1.5),
    RenderTransform=tx,
    Effect=new DropShadowEffect{BlurRadius=10,ShadowDepth=3,Opacity=0.35,Color=Colors.Black},
    Child=new TextBlock{Text=label,FontSize=12.5,FontWeight=FontWeights.SemiBold,Foreground=Brushes.White,HorizontalAlignment=HorizontalAlignment.Center}
   };
  }

  public void Update(double t) {
   // 0..0.18 press hotkey & bloom, 0.18..0.72 open, 0.72..0.88 press Esc & close, 0.88..1.0 rest
   double mainPress=t<0.16?Math.Sin(t/0.16*Math.PI):0;
   double escPress=t is >=0.70 and <0.86?Math.Sin((t-0.70)/0.16*Math.PI):0;
   mainKeyTx.Y=mainPress*4;
   mainKeyCap.Background=new SolidColorBrush(mainPress>0.3?Color.FromArgb(0x66,accent.R,accent.G,accent.B):Color.FromArgb(0xEC,0x18,0x1D,0x2E));
   escKeyTx.Y=escPress*4;
   escKeyCap.BorderBrush=new SolidColorBrush(escPress>0.3?Color.FromRgb(0xF8,0x71,0x71):Color.FromRgb(0x64,0x74,0x8B));

   double openAmt=t<0.12?0:t<0.24?EaseInOut((t-0.12)/0.12):t<0.74?1:t<0.86?1-EaseInOut((t-0.74)/0.12):0;
   wheelLayer.Opacity=openAmt;
   wheelScale.ScaleX=wheelScale.ScaleY=0.58+0.42*openAmt;
  }
 }

 // --- Scene 2: Infinite Directional Sector Wedge ---
 sealed class WideWedgeScene : ITutorialScene {
  readonly Canvas canvas;
  readonly Ellipse clickRipple;
  readonly ScaleTransform rippleScale=new(0.2,0.2);
  readonly TranslateTransform curTx=new();
  readonly Border targetCard;
  readonly TextBlock targetTxt;
  readonly Color accent;
  readonly double cx=205,cy=137;
  public UIElement Root=>canvas;

  public WideWedgeScene(Color accent) {
   this.accent=accent;
   canvas=CreateBackdropCanvas(accent);

   // 60-degree wedge extending far to the right edge
   double r=340,a0=-30*Math.PI/180.0,a1=30*Math.PI/180.0;
   var fig=new PathFigure{StartPoint=new Point(cx,cy),IsClosed=true};
   fig.Segments.Add(new LineSegment(new Point(cx+r*Math.Cos(a0),cy+r*Math.Sin(a0)),true));
   fig.Segments.Add(new ArcSegment(new Point(cx+r*Math.Cos(a1),cy+r*Math.Sin(a1)),new Size(r,r),0,false,SweepDirection.Clockwise,true));
   var wedge=new System.Windows.Shapes.Path {
    Data=new PathGeometry{Figures={fig}},
    Fill=new LinearGradientBrush(Color.FromArgb(0x48,accent.R,accent.G,accent.B),Color.FromArgb(0x14,accent.R,accent.G,accent.B),new Point(0,0.5),new Point(1,0.5)),
    Stroke=new SolidColorBrush(Color.FromArgb(0x70,accent.R,accent.G,accent.B)),StrokeThickness=1.2,StrokeDashArray=new DoubleCollection{5,4}
   };
   canvas.Children.Add(wedge);

   var hub=new Ellipse{Width=42,Height=42,Fill=new SolidColorBrush(Color.FromRgb(0x14,0x18,0x28)),Stroke=new SolidColorBrush(accent),StrokeThickness=2};
   Canvas.SetLeft(hub,cx-21);Canvas.SetTop(hub,cy-21);canvas.Children.Add(hub);

   string[] labels=["Сверху","Открыть","Снизу","Назад","Медиа","Файлы"];
   for(int i=0;i<6;i++) {
    double ang=(i*60-60)*Math.PI/180.0;
    var p=CenteredPill(labels[i],76,28,accent,out var txt);
    Canvas.SetLeft(p,cx+84*Math.Cos(ang)-38);Canvas.SetTop(p,cy+84*Math.Sin(ang)-14);
    canvas.Children.Add(p);
    if(i==1){targetCard=p;targetTxt=txt;}
   }

   var zoneNote=new TextBlock{Text="Активная зона до края экрана",FontSize=11,FontWeight=FontWeights.SemiBold,Foreground=new SolidColorBrush(accent),Opacity=0.9};
   Canvas.SetLeft(zoneNote,356);Canvas.SetTop(zoneNote,64);canvas.Children.Add(zoneNote);

   clickRipple=new Ellipse{Width=46,Height=46,Stroke=new SolidColorBrush(accent),StrokeThickness=2,RenderTransformOrigin=new Point(0.5,0.5),RenderTransform=rippleScale};
   Canvas.SetLeft(clickRipple,440-23);Canvas.SetTop(clickRipple,137-23);canvas.Children.Add(clickRipple);

   var cur=MakeCursor();cur.RenderTransform=curTx;canvas.Children.Add(cur);
  }

  public void Update(double t) {
   double moveT=EaseInOut(Math.Clamp(t/0.45,0,1));
   double px=Lerp(cx+4,440,moveT),py=Lerp(cy+4,137,moveT);
   curTx.X=px;curTx.Y=py;
   bool inZone=px>cx+26;
   targetCard.Background=new SolidColorBrush(inZone?Color.FromArgb(0xEC,accent.R,accent.G,accent.B):Color.FromArgb(0xD8,0x16,0x1A,0x2A));
   targetTxt.Foreground=inZone?new SolidColorBrush(Color.FromRgb(0x10,0x14,0x22)):Brushes.White;

   double rip=t is >=0.52 and <0.85?(t-0.52)/0.33:0;
   clickRipple.Opacity=rip>0?1-rip:0;
   rippleScale.ScaleX=rippleScale.ScaleY=0.35+rip*1.2;
  }
 }

 // --- Scene 3: Submenu Opens Directly Under Cursor ---
 sealed class SubmenuAtCursorScene : ITutorialScene {
  readonly Canvas canvas;
  readonly Canvas parentLayer=new Canvas{Width=566,Height=274},childLayer=new Canvas{Width=566,Height=274};
  readonly ScaleTransform childScale=new(0.4,0.4);
  readonly Line tether;
  readonly TranslateTransform curTx=new();
  readonly double pCx=175,pCy=137,cCx=370,cCy=137;
  public UIElement Root=>canvas;

  public SubmenuAtCursorScene(Color accent) {
   canvas=CreateBackdropCanvas(accent);

   // Parent wheel
   var pRing=new Ellipse{Width=140,Height=140,Stroke=new SolidColorBrush(accent),StrokeThickness=1,Opacity=0.3};
   Canvas.SetLeft(pRing,pCx-70);Canvas.SetTop(pRing,pCy-70);parentLayer.Children.Add(pRing);
   var pHub=new Ellipse{Width=34,Height=34,Fill=new SolidColorBrush(Color.FromRgb(0x15,0x19,0x29)),Stroke=new SolidColorBrush(accent),StrokeThickness=1.8};
   Canvas.SetLeft(pHub,pCx-17);Canvas.SetTop(pHub,pCy-17);parentLayer.Children.Add(pHub);
   string[] pLbl=["Окна","Подменю","Файлы","Поиск"];
   for(int i=0;i<4;i++) {
    double a=(i*90-90)*Math.PI/180.0;
    var p=CenteredPill(pLbl[i],72,25,accent,out _);
    Canvas.SetLeft(p,pCx+70*Math.Cos(a)-36);Canvas.SetTop(p,pCy+70*Math.Sin(a)-12.5);
    parentLayer.Children.Add(p);
   }
   canvas.Children.Add(parentLayer);

   tether=new Line{X1=pCx,Y1=pCy,X2=cCx,Y2=cCy,Stroke=new SolidColorBrush(accent),StrokeThickness=2,StrokeDashArray=new DoubleCollection{4,4}};
   canvas.Children.Add(tether);

   // Child wheel centered right at cursor destination
   childLayer.RenderTransformOrigin=new Point(cCx/566.0,cCy/274.0);
   childLayer.RenderTransform=childScale;
   var cRing=new Ellipse{Width=144,Height=144,Stroke=Brushes.White,StrokeThickness=1.2,Opacity=0.35};
   Canvas.SetLeft(cRing,cCx-72);Canvas.SetTop(cRing,cCy-72);childLayer.Children.Add(cRing);
   var cHub=new Border{
    Width=38,Height=38,CornerRadius=new CornerRadius(19),
    Background=new SolidColorBrush(accent),
    Child=KandoShellView.VectorGlyph("M19 12 H5 M11 6 L5 12 L11 18",18,"OrbitAccentText")
   };
   Canvas.SetLeft(cHub,cCx-19);Canvas.SetTop(cHub,cCy-19);childLayer.Children.Add(cHub);
   string[] cLbl=["Запуск","Скрипт","Снимок","Ссылка"];
   for(int i=0;i<4;i++) {
    double a=(i*90-45)*Math.PI/180.0;
    var p=CenteredPill(cLbl[i],68,25,accent,out _);
    Canvas.SetLeft(p,cCx+74*Math.Cos(a)-34);Canvas.SetTop(p,cCy+74*Math.Sin(a)-12.5);
    childLayer.Children.Add(p);
   }
   canvas.Children.Add(childLayer);

   var cur=MakeCursor();cur.RenderTransform=curTx;canvas.Children.Add(cur);
  }

  public void Update(double t) {
   double glide=EaseInOut(Math.Clamp(t/0.35,0,1));
   curTx.X=Lerp(pCx,cCx,glide);
   curTx.Y=Lerp(pCy,cCy,glide);
   double bloom=t<0.36?0:t<0.52?EaseInOut((t-0.36)/0.16):t<0.88?1:1-EaseInOut((t-0.88)/0.12);
   parentLayer.Opacity=1-0.62*bloom;
   tether.Opacity=0.75*bloom;
   childLayer.Opacity=bloom;
   childScale.ScaleX=childScale.ScaleY=0.5+0.5*bloom;
  }
 }

 // --- Scene 4: Back via Center Hub or RMB ---
 sealed class BackNavigationScene : ITutorialScene {
  readonly Canvas canvas;
  readonly Canvas subLayer=new Canvas{Width=566,Height=274},parentLayer=new Canvas{Width=566,Height=274};
  readonly ScaleTransform subScale=new(1,1);
  readonly Border rmbHighlight;
  readonly Color accent;
  public UIElement Root=>canvas;

  public BackNavigationScene(Color accent) {
   this.accent=accent;
   canvas=CreateBackdropCanvas(accent);

   // Mouse diagram on the left highlighting RMB
   var mouseCard=new Border {
    Width=122,Height=152,CornerRadius=new CornerRadius(14),
    Background=new SolidColorBrush(Color.FromArgb(0xC8,0x14,0x18,0x27)),
    BorderBrush=new SolidColorBrush(Color.FromArgb(0x45,0xFF,0xFF,0xFF)),BorderThickness=new Thickness(1)
   };
   var mCanvas=new Canvas{Width=122,Height=152};
   var body=new Border{Width=58,Height=88,CornerRadius=new CornerRadius(28),BorderBrush=Brushes.White,BorderThickness=new Thickness(1.6),Background=new SolidColorBrush(Color.FromArgb(0x30,0xFF,0xFF,0xFF))};
   Canvas.SetLeft(body,32);Canvas.SetTop(body,18);mCanvas.Children.Add(body);
   rmbHighlight=new Border{Width=26,Height=34,CornerRadius=new CornerRadius(4,24,4,4),Background=new SolidColorBrush(accent)};
   Canvas.SetLeft(rmbHighlight,62);Canvas.SetTop(rmbHighlight,20);mCanvas.Children.Add(rmbHighlight);
   var mLbl=new TextBlock{Text="ПКМ · Назад",FontSize=12,FontWeight=FontWeights.SemiBold,Foreground=Brushes.White,Width=122,TextAlignment=TextAlignment.Center};
   Canvas.SetLeft(mLbl,0);Canvas.SetTop(mLbl,118);mCanvas.Children.Add(mLbl);
   mouseCard.Child=mCanvas;
   Canvas.SetLeft(mouseCard,42);Canvas.SetTop(mouseCard,61);canvas.Children.Add(mouseCard);

   // Parent & Submenu stack on right
   double cx=362,cy=137;
   var pRing=new Ellipse{Width=156,Height=156,Stroke=new SolidColorBrush(accent),StrokeThickness=1.5,Opacity=0.5};
   Canvas.SetLeft(pRing,cx-78);Canvas.SetTop(pRing,cy-78);parentLayer.Children.Add(pRing);
   var pLbl=CenteredPill("Корневое меню",116,28,accent,out _);
   Canvas.SetLeft(pLbl,cx-58);Canvas.SetTop(pLbl,cy-14);parentLayer.Children.Add(pLbl);
   canvas.Children.Add(parentLayer);

   subLayer.RenderTransformOrigin=new Point(cx/566.0,cy/274.0);
   subLayer.RenderTransform=subScale;
   var sHub=new Border{
    Width=46,Height=46,CornerRadius=new CornerRadius(23),
    Background=new SolidColorBrush(accent),
    Child=KandoShellView.VectorGlyph("M19 12 H5 M11 6 L5 12 L11 18",18,"OrbitAccentText")
   };
   Canvas.SetLeft(sHub,cx-23);Canvas.SetTop(sHub,cy-23);subLayer.Children.Add(sHub);
   for(int i=0;i<4;i++) {
    double a=(i*90-45)*Math.PI/180.0;
    var p=CenteredPill($"Пункт {i+1}",70,24,accent,out _);
    Canvas.SetLeft(p,cx+76*Math.Cos(a)-35);Canvas.SetTop(p,cy+76*Math.Sin(a)-12);
    subLayer.Children.Add(p);
   }
   canvas.Children.Add(subLayer);
  }

  public void Update(double t) {
   double clickPulse=t is >=0.30 and <0.48?Math.Sin((t-0.30)/0.18*Math.PI):0;
   rmbHighlight.Opacity=0.35+0.65*clickPulse;
   double backAmt=t<0.42?0:t<0.58?EaseInOut((t-0.42)/0.16):t<0.86?1:1-EaseInOut((t-0.86)/0.14);
   subLayer.Opacity=1-backAmt;
   subScale.ScaleX=subScale.ScaleY=1-0.38*backAmt;
   parentLayer.Opacity=0.28+0.72*backAmt;
  }
 }

 // --- Scene 5: 3 Selection Modes Side-by-Side (Click / Hover / HoverFurther Tension Arc) ---
 sealed class SelectionModesScene : ITutorialScene {
  readonly Canvas canvas;
  readonly TranslateTransform curA=new(),curB=new(),curC=new();
  readonly Ellipse ripA;
  readonly Border cardA,cardB,cardC;
  readonly TextBlock txtA,txtB,txtC;
  readonly System.Windows.Shapes.Path arcPath;
  readonly TextBlock pctTxt;
  readonly Color accent;
  public UIElement Root=>canvas;

  public SelectionModesScene(Color accent) {
   this.accent=accent;
   canvas=CreateBackdropCanvas(accent);

   Border MakeCol(string title,double x,out Canvas inner) {
    inner=new Canvas{Width=166,Height=220};
    var head=new TextBlock{Text=title,FontSize=12,FontWeight=FontWeights.SemiBold,Foreground=Brushes.White,Width=166,TextAlignment=TextAlignment.Center};
    Canvas.SetLeft(head,0);Canvas.SetTop(head,12);inner.Children.Add(head);
    var box=new Border {
     Width=166,Height=220,CornerRadius=new CornerRadius(14),
     Background=new SolidColorBrush(Color.FromArgb(0xCC,0x13,0x17,0x26)),
     BorderBrush=new SolidColorBrush(Color.FromArgb(0x40,0xFF,0xFF,0xFF)),BorderThickness=new Thickness(1),
     Child=inner
    };
    Canvas.SetLeft(box,x);Canvas.SetTop(box,27);canvas.Children.Add(box);
    return box;
   }

   // Col 1: По клику
   MakeCol("По клику",22,out var cA);
   var hubA=new Ellipse{Width=24,Height=24,Stroke=new SolidColorBrush(accent),StrokeThickness=1.5};
   Canvas.SetLeft(hubA,71);Canvas.SetTop(hubA,144);cA.Children.Add(hubA);
   cardA=CenteredPill("Открыть",92,28,accent,out txtA);
   Canvas.SetLeft(cardA,37);Canvas.SetTop(cardA,64);cA.Children.Add(cardA);
   ripA=new Ellipse{Width=34,Height=34,Stroke=Brushes.White,StrokeThickness=2};
   Canvas.SetLeft(ripA,66);Canvas.SetTop(ripA,61);cA.Children.Add(ripA);
   var pA=MakeCursor();pA.RenderTransform=curA;cA.Children.Add(pA);

   // Col 2: По наведению
   MakeCol("По наведению",200,out var cB);
   var ringB=new Ellipse{Width=76,Height=76,Stroke=new SolidColorBrush(accent),StrokeThickness=1.2,Opacity=0.4,StrokeDashArray=new DoubleCollection{3,3}};
   Canvas.SetLeft(ringB,45);Canvas.SetTop(ringB,118);cB.Children.Add(ringB);
   cardB=CenteredPill("Подменю",92,28,accent,out txtB);
   Canvas.SetLeft(cardB,37);Canvas.SetTop(cardB,64);cB.Children.Add(cardB);
   var pB=MakeCursor();pB.RenderTransform=curB;cB.Children.Add(pB);

   // Col 3: При наведении дальше (tension arc!)
   MakeCol("Наведение дальше",378,out var cC);
   var outerC=new Ellipse{Width=124,Height=124,Stroke=new SolidColorBrush(accent),StrokeThickness=1.2,Opacity=0.38,StrokeDashArray=new DoubleCollection{4,4}};
   Canvas.SetLeft(outerC,21);Canvas.SetTop(outerC,76);cC.Children.Add(outerC);
   arcPath=new System.Windows.Shapes.Path{Stroke=new SolidColorBrush(accent),StrokeThickness=3.5,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round};
   cC.Children.Add(arcPath);
   cardC=CenteredPill("Развернуть",92,26,accent,out txtC);
   Canvas.SetLeft(cardC,37);Canvas.SetTop(cardC,52);cC.Children.Add(cardC);
   pctTxt=new TextBlock{FontSize=11,FontWeight=FontWeights.Bold,Foreground=new SolidColorBrush(accent),Width=166,TextAlignment=TextAlignment.Center};
   Canvas.SetLeft(pctTxt,0);Canvas.SetTop(pctTxt,192);cC.Children.Add(pctTxt);
   var pC=MakeCursor();pC.RenderTransform=curC;cC.Children.Add(pC);
  }

  public void Update(double t) {
   double p=EaseInOut(Math.Clamp(t/0.65,0,1));
   // Col A
   curA.X=83;curA.Y=Lerp(152,78,p);
   bool clickFire=t is >=0.68 and <0.92;
   ripA.Opacity=clickFire?1-(t-0.68)/0.24:0;
   cardA.Background=new SolidColorBrush(clickFire?accent:Color.FromArgb(0xD8,0x16,0x1A,0x2A));
   txtA.Foreground=clickFire?new SolidColorBrush(Color.FromRgb(0x10,0x14,0x22)):Brushes.White;

   // Col B
   curB.X=83;curB.Y=Lerp(156,82,p);
   bool hovFire=p>0.42;
   cardB.Background=new SolidColorBrush(hovFire?accent:Color.FromArgb(0xD8,0x16,0x1A,0x2A));
   txtB.Foreground=hovFire?new SolidColorBrush(Color.FromRgb(0x10,0x14,0x22)):Brushes.White;

   // Col C: Tension progress arc
   curC.X=83;curC.Y=Lerp(144,64,p);
   double prog=Math.Clamp((p-0.15)/0.85,0.03,1.0);
   pctTxt.Text=$"{(int)Math.Round(prog*100)}%";
   bool cHit=prog>=0.98;
   cardC.Background=new SolidColorBrush(cHit?accent:Color.FromArgb(0xD8,0x16,0x1A,0x2A));
   txtC.Foreground=cHit?new SolidColorBrush(Color.FromRgb(0x10,0x14,0x22)):Brushes.White;
   double r=26,cx=83,cy=138,sweep=Math.Clamp(prog*358,8,358);
   double a0=-Math.PI/2,a1=a0+sweep*Math.PI/180.0;
   var fig=new PathFigure{StartPoint=new Point(cx+r*Math.Cos(a0),cy+r*Math.Sin(a0))};
   fig.Segments.Add(new ArcSegment(new Point(cx+r*Math.Cos(a1),cy+r*Math.Sin(a1)),new Size(r,r),0,sweep>180,SweepDirection.Clockwise,true));
   arcPath.Data=new PathGeometry{Figures={fig}};
  }
 }

 // --- Scene 6: 3 Key Trigger Modes (Oneshot / Toggle / Hold) ---
 sealed class KeyTriggerModesScene : ITutorialScene {
  readonly Canvas canvas;
  readonly (Border Key,Border State,TextBlock StateTxt)[] rows=new (Border,Border,TextBlock)[3];
  readonly Color accent;
  public UIElement Root=>canvas;

  public KeyTriggerModesScene(Color accent) {
   this.accent=accent;
   canvas=CreateBackdropCanvas(accent);
   string[] titles=["Одноразовое нажатие","Переключение (вкл / выкл)","Зажатие (отжал - скрыть)"];
   string[] hints=["Нажал → меню открыто до выбора","1-й раз открыл · 2-й раз закрыл","Держи клавишу → отпустил и закрылось"];
   for(int i=0;i<3;i++) {
    double y=34+i*72;
    var rowCard=new Border {
     Width=506,Height=58,CornerRadius=new CornerRadius(12),
     Background=new SolidColorBrush(Color.FromArgb(0xCE,0x14,0x18,0x28)),
     BorderBrush=new SolidColorBrush(Color.FromArgb(0x3D,0xFF,0xFF,0xFF)),BorderThickness=new Thickness(1),
     Padding=new Thickness(14,0,14,0)
    };
    var g=new DockPanel{VerticalAlignment=VerticalAlignment.Center};
    var keyCap=new Border {
     Width=74,Height=32,CornerRadius=new CornerRadius(8),Margin=new Thickness(0,0,14,0),
     BorderBrush=new SolidColorBrush(accent),BorderThickness=new Thickness(1.3),
     Child=new TextBlock{Text="Space",FontSize=12,FontWeight=FontWeights.SemiBold,Foreground=Brushes.White,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}
    };
    DockPanel.SetDock(keyCap,Dock.Left);g.Children.Add(keyCap);

    var stTxt=new TextBlock{FontSize=11.5,FontWeight=FontWeights.SemiBold,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
    var stPill=new Border{Width=104,Height=26,CornerRadius=new CornerRadius(13),Child=stTxt};
    DockPanel.SetDock(stPill,Dock.Right);g.Children.Add(stPill);

    var copy=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
    copy.Children.Add(new TextBlock{Text=titles[i],FontSize=13,FontWeight=FontWeights.SemiBold,Foreground=Brushes.White});
    copy.Children.Add(new TextBlock{Text=hints[i],FontSize=11,Foreground=new SolidColorBrush(Color.FromRgb(0xB4,0xBC,0xD4))});
    g.Children.Add(copy);
    rowCard.Child=g;
    Canvas.SetLeft(rowCard,30);Canvas.SetTop(rowCard,y);canvas.Children.Add(rowCard);
    rows[i]=(keyCap,stPill,stTxt);
   }
  }

  public void Update(double t) {
   void Paint(int idx,bool keyDown,bool menuOpen) {
    var (k,s,st)=rows[idx];
    k.Background=new SolidColorBrush(keyDown?Color.FromArgb(0x88,accent.R,accent.G,accent.B):Color.FromArgb(0xEE,0x1C,0x21,0x34));
    s.Background=new SolidColorBrush(menuOpen?Color.FromArgb(0x45,accent.R,accent.G,accent.B):Color.FromArgb(0x30,0x94,0xA3,0xB8));
    st.Text=menuOpen?"Меню открыто":"Скрыто";
    st.Foreground=menuOpen?new SolidColorBrush(accent):new SolidColorBrush(Color.FromRgb(0x9C,0xA6,0xC0));
   }
   Paint(0,t is >=0.08 and <0.22,t>=0.12&&t<0.85);
   Paint(1,(t is >=0.08 and <0.22)||(t is >=0.56 and <0.70),t is >=0.12 and <0.60);
   Paint(2,t is >=0.12 and <0.62,t is >=0.12 and <0.62);
  }
 }

 // --- Scene 7: Automatic App Profile Switching ---
 sealed class AppProfilesScene : ITutorialScene {
  readonly Canvas canvas;
  readonly TextBlock appTitle,profBadge;
  readonly Border appWin,profPill;
  readonly Ellipse ring;
  readonly (string App,string Profile,string Color)[] items=[
   ("Firefox - Браузер","Профиль: Браузер","#78B6FF"),
   ("Photoshop - Графика","Профиль: Дизайн","#C4A5FF"),
   ("Игра · Полноэкранный","Профиль: Игры","#73E0BE")
  ];
  public UIElement Root=>canvas;

  public AppProfilesScene(Color accent) {
   canvas=CreateBackdropCanvas(accent);

   // Simulated Desktop Window on left
   var winStack=new StackPanel();
   appTitle=new TextBlock{FontSize=12.5,FontWeight=FontWeights.SemiBold,Foreground=Brushes.White,Margin=new Thickness(12,10,12,10)};
   var titleBar=new Border{Background=new SolidColorBrush(Color.FromArgb(0x40,0xFF,0xFF,0xFF)),Child=appTitle};
   winStack.Children.Add(titleBar);
   winStack.Children.Add(new TextBlock{Text="Активное окно Windows\nавтоматически определяет\nподходящий профиль",FontSize=12,Foreground=new SolidColorBrush(Color.FromRgb(0xB8,0xC2,0xDC)),Margin=new Thickness(14,18,14,14),LineHeight=19});
   appWin=new Border {
    Width=230,Height=166,CornerRadius=new CornerRadius(12),ClipToBounds=true,
    Background=new SolidColorBrush(Color.FromArgb(0xD8,0x14,0x18,0x27)),
    BorderThickness=new Thickness(1.5),Child=winStack
   };
   Canvas.SetLeft(appWin,38);Canvas.SetTop(appWin,54);canvas.Children.Add(appWin);

   // Arrow + Radial wheel on right
   var arrow=KandoShellView.VectorGlyph("M5 12 H19 M13 6 L19 12 L13 18",22,"OrbitMuted");
   Canvas.SetLeft(arrow,284);Canvas.SetTop(arrow,126);canvas.Children.Add(arrow);

   double rx=422,ry=122;
   ring=new Ellipse{Width=112,Height=112,StrokeThickness=2.5};
   Canvas.SetLeft(ring,rx-56);Canvas.SetTop(ring,ry-56);canvas.Children.Add(ring);
   for(int i=0;i<5;i++) {
    double a=(i*72-90)*Math.PI/180.0;
    var dot=new Ellipse{Width=18,Height=18,Fill=new SolidColorBrush(Color.FromArgb(0xCC,0x20,0x26,0x3A)),Stroke=Brushes.White,StrokeThickness=1};
    Canvas.SetLeft(dot,rx+56*Math.Cos(a)-9);Canvas.SetTop(dot,ry+56*Math.Sin(a)-9);canvas.Children.Add(dot);
   }
   profBadge=new TextBlock{FontSize=12,FontWeight=FontWeights.SemiBold,Foreground=Brushes.White,HorizontalAlignment=HorizontalAlignment.Center};
   profPill=new Border{Width=184,Padding=new Thickness(10,5,10,5),CornerRadius=new CornerRadius(9),Child=profBadge};
   Canvas.SetLeft(profPill,330);Canvas.SetTop(profPill,202);canvas.Children.Add(profPill);
  }

  public void Update(double t) {
   int idx=(int)(t*3)%3;
   var item=items[idx];
   var col=ColorHex(item.Color);
   appTitle.Text=item.App;
   appWin.BorderBrush=new SolidColorBrush(col);
   ring.Stroke=new SolidColorBrush(col);
   profBadge.Text=item.Profile;
   profPill.Background=new SolidColorBrush(Color.FromArgb(0x44,col.R,col.G,col.B));
   profPill.BorderBrush=new SolidColorBrush(col);
   profPill.BorderThickness=new Thickness(1);
  }
 }

 // --- Scene 8: Three Independent Interfaces Sharing studio.json ---
 sealed class ThreeInterfacesScene : ITutorialScene {
  readonly Canvas canvas;
  readonly (Border Card,TranslateTransform Tx,Color Col)[] cards=new (Border,TranslateTransform,Color)[3];
  public UIElement Root=>canvas;

  public ThreeInterfacesScene(Color accent) {
   canvas=CreateBackdropCanvas(accent);
   var specs=new[]{
    ("Orbinexis Studio","Космический UI · Орбиты","#AF9BFF"),
    ("Kando Style","Коллекции · Живой Runtime","#F472B6"),
    ("AutoHotPie Classic","Таблица · 3 вкладки","#40C1B3")
   };
   for(int i=0;i<3;i++) {
    var col=ColorHex(specs[i].Item3);
    var tx=new TranslateTransform();
    var st=new StackPanel();
    st.Children.Add(new TextBlock{Text=specs[i].Item1,FontSize=12.5,FontWeight=FontWeights.SemiBold,Foreground=new SolidColorBrush(col)});
    st.Children.Add(new TextBlock{Text=specs[i].Item2,FontSize=10.5,Foreground=new SolidColorBrush(Color.FromRgb(0xB8,0xC0,0xDA)),Margin=new Thickness(0,2,0,10)});
    var mockBar=new Border{Height=8,CornerRadius=new CornerRadius(4),Background=new SolidColorBrush(Color.FromArgb(0x55,col.R,col.G,col.B)),Margin=new Thickness(0,0,0,10)};
    st.Children.Add(mockBar);
    var mockRing=new Ellipse{Width=40,Height=40,Stroke=new SolidColorBrush(col),StrokeThickness=2,HorizontalAlignment=HorizontalAlignment.Center};
    st.Children.Add(mockRing);
    var badge=new TextBlock{Text="Свои Модули и Настройки",FontSize=9.8,Foreground=Brushes.White,Opacity=0.8,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,10,0,0)};
    st.Children.Add(badge);
    var card=new Border {
     Width=162,Height=152,CornerRadius=new CornerRadius(13),Padding=new Thickness(12,10,12,10),
     Background=new SolidColorBrush(Color.FromArgb(0xDD,0x14,0x18,0x27)),
     BorderThickness=new Thickness(1.4),Child=st,RenderTransform=tx
    };
    Canvas.SetLeft(card,26+i*176);Canvas.SetTop(card,32);
    canvas.Children.Add(card);
    cards[i]=(card,tx,col);
   }

   // Shared studio.json core pill below
   var core=new Border {
    Width=234,Height=34,CornerRadius=new CornerRadius(17),
    Background=new SolidColorBrush(Color.FromArgb(0xE0,0x18,0x1D,0x30)),
    BorderBrush=new SolidColorBrush(accent),BorderThickness=new Thickness(1.3),
    Child=new TextBlock{Text="Единый проект · studio.json",FontSize=12,FontWeight=FontWeights.SemiBold,Foreground=Brushes.White,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}
   };
   Canvas.SetLeft(core,166);Canvas.SetTop(core,216);canvas.Children.Add(core);
  }

  public void Update(double t) {
   int active=(int)(t*3)%3;
   for(int i=0;i<3;i++) {
    bool hit=i==active;
    cards[i].Tx.Y=hit?-7:0;
    cards[i].Card.BorderBrush=new SolidColorBrush(hit?cards[i].Col:Color.FromArgb(0x40,0xFF,0xFF,0xFF));
    cards[i].Card.Opacity=hit?1.0:0.72;
   }
  }
 }

 // --- Scene 9: Translator Floating Card & Ready ---
 sealed class TranslatorReadyScene : ITutorialScene {
  readonly Canvas canvas;
  readonly Border resultCard;
  readonly TranslateTransform cardTx=new();
  public UIElement Root=>canvas;

  public TranslatorReadyScene(Color accent) {
   canvas=CreateBackdropCanvas(accent);

   var cardStack=new StackPanel();
   var meta=new TextBlock{Text="EN → RU  ·  HTTP  ·  68 мс",FontSize=11,FontWeight=FontWeights.SemiBold,Foreground=new SolidColorBrush(accent),Margin=new Thickness(0,0,0,8)};
   var orig=new TextBlock{Text="Good morning, ready to launch?",FontSize=13,Foreground=new SolidColorBrush(Color.FromRgb(0xB4,0xBD,0xD6)),Margin=new Thickness(0,0,0,6)};
   var trans=new TextBlock{Text="Доброе утро, готовы к запуску?",FontSize=17,FontWeight=FontWeights.SemiBold,Foreground=Brushes.White};
   var chips=new WrapPanel{Margin=new Thickness(0,12,0,0)};
   foreach(string tag in new[]{"Текст","Картинки и OCR","Игры","Офлайн-пакеты"}) {
    chips.Children.Add(new Border {
     CornerRadius=new CornerRadius(7),Padding=new Thickness(8,3,8,3),Margin=new Thickness(0,0,6,0),
     Background=new SolidColorBrush(Color.FromArgb(0x36,accent.R,accent.G,accent.B)),
     Child=new TextBlock{Text=tag,FontSize=11,Foreground=Brushes.White}
    });
   }
   cardStack.Children.Add(meta);cardStack.Children.Add(orig);cardStack.Children.Add(trans);cardStack.Children.Add(chips);

   resultCard=new Border {
    Width=390,CornerRadius=new CornerRadius(15),Padding=new Thickness(20,16,20,16),
    Background=new SolidColorBrush(Color.FromArgb(0xE6,0x14,0x18,0x28)),
    BorderBrush=new SolidColorBrush(accent),BorderThickness=new Thickness(1.4),
    RenderTransform=cardTx,
    Effect=new DropShadowEffect{BlurRadius=24,ShadowDepth=8,Opacity=0.42,Color=Colors.Black},
    Child=cardStack
   };
   Canvas.SetLeft(resultCard,88);Canvas.SetTop(resultCard,66);canvas.Children.Add(resultCard);
  }

  public void Update(double t) {
   cardTx.Y=Math.Sin(t*Math.PI*2)*5.5;
  }
 }
}
