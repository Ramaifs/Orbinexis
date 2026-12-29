using System.Text.Json.Nodes;

namespace Studio;

internal static class ChainGraph {
 internal sealed record InputGroup(string Kind, IReadOnlyList<JsonObject> Nodes) {
  internal string Id => NodeId(Nodes[0]);
  internal int EventCount => Nodes.Count(node => NodeType(node) == "Action");
  internal long Duration => Nodes.Sum(node => (long)Delay(node));
  internal string Title => Kind == "keyboard" ? "Ввод с клавиатуры" : "Ввод мыши";
 }

 internal static string NodeId(JsonObject node) => node["id"].ToString();
 internal static string NodeType(JsonObject node) => node["type"].ToString();
 internal static bool IsRecording(JsonObject chain) => chain?["studioMacro"]?.ToString() == "true";
 internal static int Delay(JsonObject node) => node["delayMs"] is JsonValue value && value.TryGetValue<int>(out int ms) ? ms : 0;

 static string InputKind(JsonObject node) {
  if (NodeType(node) != "Action" || node["action"]?.ToString() != "macroInput") return null;
  return node["params"]?["kind"]?.ToString() switch {
   "keyDown" or "keyUp" => "keyboard",
   "mouseDown" or "mouseUp" or "mouseMove" or "wheel" => "mouse",
   _ => null
  };
 }

 internal static string NodeSummary(JsonObject node) => NodeType(node) switch {
  "Delay" => $"Задержка · {Delay(node)} мс",
  "Loop" => $"Повторений · {node["count"]}",
  "Variable" => $"{node["variable"]} · {node["operation"]}",
  "Action" when node["action"]?.ToString() == "macroInput" => InputSummary(node),
  "Action" => node["action"]?.ToString() ?? "",
  _ => ""
 };

 static string InputSummary(JsonObject node) {
  var parameters = node["params"];
  var title = node["name"]?.ToString();
  return parameters?["kind"]?.ToString() switch {
   "keyDown" => $"Нажатие клавиши · {title}",
   "keyUp" => $"Отпускание клавиши · {title}",
   "mouseDown" => $"Нажатие кнопки · {parameters["button"]}",
   "mouseUp" => $"Отпускание кнопки · {parameters["button"]}",
   "mouseMove" => $"Перемещение · {parameters["x"]}, {parameters["y"]}",
   "wheel" => $"Прокрутка · {parameters["delta"]}",
   _ => title ?? ""
  };
 }

 internal static IReadOnlyList<InputGroup> InputGroups(JsonObject chain, IReadOnlyList<JsonObject> nodes) {
  if (!IsRecording(chain)) return [];

  var byId = nodes.ToDictionary(NodeId);
  var outgoing = nodes.ToDictionary(NodeId, node => AutomationModel.Connections(node).ToArray());
  var incoming = nodes.ToDictionary(NodeId, _ => new List<(string Source, string Port)>());
  foreach (var (source, edges) in outgoing)
   foreach (var edge in edges)
    if (incoming.TryGetValue(edge.Target, out var references)) references.Add((source, edge.Port));

  bool CanGroup(JsonObject node) {
   string id = NodeId(node);
   var parents = incoming[id];
   return (NodeType(node) == "Delay" || InputKind(node) != null)
    && id != chain["entry"]?.ToString()
    && parents.Count == 1 && parents[0].Port == "next"
    && NodeType(byId[parents[0].Source]) is not ("Condition" or "Branch" or "Loop")
    && outgoing[id] is [{ Port: "next" } edge] && byId.ContainsKey(edge.Target)
    && !ReturnsTo(id, outgoing);
  }

  var eligible = nodes.Where(CanGroup).Select(NodeId).ToHashSet();
  var groups = new List<InputGroup>();
  foreach (string start in nodes.Select(NodeId).Where(id => eligible.Contains(id) && !eligible.Contains(incoming[id][0].Source))) {
   var run = new List<JsonObject>();
   var delays = new List<JsonObject>();
   string kind = null;
   void FinishRun() {
    if (run.Count > 1) groups.Add(new(kind, run.ToArray()));
    run.Clear();
   }
   for (string id = start; eligible.Contains(id); id = outgoing[id][0].Target) {
    var node = byId[id];
    string eventKind = InputKind(node);
    if (eventKind == null) {
     delays.Add(node);
     continue;
    }
    if (eventKind != kind) FinishRun();
    kind = eventKind;
    run.AddRange(delays);
    delays.Clear();
    run.Add(node);
   }
   FinishRun();
  }
  return groups;
 }

 static bool ReturnsTo(string start, IReadOnlyDictionary<string, AutomationModel.Connection[]> outgoing) {
  var visited = new HashSet<string>();
  var pending = new Stack<string>(outgoing[start].Select(edge => edge.Target));
  while (pending.TryPop(out string current)) {
   if (current == start) return true;
   if (visited.Add(current) && outgoing.TryGetValue(current, out var edges))
    foreach (var edge in edges) pending.Push(edge.Target);
  }
  return false;
 }

 internal static IReadOnlyList<IReadOnlyList<string>> Layers(IReadOnlyList<string> ids, string entry,
   IEnumerable<(string Source, string Target)> edges) {
  var successors = ids.ToDictionary(id => id, _ => new List<string>());
  foreach (var (source, target) in edges)
   if (source != target && successors.ContainsKey(target)) successors[source].Add(target);

  var placed = new HashSet<string>();
  var layers = new List<IReadOnlyList<string>>();
  foreach (string start in ids.OrderByDescending(id => id == entry)) {
   if (!placed.Add(start)) continue;
   var frontier = new List<string> { start };
   while (frontier.Count > 0) {
    layers.Add(frontier);
    var next = new List<string>();
    foreach (string current in frontier)
     foreach (string successor in successors[current])
      if (placed.Add(successor)) next.Add(successor);
    frontier = next;
   }
  }
  return layers;
 }

 internal static HashSet<string> ActivePathTo(JsonArray nodes,string entryId,string targetId) {
  var path=new HashSet<string>(StringComparer.Ordinal);
  if(nodes==null||string.IsNullOrEmpty(targetId))return path;
  var byId=nodes.OfType<JsonObject>().ToDictionary(NodeId,StringComparer.Ordinal);
  if(!byId.ContainsKey(targetId))return path;
  if(string.IsNullOrEmpty(entryId)||!byId.ContainsKey(entryId))
   entryId=byId.Values.FirstOrDefault(n=>NodeType(n)=="Trigger") is {} tr?NodeId(tr):byId.Keys.FirstOrDefault();
  if(string.IsNullOrEmpty(entryId)){path.Add(targetId);return path;}
  if(entryId==targetId){path.Add(targetId);return path;}
  var parent=new Dictionary<string,string>(StringComparer.Ordinal);
  var queue=new Queue<string>();
  var seen=new HashSet<string>(StringComparer.Ordinal){entryId};
  queue.Enqueue(entryId);
  bool found=false;
  while(queue.Count>0) {
   string cur=queue.Dequeue();
   if(!byId.TryGetValue(cur,out var node))continue;
   foreach(var edge in AutomationModel.Connections(node)) {
    if(string.IsNullOrEmpty(edge.Target)||!byId.ContainsKey(edge.Target)||!seen.Add(edge.Target))continue;
    parent[edge.Target]=cur;
    if(edge.Target==targetId){found=true;break;}
    queue.Enqueue(edge.Target);
   }
   if(found)break;
  }
  path.Add(targetId);
  if(found) {
   for(string cursor=targetId;parent.TryGetValue(cursor,out string prev);cursor=prev)
    path.Add(prev);
  }
  return path;
 }
}
