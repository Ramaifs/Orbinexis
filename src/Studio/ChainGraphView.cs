using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Studio;

public sealed partial class ChainWindow {
 const double CardWidth = 250;
 bool compactGraph=true;
 static DockPanel WithGlyph(string name,string text) {
  var body=new DockPanel();var glyph=WorkspaceGlyphs.Icon(name,16);glyph.Margin=new Thickness(0,0,8,0);body.Children.Add(glyph);
  body.Children.Add(new TextBlock{Text=text,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis,FontWeight=FontWeights.SemiBold});return body;
 }
 static string TypeGlyph(string type)=>WorkspaceGlyphs.Kind(new JsonObject{["type"]=type});
 static string DisplayNode(JsonObject node){
  string name=node["name"]?.ToString(),type=ChainGraph.NodeType(node);
  return string.IsNullOrWhiteSpace(name)||name==type?TypeName(type):name;
 }
 readonly Dictionary<string, GraphCard> cards = new();
 readonly Dictionary<string, string> cardByNode = new();
 readonly List<GraphLink> graphLinks = new();
 readonly HashSet<(string Chain, string Group)> expandedGroups = new();
 readonly CheckBox groupInput = new() { Content = "Группы ввода", IsChecked = true, Margin = new Thickness(6) };
 readonly TextBox nodeSearch = new() { MinWidth = 125, Margin = new Thickness(4) };
 Button previewLayout, applyLayout, cancelLayout;
 Dictionary<string, Point> layoutPreview;
 bool groupedView;

 sealed record GraphCard(Border Visual, Dictionary<(string Port, int Output), Button> Ports, bool Group = false, Ellipse Input = null);
 sealed record GraphLink(string Source, string Target, AutomationModel.Connection Edge, string Label);

 void AddGraphTools(Panel tools) {
  tools.Children.Add(groupInput);
  groupInput.Checked += (_, _) => RedrawGraphMode();
  groupInput.Unchecked += (_, _) => RedrawGraphMode();
  AutomationProperties.SetName(nodeSearch, "Поиск узла");
  tools.Children.Add(nodeSearch);
  nodeSearch.KeyDown += (_, e) => {
   if (e.Key != Key.Enter) return;
   Safe(FindNode);
   e.Handled = true;
  };
  Button(tools, "Найти узел", FindNode);
  previewLayout = Button(tools, "Предпросмотр раскладки", PreviewLayout);
  applyLayout = Button(tools, "Применить раскладку", ApplyLayout);
  cancelLayout = Button(tools, "Отменить предпросмотр", () => { layoutPreview = null; Draw(); Fit(); });

  var menu = new ContextMenu();
  Point location = new(100, 100);
  graph.ContextMenuOpening += (_, e) => {
   if (groupedView || layoutPreview != null || Nodes == null) { e.Handled = true; return; }
   location = e.CursorLeft >= 0 ? Mouse.GetPosition(graph) :
    new Point(viewport.HorizontalOffset / scale.ScaleX + 30, viewport.VerticalOffset / scale.ScaleY + 30);
  };
  foreach (string type in AutomationModel.NodeTypes.Where(type => type != "Trigger")) {
   var item = new MenuItem { Header = WithGlyph(TypeGlyph(type),TypeName(type)) };
   item.Click += (_, _) => Safe(() => AddNode(type, location.X, location.Y));
   menu.Items.Add(item);
  }
  graph.ContextMenu = menu;
 }

 void RedrawGraphMode() {
  layoutPreview = null;
  wire = null;
  Draw();
  Fit();
 }

 void FindNode() {
  CommitInspector();
  string query = nodeSearch.Text.Trim();
  if (query.Length == 0 || Nodes == null) { status.Text = "Введите название, тип или ID узла."; return; }
  var matches = Nodes.OfType<JsonObject>().Where(node => new[] { ChainGraph.NodeId(node), ChainGraph.NodeType(node),
   TypeName(ChainGraph.NodeType(node)), node["name"]?.ToString(), ChainGraph.NodeSummary(node) }
   .Any(text => text?.Contains(query, StringComparison.OrdinalIgnoreCase) == true)).ToList();
  if (matches.Count == 0) { status.Text = "Узлы не найдены."; return; }
  int index = (matches.FindIndex(node => ChainGraph.NodeId(node) == selectedId) + 1) % matches.Count;
  wire = null;
  string id = ChainGraph.NodeId(matches[index]);
  SelectNode(id);
  if (cardByNode.TryGetValue(id, out string groupId) && cards[groupId].Group && expandedGroups.Add((chainId, groupId))) Draw();
  RevealNode(id);
  status.Text = $"Найден узел {index + 1} из {matches.Count}.";
 }

 void RevealNode(string id) {
  if (!cardByNode.TryGetValue(id, out string cardId) || !cards.TryGetValue(cardId, out var card)) return;
  Zoom(Math.Max(.85, scale.ScaleX));
  graph.UpdateLayout();
  double offset = 0;
  if (card.Group && card.Visual.Child is Panel panel) {
   var step = panel.Children.OfType<Button>().FirstOrDefault(button => (string)button.Tag == id);
   if (step != null) offset = step.TranslatePoint(new Point(), card.Visual).Y;
  }
  viewport.ScrollToHorizontalOffset(Math.Max(0, graph.Margin.Left+Canvas.GetLeft(card.Visual) * scale.ScaleX - 24));
  viewport.ScrollToVerticalOffset(Math.Max(0, graph.Margin.Top+(Canvas.GetTop(card.Visual) + offset) * scale.ScaleY - 24));
 }

 void PreviewLayout() {
  CommitInspector();
  if (groupedView || Nodes == null || Nodes.Count == 0) return;
  wire = null;
  layoutPreview = SuggestedPositions();
  Draw();
  Fit();
  status.Text = "Раскладка в предпросмотре. Примените её, чтобы сохранить позиции в проекте.";
 }

 void ApplyLayout() {
  if (layoutPreview == null) return;
  CommitInspector();
  history.Record(Result);
  foreach (var node in Nodes.OfType<JsonObject>()) {
   var position = layoutPreview[ChainGraph.NodeId(node)];
   node["x"] = position.X;
   node["y"] = position.Y;
  }
  history.Record(Result);
  layoutPreview = null;
  Draw();
  status.Text = "Раскладка применена. Отмена возвращает прежние позиции.";
 }

 Dictionary<string, Point> SuggestedPositions() {
  string entry = Chain?["entry"]?.ToString() ?? "";
  if (cardByNode.TryGetValue(entry, out string entryCard)) entry = entryCard;
  var layers = ChainGraph.Layers(cards.Keys.ToArray(), entry, graphLinks.Select(link => (link.Source, link.Target)));
  double center = 44 + (layers.Select(layer => layer.Count).DefaultIfEmpty(1).Max() - 1) * (CardWidth + 80) / 2;

  double y = 44;
  var positions = new Dictionary<string, Point>();
  foreach (var layer in layers) {
   double x = center - (layer.Count - 1) * (CardWidth + 80) / 2;
   foreach (string id in layer) {
    positions[id] = new Point(x, y);
    x += CardWidth + 80;
   }
   y += layer.Max(id => cards[id].Visual.DesiredSize.Height) + (compactGraph?30:groupedView ? 42 : 64);
  }
  return positions;
 }

 void Draw() {
  graph.Children.Clear();
  links.Children.Clear();
  graph.Children.Add(links);
  cards.Clear();
  cardByNode.Clear();
  graphLinks.Clear();
  var nodes = Nodes?.OfType<JsonObject>().ToArray() ?? [];
  var groups = groupInput.IsChecked == true ? ChainGraph.InputGroups(Chain, nodes) : [];
  groupedView = groups.Count > 0;
  groupInput.IsEnabled = ChainGraph.IsRecording(Chain);
  previewLayout.IsEnabled = nodes.Length > 0 && !groupedView && layoutPreview == null;
  applyLayout.IsEnabled = cancelLayout.IsEnabled = layoutPreview != null;
  previewLayout.Visibility = groupedView || layoutPreview != null ? Visibility.Collapsed : Visibility.Visible;
  applyLayout.Visibility = cancelLayout.Visibility = layoutPreview == null ? Visibility.Collapsed : Visibility.Visible;

  foreach (var group in groups)
   foreach (var node in group.Nodes) cardByNode[ChainGraph.NodeId(node)] = group.Id;
  var groupById = groups.ToDictionary(group => group.Id);
  foreach (var node in nodes) {
   string id = ChainGraph.NodeId(node);
   if (groupById.TryGetValue(id, out var group)) cards.Add(id, BuildGroup(group));
   else if (!cardByNode.ContainsKey(id)) {
    cardByNode.Add(id, id);
    cards.Add(id, BuildNode(node));
   }
  }

  int connectionCount = 0;
  foreach (var node in nodes) {
   string id = ChainGraph.NodeId(node);
   string source = cardByNode[id];
   foreach (var edge in AutomationModel.Connections(node)) {
    connectionCount++;
    if (!cardByNode.TryGetValue(edge.Target, out string target) || (source == target && id != edge.Target)) continue;
    graphLinks.Add(new(source, target, edge, PortName(ChainGraph.NodeType(node), edge.Port, edge.Label)));
   }
  }

  foreach (var card in cards.Values) card.Visual.Measure(new Size(CardWidth, double.PositiveInfinity));
  var positions = layoutPreview??(groupedView||compactGraph?SuggestedPositions():null);
  foreach (var node in nodes) {
   string id = ChainGraph.NodeId(node);
   if (!cards.TryGetValue(id, out var card)) continue;
   var position = positions?.GetValueOrDefault(id) ?? new Point(Number(node, "x"), Number(node, "y"));
   Canvas.SetLeft(card.Visual, position.X);
   Canvas.SetTop(card.Visual, position.Y);
   graph.Children.Add(card.Visual);
  }
  ResizeGraph();
  UpdateGraphStyles();
  summary.Text = $"{nodes.Length} узлов · {connectionCount} связей" + (groupedView ? $" · {groups.Count} групп" : "");
  DrawMinimap();
  Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(DrawLinks));
 }

 GraphCard BuildGroup(ChainGraph.InputGroup group) {
  var panel = new StackPanel { Margin = new Thickness(12) };
  bool expanded = expandedGroups.Contains((chainId, group.Id));
  string inputIcon = group.Kind == "keyboard" ? "Клавиши" : "Мышь";
  string caption = $"{group.Title} · {group.EventCount} событий · {group.Duration} мс";
  var toggle = Button(panel, $"{(expanded ? "▾" : "▸")} {group.Title}", () => {
   if (!expandedGroups.Add((chainId, group.Id))) expandedGroups.Remove((chainId, group.Id));
   Draw();Fit();
   if (cards.TryGetValue(group.Id, out var card) && card.Visual.Child is Panel content)
    content.Children.OfType<Button>().First().Focus();
  });
  toggle.Content=WithGlyph(inputIcon,group.Title);
  AutomationProperties.SetName(toggle, (expanded ? "Свернуть: " : "Раскрыть: ") + caption);
  panel.Children.Add(new TextBlock { Text = $"{group.EventCount} событий · {group.Duration} мс", TextWrapping = TextWrapping.Wrap });
  if (expanded) {
   long elapsed = 0;
   foreach (var node in group.Nodes) {
    elapsed += ChainGraph.Delay(node);
    string id = ChainGraph.NodeId(node);
    string text = ChainGraph.NodeSummary(node);
    string icon = ChainGraph.NodeType(node) == "Delay" ? "Время" : WorkspaceGlyphs.Kind(node);
    var step = Button(panel, $"{elapsed} мс · {text}", () => SelectNode(id));
    step.HorizontalContentAlignment = HorizontalAlignment.Left;
    step.ToolTip = step.Content;step.Content=WithGlyph(icon,step.Content.ToString());
    step.Tag = id;
   }
  }
  return new(CreateCard(group.Id, panel), new(), Group: true);
 }

 GraphCard BuildNode(JsonObject node) {
  string id = ChainGraph.NodeId(node), type = ChainGraph.NodeType(node);
  var panel = new StackPanel { Margin = new Thickness(12) };
  var category = new TextBlock { Text = TypeName(type), FontSize = 12 };
  category.SetResourceReference(TextBlock.ForegroundProperty, "OrbitMuted");
  var heading = new DockPanel();
  Ellipse input = null;
  if (type != "Trigger") {
   input = new Ellipse { Width = 7, Height = 7, StrokeThickness = 1.5, Margin = new Thickness(4),
    HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, ToolTip = "Вход" };
   input.SetResourceReference(Shape.StrokeProperty, "OrbitFocus");
   DockPanel.SetDock(input, Dock.Right);
   heading.Children.Add(input);
  }
  var nodeGlyph=WorkspaceGlyphs.Icon(WorkspaceGlyphs.Kind(node),18);nodeGlyph.Margin=new Thickness(0,0,9,0);heading.Children.Add(nodeGlyph);
  if(!compactGraph)heading.Children.Add(category);
  panel.Children.Add(heading);
  var title = new TextBlock { Text = DisplayNode(node), FontSize = 14, FontWeight = FontWeights.SemiBold,
   TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, MaxHeight = 42 };
  title.ToolTip = title.Text;
  if(compactGraph){heading.Children.Add(title);if(input!=null)input.Visibility=Visibility.Collapsed;}else panel.Children.Add(title);
  string description = ChainGraph.NodeSummary(node);
  if (!compactGraph&&description.Length > 0) panel.Children.Add(new TextBlock { Text = description, TextTrimming = TextTrimming.CharacterEllipsis });
  var ports = new WrapPanel { Margin = new Thickness(0, 6, 0, 0), Visibility = groupedView||compactGraph ? Visibility.Collapsed : Visibility.Visible };
  panel.Children.Add(ports);
  var buttons = new Dictionary<(string Port, int Output), Button>();
  void AddPort(string port, int output = -1, string label = null) {
   var button = Button(ports, PortName(type, port, label), () => Wire(id, port, output));
   button.IsEnabled = !groupedView && layoutPreview == null;
   button.MaxWidth = 216;
   button.ToolTip = button.Content;
   buttons.Add((port, output), button);
  }
  if (type != "End") AddPort("next");
  if (type == "Loop") AddPort("after");
  if (type == "Action") AddPort("onError");
  if (node["outputs"] is JsonArray outputs)
   for (int i = 0; i < outputs.Count; i++) AddPort("output", i, outputs[i]["label"]?.ToString());

  var border = CreateCard(id, panel);
  border.Focusable = true;
  AutomationProperties.SetName(border, $"{TypeName(type)} · {title.Text}");
  border.KeyDown += (_, e) => {
   if (!ReferenceEquals(e.OriginalSource, border) || e.Key is not (Key.Space or Key.Enter)) return;
   Safe(() => SelectNode(id));
   e.Handled = true;
  };
  border.IsKeyboardFocusedChanged += (_, _) => UpdateGraphStyles();
  border.MouseLeftButtonDown += (_, e) => Safe(() => {
   bool connecting = wire != null;
   SelectNode(id);
   e.Handled = true;
   if (connecting || compactGraph || groupedView || layoutPreview != null) return;
   border.Focus();
   dragStart = e.GetPosition(graph);
   nodeStart = new Point(Number(node, "x"), Number(node, "y"));
   dragged = false;
   history.Record(Result);
   border.CaptureMouse();
  });
  border.MouseMove += (_, e) => {
   if (!border.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed) return;
   var position = e.GetPosition(graph);
   if (!dragged && Math.Abs(position.X - dragStart.X) < SystemParameters.MinimumHorizontalDragDistance
    && Math.Abs(position.Y - dragStart.Y) < SystemParameters.MinimumVerticalDragDistance) return;
   dragged = true;
   double x = Math.Clamp(nodeStart.X + position.X - dragStart.X, 0, 99000);
   double y = Math.Clamp(nodeStart.Y + position.Y - dragStart.Y, 0, 99000);
   node["x"] = x;
   node["y"] = y;
   Canvas.SetLeft(border, x);
   Canvas.SetTop(border, y);
   DrawLinks();
  };
  border.MouseLeftButtonUp += (_, _) => { if (border.IsMouseCaptured) border.ReleaseMouseCapture(); };
  border.LostMouseCapture += (_, _) => {
   if (!dragged) return;
   dragged = false;
   history.Record(Result);
   ResizeGraph();
   DrawMinimap();
  };
  return new(border, buttons, Input: input);
 }

 static Border CreateCard(string id, Panel content) => new() {
  Tag = id, Child = content, Width = CardWidth,
  BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(10)
 };

 static string TypeName(string type) => type switch {
  "Trigger" => "Начало",
  "End" => "Завершение",
  "Action" => "Действие",
  "Delay" => "Пауза",
  "Condition" => "Условие",
  "Branch" => "Ветвление",
  "Loop" => "Цикл",
  "Variable" => "Переменная",
  _ => type
 };

 static string PortName(string type, string port, string label) => port switch {
  "next" when type is "Condition" or "Branch" => "Иначе",
  "next" when type == "Loop" => "Тело",
  "next" => "Далее", "after" => "После", "onError" => "Ошибка", _ => label ?? "Ветка"
 };

 void ResizeGraph() {
  graph.Width = Math.Max(1600, cards.Values.Select(card => Canvas.GetLeft(card.Visual) + CardWidth + 100).DefaultIfEmpty().Max());
  graph.Height = Math.Max(1100, cards.Values.Select(card => Canvas.GetTop(card.Visual) + card.Visual.DesiredSize.Height + 100).DefaultIfEmpty().Max());
 }

 void UpdateGraphStyles() {
  cardByNode.TryGetValue(selectedId ?? "", out string selected);
  cardByNode.TryGetValue(executingId ?? "", out string executing);
  var activePath = ChainGraph.ActivePathTo(Nodes, Chain?["entry"]?.ToString(), selectedId);
  var activeCards = new HashSet<string>(activePath.Select(id => cardByNode.TryGetValue(id, out string c) ? c : id), StringComparer.Ordinal);
  foreach (var (id, card) in cards) {
   bool onPath = activeCards.Contains(id);
   card.Visual.SetResourceReference(Border.BackgroundProperty, id == executing || id == selected ? "OrbitSelection" : "OrbitControl");
   card.Visual.SetResourceReference(Border.BorderBrushProperty, id == selected || card.Visual.IsKeyboardFocused ? "OrbitFocus" : onPath ? "OrbitAccent" : "OrbitStroke");
   card.Visual.BorderThickness = new Thickness(id == selected ? 2.0 : onPath ? 1.7 : 1.5);
   if (card.Visual.Child is Panel panel) {
    foreach (var step in panel.Children.OfType<Button>().Where(button => button.Tag is string)) {
     step.SetResourceReference(Control.BackgroundProperty,
      (string)step.Tag == executingId ? "OrbitSelection" : "OrbitControl");
     step.SetResourceReference(Control.BorderBrushProperty,
      (string)step.Tag == selectedId ? "OrbitFocus" : "OrbitStroke");
    }
   }
  }
 }

 void DrawLinks() {
  links.Children.Clear();
  var activePath = ChainGraph.ActivePathTo(Nodes, Chain?["entry"]?.ToString(), selectedId);
  var activeCards = new HashSet<string>(activePath.Select(id => cardByNode.TryGetValue(id, out string c) ? c : id), StringComparer.Ordinal);
  foreach (var link in graphLinks) {
   var source = cards[link.Source];
   var target = cards[link.Target];
   double x = Canvas.GetLeft(source.Visual), y = Canvas.GetTop(source.Visual);
   Point start = new(x + CardWidth / 2, y + source.Visual.DesiredSize.Height);
   if (source.Ports.TryGetValue((link.Edge.Port, link.Edge.Output), out var port) && port.IsVisible && port.IsArrangeValid) {
    var anchor = port.TranslatePoint(new Point(port.ActualWidth / 2, port.ActualHeight), source.Visual);
    start = new Point(x + anchor.X, y + anchor.Y);
   }
   double inputX = !compactGraph&&target.Input is { IsArrangeValid: true } input
    ? input.TranslatePoint(new Point(input.ActualWidth / 2, 0), target.Visual).X : CardWidth / 2;
   Point end = new(Canvas.GetLeft(target.Visual) + inputX, Canvas.GetTop(target.Visual));
   bool backward = start.Y + 10 >= end.Y;
   Point first = backward ? new Point(Math.Max(x + CardWidth, end.X + CardWidth / 2) + 65, start.Y + 45) : new Point(start.X, start.Y + 35);
   Point second = backward ? new Point(first.X, end.Y - 45) : new Point(end.X, end.Y - 35);
   var curve = new PathFigure { StartPoint = start };
   curve.Segments.Add(new BezierSegment(first, second, end, true));
   bool onActivePath = activeCards.Count > 1 && activeCards.Contains(link.Source) && activeCards.Contains(link.Target);
   var color = link.Edge.Port == "onError" ? StudioTheme.Brush("#E78E8E") : onActivePath ? StudioTheme.Brush(StudioTheme.Palette.Accent) : StudioTheme.Brush("#7778D6");
   links.Children.Add(new Path { Data = new PathGeometry(new[] { curve }), Stroke = color, StrokeThickness = onActivePath ? 2.6 : 1.6 });
   if ((!compactGraph&&!groupedView) || link.Edge.Port != "next" || link.Label != "Далее") {
    var label = new TextBlock { Text = link.Label, FontSize = 10, MaxWidth = 140, TextTrimming = TextTrimming.CharacterEllipsis };
    label.SetResourceReference(TextBlock.ForegroundProperty, onActivePath ? "OrbitFocus" : "OrbitMuted");
    Canvas.SetLeft(label, backward ? (start.X + 3 * first.X) / 4 : (start.X + end.X) / 2 + 5);
    Canvas.SetTop(label, (start.Y + end.Y) / 2);
    links.Children.Add(label);
   }
   links.Children.Add(new Polygon { Points = new PointCollection { end, new(end.X - 4, end.Y - 8), new(end.X + 4, end.Y - 8) }, Fill = color });
  }
 }

 void Zoom(double amount) {
  scale.ScaleX = scale.ScaleY = Math.Clamp(amount, .25, 2);
  DrawMinimap();
 }

 void Fit() {
  if (cards.Count == 0) return;
  double x = cards.Values.Min(card => Canvas.GetLeft(card.Visual));
  double y = cards.Values.Min(card => Canvas.GetTop(card.Visual));
  double width = cards.Values.Max(card => Canvas.GetLeft(card.Visual) + CardWidth) - x;
  double height = cards.Values.Max(card => Canvas.GetTop(card.Visual) + card.Visual.DesiredSize.Height) - y;
  if(viewport.ActualWidth<=0||viewport.ActualHeight<=0)return;
  double availableWidth=Math.Max(1,viewport.ActualWidth-18),availableHeight=Math.Max(1,viewport.ActualHeight-18);
  Zoom(Math.Min(1,Math.Min(availableWidth/width,availableHeight/height)*.86));
  double dx=(availableWidth-width*scale.ScaleX)/2-x*scale.ScaleX;
  double dy=(availableHeight-height*scale.ScaleY)/2-y*scale.ScaleY;
  graph.Margin=new Thickness(Math.Max(0,dx),Math.Max(0,dy),0,0);
  viewport.ScrollToHorizontalOffset(Math.Max(0,-dx));viewport.ScrollToVerticalOffset(Math.Max(0,-dy));
 }

 void DrawMinimap() {
  if (!IsLoaded) return;
  minimap.Children.Clear();
  cardByNode.TryGetValue(selectedId ?? "", out string selected);
  foreach (var (id, card) in cards) {
   var rect = new Rectangle { Width = CardWidth / graph.Width * minimap.Width,
    Height = card.Visual.DesiredSize.Height / graph.Height * minimap.Height };
   rect.SetResourceReference(Shape.FillProperty, id == selected ? "OrbitFocus" : "OrbitStroke");
   Canvas.SetLeft(rect, Canvas.GetLeft(card.Visual) / graph.Width * minimap.Width);
   Canvas.SetTop(rect, Canvas.GetTop(card.Visual) / graph.Height * minimap.Height);
   minimap.Children.Add(rect);
  }
  var frame = new Rectangle { Width = Math.Min(minimap.Width, viewport.ViewportWidth / scale.ScaleX / graph.Width * minimap.Width),
   Height = Math.Min(minimap.Height, viewport.ViewportHeight / scale.ScaleY / graph.Height * minimap.Height), StrokeThickness = 1 };
  frame.SetResourceReference(Shape.StrokeProperty, "OrbitFocus");
  Canvas.SetLeft(frame, viewport.HorizontalOffset / scale.ScaleX / graph.Width * minimap.Width);
  Canvas.SetTop(frame, viewport.VerticalOffset / scale.ScaleY / graph.Height * minimap.Height);
  minimap.Children.Add(frame);
 }
}
