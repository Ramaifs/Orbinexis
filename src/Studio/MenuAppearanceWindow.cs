using System.Globalization;
using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Studio;

internal sealed class MenuAppearanceWindow : Window {
 internal enum Scope { Project, Profile, Menu }
 sealed record Choice(string Code,string Name);
 sealed record PalettePreset(string Code,string Name,string Bg,string Accent,string Text);
 sealed record RuntimeStylePreset(string Code,string Name,string Tagline);
 sealed record CardStylePreset(string Code,string Name,string Hint);
 sealed record PreviewMenu(MenuChoice Choice,string Name);
 sealed record Row(FrameworkElement Container,Control Input,TextBlock Source,Button Reset,Border Swatch,Slider Slider=null,bool IsPercent255=false);

 static readonly PalettePreset[] PalettePresets=[
  new("orbinexis","Orbinexis","#20242A","#7779EE","#EDF0F4"),
  new("signature","Signature","#20242A","#4748C3","#EDF0F4"),
  new("original","Из меню","#232323","#93E803","#FFFFFF"),
  new("green","Зелёная","#22272E","#9BEA42","#EEF1F5"),
  new("blue","Синяя","#172331","#58B6FF","#EDF6FF"),
  new("violet","Фиолетовая","#251E35","#BE91FF","#F6EFFF"),
  new("amber","Янтарная","#302619","#FFBD59","#FFF6E8"),
  new("light","Светлая","#EDF1F5","#2468B4","#172533"),
  new("clean-circle","Clean Circle","#FFFFFF","#E86BA8","#222222"),
  new("neon-lights","Neon Lights","#110D1C","#FF78C8","#FFF0FA"),
  new("purity","Purity","#0D0D0D","#8400FF","#F2F2F8"),
  new("rainbow-labels","Rainbow Labels","#2B2E36","#52D1DC","#EBEFF5"),
  new("custom","Свои цвета","#22272E","#AF9BFF","#EEF1F5")
 ];
 static readonly Choice[] Palettes=PalettePresets.Select(p=>new Choice(p.Code,p.Name)).ToArray();
 static readonly RuntimeStylePreset[] RuntimePresets=[
  new("modern","Современный","Циферблат, конус, бейджи"),
  new("classic","Классический","Кольцо, линия и ореол"),
  new("autohotpie","AutoHotPie","Оригинальное кольцо")
 ];
 static readonly CardStylePreset[] CardStylePresets=[
  new("classic","Стандартная","Матовая карточка"),
  new("glass","Стекло","Эффект Glass Dock"),
  new("tinted","Заливка","Под цвет меню / сектора"),
  new("transparent","Прозрачная","Воздушный контур")
 ];
 static readonly Choice[] Shapes=[new("rounded","Скруглённые"),new("square","Прямоугольные"),new("pill","Капсулы")];
 static readonly Choice[] BorderStyleChoices=[
  new("glow","Свечение и рамка"),new("double","Двойной контур"),new("crisp","Чёткая рамка"),new("minimal","Минимал")
 ];
 static readonly Choice[] Toggles=[new("true","Включено"),new("false","Выключено")];

 readonly JsonObject source,draft;
 readonly string directory;
 readonly JsonObject emptyMenu=new();
 readonly ListBox scope=new(){ItemsSource=new[]{"Проект","Профиль","Меню"},Padding=new Thickness(2)};
 readonly ComboBox profiles=new(){DisplayMemberPath="Name",Width=170};
 readonly ComboBox menus=new(){DisplayMemberPath="Name",Width=230};
 readonly TabControl sectionTabs=new(){BorderThickness=new Thickness(0)};
 readonly MenuTestPreview preview=new();
 readonly TextBlock context=new(){TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,0),FontSize=12.5};
 readonly TextBlock previewContext=new(){TextWrapping=TextWrapping.Wrap,FontSize=12};
 readonly TextBlock previewStyleBadge=new(){FontSize=11.5,FontWeight=FontWeights.SemiBold};
 readonly TextBlock activePaletteSummary=new(){FontSize=11.5,VerticalAlignment=VerticalAlignment.Center};
 readonly Border activeBgDot=new(){Width=14,Height=14,CornerRadius=new CornerRadius(4),BorderThickness=new Thickness(1),Margin=new Thickness(0,0,4,0)};
 readonly Border activeAccentDot=new(){Width=14,Height=14,CornerRadius=new CornerRadius(4),BorderThickness=new Thickness(1),Margin=new Thickness(0,0,6,0)};
 readonly TextBlock error=new(){TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,6)};
 readonly Button apply=new(){Content="Применить",IsDefault=true,MinWidth=116,Margin=new Thickness(8,0,0,0)};
 readonly Dictionary<string,Row> rows=new();
 readonly Dictionary<string,Button> runtimeCards=new(StringComparer.Ordinal);
 readonly Dictionary<string,Button> cardStyleCards=new(StringComparer.Ordinal);
 readonly Dictionary<string,Button> paletteChips=new(StringComparer.Ordinal);
 readonly Dictionary<string,(Border Swatch,Ellipse Dot)> paletteDots=new(StringComparer.Ordinal);
 readonly Dictionary<string,Button> shapeButtons=new(StringComparer.Ordinal);
 readonly Dictionary<string,Button> borderButtons=new(StringComparer.Ordinal);
 readonly Dictionary<string,(Slider Slider,TextBox Input,TextBlock Readout)> geoControls=new(StringComparer.Ordinal);
 readonly Dictionary<string,string> errors=new();
 Border modernEffectsCard;
 TextBlock geoMenuTitle,geoRingsHint;
 int profileIndex,menuIndex;
 Scope activeScope;
 bool updating;
 string previewBackdrop="dark";
 JsonArray ProfileItems=>SettingsDocument.Array(draft,"appProfiles");
 JsonObject ActiveProfile=>ProfileItems.Count>0?ProfileItems[Math.Clamp(profileIndex,0,ProfileItems.Count-1)].AsObject():new JsonObject();
 MenuChoice ActiveMenu=>menus.SelectedItem is PreviewMenu selected?selected.Choice:null;
 internal bool Changed {get;private set;}

 internal MenuAppearanceWindow(JsonObject settings,string directory,Scope initialScope,int initialProfile=0,MenuChoice initialMenu=null,int initialTab=0) {
  source=settings??throw new ArgumentNullException(nameof(settings));
  draft=(JsonObject)settings.DeepClone();
  this.directory=directory;
  MenuAppearance.NormalizeLegacy(draft);
  Title="Оформление меню";Width=1180;Height=790;MinWidth=620;MinHeight=450;
  WindowStartupLocation=WindowStartupLocation.CenterOwner;
  StudioTheme.Apply(this);

  var root=new DockPanel{UseLayoutRounding=true,SnapsToDevicePixels=true};
  Content=new Border{Child=root,Padding=new Thickness(18,14,18,16)};

  // Clean footer: Cancel & Apply (no confusing "Reset level" button)
  var footer=new StackPanel{Margin=new Thickness(0,12,0,0)};
  DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);
  error.SetResourceReference(TextBlock.ForegroundProperty,"OrbitError");
  AutomationProperties.SetLiveSetting(error,AutomationLiveSetting.Polite);
  footer.Children.Add(error);
  var actions=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
  actions.Children.Add(new Button{Content="Отмена",IsCancel=true,MinWidth=92});
  apply.SetResourceReference(StyleProperty,"OrbitPrimaryButton");
  actions.Children.Add(apply);
  footer.Children.Add(actions);

  // Header
  var header=new DockPanel{Margin=new Thickness(0,0,0,12)};
  DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);
  var controls=new WrapPanel{VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Right};
  DockPanel.SetDock(controls,Dock.Right);
  var horizontal=new FrameworkElementFactory(typeof(StackPanel));
  horizontal.SetValue(StackPanel.OrientationProperty,Orientation.Horizontal);
  scope.ItemsPanel=new ItemsPanelTemplate(horizontal);
  ScrollViewer.SetVerticalScrollBarVisibility(scope,ScrollBarVisibility.Disabled);
  LabelControl(controls,"Уровень оформления",scope);
  LabelControl(controls,"Профиль предпросмотра",profiles);
  LabelControl(controls,"Меню предпросмотра",menus);
  header.Children.Add(controls);

  var titleStack=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,16,0)};
  titleStack.Children.Add(Heading("Оформление меню",23));
  context.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  titleStack.Children.Add(context);
  header.Children.Add(titleStack);

  // Main 2-column content
  var content=new Grid();
  content.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1.08,GridUnitType.Star),MinWidth=300});
  content.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(14)});
  content.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1.0,GridUnitType.Star),MinWidth=240});
  root.Children.Add(content);

  // Left panel with 3 clean tabs: Стиль и палитра | Эффекты и границы | Размеры и угол
  var leftHost=new DockPanel{Margin=new Thickness(14,8,14,10)};
  leftHost.Children.Add(sectionTabs);
  content.Children.Add(Surface(leftHost));

  // ==================== TAB 1: Стиль и палитра ====================
  var styleTabPanel=new StackPanel{Margin=new Thickness(2,4,8,10)};

  // 1) Compact Runtime style selector
  var rtCardBody=new StackPanel();
  var runtimeGrid=new UniformGrid{Columns=3,Margin=new Thickness(0,4,0,0)};
  foreach(var rt in RuntimePresets) {
   string code=rt.Code;
   var cardBody=new StackPanel();
   var top=new DockPanel();
   var dot=new Ellipse{Width=7,Height=7,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,6,0)};
   dot.Fill=StudioTheme.Brush(code=="modern"?"#AF9BFF":code=="classic"?"#74DEBF":"#F2C879");
   DockPanel.SetDock(dot,Dock.Left);top.Children.Add(dot);
   top.Children.Add(new TextBlock{Text=rt.Name,FontWeight=FontWeights.SemiBold,FontSize=12.5,TextTrimming=TextTrimming.CharacterEllipsis});
   cardBody.Children.Add(top);
   var sub=new TextBlock{Text=rt.Tagline,FontSize=11,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,2,0,0)};
   sub.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
   cardBody.Children.Add(sub);
   var btn=new Button{
    Content=cardBody,Padding=new Thickness(9,7,9,7),Margin=new Thickness(0,0,6,0),
    HorizontalAlignment=HorizontalAlignment.Stretch,VerticalAlignment=VerticalAlignment.Stretch,
    HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Top
   };
   AutomationProperties.SetName(btn,"Стиль Runtime: "+(code=="modern"?"Современный Orbinexis":code=="classic"?"Классический Orbinexis":"Классический AutoHotPie"));
   btn.Click+=(_,_)=>SetField("runtimeStyle",JsonValue.Create(code));
   runtimeCards[code]=btn;
   runtimeGrid.Children.Add(btn);
  }
  rtCardBody.Children.Add(runtimeGrid);
  styleTabPanel.Children.Add(CategoryCard("Стиль отображения Runtime",null,rtCardBody));

  // 2) Card surface style (Standard / Glass / Tinted / Transparent)
  var surfBody=new StackPanel();
  var surfGrid=new UniformGrid{Columns=2,Margin=new Thickness(0,4,0,0)};
  foreach(var cs in CardStylePresets) {
   string code=cs.Code;
   var row=new DockPanel();
   var miniPreview=BuildCardStyleMiniPreview(code);
   DockPanel.SetDock(miniPreview,Dock.Left);row.Children.Add(miniPreview);
   var txt=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
   txt.Children.Add(new TextBlock{Text=cs.Name,FontWeight=FontWeights.SemiBold,FontSize=12.5});
   var hint=new TextBlock{Text=cs.Hint,FontSize=11,TextTrimming=TextTrimming.CharacterEllipsis};
   hint.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
   txt.Children.Add(hint);
   row.Children.Add(txt);
   var btn=new Button{Content=row,Padding=new Thickness(8,7,8,7),Margin=new Thickness(0,0,6,6),HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Stretch};
   AutomationProperties.SetName(btn,"Стиль карточек: "+cs.Name);
   btn.Click+=(_,_)=>SelectCardStyle(code);
   cardStyleCards[code]=btn;
   surfGrid.Children.Add(btn);
  }
  surfBody.Children.Add(surfGrid);
  var cardStyleHint=new TextBlock{Text="Индивидуальный цвет отдельной карточки можно задать в редакторе в инспекторе выбранного сектора.",FontSize=11,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,2,0,0)};
  cardStyleHint.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  surfBody.Children.Add(cardStyleHint);
  styleTabPanel.Children.Add(CategoryCard("Поверхность карточек","Стандартные, «стекло» в духе Glass Dock, цветная заливка или прозрачный контур.",surfBody));

  // 3) Compact Color Presets + Live Current Menu Colors
  var palBody=new StackPanel();
  var liveMenuColorsBar=new DockPanel{Margin=new Thickness(0,2,0,8)};
  var liveSwatches=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  activeBgDot.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  activeAccentDot.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  liveSwatches.Children.Add(activeBgDot);
  liveSwatches.Children.Add(activeAccentDot);
  liveSwatches.Children.Add(activePaletteSummary);
  activePaletteSummary.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  liveMenuColorsBar.Children.Add(liveSwatches);
  palBody.Children.Add(liveMenuColorsBar);

  // Compact palette preset pill strip (much tighter than the old 3x3 grid!)
  var palWrap=new WrapPanel{Margin=new Thickness(0,0,0,6)};
  foreach(var p in PalettePresets) {
   string code=p.Code;
   var inner=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
   var swatchBox=new Border{
    Width=15,Height=15,CornerRadius=new CornerRadius(4),BorderThickness=new Thickness(1.3),
    Background=StudioTheme.Brush(p.Bg),BorderBrush=StudioTheme.Brush(p.Accent),
    Margin=new Thickness(0,0,6,0),VerticalAlignment=VerticalAlignment.Center
   };
   var dot=new Ellipse{Width=5,Height=5,Fill=StudioTheme.Brush(p.Accent),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
   swatchBox.Child=dot;
   paletteDots[code]=(swatchBox,dot);
   inner.Children.Add(swatchBox);
   inner.Children.Add(new TextBlock{Text=p.Name,FontSize=11.5,FontWeight=FontWeights.Medium,VerticalAlignment=VerticalAlignment.Center});
   var btn=new Button{Content=inner,Padding=new Thickness(7,4,8,4),MinHeight=28,Margin=new Thickness(0,0,5,5),ToolTip="Пресет палитры: "+p.Name};
   AutomationProperties.SetName(btn,"Палитра: "+p.Name);
   btn.Click+=(_,_)=>SetField("palette",JsonValue.Create(code));
   paletteChips[code]=btn;
   palWrap.Children.Add(btn);
  }
  palBody.Children.Add(palWrap);
  AddChoice(palBody,"palette","Пресет или палитра",Palettes);

  // Quick accent color dots + Accent/Background/Text rows
  var quickAccentWrap=new WrapPanel{Margin=new Thickness(0,4,0,2)};
  var qaLbl=new TextBlock{Text="Быстрый акцент:",FontSize=11.5,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,7,4)};
  qaLbl.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  quickAccentWrap.Children.Add(qaLbl);
  foreach(string hex in new[]{"#7779EE","#AF9BFF","#58B6FF","#51C796","#9BEA42","#FFBD59","#EE92B6"}) {
   string c=hex;
   var dotBtn=new Button{
    Content=new Ellipse{Width=15,Height=15,Fill=StudioTheme.Brush(c)},
    Width=25,Height=25,MinWidth=25,MinHeight=25,Padding=new Thickness(2),Margin=new Thickness(0,0,5,4),ToolTip="Быстрый акцент "+c
   };
   AutomationProperties.SetName(dotBtn,"Быстрый акцент "+c);
   dotBtn.Click+=(_,_)=>{
    if(activeScope==Scope.Project)SetField("palette",JsonValue.Create("custom"));
    SetField("accent",JsonValue.Create(c));
   };
   quickAccentWrap.Children.Add(dotBtn);
  }
  palBody.Children.Add(quickAccentWrap);
  AddText(palBody,"accent","Акцент",ParseColor);
  AddText(palBody,"background","Фон",ParseColor);
  AddText(palBody,"text","Цвет текста",ParseColor);
  styleTabPanel.Children.Add(CategoryCard("Цветовая палитра",null,palBody));

  // 4) Card shape selector
  var shapeBody=new StackPanel();
  var shapeVisualRow=new UniformGrid{Columns=3,Margin=new Thickness(0,2,0,4)};
  foreach(var s in Shapes) {
   string code=s.Code;
   double rad=code=="square"?0:code=="pill"?10:5;
   var inner=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
   var glyph=new Border{Width=16,Height=11,CornerRadius=new CornerRadius(rad),BorderThickness=new Thickness(1.4),Margin=new Thickness(0,0,6,0),VerticalAlignment=VerticalAlignment.Center};
   glyph.SetResourceReference(Border.BorderBrushProperty,"OrbitFocus");
   inner.Children.Add(glyph);
   inner.Children.Add(new TextBlock{Text=s.Name,FontSize=12,VerticalAlignment=VerticalAlignment.Center});
   var btn=new Button{Content=inner,Padding=new Thickness(7,5,7,5),MinHeight=30,Margin=new Thickness(0,0,5,0)};
   AutomationProperties.SetName(btn,"Форма карточек: "+s.Name);
   btn.Click+=(_,_)=>SetField("widgetStyle",JsonValue.Create(code));
   shapeButtons[code]=btn;
   shapeVisualRow.Children.Add(btn);
  }
  shapeBody.Children.Add(shapeVisualRow);
  AddChoice(shapeBody,"widgetStyle","Форма карточек",Shapes);
  styleTabPanel.Children.Add(CategoryCard("Форма карточек",null,shapeBody));

  sectionTabs.Items.Add(new TabItem{Header="Стиль и палитра",Content=MakeScroll(styleTabPanel,"Стиль и палитра")});

  // ==================== TAB 2: Эффекты и границы (Categorized!) ====================
  var effectsTabPanel=new StackPanel{Margin=new Thickness(2,4,8,10)};

  // Category 1: Прозрачность карточек
  var opacityBody=new StackPanel();
  AddPercent255Slider(opacityBody,"fillAlpha","Непрозрачность карточек");
  AddPercent255Slider(opacityBody,"selectedFillAlpha","Непрозрачность активной карточки");
  effectsTabPanel.Children.Add(CategoryCard("Прозрачность карточек","Регулирует плотность фона. Для стиля «Стекло» лучше всего смотрится 45–65%.",opacityBody));

  // Category 2: Выделение активной карточки и границы
  var borderBody=new StackPanel();
  var borderVisualRow=new UniformGrid{Columns=2,Margin=new Thickness(0,2,0,6)};
  foreach(var bs in BorderStyleChoices) {
   string code=bs.Code;
   var btn=new Button{Content=bs.Name,Padding=new Thickness(9,6,9,6),MinHeight=30,Margin=new Thickness(0,0,6,6),FontSize=12};
   AutomationProperties.SetName(btn,"Стиль границ: "+bs.Name);
   btn.Click+=(_,_)=>SetField("borderStyle",JsonValue.Create(code));
   borderButtons[code]=btn;
   borderVisualRow.Children.Add(btn);
  }
  borderBody.Children.Add(borderVisualRow);
  AddSliderNumber(borderBody,"borderWidth","Толщина рамки (px)",1,4," px");
  AddSliderNumber(borderBody,"cardTintPercent","Подкраска активной карточки",0,40,"%");
  AddSliderNumber(borderBody,"highlightPercent","Ореол свечения вокруг карточки",0,40,"%");
  effectsTabPanel.Children.Add(CategoryCard("Границы и выделение при наведении","Как подсвечивается сектор, на который вы навели курсор.",borderBody));

  // Category 3: Элементы современного Runtime
  var modernBody=new StackPanel();
  AddSwitch(modernBody,"dialEnabled","Орбитальный циферблат и направляющие лучи");
  AddSwitch(modernBody,"coneEnabled","Конус подсветки в сторону сектора");
  AddSwitch(modernBody,"ringNodeEnabled","Светящаяся точка на кольце циферблата");
  AddSwitch(modernBody,"iconBadge","Квадратная подложка под иконками");
  AddSwitch(modernBody,"hubGlow","Мягкое свечение центрального хаба");
  modernEffectsCard=CategoryCard("Элементы современного Runtime","Дополнительные детали стиля «Современный Orbinexis».",modernBody);
  effectsTabPanel.Children.Add(modernEffectsCard);

  // Category 4: Линия выбора
  var lineBody=new StackPanel();
  AddChoice(lineBody,"lineEnabled","Показывать линию выбора",Toggles,boolean:true);
  AddSliderNumber(lineBody,"lineWidth","Толщина линии",1,16," px");
  AddPercent255Slider(lineBody,"lineAlpha","Непрозрачность линии");
  AddText(lineBody,"lineColor","Цвет линии",ParseColor);
  AddChoice(lineBody,"lineGlow","Свечение линии",Toggles,boolean:true);
  AddChoice(lineBody,"lineSmooth","Сглаживание линии",Toggles,boolean:true);
  effectsTabPanel.Children.Add(CategoryCard("Линия от центра к сектору","Соединительный луч между центром и выбранным сектором.",lineBody));

  sectionTabs.Items.Add(new TabItem{Header="Эффекты и границы",Content=MakeScroll(effectsTabPanel,"Эффекты и границы")});

  // ==================== TAB 3: Размеры и угол ====================
  var geoTabPanel=new StackPanel{Margin=new Thickness(2,4,8,10)};
  var geoBody=new StackPanel();
  geoMenuTitle=new TextBlock{FontSize=13,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,4)};
  geoBody.Children.Add(geoMenuTitle);
  var geoNote=new TextBlock{Text="Размеры и угол применяются к выбранному вверху меню предпросмотра и сразу отображаются справа.",FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,10)};
  geoNote.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  geoBody.Children.Add(geoNote);

  AddGeoSlider(geoBody,"radius","Радиус центра",6,350,40," px");
  AddGeoSlider(geoBody,"thickness","Толщина кольца",0,100,10," px");
  AddGeoSlider(geoBody,"labelRadius","Расстояние от кольца до карточек",0,500,80," px");
  geoRingsHint=new TextBlock{Text="При включённых кольцах расстояния задаются в разделе «Кольца».",FontSize=11.5,TextWrapping=TextWrapping.Wrap,Visibility=Visibility.Collapsed,Margin=new Thickness(0,0,0,8)};
  geoRingsHint.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  geoBody.Children.Add(geoRingsHint);
  AddGeoSlider(geoBody,"pieAngle","Поворот, градусы",-360,360,0,"°");

  var anglePresets=new WrapPanel{Margin=new Thickness(0,6,0,14)};
  foreach(int deg in new[]{0,45,90,180,225}) {
   int d=deg;
   var b=new Button{Content=d+"°",Padding=new Thickness(10,4,10,4),MinHeight=28,Margin=new Thickness(0,0,6,4),FontSize=12};
   b.Click+=(_,_)=>SetGeometryField("pieAngle",d,fromSlider:true);
   anglePresets.Children.Add(b);
  }
  geoBody.Children.Add(anglePresets);

  // Bordered Reset Geometry button (clear contour!)
  var resetGeoBtn=new Button{Content="Сбросить размеры меню",HorizontalAlignment=HorizontalAlignment.Left,Padding=new Thickness(14,7,14,7)};
  resetGeoBtn.SetResourceReference(BorderBrushProperty,"OrbitControlStroke");
  resetGeoBtn.BorderThickness=new Thickness(1);
  resetGeoBtn.Click+=(_,_)=>{
   if(ActiveMenu==null)return;
   ActiveMenu.Menu["radius"]=22;ActiveMenu.Menu["thickness"]=10;ActiveMenu.Menu["labelRadius"]=86;ActiveMenu.Menu["pieAngle"]=0;
   Refresh();
  };
  geoBody.Children.Add(resetGeoBtn);
  geoTabPanel.Children.Add(CategoryCard("Геометрия радиального меню",null,geoBody));

  sectionTabs.Items.Add(new TabItem{Header="Размеры и угол",Content=MakeScroll(geoTabPanel,"Размеры и угол меню")});
  sectionTabs.SelectedIndex=Math.Clamp(initialTab,0,2);

  // ==================== RIGHT LIVE PREVIEW PANEL ====================
  var previewPanel=new DockPanel();
  var previewSurface=Surface(previewPanel);previewSurface.ClipToBounds=true;Grid.SetColumn(previewSurface,2);content.Children.Add(previewSurface);
  var previewHead=new DockPanel{Margin=new Thickness(14,10,14,10)};
  DockPanel.SetDock(previewHead,Dock.Top);

  var bgSwitch=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  DockPanel.SetDock(bgSwitch,Dock.Right);
  var bgButtons=new Dictionary<string,Button>();
  void SelectBackdrop(string mode) {
   previewBackdrop=mode;
   foreach(var (k,b) in bgButtons)b.Tag=k==mode?"Active":null;
   preview.Background=mode switch {
    "light"=>StudioTheme.Brush("#DDE4F0"),
    "wallpaper"=>CreateWallpaperBrush(),
    _=>StudioTheme.DotGrid()
   };
  }
  foreach(var (k,lbl) in new[]{("dark","Тёмный"),("light","Светлый"),("wallpaper","Обои")}) {
   string key=k;
   var b=new Button{Content=lbl,Padding=new Thickness(8,3,8,3),MinHeight=26,FontSize=11.5};
   b.SetResourceReference(StyleProperty,"OrbitSegmentedButton");
   b.Click+=(_,_)=>SelectBackdrop(key);
   bgButtons[key]=b;
   bgSwitch.Children.Add(b);
  }
  previewHead.Children.Add(bgSwitch);

  var previewHeadLeft=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  previewHeadLeft.Children.Add(Heading("Предпросмотр Runtime",16));
  var stylePill=new Border{CornerRadius=new CornerRadius(6),Padding=new Thickness(8,2,8,2),Margin=new Thickness(8,0,10,0),VerticalAlignment=VerticalAlignment.Center,Child=previewStyleBadge};
  stylePill.SetResourceReference(Border.BackgroundProperty,"OrbitControl");
  previewStyleBadge.SetResourceReference(TextBlock.ForegroundProperty,"OrbitFocus");
  previewHeadLeft.Children.Add(stylePill);
  previewHead.Children.Add(previewHeadLeft);
  previewPanel.Children.Add(previewHead);

  var previewFoot=new StackPanel{Margin=new Thickness(14,8,14,10)};
  previewContext.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  previewFoot.Children.Add(previewContext);
  var previewHint=new TextBlock{Text="Наведите на любой сектор, чтобы увидеть стекло, свечение, конус и границы. Включите «Обои», чтобы оценить прозрачность.",FontSize=11.5,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,2,0,0),Opacity=0.80};
  previewHint.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  previewFoot.Children.Add(previewHint);
  DockPanel.SetDock(previewFoot,Dock.Bottom);previewPanel.Children.Add(previewFoot);
  previewPanel.Children.Add(preview);
  SelectBackdrop("dark");

  // Initialize context & events
  updating=true;
  profiles.ItemsSource=ProfileItems.Select((item,index)=>new Choice(index.ToString(),ProfileName(item))).ToList();
  profileIndex=ProfileItems.Count>0?Math.Clamp(initialProfile,0,ProfileItems.Count-1):0;
  if(ProfileItems.Count>0)profiles.SelectedIndex=profileIndex;
  activeScope=initialScope;scope.SelectedIndex=(int)activeScope;
  LoadMenus(initialMenu?.Menu==null?null:DraftMenu(initialMenu.Menu));
  updating=false;
  scope.SelectionChanged+=(_,_)=>SelectContext();
  profiles.SelectionChanged+=(_,_)=>SelectContext();
  menus.SelectionChanged+=(_,_)=>SelectContext();
  preview.MenuChanged+=menu=>{
   if(menus.Items.Cast<PreviewMenu>().FirstOrDefault(candidate=>ReferenceEquals(candidate.Choice.Menu,menu)) is {} choice)
    menus.SelectedItem=choice;
  };
  apply.Click+=(_,_)=>Apply();
  Refresh();
 }

 static Border BuildCardStyleMiniPreview(string code) {
  var box=new Border{Width=28,Height=22,CornerRadius=new CornerRadius(6),Margin=new Thickness(0,0,9,0),VerticalAlignment=VerticalAlignment.Center,BorderThickness=new Thickness(1.2)};
  if(code=="glass") {
   box.Background=new LinearGradientBrush(Color.FromArgb(140,210,220,255),Color.FromArgb(60,90,115,190),65);
   box.BorderBrush=new LinearGradientBrush(Color.FromArgb(220,255,255,255),Color.FromArgb(90,180,200,255),45);
  } else if(code=="tinted") {
   box.Background=new LinearGradientBrush(Color.FromRgb(125,112,235),Color.FromRgb(82,72,185),90);
   box.BorderBrush=StudioTheme.Brush("#C4B8FF");
  } else if(code=="transparent") {
   box.Background=new SolidColorBrush(Color.FromArgb(30,140,145,245));
   box.BorderBrush=StudioTheme.Brush("#9D9FF4");
  } else {
   box.Background=StudioTheme.Brush("#20242A");
   box.BorderBrush=StudioTheme.Brush("#555D70");
  }
  return box;
 }

 static Brush CreateWallpaperBrush() {
  var group=new DrawingGroup();
  var bg=new LinearGradientBrush(Color.FromRgb(20,30,72),Color.FromRgb(48,32,92),35);
  group.Children.Add(new GeometryDrawing(bg,null,new RectangleGeometry(new Rect(0,0,400,400))));
  group.Children.Add(new GeometryDrawing(new RadialGradientBrush(Color.FromArgb(160,98,136,255),Color.FromArgb(0,98,136,255)),null,new EllipseGeometry(new Point(110,120),150,110)));
  group.Children.Add(new GeometryDrawing(new RadialGradientBrush(Color.FromArgb(150,82,216,196),Color.FromArgb(0,82,216,196)),null,new EllipseGeometry(new Point(310,285),165,120)));
  group.Children.Add(new GeometryDrawing(new RadialGradientBrush(Color.FromArgb(130,228,122,190),Color.FromArgb(0,228,122,190)),null,new EllipseGeometry(new Point(290,90),120,100)));
  var b=new DrawingBrush(group){Stretch=Stretch.UniformToFill,Viewbox=new Rect(0,0,400,400),ViewboxUnits=BrushMappingMode.Absolute};
  b.Freeze();return b;
 }

 static Border CategoryCard(string title,string subtitle,UIElement body) {
  var stack=new StackPanel();
  stack.Children.Add(new TextBlock{Text=title,FontSize=13.5,FontWeight=FontWeights.SemiBold});
  if(!string.IsNullOrWhiteSpace(subtitle)) {
   var sub=new TextBlock{Text=subtitle,FontSize=11.5,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,2,0,6)};
   sub.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
   stack.Children.Add(sub);
  } else {
   if(body is FrameworkElement fe)fe.Margin=new Thickness(fe.Margin.Left,fe.Margin.Top+4,fe.Margin.Right,fe.Margin.Bottom);
  }
  stack.Children.Add(body);
  var card=new Border{
   Child=stack,CornerRadius=new CornerRadius(10),BorderThickness=new Thickness(1),
   Padding=new Thickness(12,10,12,10),Margin=new Thickness(0,0,0,10)
  };
  card.SetResourceReference(Border.BackgroundProperty,"OrbitCanvas");
  card.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  return card;
 }

 ScrollViewer MakeScroll(UIElement content,string name) {
  var scroll=new ScrollViewer{Content=content,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
  if(TryFindResource("OrbitVerticalScrollBar") is Style sbStyle)scroll.Resources.Add(typeof(ScrollBar),sbStyle);
  AutomationProperties.SetName(scroll,name);
  return scroll;
 }

 void SelectCardStyle(string code) {
  var options=Local(true);
  if(options==null)return;
  options["cardStyle"]=JsonValue.Create(code);
  // Pick a pleasing default transparency when switching into Glass (like Glass Dock!) if still fully opaque.
  if(code=="glass") {
   var cur=MenuAppearance.Resolve(draft,ActiveMenu?.Menu??emptyMenu,true,ActiveProfile);
   if(cur.FillAlpha>=225) {
    options["fillAlpha"]=JsonValue.Create(140);
    options["selectedFillAlpha"]=JsonValue.Create(165);
   }
  } else if(code=="classic") {
   if(options["fillAlpha"] is JsonValue v&&v.TryGetValue<int>(out int a)&&a==140) {
    options.Remove("fillAlpha");options.Remove("selectedFillAlpha");
   }
  }
  errors.Remove("cardStyle");
  Refresh();
 }

 void SelectContext() {
  if(updating)return;
  updating=true;
  try {
   if(errors.Count>0) {
    scope.SelectedIndex=(int)activeScope;profiles.SelectedIndex=profileIndex;menus.SelectedIndex=menuIndex;
    error.Text="Исправьте значение или сбросьте строку перед сменой уровня.";
    return;
   }
   activeScope=(Scope)scope.SelectedIndex;
   if(profiles.SelectedIndex>=0&&profiles.SelectedIndex!=profileIndex) {
    var previous=ActiveMenu?.Menu;
    profileIndex=profiles.SelectedIndex;
    LoadMenus(previous);
   }
   menuIndex=menus.SelectedIndex;
  } finally {updating=false;}
  Refresh();
 }

 void LoadMenus(JsonObject selected) {
  if(ProfileItems.Count==0){menus.ItemsSource=Array.Empty<PreviewMenu>();menus.IsEnabled=false;return;}
  var choices=ProfileRules.RuntimeKeySources(ProfileItems,profileIndex).SelectMany(key=>MenuNavigator.ForKey(key.AsObject(),ProfileName(ActiveProfile)))
   .Select(menu=>new PreviewMenu(menu,menu.KeyName+" / "+menu.Name+(ProfileRules.Enabled(menu.Key)?"":" · выключено"))).ToList();
  menus.ItemsSource=choices;menus.IsEnabled=choices.Count>0;
  menuIndex=choices.FindIndex(choice=>ReferenceEquals(choice.Choice.Menu,selected));
  if(menuIndex<0&&choices.Count>0)menuIndex=0;
  menus.SelectedIndex=menuIndex;
 }

 JsonObject DraftMenu(JsonObject original) {
  if(original?.Parent?.Parent is not JsonObject localKey||localKey.Parent?.Parent is not JsonObject localProfile)return null;
  int p=SettingsDocument.Array(source,"appProfiles").IndexOf(localProfile);
  if(p<0||p>=ProfileItems.Count)return null;
  int k=SettingsDocument.Array(localProfile,"pieKeys").IndexOf(localKey);
  int m=SettingsDocument.Array(localKey,"pieMenus").IndexOf(original);
  if(k<0||m<0)return null;
  var draftKeys=ProfileItems[p]?["pieKeys"] as JsonArray;
  var draftMenus=draftKeys?[k]?["pieMenus"] as JsonArray;
  return draftMenus?[m] as JsonObject;
 }

 (JsonObject Parent,string Property) Target(bool ensure) {
  if(activeScope==Scope.Project)return (draft["global"] as JsonObject,"modernAppearance");
  if(activeScope==Scope.Menu)return (ActiveMenu?.Menu,"studioStyle");
  if(ensure&&ActiveProfile!=null)ActiveProfile["studioProfile"]??=new JsonObject();
  return (ActiveProfile?["studioProfile"] as JsonObject,"menuAppearance");
 }

 JsonObject Local(bool ensure=false) {
  var target=Target(ensure);
  if(target.Parent==null)return null;
  if(ensure)target.Parent[target.Property]??=new JsonObject();
  return target.Parent[target.Property] as JsonObject;
 }

 bool IsOwn(JsonObject options,string key)=>options?[key]!=null||key=="highlightPercent"&&options?["selectedAlpha"]!=null;

 void SetField(string key,JsonNode value,bool fromSlider=false) {
  var options=Local(true);
  if(options==null)return;
  if(key=="highlightPercent")options.Remove("selectedAlpha");
  options[key]=value;
  if(key=="runtimeStyle"&&activeScope==Scope.Project) {
   options["enabled"]=value?.ToString()!="autohotpie";
  }
  errors.Remove(key);
  Refresh(fromSlider?null:key);
 }

 void ResetField(string key) {
  var options=Local();
  options?.Remove(key);
  if(key=="highlightPercent")options?.Remove("selectedAlpha");
  if(options is {Count:0}) {
   var target=Target(false);
   target.Parent?.Remove(target.Property);
  }
  errors.Remove(key);
  Refresh();
 }

 void SetGeometryField(string key,double value,bool fromSlider=false) {
  var menu=ActiveMenu?.Menu;
  if(menu==null)return;
  menu[key]=Math.Round(value,1);
  errors.Remove("geo:"+key);
  Refresh(fromSlider?null:"geo:"+key);
 }

 static string RgbaHex(JsonNode value,string fallback)=>
  value is JsonArray a&&a.Count>=3&&a.Take(3).All(n=>n is JsonValue v&&v.TryGetValue<int>(out int c)&&c>=0&&c<=255)
   ?"#"+string.Concat(a.Take(3).Select(n=>n.GetValue<int>().ToString("X2"))):fallback;

 void Refresh(string editing=null) {
  updating=true;
  try {
   var item=ActiveMenu;
   var menu=item?.Menu??emptyMenu;
   // Effective preview colors of the currently chosen menu (always reflects actual selected preview menu!)
   var effectiveMenu=MenuAppearance.ResolveWithSources(draft,menu,ActiveProfile,true,true);
   var level=MenuAppearance.ResolveWithSources(draft,menu,ActiveProfile,activeScope!=Scope.Project,activeScope==Scope.Menu);
   var local=Local();
   var colors=level.Colors;
   var effColors=effectiveMenu.Colors;

   // Update the "Из меню" preset dot dynamically to the currently previewed menu's actual colors!
   if(paletteDots.TryGetValue("original",out var origDot)) {
    string origBg=RgbaHex(menu["backgroundColor"],"#232323");
    string origAcc=RgbaHex(menu["selectionColor"],"#93E803");
    origDot.Swatch.Background=StudioTheme.Brush(origBg);
    origDot.Swatch.BorderBrush=StudioTheme.Brush(origAcc);
    origDot.Dot.Fill=StudioTheme.Brush(origAcc);
   }
   activeBgDot.Background=StudioTheme.Brush(effColors.Background);
   activeAccentDot.Background=StudioTheme.Brush(effColors.Accent);
   string effPaletteName=PalettePresets.FirstOrDefault(p=>p.Code==effectiveMenu.Palette)?.Name??effectiveMenu.Palette;
   activePaletteSummary.Text=$"Сейчас в меню: {effPaletteName} · акцент {effColors.Accent} · фон {effColors.Background}";

   var values=new Dictionary<string,string> {
    ["runtimeStyle"]=colors.RuntimeStyle,
    ["cardStyle"]=colors.CardStyle,
    ["palette"]=level.Palette,["widgetStyle"]=level.Shape,
    ["background"]=colors.Background,["text"]=colors.Text,["accent"]=colors.Accent,
    ["borderStyle"]=colors.BorderStyle,["borderWidth"]=colors.BorderWidth.ToString(CultureInfo.InvariantCulture),
    ["cardTintPercent"]=colors.CardTintPercent.ToString(CultureInfo.InvariantCulture),
    ["dialEnabled"]=Flag(colors.DialEnabled),["coneEnabled"]=Flag(colors.ConeEnabled),
    ["ringNodeEnabled"]=Flag(colors.RingNodeEnabled),["iconBadge"]=Flag(colors.IconBadge),
    ["hubGlow"]=Flag(colors.HubGlow),
    ["highlightPercent"]=Math.Round(colors.HighlightPercent).ToString(CultureInfo.InvariantCulture),
    ["fillAlpha"]=colors.FillAlpha.ToString(CultureInfo.InvariantCulture),
    ["selectedFillAlpha"]=colors.SelectedFillAlpha.ToString(CultureInfo.InvariantCulture),
    ["lineEnabled"]=Flag(colors.LineEnabled),["lineColor"]=colors.LineColor,
    ["lineAlpha"]=colors.LineAlpha.ToString(CultureInfo.InvariantCulture),
    ["lineWidth"]=colors.LineWidth.ToString(CultureInfo.InvariantCulture),
    ["lineGlow"]=Flag(colors.LineGlow),["lineSmooth"]=Flag(colors.LineSmooth)
   };

   bool canEditScope=activeScope!=Scope.Menu||item!=null;
   foreach(var (code,btn) in runtimeCards) {
    bool active=code==colors.RuntimeStyle;
    btn.IsEnabled=canEditScope;
    btn.SetResourceReference(BackgroundProperty,active?"OrbitSelection":"OrbitSurface");
    btn.SetResourceReference(BorderBrushProperty,active?"OrbitAccent":"OrbitStroke");
    btn.BorderThickness=new Thickness(active?1.6:1);
   }
   foreach(var (code,btn) in cardStyleCards) {
    bool active=code==colors.CardStyle;
    btn.IsEnabled=canEditScope&&colors.RuntimeStyle!="autohotpie";
    btn.SetResourceReference(BackgroundProperty,active?"OrbitSelection":"OrbitSurface");
    btn.SetResourceReference(BorderBrushProperty,active?"OrbitAccent":"OrbitStroke");
    btn.BorderThickness=new Thickness(active?1.6:1);
   }
   // Highlight the actual resolved palette of the previewed menu when viewing Menu scope or matching colors
   string shownPalette=activeScope==Scope.Menu?effectiveMenu.Palette:level.Palette;
   foreach(var (code,btn) in paletteChips) {
    bool active=code==shownPalette;
    btn.IsEnabled=canEditScope;
    btn.SetResourceReference(BackgroundProperty,active?"OrbitSelection":"OrbitSurface");
    btn.SetResourceReference(BorderBrushProperty,active?"OrbitAccent":"OrbitStroke");
    btn.BorderThickness=new Thickness(active?1.5:1);
   }
   foreach(var (code,btn) in shapeButtons) {
    bool active=code==level.Shape;
    btn.IsEnabled=canEditScope;
    btn.SetResourceReference(BackgroundProperty,active?"OrbitSelection":"OrbitSurface");
    btn.SetResourceReference(BorderBrushProperty,active?"OrbitAccent":"OrbitStroke");
   }
   bool isModern=colors.RuntimeStyle=="modern";
   if(modernEffectsCard!=null)modernEffectsCard.Opacity=isModern?1.0:0.55;
   foreach(var (code,btn) in borderButtons) {
    bool active=code==colors.BorderStyle;
    btn.IsEnabled=canEditScope&&isModern;
    btn.SetResourceReference(BackgroundProperty,active?"OrbitSelection":"OrbitSurface");
    btn.SetResourceReference(BorderBrushProperty,active?"OrbitAccent":"OrbitStroke");
   }

   foreach(var (key,row) in rows) {
    bool projectColor=activeScope==Scope.Project&&level.Palette=="custom";
    bool visible=key is not ("background" or "text")||projectColor;
    bool modernOnly=key is "borderWidth" or "cardTintPercent" or "dialEnabled" or "coneEnabled" or "ringNodeEnabled" or "iconBadge" or "hubGlow";
    bool editable=canEditScope&&(key!="accent"||activeScope!=Scope.Project||projectColor)&&(!modernOnly||isModern);
    bool own=IsOwn(local,key)&&editable;
    row.Container.Visibility=visible?Visibility.Visible:Visibility.Collapsed;
    row.Input.IsEnabled=editable;
    if(row.Slider!=null)row.Slider.IsEnabled=editable;
    StudioTheme.SetHasFieldError(row.Input,errors.ContainsKey(key));
    row.Reset.IsEnabled=editable&&(own||errors.ContainsKey(key));
    if(key!=editing&&!errors.ContainsKey(key)&&values.TryGetValue(key,out string val)) {
     if(row.IsPercent255&&int.TryParse(val,NumberStyles.Integer,CultureInfo.InvariantCulture,out int raw255)) {
      int pct=(int)Math.Round(raw255*100.0/255.0);
      if(row.Input is TextBox tb)tb.Text=pct.ToString(CultureInfo.InvariantCulture);
      if(row.Slider!=null)row.Slider.Value=Math.Clamp(pct,row.Slider.Minimum,row.Slider.Maximum);
     } else {
      if(row.Input is TextBox text)text.Text=val;
      else if(row.Input is ComboBox cb)cb.SelectedValue=val;
      else if(row.Input is CheckBox chk)chk.IsChecked=val=="true";
      if(row.Slider!=null&&double.TryParse(val,NumberStyles.Float,CultureInfo.InvariantCulture,out double num))
       row.Slider.Value=Math.Clamp(num,row.Slider.Minimum,row.Slider.Maximum);
     }
    }
    string displayVal=values.TryGetValue(key,out string dv)?dv:"";
    if(row.IsPercent255&&int.TryParse(displayVal,NumberStyles.Integer,CultureInfo.InvariantCulture,out int d255))
     displayVal=(int)Math.Round(d255*100.0/255.0)+"%";
    else if(key is "highlightPercent" or "cardTintPercent")displayVal+="%";
    else if(key is "borderWidth" or "lineWidth")displayVal+=" px";
    else if(row.Input is CheckBox)displayVal=displayVal=="true"?"Включено":"Выключено";
    if(row.Swatch!=null&&values.TryGetValue(key,out string hex)&&MenuAppearance.Color(hex))row.Swatch.Background=StudioTheme.Brush(hex);
    if(row.Input is ComboBox picker&&picker.SelectedItem is Choice choice)displayVal=choice.Name;
    string srcText=level.Sources.TryGetValue(key,out var s)?s:"Из стиля Runtime";
    row.Source.Text=displayVal+" · "+(own?"Задано здесь":srcText);
    row.Source.SetResourceReference(TextBlock.ForegroundProperty,own?"OrbitFocus":"OrbitMuted");
   }

   // Sync Geometry controls (updates BOTH slider AND numeric TextBox live!)
   bool hasMenu=item!=null;
   bool ringsOn=hasMenu&&Phase6Features.RingsEnabled(menu);
   geoMenuTitle.Text=hasMenu?$"Меню: {item.KeyName} / {item.Name}":"Нет выбранного меню";
   geoRingsHint.Visibility=ringsOn?Visibility.Visible:Visibility.Collapsed;
   var geoDefaults=new Dictionary<string,double>{["radius"]=40,["thickness"]=10,["labelRadius"]=80,["pieAngle"]=0};
   foreach(var (gKey,ctrl) in geoControls) {
    bool enabled=hasMenu&&!(gKey=="labelRadius"&&ringsOn);
    ctrl.Slider.IsEnabled=ctrl.Input.IsEnabled=enabled;
    if(!hasMenu)continue;
    double val=ReadGeo(menu,gKey,geoDefaults[gKey]);
    if(editing!="geo:"+gKey&&!errors.ContainsKey("geo:"+gKey)) {
     ctrl.Input.Text=val.ToString("0.#",CultureInfo.CurrentCulture);
     ctrl.Slider.Value=Math.Clamp(val,ctrl.Slider.Minimum,ctrl.Slider.Maximum);
    }
    ctrl.Readout.Text=gKey=="pieAngle"?$"{val:0.#}°":$"{val:0.#} px";
   }

   var owner=item?.Key?.Parent?.Parent;
   context.Text=activeScope switch {
    Scope.Project=>"Значения по умолчанию для всего проекта.",
    Scope.Profile=>"Переопределения профиля «"+ProfileName(ActiveProfile)+"».",
    _ when item==null=>"У этого профиля нет меню для редактирования.",
    _ when !ReferenceEquals(owner,ActiveProfile)=>"Исходное меню профиля «"+ProfileName(owner)+"». Правка применяется во всех наследующих профилях.",
    _=>"Переопределения выбранного меню."
   };
   previewStyleBadge.Text=effColors.RuntimeStyle switch {
    "classic"=>"Классический",
    "autohotpie"=>"AutoHotPie",
    _=>"Современный"
   };
   previewContext.Text=item==null?"У этого профиля нет меню для предпросмотра.":
    $"Действующее оформление · {ProfileName(ActiveProfile)} / {item.Name} · {effPaletteName} ({effColors.Accent})";
   preview.Show(draft,item?.Key,item?.Menu,directory,ActiveProfile,showSelection:true);
   apply.IsEnabled=errors.Count==0;
   error.Text=errors.Values.FirstOrDefault()??"";
  } finally {updating=false;}
 }

 static double ReadGeo(JsonObject menu,string key,double fallback) {
  if(menu?[key] is not JsonValue value)return fallback;
  if(value.TryGetValue<double>(out double number)&&double.IsFinite(number))return number;
  return value.TryGetValue<int>(out int integer)?integer:fallback;
 }

 void Apply() {
  if(errors.Count>0)return;
  try {MenuAppearance.Validate(draft);}
  catch(InvalidDataException exception){error.Text=exception.Message;return;}
  Changed=CopyValue(source["global"].AsObject(),draft["global"].AsObject(),"modernAppearance");
  var originals=SettingsDocument.Array(source,"appProfiles");
  for(int p=0;p<ProfileItems.Count;p++) {
   var original=originals[p].AsObject();
   var profile=ProfileItems[p];
   var metadata=profile["studioProfile"] as JsonObject;
   var previous=original["studioProfile"] as JsonObject;
   if(!JsonNode.DeepEquals(previous?["menuAppearance"],metadata?["menuAppearance"])) {
    original["studioProfile"]??=new JsonObject();
    Changed|=CopyValue(original["studioProfile"].AsObject(),metadata,"menuAppearance");
   }
   var keys=SettingsDocument.Array(profile,"pieKeys");
   for(int k=0;k<keys.Count;k++) {
    var draftMenus=SettingsDocument.Array(keys[k],"pieMenus");
    for(int m=0;m<draftMenus.Count;m++) {
     var origMenu=original["pieKeys"][k]["pieMenus"][m].AsObject();
     var draftMenu=draftMenus[m].AsObject();
     Changed|=CopyValue(origMenu,draftMenu,"studioStyle");
     foreach(string gKey in new[]{"radius","thickness","labelRadius","pieAngle"})
      Changed|=CopyValue(origMenu,draftMenu,gKey);
    }
   }
  }
  StudioModalHost.Close(this,true);
 }

 internal static bool CopyValue(JsonObject target,JsonObject from,string property) {
  var value=from?[property];
  if(JsonNode.DeepEquals(target[property],value))return false;
  if(value==null)target.Remove(property);else target[property]=value.DeepClone();
  return true;
 }

 void AddText(Panel panel,string key,string title,Func<string,JsonNode> parse) {
  var input=new TextBox{VerticalContentAlignment=VerticalAlignment.Center};
  AddRow(panel,key,title,input,key is "background" or "text" or "accent" or "lineColor");
  input.TextChanged+=(_,_)=>{
   if(updating)return;
   try {SetField(key,parse(input.Text.Trim()));}
   catch(FormatException exception) {
    errors[key]=title+". "+exception.Message;
    StudioTheme.SetHasFieldError(input,true);
    rows[key].Reset.IsEnabled=true;apply.IsEnabled=false;error.Text=errors[key];
   }
  };
 }

 void AddPercent255Slider(Panel panel,string key,string title) {
  var holder=new StackPanel{Margin=new Thickness(0,4,0,4)};
  var head=new DockPanel();
  var reset=MakeResetButton(key,title);
  DockPanel.SetDock(reset,Dock.Right);head.Children.Add(reset);
  var pctLbl=new TextBlock{Text="%",FontSize=12,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(3,0,4,0)};
  pctLbl.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  DockPanel.SetDock(pctLbl,Dock.Right);head.Children.Add(pctLbl);
  var input=new TextBox{Width=56,MinHeight=28,Padding=new Thickness(4,2,4,2),TextAlignment=TextAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center,Margin=new Thickness(8,0,0,0)};
  AutomationProperties.SetName(input,title);
  DockPanel.SetDock(input,Dock.Right);head.Children.Add(input);
  var labels=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
  labels.Children.Add(new TextBlock{Text=title,FontWeight=FontWeights.SemiBold,FontSize=12.5,TextWrapping=TextWrapping.Wrap});
  var sourceText=new TextBlock{FontSize=11,TextWrapping=TextWrapping.Wrap};
  AutomationProperties.SetName(sourceText,"Источник: "+title);
  labels.Children.Add(sourceText);head.Children.Add(labels);
  holder.Children.Add(head);

  var slider=new Slider{Minimum=0,Maximum=100,TickFrequency=1,IsSnapToTickEnabled=true,Margin=new Thickness(0,2,0,0)};
  AutomationProperties.SetName(slider,title+" (ползунок)");
  holder.Children.Add(slider);

  slider.ValueChanged+=(_,_)=>{
   if(updating)return;
   int raw=(int)Math.Clamp(Math.Round(slider.Value*255.0/100.0),0,255);
   SetField(key,JsonValue.Create(raw),fromSlider:true);
  };
  input.TextChanged+=(_,_)=>{
   if(updating)return;
   if(!int.TryParse(input.Text.Trim(),NumberStyles.Integer,CultureInfo.InvariantCulture,out int pct)||pct<0||pct>100) {
    errors[key]=title+". Введите число от 0 до 100.";
    StudioTheme.SetHasFieldError(input,true);
    rows[key].Reset.IsEnabled=true;apply.IsEnabled=false;error.Text=errors[key];
    return;
   }
   int raw=(int)Math.Clamp(Math.Round(pct*255.0/100.0),0,255);
   SetField(key,JsonValue.Create(raw),fromSlider:false);
  };
  panel.Children.Add(holder);
  rows.Add(key,new Row(holder,input,sourceText,reset,null,slider,IsPercent255:true));
 }

 void AddSliderNumber(Panel panel,string key,string title,int min,int max,string unit) {
  var holder=new StackPanel{Margin=new Thickness(0,4,0,4)};
  var head=new DockPanel();
  var reset=MakeResetButton(key,title);
  DockPanel.SetDock(reset,Dock.Right);head.Children.Add(reset);
  var input=new TextBox{Width=60,MinHeight=28,Padding=new Thickness(4,2,4,2),TextAlignment=TextAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center,Margin=new Thickness(8,0,4,0)};
  AutomationProperties.SetName(input,title);
  DockPanel.SetDock(input,Dock.Right);head.Children.Add(input);
  var labels=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
  labels.Children.Add(new TextBlock{Text=title,FontWeight=FontWeights.SemiBold,FontSize=12.5,TextWrapping=TextWrapping.Wrap});
  var sourceText=new TextBlock{FontSize=11,TextWrapping=TextWrapping.Wrap};
  AutomationProperties.SetName(sourceText,"Источник: "+title);
  labels.Children.Add(sourceText);head.Children.Add(labels);
  holder.Children.Add(head);

  var slider=new Slider{Minimum=min,Maximum=max,TickFrequency=1,IsSnapToTickEnabled=true,Margin=new Thickness(0,2,0,0)};
  AutomationProperties.SetName(slider,title+" (ползунок)");
  holder.Children.Add(slider);

  slider.ValueChanged+=(_,_)=>{
   if(updating)return;
   int v=(int)Math.Round(slider.Value);
   SetField(key,JsonValue.Create(v),fromSlider:true);
  };
  input.TextChanged+=(_,_)=>{
   if(updating)return;
   try {
    var parsed=ParseNumber(input.Text.Trim(),min,max);
    SetField(key,parsed,fromSlider:false);
   } catch(FormatException exception) {
    errors[key]=title+". "+exception.Message;
    StudioTheme.SetHasFieldError(input,true);
    rows[key].Reset.IsEnabled=true;apply.IsEnabled=false;error.Text=errors[key];
   }
  };
  panel.Children.Add(holder);
  rows.Add(key,new Row(holder,input,sourceText,reset,null,slider));
 }

 void AddSwitch(Panel panel,string key,string title) {
  var row=new DockPanel{Margin=new Thickness(0,1,0,1)};
  var reset=MakeResetButton(key,title);
  DockPanel.SetDock(reset,Dock.Right);row.Children.Add(reset);
  var toggle=new CheckBox{MinHeight=40,Padding=new Thickness(8,4,8,4),Margin=new Thickness(0)};
  StudioTheme.UseSwitch(toggle);
  AutomationProperties.SetName(toggle,title);
  var labels=new StackPanel();
  labels.Children.Add(new TextBlock{Text=title,FontWeight=FontWeights.SemiBold,FontSize=12.5,TextWrapping=TextWrapping.Wrap});
  var sourceText=new TextBlock{FontSize=11,TextWrapping=TextWrapping.Wrap};
  AutomationProperties.SetName(sourceText,"Источник: "+title);
  labels.Children.Add(sourceText);
  toggle.Content=labels;
  toggle.Checked+=(_,_)=>{if(!updating)SetField(key,JsonValue.Create(true));};
  toggle.Unchecked+=(_,_)=>{if(!updating)SetField(key,JsonValue.Create(false));};
  row.Children.Add(toggle);
  panel.Children.Add(row);
  rows.Add(key,new Row(row,toggle,sourceText,reset,null));
 }

 void AddChoice(Panel panel,string key,string title,Choice[] choices,bool boolean=false) {
  var input=new ComboBox{ItemsSource=choices,DisplayMemberPath="Name",SelectedValuePath="Code"};
  AddRow(panel,key,title,input);
  input.SelectionChanged+=(_,_)=>{
   if(updating||input.SelectedValue is not string value)return;
   SetField(key,boolean?JsonValue.Create(value=="true"):JsonValue.Create(value));
  };
 }

 void AddGeoSlider(Panel panel,string key,string title,double min,double max,double fallback,string unit) {
  var card=new StackPanel{Margin=new Thickness(0,6,0,6)};
  var head=new DockPanel();
  var input=new TextBox{Width=74,MinHeight=30,Padding=new Thickness(6,3,6,3),TextAlignment=TextAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center,Margin=new Thickness(8,0,0,0)};
  AutomationProperties.SetName(input,title);
  DockPanel.SetDock(input,Dock.Right);head.Children.Add(input);
  var readout=new TextBlock{FontSize=12,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(8,0,0,0)};
  readout.SetResourceReference(TextBlock.ForegroundProperty,"OrbitFocus");
  DockPanel.SetDock(readout,Dock.Right);head.Children.Add(readout);
  head.Children.Add(new TextBlock{Text=title,FontWeight=FontWeights.SemiBold,FontSize=13,VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap});
  card.Children.Add(head);

  var slider=new Slider{Minimum=min,Maximum=max,TickFrequency=1,IsSnapToTickEnabled=true,Margin=new Thickness(0,3,0,0)};
  AutomationProperties.SetName(slider,title+" (ползунок)");
  card.Children.Add(slider);

  slider.ValueChanged+=(_,_)=>{
   if(updating)return;
   SetGeometryField(key,Math.Round(slider.Value),fromSlider:true);
  };
  input.TextChanged+=(_,_)=>{
   if(updating)return;
   if(!double.TryParse(input.Text.Trim(),NumberStyles.Float,CultureInfo.CurrentCulture,out double val)||!double.IsFinite(val)||val<min||val>max) {
    errors["geo:"+key]=$"{title}. Введите число от {min} до {max}.";
    StudioTheme.SetHasFieldError(input,true);
    apply.IsEnabled=false;error.Text=errors["geo:"+key];
    return;
   }
   StudioTheme.SetHasFieldError(input,false);
   SetGeometryField(key,val,fromSlider:false);
  };
  panel.Children.Add(card);
  geoControls[key]=(slider,input,readout);
 }

 Button MakeResetButton(string key,string title) {
  var reset=new Button{Content="↶",Width=28,Height=28,MinHeight=28,Margin=new Thickness(4,0,0,0),Padding=new Thickness(1),
   VerticalAlignment=VerticalAlignment.Center,ToolTip="Сбросить и использовать унаследованное значение"};
  AutomationProperties.SetName(reset,"Сбросить: "+title);
  reset.Click+=(_,_)=>ResetField(key);
  return reset;
 }

 void AddRow(Panel panel,string key,string title,Control input,bool color=false) {
  var row=new Grid{Margin=new Thickness(0,4,0,4)};
  row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
  row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(0.95,GridUnitType.Star),MinWidth=90});
  row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(34)});
  var caption=new TextBlock{Text=title,FontWeight=FontWeights.SemiBold,FontSize=12.5,TextWrapping=TextWrapping.Wrap};
  var sourceText=new TextBlock{FontSize=11,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,2,0,0)};
  AutomationProperties.SetName(sourceText,"Источник: "+title);
  var labels=new StackPanel{Margin=new Thickness(0,0,7,0),VerticalAlignment=VerticalAlignment.Center};
  labels.Children.Add(caption);labels.Children.Add(sourceText);row.Children.Add(labels);
  AutomationProperties.SetName(input,title);AutomationProperties.SetLabeledBy(input,caption);
  input.VerticalAlignment=VerticalAlignment.Center;
  Border swatch=null;
  if(color) {
   swatch=new Border{Width=18,Height=18,CornerRadius=new CornerRadius(4),Margin=new Thickness(0,0,6,0),
    BorderThickness=new Thickness(1),VerticalAlignment=VerticalAlignment.Center};
   swatch.SetResourceReference(Border.BorderBrushProperty,"OrbitControlStroke");
   var editor=new DockPanel();DockPanel.SetDock(swatch,Dock.Left);editor.Children.Add(swatch);editor.Children.Add(input);
   Grid.SetColumn(editor,1);row.Children.Add(editor);
  } else {
   Grid.SetColumn(input,1);row.Children.Add(input);
  }
  var reset=MakeResetButton(key,title);
  Grid.SetColumn(reset,2);row.Children.Add(reset);panel.Children.Add(row);
  rows.Add(key,new Row(row,input,sourceText,reset,swatch));
 }

 static void LabelControl(Panel parent,string title,Control control) {
  var stack=new StackPanel{Margin=new Thickness(0,0,10,2)};
  var label=new TextBlock{Text=title,FontSize=11.5,Margin=new Thickness(0,0,0,3)};
  label.SetResourceReference(TextBlock.ForegroundProperty,"OrbitMuted");
  AutomationProperties.SetName(control,title);AutomationProperties.SetLabeledBy(control,label);
  stack.Children.Add(label);stack.Children.Add(control);parent.Children.Add(stack);
 }
 static TextBlock Heading(string text,double size=17)=>new(){Text=text,FontSize=size,FontWeight=FontWeights.SemiBold};
 static Border Surface(UIElement child) {
  var border=new Border{Child=child,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(12)};
  border.SetResourceReference(Border.BackgroundProperty,"OrbitSurface");
  border.SetResourceReference(Border.BorderBrushProperty,"OrbitStroke");
  return border;
 }
 static string ProfileName(JsonNode profile)=>profile?["name"]?.ToString()??"Профиль";
 static string Flag(bool value)=>value?"true":"false";
 static JsonNode ParseColor(string value)=>MenuAppearance.Color(value)?JsonValue.Create(value.ToUpperInvariant()):
  throw new FormatException("Введите цвет как #RRGGBB.");
 static JsonNode ParseNumber(string text,int min,int max)=>
  int.TryParse(text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int value)&&value>=min&&value<=max
   ?JsonValue.Create(value):throw new FormatException($"Введите целое число от {min} до {max}.");
}
